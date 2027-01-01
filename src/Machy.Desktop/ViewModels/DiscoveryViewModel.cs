using System.Collections.ObjectModel;
using System.Text.Json;
using Machy.Core;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Machy.Desktop.ViewModels;

public sealed partial class GameCard : ObservableObject
{
    public Game Game { get; }
    [ObservableProperty] private bool _flagged;
    public GameDetails? Details { get; private set; }
    public string Genre => string.IsNullOrWhiteSpace(Details?.Genre) ? Game.Genre : Details.Genre;
    public string Playing => Compact(Details?.Playing);
    public string Visits => Compact(Details?.Visits);
    public string Capacity => Details?.MaxPlayers?.ToString() ?? "—";

    private static string Compact(long? count) => count switch
    {
        null => "—",
        >= 999_950_000 => $"{count / 1e9:0.#}B",
        >= 999_950 => $"{count / 1e6:0.#}M",
        >= 1000 => $"{count / 1e3:0.#}K",
        _ => count.Value.ToString()
    };

    private long _updated;
    internal GameDetails? FreshDetails => Details is { Thumbnail: not null } &&
        Environment.TickCount64 - _updated < 30_000 ? Details : null;
    internal Uri? LoadedThumbnail { get; private set; }
    internal bool ThumbnailUnavailable { get; set; }
    public bool HasThumbnail => _thumbnail != null;
    public IRelayCommand Open { get; }
    public IRelayCommand? Dismiss { get; init; }
    public bool CanDismiss => Dismiss != null;
    internal Game Identity => new(Details?.RootPlaceId is > 0 ? Details.RootPlaceId : Game.PlaceId,
        Details?.UniverseId is > 0 ? Details.UniverseId : Game.UniverseId, Name, Genre);
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _detail;
    private Bitmap? _thumbnail;
    public bool ShowPlaceholder => _thumbnail == null;
    public IImage? Cover => _thumbnail;

    public GameCard(Game game, Action<long> open, Action<GameCard>? inspect = null)
    {
        Game = game;
        Flagged = GameFilter.Matches(game.PlaceId, game.Name);
        _name = game.Name;
        _detail = game.Genre;
        Open = new RelayCommand(() => { if (inspect != null) inspect(this); else open(game.PlaceId); });
    }

    public void Apply(GameDetails details)
    {
        var previous = Details;
        if (previous?.Thumbnail != details.Thumbnail) ThumbnailUnavailable = false;
        Details = details;
        if (previous?.Genre != details.Genre) OnPropertyChanged(nameof(Genre));
        if (previous?.Playing != details.Playing) OnPropertyChanged(nameof(Playing));
        if (previous?.Visits != details.Visits) OnPropertyChanged(nameof(Visits));
        if (previous?.MaxPlayers != details.MaxPlayers) OnPropertyChanged(nameof(Capacity));
        _updated = Environment.TickCount64;
        if (Name != details.Name || (details.RootPlaceId > 0 && details.RootPlaceId != Game.PlaceId))
            Flagged |= GameFilter.Matches(details.RootPlaceId, details.Name);
        Name = details.Name;
        Detail = $"{Genre}  ·  {details.Playing:N0} playing";
    }

    public void ReplaceThumbnail(Bitmap? image, Uri? url = null)
    {
        if (ReferenceEquals(_thumbnail, image)) return;
        var previous = _thumbnail;
        LoadedThumbnail = image == null ? null : url;
        _thumbnail = image;
        ThumbnailUnavailable = false;
        OnPropertyChanged(nameof(Cover));
        if (previous == null || image == null) OnPropertyChanged(nameof(ShowPlaceholder));
        previous?.Dispose();
    }
}

public sealed record RecentStack(GameCard[] Games)
{
    public GameCard Front => Games[0];
    public GameCard Middle => Games[1];
    public GameCard Back => Games[^1];
    public bool HasBack => Games.Length > 2;
    public string Caption => $"+{Games.Length} games";
}

public sealed partial class DiscoveryViewModel : ObservableObject, IDisposable
{
    private const int BatchSize = 12, MaxCards = 96;
    internal bool NextBatchWouldTrim => VisibleGames.Count + BatchSize > MaxCards;
    private readonly IDiscovery? _service;
    private readonly Action<long> _open;
    private readonly CancellationTokenSource _lifetime = new();
    internal GameArtwork Artwork { get; } = new();
    private readonly SemaphoreSlim _downloads = new(3);
    private long[] _placeIds = [];
    private GameCard[] _history = [];
    internal GameCard? PlaceCard(long place) => _history.FirstOrDefault(c => c.Game.PlaceId == place);
    private HashSet<GameCard>? _wanted;
    private readonly Dictionary<GameCard, CancellationTokenSource> _requests = [];

    private readonly GameFeed? _feed;
    private readonly RecommendationPool? _pool;
    private readonly FeedHistory? _historyLog;
    private readonly TimeProvider _clock;
    private readonly Func<Preferences>? _preferences;
    private readonly HashSet<long> _impressed = [];
    internal bool SupportsCharts => _pool != null;
    internal bool AwaitingFirstPage { get; private set; }
    [ObservableProperty] private bool _cached;
    private bool _rebuild;
    internal event Action? SignalsChanged;

    private IEnumerable<Game> Favourites => Game.Catalog.Where(g => _preferences?.Invoke().FavouritePlaces.Contains(g.PlaceId) == true);

    internal void Impressions(IEnumerable<GameCard> cards)
    {
        if (_historyLog == null || !Personalize || Search.Active) return;
        var events = cards.Where(c => VisibleGames.Contains(c) && _impressed.Add(c.Game.PlaceId))
            .Select(c => new FeedEvent(c.Identity, FeedAction.Impression, _clock.GetLocalNow())).ToArray();
        if (events.Length == 0) return;
        _historyLog.Record(events);
        SignalsChanged?.Invoke();
    }

    private void DismissCard(GameCard card)
    {
        if (_historyLog == null || !VisibleGames.Remove(card)) return;
        _historyLog.Record([new(card.Identity, FeedAction.Dismiss, _clock.GetLocalNow())]);
        SignalsChanged?.Invoke();
        Release(card);
        if (VisibleGames.Count < BatchSize && HasMore && !Loading) MoreCommand.Execute(null);
    }

    internal void RebuildFeed()
    {
        Rank();
        if (_pool == null || _lifetime.IsCancellationRequested) return;
        if (Loading) { _rebuild = true; return; }
        _pool.Reset();
        _impressed.Clear();
        HasMore = true;
        foreach (var c in VisibleGames) Release(c);
        VisibleGames.Clear();
        _ = More();
    }
    private readonly Func<string[]> _interests;
    [ObservableProperty] private bool _personalize = true;
    partial void OnPersonalizeChanged(bool value)
    {
        if (Loading || VisibleGames.Count > 0) RebuildFeed();
        else Rank();
    }
    private Recommendations Profile() => new(Personalize ? Recent : [],
        Personalize ? _interests() : [], Personalize ? Favourites : []);

    private void Rank(GameCard[]? batch = null)
    {
        var profile = Profile();
        Heading = profile.Active || Personalize && _pool != null ? "For you" : "Discover";
        if (!profile.Active || _pool != null) return;
        var cards = batch ?? VisibleGames.ToArray();
        if (cards.Length == 0) return;
        var start = VisibleGames.IndexOf(cards[0]);
        if (start < 0 || !VisibleGames.Skip(start).Take(cards.Length).SequenceEqual(cards)) return;
        int index = start;
        foreach (var card in cards.OrderByDescending(profile.Score))
        {
            int old = VisibleGames.IndexOf(card);
            if (old != index) VisibleGames.Move(old, index);
            index++;
        }
    }
    private readonly GameCard[] _localIndex;
    public event Action<int>? Trimming;
    internal event Action? ArtworkChanged;
    // Keep local name searches available without seeding the live feed.
    public IEnumerable<GameCard> Catalog => VisibleGames.Concat(_localIndex).DistinctBy(c => c.Game.PlaceId);
    [ObservableProperty] private bool _paused;
    [ObservableProperty] private string _heading = "Discover";
    public ObservableCollection<GameCard> VisibleGames { get; } = [];
    [ObservableProperty] private bool _loading;
    [ObservableProperty] private bool _offline;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecent))]
    private GameCard[] _recent = [];
    public bool HasRecent => Recent.Length != 0;

    private readonly Func<Shortcut[]> _shortcuts;
    public string[] SlopModes { get; } = ["Blur slop", "Filter slop", "Show slop"];
    private int _slopMode;
    public bool BlurSlop => SlopMode == 0;
    public bool FilterSlop => SlopMode == 1;
    public int SlopMode
    {
        get => _slopMode;
        set
        {
            if (value < 0 || value >= SlopModes.Length || !SetProperty(ref _slopMode, value)) return;
            OnPropertyChanged(nameof(BlurSlop));
            OnPropertyChanged(nameof(FilterSlop));
            Search.ApplyMode();
        }
    }
    public GameSearch Search { get; }
    public IEnumerable<GameCard> Displayed => Search.Active ? Search.Cards : VisibleGames;
    public Action<GameCard>? Inspect { get; init; }
    private void InspectCard(GameCard card)
    {
        if (Inspect != null) Inspect(card);
        else _open(card.Game.PlaceId);
    }
    internal GameCard Card(Game game) => new(game, _open, InspectCard);
    private GameCard FeedCard(Game game) => new(game, _open, InspectCard)
    {
        Dismiss = _historyLog == null ? null : new RelayCommand<GameCard>(card =>
        {
            if (card != null) DismissCard(card);
        })
    };
    public GameSearch CreateSearch(bool thumbnails = false) => new(this, _service, _shortcuts, thumbnails);

    public DiscoveryViewModel(IDiscovery? service, Action<long> open, Func<string[]>? interests = null,
        Func<Shortcut[]>? shortcuts = null, FeedHistory? history = null,
        Func<Preferences>? preferences = null, TimeProvider? clock = null)
    {
        _service = service;
        _clock = clock ?? TimeProvider.System;
        _historyLog = history;
        _preferences = preferences;
        AwaitingFirstPage = service != null;
        if (service is IChartDiscovery source && history != null)
            _pool = new RecommendationPool(source, history, _clock);
        _open = open;
        _shortcuts = shortcuts ?? (() => []);
        Search = CreateSearch(true);
        Search.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(GameSearch.Active) or nameof(GameSearch.Cards))
                OnPropertyChanged(nameof(Displayed));
        };
        _interests = interests ?? (() => []);
        _feed = service == null || _pool != null ? null : new GameFeed(service);
        _localIndex = Game.Catalog.Select(Card).ToArray();
        HasMore = service != null;
        Offline = service == null;
        Rank();
    }

    private CancellationTokenSource? _recentRequest;
    public Task RecentLoad { get; private set; } = Task.CompletedTask;
    [ObservableProperty] private string _recentStatus = "";

    public void SetRecent(long[] ids)
    {
        var places = ids.Where(id => id > 0).Distinct().Take(16).ToArray();
        if (places.SequenceEqual(_placeIds)) return;
        _placeIds = places;
        // Own separate cards so feed eviction and search cancellation cannot remove recent art.
        var previous = _history;
        _history = places.Select(id => previous.FirstOrDefault(c => c.Game.PlaceId == id) ??
            Card(Catalog.FirstOrDefault(c => c.Game.PlaceId == id)?.Game ??
                new Game(id, 0, $"Place {id}", "Roblox"))).ToArray();
        foreach (var old in previous.Except(_history)) Release(old);
        PublishRecent();
        Rank();
        RefreshRecent();
    }

    private void PublishRecent()
    {
        // Joins arrive newest first. Preserve the newest playable place within each universe.
        var universes = new HashSet<long>();
        var roots = new HashSet<long>();
        var next = _history.Where(card =>
        {
            long universe = card.Details?.UniverseId is > 0 ? card.Details.UniverseId : card.Game.UniverseId;
            long root = card.Details?.RootPlaceId is > 0 ? card.Details.RootPlaceId : card.Game.PlaceId;
            bool newRoot = roots.Add(root);
            return (universe <= 0 || universes.Add(universe)) && newRoot;
        }).ToArray();
        if (Recent.SequenceEqual(next)) return;
        foreach (var removed in Recent.Except(next)) Release(removed);
        Recent = next;
    }

    [RelayCommand]
    private void RefreshRecent()
    {
        StopLiveRefresh();
        _recentRequest?.Cancel();
        _recentRequest?.Dispose();
        _recentRequest = null;
        RecentStatus = "";
        if (_service == null || !HasRecent || _lifetime.IsCancellationRequested) return;
        _recentRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        RecentLoad = LoadRecent(_history, _recentRequest.Token);
    }

    private async Task LoadRecent(GameCard[] cards, CancellationToken token)
    {
        RecentStatus = "Loading game details…";
        try
        {
            await EnrichAsync(cards, token);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or OperationCanceledException or InvalidDataException) { }
        if (token.IsCancellationRequested) return;
        RecentStatus = Recent.Any(c => c.Details == null || c.Details.Thumbnail == null)
            ? "Some game details are unavailable." : "";
    }

    [RelayCommand]
    private async Task More()
    {
        if (Loading || !HasMore || _service == null || _lifetime.IsCancellationRequested) return;
        StopLiveRefresh();
        Paused = false;
        Loading = true;
        var token = _lifetime.Token;
        try
        {
            // Resolve recent genres before choosing the first search topic, including on reconnect.
            if (VisibleGames.Count == 0 && Personalize && !RecentLoad.IsCompleted)
                await Task.WhenAny(RecentLoad, Task.Delay(1000, token));
            token.ThrowIfCancellationRequested();
            var interests = Profile().Topics;
            Game[] games;
            Candidate[] page = [];
            if (_pool != null)
            {
                FeedRanking Ranking()
                {
                    var tools = _preferences?.Invoke().Tools;
                    return new(_historyLog!, Profile(), Favourites, tools is { ShowRecent: true, TrackTime: true }
                        ? tools.GameTimes : new Dictionary<long, GameTime>(), Personalize, _clock.GetUtcNow(),
                        useSessions: tools is { ShowRecent: true, TrackTime: true });
                }
                page = await _pool.Next(BatchSize, interests, Personalize, Ranking, token);
                token.ThrowIfCancellationRequested();
                if (_rebuild) return;
                Cached = _pool.Cached;
                games = page.Select(c => c.Game).ToArray();
            }
            else games = await _feed!.NextAsync(BatchSize, interests, token);
            token.ThrowIfCancellationRequested();
            games = games.Where(g => _historyLog?.Hidden(g) != true).ToArray();
            Offline = false;
            HasMore = _pool?.HasMore ?? _feed!.HasMore;
            if (games.Length == 0)
            {
                Paused = HasMore;
                return;
            }
            Rank();
            var cards = games.Select(FeedCard).ToArray();
            foreach (var card in cards)
            {
                if (page.FirstOrDefault(c => c.Game == card.Game) is { } c)
                    card.Apply(new(card.Game.PlaceId, card.Name, c.Playing, null)
                    {
                        UniverseId = card.Game.UniverseId, Genre = card.Game.Genre, Creator = c.Creator,
                        Subgenre = c.Subgenre, Updated = c.Updated
                    });
                VisibleGames.Add(card);
            }
            if (VisibleGames.Count > MaxCards)
            {
                // Twelve is a whole number of rows at both supported column counts.
                Trimming?.Invoke(BatchSize);
                for (var i = 0; i < BatchSize; i++)
                {
                    Release(VisibleGames[0]);
                    VisibleGames.RemoveAt(0);
                }
            }
            if (!await UpdateDetails(cards, token) && _pool != null) Cached = true;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            if (token.IsCancellationRequested) return;
            Offline = VisibleGames.Count == 0;
            Paused = !Offline;
        }
        finally
        {
            AwaitingFirstPage = false;
            Loading = false;
            if (_rebuild)
            {
                _rebuild = false;
                RebuildFeed();
            }
        }
    }

    [RelayCommand]
    private async Task Refresh()
    {
        if (Loading || _service == null || _lifetime.IsCancellationRequested) return;
        if (RecentLoad.IsCompleted) RefreshRecent();
        if (_pool != null)
        {
            _pool.Reset(retry: true);
            HasMore = true;
            foreach (var c in VisibleGames) Release(c);
            VisibleGames.Clear();
        }
        if (VisibleGames.Count == 0) { await More(); return; }
        Loading = true;
        try
        {
            foreach (var batch in VisibleGames.ToArray().Chunk(24))
                if (!await UpdateDetails(batch, _lifetime.Token)) break;
        }
        finally { Loading = false; }
        // Retry a paused feed after refreshing the cards already on screen.
        if (Paused) await More();
    }

    // A metadata outage should not discard genuine Roblox search results.
    private async Task<bool> UpdateDetails(GameCard[] cards, CancellationToken token)
    {
        try { return await EnrichAsync(cards, token); }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            return false;
        }
    }

    private CancellationTokenSource? _live;
    internal void StopLiveRefresh() => _live?.Cancel();

    // Poll only the visible batch and the recent games grid. Never reorder an active grid.
    public async Task<bool> RefreshVisibleAsync(IEnumerable<GameCard> visible)
    {
        if (_service == null || _lifetime.IsCancellationRequested || _live != null || Loading ||
            Search.Active) return true;
        if (Offline)
        {
            await Refresh();
            return !Offline;
        }
        if (!RecentLoad.IsCompleted) return true;
        var cards = Recent.Concat(visible.Where(VisibleGames.Contains).Take(16)).Distinct().ToArray();
        if (cards.Length == 0) return true;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _live = request;
        try
        {
            var ok = await EnrichAsync(cards, request.Token, live: true);
            if (ok && Recent.All(c => c.Details != null && c.HasThumbnail)) RecentStatus = "";
            return ok;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            return request.IsCancellationRequested;
        }
        finally { _live = null; }
    }

    internal async Task<bool> EnrichAsync(GameCard[] cards, CancellationToken token, bool live = false)
    {
        var details = await _service!.FetchAsync(cards.Select(c => c.Game).DistinctBy(g => g.PlaceId).ToArray(), token);
        token.ThrowIfCancellationRequested();

        var byPlace = details.DistinctBy(x => x.PlaceId).ToDictionary(x => x.PlaceId);
        foreach (var card in cards)
            if (byPlace.TryGetValue(card.Game.PlaceId, out var item)) card.Apply(item);
        // A title can change between search and the games API response.
        foreach (var card in cards)
            if (card.Flagged && VisibleGames.Remove(card)) Release(card);
        bool history = ReferenceEquals(cards, _history);
        if (history || live) PublishRecent();
        if (!live)
        {
            if (history) Rank();
            else if (cards.Any(VisibleGames.Contains)) Rank(cards.Where(VisibleGames.Contains).ToArray());
        }
        ArtworkChanged?.Invoke();
        await Task.WhenAll((history ? Recent : cards).Where(c => (!_history.Contains(c) || Recent.Contains(c))
            && (!c.Flagged || Recent.Contains(c) || (!FilterSlop && Search.Cards.Contains(c))))
            .Select(card => EnsureThumbnail(card, token)));
        return details.Length > 0;
    }

    private readonly Dictionary<GameCard, long> _offscreen = [];

    internal void ExpireThumbnails(long now)
    {
        Artwork.Expire(now);
        if (_offscreen.Count == 0) return;
        // Dictionary.Remove preserves active enumerators on .NET 10.
        foreach (var (card, since) in _offscreen)
            if (now - since >= 60_000) Release(card);
    }

    private void Release(GameCard card)
    {
        _offscreen.Remove(card);
        if (_requests.Remove(card, out var pending)) pending.Cancel();
        card.ReplaceThumbnail(null);
    }

    // Retain decoded covers for reverse scrolling. Removed games still release immediately.
    public Task SetThumbnailWindow(IEnumerable<GameCard> cards, long? timestamp = null)
    {
        if (_lifetime.IsCancellationRequested) return Task.CompletedTask;
        var next = cards.ToHashSet();
        var previous = _wanted;
        _wanted = next;
        long now = timestamp ?? Environment.TickCount64;
        foreach (var card in next) _offscreen.Remove(card);
        foreach (var card in previous as IEnumerable<GameCard> ?? VisibleGames.Concat(Recent))
        {
            if (next.Contains(card)) continue;
            if (card.HasThumbnail) _offscreen.TryAdd(card, now);
            else Release(card);
        }
        // Cached covers complete synchronously. Only collect outstanding or failed loads.
        List<Task>? loads = null;
        foreach (var card in next)
        {
            if (previous?.Contains(card) == true) continue;
            var load = EnsureThumbnail(card, _lifetime.Token);
            if (!load.IsCompletedSuccessfully) (loads ??= []).Add(load);
        }
        return loads == null ? Task.CompletedTask : Task.WhenAll(loads);
    }

    private async Task EnsureThumbnail(GameCard card, CancellationToken token)
    {
        if (card.Flagged && FilterSlop && !Recent.Contains(card)) return;
        if (_service == null || token.IsCancellationRequested || card.Details?.Thumbnail is not { } url ||
            card.LoadedThumbnail == url || (_wanted != null && !_wanted.Contains(card)) || _requests.ContainsKey(card)) return;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        _requests[card] = request;
        token = request.Token;
        bool acquired = false;
        try
        {
            await _downloads.WaitAsync(token);
            acquired = true;
            // Keep source resolution for the opening rotation, smaller decodes down the feed.
            var bitmap = await Artwork.LoadAsync(_service, url,
                () => Recent.Contains(card) || VisibleGames.Take(12).Contains(card) ? 768 : 384, token);
            if (token.IsCancellationRequested || card.Details?.Thumbnail != url) bitmap.Dispose();
            else
            {
                card.ReplaceThumbnail(bitmap, url);
                ArtworkChanged?.Invoke();
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException
            or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            if (!token.IsCancellationRequested && card.Details?.Thumbnail == url && !card.HasThumbnail)
            {
                card.ThumbnailUnavailable = true;
                ArtworkChanged?.Invoke();
            }
        }
        finally
        {
            if (acquired) _downloads.Release();
            if (_requests.GetValueOrDefault(card) == request) _requests.Remove(card);
        }
    }

    public void Dispose()
    {
        Search.Dispose();
        foreach (var card in _offscreen.Keys) card.ReplaceThumbnail(null);
        _offscreen.Clear();
        _lifetime.Cancel();
        Artwork.Clear();
        _recentRequest?.Dispose();
        foreach (var card in VisibleGames.Concat(Recent)) card.ReplaceThumbnail(null);
        _lifetime.Dispose();
        _historyLog?.Pending.GetAwaiter().GetResult();
    }
}

using System.Text.Json;

namespace Machy.Core;

public enum FeedAction { Impression, Launch, Session, Dismiss }
public sealed record FeedEvent(Game Game, FeedAction Action, DateTimeOffset At, long Seconds = 0);
public sealed record GameRating(Game Game, int Stars);
public sealed record PlayerSample(DateOnly Day, int Players);
public sealed record FeedSnapshot(DateTimeOffset Fetched, Candidate[] Candidates, Dictionary<long, PlayerSample[]> Counts);

// Personal signals and public results have independent lifetimes. Neither goes into settings exports.
public sealed class FeedHistory(string folder)
{
    private sealed record Journal(FeedEvent[] Events, GameRating[] Ratings, Game[] Hidden);
    private readonly string _journal = Path.Combine(folder, "discovery-history.json");
    private readonly string _cache = Path.Combine(folder, "discovery-cache.json");
    private readonly List<FeedEvent> _events = [];
    private readonly Dictionary<long, GameRating> _ratings = [];
    private readonly Dictionary<long, Game> _hidden = [];
    public IReadOnlyList<FeedEvent> Events => _events;
    public IReadOnlyDictionary<long, GameRating> Ratings => _ratings;
    public bool HasHistory => _events.Count > 0 || _hidden.Count > 0;
    public bool Hidden(Game game) => _hidden.ContainsKey(game.PlaceId) ||
        game.UniverseId > 0 && _hidden.Values.Any(g => g.UniverseId == game.UniverseId);

    private static bool Valid(Game? g) => g is { PlaceId: > 0, UniverseId: >= 0, Name.Length: > 0 and <= 512, Genre.Length: <= 128 };
    private static T? Read<T>(string path) where T : class
    {
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: < 4194304 })
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonFile.Options);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return null;
    }

    public static FeedHistory Open(string folder)
    {
        var history = new FeedHistory(folder);
        if (Read<Journal>(history._journal) is { } journal)
        {
            history._events.AddRange((journal.Events ?? []).Where(e => e != null && Valid(e.Game) && e.Seconds >= 0).TakeLast(4096));
            foreach (var r in journal.Ratings ?? [])
                if (r is { Stars: >= 1 and <= 5 } && Valid(r.Game)) history._ratings[r.Game.PlaceId] = r;
            foreach (var g in journal.Hidden ?? [])
                if (Valid(g)) history._hidden[g.PlaceId] = g;
        }
        return history;
    }

    public FeedSnapshot? ReadCache()
    {
        var data = Read<FeedSnapshot>(_cache);
        if (data is not { Candidates.Length: > 0 and <= 360, Counts: not null } ||
            data.Candidates.Any(c => c == null || !Valid(c.Game) || c.Game.UniverseId <= 0) ||
            data.Counts.Values.Any(v => v == null || v.Any(p => p == null || p.Players < 0))) return null;
        return data;
    }

    public void Cache(FeedSnapshot data) => QueueWrite(_cache, data);

    public void Record(IEnumerable<FeedEvent> events)
    {
        var before = _events.Count;
        foreach (var e in events)
        {
            if (!Valid(e.Game)) continue;
            if (e.Action == FeedAction.Dismiss) _hidden[e.Game.PlaceId] = e.Game;
            _events.Add(e);
        }
        if (before == _events.Count) return;
        // Scrolling through large grids must not evict all the actual sessions.
        if (_events.Count > 4096)
        {
            var keep = _events.Where(e => e.Action != FeedAction.Impression).TakeLast(2048)
                .Concat(_events.Where(e => e.Action == FeedAction.Impression).TakeLast(1800)).OrderBy(e => e.At).ToArray();
            _events.Clear();
            _events.AddRange(keep);
        }
        Save();
    }

    public void Rate(Game game, int stars)
    {
        if (!Valid(game) || stars is < 0 or > 5) return;
        if (stars == 0) _ratings.Remove(game.PlaceId);
        else _ratings[game.PlaceId] = new(game, stars);
        Save();
    }

    public void Clear(bool sessionsOnly = false)
    {
        if (sessionsOnly) _events.RemoveAll(e => e.Action == FeedAction.Session);
        else
        {
            _events.Clear();
            _hidden.Clear();
        }
        Save();
    }

    private void Save() => QueueWrite(_journal, new Journal(_events.ToArray(), _ratings.Values.ToArray(), _hidden.Values.ToArray()));

    // Capture immutable snapshots on the owner thread. Serialize atomic writes off the scroll path.
    public Task Pending { get; private set; } = Task.CompletedTask;
    private void QueueWrite<T>(string path, T data)
    {
        Pending = Pending.ContinueWith(_ =>
        {
            try { JsonFile.Write(path, data); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }, TaskScheduler.Default);
    }
}

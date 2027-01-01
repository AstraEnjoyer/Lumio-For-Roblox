using CommunityToolkit.Mvvm.ComponentModel;
using Machy.Core;

namespace Machy.Desktop.ViewModels;

public sealed partial class ProfileGame(GameCard card) : ObservableObject
{
    public GameCard Card { get; } = card;
    [ObservableProperty] private string _time = "";
}

public sealed partial class MainViewModel
{
    internal string ProfileFolder => _store.Folder;
    internal bool NeedsWelcome => !_preferences.WelcomeComplete;
    internal IReadOnlyList<long> FavouritePlaces => _preferences.FavouritePlaces;
    public string DisplayName => _preferences.DisplayName;

    internal bool CompleteWelcome(string name, long[] places)
    {
        var next = _preferences with { DisplayName = name.Trim(), FavouritePlaces = places, WelcomeComplete = true };
        if (!next.IsValid() || !Commit(next)) return false;
        OnPropertyChanged(nameof(DisplayName));
        Browse.RebuildFeed();
        return true;
    }

    public string Bio => _preferences.Bio;
    internal void SaveBio(string text)
    {
        text = text.Trim();
        if (text != Bio && text.Length <= 240 && Commit(_preferences with { Bio = text }))
            OnPropertyChanged(nameof(Bio));
    }

    [ObservableProperty] private ProfileGame[] _profileRecent = [];
    [ObservableProperty] private ProfileGame[] _mostPlayed = [];

    private static long Root(GameCard card) =>
        card.Details?.RootPlaceId is > 0 ? card.Details.RootPlaceId : card.Game.PlaceId;

    // Use the same accounting for the live view and the next saved checkpoint.
    private Dictionary<long, GameTime> WithGameTime(long delta)
    {
        var games = Tools.GameTimes;
        if (_timedPlace <= 0 || delta <= 0) return games;
        var card = Browse.PlaceCard(_timedPlace);
        long id = card == null ? _timedPlace : Root(card);
        var saved = games.GetValueOrDefault(id);
        var name = card?.Details?.Name ?? saved?.Name ?? card?.Name ?? $"Place {id}";
        long seconds = (saved?.Seconds ?? 0) + delta;
        // Public details can arrive after the first checkpoint for a subplace.
        var updated = new Dictionary<long, GameTime>(games);
        if (id != _timedPlace && updated.Remove(_timedPlace, out var earlier)) seconds += earlier.Seconds;
        updated[id] = new(name, seconds);
        return updated;
    }

    // Only use already available game details. Older entries still work offline
    // when an experience has dropped out of Roblox's recent logs.
    private void RefreshProfile()
    {
        if (Page != Section.Profile) return;
        var recent = ShowRecent ? Browse.Recent : [];
        Dictionary<long, GameTime> totals = ShowRecent ? WithGameTime(SessionSeconds - _credited) : [];

        GameCard Find(long id, string name) => recent.FirstOrDefault(c => Root(c) == id)
            ?? MostPlayed.FirstOrDefault(row => row.Card.Game.PlaceId == id && row.Card.Name == name)?.Card
            ?? Browse.Card(new Game(id, 0, name, "Roblox"));

        ProfileGame[] Rows(ProfileGame[] previous, IEnumerable<GameCard> cards)
        {
            var rows = cards.Select(card =>
            {
                if (card.Details == null && card.Name == $"Place {card.Game.PlaceId}" &&
                    totals.TryGetValue(card.Game.PlaceId, out var saved))
                    card.Name = saved.Name;
                var row = previous.FirstOrDefault(r => r.Card == card) ?? new ProfileGame(card);
                row.Time = totals.TryGetValue(Root(card), out var game) ? Duration(game.Seconds) : "No time recorded";
                return row;
            }).ToArray();
            return rows.SequenceEqual(previous) ? previous : rows;
        }

        ProfileRecent = Rows(ProfileRecent, recent.Take(5));
        MostPlayed = Rows(MostPlayed, totals.OrderByDescending(p => p.Value.Seconds)
            .ThenBy(p => p.Value.Name).Take(5).Select(p => Find(p.Key, p.Value.Name)));
    }
}

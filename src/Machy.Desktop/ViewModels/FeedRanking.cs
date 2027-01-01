using Machy.Core;

namespace Machy.Desktop.ViewModels;

internal sealed class FeedRanking
{
    internal const int MinimumVotes = 100, HeavyPlaySeconds = 6 * 3600;
    internal const double MinimumRatio = .70;
    private const double Taste = .35, Quality = .30, Momentum = .15, Community = .10, Freshness = .10;

    private readonly Dictionary<long, double> _places = [];
    private readonly Dictionary<string, double> _genres = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<long, double> _ignored = [];
    private readonly HashSet<long> _heavy;
    private readonly FeedHistory _history;
    private readonly DateTimeOffset _now;
    private readonly bool _personal;
    private readonly Recommendations _profile;

    internal static double Decay(double days) => Math.Pow(.5, Math.Max(0, days) / 14);
    internal static double Wilson(double likes, double dislikes)
    {
        const double z = 1.96;
        double n = likes + dislikes;
        if (n <= 0) return 0;
        double p = likes / n;
        return (p + z * z / (2 * n) - z * Math.Sqrt((p * (1 - p) + z * z / (4 * n)) / n)) / (1 + z * z / n);
    }

    public FeedRanking(FeedHistory history, Recommendations profile, IEnumerable<Game> favourites,
        IReadOnlyDictionary<long, GameTime> times, bool personal, DateTimeOffset now, bool useSessions = true)
    {
        _history = history;
        _profile = profile;
        _now = now;
        _personal = personal;
        _heavy = personal ? times.Where(p => p.Value.Seconds >= HeavyPlaySeconds).Select(p => p.Key).ToHashSet() : [];
        if (!personal) return;
        void Signal(Game game, double strength)
        {
            _places[game.PlaceId] = _places.GetValueOrDefault(game.PlaceId) + strength;
            if (!string.IsNullOrWhiteSpace(game.Genre) && game.Genre != "Roblox")
                _genres[game.Genre] = _genres.GetValueOrDefault(game.Genre) + strength;
        }
        foreach (var game in favourites) Signal(game, 1);
        var days = new Dictionary<long, DateTime>();
        foreach (var e in history.Events)
        {
            long id = e.Game.PlaceId;
            double weight = Decay((now - e.At).TotalDays);
            switch (e.Action)
            {
                case FeedAction.Impression:
                    _ignored[id] = _ignored.GetValueOrDefault(id) + weight;
                    break;
                case FeedAction.Dismiss:
                    Signal(e.Game, -2.5 * weight);
                    break;
                case FeedAction.Session when useSessions:
                    _ignored.Remove(id);
                    var repeat = days.TryGetValue(id, out var last) && e.At.Date > last;
                    days[id] = e.At.Date;
                    Signal(e.Game, weight * ((e.Seconds < 120 ? -1 : e.Seconds >= 600 ? 1 : 0) + (repeat ? 2 : 0)));
                    break;
                case FeedAction.Launch:
                    _ignored.Remove(id);
                    break;
            }
        }
    }

    internal double Score(Candidate c, PlayerSample[] counts)
    {
        var game = c.Game;
        double votes = (double)c.Likes + c.Dislikes;
        if (votes < MinimumVotes || c.Dislikes < 0 || c.Likes / votes < MinimumRatio ||
            _heavy.Contains(game.PlaceId) || _history.Hidden(game) || GameFilter.Matches(game.PlaceId, game.Name))
            return double.NegativeInfinity;

        var day = DateOnly.FromDateTime(_now.UtcDateTime);
        var average = counts.Where(p => p.Day < day && p.Day >= day.AddDays(-7)).Select(p => (double)p.Players)
            .DefaultIfEmpty(c.Playing).Average();
        double momentum = (c.Playing + 1) / (c.Playing + average + 2);
        double freshness = c.Updated is { } stamp ? Math.Exp(-Math.Max(0, (_now - stamp).TotalDays) / 90) : .5;
        double community = _personal && _history.Ratings.TryGetValue(game.PlaceId, out var rating) ? (rating.Stars - 1) / 4d : .5;
        double taste = .5;
        if (_personal)
        {
            var similarity = _profile.Similarity(game, c.Subgenre, c.Creator);
            double signal = _genres.GetValueOrDefault(game.Genre) + 1.5 * _places.GetValueOrDefault(game.PlaceId);
            taste += .5 * Math.Tanh(.6 * signal + Math.Clamp(similarity / 25, -1, 1));
        }
        return Taste * taste + Quality * Wilson(c.Likes, c.Dislikes) + Momentum * momentum +
            Community * community + Freshness * freshness - Math.Min(.20, .04 * _ignored.GetValueOrDefault(game.PlaceId));
    }

    public Candidate[] Select(FeedSnapshot pool, IReadOnlyList<Candidate> previous, int count)
    {
        var taken = previous.Select(c => c.Game.UniverseId).ToHashSet();
        var ranked = pool.Candidates.Where(c => !taken.Contains(c.Game.UniverseId))
            .Select(c => (Item: c, Score: Score(c, pool.Counts.GetValueOrDefault(c.Game.UniverseId) ?? [])))
            .Where(p => double.IsFinite(p.Score)).OrderByDescending(p => p.Score).Select(p => p.Item).ToList();
        var usual = _personal ? _profile.Topics.Concat(_genres.Where(p => p.Value > 0).Select(p => p.Key))
            .ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        bool Outside(Candidate c) => !usual.Contains(c.Game.Genre) && !usual.Contains(c.Subgenre ?? "");
        var group = previous.TakeLast(previous.Count % 10).ToList();
        var result = new List<Candidate>();
        while (result.Count < count)
        {
            if (group.Count == 10) group.Clear();
            bool Allowed(Candidate c) => group.Count(g => string.Equals(c.Game.Genre, g.Game.Genre, StringComparison.OrdinalIgnoreCase)) < 2
                && (string.IsNullOrWhiteSpace(c.Creator) ||
                    group.Count(g => string.Equals(c.Creator, g.Creator, StringComparison.OrdinalIgnoreCase)) < 2);
            // Reserve two discovery slots when tastes and the available genres allow it.
            int outside = group.Count(Outside);
            bool explore = outside < 2 && (group.Count >= 8 || group.Count >= 3 && outside == 0);
            var pick = usual.Count == 0 ? null : ranked.FirstOrDefault(c => Outside(c) == explore && Allowed(c));
            pick ??= ranked.FirstOrDefault(Allowed);
            if (pick == null) break;
            group.Add(pick);
            result.Add(pick);
            ranked.Remove(pick);
        }
        return result.ToArray();
    }
}

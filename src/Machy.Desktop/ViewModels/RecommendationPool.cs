using System.Text.Json;
using Machy.Core;

namespace Machy.Desktop.ViewModels;

// One pool per launcher. Pagination chooses unseen universes, never reshuffles a visible page.
internal sealed class RecommendationPool(IChartDiscovery source, FeedHistory history, TimeProvider clock)
{
    private GameFeed _search = new(source);
    private readonly List<Candidate> _served = [];
    private FeedSnapshot? _snapshot;
    private DateTimeOffset _retry;
    private bool _opened;
    public bool Cached { get; private set; }
    public bool HasMore { get; private set; } = true;

    public void Reset(bool retry = false)
    {
        _search = new GameFeed(source);
        if (retry) _retry = default;
        _served.Clear();
        HasMore = true;
    }

    private static bool Recoverable(Exception error) =>
        error is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidDataException;

    public async Task<Candidate[]> Next(int count, string[] topics, bool personal, Func<FeedRanking> rank, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        if (!_opened)
        {
            _snapshot = await Task.Run(history.ReadCache, token);
            _opened = true;
        }
        Candidate[] Choose() => _snapshot == null ? [] : rank().Select(_snapshot, _served, count);
        var page = Choose();
        var first = _served.Count == 0;
        bool stale = _snapshot == null || now - _snapshot.Fetched > TimeSpan.FromMinutes(30);
        if (now >= _retry && (first && stale || page.Length < count && _search.HasMore))
        {
            try
            {
                // Limit total cold-start latency even when several independent endpoints stall.
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(page.Length > 0 ? 4 : 12));
                var fresh = await Collect(first, topics, personal, deadline.Token);
                token.ThrowIfCancellationRequested();
                if (fresh.Length == 0) throw new InvalidDataException("No verified game results.");
                var samples = _snapshot?.Counts ?? [];
                var day = DateOnly.FromDateTime(now.UtcDateTime);
                var counts = samples.Where(pair => pair.Value.Any(p => p.Day >= day.AddDays(-7))).TakeLast(1200)
                    .ToDictionary(pair => pair.Key, pair => pair.Value);
                foreach (var c in fresh)
                    counts[c.Game.UniverseId] = (counts.GetValueOrDefault(c.Game.UniverseId) ?? [])
                        .Where(p => p.Day >= day.AddDays(-7) && p.Day < day)
                        .Append(new PlayerSample(day, c.Playing)).ToArray();

                var merged = fresh.Concat(_snapshot?.Candidates ?? []).DistinctBy(c => c.Game.UniverseId)
                    .DistinctBy(c => c.Game.PlaceId).Take(320).ToArray();
                _snapshot = new(now, merged, counts);
                history.Cache(_snapshot);
                page = Choose();
                Cached = false;
            }
            catch (Exception error) when (!token.IsCancellationRequested && Recoverable(error))
            {
                _retry = now.AddMinutes(1);
                Cached = true;
            }
        }
        token.ThrowIfCancellationRequested();
        if (_snapshot == null) throw new HttpRequestException("No cached games.");
        _served.AddRange(page);
        HasMore = page.Length == count || _search.HasMore;
        return page;
    }

    private async Task<Candidate[]> Collect(bool first, string[] topics, bool personal, CancellationToken token)
    {
        using var discovery = CancellationTokenSource.CreateLinkedTokenSource(token);
        discovery.CancelAfter(TimeSpan.FromSeconds(_snapshot == null ? 6 : 2));
        var charts = first ? source.ChartsAsync(discovery.Token) : Task.FromResult(Array.Empty<Game>());
        var searches = _search.NextAsync(first ? 64 : 100, topics, discovery.Token);
        async Task<Game[]> Available(Task<Game[]> input)
        {
            try { return await input; }
            catch (Exception e) when (!token.IsCancellationRequested && Recoverable(e)) { return []; }
        }

        var found = await Task.WhenAll(Available(charts), Available(searches));
        var rated = personal ? history.Ratings.Values.Where(r => r.Stars >= 4).Select(r => r.Game).Take(32) : [];
        var games = rated.Concat(found[1]).Concat(found[0]).Where(g => g.UniverseId > 0 &&
                !history.Hidden(g) && !GameFilter.Matches(g.PlaceId, g.Name))
            .DistinctBy(g => g.UniverseId).Take(300).Chunk(50);
        var candidates = new List<Candidate>();
        foreach (var batch in games)
        {
            try { candidates.AddRange(await source.CandidatesAsync(batch, token)); }
            catch (Exception error) when (candidates.Count > 0 && Recoverable(error)) { break; }
        }
        return candidates.ToArray();
    }
}

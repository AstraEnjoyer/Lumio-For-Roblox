using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Machy.Core;

public sealed record Candidate(Game Game, string? Creator, string? Subgenre, int Playing,
    long Likes, long Dislikes, DateTimeOffset? Updated);

// Some discovery providers only support ordinary text search.
public interface IChartDiscovery : IDiscovery
{
    Task<Game[]> ChartsAsync(CancellationToken token);
    Task<Candidate[]> CandidatesAsync(Game[] games, CancellationToken token);
}

public sealed partial class Discovery : IChartDiscovery
{
    private sealed record Votes(long Id, long UpVotes, long DownVotes);
    private sealed record Chart(JsonElement SortId, string? ContentType, ChartGame[]? Games);
    private sealed record ChartGame(long? UniverseId, long? RootPlaceId, long? PlaceId, string? Name);
    private sealed record Charts(Chart[]? Sorts);
    private const string Explore = "https://apis.roblox.com/explore-api/v1/";
    private long _retryAt;

    private async Task<T?> GetFeedData<T>(string url, CancellationToken token)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _retryAt))
            throw new HttpRequestException("Discovery is cooling down.", null, HttpStatusCode.TooManyRequests);
        using var response = await client.GetAsync(url, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retry = response.Headers.RetryAfter;
            var delay = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromMinutes(1);
            Interlocked.Exchange(ref _retryAt, Environment.TickCount64 + (long)Math.Clamp(delay.TotalMilliseconds, 30000, 3600000));
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Web, token).ConfigureAwait(false);
    }

    public async Task<Game[]> ChartsAsync(CancellationToken token)
    {
        var sorts = await GetFeedData<Charts>($"{Explore}get-sorts?sessionId={_session}", token).ConfigureAwait(false);
        var games = new Dictionary<long, Game>();
        int requests = 0;
        foreach (var sort in sorts?.Sorts ?? [])
        {
            if (sort == null || sort.ContentType is not (null or "Games" or "Game")) continue;
            var hits = sort.Games;
            var sortId = sort.SortId.ValueKind is JsonValueKind.Number or JsonValueKind.String ? sort.SortId.ToString() : null;
            if (hits is not { Length: > 0 } && !string.IsNullOrWhiteSpace(sortId) && requests++ < 4)
            {
                try
                {
                    var url = $"{Explore}get-sort-content?sessionId={_session}&sortId={Uri.EscapeDataString(sortId)}";
                    hits = (await GetFeedData<Chart>(url, token).ConfigureAwait(false))?.Games;
                }
                catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or JsonException or OperationCanceledException)
                {
                    if (e is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }) break;
                    continue;
                }
            }
            foreach (var hit in hits ?? [])
            {
                if (hit is not { UniverseId: > 0 } || string.IsNullOrWhiteSpace(hit.Name)) continue;
                var place = hit.RootPlaceId ?? hit.PlaceId;
                if (place is not > 0) continue;
                games.TryAdd(hit.UniverseId.Value, new Game(place.Value, hit.UniverseId.Value, hit.Name, "Roblox"));
                if (games.Count >= 240) return games.Values.ToArray();
            }
        }
        return games.Values.ToArray();
    }

    // Fetch only ranking fields for the pool. Covers and galleries belong to visible cards.
    public async Task<Candidate[]> CandidatesAsync(Game[] games, CancellationToken token)
    {
        var result = new List<Candidate>();
        foreach (var group in games.DistinctBy(g => g.UniverseId).Chunk(50))
        {
            var ids = string.Join(',', group.Select(g => g.UniverseId));
            var data = await GetFeedData<Results<Metadata>>(
                $"https://games.roblox.com/v1/games?universeIds={ids}", token).ConfigureAwait(false);
            var votes = await GetFeedData<Results<Votes>>(
                $"https://games.roblox.com/v1/games/votes?universeIds={ids}", token).ConfigureAwait(false);
            var byId = (votes?.Data ?? []).Where(v => v is { Id: > 0, UpVotes: >= 0, DownVotes: >= 0 })
                .DistinctBy(v => v.Id).ToDictionary(v => v.Id);
            foreach (var m in data?.Data ?? [])
            {
                if (m is not { RootPlaceId: > 0, Playing: >= 0 } || string.IsNullOrWhiteSpace(m.Name) ||
                    !byId.TryGetValue(m.Id, out var v) ||
                    group.FirstOrDefault(g => g.UniverseId == m.Id && g.PlaceId == m.RootPlaceId) is not { } game) continue;
                var genre = m.Category ?? m.GenreL1 ?? m.Genre;
                if (string.IsNullOrWhiteSpace(genre) || genre is "All" or "All Genres") genre = game.Genre;
                result.Add(new(new(m.RootPlaceId, m.Id, m.Name, genre), m.Creator?.Name, m.Subcategory ?? m.GenreL2,
                    m.Playing, v.UpVotes, v.DownVotes, m.Updated ?? m.Created));
            }
        }
        return result.ToArray();
    }
}

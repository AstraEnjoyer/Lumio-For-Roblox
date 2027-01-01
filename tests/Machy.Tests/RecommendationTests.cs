using System.Net;
using Machy.Core;
using Machy.Desktop.ViewModels;

namespace Machy.Tests;

public sealed class RecommendationTests : Fixture
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static Candidate Item(int i, string? genre = null) =>
        new(new(i, i + 1000, $"Galaxy {i}", genre ?? $"Genre {i % 8}"), $"Author {i % 12}", null, 50, 900, 100, Now);

    private sealed class Clock : TimeProvider
    {
        public long Seconds;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
        public override DateTimeOffset GetUtcNow() => Now.AddSeconds(Seconds);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static FeedRanking Rank(FeedHistory history, Game[]? picks = null, bool personal = true) =>
        new(history, new Recommendations([], []), picks ?? [],
            new Dictionary<long, GameTime> { [42] = new("Long game", FeedRanking.HeavyPlaySeconds) }, personal, Now);

    [Fact]
    public async Task RankBoundsQualityMomentumAndIgnoresMissingRatings()
    {
        var log = FeedHistory.Open(Root);
        var rank = Rank(log);
        var game = Item(1);
        double neutral = rank.Score(game, []);
        Assert.Equal(.35 * .5 + .30 * FeedRanking.Wilson(900, 100) + .15 * .5 + .10 * .5 + .10, neutral, 6);
        Assert.InRange(FeedRanking.Wilson(90, 10), .825, .826);
        Assert.Equal(.5, FeedRanking.Decay(14));
        Assert.Equal(double.NegativeInfinity, rank.Score(game with { Likes = 98, Dislikes = 1 }, []));
        Assert.Equal(double.NegativeInfinity, rank.Score(game with { Likes = 69, Dislikes = 31 }, []));
        Assert.Equal(double.NegativeInfinity, rank.Score(Item(42), []));
        var today = DateOnly.FromDateTime(Now.Date);
        Assert.True(rank.Score(game, [new(today.AddDays(-7), 5)]) > neutral);
        Assert.Equal(neutral, rank.Score(game, [new(today.AddDays(-8), 1), new(today, 1)]));
        Assert.True(rank.Score(game with { Updated = Now.AddMonths(-6) }, []) < neutral);
        log.Rate(game.Game, 5);
        Assert.Equal(neutral + .05, rank.Score(game, []), 6);
        Assert.Equal(neutral, Rank(log, personal: false).Score(game, []), 6);
        await log.Pending;
    }

    [Fact]
    public async Task BehaviourChangesTasteAndIgnoredImpressionsDecay()
    {
        var log = FeedHistory.Open(Root);
        var target = Item(1);
        var related = Item(9);
        double Score() => Rank(log).Score(target, []);
        double baseline = Score();
        Assert.True(Rank(log, [related.Game]).Score(target, []) > baseline);
        log.Record([new(target.Game, FeedAction.Impression, Now.AddDays(-14))]);
        Assert.Equal(baseline - .02, Score(), 6);
        log.Record([new(target.Game, FeedAction.Launch, Now)]);
        Assert.Equal(baseline, Score());
        log.Record([new(related.Game, FeedAction.Session, Now.AddDays(-2), 119)]);
        Assert.True(Score() < baseline);
        log.Record([new(related.Game, FeedAction.Session, Now.AddDays(-2), 600)]);
        Assert.Equal(baseline, Score(), 6);
        log.Record([new(related.Game, FeedAction.Session, Now, 600)]);
        Assert.True(Score() > baseline);
        log.Record([new(related.Game, FeedAction.Dismiss, Now)]);
        Assert.Equal(double.NegativeInfinity, Rank(log).Score(related, []));
        await log.Pending;
        Assert.True(FeedHistory.Open(Root).Hidden(related.Game));
    }

    [Fact]
    public void TensRemainDiverseAcrossTwelveCardRequests()
    {
        var items = Enumerable.Range(1, 120).Select(i => Item(i)).ToArray();
        var pool = new FeedSnapshot(Now, items, []);
        var rank = Rank(FeedHistory.Open(Root), items.Take(5).Select(i => i.Game).ToArray());
        var output = new List<Candidate>();
        for (int i = 0; i < 3; i++) output.AddRange(rank.Select(pool, output, 12));
        Assert.Equal(36, output.Distinct().Count());
        foreach (var ten in output.Take(30).Chunk(10))
        {
            Assert.All(ten.GroupBy(c => c.Game.Genre), group => Assert.True(group.Count() <= 2));
            Assert.All(ten.GroupBy(c => c.Creator), group => Assert.True(group.Count() <= 2));
            Assert.Equal(2, ten.Count(c => !items.Take(5).Any(i => i.Game.Genre == c.Game.Genre)));
        }
    }

    private sealed class Api : HttpMessageHandler
    {
        public bool Limit;
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("Cookie"));
            if (Limit) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            string json = request.RequestUri!.AbsolutePath switch
            {
                "/explore-api/v1/get-sorts" => """{"sorts":[{"sortId":"popular","contentType":"Games"}]}""",
                "/explore-api/v1/get-sort-content" => """{"games":[{"universeId":"101","rootPlaceId":8,"name":"First"},{"universeId":102,"rootPlaceId":9,"name":"Wrong root"}]}""",
                "/v1/games/votes" => """{"data":[{"id":101,"upVotes":900,"downVotes":100},{"id":102,"upVotes":800,"downVotes":30}]}""",
                "/v1/games" => """{"data":[{"id":101,"rootPlaceId":8,"name":"First","genre_l1":"Adventure","creator":{"name":"Creator"}},{"id":102,"rootPlaceId":88,"name":"Second"}]}""",
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
        }
    }

    [Fact]
    public async Task ChartsRequireMatchingRootAndVotesAndBackOffOnRateLimits()
    {
        var api = new Api();
        using var http = new HttpClient(api);
        var service = new Discovery(http);
        var games = await service.ChartsAsync(default);
        var item = Assert.Single(await service.CandidatesAsync(games, default));
        Assert.Equal("Adventure", item.Game.Genre);
        Assert.Equal(900, item.Likes);
        api.Limit = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => service.ChartsAsync(default));
        int requests = api.Requests;
        await Assert.ThrowsAsync<HttpRequestException>(() => service.ChartsAsync(default));
        Assert.Equal(requests, api.Requests);
    }

    [Fact]
    public async Task FeedSurvivesOutagesAndReopensWithLocalChoices()
    {
        var clock = new Clock();
        var source = new RankedGames();
        var main = new MainViewModel(Store, PlayerService, source, clock);
        using var browse = main.Browse;
        await browse.MoreCommand.ExecuteAsync(null);
        Assert.Equal(12, browse.VisibleGames.Count);
        var first = browse.VisibleGames.First();
        browse.Impressions([first]);
        browse.Impressions([first]);
        Assert.Single(main.FeedHistory.Events);
        first.Open.Execute(null);
        main.Experience!.Rating = 5;
        main.CloseExperience();
        first.Dismiss!.Execute(first);
        Assert.DoesNotContain(first, browse.VisibleGames);
        await main.FeedHistory.Pending;
        clock.Seconds = 3600;
        source.Fail = true;
        var reopened = new MainViewModel(Store, PlayerService, source, clock);
        using var cached = reopened.Browse;
        await cached.MoreCommand.ExecuteAsync(null);
        Assert.True(cached.Cached);
        Assert.False(cached.Offline);
        Assert.NotEmpty(cached.VisibleGames);
        Assert.DoesNotContain(cached.VisibleGames, c => c.Game.PlaceId == first.Game.PlaceId);
        Assert.Equal(5, reopened.FeedHistory.Ratings[first.Game.PlaceId].Stars);
        reopened.ClearHistoryCommand.Execute(null);
        await reopened.FeedHistory.Pending;
        Assert.False(FeedHistory.Open(Root).HasHistory);
    }

    [Fact]
    public async Task SessionLengthUsesTheExistingClockAndHonoursPrivacyControls()
    {
        var clock = new Clock();
        var main = new MainViewModel(Store, PlayerService, clock: clock) { TrackTime = true };
        main.UpdateClock(true, 123);
        clock.Seconds = 78;
        main.UpdateClock(true, 456);
        clock.Seconds = 698;
        main.UpdateClock(false);
        Assert.Equal([78L, 620L], main.FeedHistory.Events.Select(e => e.Seconds));
        main.Personalize = false;
        main.UpdateClock(true, 123);
        clock.Seconds = 2000;
        main.UpdateClock(false);
        Assert.Equal(2, main.FeedHistory.Events.Count);
        await main.FeedHistory.Pending;
    }

    internal sealed class RankedGames : IChartDiscovery
    {
        internal bool Fail;
        internal TaskCompletionSource<byte[]>? Picture;
        internal TaskCompletionSource<Game[]>? Delay;
        public Task<Game[]> ChartsAsync(CancellationToken token) => Fail
            ? Task.FromException<Game[]>(new HttpRequestException())
            : Delay?.Task ?? Task.FromResult(Enumerable.Range(1, 60).Select(i => Item(i).Game).ToArray());
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) => Task.FromResult(new GamePage([], null));
        public Task<Candidate[]> CandidatesAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select(g => Item((int)g.PlaceId)).ToArray());
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select((g, i) => new GameDetails(g.PlaceId, g.Name, 55,
                i == 0 && Picture != null ? new Uri("https://t0.rbxcdn.com/cover.png") : null)).ToArray());
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => Picture!.Task.WaitAsync(token);
    }
}

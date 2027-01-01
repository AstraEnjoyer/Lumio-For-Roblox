using System.Text;
using Machy.Core;

namespace Machy.Tests;

public sealed class PlayHistoryTests : Fixture
{
    private readonly PlayHistory.RecentReader _reader = new();

    [Fact]
    public void PersonalProfileIgnoresOldSessionsAndDisconnects()
    {
        var file = Path.Combine(Root, "Player.log");
        File.WriteAllText(file, "Joining game 's' place 123");
        var active = new PlayHistory.ActiveReader();
        var start = File.GetCreationTimeUtc(file);
        Assert.Equal(0, active.Read(Root, start.AddSeconds(2)));
        Assert.Equal(123, active.Read(Root, start));
        File.AppendAllText(file, "\nDisconnect reason received: 0");
        Assert.Equal(0, active.Read(Root, start));
        File.AppendAllText(file, "\nJoining game 't' place 456");
        Assert.Equal(456, active.Read(Root, start));
        Assert.Equal([456L, 123L], _reader.Read(Root));
        for (int i = 0; i < 3; i++)
        {
            File.AppendAllText(file, "\n" + new string('x', 200_000));
            Assert.Equal(456, active.Read(Root, start));
        }
        File.AppendAllText(file, "leaveUGCGame");
        Assert.Equal(0, active.Read(Root, start));
    }

    [Fact]
    public void PollSeesCompletedWritesTruncationAndSameSizeReplacement()
    {
        var file = Path.Combine(Root, "Player.log");
        File.WriteAllText(file, "Joining game 'a' place 10\nJoining game 'b' pla");
        Assert.Equal([10L], _reader.Read(Root));
        File.AppendAllText(file, "ce 20\n");
        Assert.Equal([20L, 10L], _reader.Read(Root));

        File.WriteAllText(file, "Joining game 'c' place 30");
        var timestamp = File.GetLastWriteTimeUtc(file);
        Assert.Equal([30L], _reader.Read(Root));
        File.WriteAllText(file, "Joining game 'd' place 40");
        File.SetLastWriteTimeUtc(file, timestamp);
        Assert.Equal([40L], _reader.Read(Root));
        File.Delete(file);
        Assert.Empty(_reader.Read(Root));
    }

    [Fact]
    public void PollReordersCachedFilesAndDropsRotatedLogs()
    {
        var stamp = DateTime.UtcNow.AddHours(-1);
        for (int i = 1; i <= 13; i++)
        {
            var file = Path.Combine(Root, $"Player-{i}.log");
            File.WriteAllText(file, $"Joining game 'a' place {i}");
            File.SetLastWriteTimeUtc(file, stamp.AddMinutes(i));
        }
        var expected = Enumerable.Range(2, 12).Reverse().Select(i => (long)i).ToArray();
        var first = _reader.Read(Root);
        Assert.Equal(expected, first);
        first[0] = 999;
        Assert.Equal(expected, _reader.Read(Root));
        File.SetLastWriteTimeUtc(Path.Combine(Root, "Player-2.log"), stamp.AddMinutes(14));
        Assert.Equal([2L, .. expected.Take(11)], _reader.Read(Root));
        File.Delete(Path.Combine(Root, "Player-2.log"));
        Assert.Equal([.. expected.Take(11), 1L], _reader.Read(Root));
    }

    [Fact]
    public void PollRespectsTheTailAndDistinctPlaceLimits()
    {
        var file = Path.Combine(Root, "Player.log");
        File.WriteAllText(file, "Joining game 'old' place 99\n" + new string('x', 512 * 1024));
        Assert.Empty(_reader.Read(Root));
        File.AppendAllLines(file, Enumerable.Range(1, 20).Select(i => $"Joining game 'a' place {i}"));
        File.AppendAllText(file, "Joining game 'b' place 19\n");
        long[] expected = [19L, 20L, .. Enumerable.Range(5, 14).Reverse().Select(i => (long)i)];
        Assert.Equal(expected, _reader.Read(Root));
        Assert.Equal(expected, _reader.Read(Root));
    }

    [Fact]
    public void RejoinReadsTheLatestServerEvenForAnUnchangedPlace()
    {
        var file = Path.Combine(Root, "Player.log");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        File.WriteAllText(file, $"Joining game '{first}' place 77\n", Encoding.Unicode);
        Assert.Equal([77L], _reader.Read(Root));
        Assert.Equal((77L, first), PlayHistory.LastServer(Root));
        File.AppendAllText(file, $"Joining game '{second}' place 77\n", Encoding.Unicode);
        Assert.Equal([77L], _reader.Read(Root));
        Assert.Equal((77L, second), PlayHistory.LastServer(Root));
    }
}

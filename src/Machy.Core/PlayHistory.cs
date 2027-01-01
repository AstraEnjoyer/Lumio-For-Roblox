using System.Buffers;
using System.IO.Hashing;
using System.Text;
using System.Text.RegularExpressions;

namespace Machy.Core;

/// <summary>Read recent join markers without retaining log lines, tickets or account data.</summary>
public static partial class PlayHistory
{
    private const int TailSize = 512 * 1024;
    // Leave room for lobby and subplace joins that resolve to the same experience.
    private const int PlaceLimit = 16;

    [GeneratedRegex(@"Joining game '(?<server>[^']{1,64})' place (?<place>[0-9]{1,18})\b", RegexOptions.CultureInvariant)]
    private static partial Regex JoinMarker();

    public static long[] Read(string directory) => new RecentReader().Read(directory);

    // Keep only fingerprints and place IDs from the previous poll. Rejoin always
    // reads the current server directly, even if the place hasn't changed.
    public sealed class RecentReader
    {
        private Dictionary<UInt128, long[]> _previous = [];

        public long[] Read(string directory)
        {
            var next = new Dictionary<UInt128, long[]>();
            var places = ReadTails(directory, tail =>
            {
                // A replacement file can have the same size and timestamp.
                var key = XxHash128.HashToUInt128(tail.Span);
                if (!_previous.TryGetValue(key, out var ids))
                    ids = Joins(tail).Select(join => join.Place).Distinct().Take(PlaceLimit).ToArray();
                next[key] = ids;
                return ids;
            }).SelectMany(ids => ids).Distinct().Take(PlaceLimit).ToArray();
            _previous = next;
            return places;
        }
    }

    // Follow a single live Player log. Retain the place across long sessions
    // even when the join marker scrolls out of the bounded tail.
    public sealed class ActiveReader
    {
        private DateTime _started;
        private UInt128 _tailFingerprint;
        private long _length, _place;

        public long Read(string directory, DateTime startedUtc)
        {
            if (!Directory.Exists(directory)) return 0;
            var file = new DirectoryInfo(directory).EnumerateFiles("*Player*.log")
                .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && f.CreationTimeUtc >= startedUtc)
                .MaxBy(f => f.LastWriteTimeUtc);
            if (file == null) return 0;
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            bool same = _started == startedUtc && length >= _length;
            // Include a short overlap for markers split across writes. Never infer
            // continuity over an unread gap or reuse a previous process's place.
            long offset = Math.Max(0, length - TailSize);
            long overlap = Math.Min(256, _length);
            same &= _length - overlap >= offset;
            if (same) offset = _length - overlap;
            stream.Position = offset;
            var buffer = ArrayPool<byte>.Shared.Rent((int)(length - offset));
            try
            {
                var bytes = buffer.AsSpan(0, (int)(length - offset));
                stream.ReadExactly(bytes);
                // Compare bytes instead of creation timestamps, which can change on append.
                if (!same || XxHash128.HashToUInt128(bytes[..(int)overlap]) != _tailFingerprint)
                    _place = 0;
                else if (_length == length) return _place;
                _tailFingerprint = XxHash128.HashToUInt128(bytes[Math.Max(0, bytes.Length - 256)..]);
                string text = Encoding.UTF8.GetString(bytes);
                int join = text.LastIndexOf("Joining game '", StringComparison.Ordinal);
                if (join >= 0)
                {
                    var match = JoinMarker().Match(text, join);
                    _place = match.Success ? long.Parse(match.Groups["place"].Value) : 0;
                }
                var latest = text.AsSpan(Math.Max(0, join));
                if (latest.Contains("Disconnect reason received", StringComparison.OrdinalIgnoreCase) ||
                    latest.Contains("Disconnecting from", StringComparison.OrdinalIgnoreCase) ||
                    latest.Contains("leaveUGCGame", StringComparison.OrdinalIgnoreCase)) _place = 0;
                (_started, _length) = (startedUtc, length);
                return _place;
            }
            finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
        }
    }

    public static (long Place, Guid Server) LastServer(string directory) =>
        ReadTails(directory, tail => Joins(tail).FirstOrDefault()).FirstOrDefault(join => join.Place > 0);

    // Consume each tail before reusing the buffer. Never cache the underlying bytes.
    private static IEnumerable<T> ReadTails<T>(string directory, Func<ReadOnlyMemory<byte>, T> read)
    {
        if (!Directory.Exists(directory)) yield break;
        var files = new DirectoryInfo(directory).EnumerateFiles("*Player*.log")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(f => f.LastWriteTimeUtc).Take(12);
        byte[]? buffer = null;
        try
        {
            foreach (var file in files)
            {
                int count;
                try
                {
                    using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var length = stream.Length;
                    count = (int)Math.Min(length, TailSize);
                    stream.Position = length - count;
                    buffer ??= ArrayPool<byte>.Shared.Rent(TailSize);
                    stream.ReadExactly(buffer.AsSpan(0, count));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                yield return read(buffer.AsMemory(0, count));
            }
        }
        finally
        {
            if (buffer != null) ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static string Decode(ReadOnlySpan<byte> tail)
    {
        // Preserve StreamReader's BOM detection for UTF-16 and UTF-32 logs.
        if (tail is [0xff, 0xfe, ..] or [0xfe, 0xff, ..] or [0, 0, 0xfe, 0xff, ..])
        {
            using var reader = new StreamReader(new MemoryStream(tail.ToArray()));
            return reader.ReadToEnd();
        }
        // UTF-8 preserves the ASCII prefix. Skip unrelated text before the first join.
        var start = tail.IndexOf("Joining game '"u8);
        return start < 0 ? "" : Encoding.UTF8.GetString(tail[start..]);
    }

    private static IEnumerable<(long Place, Guid Server)> Joins(ReadOnlyMemory<byte> tail)
    {
        var matches = JoinMarker().Matches(Decode(tail.Span));
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            var id = long.Parse(matches[i].Groups["place"].Value);
            Guid.TryParseExact(matches[i].Groups["server"].Value, "D", out var server);
            if (id > 0) yield return (id, server);
        }
    }
}

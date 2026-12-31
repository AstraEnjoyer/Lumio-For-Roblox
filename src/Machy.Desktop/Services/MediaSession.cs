using System.Threading.Channels;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Machy.Desktop.Services;

internal enum MediaAction { Previous, Toggle, Next, Seek }

internal sealed record Playback(string Title, string Artist, bool Playing, double Position, double Duration,
    DateTimeOffset Updated, double Rate, bool Previous, bool Toggle, bool Next, bool Seek)
{
    public double At(DateTimeOffset now) => Math.Clamp(Position +
        (Playing ? Math.Max(0, (now - Updated).TotalSeconds) * Rate : 0), 0, Duration);
}

internal interface IMediaSession
{
    TimeSpan InterruptionGrace { get; }
    // A metadata update transfers artwork ownership to the receiver. Timeline events reuse it.
    Task WatchAsync(Action<Playback?, bool, MediaArt?> publish, CancellationToken stop);
    Task<bool> SendAsync(MediaAction action, double seconds);
}

internal sealed record MediaArt(Bitmap Cover, Bitmap Frost) : IDisposable
{
    public void Dispose() { Cover.Dispose(); Frost.Dispose(); }

    public static MediaArt? Decode(byte[] bytes)
    {
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        if (codec == null || codec.Info.Width is <= 0 or > 4096 || codec.Info.Height is <= 0 or > 4096) return null;
        using var source = SKBitmap.Decode(codec);
        if (source == null) return null;
        // Do the heavy blur once per track on a small surface, never on a spinning frame.
        Bitmap Draw(int size, bool blur)
        {
            using var surface = SKSurface.Create(new SKImageInfo(size, size));
            var side = Math.Min(source.Width, source.Height);
            var crop = SKRect.Create((source.Width - side) / 2f, (source.Height - side) / 2f, side, side);
            using var filter = blur ? SKImageFilter.CreateBlur(10, 10, SKShaderTileMode.Clamp) : null;
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium, ImageFilter = filter };
            surface.Canvas.DrawBitmap(source, crop, SKRect.Create(size, size), paint);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        }
        var cover = Draw(Math.Min(600, Math.Min(source.Width, source.Height)), false);
        try { return new(cover, Draw(64, true)); }
        catch { cover.Dispose(); throw; }
    }
}

// One watcher per visible player. All WinRT work and artwork decoding happen off the UI thread.
internal sealed class WindowsMediaSession : IMediaSession
{
    // Windows can briefly report stopped playback or no session between tracks.
    public TimeSpan InterruptionGrace => TimeSpan.FromSeconds(1.5);
    private volatile Session? _session;

    public async Task WatchAsync(Action<Playback?, bool, MediaArt?> publish, CancellationToken stop)
    {
        var manager = await Manager.RequestAsync().AsTask(stop);
        var events = Channel.CreateBounded<bool>(1);
        int metadata = 1;
        void Refresh(bool art)
        {
            if (art) Interlocked.Exchange(ref metadata, 1);
            events.Writer.TryWrite(true);
        }
        void Changed(Manager sender, CurrentSessionChangedEventArgs args) => Refresh(true);
        void Track(Session sender, MediaPropertiesChangedEventArgs args) => Refresh(true);
        void Timeline(Session sender, TimelinePropertiesChangedEventArgs args) => Refresh(false);
        void State(Session sender, PlaybackInfoChangedEventArgs args) => Refresh(false);
        void Detach()
        {
            var old = _session;
            _session = null;
            if (old == null) return;
            old.MediaPropertiesChanged -= Track;
            old.TimelinePropertiesChanged -= Timeline;
            old.PlaybackInfoChanged -= State;
        }

        string title = "", artist = "";
        manager.CurrentSessionChanged += Changed;
        try
        {
            Refresh(true);
            while (await events.Reader.WaitToReadAsync(stop))
            {
                events.Reader.TryRead(out _);
                bool reload = Interlocked.Exchange(ref metadata, 0) == 1;
                var session = reload ? manager.GetCurrentSession() : _session;
                if (session != _session)
                {
                    Detach();
                    if (session != null)
                    {
                        _session = session;
                        session.MediaPropertiesChanged += Track;
                        session.TimelinePropertiesChanged += Timeline;
                        session.PlaybackInfoChanged += State;
                    }
                }
                if (session == null) { publish(null, true, null); continue; }
                MediaArt? art = null;
                try
                {
                    if (reload)
                    {
                        var info = await session.TryGetMediaPropertiesAsync().AsTask(stop);
                        title = info.Title;
                        artist = info.Artist;
                        if (info.Thumbnail != null) art = await ReadCover(info.Thumbnail, stop);
                    }
                    if (Volatile.Read(ref metadata) != 0) continue;
                    var state = session.GetPlaybackInfo();
                    var controls = state.Controls;
                    var time = session.GetTimelineProperties();
                    // Live streams may supply metadata and transport controls without a timeline.
                    var duration = time == null ? 0 : time.EndTime.TotalSeconds - time.StartTime.TotalSeconds;
                    if (duration < 0 || duration >= TimeSpan.MaxValue.TotalSeconds) duration = 0;
                    bool playing = state.PlaybackStatus == Status.Playing;
                    var updated = time?.LastUpdatedTime ?? DateTimeOffset.UtcNow;
                    if (updated.Year < 2000) updated = DateTimeOffset.UtcNow;
                    var position = time == null ? 0 : time.Position.TotalSeconds - time.StartTime.TotalSeconds;
                    var playback = new Playback(title, artist, playing, position,
                        duration, updated, state.PlaybackRate ?? 1, controls.IsPreviousEnabled,
                        controls.IsPlayPauseToggleEnabled || (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled),
                        controls.IsNextEnabled, controls.IsPlaybackPositionEnabled && duration > 0);
                    publish(string.IsNullOrWhiteSpace(title) || state.PlaybackStatus is Status.Closed or Status.Stopped
                        ? null : playback, reload, art);
                    art = null;
                }
                catch (Exception e) when (!stop.IsCancellationRequested)
                {
                    // Apps can disappear between the event and the asynchronous read.
                    System.Diagnostics.Debug.WriteLine(e);
                    publish(null, true, null);
                    Interlocked.Exchange(ref metadata, 1);
                }
                finally { art?.Dispose(); }
            }
        }
        finally
        {
            manager.CurrentSessionChanged -= Changed;
            Detach();
        }
    }

    private static async Task<MediaArt?> ReadCover(IRandomAccessStreamReference reference, CancellationToken stop)
    {
        try
        {
            using var stream = await reference.OpenReadAsync().AsTask(stop);
            var length = stream.Size;
            if (length is 0 or > 8 * 1024 * 1024) return null;
            using var reader = new DataReader(stream);
            var size = await reader.LoadAsync((uint)length).AsTask(stop);
            var data = new byte[size];
            reader.ReadBytes(data);
            return MediaArt.Decode(data);
        }
        catch (Exception) when (!stop.IsCancellationRequested) { return null; }
    }

    public async Task<bool> SendAsync(MediaAction action, double seconds)
    {
        if (_session is not { } session) return false;
        var state = session.GetPlaybackInfo();
        return action switch
        {
            MediaAction.Previous => await session.TrySkipPreviousAsync(),
            MediaAction.Next => await session.TrySkipNextAsync(),
            MediaAction.Seek => await session.TryChangePlaybackPositionAsync(
                (session.GetTimelineProperties().StartTime + TimeSpan.FromSeconds(seconds)).Ticks),
            _ when state.Controls.IsPlayPauseToggleEnabled => await session.TryTogglePlayPauseAsync(),
            _ when state.PlaybackStatus == Status.Playing => await session.TryPauseAsync(),
            _ => await session.TryPlayAsync()
        };
    }
}

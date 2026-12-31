using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// Window lifetime, persistence and media access stay outside the movable player.
internal sealed class MusicHost(MainWindow window, MainViewModel model, Func<IMediaSession> create)
{
    private CancellationTokenSource? _watch;
    private IMediaSession? _source;
    private MusicPlayer? _player;
    private MediaArt? _art;
    private bool _opened;
    private readonly DispatcherTimer _gap = new();

    internal void Attach()
    {
        _gap.Tick += (_, _) =>
        {
            _gap.Stop();
            _player?.Dismiss(Clear);
        };
        window.Opened += (_, _) => { _opened = true; Sync(); };
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == Window.IsVisibleProperty) Sync();
        };
        window.FloatingLayer.SizeChanged += (_, _) => _player?.Place();
        model.PropertyChanged += Changed;
        window.Closed += (_, _) =>
        {
            _opened = false;
            model.PropertyChanged -= Changed;
            Stop();
        };
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(model.Music) or nameof(model.ReducedMotion)) Sync();
    }

    private void Sync()
    {
        if (!_opened || !model.Music.Enabled || model.Music.Desktop == null && (!window.IsVisible || window.WindowState == WindowState.Minimized))
        {
            Stop(animate: _opened && !model.Music.Enabled && !model.ReducedMotion);
            return;
        }
        if (_player != null) Mount();
        if (_watch != null) return;
        _watch = new();
        _source = create();
        _ = Watch(_source, _watch.Token);
    }

    private void Mount()
    {
        window.Desktops.Sync(_player!, null, model.Music.Desktop);
        _player!.Configure(model.Music, model.ReducedMotion);
    }

    private async Task Watch(IMediaSession source, CancellationToken stop)
    {
        void Publish(Playback? state, bool reload, MediaArt? art) => Dispatcher.UIThread.Post(() =>
        {
            if (stop.IsCancellationRequested) { art?.Dispose(); return; }
            if (state == null)
            {
                art?.Dispose();
                if (_player is { IsVisible: true } && source.InterruptionGrace > TimeSpan.Zero)
                {
                    if (!_gap.IsEnabled && !_player.Dismissing)
                    {
                        _gap.Interval = source.InterruptionGrace;
                        _gap.Start();
                    }
                }
                else Clear();
                return;
            }
            _gap.Stop();
            var previous = _art;
            if (reload) _art = art;
            if (_player == null)
            {
                var reset = new MenuItem { Header = "Reset position and unlock", Command = model.ResetMusicPositionCommand };
                var hide = new MenuItem { Header = "Hide music player" };
                hide.Click += (_, _) => model.MusicEnabled = false;
                _player = new MusicPlayer { ContextMenu = new ContextMenu { Items = { reset, hide } } };
                _player.Moved += (x, y) => model.SetMusic(model.Music with { X = x, Y = y });
                _player.DockRequested += dock => model.SetMusic(model.Music with { Docked = dock });
                _player.Command += Send;
                window.MusicSpace.SizeChanged += (_, _) => _player.AlignDock();
                window.TopBar.SizeChanged += (_, _) => _player.AlignDock();
                window.Heading.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TextBlock.ForegroundProperty) _player.AlignDock();
                };
                window.FloatingLayer.Children.Add(_player);
                Mount();
            }
            _player.Update(state, _art);
            if (reload) previous?.Dispose();
        });
        try { await Task.Run(() => source.WatchAsync(Publish, stop), stop); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine(e);
            Publish(null, true, null);
        }
    }

    private async void Send(MediaAction action, double position)
    {
        if (_source is not { } source) return;
        try
        {
            if (await Task.Run(() => source.SendAsync(action, position))) return;
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
        if (source == _source) model.Notice = "The media app couldn't perform this action.";
    }

    private void Stop(bool animate = false)
    {
        _watch?.Cancel();
        _watch?.Dispose();
        _watch = null;
        _source = null;
        _gap.Stop();
        if (animate && _player is { IsVisible: true } && TopLevel.GetTopLevel(_player) is Window { IsVisible: true })
        {
            if (!_player.Dismissing) _player.Dismiss(Clear);
        }
        else Clear();
    }

    private void Clear()
    {
        _gap.Stop();
        _player?.Update(null, null);
        _art?.Dispose();
        _art = null;
    }
}

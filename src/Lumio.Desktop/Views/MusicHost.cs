using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Lumio.Desktop.Services;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

// Window lifetime, persistence and media access stay outside the movable player.
internal sealed class MusicHost(MainWindow window, MainViewModel model, Func<IMediaSession> create)
{
    private CancellationTokenSource? _watch;
    private IMediaSession? _source;
    private MusicPlayer? _player;
    private MediaArt? _art;
    private bool _opened;

    internal void Attach()
    {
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
        if (!_opened || !model.Music.Enabled || !window.IsVisible || window.WindowState == WindowState.Minimized)
        {
            Stop();
            return;
        }
        _player?.Configure(model.Music, model.ReducedMotion);
        if (_watch != null) return;
        _watch = new();
        _source = create();
        _ = Watch(_source, _watch.Token);
    }

    private async Task Watch(IMediaSession source, CancellationToken stop)
    {
        void Publish(Playback? state, bool reload, MediaArt? art) => Dispatcher.UIThread.Post(() =>
        {
            if (stop.IsCancellationRequested) { art?.Dispose(); return; }
            var previous = _art;
            if (reload) _art = art;
            if (_player == null && state != null)
            {
                var reset = new MenuItem { Header = "Reset position and unlock", Command = model.ResetMusicPositionCommand };
                var hide = new MenuItem { Header = "Hide music player" };
                hide.Click += (_, _) => model.MusicEnabled = false;
                _player = new MusicPlayer { ContextMenu = new ContextMenu { Items = { reset, hide } } };
                _player.Moved += (x, y) => model.SetMusic(model.Music with { X = x, Y = y });
                _player.Command += Send;
                window.FloatingLayer.Children.Add(_player);
                _player.Configure(model.Music, model.ReducedMotion);
            }
            _player?.Update(state, _art);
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

    private void Stop()
    {
        _watch?.Cancel();
        _watch?.Dispose();
        _watch = null;
        _source = null;
        _player?.Update(null, null);
        _art?.Dispose();
        _art = null;
    }
}

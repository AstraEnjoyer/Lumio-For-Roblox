using Lumio.Core;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    public MusicOptions Music => Tools.Music;
    internal void SetMusic(MusicOptions options)
    {
        if (options == Music || !SaveTools(Tools with { Music = options })) return;
        RefreshMusic();
    }

    private void RefreshMusic()
    {
        OnPropertyChanged(nameof(Music));
        OnPropertyChanged(nameof(MusicEnabled));
        OnPropertyChanged(nameof(MusicHidePaused));
        OnPropertyChanged(nameof(MusicSpin));
        OnPropertyChanged(nameof(MusicMarquee));
        OnPropertyChanged(nameof(MusicExpanded));
        OnPropertyChanged(nameof(MusicLocked));
        OnPropertyChanged(nameof(MusicSize));
        OnPropertyChanged(nameof(MusicTint));
    }

    [RelayCommand]
    private void ResetMusicPosition() => SetMusic(Music with { X = 1, Y = 1, Locked = false, Docked = false });

    public bool MusicEnabled { get => Music.Enabled; set => SetMusic(Music with { Enabled = value }); }
    public bool MusicHidePaused { get => Music.HidePaused; set => SetMusic(Music with { HidePaused = value }); }
    public bool MusicSpin { get => Music.Spin; set => SetMusic(Music with { Spin = value }); }
    public bool MusicMarquee { get => Music.Marquee; set => SetMusic(Music with { Marquee = value }); }
    public bool MusicExpanded { get => Music.Expanded; set => SetMusic(Music with { Expanded = value }); }
    public bool MusicLocked { get => Music.Locked; set => SetMusic(Music with { Locked = value }); }
    public double MusicSize { get => Music.Size; set => SetMusic(Music with { Size = (int)value }); }
    public double MusicTint { get => Music.Tint; set => SetMusic(Music with { Tint = (int)value }); }
}

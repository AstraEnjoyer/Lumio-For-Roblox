namespace Machy.Core;

public enum ModTarget { Player, Studio, Both }
public sealed record ThemedCursor(int Pointer, int Shift);
public sealed record AssetPack(Guid Id, string Name, ModTarget Target = ModTarget.Player, bool Enabled = true)
{
    public ThemedCursor? Cursor { get; init; }
}
public sealed record GameTime(string Name, long Seconds);
public sealed record Shortcut(long Place, string Name);
public sealed record DesktopPosition(int X, int Y, bool Pinned = true);
public sealed record MusicOptions(bool Enabled = true, bool HidePaused = false,
    bool Marquee = true, bool Expanded = false, bool Locked = false, int Size = 100, int Tint = 75,
    double X = 1, double Y = 1, bool Docked = false, DesktopPosition? Desktop = null);

public enum MeterKind { Performance, Keystrokes, Mouse, Clock, Battery, Weather }
public sealed record HudOptions(bool Grid = true, bool Snap = true, bool Spacing = true, bool RobloxOnly = false);
public sealed record MeterOptions(bool Enabled = false, bool Large = false, bool Locked = false,
    double X = 1, double Y = .5, DesktopPosition? Desktop = null, int Scale = 100,
    bool Solid = false, bool AccentBorder = false, bool TwelveHour = false, string City = "", bool Fahrenheit = false);

public sealed record Toolkit
{
    public Dictionary<string, string> Globals { get; init; } = [];
    public AssetPack[] Packs { get; init; } = [];
    public Shortcut[] Shortcuts { get; init; } = [];
    public string Channel { get; init; } = "LIVE";
    public string StudioBuild { get; init; } = "";
    public string PlayerBuild { get; init; } = "";
    public Dictionary<MeterKind, MeterOptions> Meters { get; init; } = [];
    public HudOptions Hud { get; init; } = new();
    public MusicOptions Music { get; init; } = new();
    public bool MatchCursorTheme { get; init; }
    public string CursorStart { get; init; } = "#FFFFFF";
    public string CursorEnd { get; init; } = "#9577FF";
    public bool ApplyProfile { get; init; } = true;
    public bool ApplyMods { get; init; } = true;
    public bool ConfirmLaunch { get; init; }
    public bool CloseToTray { get; init; } = true;
    public bool Tray { get; init; }
    public bool RotateTheme { get; init; }
    public bool PageInTitle { get; init; }
    public int Backdrop { get; init; }
    public int AcrylicStrength { get; init; } = 45;
    public int MotionBlur { get; init; } = 35;
    public bool CheckUpdates { get; init; }
    public bool TrackTime { get; init; }
    public bool ShowRecent { get; init; } = true;
    public bool Personalize { get; init; } = true;
    public bool DirectPlay { get; init; }
    public Dictionary<DateOnly, long> DailySeconds { get; init; } = [];
    public long Seconds { get; init; }
    public Dictionary<long, GameTime> GameTimes { get; init; } = [];
    public string Font { get; init; } = "";
    public string WindowTitle { get; init; } = "Machy";

    public static bool Identifier(string? value) => value is { Length: > 0 and <= 80 }
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static bool IsColour(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    public bool Valid() => IsColour(CursorStart) && IsColour(CursorEnd) && GameTimes != null
        && GameTimes.All(pair => pair.Key > 0 && pair.Value is { Name.Length: > 0, Seconds: > 0 } && pair.Value.Seconds <= Seconds)
        && DailySeconds != null && DailySeconds.Values.All(seconds => seconds >= 0 && seconds <= Seconds)
        && Hud != null && Meters != null && Meters.All(pair => Enum.IsDefined(pair.Key)
            && pair.Value is { Scale: >= 75 and <= 150, City.Length: <= 80, X: >= 0 and <= 1, Y: >= 0 and <= 1 })
        && Music is { Size: >= 80 and <= 120, Tint: >= 0 and <= 100, X: >= 0 and <= 1, Y: >= 0 and <= 1 }
        && Globals != null && PlayerOptions.Valid(PlayerOptions.Globals, Globals)
        && Packs is { Length: <= 100 } && Packs.All(p => p is { Name.Length: > 0 and <= 100 } && Enum.IsDefined(p.Target)
            && p.Cursor is null or { Pointer: >= 0 and <= 3, Shift: >= 0 and <= 3 })
        && Packs.DistinctBy(p => p.Id).Count() == Packs.Length
        && Shortcuts != null && Shortcuts.All(s => s is { Place: > 0, Name.Length: > 0 and <= 120 })
        && Identifier(Channel) && (StudioBuild == "" || Identifier(StudioBuild)) && (PlayerBuild == "" || Identifier(PlayerBuild))
        && Font is { Length: <= 150 } && Font.IndexOfAny([':', '/', '\\', '#']) < 0
        && WindowTitle is { Length: > 0 and <= 32 } && !WindowTitle.Any(char.IsControl)
        && MotionBlur is >= 0 and <= 100
        && AcrylicStrength is >= 0 and <= 100 && Seconds >= 0 && Backdrop is >= 0 and <= 3;
}

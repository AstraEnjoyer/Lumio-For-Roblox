using Avalonia;
using Avalonia.Controls;
using Machy.Core;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// A session owns the draft, not the live controls. In particular, editing a
// music preview must never create a second media session or undock the player.
internal sealed class HudItem(WidgetDefinition definition, MainViewModel model)
{
    internal WidgetDefinition Definition => definition;
    internal bool Locked => definition.Locked(model);
    internal DesktopPosition? Position { get; set; } = definition.Kind is { } kind
        ? model.Meter(kind) is { Enabled: true } meter ? meter.Desktop : null
        : model.Music.Enabled ? model.Music.Desktop : null;
    internal bool Large { get; set; } = definition.Kind is { } k && model.Meter(k).Large;
    internal int Percent { get; set; } = model.Music.Size;
    internal Size Size => definition.Kind is { } m ? MeterWidget.FaceSize(m, Large) * (model.Meter(m).Scale / 100d)
        : (model.Music.Expanded ? new Size(320, 464) : new Size(366, 84)) * (Percent / 100d);
    internal bool Changed { get; set; }
}

internal sealed class HudSession(MainWindow main, MainViewModel model)
{
    internal readonly List<HudEditor> Editors = [];
    internal readonly HudItem[] Items = WidgetDefinition.All.Select(w => new HudItem(w, model)).ToArray();
    internal HudItem? Selected { get; private set; }
    // Pointer capture belongs to the source HWND. Resume a Shift-drag on
    // whichever display receives the first move after minimizing Machy.
    internal HudItem? PendingPlacement;
    internal HudOptions Options = model.Tools.Hud;
    internal MainWindow Main => main;
    internal MainViewModel Model => model;
    private readonly WindowState _state = main.WindowState;
    private readonly bool _visible = main.IsVisible;

    internal void Start()
    {
        foreach (var window in main.Desktops.Windows) window.RefreshVisibility();
        if (_visible) main.WindowState = WindowState.Minimized;
        main.Screens.Changed += DisplaysChanged;
        DisplaysChanged(null, EventArgs.Empty);
    }

    private void DisplaysChanged(object? sender, EventArgs e)
    {
        // Rebuild just the presentation. Temporary clamping after a display
        // disconnect never becomes a saved move.
        var previous = Editors.ToArray();
        Editors.Clear();
        foreach (var editor in previous) editor.Close();
        foreach (var screen in main.Screens.All.OrderByDescending(s => s.IsPrimary))
            Editors.Add(new HudEditor(this, new(screen.WorkingArea, screen.Scaling)));
        if (Editors.Count == 0) { main.Desktops.EndEdit(); return; }
        foreach (var editor in Editors) editor.Show();
        Refresh();
        var active = At(main.Position);
        active.Activate();
        if (Items.All(i => i.Position == null)) active.ShowLibrary(false);
    }

    internal HudEditor At(PixelPoint point) =>
        Editors.FirstOrDefault(e => e.Display.Area.Contains(point)) ?? Editors[0];

    internal IEnumerable<HudItem> On(HudEditor editor) =>
        Items.Where(i => i.Position is { } p && At(new(p.X, p.Y)) == editor);

    internal void Select(HudItem? item)
    {
        Selected = item;
        Refresh();
    }

    internal void Add(HudEditor editor, HudItem item)
    {
        if (item.Position == null)
        {
            if (item.Locked) return;
            var size = item.Size;
            var area = editor.Display.Size;
            var occupied = On(editor).Select(editor.Face).ToArray();
            var candidates = new[] { new Point(.5, .5), new(.12, .22), new(.88, .22), new(.12, .78), new(.88, .78) };
            var best = candidates.Select(p => editor.Display.Position(
                new((area.Width - size.Width) * p.X, (area.Height - size.Height) * p.Y), size, true))
                .MinBy(p => occupied.Count(r => r.Intersects(editor.Display.Face(p, size).Inflate(12))));
            item.Position = best;
            item.Changed = true;
        }
        Select(item);
        At(new(item.Position!.X, item.Position.Y)).Activate();
    }

    internal void Refresh()
    {
        foreach (var editor in Editors) editor.Refresh();
    }

    internal void Save()
    {
        if (Finishing) return;
        var meters = new Dictionary<MeterKind, MeterOptions>(model.Tools.Meters);
        var music = model.Music;
        foreach (var item in Items.Where(i => i.Changed && !i.Locked && i.Position != null))
        {
            if (item.Definition.Kind is { } kind)
                meters[kind] = model.Meter(kind) with { Enabled = true, Desktop = item.Position, Large = item.Large };
            else music = music with { Enabled = true, Desktop = item.Position, Size = item.Percent, Docked = false };
        }
        if ((Options != model.Tools.Hud || Items.Any(i => i.Changed)) && !model.SaveDesktopLayout(meters, music, Options))
        {
            foreach (var editor in Editors) editor.ShowError(model.Notice);
            return;
        }
        Finish();
    }

    internal bool Finishing { get; private set; }
    internal void Finish()
    {
        if (Finishing) return;
        Finishing = true;
        void Complete()
        {
            if (main.Desktops.Editor == this) main.Desktops.EndEdit();
        }
        if (model.ReducedMotion || Editors.Count == 0) { Complete(); return; }
        var primary = Editors[0];
        foreach (var editor in Editors.ToArray())
        {
            editor.Root.IsHitTestVisible = false;
            editor.Fade(false, editor == primary ? Complete : null);
        }
        // A display disconnect or suspended renderer can stop frame callbacks.
        Avalonia.Threading.DispatcherTimer.RunOnce(Complete, TimeSpan.FromMilliseconds(240));
    }

    internal void Close(bool restore)
    {
        main.Screens.Changed -= DisplaysChanged;
        var windows = Editors.ToArray();
        Editors.Clear();
        foreach (var editor in windows) editor.Close();
        if (!restore || !_visible) return;
        main.WindowState = _state;
        if (_state != WindowState.Minimized) main.Activate();
    }
}

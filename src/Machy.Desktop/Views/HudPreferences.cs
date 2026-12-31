using Avalonia.Controls;
using Machy.Core;

namespace Machy.Desktop.Views;

public sealed class HudPreferences : StackPanel
{
    private readonly CheckBox _grid = new() { Content = "Show grid" };
    private readonly CheckBox _snap = new() { Content = "Snap to grid and guides" };
    private readonly CheckBox _spacing = new() { Content = "Match spacing" };
    private readonly CheckBox _focus = new() { Content = "Show only when Roblox is focused" };
    internal event Action<HudOptions>? Changed;

    public HudPreferences()
    {
        Spacing = 4;
        foreach (var check in new[] { _grid, _snap, _spacing, _focus })
        {
            Children.Add(check);
            check.Click += (_, _) => Changed?.Invoke(new(_grid.IsChecked == true, _snap.IsChecked == true,
                _spacing.IsChecked == true, _focus.IsChecked == true));
        }
        ToolTip.SetTip(_focus, "Hide desktop widgets outside Roblox Player. The editor stays available.");
    }

    internal void Update(HudOptions options)
    {
        _grid.IsChecked = options.Grid;
        _snap.IsChecked = options.Snap;
        _spacing.IsEnabled = options.Snap;
        _spacing.IsChecked = options.Spacing;
        _focus.IsChecked = options.RobloxOnly;
    }
}

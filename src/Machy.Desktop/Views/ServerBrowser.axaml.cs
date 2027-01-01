using System.ComponentModel;
using Machy.Desktop.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Machy.Desktop.Views;

public partial class ServerBrowser : UserControl
{
    private readonly WheelMotion _scroll;
    private ServerBrowserModel? _browser;
    public ServerBrowser()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ServerBrowserModel);
        Loaded += (_, _) => Attach(DataContext as ServerBrowserModel);
        Unloaded += (_, _) => Attach(null);
        SizeChanged += (_, _) => LayoutCards();
        _scroll = new WheelMotion(List, () => _browser?.Expanded == true &&
            TopLevel.GetTopLevel(this) is MainWindow window && window.Classes.Contains("motion"));
        List.ScrollChanged += async (_, e) =>
        {
            if (_browser is { More: true } browser && e.OffsetDelta.Y > 0 &&
                List.ScrollBarMaximum.Y - List.Offset.Y < 300)
                await browser.LoadAsync(true);
        };
    }

    private void Attach(ServerBrowserModel? browser)
    {
        if (_browser == browser) return;
        if (_browser != null) _browser.PropertyChanged -= Changed;
        _scroll.Stop();
        _browser = browser;
        if (browser == null) return;
        browser.PropertyChanged += Changed;
        List.Offset = default;
        LayoutCards();
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ServerBrowserModel.Expanded) or nameof(ServerBrowserModel.Order)
            or nameof(ServerBrowserModel.ExcludeFull))
        {
            _scroll.Stop();
            List.Offset = default;
            LayoutCards();
        }
    }

    private void LayoutCards()
    {
        if (_browser == null) return;
        _browser.Columns = Bounds.Width >= 825 ? 3 : Bounds.Width >= 545 ? 2 : 1;
        List.MaxHeight = _browser.Expanded ? 450 : double.PositiveInfinity;
        List.VerticalScrollBarVisibility = _browser.Expanded ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }
}

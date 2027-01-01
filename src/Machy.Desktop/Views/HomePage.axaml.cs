using Machy.Desktop.ViewModels;
using Machy.Desktop.Expressive;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Machy.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
        Caption.DataContext = null;
        _previewDelay.Tick += (_, _) =>
        {
            _previewDelay.Stop();
            if (_preview is { IsEffectivelyVisible: true, IsPointerOver: true, DataContext: GameCard card } &&
                card == _pendingCard) HoverChanged?.Invoke(card);
            _pendingCard = null;
        };
        Unloaded += (_, _) => CancelPreview();
    }

    internal bool InHistory => History.IsVisible;
    internal event Action<bool>? HistoryRequested;
    internal event Action? HistoryFiltered;
    private GameCard[] _recent = [];
    private int _capacity;

    internal void UpdateRecent(GameCard[] recent, bool narrow)
    {
        var capacity = narrow ? 6 : 8;
        if (ReferenceEquals(_recent, recent) && capacity == _capacity) return;
        Classes.Remove("peeking");
        _recent = recent;
        _capacity = capacity;
        RecentCards.ItemsSource = recent.Length <= capacity ? recent :
            recent.Take(capacity - 1).Cast<object>().Append(new RecentStack(recent[(capacity - 1)..])).ToArray();
        if (InHistory && recent.Length == 0) HistoryRequested?.Invoke(false);
        else if (InHistory) RefreshHistory();
    }

    private void PeekHistory(object? sender, PointerEventArgs e) => Classes.Set("peeking", true);
    private void LeaveHistory(object? sender, PointerEventArgs e) => Classes.Remove("peeking");
    private void OpenHistory(object? sender, RoutedEventArgs e) => HistoryRequested?.Invoke(true);
    private void CloseHistory(object? sender, RoutedEventArgs e) => HistoryRequested?.Invoke(false);
    private void SearchHistory(object? sender, RoutedEventArgs e) => FocusSearch();
    private void FilterHistory(object? sender, TextChangedEventArgs e)
    {
        if (!InHistory) return;
        RefreshHistory();
        HistoryFiltered?.Invoke();
    }

    internal void RefreshHistory()
    {
        if (!InHistory) return;
        var query = HistoryInput.Text?.Trim() ?? "";
        var matches = _recent.Where(c => c.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        if (HistoryCards.ItemsSource is not GameCard[] existing || !existing.SequenceEqual(matches))
            HistoryCards.ItemsSource = matches;
        NoMatches.IsVisible = matches.Length == 0;
    }

    internal void ShowHistory(bool open)
    {
        CancelPreview();
        Classes.Remove("peeking");
        Landing.IsVisible = !open;
        History.IsVisible = open;
        if (open) RefreshHistory();
        else
        {
            HistoryInput.Text = "";
            HistoryCards.ItemsSource = null;
        }
    }

    internal IEnumerable<GameCard> InView(ScrollViewer viewport)
    {
        var bounds = new Rect(viewport.Bounds.Size);
        if (InHistory) yield break;
        if (HasFeature && NearFeature(viewport) && Rotation.Current is { } current) yield return current;
        for (int i = 0; i < DiscoverCards.ItemCount; i++)
        {
            if (DiscoverCards.ContainerFromIndex(i) is { DataContext: GameCard card } tile &&
                tile.TranslatePoint(default, viewport) is { } origin &&
                bounds.Intersects(new Rect(origin, tile.Bounds.Size))) yield return card;
        }
    }

    internal IEnumerable<GameCard> ThumbnailWindow(ScrollViewer viewport, bool preload = true)
    {
        var bounds = new Rect(viewport.Bounds.Size);
        if (NearFeature(viewport) && DataContext is MainViewModel { Browse.Search.Active: false })
            foreach (var card in Rotation.Window(preload)) yield return card;
        foreach (var (list, region) in new[]
        {
            (DiscoverCards, preload ? bounds.Inflate(new Thickness(0, 0, 0, Math.Clamp(bounds.Height, 400, 1100))) : bounds),
            (HistoryCards, preload ? bounds.Inflate(new Thickness(0, 0, 0, 480)) : bounds),
            (RecentCards, preload ? bounds.Inflate(new Thickness(0, 0, 0, 480)) : bounds)
        })
        {
            if (!list.IsEffectivelyVisible) continue;
            for (int i = 0; i < list.ItemCount; i++)
                if (list.ContainerFromIndex(i) is { } tile &&
                    tile.TranslatePoint(default, viewport) is { } origin &&
                    region.Intersects(new Rect(origin, tile.Bounds.Size)))
                {
                    if (tile.DataContext is GameCard card) yield return card;
                    if (tile.DataContext is RecentStack stack)
                    {
                        yield return stack.Front;
                        yield return stack.Middle;
                        if (stack.HasBack) yield return stack.Back;
                    }
                }
        }
    }

    // Use the row layout before transforms so the entrance itself cannot retrigger a card.
    internal void RevealRows(MainWindow window, ScrollViewer viewport, double travel)
    {
        Reveal(RecentCards);
        Reveal(DiscoverCards);

        void Reveal(ItemsControl list)
        {
            if (!list.IsEffectivelyVisible || list.TranslatePoint(default, viewport) is not { } origin ||
                list.ContainerFromIndex(0) is not { } first || first.Bounds.Height <= 0) return;
            var columns = window.Classes.Contains("narrow") ? 3 : 4;
            var height = first.Bounds.Height;
            var firstRow = Math.Max(0, (int)Math.Floor(-origin.Y / height));
            for (int i = firstRow * columns; i < list.ItemCount; i += columns)
            {
                var y = origin.Y + i / columns * height;
                if (y >= viewport.Bounds.Height) break;
                if (y + travel < viewport.Bounds.Height) continue;
                for (int col = 0; col < columns && i + col < list.ItemCount; col++)
                    if (list.ContainerFromIndex(i + col) is { } tile)
                        window.Motion.FlyIn(tile, 45 + col * 42);
            }
        }
    }

    internal HomeStage? Stage { get; private set; }

    internal void UseExpressiveStage()
    {
        Front.Children.Clear();
        Stage = new HomeStage();
        Front.Children.Add(Stage);
        Stage.Winter.Child = SnowScene;
        SnowScene.Width = double.NaN;
        SnowScene.ClearValue(OpacityProperty);
        SnowScene.ClearValue(IsEnabledProperty);
        Stage.Next.Click += (_, _) => StepRequested?.Invoke(1);
        Stage.Previous.Click += (_, _) => StepRequested?.Invoke(-1);
        Stage.Browse.Click += BrowseBelow;
        Stage.Pause.Click += TogglePause;
    }

    internal FeaturedGames Rotation { get; } = new();
    internal bool HasFeature => Stage?.HasFeature ?? Caption.IsVisible;
    internal bool HasStage => Stage != null || HasFeature || Waiting.IsVisible;
    internal bool Interacting => Stage?.Interacting ?? (Previous.IsPressed || Next.IsPressed ||
        Actions.IsPointerOver || Actions.IsKeyboardFocusWithin || Selector.Picker.Flyout?.IsOpen == true);
    internal bool Paused { get; private set; }
    internal event Action<int>? StepRequested;
    internal event Action? BrowseRequested;
    internal event Action<GameCard?>? HoverChanged;
    private readonly DispatcherTimer _previewDelay = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Button? _preview;
    private GameCard? _pendingCard;

    internal void CancelPreview()
    {
        _previewDelay.Stop();
        _pendingCard = null;
        _preview = null;
    }

    private bool NearFeature(ScrollViewer viewport) =>
        !InHistory && viewport.Offset.Y < viewport.Bounds.Height;

    internal void Present(GameCard? card, double height, bool reduced, int direction = 0)
    {
        var visible = card != null;
        var feed = ((MainViewModel)DataContext!).Browse;
        var waiting = !visible && (feed.SupportsCharts || feed.AwaitingFirstPage || Rotation.Current != null || feed.Loading);
        bool loading = waiting && !feed.Offline && (feed.AwaitingFirstPage || feed.Loading ||
            Rotation.Window(true).Any(c => !c.ThumbnailUnavailable));
        if (Stage != null)
        {
            Front.Height = Library.MinHeight = height;
            Stage.Present(card, Rotation, loading, reduced, direction);
            UpdateMeter(reduced);
            return;
        }
        WaitingArt.IsVisible = Waiting.IsVisible = waiting;
        LoadingSlide.IsVisible = loading;
        NoSlide.IsVisible = waiting && !LoadingSlide.IsVisible;
        Unavailable.Text = feed.Offline ? "You’re offline" : "No featured artwork available";
        bool stage = visible || waiting;
        Front.Height = stage ? height : double.NaN;
        SnowScene.Classes.Set("featured", stage);
        Library.MinHeight = stage ? height : 0;
        Caption.DataContext = card;
        Launch.IsVisible = !visible;
        FeatureCopy.Margin = stage ? new Thickness(Rotation.Multiple || waiting ? 64 : 6, 0, 60, 54) : new Thickness(0, 10, 0, 4);
        BrowseGames.IsVisible = stage;
        Caption.IsVisible = PlayFeatured.IsVisible = ViewGame.IsVisible = visible;
        ViewGame.Command = card?.Open;
        PlayFeatured.CommandParameter = card;
        SlideControls.IsVisible = visible && Rotation.Multiple;
        Pause.IsHitTestVisible = Pause.Focusable = !reduced;
        UpdateMeter(reduced);
        if (card != null && DataContext is MainViewModel model)
            SourceLabel.Text = model.Browse.Recent.Contains(card) ? "RECENTLY PLAYED" : model.Browse.Heading.ToUpperInvariant();
    }

    private void PreviewCard(object? sender, PointerEventArgs e)
    {
        if (sender is not Button { DataContext: GameCard card } button) return;
        _previewDelay.Stop();
        _preview = button;
        _pendingCard = card;
        _previewDelay.Start();
    }

    private void LeaveCard(object? sender, PointerEventArgs e)
    {
        if (sender != _preview) return;
        CancelPreview();
        HoverChanged?.Invoke(null);
    }

    private void Step(object? sender, RoutedEventArgs e) => StepRequested?.Invoke(sender == Previous ? -1 : 1);
    private void BrowseBelow(object? sender, RoutedEventArgs e) => BrowseRequested?.Invoke();

    private void TogglePause(object? sender, RoutedEventArgs e)
    {
        Paused = !Paused;
        var label = Paused ? "Resume slideshow" : "Pause slideshow";
        var button = Stage?.Pause ?? Pause;
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        Stage?.SetPaused(Paused);
    }

    private GameCard? _timedCard;
    internal double Progress { get; private set; }

    internal void UpdateMeter(bool reduced, double elapsed = 0)
    {
        if (_timedCard != Rotation.Current || reduced) Progress = 0;
        _timedCard = Rotation.Current;
        Progress = Math.Min(1, Progress + elapsed / 8);
        (Stage?.Meter ?? Meter).Show(Rotation.Count, Rotation.Index, reduced ? 1 : Progress);
    }

    internal void TrackArrows(Point? pointer)
    {
        if (!SlideControls.IsVisible) return;
        SlideNavigation.Track(Previous, Next, pointer);
    }

    public void FocusSearch()
    {
        if (InHistory)
        {
            HistoryInput.Focus();
            HistoryInput.SelectAll();
            return;
        }
        GameInput.Focus();
        GameInput.SelectAll();
        GameInput.BringIntoView(new Rect(0, -36, GameInput.Bounds.Width, GameInput.Bounds.Height + 72));
    }

    private void SearchKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel model) return;
        if (e.Key == Key.Escape) model.Browse.Search.Clear();
        else if (e.Key == Key.Enter) model.Browse.Search.Submit();
        else return;
        e.Handled = true;
    }

    private void ClearSearch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model) model.Browse.Search.Clear();
        GameInput.Focus();
    }
}

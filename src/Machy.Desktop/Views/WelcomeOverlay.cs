using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Machy.Core;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

// Both presentations use a single draft. The tour shows real pages, but the
// profile and game choices only become permanent at the end of the flow.
public abstract class WelcomeOverlay : UserControl
{
    protected enum Stage { Welcome, Identity, Games, Sidebar, Advanced, Settings }

    internal sealed record Fields(WelcomeChrome Chrome, TextBox Nickname, Button Portrait,
        Image Photo, ContentControl DefaultPicture, Panel Choices, Button Previous, Button Continue,
        Button Skip, Button Advance, Border Warning, TextBlock Problem);

    internal Fields Form { get; private set; } = null!;
    protected MainWindow Main => (MainWindow)TopLevel.GetTopLevel(this)!;
    protected MainViewModel Model => (MainViewModel)DataContext!;
    protected Stage Current { get; private set; }
    protected string NameInput => Form.Nickname.Text?.Trim() ?? "";
    private readonly Dictionary<CheckBox, long> _games = [];
    private byte[]? _crop;
    private bool _picking, _closing;

    internal void Connect(Fields form)
    {
        Form = form;
        form.Nickname.TextChanged += (_, _) => UpdateActions();
        form.Nickname.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || !form.Continue.IsEnabled || Current != Stage.Identity) return;
            e.Handled = true;
            Show(Stage.Games);
        };
        form.Portrait.Click += ChoosePicture;
        form.Continue.Click += Next;
        form.Advance.Click += Next;
        form.Previous.Click += Back;
        form.Skip.Click += Skip;
        Loaded += (_, _) =>
        {
            form.Chrome.SizeGlyph.Kind = Main.SizeIcon.Kind;
            form.Nickname.Text = Model.DisplayName;
            Show(Stage.Welcome);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            (form.Photo.Source as Bitmap)?.Dispose();
            form.Photo.Source = null;
        };
    }

    protected abstract void Present(Stage stage);
    protected abstract void Dismiss();
    protected abstract void SelectionChanged(int count);
    protected virtual void PreviewName(string name) { }

    private void Show(Stage stage)
    {
        if (_picking || _closing) return;
        Current = stage;
        Form.Warning.IsVisible = false;
        Form.Chrome.Wordmark.IsVisible = stage < Stage.Sidebar;
        Form.Previous.IsVisible = stage != Stage.Welcome;
        if (stage == Stage.Identity && Form.Photo.Source == null)
        {
            var path = ProfileArt.FileName(Model.ProfileFolder, false);
            if (File.Exists(path))
            {
                try { SetPhoto(new Bitmap(path)); }
                catch (Exception) { Warn("Couldn’t open your picture. You can choose another."); }
            }
        }
        if (stage == Stage.Games && _games.Count == 0) PopulateGames();
        if (stage < Stage.Sidebar) Main.TourShade.IsVisible = false;
        else Main.TourPage(stage switch
        {
            Stage.Sidebar => Section.Home,
            Stage.Advanced => Section.Bootstrapper,
            _ => Section.Settings
        });
        Present(stage);
        UpdateActions();
        if (stage == Stage.Identity) Form.Nickname.Focus();
        else if (stage == Stage.Games)
        {
            // The scroll presenter may only attach the choices at first layout.
            var first = _games.Keys.First(g => g.IsEnabled);
            if (!first.Focus()) first.Loaded += FocusChoice;
        }
        else if (stage >= Stage.Sidebar) Form.Advance.Focus();
        else Form.Continue.Focus();
    }

    private void FocusChoice(object? sender, RoutedEventArgs e)
    {
        var choice = (CheckBox)sender!;
        choice.Loaded -= FocusChoice;
        if (Current == Stage.Games && !_closing) choice.Focus();
    }

    private void PopulateGames()
    {
        foreach (var game in Game.Catalog)
        {
            var pick = new CheckBox
            {
                Content = game.Name, IsChecked = Model.FavouritePlaces.Contains(game.PlaceId),
                Tag = game.Genre switch
                {
                    "Adventure" => "Gem", "Roleplay" => "Home", "Action" => "Bolt", "Horror" => "Moon",
                    "Simulation" => "Box", "Obby" => "Layers", "Fashion" => "Star", _ => "Gamepad"
                },
                Classes = { "pick" }
            };
            AutomationProperties.SetName(pick, game.Name);
            _games.Add(pick, game.PlaceId);
            pick.IsCheckedChanged += (_, _) => UpdateActions();
            Form.Choices.Children.Add(pick);
        }
    }

    private void UpdateActions()
    {
        if (Current == Stage.Games)
        {
            int count = _games.Keys.Count(g => g.IsChecked == true);
            foreach (var pick in _games.Keys) pick.IsEnabled = count < 5 || pick.IsChecked == true;
            Form.Continue.IsEnabled = count is >= 3 and <= 5;
            SelectionChanged(count);
        }
        else
        {
            if (Current == Stage.Identity) PreviewName(NameInput);
            Form.Continue.IsEnabled = Current != Stage.Identity ||
                (!_picking && NameInput.Length > 0 && !NameInput.Any(char.IsControl));
        }
    }

    private void Next(object? sender, RoutedEventArgs e)
    {
        if (_picking || _closing || !Form.Continue.IsEnabled) return;
        if (Current == Stage.Settings) Finish();
        else Show(Current + 1);
    }

    protected void Back(object? sender, RoutedEventArgs e)
    {
        if (Current > Stage.Welcome) Show(Current - 1);
    }

    protected void Skip(object? sender, RoutedEventArgs e) => SkipSetup();

    internal void SkipSetup()
    {
        if (_picking || _closing) return;
        if (Current >= Stage.Sidebar) Finish();
        else
        {
            if (Model.NeedsWelcome && !Model.CompleteWelcome(Model.DisplayName, Model.FavouritePlaces.ToArray()))
            {
                Warn("Couldn’t save setup. Check folder permissions and try again.");
                return;
            }
            CloseTour();
        }
    }

    private void Finish()
    {
        if (_crop != null)
        {
            try { ProfileArt.Save(Model.ProfileFolder, _crop, false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warn("Couldn’t save your picture. Check folder permissions and try again.");
                return;
            }
        }
        var places = _games.Where(pair => pair.Key.IsChecked == true).Select(pair => pair.Value).ToArray();
        if (!Model.CompleteWelcome(NameInput, places))
        {
            Warn("Couldn’t save setup. Check folder permissions and try again.");
            return;
        }
        CloseTour();
    }

    private void CloseTour()
    {
        _closing = true;
        if (Model.ReducedMotion) Main.TourPage(Section.Home, finished: true);
        else
        {
            IsEnabled = false;
            Dismiss();
        }
    }

    private void Warn(string message)
    {
        Form.Problem.Text = message;
        Form.Warning.IsVisible = true;
    }

    private void SetPhoto(Bitmap picture)
    {
        var old = Form.Photo.Source as Bitmap;
        Form.Photo.Source = picture;
        Form.DefaultPicture.IsVisible = false;
        old?.Dispose();
    }

    private async void ChoosePicture(object? sender, RoutedEventArgs e)
    {
        if (_picking || _closing) return;
        _picking = true;
        Form.Warning.IsVisible = false;
        Form.Previous.IsEnabled = Form.Skip.IsEnabled = Form.Portrait.IsEnabled = false;
        UpdateActions();
        try
        {
            var crop = await ProfileArt.ChooseAsync(Main, false);
            if (crop == null || Parent == null) return;
            using var stream = new MemoryStream(crop);
            SetPhoto(new Bitmap(stream));
            _crop = crop;
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException error) { Warn(error.Message); }
        catch (Exception) { Warn("Couldn’t open this picture. Try another image."); }
        finally
        {
            _picking = false;
            Form.Previous.IsEnabled = Form.Skip.IsEnabled = Form.Portrait.IsEnabled = true;
            UpdateActions();
        }
    }
}

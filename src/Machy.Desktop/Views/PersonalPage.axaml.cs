using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Machy.Desktop.Services;
using Machy.Desktop.ViewModels;

namespace Machy.Desktop.Views;

public partial class PersonalPage : UserControl
{
    private MainViewModel? _owner;

    public PersonalPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is not MainViewModel model) return;
            _owner = model;
            BioInput.Text = model.Bio;
            LoadImage(false);
            LoadImage(true);
        };
        Unloaded += (_, e) =>
        {
            SaveBio(this, e);
            _owner = null;
            Clear(Avatar);
            Clear(Cover);
        };
    }

    private void SaveBio(object? sender, RoutedEventArgs e) => _owner?.SaveBio(BioInput.Text ?? "");

    private static void Clear(Image image)
    {
        var old = image.Source as Bitmap;
        image.Source = null;
        old?.Dispose();
    }

    private void LoadImage(bool wide)
    {
        if (_owner == null) return;
        var image = wide ? Cover : Avatar;
        var button = wide ? Landscape : Portrait;
        var path = ProfileArt.FileName(_owner.ProfileFolder, wide);
        Clear(image);
        button.ContextMenu = null;
        if (!wide) Mascot.IsVisible = true;
        if (!File.Exists(path)) return;
        try
        {
            image.Source = new Bitmap(path);
            if (!wide) Mascot.IsVisible = false;
        }
        catch (Exception) { _owner.Notice = "Couldn't open the saved picture. Please choose another."; }
        var reset = new MenuItem { Header = wide ? "Reset background" : "Remove profile picture" };
        reset.Click += (_, _) =>
        {
            try { File.Delete(path); LoadImage(wide); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_owner != null) _owner.Notice = "Couldn't remove the picture. Check folder permissions.";
            }
        };
        button.ContextMenu = new ContextMenu { Items = { reset } };
    }

    private async void ChooseImage(object? sender, RoutedEventArgs e)
    {
        if (_owner is not { } model || TopLevel.GetTopLevel(this) is not { } window) return;
        bool wide = sender == Landscape;
        try
        {
            var crop = await ProfileArt.ChooseAsync(window, wide);
            if (crop == null || _owner != model) return;
            ProfileArt.Save(model.ProfileFolder, crop, wide);
            LoadImage(wide);
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException error) { model.Notice = error.Message; }
        catch (Exception) { model.Notice = "Couldn't save this picture. Try another image or check folder permissions."; }
    }
}

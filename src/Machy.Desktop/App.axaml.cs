using Machy.Core;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Machy.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    internal static MainViewModel CreateMainViewModel()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (!Path.IsPathFullyQualified(local))
            local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var directory = PreferenceStore.DataDirectory(local);
        return new MainViewModel(new PreferenceStore(directory), new Bootstrapper(new ClientSettings(directory)), Discovery.Create());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
#if DEBUG || MACHY_EXPRESSIVE_PREVIEW
            var window = new MainWindow(lifetime.Args?.Contains("--expressive-preview") == true);
#else
            var window = new MainWindow();
#endif
            window.ConfigureDesktop();
            lifetime.MainWindow = window;
            _ = InstanceActivation.ListenAsync(
                () => Avalonia.Threading.Dispatcher.UIThread.Post(window.ShowWindow), window.Lifetime);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

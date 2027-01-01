using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Machy.Desktop.ViewModels;

// Adding a Section includes it in the sidebar, search and theme previews.
public enum Section { Home, Profiles, Graphics, Customize, QuickPlay, Statistics, Widgets, Bootstrapper, Deployment, Mods, FastFlags, GlobalSettings, Integrations, Activity, Profile, Settings, About }

public sealed partial class NavigationItem(Section section, Action<Section> navigate) : ObservableObject
{
    private static readonly Section[] Ordered = Enum.GetValues<Section>()
        .OrderBy(IsFooter).ToArray();

    public static IReadOnlyList<Section> Pages => Ordered;
    public static int Distance(Section from, Section to) =>
        Array.IndexOf(Ordered, to) - Array.IndexOf(Ordered, from);

    public static bool Advanced(Section page) => page is >= Section.Bootstrapper and <= Section.Activity;
    public static string Label(Section page) => page switch
    {
        Section.GlobalSettings => "Global settings",
        Section.QuickPlay => "Quick Play",
        _ => page.ToString()
    };

    public static bool IsFooter(Section page) => page is Section.Profile or Section.Settings or Section.About;

    public Section Page { get; } = section;
    public string Title => Page == Section.About ? "About Machy" : Label(Page);
    public bool OpensMenu => Page == Section.Settings;
    public string Icon => Page switch
    {
        Section.Home => "Home",
        Section.Profiles => "Layers",
        Section.Graphics => "Monitor",
        Section.Customize => "Gem",
        Section.QuickPlay => "Bolt",
        Section.Bootstrapper => "Box",
        Section.Deployment => "Globe",
        Section.Mods => "Layers",
        Section.FastFlags => "Bolt",
        Section.GlobalSettings => "Sliders",
        Section.Integrations => "Pulse",
        Section.Statistics => "Chart",
        Section.Widgets => "Widgets",
        Section.Activity => "History",
        Section.Profile => "Players",
        Section.Settings => "Settings",
        Section.About => "Info",
        _ => "Star"
    };
    public IRelayCommand Select { get; } = new RelayCommand(() => navigate(section));
    [ObservableProperty] private bool _selected = section == Section.Home;
}

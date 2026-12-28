using Avalonia.Controls;
using Avalonia.Input;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

public partial class ExperiencePage : UserControl
{
    private readonly SlideNavigation _slides = new();

    public ExperiencePage() => this.LoadOnFirstShow(() =>
    {
        InitializeComponent();
        _slides.Attach(SlideControls);
        SlideControls.PointerMoved += (_, e) => SlideNavigation.Track(Previous, Next, e.GetPosition(SlideControls));
        SlideControls.PointerExited += (_, _) => SlideNavigation.Track(Previous, Next, null);
    });

    internal bool SlideWheel(PointerWheelEventArgs e)
    {
        if (DataContext is not ExperienceViewModel { HasGallery: true } game || !Artwork.IsPointerOver) return false;
        return _slides.Wheel(e, direction =>
            (direction > 0 ? game.NextImageCommand : game.PreviousImageCommand).Execute(null));
    }

    internal void Enter()
    {
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        window.Motion.FlyIn(Actions, 0);
        window.Motion.FlyIn(Artwork, 40);
        window.Motion.FlyIn(GameTitle, 105);
        window.Motion.FlyIn(Creator, 135);
        window.Motion.FlyIn(PlaySlot, 170);
        window.Motion.FlyIn(Stats, 185);
        window.Motion.FlyIn(ServerSlot, 210);
        window.Motion.FlyIn(AboutGame, 245);
        window.Motion.FlyIn(Dates, 285);
    }
}

using System.Numerics;
using Avalonia.Controls;

namespace Machy.Desktop.Expressive;

public partial class WidgetHeader : UserControl
{
    private readonly SpringValue _fill;
    private readonly Vector2[] _outline = new Vector2[Contours.Segments * 3];

    public WidgetHeader()
    {
        InitializeComponent();
        var start = Contours.Eligible.Single(s => s.Name == "Cookie9Sided");
        var end = Contours.Eligible.Single(s => s.Name == "Clover4Leaf");
        _fill = new(this, 19, progress =>
        {
            for (int i = 0; i < _outline.Length; i++)
                _outline[i] = Vector2.Lerp(start.Points[i], end.Points[i], (float)progress);
            Bloom.SetOutline(_outline);
            Bloom.Angle = -10 + 240 * progress;
        });
        SizeChanged += (_, e) =>
        {
            Illustration.Width = Math.Clamp(e.NewSize.Width * .44, 120, 392);
            Illustration.IsVisible = e.NewSize.Width >= 590;
            Title.FontSize = e.NewSize.Width < 720 ? 35 : 46;
        };
    }

    internal void Update(int active, int total, bool motion)
    {
        Count.Text = $"{active} of {total} enabled";
        double next = (double)active / total;
        if (next != _fill.Target || !motion || !IsLoaded) _fill.Move(next, motion);
    }
}

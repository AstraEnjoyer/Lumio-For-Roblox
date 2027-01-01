using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Machy.Core;
using Machy.Desktop.Expressive;
using Machy.Desktop.ViewModels;
using Machy.Desktop.Views;

namespace Machy.Tests;

public class ExpressiveMotionTests
{
    [AvaloniaFact]
    public void IndicatorContrastsWithRailAndGlyphAcrossThemes()
    {
        static Color ColorOf(IBrush brush) => ((ISolidColorBrush)brush).Color;
        static double Contrast(Color a, Color b)
        {
            double ratio = (MainWindow.Luminance(a) + .05) / (MainWindow.Luminance(b) + .05);
            return Math.Max(ratio, 1 / ratio);
        }
        foreach (var family in ThemeFamily.All)
        foreach (var dark in new[] { false, true })
        foreach (var accent in HighlightChoice.Palette)
        {
            var palette = dark ? family.Dark : family.Light;
            var ink = ColorOf(palette.Ink);
            bool mono = family.Name == ColourScheme.Mono;
            var roles = new Dictionary<string, IBrush>();
            ExpressivePreview.AddRoles(roles, ColorOf(palette.Surface), mono ? ink : Color.Parse(accent.Colour),
                mono ? ink : Color.Parse(dark ? accent.Dark : accent.Light));
            var fill = ColorOf(roles["ExpressiveIndicator"]);
            Assert.True(Contrast(fill, ColorOf(roles["ExpressiveRail"])) >= 3);
            Assert.True(Contrast(fill, ink) >= 3);
            Assert.True(Contrast(ColorOf(roles["ExpressivePrimary"]), ColorOf(roles["ExpressiveOnPrimary"])) >= 4.5);
        }
    }

    [Fact]
    public void NestedCornersBlendAndClampToTheShorterSide()
    {
        Assert.Equal(16, SurfaceGeometry.NestedRadius(24, 8, 20, 60).TopLeft);
        Assert.Equal(12, SurfaceGeometry.NestedRadius(24, 16, 20, 60).TopLeft);
        Assert.Equal(16, SurfaceGeometry.NestedRadius(24, 39, 20, 60).TopLeft);
        Assert.Equal(20, SurfaceGeometry.NestedRadius(24, 48, 20, 60).TopLeft);
        Assert.Equal(9, SurfaceGeometry.NestedRadius(24, 8, 20, 18).TopLeft);
    }

    private sealed class Draws(params int[] values) : Random
    {
        private int _index;
        public override int Next(int maxValue)
        {
            Assert.Equal(Contours.Eligible.Length - (_index == 0 ? 0 : 1), maxValue);
            return values[_index++];
        }
    }

    [Fact]
    public void EveryDrawExceptTheLastTargetIsEquallyReachable()
    {
        // Exhaust the random input space. Sampling repeatedly can hide a biased mapping.
        int count = Contours.Eligible.Length;
        Assert.True(count >= 2);
        for (int first = 0; first < count; first++)
        {
            var targets = new HashSet<int> { first };
            for (int draw = 0; draw < count - 1; draw++)
            {
                var rail = new RailMotion(new Draws(first, draw));
                Assert.Equal(first, rail.TargetIndex);
                rail.Select();
                Assert.InRange(rail.TargetIndex, 0, count - 1);
                Assert.True(targets.Add(rail.TargetIndex));
            }
        }
    }

    [Fact]
    public void ReversingMidFlightPreservesTravelSpinAndContourVelocity()
    {
        var rail = new RailMotion(new Draws(0, 0, 0, 0));
        rail.Move(40, false, false);
        rail.Select();
        rail.Move(400, true, true);
        rail.Advance(.04);
        Assert.True(rail.Rotation > 0 && rail.Spin > 0);
        var before = rail.Outline.ToArray();
        const double dt = .0001;
        rail.Advance(dt);
        var current = rail.Outline.ToArray();
        int i = Enumerable.Range(0, current.Length).MaxBy(j => Vector2.DistanceSquared(before[j], current[j]));
        var delta = current[i] - before[i];
        Assert.True(delta.Length() > 1e-5);

        // The new row is above the last target but still below the moving marker.
        Assert.True(rail.Position < 240);
        var state = (rail.Position, rail.Velocity, rail.Rotation, rail.Spin);
        rail.Select();
        Assert.Equal(0, rail.TargetIndex);
        rail.Move(240, true, true);
        Assert.True(rail.RotationTarget < rail.Rotation);
        Assert.Equal(state, (rail.Position, rail.Velocity, rail.Rotation, rail.Spin));
        Assert.Equal(current, rail.Outline);
        rail.Advance(dt);
        Assert.True(Vector2.Distance(delta, rail.Outline[i] - current[i]) < delta.Length() * .05f);
        rail.Advance(.1);
        Assert.True(rail.Spin < 0);

        rail.Select();
        Assert.Equal(1, rail.TargetIndex);
        rail.Move(280, true, true);
        Assert.True(rail.RotationTarget > rail.Rotation);
        rail.Advance(1);
        Assert.False(rail.Moving);
        Assert.Equal(280, rail.Position);
        Assert.Equal(Contours.Eligible[1].Points, rail.Outline);
    }

    [Fact]
    public void ElapsedTimeControlsProgressAndReducedMotionSettlesImmediately()
    {
        var slow = new RailMotion(new Draws(0, 0));
        var fast = new RailMotion(new Draws(0, 0));
        foreach (var rail in new[] { slow, fast })
        {
            rail.Move(150, false, false);
            rail.Select();
            rail.Move(20, true, true);
        }
        slow.Advance(.125);
        for (int i = 0; i < 30; i++) fast.Advance(1d / 240);
        Assert.Equal(slow.Position, fast.Position, 8);
        Assert.Equal(slow.Rotation, fast.Rotation, 8);
        Assert.True(slow.Outline.Zip(fast.Outline, Vector2.Distance).Max() < 1e-5);
        fast.Move(90, false, false);
        Assert.False(fast.Moving);
        Assert.Equal(90, fast.Position);
        Assert.Equal(0, fast.Velocity);
        Assert.Equal(0, fast.Spin);
        Assert.Equal(slow.RotationTarget, fast.Rotation);
        Assert.Equal(Contours.Eligible[fast.TargetIndex].Points, fast.Outline);
    }

    [Fact]
    public void ClosedCurvesLeaveRoomForTheUprightIconAtAnyRotation()
    {
        foreach (var (_, points) in Contours.Eligible)
        {
            Assert.Equal(Contours.Segments * 3, points.Length);
            var start = points[^1];
            for (int i = 0; i < points.Length; i += 3)
            {
                for (int j = 1; j <= 8; j++)
                {
                    float t = j / 8f, s = 1 - t;
                    var p = start * (s * s * s) + points[i] * (3 * t * s * s)
                        + points[i + 1] * (3 * t * t * s) + points[i + 2] * (t * t * t);
                    Assert.InRange(p.Length(), .65f, 1.001f);
                }
                start = points[i + 2];
            }
        }
    }
}

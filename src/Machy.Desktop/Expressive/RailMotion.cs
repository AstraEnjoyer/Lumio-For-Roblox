using System.Numerics;

namespace Machy.Desktop.Expressive;

internal sealed class RailMotion(Random random)
{
    private static Vector2[] Shape(int index) => Contours.Eligible[index].Points;
    internal int TargetIndex { get; private set; } = random.Next(Contours.Eligible.Length);
    internal Vector2[] Outline { get; } = new Vector2[Contours.Segments * 3];
    private readonly Vector2[] _speed = new Vector2[Contours.Segments * 3];
    internal double Position { get; private set; }
    internal double Destination { get; private set; }
    internal double Rotation { get; private set; }
    internal double RotationTarget { get; private set; }
    internal double Velocity { get; private set; }
    internal double Spin { get; private set; }
    internal bool Moving { get; private set; }
    private double _elapsed;

    // Only a committed change consumes randomness, even when frames are skipped.
    // Draw in a range one smaller and skip the previous target without retries.
    internal void Select()
    {
        int draw = random.Next(Contours.Eligible.Length - 1);
        TargetIndex = draw < TargetIndex ? draw : draw + 1;
    }

    internal void Move(double center, bool turn, bool animate)
    {
        if (turn && center != Destination)
        {
            // A positive angle turns clockwise in screen coordinates. Use the
            // last selected row for direction even during a rapid reversal.
            double distance = center - Destination;
            RotationTarget = Rotation + Math.CopySign(64 + Math.Min(66, Math.Abs(distance) * .18), distance);
        }
        Destination = center;
        _elapsed = 0;
        Moving = true;
        if (!animate) Settle();
    }

    internal void Settle()
    {
        Position = Destination;
        Rotation = RotationTarget;
        Spin = Velocity = 0;
        Shape(TargetIndex).CopyTo(Outline, 0);
        Array.Clear(_speed);
        Moving = false;
    }

    internal void Advance(double seconds)
    {
        if (!Moving || seconds <= 0) return;
        _elapsed += seconds;
        if (_elapsed >= .65) { Settle(); return; }
        (Position, Velocity) = new Spring(26, seconds).Step(Position, Velocity, Destination);
        (Rotation, Spin) = new Spring(21, seconds).Step(Rotation, Spin, RotationTarget);
        var spring = new Spring(23, seconds);
        var goal = Shape(TargetIndex);
        for (int i = 0; i < Outline.Length; ++i)
            (Outline[i], _speed[i]) = spring.Step(Outline[i], _speed[i], goal[i]);
    }

    // Exact critically damped solution. Derive coefficients once per tick,
    // retaining velocity for every Bézier handle when the target changes.
    private readonly struct Spring(double frequency, double dt)
    {
        private readonly double _decay = Math.Exp(-frequency * dt);

        internal (double, double) Step(double value, double speed, double target)
        {
            double offset = value - target;
            double slope = speed + frequency * offset;
            return (target + (offset + dt * slope) * _decay, (speed - frequency * dt * slope) * _decay);
        }

        internal (Vector2, Vector2) Step(Vector2 value, Vector2 speed, Vector2 target)
        {
            var offset = value - target;
            var slope = speed + (float)frequency * offset;
            return (target + (offset + (float)dt * slope) * (float)_decay,
                (speed - (float)(frequency * dt) * slope) * (float)_decay);
        }
    }
}

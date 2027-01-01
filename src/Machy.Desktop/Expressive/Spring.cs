using System.Numerics;

namespace Machy.Desktop.Expressive;

// Exact critically damped solution. Derive coefficients once per tick,
// retaining velocity when the target changes.
internal readonly struct Spring(double frequency, double dt)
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

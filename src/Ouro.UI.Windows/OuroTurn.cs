// Core's Turn (vendor/core/ouro-turn.mts, a preview): things laid out round a centre and turned until one comes to rest at the top. Where each thing sits, how
// a turning finger is followed, where a flick comes to rest and which thing is then on top. It is core's rule in C#, and passes vendor/core/turn.cases.json;
// the drawing, the input and the tick are OuroRing's. Angles are degrees clockwise from the top, with y growing down; a rotation is how far the whole ring
// has turned and isn't kept within a circle. Times are seconds, speeds degrees a second.

namespace Ouro.UI.Windows;

/// <summary>The spring that settles a ring: SwiftUI's response, in seconds, and damping fraction.</summary>
public readonly record struct OuroTurnSpring(double Response, double Damping);

/// <summary>What makes a turn feel as it does. A ring may give its own; <see cref="OuroTurn.Defaults"/> is core's.</summary>
/// <param name="Friction">The share of its speed a coasting ring still has after one second.</param>
/// <param name="Fastest">The fastest a flick can send it.</param>
/// <param name="Slowest">At this speed or slower it stops coasting and settles on a stop.</param>
/// <param name="HeldFor">A finger that has rested this long before it lifts isn't a flick.</param>
/// <param name="TapWithin">A touch that moved less than this, in effective pixels, is a tap.</param>
/// <param name="Spring">The spring that settles it, from rest.</param>
/// <param name="ReducedFor">Under reduced motion it eases to its stop in this many seconds instead.</param>
public readonly record struct OuroTurnSettings(double Friction, double Fastest, double Slowest, double HeldFor, double TapWithin, OuroTurnSpring Spring, double ReducedFor);

/// <summary>A ring under a finger: how far it has turned, how fast it's going, and the finger's last angle and when that was.</summary>
public readonly record struct OuroTurning(double Rotation, double Speed, double Angle, double At);

/// <summary>Where a released ring goes: it coasts for <see cref="CoastFor"/> seconds to <see cref="StopsAt"/>, then settles on <see cref="Rest"/>.</summary>
public readonly record struct OuroTurnRelease(double Rest, double StopsAt, double CoastFor);

/// <summary>Core's Turn rule.</summary>
public static class OuroTurn
{
    /// <summary>Core's <c>TURN</c>.</summary>
    public static readonly OuroTurnSettings Defaults = new(0.18, 2400, 40, 0.08, 8, new(0.38, 0.55), 0.15);

    // Halves go away from zero, as Swift's rounded() does, so every kit settles a tie the same way.
    // Core's own sum, not Math.Round, which settles 0.49999999999999994 the other way.
    private static double Round(double value) => Math.Sign(value) * Math.Floor(Math.Abs(value) + 0.5) + 0.0;

    private static int Wrap(double index, int count) => (int)(((index % count) + count) % count);

    // The same angle, as the short way round: from -180 to 180.
    private static double Short(double angle) => angle - 360 * Round(angle / 360);

    /// <summary>Where thing <paramref name="index"/> of <paramref name="count"/> sits: its angle, and its offset from the centre on a ring of radius 1.</summary>
    public static (double Angle, double X, double Y) Place(int index, int count)
    {
        var angle = index * 360.0 / count;
        var turn = angle * Math.PI / 180;
        return (angle, Math.Sin(turn), -Math.Cos(turn));
    }

    /// <summary>The angle of a point, given as its offset from the centre.</summary>
    public static double AngleOf(double x, double y) => Math.Atan2(x, -y) * 180 / Math.PI;

    /// <summary>The thing at the top of a ring turned this far.</summary>
    public static int OnTop(double rotation, int count) => Wrap(Round(-rotation * count / 360), count);

    /// <summary>The thing under a finger at <paramref name="angle"/>, on a ring turned this far.</summary>
    public static int Under(double angle, double rotation, int count) => Wrap(Round((angle - rotation) * count / 360), count);

    /// <summary>The rotation nearest this one that has a thing exactly at the top.</summary>
    public static double NearestStop(double rotation, int count) => Round(rotation * count / 360) * 360 / count + 0.0;

    /// <summary>The rotation that puts thing <paramref name="index"/> at the top, the short way round from where the ring is.</summary>
    public static double StopFor(int index, double rotation, int count) => NearestStop(rotation + Short(-index * 360.0 / count - rotation), count);

    /// <summary>A finger lands on the ring, which stops where it is.</summary>
    public static OuroTurning Grab(double rotation, double angle, double at) => new(rotation, 0, angle, at);

    /// <summary>
    /// The finger moves to <paramref name="angle"/>. The ring turns with it, and its speed is averaged over time and not per report, so a screen that reports a
    /// finger 60, 120 or 240 times a second gives the same speed: after a sixtieth of a second, 0.6 of the old speed is left.
    /// </summary>
    public static OuroTurning Follow(OuroTurning turning, double angle, double at)
    {
        var moved = Short(angle - turning.Angle);
        var time = Math.Max(at - turning.At, 1.0 / 240);
        var kept = Math.Pow(0.6, time * 60);
        return new(turning.Rotation + moved, turning.Speed * kept + moved / time * (1 - kept), angle, at);
    }

    /// <summary>The finger lifts at <paramref name="at"/>. A finger that had rested, or a person who asked for less motion, gets no coast.</summary>
    public static OuroTurnRelease Release(OuroTurning turning, double at, int count, bool reduced = false, OuroTurnSettings? settings = null)
    {
        var s = settings ?? Defaults;
        var speed = Math.Min(Math.Abs(turning.Speed), s.Fastest);
        var flicked = !reduced && at - turning.At <= s.HeldFor && speed > s.Slowest;
        var coastFor = flicked ? Math.Log(s.Slowest / speed) / Math.Log(s.Friction) : 0;
        var stopsAt = Coast(turning.Rotation, turning.Speed, coastFor, s);
        return new(NearestStop(stopsAt, count), stopsAt, coastFor);
    }

    /// <summary>How far a ring let go at <paramref name="rotation"/> and <paramref name="speed"/> has turned after <paramref name="time"/> seconds of coasting.</summary>
    public static double Coast(double rotation, double speed, double time, OuroTurnSettings? settings = null)
    {
        var s = settings ?? Defaults;
        var start = Math.Clamp(speed, -s.Fastest, s.Fastest);
        return rotation + start * (Math.Pow(s.Friction, time) - 1) / Math.Log(s.Friction);
    }

    /// <summary>How fast a ring let go at <paramref name="speed"/> turns after <paramref name="time"/> seconds of coasting.</summary>
    public static double CoastSpeed(double speed, double time, OuroTurnSettings? settings = null)
    {
        var s = settings ?? Defaults;
        return Math.Clamp(speed, -s.Fastest, s.Fastest) * Math.Pow(s.Friction, time);
    }

    /// <summary>
    /// Where a ring at <paramref name="from"/>, turning at <paramref name="speed"/>, is on the settings' spring to <paramref name="to"/> after
    /// <paramref name="time"/> seconds, and how fast it is turning. It is the exact solution, so it doesn't depend on the frame rate.
    /// </summary>
    public static (double Rotation, double Speed) Spring(double from, double to, double speed, double time, OuroTurnSettings? settings = null)
    {
        var (response, damping) = (settings ?? Defaults).Spring;
        var omega = 2 * Math.PI / response;
        var offset = from - to;
        if (damping >= 1)
        {
            var rate = speed + omega * offset;
            var fade = Math.Exp(-omega * time);
            return (to + (offset + rate * time) * fade, (rate - omega * (offset + rate * time)) * fade);
        }
        var damped = omega * Math.Sqrt(1 - damping * damping);
        var sine = (speed + damping * omega * offset) / damped;
        var decay = Math.Exp(-damping * omega * time);
        var (sin, cos) = Math.SinCos(damped * time);
        return (to + decay * (offset * cos + sine * sin), decay * ((sine * damped - damping * omega * offset) * cos - (offset * damped + damping * omega * sine) * sin));
    }

    /// <summary>Where a ring easing from <paramref name="from"/> to <paramref name="to"/> under reduced motion is after <paramref name="time"/> seconds.</summary>
    public static double Ease(double from, double to, double time, OuroTurnSettings? settings = null)
    {
        var t = Math.Clamp(time / (settings ?? Defaults).ReducedFor, 0, 1);
        return from + (to - from) * (1 - (1 - t) * (1 - t));
    }

    /// <summary>Whether a spring this near its stop, in degrees, and this slow, in degrees a second, has come to rest.</summary>
    public static bool AtRest(double rotation, double to, double speed) => Math.Abs(rotation - to) < 0.05 && Math.Abs(speed) < 1;
}

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// The C# port of core's Turn rule (src/Ouro.UI.Windows/OuroTurn.cs) against the cases every kit's copy passes, vendored from the core release
/// (core-provenance.json), within the tolerance they give.
/// </summary>
public class TurnTests
{
    private static string Cases([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "vendor", "core", "turn.cases.json"));

    // What the rule gives for a case, by the names core's runTurnCase gives them.
    private static Dictionary<string, double> Run(string what, JsonObject given)
    {
        double N(string name) => given[name]!.GetValue<double>();
        int I(string name) => (int)N(name);
        switch (what)
        {
            case "place":
                var (angle, x, y) = OuroTurn.Place(I("index"), I("count"));
                return new() { ["angle"] = angle, ["x"] = x, ["y"] = y };
            case "angleOf":
                return new() { ["angle"] = OuroTurn.AngleOf(N("x"), N("y")) };
            case "onTop":
                return new() { ["index"] = OuroTurn.OnTop(N("rotation"), I("count")) };
            case "under":
                return new() { ["index"] = OuroTurn.Under(N("angle"), N("rotation"), I("count")) };
            case "stopFor":
                return new() { ["rotation"] = OuroTurn.StopFor(I("index"), N("rotation"), I("count")) };
            case "drag":
                var finger = given["finger"]!.AsArray().Select(r => (At: r![0]!.GetValue<double>(), Angle: r[1]!.GetValue<double>())).ToList();
                var turning = OuroTurn.Grab(N("rotation"), finger[0].Angle, finger[0].At);
                foreach (var (at, to) in finger.Skip(1)) turning = OuroTurn.Follow(turning, to, at);
                var release = OuroTurn.Release(turning, N("lifts"), I("count"), given["reduced"]?.GetValue<bool>() == true);
                return new()
                {
                    ["rotation"] = turning.Rotation, ["speed"] = turning.Speed, ["coastFor"] = release.CoastFor, ["stopsAt"] = release.StopsAt,
                    ["rest"] = release.Rest, ["index"] = OuroTurn.OnTop(release.Rest, I("count")),
                };
            default:
                throw new ArgumentException($"no such operation: {what}");
        }
    }

    [Fact]
    public void Every_case_core_ships_gives_what_it_says_within_its_tolerance()
    {
        var vector = OuroJson.Read(File.ReadAllText(Cases()))!;
        var tolerance = vector["tolerance"]!.GetValue<double>();
        var cases = vector["cases"]!.AsArray();
        Assert.True(cases.Count >= 20, $"only {cases.Count} cases");
        Assert.All(cases, c =>
        {
            var got = Run(c!["do"]!.GetValue<string>(), c["with"]!.AsObject());
            var want = c["expect"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<double>());
            var wrong = want.Keys.Union(got.Keys)
                .Where(k => !(Math.Abs(got.GetValueOrDefault(k, double.NaN) - want.GetValueOrDefault(k, double.NaN)) <= tolerance))
                .Select(k => $"{k}: {got.GetValueOrDefault(k, double.NaN)} where the case says {want.GetValueOrDefault(k, double.NaN)}");
            Assert.True(!wrong.Any(), $"{c["why"]}: {string.Join("; ", wrong)}");
        });
    }

    [Fact]
    public void The_spring_settles_on_its_stop_and_the_ease_is_there_in_its_time()
    {
        var (from, to, speed, t) = (37.0, 0.0, -300.0, 0.0);
        while (t < 3 && !OuroTurn.AtRest(from, to, speed))
        {
            t += 1 / 60.0;
            (from, speed) = OuroTurn.Spring(37, 0, -300, t);
        }
        Assert.True(OuroTurn.AtRest(from, to, speed), $"still at {from}, at {speed} a second, after {t} s");
        Assert.InRange(t, 0.3, 2);
        Assert.Equal(-72, OuroTurn.Ease(0, -72, OuroTurn.Defaults.ReducedFor), 9);
        Assert.Equal(-72, OuroTurn.Ease(0, -72, 1), 9);
    }

    [Fact]
    public void A_coast_slows_to_the_slowest_speed_where_release_says_it_stops()
    {
        var turning = new OuroTurning(0, 900, 0, 1);
        var release = OuroTurn.Release(turning, 1, 6);
        Assert.Equal(OuroTurn.Defaults.Slowest, OuroTurn.CoastSpeed(900, release.CoastFor), 6);
        Assert.Equal(release.StopsAt, OuroTurn.Coast(0, 900, release.CoastFor), 6);
    }
}

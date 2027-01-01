using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// Core's shared action report cases (vendor/core/action-reports.cases.json), replayed on this kit's own <see cref="OuroReports"/>. Each
/// prints <c>piece action-reports/&lt;id&gt;: pass</c>, <c>FAIL</c> or <c>missing</c>, as standard/hx/action-reports.md in ouro-ui-core asks.
/// </summary>
[Collection("reports")]
public class ReportsCaseTests
{
    public static TheoryData<string> Ids => new(ReportsReplay.Cases().Select(c => c.Key));

    [Theory, MemberData(nameof(Ids))]
    public async Task Every_shared_case(string id)
    {
        var test = ReportsReplay.Cases()[id];
        if (ReportsReplay.StatesIn(test).Any(state => ReportsReplay.State(state) is null))
        {
            Console.WriteLine($"piece action-reports/{id}: missing");
            return;
        }
        List<string> differences = [];
        try
        {
            differences.AddRange(await ReportsReplay.Differences(test));
            if (id == ReportsWatch.Case) differences.AddRange(await ReportsWatch.Left("replay"));
        }
        catch (Exception e)
        {
            differences.Add(e.ToString());
        }
        Console.WriteLine($"piece action-reports/{id}: {(differences.Count == 0 ? "pass" : "FAIL")}");
        Assert.True(differences.Count == 0, $"{test["why"]}\n{string.Join("\n", differences)}");
    }

    [Fact]
    public async Task The_watch_on_nothing_plugged_in_sees_what_is_sent_and_stored()
    {
        var left = await ReportsWatch.Left("leak");
        Assert.Contains("sent: System.Net.Sockets ConnectStart", left);
        Assert.Contains("sent: System.Net.Sockets datagrams-sent", left);
        foreach (var place in ReportsWatch.Places) Assert.Contains(left, line => line.StartsWith("stored: ", StringComparison.Ordinal) && line.EndsWith($"{place}.leak", StringComparison.Ordinal));
    }
}

/// <summary>Runs a shared case's steps on <see cref="OuroReports"/>, with a clock that moves only when the case says so.</summary>
internal static class ReportsReplay
{
    /// <summary>The ways to wrap an action, one per overload of <c>ReportAction</c>.</summary>
    private enum Form { Answers, AnswersLater, Ends, EndsLater }

    private sealed class HeldClock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref now);
        public void Pass(double ms) => Interlocked.Add(ref now, (long)Math.Round(ms * TimeSpan.TicksPerMillisecond));
    }

    private static string CasesFile([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "vendor", "core", "action-reports.cases.json");

    internal static Dictionary<string, JsonNode> Cases() =>
        JsonNode.Parse(File.ReadAllText(CasesFile()))!["cases"]!.AsArray().ToDictionary(c => c!["id"]!.GetValue<string>(), c => c!);

    /// <summary>The Ouro Action states a case needs.</summary>
    internal static IEnumerable<string> StatesIn(JsonNode test) => test["do"]!.GetValue<string>() switch
    {
        "state" => [test["with"]!["state"]!.GetValue<string>()],
        "replay" => test["with"]!["steps"]!.AsArray().Select(step => step!["ends"]).OfType<JsonObject>().Select(ends => ends["state"]!.GetValue<string>()),
        _ => [],
    };

    /// <summary>This kit's state with that name, or null when its outcome type has none.</summary>
    internal static OuroOutcomeState? State(string name) =>
        // A number no state has stands for one that a later version adds.
        name == "a-newer-state" ? (OuroOutcomeState)int.MaxValue
        : Enum.TryParse<OuroOutcomeState>(name.Replace("-", ""), ignoreCase: true, out var state) ? state : null;

    /// <summary>How each way to wrap an action differs from what the case says.</summary>
    internal static async Task<List<string>> Differences(JsonNode test)
    {
        List<string> differences = [];
        foreach (var form in Enum.GetValues<Form>())
        {
            var got = await Observed(test, form);
            if (!JsonNode.DeepEquals(got, test["expect"])) differences.Add($"{form}: {got?.ToJsonString() ?? "null"} where the case says {test["expect"]?.ToJsonString() ?? "null"}");
        }
        return differences;
    }

    private static async Task<JsonNode?> Observed(JsonNode test, Form form)
    {
        var with = test["with"]!;
        switch (test["do"]!.GetValue<string>())
        {
            case "name":
                var name = with["name"]!.ToJsonString();
                var report = (await OneRun($$"""{ "do": "run", "name": {{name}}, "takes": 0, "ends": "returns", "tried": { "experiment": {{name}}, "version": {{name}} } }"""))!;
                // All three follow one rule, so a name reported in two ways is shown whole.
                return JsonNode.DeepEquals(report["action"], report["experiment"]) && JsonNode.DeepEquals(report["action"], report["version"]) ? report["action"] : report;
            case "state":
                return (await OneRun($$"""{ "do": "run", "name": "recipe-save", "takes": 0, "ends": {{with.ToJsonString()}} }"""))?["outcome"];
            case "replay":
                return await Replay(with["steps"]!.AsArray(), form);
            case var other:
                throw new NotSupportedException($"this kit can't run a case that does \"{other}\"");
        }

        // The report one run sends, or null for none.
        async Task<JsonNode?> OneRun(string run)
        {
            var got = await Replay(JsonNode.Parse($$"""[{ "do": "plug", "as": "a" }, {{run}}]""")!.AsArray(), form);
            // Otherwise a fault in this replay would pass for an action that failed.
            if (got["gaveBack"]![0]!.GetValue<string>() != "result") throw new InvalidOperationException($"the run didn't give back its result: {got.ToJsonString()}");
            return got["heard"]!["a"]!.AsArray().SingleOrDefault();
        }
    }

#pragma warning disable CA1857 // The names come from the cases, and some are ones a build refuses.
    private static async Task<JsonNode> Replay(JsonArray steps, Form form)
    {
        var clock = new HeldClock();
        var heard = new JsonObject();
        var gaveBack = new JsonArray();
        var plugged = new Dictionary<string, Action>();
        var started = new Dictionary<string, Action<OuroActionOutcome>>();
        OuroReports.Clock = clock;
        try
        {
            foreach (var step in steps.Select(s => s!))
            {
                string Text(string field) => step[field]!.GetValue<string>();
                var saw = step["tried"] is { } tried ? new OuroActionTry(tried["experiment"]!.GetValue<string>(), tried["version"]!.GetValue<string>()) : null;
                switch (Text("do"))
                {
                    case "plug" when step["fails"]?.GetValue<bool>() == true:
                        plugged[Text("as")] = OuroReports.OnActionReport((Action<OuroActionReport>)(_ => throw new InvalidOperationException("down")));
                        break;
                    case "plug":
                        var reports = new JsonArray();
                        heard[Text("as")] = reports;
                        plugged[Text("as")] = OuroReports.OnActionReport(report => reports.Add(JsonNode.Parse(JsonSerializer.Serialize(report))));
                        break;
                    case "unplug":
                        plugged[Text("as")]();
                        break;
                    case "wait":
                        clock.Pass(step["ms"]!.GetValue<double>());
                        break;
                    case "start":
                        started[Text("as")] = OuroReports.StartActionReport(Text("name"), saw);
                        break;
                    case "finish":
                        started[Text("as")](JsonSerializer.Deserialize<OuroActionOutcome>(step["outcome"]!.ToJsonString()));
                        break;
                    case "run":
                        var takes = step["takes"]!.GetValue<double>();
                        gaveBack.Add(await Run(Text("name"), saw, step["ends"]!, () => clock.Pass(takes), form));
                        break;
                    case var other:
                        throw new NotSupportedException($"this kit has no step \"{other}\"");
                }
            }
        }
        finally
        {
            foreach (var unplug in plugged.Values) unplug();
            OuroReports.Clock = TimeProvider.System;
        }
        return new JsonObject { ["heard"] = heard, ["gaveBack"] = gaveBack };
    }

    /// <summary>Wraps a function that ends as the case says, and answers whether the app got that function's own result or error.</summary>
    private static async Task<string> Run(string name, OuroActionTry? saw, JsonNode ends, Action pass, Form form)
    {
        object? answer = null;
        Exception? error = null;
        object? End()
        {
            pass();
            try
            {
                return answer = Ending(ends);
            }
            catch (Exception e)
            {
                error = e;
                throw;
            }
        }
        async Task<object?> EndLater()
        {
            await Task.Yield();
            return End();
        }

        // A function that only ends has no answer to say no with, so those cases need one that answers.
        if (ends is JsonObject || ends.GetValue<string>() == "says-no") form = form switch { Form.Ends => Form.Answers, Form.EndsLater => Form.AnswersLater, _ => form };
        try
        {
            switch (form)
            {
                case Form.Answers:
                    return Same(OuroReports.ReportAction(name, (Func<object?>)End, saw: saw));
                case Form.AnswersLater:
                    return Same(await OuroReports.ReportAction(name, (Func<Task<object?>>)EndLater, saw: saw));
                case Form.Ends:
                    OuroReports.ReportAction(name, (Action)(() => End()), saw);
                    return Same(answer);
                default:
                    await OuroReports.ReportAction(name, (Func<Task>)EndLater, saw);
                    return Same(answer);
            }
        }
        catch (Exception e)
        {
            return ReferenceEquals(e, error) ? "error" : "changed";
        }

        string Same(object? got) => error is null && answer is not null && ReferenceEquals(got, answer) ? "result" : "changed";
    }
#pragma warning restore CA1857

    private static object Ending(JsonNode ends)
    {
        if (ends is JsonObject) return new OuroOutcome(State(ends["state"]!.GetValue<string>())!.Value, new JsonObject());
        switch (ends.GetValue<string>())
        {
            case "returns":
                return "saved";
            case "says-no":
                return false;
            case "throws":
                throw new InvalidOperationException("no");
            case "times-out":
                new TaskCompletionSource().Task.WaitAsync(TimeSpan.Zero).GetAwaiter().GetResult();
                break;
            case "stopped":
                new CancellationToken(canceled: true).ThrowIfCancellationRequested();
                break;
        }
        throw new NotSupportedException($"this kit has no ending \"{ends}\"");
    }
}

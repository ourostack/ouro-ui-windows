using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// The app host's decisions (src/Ouro.UI.Windows.AppHost/OuroAppRules.cs) replay every case core's hosts pass, vendored from the core release
/// (core-provenance.json): each step's effects, in order, and the state the case names.
/// </summary>
public class AppHostTests
{
    private static string CasesPath([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "vendor", "core", "app-host.cases.json"));

    private static readonly Lazy<JsonObject> Cases = new(() => (JsonObject)Held(OuroAppMessages.Parse(File.ReadAllText(CasesPath())))!);

    // The cases write bytes as {"$bytes": base64}.
    private static JsonNode? Held(JsonNode? node) => node switch
    {
        JsonObject o when o.Count == 1 && o["$bytes"] is { } text => OuroAppMessages.Bytes(Convert.FromBase64String(text.GetValue<string>())),
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, Held(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Held)]),
        _ => node?.DeepClone(),
    };

    public static TheoryData<string> CaseIds()
    {
        var ids = new TheoryData<string>();
        foreach (var c in Cases.Value["cases"]!.AsArray()) ids.Add(c!["id"]!.GetValue<string>());
        return ids;
    }

    private static string? Str(JsonNode? n) => n?.GetValue<string>();

    private static OuroAppStore Store(JsonNode? json) => new(
        OuroAppMessages.Time(json!["revision"]),
        json["unprovedStarts"]!.GetValue<int>(),
        [.. json["inbox"]!.AsArray().Select(e => OuroAppInboxEntry.FromJson(e!.AsObject()))]);

    private static JsonObject Obj(JsonNode? n) => n!.AsObject();

    private static OuroAppInput Input(JsonObject i)
    {
        long Now() => OuroAppMessages.Time(i["now"]);
        int Gen() => i["generation"]!.GetValue<int>();
        return Str(i["type"]) switch
        {
            "open" => new OuroAppInput.Open(
                Str(i["platform"]) == "phone" ? OuroAppPlatform.Phone : OuroAppPlatform.Web, Now(), Obj(i["start"]),
                Str(i["lock"]) == "acquired" ? Store(i["store"]) : null, Str(i["keepAs"]),
                i["errand"] is JsonObject errand ? OuroAppInboxEntry.FromJson(errand) : null, i["inBack"]?.GetValue<bool>() == true),
            "lock-busy" => new OuroAppInput.LockBusy(Now()),
            "lock-acquired" => new OuroAppInput.LockAcquired(Now(), Store(i["store"]), Obj(i["start"])),
            "message" => new OuroAppInput.SystemMessage(Obj(i["message"]), Str(i["keepAs"])),
            "back" => new OuroAppInput.Back(Now()),
            "event" => new OuroAppInput.Event(Obj(i["message"]), i["drawn"]!),
            "reply" => new OuroAppInput.Reply(i["reply"]?, Gen(), Now()),
            "job-result" => new OuroAppInput.JobResult(Str(i["id"])!, Gen(), Obj(i["answer"]), Now()),
            "job-timeout" => new OuroAppInput.JobTimeout(Str(i["id"])!, Gen(), Now()),
            "inbox-arrived" => new OuroAppInput.InboxArrived(OuroAppInboxEntry.FromJson(i["entry"]!.AsObject()), Now()),
            "brain-fault" => new OuroAppInput.BrainFault(Gen(), Now(), Obj(i["start"])),
            "takeover-asked" => new OuroAppInput.TakeoverAsked(Now()),
            "carry-on" => new OuroAppInput.CarryOn(Now()),
            "time-up" => new OuroAppInput.TimeUp(Now()),
            "clock" => new OuroAppInput.Clock(Now(), i["ran"]!.GetValue<double>(), Obj(i["start"])),
            var other => throw new ArgumentException($"no such input: {other}"),
        };
    }

    private static string Kebab(string name) => string.Concat(name.Select((c, k) => char.IsUpper(c) && k > 0 ? $"-{char.ToLowerInvariant(c)}" : $"{char.ToLowerInvariant(c)}"));

    private static JsonNode? State(OuroAppRules host, string key) => key switch
    {
        "phase" => Kebab(host.Phase.ToString()),
        "lock" => Kebab(host.Lock.ToString()),
        "inForeground" => host.InForeground,
        "revision" => host.Revision,
        "loadedRevision" => host.LoadedRevision,
        "generation" => host.Generation,
        "unprovedStarts" => host.UnprovedStarts,
        "wakeAt" => host.WakeAt,
        "inbox" => new JsonArray([.. host.Inbox.Select(e => (JsonNode)e.ToJson())]),
        "tree" => host.Tree?.DeepClone(),
        _ => throw new ArgumentException($"no such state: {key}"),
    };

    // Both sides as JSON text read back, so numbers compare by value and objects by their keys, not their order.
    private static bool Same(JsonNode? a, JsonNode? b) => JsonNode.DeepEquals(OuroAppMessages.Parse(OuroAppMessages.Write(a)), OuroAppMessages.Parse(OuroAppMessages.Write(b)));

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void EveryCasePasses(string id)
    {
        var all = Cases.Value;
        var catalog = OuroScreenRules.Catalog(all["parts"]?.AsObject());
        var c = all["cases"]!.AsArray().Single(x => x!["id"]!.GetValue<string>() == id)!;
        var host = new OuroAppRules(catalog);
        var problems = new List<string>();
        var steps = c["steps"]!.AsArray();
        for (var k = 0; k < steps.Count; k++)
        {
            var input = Input(steps[k]!["input"]!.AsObject());
            var expect = steps[k]!["expect"]!;
            Assert.Empty(OuroAppRules.InputProblems(input));
            var got = new JsonArray([.. host.Step(input).Select(e => (JsonNode)e.ToJson())]);
            if (!Same(got, expect["effects"])) problems.Add($"[{k}].effects: got {got.ToJsonString()}, expected {expect["effects"]!.ToJsonString()}");
            foreach (var (key, want) in expect["state"]?.AsObject() ?? new JsonObject())
            {
                var have = State(host, key);
                if (!Same(have, want)) problems.Add($"[{k}].state.{key}: got {OuroAppMessages.Write(have)}, expected {OuroAppMessages.Write(want)}");
            }
        }
        Assert.True(problems.Count == 0, $"{id} ({c["description"]}):\n{string.Join("\n", problems)}");
    }

    public static TheoryData<int, string> PacketRows()
    {
        var rows = new TheoryData<int, string>();
        foreach (var (p, k) in Cases.Value["packets"]!.AsArray().Select((p, k) => (p, k))) rows.Add(k, Str(p!["why"])!);
        return rows;
    }

    // What a brain is sent, and what it sends back, as core's packAppHost and unpackAppHostReply make them.
    [Theory]
    [MemberData(nameof(PacketRows))]
    public void EveryPacketTravelsAsCoreSendsIt(int row, string why)
    {
        var p = Cases.Value["packets"]![row]!;
        var (value, only) = (p["value"], Str(p["only"]));
        byte[][] bytes = [.. p["bytes"]!.AsArray().Select(b => Convert.FromBase64String(Str(b)!))];
        IReadOnlyList<string> problems;
        if (Str(p["to"]) == "host")
        {
            var read = OuroAppMessages.UnpackReply(new(OuroAppMessages.Write(p["json"]), bytes));
            Assert.True(Same(read, value), $"{why}: read {OuroAppMessages.Write(read)}");
            problems = OuroAppMessages.ReplyProblems(read);
        }
        else
        {
            if (only is null)
            {
                var packed = OuroAppMessages.Pack(value!.AsObject());
                Assert.True(Same(OuroAppMessages.Parse(packed.Json), p["json"]), $"{why}: packed {packed.Json}");
                Assert.Equal(bytes, packed.Bytes);
            }
            problems = OuroAppMessages.MessageProblems(value, p["answers"] is { } kind ? new JsonObject { ["id"] = "a", ["kind"] = Str(kind), ["input"] = new JsonObject() } : null);
        }
        Assert.True(problems.Count > 0 == (only == "refused"), $"{why}: {(problems.Count > 0 ? string.Join("; ", problems) : "nothing refused it")}");
    }

    // Bytes a case wrote as JSON would pass for real ones only if the host confused the two.
    [Fact]
    public void JsonThatLooksLikeBytesIsNotBytes() =>
        Assert.False(OuroAppMessages.TryBytes(OuroAppMessages.Parse("""{"$bytes":"AAAA"}"""), out _));

    // A reply that names a key twice isn't one this host reads: JavaScript would keep the last, and reading on here would throw later.
    [Fact]
    public void AKeyNamedTwiceIsRefusedAsItIsRead() =>
        Assert.Throws<System.Text.Json.JsonException>(() => OuroAppMessages.Parse("""{"v":2,"say":"a","say":"b"}"""));

    // Blank is what JavaScript's trim leaves empty, so a reply reads the same as in core.
    [Theory]
    [InlineData("\uFEFF", true)]
    [InlineData("\u3000", true)]
    [InlineData("\u0085", false)]
    public void BlankIsWhatJavaScriptTrims(string words, bool blank) =>
        Assert.Equal(blank, OuroAppMessages.ReplyProblems(OuroAppMessages.Parse($$"""{"v":2,"say":"{{words}}"}""")).Count > 0);
}

// What core's cases can't write down: text only JavaScript reads, answers JSON can't hold, and what stays in memory.

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace Ouro.Tests;

public class AppHostEdgeTests
{
    private long now;

    private static JsonObject Start() => new()
    {
        ["v"] = 2, ["now"] = 1, ["type"] = "start", ["capabilities"] = new JsonArray("App.Own"), ["link"] = null, ["seed"] = OuroAppMessages.Bytes(new byte[32]),
        ["device"] = new JsonObject { ["timeZone"] = "UTC", ["language"] = "en", ["network"] = "online", ["textSize"] = 1, ["reducedMotion"] = false },
    };

    private OuroAppRules Opened()
    {
        var host = new OuroAppRules();
        Assert.Contains(host.Step(new OuroAppInput.Open(OuroAppPlatform.Phone, ++now, Start(), new(0, 0, []))), e => e is OuroAppEffect.Send);
        return host;
    }

    private IReadOnlyList<OuroAppEffect> Reply(OuroAppRules host, string json, params byte[][] bytes) =>
        host.Step(new OuroAppInput.Reply(OuroAppMessages.UnpackReply(new(json, bytes)), host.Generation, ++now));

    private IReadOnlyList<OuroAppEffect> Online(OuroAppRules host) =>
        host.Step(new OuroAppInput.SystemMessage(OuroAppMessages.Parse($$"""{"v":2,"now":{{++now}},"type":"device","change":"network","value":"online"}""")!.AsObject()));

    private void StillAnswers(OuroAppRules host) => Assert.Contains(Online(host), e => e is OuroAppEffect.Send);

    // JavaScript's strings hold half of an emoji, written as an escape or as it is. Core takes such a reply, so the host does.
    [Theory]
    [InlineData("\\ud83d")]
    [InlineData("\\uDE00")]
    [InlineData("\uD83D")]
    [InlineData("\uDE00")]
    [InlineData("\uD83D\uDE00")]
    [InlineData("\\ud83d\\ude00")]
    [InlineData("\\\\\uD83D")]
    [InlineData("\\\"\\/\\b\\f\\n\\r\\t\\u00e9")]
    public void EveryStringJavaScriptReadsIsRead(string odd)
    {
        var host = Opened();
        var effects = Reply(host, $$$"""
            {"v":2,"say":"a{{{odd}}}","focus":"{{{odd}}}b","jobs":[
              {"id":"1{{{odd}}}","kind":"App.{{{odd}}}","input":null},
              {"id":"2","kind":"request","input":{"url":"https://example.com","method":"GET","headers":{"X{{{odd}}}":"{{{odd}}}"},"retryable":false}}]}
            """);
        Assert.Contains(effects, e => e is OuroAppEffect.Say);
        Assert.Contains(effects, e => e is OuroAppEffect.StartJob { Job: var job } && (string)job["id"]! == "2");
        // The other job's kind is one this host hasn't got.
        Assert.Contains(effects, e => e is OuroAppEffect.Send { Message: var m } && (string)m["type"]! == "answer" && (string)m["result"]!["error"]! == "unsupported");
        Reply(host, """{"v":2}""");
        StillAnswers(host);
    }

    [Fact]
    public void HalvesOfTwoEmojiAreTwoIds()
    {
        Assert.Empty(OuroAppMessages.ReplyProblems(OuroAppMessages.Parse("""{"v":2,"cancel":["\ud83d","\ud83e"]}""")));
        Assert.NotEmpty(OuroAppMessages.ReplyProblems(OuroAppMessages.Parse("""{"v":2,"cancel":["\ud83d","\ud83d"]}""")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}{}")]
    [InlineData("[1,]")]
    [InlineData("\uD83D")]
    [InlineData("\"\\\uD83D\"")]
    [InlineData("\"\\u12\"")]
    public void TextThatIsNotJsonSaysSo(string text) => Assert.ThrowsAny<System.Text.Json.JsonException>(() => OuroAppMessages.Parse(text));

    // As in JavaScript, wherever it is.
    [Fact]
    public void OfAKeyNamedTwiceTheLastCounts()
    {
        var host = Opened();
        var effects = Reply(host, """
            {"v":2,"say":"a","say":"b","jobs":[{"id":"1","kind":"file-read","kind":"file-delete","input":{"path":"x","path":"y"}}],"wakeAt":5,"wakeAt":900}
            """);
        Assert.Equal("b", Assert.Single(effects.OfType<OuroAppEffect.Say>()).Words);
        var job = Assert.Single(effects.OfType<OuroAppEffect.StartJob>()).Job;
        Assert.Equal(("file-delete", "y"), ((string)job["kind"]!, (string)job["input"]!["path"]!));
        Assert.Equal(900, host.WakeAt);
    }

    // Only the part that nests too deep is refused. The save beside it still runs.
    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    [InlineData(1_024, false)]
    [InlineData(1_025, false)]
    [InlineData(100_000, false)]
    public void ADeepPartLosesOnlyItself(int levels, bool fits)
    {
        var host = Opened();
        // The value itself is level 0, so this holds `levels` levels below it.
        var deep = new string('[', levels + 1) + new string(']', levels + 1);
        var effects = Reply(host, $$"""
            {"v":2,"wakeAt":900,"jobs":[{"id":"deep","kind":"App.Own","input":{{deep}}},{"id":"save","kind":"file-write","input":{"path":"log","bytes":0}}]}
            """, [1]);
        Assert.Equal(fits ? ["deep", "save"] : ["save"], effects.OfType<OuroAppEffect.StartJob>().Select(e => (string)e.Job["id"]!));
        Assert.Equal(fits ? 0 : 1, effects.Count(e => e is OuroAppEffect.Report));
        Assert.Equal(900, host.WakeAt);

        host = Opened();
        effects = Reply(host, $$"""
            {"v":2,"tree":{"component":"Item","props":{"title":{{deep}}},"id":"a"},"jobs":[{"id":"save","kind":"file-write","input":{"path":"log","bytes":0}}]}
            """, [1]);
        Assert.Single(effects.OfType<OuroAppEffect.StartJob>());
        Assert.DoesNotContain(effects, e => e is OuroAppEffect.Draw);
        Assert.Contains(effects, e => e is OuroAppEffect.Report);
    }

    public static TheoryData<string> Answers() => ["NaN", "nested", "float", "infinite", "inside", "deep"];

    private static JsonNode Odd(string which) => which switch
    {
        "NaN" => JsonValue.Create(double.NaN),
        "nested" => new JsonObject { ["a"] = new JsonArray(JsonValue.Create(double.NegativeInfinity)) },
        "float" => JsonValue.Create(float.NaN),
        "infinite" => JsonValue.Create(double.PositiveInfinity),
        "inside" => JsonValue.Create(new { A = double.NaN })!,
        _ => Enumerable.Range(0, 5_000).Aggregate((JsonNode)new JsonArray(), (inner, _) => new JsonArray(inner)),
    };

    // An app can make an answer that no JSON can hold. The brain waits for one, so it hears that it was refused.
    [Theory]
    [MemberData(nameof(Answers))]
    public void AnAnswerJsonCannotHoldIsRefused(string which)
    {
        var host = Opened();
        Reply(host, """{"v":2,"jobs":[{"id":"1","kind":"App.Own","input":null},{"id":"2","kind":"action","input":{"name":"x","input":null}}]}""");
        foreach (var id in (string[])["1", "2"])
        {
            var effects = host.Step(new OuroAppInput.JobResult(id, 1, new JsonObject { ["ok"] = true, ["value"] = Odd(which) }, ++now));
            Assert.Contains(effects, e => e is OuroAppEffect.Report);
            var answer = Assert.Single(effects.OfType<OuroAppEffect.Send>()).Message;
            Assert.Equal((id, "refused"), ((string)answer["id"]!, (string)answer["result"]!["error"]!));
            Assert.Empty(host.Step(new OuroAppInput.JobResult(id, 1, new JsonObject { ["ok"] = true, ["value"] = null }, ++now)));
            Reply(host, """{"v":2}""");
        }
        StillAnswers(host);
    }

    [Fact]
    public void ATextSizeThatIsNoNumberIsReported()
    {
        var host = Opened();
        Reply(host, """{"v":2}""");
        var message = new JsonObject { ["v"] = 2, ["now"] = ++now, ["type"] = "device", ["change"] = "textSize", ["value"] = double.NaN };
        Assert.IsType<OuroAppEffect.Report>(Assert.Single(host.Step(new OuroAppInput.SystemMessage(message))));
        StillAnswers(host);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private WeakReference Save(OuroAppRules host, string id)
    {
        var file = new byte[100_000];
        Assert.Contains(Reply(host, $$"""{"v":2,"jobs":[{"id":"{{id}}","kind":"file-write","input":{"path":"log","bytes":0}}]}""", file), e => e is OuroAppEffect.StartJob);
        Assert.Contains(host.Step(new OuroAppInput.JobResult(id, host.Generation, new JsonObject { ["ok"] = true, ["value"] = null }, ++now)), e => e is OuroAppEffect.Send);
        return new WeakReference(file);
    }

    // A phone's brain lives as long as the app does, so what it saved must not.
    [Fact]
    public void AFinishedJobLeavesOnlyItsId()
    {
        var host = Opened();
        var files = Enumerable.Range(0, 20).Select(k => Save(host, $"{k}")).ToList();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.All(files, file => Assert.False(file.IsAlive));

        Assert.Equal(20, host.Revision);
        Assert.Empty(host.Step(new OuroAppInput.JobResult("3", 1, new JsonObject { ["ok"] = true, ["value"] = null }, ++now)));
        var again = Reply(host, """{"v":2,"jobs":[{"id":"3","kind":"file-delete","input":{"path":"log"}}]}""");
        Assert.Contains(again, e => e is OuroAppEffect.Report);
        Assert.DoesNotContain(again, e => e is OuroAppEffect.StartJob);
        GC.KeepAlive(host);
    }
}

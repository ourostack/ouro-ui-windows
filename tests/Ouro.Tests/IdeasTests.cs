using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

public class IdeasTests
{
    internal const string CasesFile = "vendor/core/ideas.cases.json";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static IEnumerable<object[]> Cases()
    {
        var cases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "vendor", "core", "ideas.cases.json")))!;
        return cases["cases"]!.AsArray().Select(c => new object[] { c!["why"]!.GetValue<string>(), c.ToJsonString() });
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_released_case(string why, string source)
    {
        Assert.Equal("v1.18.28", CoreRelease.Of(CoreRelease.Record(), CasesFile));
        var test = JsonNode.Parse(source)!;
        var actual = Run(test["do"]!.GetValue<string>(), test["with"]!.AsObject());
        Assert.True(JsonNode.DeepEquals(test["expect"], actual),
            $"{why}\nExpected: {test["expect"]}\nActual: {actual}");
    }

    [Fact]
    public void Only_an_explicit_service_refusal_supplies_failure_words()
    {
        Assert.Equal("That idea is gone.", OuroIdeasRules.ProblemWords(new OuroIdeasRefusal("That idea is gone."), "Try again"));
        Assert.Equal("Try again", OuroIdeasRules.ProblemWords(new InvalidOperationException("Internal detail"), "Try again"));
    }

    private static JsonObject Run(string operation, JsonObject given)
    {
        switch (operation)
        {
            case "read":
                try { return Serialize(OuroIdeasRules.ReadPage(given["page"])); }
                catch (FormatException) { return new() { ["refused"] = true }; }
            case "before-send":
                return Says(OuroIdeasRules.BeforeSend(
                    given["board"]!.GetValue<bool>(),
                    given["readBy"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray(),
                    given["whoSees"]?.GetValue<string>()));
            case "came-back":
                return Says(OuroIdeasRules.ComeBack(OuroIdeasRules.ReadMine(given["idea"])!, given["sent"]?.GetValue<string>()));
            case "status":
                return Says(OuroIdeasRules.Status(OuroIdeasRules.ReadOther(given["idea"])!));
            case "name":
                var idea = given["idea"]!;
                var drawing = idea["drawing"];
                return Says(OuroIdeasRules.NameFor(given["title"]!.GetValue<string>(),
                    idea["words"]?.GetValue<string>(), idea["line"]?.GetValue<string>(),
                    drawing is null ? null : new(drawing["screen"]!.GetValue<string>(), drawing["alone"]?.GetValue<string>(), drawing["says"]!.GetValue<string>())));
            case "news":
                var news = OuroIdeasRules.NewsFor(OuroIdeasRules.ReadPage(given["page"]), given["drawings"]?.GetValue<bool>() != false);
                return new() { ["says"] = news?.Says, ["asked"] = news?.Asked?.Id, ["arrived"] = news?.Arrived?.Id };
            case "sections":
                var page = OuroIdeasRules.ReadPage(given["page"]);
                var sections = OuroIdeasRules.SectionsFor(page, page.Others, given["draft"]?.GetValue<string>() ?? "");
                return new()
                {
                    ["waiting"] = Ids(sections.Waiting), ["arrived"] = Ids(sections.Arrived),
                    ["new"] = Ids(sections.IsNew), ["building"] = Ids(sections.Building),
                    ["ideas"] = Ids(sections.Ideas), ["cut"] = sections.IsCut,
                };
            default:
                throw new InvalidOperationException($"Unknown released case operation: {operation}");
        }
    }

    private static JsonObject Says(string? says) => new() { ["says"] = says };
    private static JsonArray Ids(IEnumerable<OuroIdea> ideas) => new(ideas.Select(i => (JsonNode?)JsonValue.Create(i.Id)).ToArray());
    private static JsonObject Serialize(OuroIdeasPage page) => new()
    {
        ["open"] = page.Open,
        ["yours"] = JsonSerializer.SerializeToNode(page.Yours, Json),
        ["others"] = JsonSerializer.SerializeToNode(page.Others, Json),
        ["new"] = JsonSerializer.SerializeToNode(page.New, Json),
        ["readBy"] = JsonSerializer.SerializeToNode(page.ReadBy, Json),
    };
    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}

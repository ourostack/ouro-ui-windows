using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// Which pages are drawn while one fades in over another (OuroScreenPages.cs), against every one of core's fades cases
/// (vendor/core/screens-fades.cases.json). Ouro Shop's <c>--fades</c> replays them on the real controls in CI.
/// </summary>
public class ScreenFadeTests
{
    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static readonly JsonObject Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "vendor/core/screens-fades.cases.json")), documentOptions: new System.Text.Json.JsonDocumentOptions { MaxDepth = 2048 })!.AsObject();

    [Fact]
    public void Every_fades_case_draws_its_pages()
    {
        foreach (var c in Cases["fades"]!.AsArray())
        {
            var why = c!["why"]!.GetValue<string>();
            OuroScreenPages? showing = null;
            JsonObject? root = null;
            var reduced = false;
            foreach (var step in c["steps"]!.AsArray())
            {
                var act = step!["do"]!;
                var takes = false;
                if (act["screen"] is { } name)
                {
                    root = Cases["screens"]![name.GetValue<string>()]!.AsObject();
                    takes = OuroScreenPages.TakesFocus(showing, root);
                }
                if (act["reducedMotion"] is { } on) reduced = on.GetValue<bool>();
                if (act["ends"] is not null) showing = new([showing!.Current], showing.Current);
                else showing = OuroScreenPages.Next(showing, root!, reduced);
                Assert.True(step["pages"]!.AsArray().Select(p => p!.GetValue<string>()).SequenceEqual(showing.Pages), $"{why}: {step.ToJsonString()} drew {string.Join(", ", showing.Pages)}");
                Assert.Equal(step["current"]!.GetValue<string>(), showing.Current);
                // What was typed has focus where it was; every other focus a case names comes from a page that faded in.
                if (act["type"] is null && step.AsObject().ContainsKey("focus")) Assert.True(step["focus"] is not null == takes, $"{why}: {step.ToJsonString()} {(takes ? "moves" : "doesn't move")} focus");
            }
        }
    }

    [Fact]
    public void FadesIn_is_for_the_root()
    {
        static JsonObject Page(string id, params JsonNode[] children) => new() { ["id"] = id, ["component"] = "Screen.Page", ["props"] = new JsonObject { ["title"] = "Orders", ["fadesIn"] = true }, ["children"] = new JsonArray(children) };
        var catalog = OuroScreenRules.Catalog();
        Assert.Empty(OuroScreenRules.TreeProblems(catalog, Page("orders")));
        Assert.Contains(OuroScreenRules.TreeProblems(catalog, Page("orders", Page("inner"))), p =>
            p.Path == "/children/0/props/fadesIn" && p.Message == "fadesIn is for a screen's root, which takes the place of the page before. Fix: set it on the root, or leave it out.");
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

public class ScreenOtpTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static readonly JsonObject Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "vendor", "core", "screens-otp.cases.json")), documentOptions: new JsonDocumentOptions { MaxDepth = 2048 })!.AsObject();
    private static readonly JsonDocument RawCases = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "vendor", "core", "screens-otp.cases.json")), new JsonDocumentOptions { MaxDepth = 2048 });
    private static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog();
    // This release repeats two unrelated page keys. JsonDocument, like core's JSON.parse, reads their last occurrence.
    private static JsonNode Screen(string name) => JsonNode.Parse(RawCases.RootElement.GetProperty("screens").GetProperty(name).GetRawText())!;

    [Fact]
    public void Released_code_trees_and_events_give_the_exact_problems()
    {
        var trees = Cases["trees"]!.AsArray().Where(c => c!["tree"]?["component"]?.GetValue<string>() == "Screen.OtpField").ToList();
        var events = Cases["events"]!.AsArray().Where(c => Screen(c!["screen"]!.GetValue<string>())["component"]?.GetValue<string>() == "Screen.OtpField").ToList();
        Assert.NotEmpty(trees);
        Assert.NotEmpty(events);
        foreach (var c in trees) Same(c!, OuroScreenRules.TreeProblems(Catalog, c!["tree"]));
        foreach (var c in events)
        {
            var tree = Screen(c!["screen"]!.GetValue<string>());
            var drawn = c["drawn"] is { } before ? Screen(before.GetValue<string>()) : tree;
            Same(c, OuroScreenRules.EventProblems(Catalog, tree, c["event"], drawn));
        }
    }

    private static void Same(JsonNode c, IEnumerable<OuroTreeProblem> got)
    {
        var expected = c["problems"]!.AsArray().Select(p => $"{p!["path"]} {p["message"]}");
        Assert.True(expected.SequenceEqual(got.Select(p => $"{p.Path} {p.Message}")), c["why"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("１２٣ ٤٥٦", "123456")]
    [InlineData("𝟙𝟚𝟛𝟜𝟝𝟞", "123456")]
    [InlineData("1²Ⅲ٤", "14")]
    public void Native_digits_and_paste_use_ASCII_decimal_digits(string text, string want) => Assert.Equal(want, OuroCode.Digits(text, 6));

    [Theory]
    [InlineData("111111", "654 321", 6, 0, "654321")]
    [InlineData("12", "٣٤٥٦٧٨", 1, 0, "345678")]
    [InlineData("123", "9", 1, 1, "193")]
    [InlineData("123", "words", 1, 1, "123")]
    public void A_full_paste_replaces_the_code_and_a_partial_paste_uses_the_selection(string current, string text, int start, int selected, string want) =>
        Assert.Equal(want, OuroCode.Paste(current, text, start, selected, 6));

    [Fact]
    public void Wrong_code_clear_answers_only_the_latest_edit_and_is_not_an_edit()
    {
        var words = new OuroScreenTyping("code");
        words.Take("", "0");
        words.Type("123456");
        var change = words.Change();
        Assert.Equal(1L, change.Value!["edit"]!.GetValue<long>());
        Assert.False(words.Take("", "0"));
        Assert.Equal("123456", words.Text);
        Assert.True(words.Take("", "1"));
        Assert.Equal("", words.Text);
        Assert.False(words.Owed);
        Assert.False(words.Unsent);
        words.Type("654321");
        Assert.Equal(2L, words.Change().Value!["edit"]!.GetValue<long>());
    }

    [Theory]
    [InlineData("123456\n")]
    [InlineData("１２３４５６")]
    [InlineData("1234567")]
    public void Invalid_tree_codes_are_refused_not_silently_normalized(string text)
    {
        var tree = JsonNode.Parse("""{"id":"code","component":"Screen.OtpField","props":{"label":"Sign-in code"},"children":[]}""")!;
        tree["props"]!["text"] = text;
        Assert.Contains(OuroScreenRules.TreeProblems(Catalog, tree), p => p.Path == "/props/text");
    }
}

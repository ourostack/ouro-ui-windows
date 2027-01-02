using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// Typing in a screen's text field (OuroScreenTyping.cs and OuroScreenTurns.cs) and core's own cases for Screen.TextField, from
/// core's newest cases file here. What needs real controls is in Ouro Shop's <c>--typing</c> and tools/typing.ps1, in CI.
/// </summary>
public class ScreenTypingTests
{
    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static readonly JsonObject Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "vendor/core/screens-fades.cases.json")), documentOptions: new System.Text.Json.JsonDocumentOptions { MaxDepth = 2048 })!.AsObject();

    // This kit's screen parts. A case that uses another one waits for it.
    private static bool Drawn(JsonNode? node)
    {
        if (node is not JsonObject o) return true;
        var name = o["component"] is JsonValue v && v.TryGetValue<string>(out var n) ? n : "";
        return (!name.StartsWith("Screen.", StringComparison.Ordinal) || OuroScreenRules.Components.ContainsKey(name))
            && (o["children"] is not JsonArray children || children.All(Drawn));
    }

    private static bool HasField(JsonNode? node) => node is JsonObject o
        && ((o["component"] is JsonValue v && v.TryGetValue<string>(out var n) && n == "Screen.TextField") || (o["children"] is JsonArray children && children.Any(HasField)));

    private static string[] Expected(JsonNode c) => c["problems"]!.AsArray().Select(p => $"{p!["path"]} {p["message"]}").ToArray();

    private static string[] Said(IEnumerable<OuroTreeProblem> problems) => problems.Select(p => $"{p.Path} {p.Message}").ToArray();

    [Fact]
    public void Every_core_case_with_a_text_field_gives_its_problems()
    {
        // None of these cases uses an app's own part, and some of those need what this kit's catalog doesn't take yet.
        var catalog = OuroScreenRules.Catalog();
        var (trees, events) = (0, 0);
        foreach (var c in Cases["trees"]!.AsArray().Where(c => HasField(c!["tree"]) && Drawn(c["tree"])))
        {
            trees++;
            Assert.Equal(Expected(c!).Select(ScreenTests.WithoutTabs), Said(OuroScreenRules.TreeProblems(catalog, c!["tree"])));
        }
        foreach (var c in Cases["events"]!.AsArray())
        {
            var screen = Cases["screens"]![c!["screen"]!.GetValue<string>()];
            if (!HasField(screen) || !Drawn(screen)) continue;
            events++;
            var drawn = c["drawn"] is { } d ? Cases["screens"]![d.GetValue<string>()] : screen;
            Assert.Equal(Expected(c), Said(OuroScreenRules.EventProblems(catalog, screen, c["event"], drawn)));
        }
        Assert.Equal((15, 6), (trees, events));
    }

    private static OuroScreenTyping Started(string text = "", string edit = "")
    {
        var words = new OuroScreenTyping("to");
        words.Take(text, edit);
        return words;
    }

    private static string Sent(OuroScreenTyping words) => OuroJson.Write(words.Change().Value!);

    [Fact]
    public void It_counts_on_from_the_trees_edit_and_takes_only_the_answer_to_the_latest()
    {
        var words = Started("maya", "4");
        Assert.False(words.Owed);
        Assert.True(words.Type("maya@"));
        Assert.Equal("""{"text":"maya@","edit":5}""", Sent(words));
        words.Type("maya@e");
        Assert.False(words.Take("MAYA@", "5"));
        Assert.Equal("maya@e", words.Text);
        // No edit is edit 0, which the person has passed.
        Assert.False(words.Take("", ""));
        Assert.True(words.Take("maya@example.com", "6"));
        Assert.Equal(("maya@example.com", 6L), (words.Text, words.Edit));
    }

    [Fact]
    public void The_same_text_again_is_no_edit()
    {
        var words = Started("maya", "4");
        Assert.False(words.Type("maya"));
        Assert.Equal((4L, false), (words.Edit, words.Unsent));
    }

    [Fact]
    public void A_half_composed_word_keeps_its_letters_until_it_is_finished()
    {
        var words = Started();
        words.Compose();
        words.Type("に");
        // What the person did next goes after the letters as they stand.
        Assert.True(words.Owed);
        Assert.Equal("""{"text":"に","edit":1}""", Sent(words));
        Assert.False(words.Take("NI", "1"));
        Assert.Equal("に", words.Text);
        Assert.True(words.Composed());
        Assert.Equal("NI", words.Text);

        words.Compose();
        words.Type("日本");
        words.Take("old", "1");
        Assert.False(words.Composed());
        Assert.Equal("日本", words.Text);
    }

    [Fact]
    public void A_sent_edit_is_owed_until_a_tree_answers_it_but_a_pause_sends_it_once()
    {
        var words = Started();
        words.Type("a");
        words.Change();
        Assert.Equal((false, true), (words.Unsent, words.Owed));
        words.Take("a", "1");
        Assert.False(words.Owed);
        // The app started again and knows nothing of it.
        words.Take("", "");
        Assert.Equal(("a", true), (words.Text, words.Owed));
    }

    private static JsonObject Form(string edit = "", string send = "Send", bool field = true)
    {
        var tree = JsonNode.Parse($$"""
            { "id": "form", "component": "Card", "props": {}, "children": [
              { "id": "to", "component": "Screen.TextField", "props": { "label": "To", "text": "", "edit": "{{edit}}" }, "children": [] },
              { "id": "send", "component": "Screen.Button", "props": { "label": "{{send}}", "exact": true }, "children": [] }] }
            """)!.AsObject();
        if (!field) tree["children"]!.AsArray().RemoveAt(0);
        return tree;
    }

    private static (OuroScreenTurns Turns, List<string> Got) Turns(JsonObject tree, Func<OuroScreenEvent, JsonObject?> answer)
    {
        var got = new List<string>();
        var turns = new OuroScreenTurns { Catalog = OuroScreenRules.Catalog(), Tree = tree };
        turns.Answer = e =>
        {
            got.Add(e.Value is null ? e.Event : $"{e.Event} {OuroJson.Write(e.Value)}");
            if (answer(e) is { } next) turns.Tree = next;
            return Task.CompletedTask;
        };
        return (turns, got);
    }

    private static OuroScreenEvent Change(string text, int edit)
    {
        var words = Started("", $"{edit - 1}");
        words.Type(text);
        return words.Change();
    }

    [Fact]
    public async Task What_was_typed_goes_before_the_press_that_followed_it_and_the_press_counts()
    {
        // The app's answer to the change renames an exact button, so the press the person made on the old name is refused.
        var (turns, got) = Turns(Form(), e => e.Event == "change" ? Form("1", "Send to Maya") : null);
        _ = turns.Add(Change("Maya", 1));
        await turns.Act(new OuroScreenEvent("send", "press"));
        Assert.Equal(["""change {"text":"Maya","edit":1}"""], got);
        Assert.Equal("/id \"send\" changed after the person acted.", $"{turns.Refusal!.Path} {turns.Refusal.Message}");

        (turns, got) = Turns(Form(), e => e.Event == "change" ? Form("1") : null);
        _ = turns.Add(Change("Maya", 1));
        await turns.Act(new OuroScreenEvent("send", "press"));
        Assert.Equal(["""change {"text":"Maya","edit":1}""", "press"], got);
    }

    [Fact]
    public async Task What_was_typed_in_a_field_that_has_gone_still_reaches_the_app()
    {
        var (turns, got) = Turns(Form(), _ => null);
        var told = turns.Add(Change("Maya", 1));
        turns.Tree = Form(field: false);
        Assert.Empty(got);
        await turns.Run();
        Assert.True(told.IsCompletedSuccessfully);
        Assert.Equal((1, 0), (turns.Counted, turns.Refused));
        Assert.Equal(["""change {"text":"Maya","edit":1}"""], got);
    }

    [Fact]
    public async Task When_the_app_fails_on_what_was_typed_the_press_behind_it_never_happens_and_other_typing_still_goes()
    {
        var (turns, got) = Turns(Form(), e => Fails(e) ? throw new InvalidOperationException("offline") : null);
        var first = turns.Add(Change("Maya", 1));
        var press = turns.Act(new OuroScreenEvent("send", "press"));
        var second = turns.Add(Change("Maya L", 2));
        Assert.True(turns.Waits("to"));
        // Act ran the line already, so what is left is the change added after it.
        Assert.Equal("offline", (await Assert.ThrowsAsync<InvalidOperationException>(() => press)).Message);
        Assert.True(first.IsFaulted);
        await turns.Run();
        Assert.True(second.IsCompletedSuccessfully);
        Assert.False(turns.Waits("to"));
        Assert.Equal(["""change {"text":"Maya","edit":1}""", """change {"text":"Maya L","edit":2}"""], got);
        Assert.Equal((2, 1), (turns.Counted, turns.Refused));

        static bool Fails(OuroScreenEvent e) => e.Value?["edit"]?.GetValue<long>() == 1;
    }

    [Fact]
    public async Task A_refresh_behind_what_the_app_failed_on_ends()
    {
        var gate = new TaskCompletionSource();
        var turns = new OuroScreenTurns { Catalog = OuroScreenRules.Catalog(), Tree = Form(), Answer = _ => gate.Task };
        var first = turns.Act(new OuroScreenEvent("send", "press"));
        var refresh = turns.ActAndWait(new OuroScreenEvent("send", "press"));
        var typed = turns.Add(Change("Maya", 1));
        gate.SetException(new InvalidOperationException("offline"));
        await refresh;
        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        await Assert.ThrowsAsync<InvalidOperationException>(() => typed);
        Assert.Equal((2, 1), (turns.Counted, turns.Refused));
    }

    [Fact]
    public async Task A_change_sent_again_is_dropped_once_a_tree_has_answered_it()
    {
        var (turns, got) = Turns(Form(), e => e.Event == "change" ? Form("1") : null);
        _ = turns.Add(Change("Maya", 1));
        var again = turns.Add(Change("Maya", 1), again: true);
        await turns.Run();
        Assert.True(again.IsCompletedSuccessfully);
        Assert.Single(got);

        // An app that hasn't answered it gets it again.
        (turns, got) = Turns(Form(), _ => null);
        _ = turns.Add(Change("Maya", 1));
        _ = turns.Add(Change("Maya", 1), again: true);
        await turns.Run();
        Assert.Equal(2, got.Count);
    }
}

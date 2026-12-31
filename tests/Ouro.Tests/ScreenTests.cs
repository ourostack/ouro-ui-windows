using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// The C# port of core's screen parts (src/Ouro.Actions/Screen.cs) against core's own cases, vendored from the core release
/// (vendor/core/screens.cases.json, core-provenance.json): every catalog, tree and event gives the same problems at the same
/// paths. Core's test/screen.test.mts and test/screen-boundary.test.mts are the model for each case here.
/// </summary>
public class ScreenTests
{
    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static JsonNode Read(string path) => OuroJson.Read(File.ReadAllText(Path.Combine(Root(), path)))!;

    internal const string CasesFile = "vendor/core/screens.cases.json";
    internal const string ButtonFile = "vendor/core/components/button.spec.json";

    // Core's deepest case nests past what OuroJson.Read takes, so that its check can say where.
    private static readonly JsonObject Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), CasesFile)), documentOptions: new System.Text.Json.JsonDocumentOptions { MaxDepth = 2048 })!.AsObject();

    private static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog(Cases["parts"]!.AsObject());

    private static JsonObject Screen(string name) => Cases["screens"]![name]!.AsObject();

    private static string[] Said(IEnumerable<OuroTreeProblem> problems) => problems.Select(p => $"{p.Path} {p.Message}").ToArray();

    private static string[] Expected(JsonNode c) => c["problems"]!.AsArray().Select(p => $"{p!["path"]!.GetValue<string>()} {p["message"]!.GetValue<string>()}").ToArray();

    private static string Why(JsonNode c) => c["why"]!.GetValue<string>();

    private static readonly OuroComponentSpec Part = new("A part.", new Dictionary<string, OuroComposedProp>());

    private static OuroComposedCatalog AgentCatalog(params string[] names) => new("test", names.ToDictionary(n => n, _ => Part), new Dictionary<string, OuroCatalogAction>());

    [Fact]
    public void Every_catalog_case_gives_its_problems()
    {
        foreach (var c in Cases["catalogs"]!.AsArray())
            Assert.True(Expected(c!).SequenceEqual(Said(OuroComposed.AgentCatalogProblems(AgentCatalog(c!["components"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray())))), Why(c!));
    }

    [Fact]
    public void Every_tree_case_gives_its_problems()
    {
        foreach (var c in Cases["trees"]!.AsArray())
        {
            var got = Said(OuroScreenRules.TreeProblems(Catalog, c!["tree"]));
            // The pinned core cases predate TextField, so update only their component-list diagnostic in memory.
            var expected = Expected(c).Select(p => p.Replace("Screen.Button, App.", "Screen.Button, Screen.TextField, App.", StringComparison.Ordinal));
            Assert.True(expected.SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    [Fact]
    public void Every_event_case_gives_its_problems()
    {
        foreach (var c in Cases["events"]!.AsArray())
        {
            var screen = c!["screen"]!.GetValue<string>();
            var drawn = c["drawn"]?.GetValue<string>() ?? screen;
            var got = Said(OuroScreenRules.EventProblems(Catalog, Screen(screen), c["event"], Screen(drawn)));
            Assert.True(Expected(c).SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    [Fact]
    public void The_cases_hold_accepted_and_refused_ones_of_each_kind()
    {
        foreach (var list in new[] { "catalogs", "trees", "events" })
            foreach (var ok in new[] { true, false })
                Assert.Contains(Cases[list]!.AsArray(), c => (c!["problems"]!.AsArray().Count == 0) == ok);
    }

    // Each of core's functions the cases list as taking an agent's catalog, and the one this kit has for it. When core adds
    // one, this fails until the kit's is tested here too.
    private static readonly Dictionary<string, Func<OuroComposedCatalog, IReadOnlyList<OuroTreeProblem>>?> Refusers = new()
    {
        ["loadCatalog"] = null,
        ["treeUpdateProblems"] = catalog => OuroComposed.TreeUpdateProblems(catalog, new JsonObject()),
        ["applyTreeUpdate"] = catalog => OuroComposed.ApplyTreeUpdate(catalog, new JsonObject { ["id"] = "root", ["component"] = "Card", ["props"] = new JsonObject(), ["children"] = new JsonArray() }, null, new JsonObject()).Problems,
        // Fluid isn't in this kit.
        ["compileFluid"] = null,
        // What reads mcpAppTreeResult and mcpAppTreeUpdateResult here.
        ["mcpAppTreeResult"] = catalog => new OuroComposedResult(OuroComposed.Version, "test", new JsonObject { ["id"] = "root", ["component"] = "Card", ["props"] = new JsonObject(), ["children"] = new JsonArray() }, null).Problems(catalog),
        ["mcpAppTreeUpdateResult"] = catalog => new OuroComposedResult(OuroComposed.Version, "test", null, null) { Update = new JsonObject() }.Problems(catalog),
    };

    [Fact]
    public void Each_function_that_takes_an_agents_catalog_refuses_a_screen_part_however_harmless_the_rest()
    {
        Assert.Equal(Refusers.Keys, Cases["refusers"]!.AsArray().Select(r => r!.GetValue<string>()));
        var screenParts = OuroScreenRules.Components.Keys.ToArray();
        var catalog = AgentCatalog([.. OuroComposed.Components.Keys, .. screenParts]);
        foreach (var (name, refuse) in Refusers)
            if (refuse is not null)
                foreach (var part in screenParts)
                    Assert.True(Said(refuse(catalog)).Any(p => p.Contains($"{part} is a screen part", StringComparison.Ordinal)), $"{name}: {part}");
        foreach (var part in screenParts)
        {
            var load = new JsonObject { ["catalogId"] = "test", ["components"] = new JsonObject { [part] = new JsonObject() } };
            Assert.Contains(part, Assert.Throws<InvalidDataException>(() => OuroComposedCatalog.Load(load)).Message);
        }
        // Without a screen part, an empty update is fine.
        Assert.Empty(OuroComposed.TreeUpdateProblems(AgentCatalog([.. OuroComposed.Components.Keys]), new JsonObject()));
    }

    [Fact]
    public void A_screens_catalog_holds_what_only_shows_things_Ouros_parts_and_the_apps()
    {
        var shown = OuroComposed.Components.Keys.Where(n => !OuroComposed.InputComponents.Contains(n));
        string[] want = [.. shown, .. OuroScreenRules.Components.Keys, .. Cases["parts"]!.AsObject().Select(p => p.Key)];
        Assert.Equal(want, Catalog.Components.Keys);
        Assert.Equal(0, Catalog.Screen);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, OuroScreenPart>)Catalog.Components).Add("App.Late", Catalog.Components["App.Wheel"]));
    }

    [Fact]
    public void Screen_TextField_is_a_screen_part()
    {
        Assert.Contains("Screen.TextField", OuroScreenRules.Components.Keys);
    }

    [Fact]
    public void Screen_TextField_numbers_changes_and_submits_without_a_value()
    {
        var field = OuroScreenRules.Components["Screen.TextField"];
        Assert.True(field.Spec.Props["label"].Required);
        Assert.Equal(OuroPropKind.String, field.Spec.Props["text"].Kind);
        Assert.Equal(OuroPropKind.String, field.Spec.Props["edit"].Kind);
        Assert.Equal(["text", "email", "password", "tel", "url", "search"], field.Spec.Props["type"].Values);
        Assert.Equal(new[] { "text", "edit" }, field.Events["change"].Value.Keys);
        Assert.Equal("string", field.Events["change"].Value["text"].Type);
        Assert.Equal("number", field.Events["change"].Value["edit"].Type);
        Assert.Empty(field.Events["submit"].Value);

        var tree = JsonNode.Parse("""
            { "id": "root", "component": "Stack", "props": {}, "children": [
              { "id": "to", "component": "Screen.TextField", "props": { "label": "Phone number or email", "type": "email", "text": "(555) 010-0123", "edit": "4" }, "children": [] }
            ] }
            """)!;
        Assert.Empty(OuroScreenRules.TreeProblems(Catalog, tree));
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, tree, JsonNode.Parse("""
            { "id": "to", "event": "change", "value": { "text": "(555) 010-0123", "edit": 5 } }
            """), tree));
        var nativeIntegerChange = new OuroScreenEvent("to", "change", new JsonObject { ["text"] = "(555) 010-0123", ["edit"] = 5L });
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, tree, nativeIntegerChange.ToJson(), tree));
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, tree, JsonNode.Parse("""{ "id": "to", "event": "submit" }"""), tree));

        var invalidEdit = (JsonNode)tree.DeepClone();
        invalidEdit["children"]![0]!["props"]!["edit"] = 4;
        Assert.Contains(OuroScreenRules.TreeProblems(Catalog, invalidEdit), p => p.Path == "/children/0/props/edit");
    }

    [Fact]
    public void Screen_TextField_counts_from_the_tree_and_ignores_stale_echoes()
    {
        var state = new OuroScreenTextFieldState();
        Assert.True(state.ReceiveTree("starting value", "4"));
        Assert.Equal("starting value", state.Text);
        Assert.True(state.UserChanged("(555) 010-0123"));
        Assert.Equal(5, state.Edit);
        Assert.Equal("(555) 010-0123", state.Text);

        var change = state.Change("to")!;
        Assert.Equal("change", change.Event);
        Assert.Equal("(555) 010-0123", change.Value!["text"]!.GetValue<string>());
        Assert.Equal(5, change.Value["edit"]!.GetValue<long>());
        Assert.False(state.ReceiveTree("stale value", "4"));
        Assert.Equal("(555) 010-0123", state.Text);
        Assert.False(state.ReceiveTree("(555) 010-0123", "5"));
        Assert.Null(state.Change("to"));
    }

    [Fact]
    public void Screen_TextField_holds_tree_echoes_until_composition_finishes()
    {
        var state = new OuroScreenTextFieldState();
        state.ReceiveTree("start", "4");
        state.CompositionStarted();
        state.UserChanged("に");
        Assert.False(state.ReceiveTree("に!", "5"));
        Assert.Equal("に", state.Text);
        Assert.Null(state.Change("to"));

        Assert.True(state.CompositionEnded());
        Assert.Equal("に!", state.Text);
        Assert.Null(state.Change("to"));

        state.CompositionStarted();
        state.UserChanged("日本");
        Assert.False(state.ReceiveTree("older", "5"));
        state.UserChanged("日本語");
        Assert.False(state.CompositionEnded());
        Assert.Equal("日本語", state.Text);
        Assert.Equal(7, state.Edit);
    }

    // Screen.Button is button.spec.json's, less the action a screen doesn't have, plus exact.
    [SameReleaseFact(CasesFile, ButtonFile)]
    public void Screen_Button_has_its_component_specs_props_and_events()
    {
        var spec = Read(ButtonFile);
        var part = OuroScreenRules.Components["Screen.Button"];
        var kinds = new Dictionary<string, OuroPropKind> { ["string"] = OuroPropKind.String, ["enum"] = OuroPropKind.Enum, ["boolean"] = OuroPropKind.Boolean };
        var want = spec["properties"]!.AsArray().Where(p => p!["type"]!.GetValue<string>() != "action").Select(p => (
            p!["name"]!.GetValue<string>(), kinds[p["type"]!.GetValue<string>()], p["required"]?.GetValue<bool>() ?? false,
            string.Join(",", p["values"]?.AsArray().Select(v => v!.GetValue<string>()) ?? Enumerable.Empty<string>()), p["default"]?.ToJsonString() ?? ""));
        var given = part.Spec.Props.Where(p => p.Key != "exact").Select(p => (
            p.Key, p.Value.Kind, p.Value.Required, string.Join(",", p.Value.Values ?? Array.Empty<string>()),
            p.Value.Default switch { null => "", bool b => b ? "true" : "false", var d => JsonValue.Create(d.ToString())!.ToJsonString() }));
        Assert.Equal(want, given);
        foreach (var (name, e) in part.Events)
        {
            var declared = spec["events"]!.AsArray().Single(s => s!["name"]!.GetValue<string>() == name)!;
            Assert.Equal((declared["value"] as JsonObject)?.Select(f => $"{f.Key}:{f.Value!["type"]}") ?? Enumerable.Empty<string>(), e.Value.Select(f => $"{f.Key}:{f.Value.Type}"));
        }
    }

    private static JsonObject Wheel(Action<JsonObject>? change = null)
    {
        var wheel = JsonNode.Parse("""
            { "description": "A wheel.", "namedBy": "name",
              "props": { "name": { "description": "Its name.", "type": { "kind": "string" } }, "options": { "description": "Where it stops.", "type": { "kind": "strings" } } },
              "events": { "pick": { "description": "It stopped.", "value": { "option": { "description": "Where.", "type": "string", "names": "options" } } } } }
            """)!.AsObject();
        change?.Invoke(wheel);
        return new JsonObject { ["App.Wheel"] = wheel };
    }

    private static Action<JsonObject> Field(string json) => w => w["events"]!["pick"]!["value"] = new JsonObject { ["option"] = JsonNode.Parse(json) };

    [Fact]
    public void An_apps_own_parts_are_refused_for_each_thing_they_get_wrong_and_taken_when_right()
    {
        Assert.Empty(OuroScreenRules.PartProblems(Wheel()));
        Assert.Empty(OuroScreenRules.PartProblems(JsonNode.Parse("""{ "App.Card": { "description": "The app's own.", "props": {} } }""")));
        var wrong = new (JsonNode Parts, string Says)[]
        {
            (new JsonArray(), "object of"),
            (new JsonObject { ["Wheel"] = Wheel()["App.Wheel"]!.DeepClone() }, "component Wheel: a screen part of your own is named App."),
            (new JsonObject { ["Screen.Wheel"] = Wheel()["App.Wheel"]!.DeepClone() }, "App. and then"),
            (new JsonObject { ["App.big wheel"] = Wheel()["App.Wheel"]!.DeepClone() }, "App. and then"),
            (Wheel(w => w["props"] = JsonNode.Parse("""{ "name": { "description": "Its name.", "type": { "kind": "path" } } }""")), "component App.Wheel: prop name is path"),
            (Wheel(w => w["covers"] = "yes"), "covers is true or false"),
            (Wheel(w => w["exact"] = "yes"), "exact is true or false"),
            (Wheel(w => w["cover"] = true), "has no cover; it holds"),
            (Wheel(w => { w.Remove("namedBy"); w.Remove("events"); w["covers"] = true; }), "covers the screen, so namedBy"),
            (Wheel(w => w["props"]!["disabled"] = JsonNode.Parse("""{ "description": "A flag.", "type": { "kind": "boolean", "default": true } }""")), "prop disabled is a boolean that is false"),
            (Wheel(w => w["props"]!["exact"] = JsonNode.Parse("""{ "description": "A flag.", "type": { "kind": "string" } }""")), "prop exact is a boolean that is false"),
            (Wheel(w => w["events"] = JsonNode.Parse("""{ "change": { "description": "Turned.", "value": { "edit": { "description": "No number.", "type": "boolean" } } } }""")), "change's edit is a number"),
            (Wheel(w => w["events"] = JsonNode.Parse("""{ "pick": { "description": "It stopped.", "values": {} } }""")), "event pick has no values"),
            (Wheel(w => w["events"] = JsonNode.Parse("""{ "constructor": { "description": "It stopped." } }""")), "event constructor starts with"),
            (Wheel(w => w["events"]!["pick"]!["value"] = JsonNode.Parse("""{ "constructor": { "description": "Where.", "type": "string" } }""")), "pick's constructor starts with"),
            (Wheel(Field("""{ "type": "string" }""")), "pick's option is { description"),
            (Wheel(Field("""{ "description": "Where.", "type": "string", "name": "options" }""")), "pick's option has no name;"),
            (Wheel(Field("""{ "description": "Where.", "type": "strings", "names": "options", "all": "yes" }""")), "can say all only"),
            (Wheel(Field("""{ "description": "Where.", "type": "strings", "all": true }""")), "can say all only"),
            (Wheel(Field("""{ "description": "Where.", "type": "string", "names": "options", "all": true }""")), "can say all only"),
            (Wheel(w => w["namedBy"] = "options"), "namedBy is one of its string props"),
            (Wheel(w => w.Remove("namedBy")), "which prop a screen reader speaks"),
            (Wheel(w => w["events"] = new JsonArray()), "events is an object"),
            (Wheel(w => w["events"] = JsonNode.Parse("""{ "pick": {} }""")), "event pick is { description"),
            (Wheel(w => w["events"]!["pick"]!["value"] = new JsonObject()), "leave it out"),
            (Wheel(Field("""{ "description": "Where.", "type": "object" }""")), "its type is string"),
            (Wheel(Field("""{ "description": "Where.", "type": "string", "names": "name" }""")), "names children or one of its strings props"),
            (Wheel(Field("""{ "description": "Where.", "type": "string", "names": "children" }""")), "names children or one of its strings props"),
            (Wheel(Field("""{ "description": "Where.", "type": "number", "names": "options" }""")), "is text or a list of text"),
        };
        foreach (var (parts, says) in wrong)
        {
            Assert.Contains(says, string.Join(" ", OuroScreenRules.PartProblems(parts)));
            if (parts is JsonObject o) Assert.Contains(says, Assert.Throws<InvalidDataException>(() => OuroScreenRules.Catalog(o)).Message);
        }
    }

    [Fact]
    public void An_events_check_answers_whatever_a_kit_hands_it_and_never_throws()
    {
        var home = Screen("home");
        var press = JsonNode.Parse("""{ "id": "send", "event": "press" }""");
        JsonObject deep = new() { ["id"] = "d", ["component"] = "Stack", ["props"] = new JsonObject(), ["children"] = new JsonArray() };
        for (var i = 0; i < 20_000; i++) deep = new() { ["id"] = "d", ["component"] = "Stack", ["props"] = new JsonObject(), ["children"] = new JsonArray(deep) };
        Assert.Single(OuroScreenRules.TreeProblems(Catalog, deep));
        foreach (var bad in new JsonNode?[] { null, 5, "home", new JsonObject(), JsonNode.Parse("""{ "id": "home", "props": null }"""), deep })
        {
            Assert.Single(OuroScreenRules.EventProblems(Catalog, bad, press, home));
            Assert.Single(OuroScreenRules.EventProblems(Catalog, home, press, bad));
        }
        // A child nobody can read is passed over, and a part this catalog lacks takes no events.
        var odd = (JsonObject)home.DeepClone();
        var children = odd["children"]!.AsArray();
        children.Insert(0, JsonNode.Parse("""{ "id": "x", "component": "App.Gone", "props": {}, "children": [] }"""));
        children.Insert(0, null);
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, odd, press, odd));
        var list = JsonNode.Parse("""{ "id": "l", "component": "App.List", "props": { "name": "Shopping" }, "children": [null, { "id": "milk", "component": "App.Row", "props": {}, "children": [] }] }""");
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, list, JsonNode.Parse("""{ "id": "l", "event": "reorder", "value": { "order": ["milk"], "id": "milk" } }"""), list));
        Assert.Equal("/event", OuroScreenRules.EventProblems(Catalog, odd, JsonNode.Parse("""{ "id": "x", "event": "press" }"""), odd)[0].Path);
        var infinite = new JsonObject { ["id"] = "note", ["event"] = "change", ["value"] = new JsonObject { ["text"] = "", ["edit"] = double.PositiveInfinity } };
        Assert.Equal("/value/edit", OuroScreenRules.EventProblems(Catalog, home, infinite, home)[0].Path);
    }

    [Fact]
    public void A_kits_event_is_the_JSON_core_reads()
    {
        var e = new OuroScreenEvent("list", "reorder", new JsonObject { ["order"] = new JsonArray("eggs", "milk"), ["id"] = "eggs" }, OuroPressOrigin.AssistiveTechnology);
        Assert.Equal("""{"id":"list","event":"reorder","value":{"order":["eggs","milk"],"id":"eggs"},"origin":"assistive-technology"}""", OuroJson.Write(e.ToJson()));
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, Screen("home"), e.ToJson(), Screen("home")));
        Assert.Equal("""{"id":"send","event":"press"}""", OuroJson.Write(new OuroScreenEvent("send", "press").ToJson()));
    }

    // OuroScreen's turns (src/Ouro.UI.Windows/OuroScreenTurns.cs): what the gallery's screen page does on Windows, off it.
    private static JsonObject Photos(int count, bool sent = false) => JsonNode.Parse($$"""
        { "id": "photos", "component": "Card", "props": {}, "children": [
          { "id": "title", "component": "Heading", "props": { "text": "Holiday photos" }, "children": [] },
          { "id": "send", "component": "Screen.Button", "props": { "label": "{{(sent ? "Sent" : $"Send {count} photos")}}", "disabled": {{(sent ? "true" : "false")}} }, "children": [] },
          { "id": "all", "component": "Screen.Button", "props": { "label": "Select all", "variant": "outline" }, "children": [] },
          { "id": "delete", "component": "Screen.Button", "props": { "label": "Delete {{count}} photos", "tone": "destructive", "exact": true }, "children": [] }
        ] }
        """)!.AsObject();

    private static JsonObject AddressTree(string text = "maya@", string edit = "4") => new()
    {
        ["id"] = "root",
        ["component"] = "Stack",
        ["props"] = new JsonObject(),
        ["children"] = new JsonArray(new JsonObject
        {
            ["id"] = "to",
            ["component"] = "Screen.TextField",
            ["props"] = new JsonObject { ["label"] = "Phone number or email", ["text"] = text, ["edit"] = edit },
            ["children"] = new JsonArray(),
        }),
    };

    private static (OuroScreenTurns Turns, List<OuroScreenEvent> Got, TaskCompletionSource Gate) Turns(JsonObject tree, Func<OuroScreenEvent, JsonObject?> answer)
    {
        var got = new List<OuroScreenEvent>();
        var gate = new TaskCompletionSource();
        var turns = new OuroScreenTurns { Catalog = OuroScreenRules.Catalog(), Tree = tree };
        Assert.Empty(OuroScreenRules.TreeProblems(turns.Catalog, tree));
        turns.Answer = async e =>
        {
            got.Add(e);
            await gate.Task;
            if (answer(e) is { } next) turns.Tree = next;
        };
        return (turns, got, gate);
    }

    [Fact]
    public async Task A_second_tap_is_refused_once_the_app_has_disabled_the_button()
    {
        var (turns, got, gate) = Turns(Photos(3), e => Photos(3, sent: true));
        var first = turns.Act(new OuroScreenEvent("send", "press", null, OuroPressOrigin.Pointer));
        // The second tap lands while the app is still answering the first, on the button as it was.
        Assert.True(turns.Act(new OuroScreenEvent("send", "press", null, OuroPressOrigin.Pointer)).IsCompleted);
        Assert.Single(got);
        gate.SetResult();
        await first;
        Assert.Equal(OuroPressOrigin.Pointer, Assert.Single(got).Origin);
        Assert.Equal((1, 1), (turns.Counted, turns.Refused));
        Assert.Equal("/id \"send\" is disabled.", $"{turns.Refusal!.Path} {turns.Refusal.Message}");
    }

    [Fact]
    public async Task A_tap_on_Delete_3_photos_is_refused_once_it_has_become_5_and_counts_on_the_5()
    {
        var (turns, got, gate) = Turns(Photos(3), e => e.Id == "all" ? Photos(5) : null);
        var first = turns.Act(new OuroScreenEvent("all", "press", null, OuroPressOrigin.Keyboard));
        _ = turns.Act(new OuroScreenEvent("delete", "press", null, OuroPressOrigin.Pointer));
        gate.SetResult();
        await first;
        Assert.Equal(new[] { "all" }, got.Select(e => e.Id));
        Assert.Equal("/id \"delete\" changed after the person acted.", $"{turns.Refusal!.Path} {turns.Refusal.Message}");
        // The person sees five now, and their tap on it counts.
        await turns.Act(new OuroScreenEvent("delete", "press", null, OuroPressOrigin.AssistiveTechnology));
        Assert.Equal(new[] { "all", "delete" }, got.Select(e => e.Id));
        Assert.Equal((2, 1), (turns.Counted, turns.Refused));
    }

    [Fact]
    public async Task A_text_change_is_delivered_before_submit_and_submit_has_no_value()
    {
        var (turns, got, gate) = Turns(AddressTree(), _ => null);
        var state = new OuroScreenTextFieldState();
        state.ReceiveTree("maya@", "4");
        state.UserChanged("maya@example.com");
        var changeEvent = state.Change("to")!;
        Assert.Empty(OuroScreenRules.EventProblems(turns.Catalog!, AddressTree(), changeEvent.ToJson(), AddressTree()));
        var change = turns.Act(changeEvent);
        _ = turns.Act(new OuroScreenEvent("to", "submit"));

        Assert.Equal(new[] { "change" }, got.Select(e => e.Event));
        gate.SetResult();
        await change;
        await turns.WhenIdle;

        Assert.Equal(new[] { "change", "submit" }, got.Select(e => e.Event));
        Assert.Equal(5, got[0].Value!["edit"]!.GetValue<long>());
        Assert.Equal("maya@example.com", got[0].Value!["text"]!.GetValue<string>());
        Assert.Null(got[1].Value);
    }

    [Fact]
    public async Task A_final_text_change_can_use_the_tree_that_removed_its_field()
    {
        var old = AddressTree();
        var (turns, got, gate) = Turns(old, _ => null);
        turns.Tree = new JsonObject { ["id"] = "root", ["component"] = "Stack", ["props"] = new JsonObject(), ["children"] = new JsonArray() };
        var change = turns.Act(new OuroScreenEvent("to", "change", new JsonObject { ["text"] = "maya@example.com", ["edit"] = 5L }), old);

        gate.SetResult();
        await change;
        await turns.WhenIdle;

        Assert.Equal("change", Assert.Single(got).Event);
        Assert.Equal(0, turns.Refused);
    }
}

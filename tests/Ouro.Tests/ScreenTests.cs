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
    internal const string PageCasesFile = "vendor/core/screens-page.cases.json";
    internal const string ButtonFile = "vendor/core/components/button.spec.json";

    // Core's deepest case nests past what OuroJson.Read takes, so that its check can say where.
    private static readonly JsonObject Cases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), CasesFile)), documentOptions: new System.Text.Json.JsonDocumentOptions { MaxDepth = 2048 })!.AsObject();
    private static readonly JsonObject PageCases = JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), PageCasesFile)), documentOptions: new System.Text.Json.JsonDocumentOptions { MaxDepth = 2048 })!.AsObject();

    private static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog(Cases["parts"]!.AsObject());
    private static readonly OuroScreenCatalog PageCatalog = OuroScreenRules.Catalog(WithoutPartsToCome(PageCases["parts"]!.AsObject()));

    private static JsonObject Screen(string name) => Cases["screens"]![name]!.AsObject();

    private static string[] Said(IEnumerable<OuroTreeProblem> problems) => problems.Select(p => $"{p.Path} {p.Message}").ToArray();

    private static string[] Expected(JsonNode c, string? added = null) => c["problems"]!.AsArray().Select(p =>
    {
        var message = p!["message"]!.GetValue<string>();
        if (added is not null) message = message.Replace($"{added}App.", "Screen.Button, Screen.TextField, Screen.OtpField, Screen.Centered, Screen.Page, Screen.TwoPages, App.", StringComparison.Ordinal);
        return $"{p["path"]!.GetValue<string>()} {message}";
    }).ToArray();

    private static bool HasComponent(JsonNode? node, string name) =>
        node is JsonObject o && (o["component"]?.GetValue<string>() == name || o["children"] is JsonArray children && children.Any(child => HasComponent(child, name)));

    // What a newer core draws and this kit doesn't yet: its screen parts, and these props of a page. A case that holds one waits for its port.
    private static readonly string[] PagePropsToCome = ["more", "moreLabel", "loadingMoreLabel", "show"];

    // And what an app's own part can't say here yet: which props name a child, or are a colour. The cases' props of those kinds.
    private static string[] PartKeysToCome => ["slots", "showsOnly", "colors"];

    private static JsonObject WithoutPartsToCome(JsonObject parts)
    {
        var known = parts.DeepClone().AsObject();
        foreach (var (_, part) in known)
            foreach (var key in PartKeysToCome) part!.AsObject().Remove(key);
        return known;
    }

    private static bool UsesPartToCome(string component, JsonObject node) =>
        PageCases["parts"]![component] is { } part && node["props"] is JsonObject props
        && PartKeysToCome.Any(key => part[key] is JsonArray named && named.Any(n => props.ContainsKey(n!.GetValue<string>())));

    private static bool DrawnHere(JsonNode? node) =>
        node is not JsonObject o || (o["component"] is not JsonValue c || c.GetValue<string>() is var name && (!name.StartsWith("Screen.", StringComparison.Ordinal) || OuroScreenRules.Components.ContainsKey(name))
            && !UsesPartToCome(name, o) && !(name == "Screen.Page" && o["props"] is JsonObject props && PagePropsToCome.Any(props.ContainsKey)))
        && (o["children"] is not JsonArray children || children.All(DrawnHere));

    private static JsonObject PageTree(string props, string children) =>
        JsonNode.Parse($$"""{ "id": "page", "component": "Screen.Page", "props": {{props}}, "children": {{children}} }""")!.AsObject();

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
            Assert.True(Expected(c, added: "Screen.Button, ").SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    [Fact]
    public void Every_core_page_tree_case_gives_its_problems()
    {
        var cases = PageCases["trees"]!.AsArray().Where(c => HasComponent(c!["tree"], "Screen.Page") && DrawnHere(c["tree"])).ToList();
        Assert.Contains(cases, c => Why(c!) == "A page with a button and a line that stay at its bottom");
        foreach (var c in cases)
        {
            var got = Said(OuroScreenRules.TreeProblems(PageCatalog, c!["tree"]));
            var expected = Expected(c).Select(WithoutTabs);
            Assert.True(expected.SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    // This kit has no tabs yet, so its fixes don't name them.
    internal static string WithoutTabs(string problem) => problem
        .Replace("make it the root, a tab's page, or one of a Screen.TwoPages.", "make it the root, or one of a Screen.TwoPages.", StringComparison.Ordinal)
        .Replace("make it the root, or what a tab shows.", "make it the root.", StringComparison.Ordinal);

    [Fact]
    public void Every_core_two_pages_tree_case_gives_its_problems()
    {
        var cases = PageCases["trees"]!.AsArray().Where(c => HasComponent(c!["tree"], "Screen.TwoPages") && DrawnHere(c["tree"])).ToList();
        Assert.True(cases.Count >= 10, $"only {cases.Count} of core's two-page trees are drawn here");
        foreach (var c in cases)
        {
            var got = Said(OuroScreenRules.TreeProblems(PageCatalog, c!["tree"]));
            Assert.True(Expected(c).Select(WithoutTabs).SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    // Core's welcome page holds a Screen.Picture, which this kit doesn't draw yet (#221), so an app's own part with the same id stands in.
    [Fact]
    public void Every_core_centred_tree_case_gives_its_problems()
    {
        static void Swap(JsonNode? n)
        {
            if (n is not JsonObject o) return;
            if (o["component"]?.GetValue<string>() == "Screen.Picture") (o["component"], o["props"]) = ("App.Note", new JsonObject { ["label"] = "A waving hand" });
            foreach (var child in o["children"] as JsonArray ?? []) Swap(child);
        }
        var cases = PageCases["trees"]!.AsArray().Where(c => HasComponent(c!["tree"], "Screen.Centered")).ToList();
        Assert.True(cases.Count >= 5, $"only {cases.Count} of core's trees have a centred group");
        foreach (var c in cases)
        {
            var tree = c!["tree"]!.DeepClone();
            Swap(tree);
            var got = Said(OuroScreenRules.TreeProblems(PageCatalog, tree));
            Assert.True(Expected(c).Select(WithoutTabs).SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    [SameReleaseFact(PageCasesFile, "vendor/core/components/centered.spec.json")]
    public void Screen_Centered_has_its_spec_props()
    {
        var spec = Read("vendor/core/components/centered.spec.json");
        var part = OuroScreenRules.Components["Screen.Centered"];
        var gap = Assert.Single(spec["properties"]!.AsArray())!;
        Assert.Equal(["gap", "children"], part.Spec.Props.Keys);
        Assert.Equal(gap["values"]!.AsArray().Select(v => v!.GetValue<string>()), part.Spec.Props["gap"].Values);
        Assert.Equal(gap["default"]!.GetValue<string>(), part.Spec.Props["gap"].Default);
        Assert.Equal(OuroPropKind.Children, part.Spec.Props["children"].Kind);
        Assert.Empty(part.Events);
    }

    [Fact]
    public void Two_pages_go_where_core_puts_them()
    {
        var cases = PageCases["layouts"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            var pages = c!["pages"]!;
            var got = OuroScreenRules.TwoPagesLayout(pages["first"]!.GetValue<string>(), pages["second"]!.GetValue<string>(), pages["main"]!.GetValue<string>(), pages["top"]?.GetValue<string>(), Room(c["room"]!));
            var want = c["places"]!.AsArray().Select(p => new OuroPagePlace(p!["page"]!.GetValue<string>(), p["start"]!.GetValue<double>(), p["top"]!.GetValue<double>(), p["width"]!.GetValue<double>(), p["height"]!.GetValue<double>()));
            Assert.True(want.SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }

        static OuroPagesRoom Room(JsonNode room) => new(room["width"]!.GetValue<double>(), room["height"]!.GetValue<double>(), room["tabs"]?.GetValue<double>() ?? 0,
            room["fold"] is { } fold ? new OuroFold(fold["runs"]!.GetValue<string>() == "upright", fold["from"]!.GetValue<double>(), fold["to"]!.GetValue<double>(), fold["bent"]!.GetValue<bool>()) : null);
    }

    [Fact]
    public void A_footer_goes_where_core_puts_it()
    {
        var cases = PageCases["footers"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            double Room(string key) => c!["room"]![key]!.GetValue<double>();
            var place = OuroScreenRules.PageFooterPlace(new(Room("height"), Room("keyboard"), Room("top"), Room("content"), Room("footer")));
            var want = c!["place"]!;
            Assert.True(place == new OuroFooterPlace(want["stays"]!.GetValue<bool>(), want["from"]!.GetValue<double>(), want["scrolls"]!.GetValue<double>()), $"{Why(c)}: {place}");
        }
    }

    // Core's own cases for these two use a field and a sheet of Ouro's, which this kit doesn't draw yet.
    [Fact]
    public void A_footer_holds_only_buttons_and_lines_and_what_covers_a_page_has_a_title_of_its_own()
    {
        var note = """{ "id": "note", "component": "App.Note", "props": { "label": "Note" }, "children": [] }""";
        Assert.Contains(
            "/props/footer footer holds buttons and short lines, and \"note\" is a App.Note. Fix: make it a Screen.Button or a Text, or leave it out here.",
            Said(OuroScreenRules.TreeProblems(PageCatalog, PageTree("""{ "title": "Reminders", "footer": ["note"] }""", $"[{note}]"))));

        var heading = """{ "id": "h", "component": "Heading", "props": { "text": "Scan", "level": 1 }, "children": [] }""";
        var covering = PageTree("""{ "title": "Reminders", "hideTitle": true }""", $$"""[{ "id": "sheet", "component": "App.Sheet", "props": { "title": "Scan" }, "children": [{{heading}}] }]""");
        Assert.Contains("/children/0/children/0/props/level What covers the page has a title of its own. Fix: use level 2 or 3.", Said(OuroScreenRules.TreeProblems(PageCatalog, covering)));
    }

    [Fact]
    public void Every_core_page_event_case_gives_its_problems()
    {
        foreach (var c in PageCases["events"]!.AsArray())
        {
            var screen = PageCases["screens"]![c!["screen"]!.GetValue<string>()];
            var drawn = c["drawn"] is { } named ? PageCases["screens"]![named.GetValue<string>()] : screen;
            if (!HasComponent(screen, "Screen.Page") || !DrawnHere(screen) || !DrawnHere(drawn)) continue;
            var got = Said(OuroScreenRules.EventProblems(PageCatalog, screen, c["event"], drawn));
            Assert.True(Expected(c).SequenceEqual(got), $"{Why(c)}: {string.Join("; ", got)}");
        }
    }

    [SameReleaseFact(PageCasesFile, "vendor/core/components/page.spec.json")]
    public void Screen_Page_has_its_spec_props_events_and_children_slot()
    {
        var spec = Read("vendor/core/components/page.spec.json");
        var part = OuroScreenRules.Components["Screen.Page"];
        var kinds = new Dictionary<string, OuroPropKind> { ["string"] = OuroPropKind.String, ["enum"] = OuroPropKind.Enum, ["boolean"] = OuroPropKind.Boolean };
        var want = spec["properties"]!.AsArray().Select(p => (
            p!["name"]!.GetValue<string>(), kinds[p["type"]!.GetValue<string>()], p["required"]?.GetValue<bool>() ?? false,
            string.Join(",", p["values"]?.AsArray().Select(v => v!.GetValue<string>()) ?? Enumerable.Empty<string>()), p["default"]?.ToJsonString() ?? ""));
        var given = part.Spec.Props.Where(p => p.Key != "children").Where(p => p.Key != "fadesIn" || want.Any(w => w.Item1 == "fadesIn")).Select(p => (
            p.Key, p.Value.Kind, p.Value.Required, string.Join(",", p.Value.Values ?? Array.Empty<string>()),
            p.Value.Default switch { null => "", bool b => b ? "true" : "false", var d => JsonValue.Create(d.ToString())!.ToJsonString() }));
        Assert.Equal(want, given);
        Assert.Equal(OuroPropKind.Children, part.Spec.Props["children"].Kind);
        Assert.Contains(spec["slots"]!.AsArray(), s => s!["name"]!.GetValue<string>() == "content");
        Assert.Contains(part.Events.Keys, name => name == spec["events"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public void A_page_is_the_root_and_refresh_is_checked_against_its_state()
    {
        var page = JsonNode.Parse("""
            { "id": "page", "component": "Screen.Page", "props": { "title": "Orders", "refreshable": true },
              "children": [{ "id": "lemons", "component": "Text", "props": { "text": "Lemons" }, "children": [] }] }
            """)!.AsObject();
        Assert.Empty(OuroScreenRules.TreeProblems(Catalog, page));

        var nested = JsonNode.Parse("""
            { "id": "root", "component": "Stack", "props": {}, "children": [
              { "id": "page", "component": "Screen.Page", "props": { "title": "Orders" }, "children": [] }] }
            """);
        Assert.Equal(
            ["/children/0/component Screen.Page is a whole screen, so it holds the others. Fix: make it the root, or one of a Screen.TwoPages."],
            Said(OuroScreenRules.TreeProblems(Catalog, nested)));

        var heading = JsonNode.Parse("""
            { "id": "page", "component": "Screen.Page", "props": { "title": "Orders" }, "children": [
              { "id": "heading", "component": "Heading", "props": { "text": "Today", "level": 1 }, "children": [] }] }
            """);
        Assert.Equal(
            ["/children/0/props/level The page's title is its one level 1 heading. Fix: use level 2 or 3."],
            Said(OuroScreenRules.TreeProblems(Catalog, heading)));

        var refresh = JsonNode.Parse("""{ "id": "page", "event": "refresh" }""");
        Assert.Empty(OuroScreenRules.EventProblems(Catalog, page, refresh, page));

        var busy = (JsonObject)page.DeepClone();
        busy["props"]!["refreshing"] = true;
        Assert.Equal(
            ["/id \"page\" is refreshing."],
            Said(OuroScreenRules.EventProblems(Catalog, busy, refresh, busy)));

        var notRefreshable = (JsonObject)page.DeepClone();
        notRefreshable["props"]!["refreshable"] = false;
        Assert.Equal(
            ["/id \"page\" isn't refreshable."],
            Said(OuroScreenRules.EventProblems(Catalog, notRefreshable, refresh, notRefreshable)));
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
        foreach (var part in OuroScreenRules.Components.Keys)
        {
            var catalog = AgentCatalog([.. OuroComposed.Components.Keys, part]);
            foreach (var (name, refuse) in Refusers)
                if (refuse is not null) Assert.True(Said(refuse(catalog)).Any(p => p.Contains($"{part} is a screen part", StringComparison.Ordinal)), $"{name}: {part}");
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

    private static JsonObject RefreshablePage(bool refreshing = false) => JsonNode.Parse($$"""
        { "id": "page", "component": "Screen.Page", "props": { "title": "Orders", "refreshable": true, "refreshing": {{refreshing.ToString().ToLowerInvariant()}} },
          "children": [{ "id": "lemons", "component": "Text", "props": { "text": "Lemons" }, "children": [] }] }
        """)!.AsObject();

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
    public async Task A_second_tap_is_refused_once_another_page_has_taken_over_even_with_a_button_of_the_same_id()
    {
        var there = true;
        var (turns, got, gate) = Turns(Photos(3), _ => { there = false; return Photos(3); });
        var first = turns.Act(new OuroScreenEvent("send", "press", null, OuroPressOrigin.Pointer), () => there);
        _ = turns.Act(new OuroScreenEvent("send", "press", null, OuroPressOrigin.Pointer), () => there);
        gate.SetResult();
        await first;
        Assert.Single(got);
        Assert.Equal((1, 1), (turns.Counted, turns.Refused));
        Assert.Equal("/id \"send\" is no longer on the screen.", $"{turns.Refusal!.Path} {turns.Refusal.Message}");
    }

    [Fact]
    public async Task A_queued_refresh_waits_for_its_turn_and_is_refused_when_the_page_is_still_refreshing()
    {
        var gate = new TaskCompletionSource();
        var got = new List<OuroScreenEvent>();
        var turns = new OuroScreenTurns { Catalog = OuroScreenRules.Catalog(), Tree = RefreshablePage() };
        turns.Answer = async e =>
        {
            got.Add(e);
            await gate.Task;
            turns.Tree = RefreshablePage(refreshing: true);
        };
        var first = turns.Act(new OuroScreenEvent("page", "refresh", null, OuroPressOrigin.Keyboard));
        var second = turns.ActAndWait(new OuroScreenEvent("page", "refresh", null, OuroPressOrigin.Pointer));

        Assert.False(second.IsCompleted);
        gate.SetResult();
        await first;
        await second;

        Assert.Equal(new OuroPressOrigin?[] { OuroPressOrigin.Keyboard }, got.Select(e => e.Origin));
        Assert.Equal((1, 1), (turns.Counted, turns.Refused));
        Assert.Equal("/id \"page\" is refreshing.", $"{turns.Refusal!.Path} {turns.Refusal.Message}");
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
}

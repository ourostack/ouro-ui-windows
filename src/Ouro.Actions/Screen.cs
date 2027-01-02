// Ouro's screen parts, ported from ouro-ui-core's screen.mts (vendor/core/ouro-screen.mts): what an app's own code may put
// on its own screen, and what each part tells the app a person did. A preview: it can change without notice until an app
// has shipped with it on iPhone, Android and the web. Decision: core docs/decisions/2026-12-29-screen-components.md.
//
// Every name here has a dot: `Screen.` for Ouro's, `App.` for an app's own. No agent's catalog may hold one
// (OuroComposed.AgentCatalogProblems), so an agent's card can never draw a part of the app around it. A screen's catalog
// is an OuroScreenCatalog, which nothing that takes an agent's catalog takes. Ouro.UI.Windows' OuroScreen draws a screen.
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ouro.Actions;

/// <summary>One field an event sends with it (core's <c>ScreenEventField</c>).</summary>
/// <param name="Description">What it says, for the app's builder.</param>
/// <param name="Type">string, strings, boolean or number.</param>
/// <param name="Names">Its text names something on the screen now: "children" for the ids of the part's own children, or one of the part's strings props.</param>
/// <param name="All">With <paramref name="Names"/>, for strings: every one of them exactly once, as a new order is.</param>
public sealed record OuroScreenField(string Description, string Type, string? Names = null, bool All = false);

/// <summary>What a person can do to a part, and every field it sends each time (core's <c>ScreenEvent</c>).</summary>
public sealed record OuroScreenEventSpec(string Description, IReadOnlyDictionary<string, OuroScreenField> Value);

/// <summary>A part a screen may hold (core's <c>ScreenPart</c>).</summary>
/// <param name="Spec">What it's for, and its props.</param>
/// <param name="Events">What a person can do to it.</param>
/// <param name="NamedBy">The prop a screen reader speaks.</param>
/// <param name="Covers">It covers everything outside it, as a sheet does.</param>
/// <param name="Exact">What a person does to it, or to anything in it, counts only while it is just as they saw it, as a confirm question is.</param>
/// <param name="Slots">Its strings props that name its own children, each in one place, such as a page's footer.</param>
/// <param name="ContentOnly">The one part its children may be, as the two pages of a Screen.TwoPages are.</param>
public sealed record OuroScreenPart(OuroComponentSpec Spec, IReadOnlyDictionary<string, OuroScreenEventSpec> Events, string? NamedBy = null, bool Covers = false, bool Exact = false, IReadOnlyList<string>? Slots = null, string? ContentOnly = null);

/// <summary>
/// What draws an app's own screens: HX's components that only show things, Ouro's screen parts and the app's own (core's
/// <c>ScreenCatalog</c>). Make one with <see cref="OuroScreenRules.Catalog"/>. It isn't an <see cref="OuroComposedCatalog"/>,
/// so nothing that takes an agent's catalog takes it, and nobody can add a part once it's made.
/// </summary>
public sealed class OuroScreenCatalog
{
    internal OuroScreenCatalog(Dictionary<string, OuroScreenPart> components)
    {
        Components = new ReadOnlyDictionary<string, OuroScreenPart>(components);
        // A screen has no actions: a press goes to the app's own code as an event.
        Shown = new OuroComposedCatalog("screen", new ReadOnlyDictionary<string, OuroComponentSpec>(components.ToDictionary(c => c.Key, c => c.Value.Spec, StringComparer.Ordinal)), new Dictionary<string, OuroCatalogAction>());
    }

    /// <summary>The version of the screen parts it was made with (<see cref="OuroScreenRules.Version"/>).</summary>
    public int Screen => OuroScreenRules.Version;

    /// <summary>Every part a screen may hold, by name, in core's order: HX's, Ouro's, then the app's.</summary>
    public IReadOnlyDictionary<string, OuroScreenPart> Components { get; }

    // The tree's own check reads the components as a catalog does. It never leaves this assembly, so no card takes it.
    internal OuroComposedCatalog Shown { get; }
}

/// <summary>
/// What a kit tells the app a person did to a part of its screen: the node's id, the event, its value, and how it arrived,
/// for the app's record only (core's <c>ScreenEventMessage</c>). A program can send any origin, so it proves nothing.
/// </summary>
public sealed record OuroScreenEvent(string Id, string Event, JsonObject? Value = null, OuroPressOrigin? Origin = null)
{
    /// <summary>The event as JSON, <c>{ id, event, value?, origin? }</c>, as core writes it.</summary>
    public JsonObject ToJson()
    {
        var o = new JsonObject { ["id"] = Id, ["event"] = Event };
        if (Value is not null) o["value"] = Value.DeepClone();
        if (Origin is { } origin) o["origin"] = OuroComposed.OriginName(origin);
        return o;
    }
}

/// <summary>What a page with a footer has to fill, and how tall its parts are at the person's text size (core's <c>FooterRoom</c>).</summary>
/// <param name="Height">The page's own height.</param>
/// <param name="Keyboard">How much of that the on-screen keyboard covers, from the bottom; 0 when it is away, or floats.</param>
/// <param name="Top">What the page keeps clear at its top: its bar.</param>
/// <param name="Content">All it holds but the footer, with its margins.</param>
/// <param name="Footer">The footer with its margins.</param>
public readonly record struct OuroFooterRoom(double Height, double Keyboard, double Top, double Content, double Footer);

/// <summary>Where a page's footer goes (core's <c>FooterPlace</c>).</summary>
/// <param name="Stays">It stays where it is while the rest scrolls. Otherwise it comes after the rest and scrolls with it.</param>
/// <param name="From">Where its top is, from the page's top, before anything is scrolled.</param>
/// <param name="Scrolls">How far the page scrolls: enough for the last thing to come clear of the footer, and no more.</param>
public readonly record struct OuroFooterPlace(bool Stays, double From, double Scrolls);

/// <summary>A fold that crosses a <c>Screen.TwoPages</c> (core's <c>PagesRoom.fold</c>).</summary>
/// <param name="Upright">It runs up and down, like a book's spine. Otherwise it runs from side to side, like a laptop's hinge.</param>
/// <param name="From">Where it begins: from the start side for an upright one, which is the right in a right-to-left language, and from the top for one across.</param>
/// <param name="To">Where it ends; the same as <paramref name="From"/> when it has no width.</param>
/// <param name="Bent">Half folded, rather than lying flat.</param>
public readonly record struct OuroFold(bool Upright, double From, double To, bool Bent);

/// <summary>What a <c>Screen.TwoPages</c> has to fill (core's <c>PagesRoom</c>). An on-screen keyboard never changes it.</summary>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How tall it is.</param>
/// <param name="Tabs">In a tab, how wide a column the tabs take at the start of a window this size. Give the whole window as the room.</param>
/// <param name="Fold">The fold, when it crosses the room.</param>
public readonly record struct OuroPagesRoom(double Width, double Height, double Tabs = 0, OuroFold? Fold = null);

/// <summary>Where a page goes, from the room's top and its start side (core's <c>PagePlace</c>).</summary>
public readonly record struct OuroPagePlace(string Page, double Start, double Top, double Width, double Height);

/// <summary>
/// Ouro's screen parts (core's <c>screen.mts</c>), a preview: the parts an app's own screen may hold, the check on its tree,
/// and the check on each thing a person does to it.
/// </summary>
public static class OuroScreenRules
{
    /// <summary>0 while the screen parts are a preview (core's <c>SCREEN_VERSION</c>).</summary>
    public const int Version = 0;

    private static OuroComposedProp Choice(string description, string[] values, string fallback) => new(description, OuroPropKind.Enum, false, values, fallback);

    private static OuroComposedProp Flag(string description) => new(description, OuroPropKind.Boolean, false, null, false);

    /// <summary>Ouro's own screen parts (core's <c>SCREEN_COMPONENTS</c>). One joins when web, Apple and Android all draw it; until then it is a preview.</summary>
    public static readonly IReadOnlyDictionary<string, OuroScreenPart> Components = new ReadOnlyDictionary<string, OuroScreenPart>(new Dictionary<string, OuroScreenPart>(StringComparer.Ordinal)
    {
        ["Screen.Button"] = new(
            new("A control a person presses to do one thing, such as Add to list or Send.", new Dictionary<string, OuroComposedProp>
            {
                ["label"] = new("The words on it, which are also its spoken name.", OuroPropKind.String, true),
                ["tone"] = Choice("The colour role, from the theme.", ["primary", "secondary", "destructive", "success", "warning"], "primary"),
                ["variant"] = Choice("Visual weight: solid fills with the tone, soft tints, outline draws the edge, plain draws text only.", ["solid", "soft", "outline", "plain"], "solid"),
                ["size"] = Choice("Height. Every size keeps a 44-point target on touch.", ["sm", "md", "lg"], "md"),
                ["disabled"] = Flag("Can't be pressed, and says so to assistive technology."),
                ["busy"] = Flag("What it started is still running: it keeps its width and can't be pressed again."),
                ["exact"] = Flag("A press counts only if the button hasn't changed since the person pressed it, such as Delete 3 photos."),
            }),
            new Dictionary<string, OuroScreenEventSpec> { ["press"] = new("A person pressed it.", new Dictionary<string, OuroScreenField>()) },
            NamedBy: "label"),
        ["Screen.TextField"] = new(
            new("A labelled field for a line of text a person types, such as an email address. The kit shows what they type at once and numbers each edit, so typing never waits for a tree and nothing typed is lost.", new Dictionary<string, OuroComposedProp>
            {
                ["label"] = new("What the field is for, shown above it and its spoken name. A placeholder is never the name.", OuroPropKind.String, true),
                ["text"] = new("The text in the field. A field that has just appeared takes it. After that, it takes it only when edit is the number of the person's latest edit, and never while a word is half composed, so an answer to older typing never overwrites newer.", OuroPropKind.String),
                ["edit"] = new("The number of the edit that text answers, as text, such as 4: the one its last change sent. A field that has just appeared counts on from it, so its next edit is 5. Left out, it is 0, before anything was typed.", OuroPropKind.String),
                ["placeholder"] = new("An example of what to type, shown while the field is empty.", OuroPropKind.String),
                ["description"] = new("Supporting words under the label, read after the name.", OuroPropKind.String),
                ["error"] = new("What is wrong. The field is invalid while it has one, and its edge turns destructive.", OuroPropKind.String),
                ["type"] = Choice("What kind of text it holds; each sets the keyboard and autofill. It never refuses what a person types, so an email field can take a phone number: only error marks it wrong. password adds a show button.", ["text", "email", "password", "tel", "url", "search"], "text"),
                ["variant"] = Choice("outline draws the box; plain draws none, for a field in a frame the app draws.", ["outline", "plain"], "outline"),
                ["size"] = Choice("md is 44 points tall; lg is 56 with larger text, for a page's main search.", ["md", "lg"], "md"),
                ["required"] = Flag("The field must be filled; the label gets a marker and the name says required."),
                ["hideLabel"] = Flag("Hides the label's words; the field keeps it as its name."),
                ["clearable"] = Flag("Adds a Clear button while there is text."),
                ["disabled"] = Flag("The field and its buttons can't be used."),
            }),
            new Dictionary<string, OuroScreenEventSpec>
            {
                ["change"] = new("What the field says now. It is sent after a pause in the typing, when the field leaves the screen, and before the kit tells the app anything else: another event, the system's back, a link, or going to the back. Before those it is sent whenever the newest tree's edit isn't the latest one, even if it was sent before, because an app that started again has lost it. A half-composed word is finished first.", new Dictionary<string, OuroScreenField>
                {
                    ["text"] = new("All of the text in the field.", "string"),
                    ["edit"] = new("The number of the person's latest edit, which goes up with each one.", "number"),
                }),
                ["submit"] = new("Return or Enter in the field. It sends no words, because a change goes first.", new Dictionary<string, OuroScreenField>()),
            },
            NamedBy: "label"),
        ["Screen.OtpField"] = new(
            new("A labelled field for the six-digit code in a text message or an email. Edits are numbered as Screen.TextField's are.", new Dictionary<string, OuroComposedProp>
            {
                ["label"] = new("What the code is, such as Six-digit code. It is the field's spoken name.", OuroPropKind.String, true),
                ["text"] = new("The digits in the field. It takes them when Screen.TextField would take its text, so an app clears a wrong code by sending empty text with the edit that code had.", OuroPropKind.String),
                ["edit"] = new("The number of the edit that text answers, as text, as in Screen.TextField.", OuroPropKind.String),
                ["description"] = new("Supporting words under the label, read after the name.", OuroPropKind.String),
                ["error"] = new("What is wrong, such as That code has expired. The field is invalid while it has one.", OuroPropKind.String),
                ["required"] = Flag("The code must be filled; the label gets a marker and the name says required."),
                ["hideLabel"] = Flag("Hides the label's words; the field keeps it as its name."),
                ["disabled"] = Flag("The code can't be changed."),
            }),
            new Dictionary<string, OuroScreenEventSpec>
            {
                ["change"] = new("What the field says now. It is sent as Screen.TextField's is, and at once when the last digit is in, so an app can check a full code without a button. One sent again has the same edit: check it once.", new Dictionary<string, OuroScreenField>
                {
                    ["text"] = new("The digits in the field, as 0 to 9.", "string"),
                    ["edit"] = new("The number of the person's latest edit, which goes up with each one.", "number"),
                }),
            },
            NamedBy: "label"),
        ["Screen.Centered"] = new(
            new("Part of a page with everything in the middle, such as the picture, the title and the words that open a welcome page. It fills the width. What isn't in it, such as the cards under it, stays as it is.", new Dictionary<string, OuroComposedProp>
            {
                ["gap"] = Choice("Space between its children, as in a Stack.", ["none", "small", "medium", "large"], "medium"),
                ["children"] = new("What it holds, from the top down, as in a vertical Stack, except that each child that keeps its own width is in the middle, and so is every line of a Heading or a Text. Only its own children: what is inside one of them, such as the words in a Card or a vertical Stack, stays as it was.", OuroPropKind.Children, true),
            }),
            new Dictionary<string, OuroScreenEventSpec>()),
        ["Screen.Page"] = new(
            new("A whole screen: a bar with its title, under it what it holds, which scrolls and can be refreshed, and a footer that stays at the bottom. It is the root of its tree, or one of a Screen.TwoPages.", new Dictionary<string, OuroComposedProp>
            {
                ["title"] = new("The page's name, in the bar.", OuroPropKind.String, true),
                ["hideTitle"] = Flag("The page has no bar, such as a step of an app's first run; the title still names it for assistive technology. What it holds may have one level 1 Heading. A page that is refreshable, or has a fill, has its bar."),
                ["fill"] = new("A colour of the app's own for the bar, such as #6b3f1d, the same in light and dark. The kit draws what is on it black or white, whichever reads better.", OuroPropKind.String),
                ["layout"] = Choice("inset puts margins around the children and a gap between them; edge has neither, for rows that run from side to side.", ["inset", "edge"], "inset"),
                ["refreshable"] = Flag("A person can ask for what's new, by pulling the page down or with the platform's other ways."),
                ["refreshing"] = Flag("What's new is on its way, whoever asked. The page can still be used, and can't be refreshed again."),
                ["refreshLabel"] = new("The name of the button or action that refreshes, when Refresh isn't right.", OuroPropKind.String),
                ["refreshingLabel"] = new("What assistive technology says while it refreshes, when Refreshing isn't right.", OuroPropKind.String),
                ["more"] = Choice("Whether there is more to add after what it holds. near asks when a person comes near the end, press waits for them to press the button there, as after one that failed, and loading says it is on its way.", ["none", "near", "press", "loading"], "none"),
                ["moreLabel"] = new("The words on the button at the end, when Show more isn't right.", OuroPropKind.String),
                ["loadingMoreLabel"] = new("What assistive technology says while more is on its way, when Loading more isn't right.", OuroPropKind.String),
                ["show"] = new("The id of something in it to bring into view and point out, such as what a notification was about. Leave it out again after shown.", OuroPropKind.String),
                ["footer"] = new("The ids of the children that stay at the bottom while the rest scrolls, from the top down, such as the page's main button and a short line. Each is a Screen.Button or a Text. They sit at the bottom when everything fits too, so nothing above moves them. When they would leave too little room for the rest, as very large text or the keyboard can, they come after it and scroll with it.", OuroPropKind.Strings),
                ["fadesIn"] = Flag("It fades in over the page before when it becomes the root in place of one with another id, such as an app's tabs after its first run. Left out, the change is as the platform does it. Only for the root."),
                ["children"] = new("Its footer, and what it holds, from the top down, laid out as in a vertical Stack. A Heading in it is level 2 or 3, because the title is level 1, unless hideTitle is on.", OuroPropKind.Children, true),
            }),
            new Dictionary<string, OuroScreenEventSpec>
            {
                ["refresh"] = new("A person asked for what's new.", new Dictionary<string, OuroScreenField>()),
                ["more"] = new("A person came near the end, or pressed the button there. Add what comes next, or say with more that there is none.", new Dictionary<string, OuroScreenField>()),
                ["shown"] = new("The kit is done with what show names: it is in view and marked, or the person scrolled elsewhere first.", new Dictionary<string, OuroScreenField>
                {
                    ["part"] = new("The id it was given in show.", "string"),
                }),
            },
            NamedBy: "title", Slots: ["footer"]),
        ["Screen.TwoPages"] = new(
            new("Two pages, side by side or above and below a fold where there is room for both, and the main one alone where there isn't. The device decides, and the app isn't told. It is the root of its tree.", new Dictionary<string, OuroComposedProp>
            {
                ["main"] = new("The id of the page that shows when there is room for one. A screen reader and the keyboard reach it first.", OuroPropKind.String, true),
                ["top"] = new("The id of the page that goes above a fold, when it isn't the first. Name the page a person is writing on, so the keyboard covers the other one.", OuroPropKind.String),
                ["fadesIn"] = Flag("It fades in over the page before when it becomes the root in place of one with another id, such as an app's tabs after its first run. Left out, the change is as the platform does it. Only for the root."),
                ["children"] = new("Its two pages. The first is at the start of a wide window, and on top when top is left out.", OuroPropKind.Children),
            }),
            new Dictionary<string, OuroScreenEventSpec>(), ContentOnly: "Screen.Page"),
    });

    // ---------------------------------------------------------------------------------------------------------------
    // The parts
    // ---------------------------------------------------------------------------------------------------------------

    // The names every JavaScript object has, which no event, field or prop may take.
    private static readonly HashSet<string> BuiltIns = ["constructor", "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable", "toLocaleString", "toString", "valueOf", "__proto__", "__defineGetter__", "__defineSetter__", "__lookupGetter__", "__lookupSetter__"];
    private static readonly string[] LocalKinds = ["string", "strings", "children", "enum", "boolean", "level", "terms"];
    private static readonly string[] FieldTypes = ["string", "strings", "boolean", "number"];

    private static bool IsString(JsonNode? n, out string s) => OuroComposedCatalog.IsString(n, out s);

    private static bool IsBool(JsonNode? n, out bool b)
    {
        var kind = n is JsonValue v ? v.GetValueKind() : JsonValueKind.Undefined;
        b = kind == JsonValueKind.True;
        return kind is JsonValueKind.True or JsonValueKind.False;
    }

    private static bool IsTrue(JsonNode? n) => IsBool(n, out var b) && b;

    private static string Quote(string s) => OuroJson.Write(JsonValue.Create(s)!);

    /// <summary>Why an app's own screen parts can't join its screens, or an empty list when they can (core's <c>screenPartProblems</c>).</summary>
    public static IReadOnlyList<string> PartProblems(JsonNode? parts)
    {
        if (parts is not JsonObject all) return ["parts is an object of { name: spec }."];
        if (OuroComposed.Twice(all, "") is { } twice) return [$"parts {twice.Path} {twice.Message}"];
        var problems = new List<string>();
        foreach (var (name, spec) in all)
        {
            var at = $"component {name}";
            if (!Regex.IsMatch(name, "^App\\.[A-Z][A-Za-z0-9]*$")) problems.Add($"{at}: a screen part of your own is named App. and then a capital letter, letters and digits, such as App.Wheel.");
            // The same rules an app's own card components follow, for everything but the name.
            problems.AddRange(LocalComponentProblems(at, spec));
            if (spec is not JsonObject s || s["props"] is not JsonObject props) continue;
            // A misspelt covers or exact would switch a safeguard off without a word.
            void Unknown(JsonObject o, string[] known, string where)
            {
                foreach (var (k, _) in o) if (!known.Contains(k)) problems.Add($"{where} has no {k}; it holds {string.Join(", ", known)}.");
            }
            Unknown(s, ["description", "props", "events", "namedBy", "covers", "exact"], at);
            foreach (var key in new[] { "disabled", "exact" })
            {
                if (!props.TryGetPropertyValue(key, out var prop)) continue;
                var type = prop is JsonObject p && p["type"] is JsonObject t ? t : null;
                if (!(IsString(type?["kind"], out var kind) && kind == "boolean" && IsBool(type!["default"], out var d) && !d))
                    problems.Add($"{at}: prop {key} is a boolean that is false when left out, because an event's check reads it.");
            }
            string? KindOf(JsonNode? key) =>
                IsString(key, out var k) && props.TryGetPropertyValue(k, out var prop) && prop is JsonObject p && p["type"] is JsonObject t && IsString(t["kind"], out var kind) ? kind : null;
            foreach (var flag in new[] { "covers", "exact" })
                if (s.TryGetPropertyValue(flag, out var f) && !IsBool(f, out _)) problems.Add($"{at}: {flag} is true or false.");
            var named = s.TryGetPropertyValue("namedBy", out var namedBy);
            if (named && KindOf(namedBy) != "string") problems.Add($"{at}: namedBy is one of its string props.");
            if (!named && IsTrue(s["covers"])) problems.Add($"{at}: it covers the screen, so namedBy says which prop a screen reader speaks.");
            if (!s.TryGetPropertyValue("events", out var eventsNode)) continue;
            if (eventsNode is not JsonObject events)
            {
                problems.Add($"{at}: events is an object of {{ name: {{ description, value? }} }}.");
                continue;
            }
            if (!named && !IsTrue(s["covers"]) && events.Count > 0) problems.Add($"{at}: a person can use it, so namedBy says which prop a screen reader speaks.");
            foreach (var (name2, e) in events)
            {
                var there = $"{at}: event {name2}";
                if (e is JsonObject eo) Unknown(eo, ["description", "value"], there);
                if (!Regex.IsMatch(name2, "^[a-z][a-zA-Z]*$") || BuiltIns.Contains(name2)) problems.Add($"{there} starts with a lower-case letter, holds letters, and isn't a built-in such as constructor or toString.");
                if (e is not JsonObject ev || !IsString(ev["description"], out var description) || description.Length == 0)
                {
                    problems.Add($"{there} is {{ description, value? }}.");
                    continue;
                }
                var hasValue = ev.TryGetPropertyValue("value", out var valueNode);
                if (hasValue && (valueNode is not JsonObject v || v.Count == 0))
                {
                    problems.Add($"{there}'s value is an object of {{ field: {{ description, type }} }}; leave it out when it sends nothing.");
                    continue;
                }
                foreach (var (key, f) in valueNode as JsonObject ?? new JsonObject())
                {
                    var field = $"{there}'s {key}";
                    if (f is JsonObject fo) Unknown(fo, ["description", "type", "names", "all"], field);
                    if (!Regex.IsMatch(key, "^[a-z][a-zA-Z]*$") || BuiltIns.Contains(key)) problems.Add($"{field} starts with a lower-case letter, holds letters, and isn't a built-in such as constructor or toString.");
                    var type = f is JsonObject ft && IsString(ft["type"], out var ty) ? ty : null;
                    if (name2 == "change" && key == "edit" && f is JsonObject && type != "number") problems.Add($"{field} is a number: a change with an edit is what a person typed.");
                    if (f is not JsonObject fd || !IsString(fd["description"], out var said) || said.Length == 0 || type is null || !FieldTypes.Contains(type))
                    {
                        problems.Add($"{field} is {{ description, type }}, and its type is string, strings, boolean or number.");
                        continue;
                    }
                    var hasNames = fd.TryGetPropertyValue("names", out var names);
                    if (hasNames && !(type is "string" or "strings" && KindOf(names) is { } k && k == (IsString(names, out var n) && n == "children" ? "children" : "strings")))
                        problems.Add($"{field} names children or one of its strings props, and is text or a list of text.");
                    if (fd.TryGetPropertyValue("all", out var allNode) && (!IsBool(allNode, out var every) || (every && (type != "strings" || !hasNames))))
                        problems.Add($"{field} can say all only for a list of text with names.");
                }
            }
        }
        return problems;
    }

    // Core's localComponentProblems for one component, less its name, which screen parts check their own way.
    private static IEnumerable<string> LocalComponentProblems(string at, JsonNode? spec)
    {
        if (spec is not JsonObject s || !IsString(s["description"], out var description) || description.Length == 0 || s["props"] is not JsonObject props)
        {
            yield return $"{at}: is {{ description, props }}.";
            yield break;
        }
        foreach (var (key, prop) in props)
        {
            if (!Regex.IsMatch(key, "^[a-z][A-Za-z0-9]*$") || BuiltIns.Contains(key))
            {
                yield return $"{at}: prop {key} starts with a lower-case letter, holds letters and digits, and isn't a built-in such as constructor or toString.";
                continue;
            }
            var t = prop is JsonObject p && p["type"] is JsonObject type ? type : null;
            if (prop is not JsonObject o || !IsString(o["description"], out _) || t is null || !IsString(t["kind"], out var kind))
                yield return $"{at}: prop {key} is {{ description, type: {{ kind }} }}.";
            else if (!LocalKinds.Contains(kind))
                yield return $"{at}: prop {key} is {kind}; a local component's props are {string.Join(", ", LocalKinds)}.";
            else if (kind == "enum" && !(t["values"] is JsonArray values && values.Count > 0 && values.All(v => IsString(v, out _)) && IsString(t["default"], out var d) && values.Any(v => v!.GetValue<string>() == d)))
                yield return $"{at}: prop {key} is an enum with values and a default among them.";
            else if ((kind == "boolean" && !IsBool(t["default"], out _)) || (kind == "level" && Level(t["default"]) is null))
                yield return $"{at}: prop {key} needs its default.";
        }
    }

    private static int? Level(JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) && d is 1 or 2 or 3 ? (int)d : null;

    /// <summary>
    /// HX's components that only show things, Ouro's screen parts, and the app's own <paramref name="parts"/>, as JSON
    /// <c>{ "App.Name": { description, props, events?, namedBy?, covers?, exact? } }</c> (core's <c>screenCatalog</c>).
    /// TextField, Checkbox and Select write to a card's data, which a screen doesn't have.
    /// </summary>
    /// <exception cref="InvalidDataException">A part is wrong; the message names every problem (<see cref="PartProblems"/>).</exception>
    public static OuroScreenCatalog Catalog(JsonObject? parts = null)
    {
        parts ??= new JsonObject();
        var problems = PartProblems(parts);
        if (problems.Count > 0) throw new InvalidDataException(string.Join(" ", problems));
        var components = new Dictionary<string, OuroScreenPart>(StringComparer.Ordinal);
        var none = new Dictionary<string, OuroScreenEventSpec>();
        foreach (var (name, spec) in OuroComposed.Components)
            if (!OuroComposed.InputComponents.Contains(name)) components[name] = new OuroScreenPart(spec, none);
        foreach (var (name, part) in Components) components[name] = part;
        foreach (var (name, spec) in parts) components[name] = Part((JsonObject)spec!);
        return new OuroScreenCatalog(components);
    }

    // A part PartProblems has passed, from its JSON.
    private static OuroScreenPart Part(JsonObject s)
    {
        var props = new Dictionary<string, OuroComposedProp>(StringComparer.Ordinal);
        foreach (var (key, node) in (JsonObject)s["props"]!)
        {
            var p = (JsonObject)node!;
            var t = (JsonObject)p["type"]!;
            var kind = t["kind"]!.GetValue<string>();
            var required = IsTrue(p["required"]);
            var description = p["description"]!.GetValue<string>();
            props[key] = kind switch
            {
                "enum" => new(description, OuroPropKind.Enum, required, ((JsonArray)t["values"]!).Select(v => v!.GetValue<string>()).ToArray(), t["default"]!.GetValue<string>()),
                "boolean" => new(description, OuroPropKind.Boolean, required, null, IsTrue(t["default"])),
                "level" => new(description, OuroPropKind.Level, required, null, Level(t["default"])),
                "strings" => new(description, OuroPropKind.Strings, required),
                "children" => new(description, OuroPropKind.Children, required),
                "terms" => new(description, OuroPropKind.Terms, required),
                _ => new(description, OuroPropKind.String, required),
            };
        }
        var events = new Dictionary<string, OuroScreenEventSpec>(StringComparer.Ordinal);
        foreach (var (name, node) in s["events"] as JsonObject ?? new JsonObject())
        {
            var fields = new Dictionary<string, OuroScreenField>(StringComparer.Ordinal);
            foreach (var (key, f) in node!["value"] as JsonObject ?? new JsonObject())
                fields[key] = new OuroScreenField(f!["description"]!.GetValue<string>(), f["type"]!.GetValue<string>(), IsString(f["names"], out var names) ? names : null, IsTrue(f["all"]));
            events[name] = new OuroScreenEventSpec(node["description"]!.GetValue<string>(), fields);
        }
        return new OuroScreenPart(new OuroComponentSpec(s["description"]!.GetValue<string>(), props), events, IsString(s["namedBy"], out var namedBy) ? namedBy : null, IsTrue(s["covers"]), IsTrue(s["exact"]));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The tree
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Every problem in a screen's tree (core's <c>screenTreeProblems</c>): what <see cref="OuroComposed.ValidateTree"/>
    /// finds, an id used twice, and a part without a well-formed name. An empty list means it renders.
    /// </summary>
    public static IReadOnlyList<OuroTreeProblem> TreeProblems(OuroScreenCatalog catalog, JsonNode? tree)
    {
        var problems = OuroComposed.ValidateTree(catalog.Shown, tree).ToList();
        // ValidateTree has said so; the walk below would exhaust the stack, or couldn't read a key named twice.
        if (OuroComposed.TooNested(tree) is not null || OuroComposed.Twice(tree, "") is not null) return problems;
        var isPage = IsString(tree?["component"], out var rootComponent) && rootComponent is "Screen.Page" or "Screen.TwoPages";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // The level 1 heading of each page that hides its title, by the page's place.
        var headed = new HashSet<string>(StringComparer.Ordinal);
        // `bare` is the place of the page n is in, when that hides its title; `covered` says n is in something that covers such a page.
        void Visit(JsonNode? n, string at, string? parent, string? bare, bool covered)
        {
            // ValidateTree has said what is wrong with one that isn't a node.
            if (!IsNode(n, out var node, out var id, out var component)) return;
            if (!seen.Add(id)) problems.Add(new($"{at}/id", $"{Quote(id)} is another node's id. Fix: give each its own, and never one that meant something else."));
            var props = (JsonObject)node["props"]!;
            var part = catalog.Components.GetValueOrDefault(component);
            // Core's fixes name tabs too, which this kit doesn't draw yet.
            if (component == "Screen.Page" && at.Length > 0 && parent != "Screen.TwoPages")
                problems.Add(new($"{at}/component", "Screen.Page is a whole screen, so it holds the others. Fix: make it the root, or one of a Screen.TwoPages."));
            if (component == "Screen.TwoPages" && at.Length > 0)
                problems.Add(new($"{at}/component", "Screen.TwoPages fills the window, so it holds the others. Fix: make it the root."));
            if (component is "Screen.Page" or "Screen.TwoPages" && at.Length > 0 && IsTrue(props["fadesIn"]))
                problems.Add(new($"{at}/props/fadesIn", "fadesIn is for a screen's root, which takes the place of the page before. Fix: set it on the root, or leave it out."));
            var children = (JsonArray)node["children"]!;
            if (component == "Screen.Page" && IsString(props["show"], out var show) && !children.Any(c => ScrollsWith(catalog, c, show)))
                problems.Add(new($"{at}/props/show", $"show names {Quote(show)}, which isn't something this page always shows. Fix: name something in it, outside any sheet, question, toast, swipe or ring, or leave it out."));
            if (component == "Screen.TwoPages")
            {
                if (children.Count != 2)
                    problems.Add(new($"{at}/children", $"Screen.TwoPages holds two pages, and this has {children.Count}. Fix: {(children.Count < 2 ? "add one, or use a Screen.Page on its own" : "leave out the others")}."));
                foreach (var key in new[] { "main", "top" })
                    if (IsString(props[key], out var page) && !children.Any(c => c is JsonObject o && IsString(o["id"], out var its) && its == page))
                        problems.Add(new($"{at}/props/{key}", $"{key} names {Quote(page)}, which isn't one of its pages. Fix: name one of them."));
            }
            if (component == "Screen.Page")
            {
                (bare, covered) = (IsTrue(props["hideTitle"]) ? at : null, false);
                // The bar holds the refresh button, which is the only way to refresh without touch on some platforms.
                if (bare is not null)
                    foreach (var (key, why) in new[] { ("refreshable", "the refresh button is in the bar"), ("fill", "fill colours the bar") })
                        if (props.TryGetPropertyValue(key, out var given) && !(IsBool(given, out var on) && !on))
                            problems.Add(new($"{at}/props/{key}", $"hideTitle leaves out the bar, and {why}. Fix: leave out one of them."));
                if (props["footer"] is JsonArray footer)
                    foreach (var child in children.OfType<JsonObject>())
                        if (IsString(child["id"], out var id2) && IsString(child["component"], out var held) && held is not ("Screen.Button" or "Text") && footer.Any(f => IsString(f, out var named) && named == id2))
                            problems.Add(new($"{at}/props/footer", $"footer holds buttons and short lines, and {Quote(id2)} is a {held}. Fix: make it a Screen.Button or a Text, or leave it out here."));
            }
            if (bare is not null && part?.Covers == true) covered = true;
            if (isPage && component == "Heading" && Level(props["level"]) == 1)
            {
                var fault = bare is null ? "The page's title is its one level 1 heading. Fix: use level 2 or 3."
                    : covered ? "What covers the page has a title of its own. Fix: use level 2 or 3."
                    : !headed.Add(bare) ? "The page has a level 1 heading already. Fix: use level 2 or 3." : null;
                if (fault is not null) problems.Add(new($"{at}/props/level", fault));
            }
            if (part?.NamedBy is { } namedBy)
            {
                var hasWords = props.TryGetPropertyValue(namedBy, out var words);
                if (IsString(props["@label"], out var label))
                {
                    // ValidateTree has checked the label itself. What it can't know is which words this part shows.
                    var fault = component.StartsWith("Screen.", StringComparison.Ordinal) && IsString(words, out var shown) && OuroAccessibleName.Fault(label) is null ? OuroAccessibleName.Fault(label, shown) : null;
                    if (fault is not null) problems.Add(new($"{at}/props/@label", $"@label {fault}"));
                }
                else if (IsString(words, out var said))
                {
                    if (OuroAccessibleName.Fault(said) is { } fault) problems.Add(new($"{at}/props/{namedBy}", $"{namedBy} {fault}"));
                }
                else if (!hasWords && !part.Spec.Props[namedBy].Required)
                {
                    problems.Add(new($"{at}/props/{namedBy}", $"{component} needs {namedBy} or an @label: a screen reader speaks it."));
                }
            }
            if (IsTyping(part, "change") && IsString(props["edit"], out var edit) && !IsEdit(edit))
                problems.Add(new($"{at}/props/edit", $"edit is {Quote(edit)}, which isn't the number of an edit. Fix: send back the one its last change had, in digits such as 4, or leave it out."));
            if (component == "Screen.OtpField" && IsString(props["text"], out var code) && !IsCode(code))
                problems.Add(new($"{at}/props/text", $"text is {Quote(code)}, which isn't a code. Fix: up to six digits, 0 to 9, or empty to clear it."));
            if (component == "Screen.Page")
            {
                foreach (var key in new[] { "refreshLabel", "refreshingLabel", "moreLabel", "loadingMoreLabel" })
                    if (IsString(props[key], out var words) && OuroAccessibleName.Fault(words) is { } fault)
                        problems.Add(new($"{at}/props/{key}", $"{key} {fault}"));
                if (IsString(props["fill"], out var fill) && !Regex.IsMatch(fill, "^#[0-9a-f]{6}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    problems.Add(new($"{at}/props/fill", $"fill is {Quote(fill)}, which isn't a colour. Fix: # and six hex digits, such as #4eac63."));
            }
            // A child is in one place: a slot that names it, or the part's content.
            var placed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in part?.Slots ?? [])
                foreach (var given in props[slot] as JsonArray ?? [])
                {
                    // ValidateTree has said so when it isn't text.
                    if (!IsString(given, out var child)) continue;
                    if (!children.Any(c => c is JsonObject o && IsString(o["id"], out var its) && its == child))
                        problems.Add(new($"{at}/props/{slot}", $"{slot} names {Quote(child)}, which isn't one of its children. Fix: put it in children, or leave it out here."));
                    else if (placed.Contains(child))
                        problems.Add(new($"{at}/props/{slot}", $"{slot} names {Quote(child)}, which already has a place. Fix: name each child once."));
                    placed.Add(child);
                }
            if (part?.ContentOnly is { } only)
                for (var i = 0; i < children.Count; i++)
                    if (children[i] is JsonObject child && IsString(child["id"], out var its) && !placed.Contains(its) && !(IsString(child["component"], out var held) && held == only))
                        problems.Add(new($"{at}/children/{i}", $"{component} is made of {only}, and {Quote(its)} isn't one. Fix: make it one."));
            // An event names one of these, so each is there once, as a child's id is.
            foreach (var e in part?.Events.Values ?? Enumerable.Empty<OuroScreenEventSpec>())
                foreach (var f in e.Value.Values)
                {
                    if (f.Names is null or "children" || props[f.Names] is not JsonArray list) continue;
                    var path = $"{at}/props/{f.Names}";
                    if (HasTwice(list) && !problems.Any(p => p.Path == path)) problems.Add(new(path, $"{f.Names} holds the same id twice. Fix: give each its own."));
                }
            for (var i = 0; i < children.Count; i++) Visit(children[i], $"{at}/children/{i}", component, bare, covered);
        }
        Visit(tree, "", null, null, false);
        return problems;
    }

    // The narrowest or shortest either of two pages may be, and how near the middle of a fold anything is drawn.
    private const double LeastPage = 260, FoldMargin = 24;

    // Two pages fit side by side from this wide and this high with no upright fold, and a flat fold across something narrower
    // than the last is a phone's, which lies open all day.
    private const double Wide = 768, Tall = 480, FlatFoldWide = 600;

    /// <summary>
    /// The pages of a <c>Screen.TwoPages</c> that show, and where, in the order a person reads them: the main one first (core's
    /// <c>twoPagesLayout</c>). <paramref name="top"/> is the one above a fold; left out, it is the first.
    /// </summary>
    public static IReadOnlyList<OuroPagePlace> TwoPagesLayout(string first, string second, string main, string? top, OuroPagesRoom room)
    {
        var (width, height, tabs, crossing) = room;
        OuroPagePlace[] MainFirst(OuroPagePlace a, OuroPagePlace b) => a.Page == main ? [a, b] : [b, a];
        OuroPagePlace[] one = [new(main, tabs, 0, width - tabs, height)];
        if (crossing is { From: > 0 } fold && fold.To < (fold.Upright ? width : height) && (fold.Upright || fold.Bent || width < Wide))
        {
            var middle = (fold.From + fold.To) / 2;
            var before = Math.Min(fold.From, middle - FoldMargin);
            var after = Math.Max(fold.To, middle + FoldMargin);
            if (before < LeastPage || (fold.Upright ? width : height) - after < LeastPage) return one;
            if (fold.Upright) return MainFirst(new(first, 0, 0, before, height), new(second, after, 0, width - after, height));
            if (!fold.Bent && width < FlatFoldWide) return one;
            var upper = top ?? first;
            return MainFirst(new(upper, 0, 0, width, before), new(upper == first ? second : first, 0, after, width, height - after));
        }
        var half = (width - tabs) / 2;
        if (width < Wide || height < Tall || half < LeastPage) return one;
        return MainFirst(new(first, tabs, 0, half, height), new(second, tabs + half, 0, half, height));
    }

    /// <summary>
    /// Where a page's footer goes (core's <c>pageFooterPlace</c>). It stays while at least half of the height the keyboard leaves
    /// is free for the rest. The page scrolls equally far either way, so a keyboard that comes or goes never changes how far down
    /// somebody can be.
    /// </summary>
    public static OuroFooterPlace PageFooterPlace(OuroFooterRoom room)
    {
        var height = room.Height - room.Keyboard;
        var stays = 2 * (height - room.Top - room.Footer) >= height;
        var bottom = height - room.Footer;
        return new(stays, stays ? bottom : Math.Max(bottom, room.Top + room.Content), Math.Max(0, room.Top + room.Content - bottom));
    }

    // Whether a list holds one value twice, as JavaScript's Set counts them: text, numbers, true, false and null by value,
    // a list or an object only as itself.
    private static bool HasTwice(JsonArray list)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in list)
        {
            var key = v switch
            {
                null => "null",
                JsonValue s when s.GetValueKind() == JsonValueKind.String => "s" + s.GetValue<string>(),
                JsonValue n when n.GetValueKind() == JsonValueKind.Number && n.TryGetValue<double>(out var d) => "n" + d.ToString("R", CultureInfo.InvariantCulture),
                JsonValue b => b.GetValueKind().ToString(),
                _ => null,
            };
            if (key is not null && !seen.Add(key)) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The events
    // ---------------------------------------------------------------------------------------------------------------

    private static bool IsNode(JsonNode? n, out JsonObject node, out string id, out string component)
    {
        id = component = "";
        node = (n as JsonObject)!;
        return n is JsonObject o && IsString(o["id"], out id) && IsString(o["component"], out component) && o["props"] is JsonObject && o["children"] is JsonArray;
    }

    private static bool IsNode(JsonNode? n) => IsNode(n, out _, out _, out _);

    private static string IdOf(JsonObject node) => node["id"]!.GetValue<string>();

    private static string ComponentOf(JsonObject node) => node["component"]!.GetValue<string>();

    private static JsonObject PropsOf(JsonObject node) => (JsonObject)node["props"]!;

    // A node's children that are nodes, so a tree nobody checked can't throw.
    private static List<JsonObject> NodesIn(JsonObject node) => ((JsonArray)node["children"]!).Where(IsNode).Cast<JsonObject>().ToList();

    // The nodes from the root to the one with this id, itself last; empty when it isn't there.
    private static List<JsonObject> PathTo(JsonObject node, string id)
    {
        if (IdOf(node) == id) return [node];
        foreach (var c in NodesIn(node))
        {
            var rest = PathTo(c, id);
            if (rest.Count > 0) return [node, .. rest];
        }
        return [];
    }

    // Whether the node is this one, or holds it where it scrolls with the page: outside anything that covers.
    private static bool ScrollsWith(OuroScreenCatalog catalog, JsonNode? n, string id) =>
        IsNode(n, out var node, out var its, out var component) && catalog.Components.GetValueOrDefault(component)?.Covers != true
        && (its == id || ((JsonArray)node["children"]!).Any(c => ScrollsWith(catalog, c, id)));

    // The covering part on top: the last one in the tree, as the last drawn is above the rest.
    private static JsonObject? TopCover(OuroScreenCatalog catalog, JsonObject node)
    {
        foreach (var c in Enumerable.Reverse(NodesIn(node)))
            if (TopCover(catalog, c) is { } found) return found;
        return catalog.Components.GetValueOrDefault(ComponentOf(node))?.Covers == true ? node : null;
    }

    // Whether two JSON values are the same, whatever order their keys are in.
    private static bool Same(JsonNode? a, JsonNode? b)
    {
        switch (a, b)
        {
            case (null, null):
                return true;
            case (JsonArray x, JsonArray y):
                return x.Count == y.Count && x.Select((v, i) => Same(v, y[i])).All(s => s);
            case (JsonObject x, JsonObject y):
                return x.Count == y.Count && x.All(p => y.TryGetPropertyValue(p.Key, out var v) && Same(p.Value, v));
            case (JsonValue x, JsonValue y):
                var kind = x.GetValueKind();
                if (kind != y.GetValueKind()) return false;
                return kind switch
                {
                    JsonValueKind.String => x.GetValue<string>() == y.GetValue<string>(),
                    JsonValueKind.Number => x.TryGetValue<double>(out var m) && y.TryGetValue<double>(out var n) ? m == n : x.ToJsonString() == y.ToJsonString(),
                    _ => true,
                };
            default:
                return false;
        }
    }

    // Whether a prop is the same in both: there in both and the same, or in neither.
    private static bool SameProp(JsonObject a, JsonObject b, string key)
    {
        var inA = a.TryGetPropertyValue(key, out var x);
        var inB = b.TryGetPropertyValue(key, out var y);
        return inA == inB && (!inA || Same(x, y));
    }

    // The number of an edit, as a tree holds it. Fifteen digits, which every platform's numbers hold exactly.
    private static bool IsEdit(string edit) => Regex.IsMatch(edit, @"\A(0|[1-9][0-9]{0,14})\z", RegexOptions.CultureInvariant);

    // Whether an event is what a person typed: a change that sends the number of its edit.
    private static bool IsTyping(OuroScreenPart? part, string ev) =>
        ev == "change" && part is not null && part.Events.TryGetValue(ev, out var e) && e.Value.ContainsKey("edit");

    // Whether two nodes are the same to the person who acted. In a field they type in, text may differ when edit does too:
    // that is the app answering what they typed just before they pressed.
    private static bool SameToThem(OuroScreenCatalog catalog, JsonObject a, JsonObject b)
    {
        if (IdOf(a) != IdOf(b) || ComponentOf(a) != ComponentOf(b) || ((JsonArray)a["children"]!).Count != ((JsonArray)b["children"]!).Count) return false;
        var typed = IsTyping(catalog.Components.GetValueOrDefault(ComponentOf(a)), "change") && !SameProp(PropsOf(a), PropsOf(b), "edit");
        JsonObject Props(JsonObject n)
        {
            if (!typed) return PropsOf(n);
            var p = (JsonObject)PropsOf(n).DeepClone();
            p["text"] = null;
            p["edit"] = null;
            return p;
        }
        var others = NodesIn(b);
        return Same(Props(a), Props(b)) && NodesIn(a).Select((c, i) => i < others.Count && SameToThem(catalog, c, others[i])).All(s => s);
    }

    // A finite number, whether it was read from JSON or made in C# as an int or a long.
    private static bool IsNumber(JsonNode? v, out double number)
    {
        number = 0;
        return v is JsonValue n && n.GetValueKind() == JsonValueKind.Number
            && (n.TryGetValue(out number) || double.TryParse(n.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) && double.IsFinite(number);
    }

    // Why a field's value is wrong for this node, or null.
    private static string? FieldFault(OuroScreenField field, JsonObject node, JsonNode? v)
    {
        if (field.Type == "boolean") return IsBool(v, out _) ? null : "is true or false.";
        if (field.Type == "number") return IsNumber(v, out _) ? null : "is a finite number.";
        IList<JsonNode?>? given = field.Type == "string" ? new List<JsonNode?> { v } : v as JsonArray;
        if (given is null || !given.All(t => IsString(t, out _))) return field.Type == "string" ? "is text." : "is a list of text.";
        if (field.Names is null) return null;
        var texts = given.Select(t => t!.GetValue<string>()).ToList();
        var there = field.Names == "children" ? NodesIn(node).Select(c => c["id"]).ToList() : (PropsOf(node)[field.Names] as JsonArray)?.ToList() ?? new List<JsonNode?>();
        var now = there.Select(t => IsString(t, out var s) ? s : null).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var gone = texts.FirstOrDefault(t => !now.Contains(t));
        if (gone is not null) return $"names {Quote(gone)}, which isn't there now.";
        if (field.All && (texts.Count != there.Count || texts.Distinct(StringComparer.Ordinal).Count() != texts.Count)) return "holds each one that is there now, once.";
        return null;
    }

    /// <summary>
    /// Why an event doesn't count, or an empty list when it does (core's <c>screenEventProblems</c>). <paramref name="tree"/>
    /// is the newest one that passed <see cref="TreeProblems"/>, read when the event's turn comes, after the app answered the
    /// one before. <paramref name="drawn"/> is the tree that was on the screen when the person acted, just as the app sent
    /// it; often it's the same one. It answers whatever it is handed, and never throws.
    /// </summary>
    /// <remarks>
    /// What is exact holds everything inside it: a button in a question counts only while the whole question is as it was.
    /// What a person typed (a change that sends its edit) counts in a field that is disabled, covered or changed by now,
    /// because they typed it before. For the last one from a field that has gone, pass the last tree that held it as both.
    /// </remarks>
    public static IReadOnlyList<OuroTreeProblem> EventProblems(OuroScreenCatalog catalog, JsonNode? tree, JsonNode? ev, JsonNode? drawn)
    {
        static IReadOnlyList<OuroTreeProblem> No(string path, string message) => [new(path, message)];
        foreach (var t in new[] { tree, drawn })
            if (!IsNode(t) || OuroComposed.TooNested(t) is not null || OuroComposed.Twice(t, "") is not null)
                return No("", "The newest screen and the one the person acted on are both trees that passed their check.");
        if (ev is not JsonObject e || OuroComposed.Twice(e, "") is not null || !IsString(e["id"], out var id) || !IsString(e["event"], out var name)) return No("", "An event is { id, event, value?, origin? }.");
        var extra = e.Select(p => p.Key).FirstOrDefault(k => k is not ("id" or "event" or "value" or "origin"));
        if (extra is not null) return No($"/{extra}", $"An event has no {extra}.");
        if (e.TryGetPropertyValue("origin", out var origin) && !(IsString(origin, out var o) && o is "pointer" or "keyboard" or "assistive-technology"))
            return No("/origin", "origin is one of pointer, keyboard, assistive-technology.");
        var path = PathTo((JsonObject)tree!, id);
        if (path.Count == 0) return No("/id", $"{Quote(id)} is no longer on the screen.");
        var node = path[^1];
        var component = ComponentOf(node);
        var part = catalog.Components.GetValueOrDefault(component);
        if (part is null || !part.Events.TryGetValue(name, out var declared)) return No("/event", $"{component} has no event {Quote(name)}.");

        if (!IsTyping(part, name))
        {
            var props = PropsOf(node);
            if (IsTrue(props["disabled"])) return No("/id", $"{Quote(id)} is disabled.");
            if (component == "Screen.Button" && IsTrue(props["busy"])) return No("/id", $"{Quote(id)} is busy.");
            if (component == "Screen.Page" && name == "refresh" && !IsTrue(props["refreshable"])) return No("/id", $"{Quote(id)} isn't refreshable.");
            if (component == "Screen.Page" && name == "refresh" && IsTrue(props["refreshing"])) return No("/id", $"{Quote(id)} is refreshing.");
            if (component == "Screen.Page" && name == "more")
            {
                IsString(props["more"], out var more);
                if (more == "loading") return No("/id", $"{Quote(id)} is loading more.");
                if (more is not ("near" or "press")) return No("/id", $"{Quote(id)} has no more to load.");
            }
            // The page says it is done with show, which nobody did and nothing over it takes back.
            if (!(component == "Screen.Page" && name == "shown") && TopCover(catalog, (JsonObject)tree!) is { } cover && !path.Contains(cover)) return No("/id", $"{Quote(id)} is behind {Quote(IdOf(cover))}.");
            bool IsExact(JsonObject n) => catalog.Components.GetValueOrDefault(ComponentOf(n))?.Exact == true || IsTrue(PropsOf(n)["exact"]);
            var before = PathTo((JsonObject)drawn!, id);
            if (before.Count == 0 || ComponentOf(before[^1]) != component) return No("/id", $"{Quote(id)} wasn't on the screen the person acted on.");
            // The outermost one, in either tree: it holds any other.
            var now = path.FirstOrDefault(IsExact);
            var then = before.FirstOrDefault(IsExact);
            if ((now ?? then) is { } changed && !(now is not null && then is not null && SameToThem(catalog, now, then))) return No("/id", $"{Quote(IdOf(changed))} changed after the person acted.");
        }

        var hasValue = e.TryGetPropertyValue("value", out var valueNode);
        if (hasValue && valueNode is not JsonObject) return No("/value", "value is an object of the event's fields.");
        var value = valueNode as JsonObject ?? new JsonObject();
        var stray = value.Select(p => p.Key).FirstOrDefault(k => !declared.Value.ContainsKey(k));
        if (stray is not null) return No($"/value/{stray}", $"{name} has no {stray}.");
        foreach (var (key, field) in declared.Value)
            if (FieldFault(field, node, value[key]) is { } fault) return No($"/value/{key}", $"{key} {fault}");
        // The check above made it text.
        if (component == "Screen.Page" && name == "shown" && value["part"]!.GetValue<string>() is var done && !(IsString(PropsOf(node)["show"], out var asked) && done == asked))
            return No("/value/part", $"part names {Quote(done)}, which isn't what show names now.");
        if (IsTyping(part, name) && !(IsNumber(value["edit"], out var typed) && IsEdit(typed.ToString("R", CultureInfo.InvariantCulture)))) return No("/value/edit", "edit is a whole number from 0, of up to 15 digits.");
        if (component == "Screen.OtpField" && IsString(value["text"], out var code) && !IsCode(code)) return No("/value/text", "text is up to six digits, 0 to 9.");
        return [];
    }

    private static bool IsCode(string code) => code.Length <= 6 && code.All(char.IsAsciiDigit);
}

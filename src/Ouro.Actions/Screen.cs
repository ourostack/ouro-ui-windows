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

/// <summary>
/// A part a screen may hold (core's <c>ScreenPart</c>): its props, what a person can do to it, the prop a screen reader
/// speaks, whether it covers everything outside it (as a sheet does), and whether what a person does to it, or to anything
/// in it, counts only while it is just as they saw it (as a confirm question is). <c>Slots</c> are the props that name
/// children by id, each to its own place, with what each may hold; <c>Colors</c> are the props an app gives a colour of its
/// own, and <c>AlsoSpoken</c> the ones a screen reader speaks besides its name.
/// </summary>
public sealed record OuroScreenPart(OuroComponentSpec Spec, IReadOnlyDictionary<string, OuroScreenEventSpec> Events, string? NamedBy = null, bool Covers = false, bool Exact = false,
    IReadOnlyList<string>? Slots = null, IReadOnlyList<string>? ShowsOnly = null, IReadOnlyList<string>? ButtonsOnly = null, bool OneContent = false, string? ContentOnly = null,
    IReadOnlyList<string>? Colors = null, IReadOnlyList<string>? AlsoSpoken = null);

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
        ["Screen.Item"] = new(
            new("A row in a list: a title, a line under it, and what goes before, after and under the words.", new Dictionary<string, OuroComposedProp>
            {
                ["title"] = new("What the row is, such as a recipe's name.", OuroPropKind.String, true),
                ["description"] = new("A short line under the title.", OuroPropKind.String),
                ["variant"] = Choice("plain has no frame, for rows in a group; outline is a bordered box for a row on its own.", ["plain", "outline"], "plain"),
                ["size"] = Choice("Space above and below the words.", ["md", "sm"], "md"),
                ["mediaSize"] = Choice("icon is a muted tile for a symbol or one emoji, hidden from assistive technology; sm, md and lg are pictures.", ["icon", "sm", "md", "lg"], "sm"),
                ["fill"] = new("A colour of the app's own behind the row, such as #4eac63, the same in light and dark. The kit draws the words black or white, whichever reads better on it.", OuroPropKind.String),
                ["pressable"] = Flag("Pressing the row opens something. Left out, it only shows things, and its actions can still be pressed."),
                ["media"] = new("The id of the child that goes before the words. It only shows something.", OuroPropKind.String),
                ["actions"] = new("The ids of the children that go after the words, in order.", OuroPropKind.Strings),
                ["children"] = new("Its media, its actions and its content. The content goes under the words, in this order; where the others are in the list changes nothing.", OuroPropKind.Children),
            }),
            new Dictionary<string, OuroScreenEventSpec> { ["press"] = new("A person pressed the row, not a control in it.", new Dictionary<string, OuroScreenField>()) },
            NamedBy: "title", Slots: ["media", "actions"], ShowsOnly: ["media"], Colors: ["fill"]),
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

    private static readonly Regex HexColor = new(@"^#[0-9a-fA-F]{6}\z", RegexOptions.CultureInvariant);

    /// <summary>Why a string property declared as a colour is invalid, or null when it is # and six hex digits.</summary>
    public static string? ColorProblem(string name, string color) =>
        HexColor.IsMatch(color) ? null : $"{name} is {Quote(color)}, which isn't a colour. Fix: # and six hex digits, such as #4eac63.";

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
            Unknown(s, ["description", "props", "events", "namedBy", "covers", "exact", "slots", "showsOnly", "buttonsOnly", "oneContent", "contentOnly", "colors", "alsoSpoken"], at);
            foreach (var key in new[] { "disabled", "exact" })
            {
                if (!props.TryGetPropertyValue(key, out var prop)) continue;
                var type = prop is JsonObject p && p["type"] is JsonObject t ? t : null;
                if (!(IsString(type?["kind"], out var kind) && kind == "boolean" && IsBool(type!["default"], out var d) && !d))
                    problems.Add($"{at}: prop {key} is a boolean that is false when left out, because an event's check reads it.");
            }
            string? KindOf(JsonNode? key) =>
                IsString(key, out var k) && props.TryGetPropertyValue(k, out var prop) && prop is JsonObject p && p["type"] is JsonObject t && IsString(t["kind"], out var kind) ? kind : null;
            foreach (var flag in new[] { "covers", "exact", "oneContent" })
                if (s.TryGetPropertyValue(flag, out var f) && !IsBool(f, out _)) problems.Add($"{at}: {flag} is true or false.");
            var named = s.TryGetPropertyValue("namedBy", out var namedBy);
            if (named && KindOf(namedBy) != "string") problems.Add($"{at}: namedBy is one of its string props.");
            if (!named && IsTrue(s["covers"])) problems.Add($"{at}: it covers the screen, so namedBy says which prop a screen reader speaks.");
            var slots = s["slots"] as JsonArray;
            bool IsSlot(JsonNode? key) => IsString(key, out var k) && slots is not null && slots.Any(n => IsString(n, out var slot) && slot == k);
            if (s.ContainsKey("slots") && !(slots is not null && slots.All(n => KindOf(n) is "string" or "strings") && slots.Select(n => n!.GetValue<string>()).Distinct(StringComparer.Ordinal).Count() == slots.Count && KindOf("children") == "children"))
                problems.Add($"{at}: slots lists its string and strings props that name its children, each once, and it has a children prop.");
            if (IsSlot(namedBy)) problems.Add($"{at}: {namedBy} can't be both a slot and namedBy, or a screen reader would speak a child's id.");
            foreach (var kind in new[] { "showsOnly", "buttonsOnly" })
                if (s.TryGetPropertyValue(kind, out var some) && !(some is JsonArray list && slots is not null && list.All(IsSlot))) problems.Add($"{at}: {kind} lists some of its slots.");
            if (s["showsOnly"] is JsonArray shows && s["buttonsOnly"] is JsonArray buttons && shows.Any(n => IsString(n, out var a) && buttons.Any(m => IsString(m, out var b) && a == b)))
                problems.Add($"{at}: a slot is in showsOnly or buttonsOnly, not both.");
            if (IsTrue(s["oneContent"]) && slots is null) problems.Add($"{at}: oneContent is for a part with slots.");
            if (s.TryGetPropertyValue("contentOnly", out var only) && !(IsString(only, out var part) && (Components.ContainsKey(part) || all.ContainsKey(part)) && KindOf("children") == "children"))
                problems.Add($"{at}: contentOnly is the name of a screen part, one of core's or the app's own, such as Screen.Button, and it has a children prop.");
            foreach (var kind in new[] { "colors", "alsoSpoken" })
                if (s.TryGetPropertyValue(kind, out var some) && !(some is JsonArray list && list.All(n => KindOf(n) == "string" && !(named && JsonNode.DeepEquals(namedBy, n)) && !IsSlot(n))))
                    problems.Add($"{at}: {kind} lists string props that are neither namedBy nor a slot.");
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
    /// <c>{ "App.Name": { description, props, events?, namedBy?, covers?, exact?, slots?, showsOnly?, buttonsOnly?, oneContent?,
    /// contentOnly?, colors?, alsoSpoken? } }</c> (core's <c>screenCatalog</c>).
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
        return new OuroScreenPart(new OuroComponentSpec(s["description"]!.GetValue<string>(), props), events, IsString(s["namedBy"], out var namedBy) ? namedBy : null, IsTrue(s["covers"]), IsTrue(s["exact"]),
            Names("slots"), Names("showsOnly"), Names("buttonsOnly"), IsTrue(s["oneContent"]), IsString(s["contentOnly"], out var only) ? only : null, Names("colors"), Names("alsoSpoken"));
        string[]? Names(string key) => (s[key] as JsonArray)?.Select(n => n!.GetValue<string>()).ToArray();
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
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Visit(JsonNode? n, string at)
        {
            // ValidateTree has said what is wrong with one that isn't a node.
            if (!IsNode(n, out var node, out var id, out var component)) return;
            if (!seen.Add(id)) problems.Add(new($"{at}/id", $"{Quote(id)} is another node's id. Fix: give each its own, and never one that meant something else."));
            var props = (JsonObject)node["props"]!;
            var part = catalog.Components.GetValueOrDefault(component);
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
            foreach (var key in part?.AlsoSpoken ?? [])
                if (IsString(props[key], out var spoken) && OuroAccessibleName.Fault(spoken) is { } fault) problems.Add(new($"{at}/props/{key}", $"{key} {fault}"));
            foreach (var key in part?.Colors ?? [])
                if (IsString(props[key], out var color) && ColorProblem(key, color) is { } problem) problems.Add(new($"{at}/props/{key}", problem));
            if (part is not null) Places(part, component, props, (JsonArray)node["children"]!, at);
            // An event names one of these, so each is there once, as a child's id is.
            foreach (var e in part?.Events.Values ?? Enumerable.Empty<OuroScreenEventSpec>())
                foreach (var f in e.Value.Values)
                {
                    if (f.Names is null or "children" || props[f.Names] is not JsonArray list) continue;
                    var path = $"{at}/props/{f.Names}";
                    if (HasTwice(list) && !problems.Any(p => p.Path == path)) problems.Add(new(path, $"{f.Names} holds the same id twice. Fix: give each its own."));
                }
            var children = (JsonArray)node["children"]!;
            for (var i = 0; i < children.Count; i++) Visit(children[i], $"{at}/children/{i}");
        }
        // A child is in one place: a slot that names it, or the part's content.
        void Places(OuroScreenPart part, string component, JsonObject props, JsonArray children, string at)
        {
            var placed = new HashSet<string>(StringComparer.Ordinal);
            var ids = children.Select(c => c is JsonObject o && IsString(o["id"], out var id) ? id : null).ToArray();
            foreach (var slot in part.Slots ?? [])
            {
                void Wrong(string message) => problems.Add(new($"{at}/props/{slot}", $"{slot} {message}"));
                // ValidateTree has said so when it isn't text.
                foreach (var id in NamedIn(props[slot]))
                {
                    var child = Array.IndexOf(ids, id) is >= 0 and var i ? (JsonObject)children[i]! : null;
                    if (child is null) Wrong($"names {Quote(id)}, which isn't one of its children. Fix: put it in children, or leave it out here.");
                    else if (placed.Contains(id)) Wrong($"names {Quote(id)}, which already has a place. Fix: name each child once.");
                    placed.Add(id);
                    if (child is null) continue;
                    if (part.ShowsOnly?.Contains(slot) == true && FirstUsable(catalog, child) is { } used) Wrong($"only shows things, and {Quote(used)} is something a person uses. Fix: put it in another place.");
                    if (part.ButtonsOnly?.Contains(slot) == true && !(IsString(child["component"], out var kind) && kind == "Screen.Button")) Wrong($"holds only buttons, and {Quote(id)} isn't a Screen.Button. Fix: make it one, or put it in another place.");
                }
            }
            if (part.OneContent && ids.Count(id => id is null || !placed.Contains(id)) is not 1 and var rest)
                problems.Add(new($"{at}/children", $"{component} holds one child besides those {string.Join(" and ", part.Slots!)} name, and this has {rest}. Fix: give it one, and name each of the others in its place."));
            if (part.ContentOnly is not { } only) return;
            for (var i = 0; i < ids.Length; i++)
                if (ids[i] is { } id && !placed.Contains(id) && !(IsString(children[i]!["component"], out var kind) && kind == only))
                    problems.Add(new($"{at}/children/{i}", $"{component} is made of {only}, and {Quote(id)} isn't one. Fix: make it one{(part.Slots is { Count: > 0 } slots ? $", or name it in {string.Join(" or ", slots)}" : "")}."));
        }
        Visit(tree, "");
        return problems;
    }

    // The ids a slot's prop names, one or a list of them.
    private static IEnumerable<string> NamedIn(JsonNode? given)
    {
        foreach (var n in given is JsonArray list ? list.AsEnumerable() : [given])
            if (IsString(n, out var id)) yield return id;
    }

    // The id of the first node from here down that has events, or null.
    private static string? FirstUsable(OuroScreenCatalog catalog, JsonNode? n)
    {
        if (!IsNode(n, out var node, out var id, out var component)) return null;
        if (catalog.Components.GetValueOrDefault(component)?.Events.Count > 0) return id;
        return NodesIn(node).Select(c => FirstUsable(catalog, c)).FirstOrDefault(found => found is not null);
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

    // Why a field's value is wrong for this node, or null.
    private static string? FieldFault(OuroScreenField field, JsonObject node, JsonNode? v)
    {
        if (field.Type == "boolean") return IsBool(v, out _) ? null : "is true or false.";
        if (field.Type == "number") return v is JsonValue n && n.GetValueKind() == JsonValueKind.Number && n.TryGetValue<double>(out var d) && double.IsFinite(d) ? null : "is a finite number.";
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
            if (component == "Screen.Item" && !IsTrue(props["pressable"])) return No("/id", $"{Quote(id)} isn't pressable.");
            if (TopCover(catalog, (JsonObject)tree!) is { } cover && !path.Contains(cover)) return No("/id", $"{Quote(id)} is behind {Quote(IdOf(cover))}.");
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
        return [];
    }
}

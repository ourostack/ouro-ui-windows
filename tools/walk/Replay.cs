// Replays core's behaviour cases (the `behaviour` of each spec in vendor/core/components) on Ouro Shop's behaviour page, one new app for each case, so each starts
// where it says. It sends each input as Windows' own arrives (a real key, a real click, a UI Automation pattern) and writes down what followed; tools/replay.mts
// compares that with the case. It never looks at what the case wants.
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Automation;

namespace OuroShop.Walk;

internal static class Replay
{
    private const string PanelId = "case.panel";

    public static object Run(string app, string specs)
    {
        var done = new List<object>();
        foreach (var file in Directory.GetFiles(specs, "*.spec.json").Order(StringComparer.Ordinal))
        {
            var spec = JsonNode.Parse(File.ReadAllText(file))!;
            foreach (var c in spec["behaviour"]?.AsArray() ?? [])
            {
                var (name, id) = ((string)spec["name"]!, (string)c!["id"]!);
                var observed = new List<object>();
                string? stopped = null;
                try
                {
                    using var shop = new Shop(app, $"--theme light --specs \"{Path.GetFullPath(specs)}\" --case {name}/{id}", "behaviour");
                    shop.Listen();
                    // A case that starts in an open panel starts once the panel has focus.
                    if (c["start"]!["opener"] is null && spec["behaviour"]!.AsArray().Any(b => b!["start"]!["opener"] is not null) && Wait.For(() => InPanel(Shop.Focused()) ? PanelId : null, 5000) is null)
                        throw new InvalidOperationException($"the panel the case starts in {(shop.InPage(PanelId) is null ? "didn't open" : "is open and didn't take focus")} in 5 s; focus is on {(Shop.Focused() is { } on ? $"{Shop.Role(on)} \"{on.Current.Name}\"" : "nothing")}, and process {Hands.InFront()} is in front");
                    if (c["start"]!["focus"] is { } focus) Shop.Focus(Find(shop, focus));
                    foreach (var step in c["steps"]!.AsArray()) observed.Add(Step(shop, step!["input"]!));
                }
                catch (Exception x) { stopped = $"{x.Message}{Shop.Crash()}"; }
                Console.WriteLine($"replayed {name}/{id}: {observed.Count} steps{(stopped is null ? "" : $", then stopped: {stopped}")}");
                done.Add(new { spec = name, id, observed, stopped });
            }
        }
        return done;
    }

    private static object Step(Shop shop, JsonNode input)
    {
        var before = Heard(shop)[^1].N;
        var inside = InPanel(Shop.Focused());
        shop.Hush();
        Send(shop, input);
        Thread.Sleep(400);
        // What followed has settled once two readings in a row are the same.
        var last = "";
        for (var i = 0; i < 12; i++)
        {
            var now = Wait.For(() => Observe(shop, before, inside), 3000) ?? throw new InvalidOperationException("Ouro Shop's page didn't answer for 3 s");
            var said = JsonSerializer.Serialize(now, Program.Json);
            if (said == last) return now;
            last = said;
            Thread.Sleep(300);
        }
        throw new InvalidOperationException($"the page kept changing for 4 s; last it was {last}");
    }

    private static void Send(Shop shop, JsonNode input)
    {
        // Windows has no dismiss of its own: a screen reader passes Escape on (core's behaviour.md).
        if (input["dismiss"] is not null) Hands.Press("Escape");
        else if ((string?)input["key"] is { } key) Hands.Press(key.Replace("Arrow", ""));
        else if (input["drag"] is { } drag) Drag(shop, drag);
        else if (input["press"] is JsonValue) shop.PressOutside();
        else if ((string?)input["origin"] == "pointer")
        {
            var r = Find(shop, input["press"]!).Current.BoundingRectangle;
            Hands.Click((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        }
        else
        {
            var e = Find(shop, input["press"]!);
            if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var item)) ((SelectionItemPattern)item).Select();
            else if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var list)) ((ExpandCollapsePattern)list).Expand();
            else if (e.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) ((TogglePattern)toggle).Toggle();
            else ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }
    }

    // A finger on what the panel's slot scrolls in, as core's behaviour.md gives it: from its top scroll limit, down the middle, in ten equal moves 20 ms apart, with no
    // hold before it lifts. What it can't do exactly so, it refuses: another gesture would be another case.
    private static void Drag(Shop shop, JsonNode drag)
    {
        if ((string?)drag["direction"] != "down" || (string?)drag["scroll"] != "top" || (string?)drag["target"]!["slot"] != "content") throw new NotSupportedException($"this kit can't replay the drag {drag.ToJsonString()}");
        var view = Wait.For(() => shop.All().FirstOrDefault(e => InPanel(e) && e.TryGetCurrentPattern(ScrollPattern.Pattern, out var p) && ((ScrollPattern)p).Current.VerticallyScrollable), 3000)
            ?? throw new InvalidOperationException("nothing in the panel scrolls");
        var scroll = (ScrollPattern)view.GetCurrentPattern(ScrollPattern.Pattern);
        scroll.SetScrollPercent(ScrollPattern.NoScroll, 0);
        if (Wait.For(() => scroll.Current.VerticalScrollPercent == 0 ? view : null, 3000) is null) throw new InvalidOperationException("the panel's content didn't scroll to its top");
        Thread.Sleep(500);
        var r = view.Current.BoundingRectangle;
        const int moves = 10;
        var (x, top, far) = ((int)(r.X + r.Width / 2), r.Y + r.Height * 0.1, r.Height * (double)drag["distance"]!);
        var asked = (int)drag["durationMs"]!;
        var took = Hands.Touch(Enumerable.Range(0, moves + 1).Select(i => (x, (int)Math.Round(top + far * i / moves))).ToList(), 0, asked / moves);
        Console.WriteLine($"the drag took {took} ms of the {asked} it should");
        // Half as long again is room for a busy machine to be late with the last move, and well short of a slow drag.
        if (took > asked * 1.5) throw new InvalidOperationException($"the drag took {took} ms and the case's is {asked} ms, so this wasn't the case's drag");
    }

    private static object Observe(Shop shop, int before, bool inside)
    {
        var all = shop.All();
        var state = new Dictionary<string, object>();
        foreach (var e in all)
        {
            if (Role(e) == "checkbox") state["checked"] = ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;
            if (e.Current.ControlType == ControlType.ComboBox)
            {
                state["expanded"] = ((ExpandCollapsePattern)e.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Current.ExpandCollapseState == ExpandCollapseState.Expanded;
                if (e.TryGetCurrentPattern(ValuePattern.Pattern, out var value) && ((ValuePattern)value).Current.Value is { Length: > 0 } words) state["value"] = words;
            }
        }
        var panel = all.FirstOrDefault(e => e.Current.AutomationId == PanelId);
        if (!all.Any(e => Role(e) == "checkbox" || e.Current.ControlType == ControlType.ComboBox)) state["open"] = panel is not null;
        var focused = Shop.Focused();
        // What a screen reader says of a panel focus has just moved into: its name, then its help text. tools/nvda hears NVDA say it.
        var announce = new List<string>();
        if (panel is not null && !inside && InPanel(focused)) announce.AddRange(new[] { panel.Current.Name, panel.Current.HelpText }.Where(w => w.Length > 0));
        announce.AddRange(shop.Said);
        return new { state, fires = Heard(shop).Where(e => e.N > before).Select(e => JsonNode.Parse(e.Fired)).ToList(), focus = focused is null ? null : Target(focused), announce };
    }

    private static List<(int N, string Fired)> Heard(Shop shop) => (Wait.For(shop.Events, 3000) ?? throw new InvalidOperationException("Ouro Shop's page didn't answer for 3 s"))
        .Split('\n').Select(l => (int.Parse(l[..l.IndexOf(' ')]), l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..])).ToList();

    private static bool InPanel(AutomationElement? e)
    {
        for (; e is not null; e = TreeWalker.RawViewWalker.GetParent(e))
            if (e.Current.AutomationId == PanelId) return true;
        return false;
    }

    /// <summary>An element's role as a spec's agent tree says it: a switch is a Button that toggles, and a select's button a ComboBox.</summary>
    private static string Role(AutomationElement e)
    {
        var type = e.Current.ControlType;
        if (type == ControlType.CheckBox || type == ControlType.Button && e.TryGetCurrentPattern(TogglePattern.Pattern, out _)) return "checkbox";
        if (type == ControlType.Button || type == ControlType.ComboBox) return "button";
        return type == ControlType.Window || type == ControlType.Pane ? "group" : Shop.Role(e).ToLowerInvariant();
    }

    private static object Target(AutomationElement e)
    {
        if (e.Current.ControlType == ControlType.ListItem) return new { slot = "options", name = e.Current.Name };
        return e.Current.AutomationId.StartsWith("slot.", StringComparison.Ordinal) ? new { slot = e.Current.AutomationId["slot.".Length..] } : new { role = Role(e), name = e.Current.Name };
    }

    private static AutomationElement Find(Shop shop, JsonNode target)
    {
        var (role, slot, name) = ((string?)target["role"], (string?)target["slot"], (string?)target["name"]);
        bool Is(AutomationElement e) => slot is null ? e.Current.Name == name && Role(e) == role
            : slot == "options" ? e.Current.ControlType == ControlType.ListItem && e.Current.Name == name
            : e.Current.AutomationId == $"slot.{slot}";
        return Wait.For(() => shop.All().FirstOrDefault(Is), 3000) ?? throw new InvalidOperationException($"nothing on the page is {target.ToJsonString()}");
    }
}

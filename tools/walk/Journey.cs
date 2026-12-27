// Runs a core journey (vendor/core/journeys) on Ouro Shop's journey page and writes the screen after each step as core's same-screen rule asks: every element of
// UI Automation's control view, in its order, with its role, name, states, value, place in the Tab order and box. Each step gets a new app that does the steps up
// to it, because finding the Tab order moves focus.
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Automation;

namespace OuroShop.Walk;

internal static class Journey
{
    /// <summary>What is on the screen, and the size the screen was drawn at, in effective pixels.</summary>
    private sealed record Reading(List<(string Id, Dictionary<string, object> Node)> Nodes, object Frame);

    public static object Run(string app, string file)
    {
        var journey = JsonNode.Parse(File.ReadAllText(file))!;
        object? size = null;
        var steps = journey["steps"]!.AsArray();
        var read = new Dictionary<string, object>();
        for (var i = 0; i < steps.Count; i++)
        {
            using var shop = new Shop(app, $"--theme light --journey \"{Path.GetFullPath(file)}\"", "journey");
            Shop.Focus(shop.Need("start"));
            foreach (var step in steps.Skip(1).Take(i))
            {
                Hands.Press(((string?)step!["key"] ?? throw new InvalidOperationException($"{step["id"]} presses no key. Fix: add pointer presses to tools/walk/Journey.cs")).Replace("Arrow", ""));
                Thread.Sleep(400);
            }
            var (nodes, frame) = Settled(shop);
            size ??= frame;
            Shop.Focus(shop.Need("start"));
            var stops = shop.Walk(false, (now, _) => now.Case == "end");
            if (stops.LastOrDefault() is { Id: "" } cut) throw new InvalidOperationException($"{steps[i]!["id"]}: Tab didn't get through the screen: {cut.Name}");
            foreach (var (id, node) in nodes)
                if (stops.FindIndex(s => s.Id == id) is var at and >= 0) node["focus"] = at + 1;
            read[(string)steps[i]!["id"]!] = nodes.Select(n => n.Node).ToList();
        }
        return new { journey = (string)journey["name"]!, version = (string)journey["version"]!, platform = "windows", screen = size, steps = read };
    }

    /// <summary>The screen once two readings in a row are the same.</summary>
    private static Reading Settled(Shop shop)
    {
        var last = "";
        for (var i = 0; i < 12; i++)
        {
            var now = Wait.For(() => Nodes(shop), 3000) ?? throw new InvalidOperationException("Ouro Shop's page didn't answer for 3 s");
            var said = JsonSerializer.Serialize(new { now.Frame, Nodes = now.Nodes.Select(n => n.Node) }, Program.Json);
            if (said == last) return now;
            last = said;
            Thread.Sleep(300);
        }
        throw new InvalidOperationException($"the screen kept changing for 4 s; last it was {last}");
    }

    private static Reading? Nodes(Shop shop)
    {
        var screen = shop.InPage("journey.screen") ?? throw new InvalidOperationException("The journey's screen isn't on the page");
        var frame = screen.Current.BoundingRectangle;
        var scale = Hands.GetDpiForWindow(shop.Window.Current.NativeWindowHandle) / 96.0;
        double Epx(double pixels) => Math.Round(pixels / scale, 2);
        var focused = Shop.Focused() is { } on ? Shop.Id(on) : "";
        var nodes = new List<(string, Dictionary<string, object>)>();
        foreach (AutomationElement e in screen.FindAll(TreeScope.Descendants, Automation.ControlViewCondition))
        {
            // A group with no name that takes no focus, such as a page header, says nothing of its own; web's reading leaves it out too.
            if (e.Current.ControlType == ControlType.Group && e.Current.Name.Length == 0 && !e.Current.IsKeyboardFocusable) continue;
            var (id, box) = (Shop.Id(e), e.Current.BoundingRectangle);
            var node = new Dictionary<string, object>
            {
                ["role"] = Role(e), ["name"] = e.Current.Name,
                ["box"] = new { x = Epx(box.X - frame.X), y = Epx(box.Y - frame.Y), width = Epx(box.Width), height = Epx(box.Height) },
            };
            if (States(e, id == focused) is { Count: > 0 } states) node["states"] = states;
            if (e.Current.ControlType == ControlType.Edit && e.TryGetCurrentPattern(ValuePattern.Pattern, out var value) && ((ValuePattern)value).Current.Value is { Length: > 0 } words) node["value"] = words;
            nodes.Add((id, node));
        }
        return new(nodes, new { width = Epx(frame.Width), height = Epx(frame.Height) });
    }

    private static List<string> States(AutomationElement e, bool focused)
    {
        var states = new List<string>();
        if (e.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle) && ((TogglePattern)toggle).Current.ToggleState == ToggleState.On) states.Add("checked");
        if (!e.Current.IsEnabled) states.Add("disabled");
        if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var list) && ((ExpandCollapsePattern)list).Current.ExpandCollapseState == ExpandCollapseState.Expanded) states.Add("expanded");
        if (focused) states.Add("focused");
        if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var item) && ((SelectionItemPattern)item).Current.IsSelected) states.Add("selected");
        return states;
    }

    /// <summary>A control type as one of core's screen roles.</summary>
    private static string Role(AutomationElement e)
    {
        var type = e.Current.ControlType;
        if (type == ControlType.Text) return e.GetCurrentPropertyValue(AutomationElement.HeadingLevelProperty) is { } level && $"{level}" is not ("None" or "0") ? "heading" : "text";
        if (type == ControlType.CheckBox || type == ControlType.Button && e.TryGetCurrentPattern(TogglePattern.Pattern, out _)) return "checkbox";
        if (type == ControlType.Button || type == ControlType.ComboBox) return "button";
        if (type == ControlType.List || type == ControlType.Group || type == ControlType.Pane || type == ControlType.Custom) return "group";
        if (type == ControlType.ListItem) return "listitem";
        if (type == ControlType.Edit) return "textbox";
        if (type == ControlType.Image) return "image";
        if (type == ControlType.ProgressBar) return "progressbar";
        if (type == ControlType.StatusBar) return "status";
        throw new InvalidOperationException($"{Shop.Role(e)} \"{e.Current.Name}\" has no screen role in core. Fix: map it in tools/walk/Journey.cs");
    }
}

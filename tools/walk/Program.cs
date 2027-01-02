// Reads Ouro Shop's cases page (samples/OuroShop/OuroShop.WinUI/SpecCases.cs) with a real keyboard and UI Automation, for tools/claims.mts.
// Usage: OuroShop.Walk read <app> <out.json> <setting> [<app argument>...]   each case's tree, and the stops Tab and Shift+Tab make
//        OuroShop.Walk keys <app> <out.json> <keys.json> [until|from <component>]   what each spec's keyboard line says, done with those keys;
//                                                                            "until" stops before the component's first scenario and "from" starts there
//        OuroShop.Walk replay <app> <out.json> <specs folder>                what follows each input of core's behaviour cases, for tools/replay.mts
//        OuroShop.Walk journey <app> <out.json> <journey.json>               the screen after each step of a core journey, for core's comparison with web's
using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Automation;
using OuroShop.Walk;

internal static class Program
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, MaxDepth = 128 };

    [MTAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 4 || args[0] is not ("read" or "keys" or "replay" or "journey"))
        {
            Console.Error.WriteLine("usage: OuroShop.Walk read <app> <out.json> <setting> [<app argument>...] | keys <app> <out.json> <keys.json> [until|from <component>] | replay <app> <out.json> <specs folder> | journey <app> <out.json> <journey.json>");
            return 2;
        }
        Hands.SetProcessDPIAware();
        var clock = Stopwatch.StartNew();
        var faults = new SortedDictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var evidence = args[0] switch
            {
                "read" => Read(args[1], args[3], string.Join(" ", args[4..]), faults),
                "replay" => Replay.Run(args[1], args[3]),
                "journey" => Journey.Run(args[1], args[3]),
                _ => new Keys(args[1]).Run(Scenarios(args[3], args[4..])),
            };
            File.WriteAllText(args[2], JsonSerializer.Serialize(evidence, Json));
        }
        catch (Exception x)
        {
            Console.WriteLine($"::error::{args[0]} {args[3]}: {x.Message}{Shop.Crash()}");
            Console.Error.WriteLine(x);
            return 1;
        }
        foreach (var (at, why) in faults) Console.WriteLine($"::error::{args[0]} {args[3]}: {at}: {why}");
        Console.WriteLine($"{args[0]} {args[3]}: {clock.Elapsed.TotalSeconds:0.0} s");
        return faults.Count == 0 ? 0 : 1;
    }

    private static List<JsonElement> Scenarios(string file, string[] part)
    {
        var all = JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("scenarios").EnumerateArray().ToList();
        if (part.Length == 0) return all;
        var cut = part is ["until" or "from", _] ? all.FindIndex(s => s.GetProperty("component").GetString() == part[1]) : -1;
        if (cut < 0) throw new ArgumentException($"no such part of {file}: {string.Join(" ", part)}");
        return part[0] == "until" ? all[..cut] : all[cut..];
    }

    /// <summary>What the page is under one setting. What can't be read is in <paramref name="faults"/> by its case, or as "Tab" or "Shift+Tab", and the rest is kept.</summary>
    private static object Read(string app, string setting, string arguments, SortedDictionary<string, string> faults)
    {
        var shop = new Shop(app, arguments);
        try
        {
            var trees = new SortedDictionary<string, Node>(StringComparer.Ordinal);
            // The panels that are cases of a spec; the page's own extra ones are for keys.json.
            var openers = new List<string>();
            foreach (AutomationElement e in shop.Window.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                var id = e.Current.AutomationId;
                if (id.StartsWith("case.", StringComparison.Ordinal) && id != "case.events" || id.StartsWith("extra.", StringComparison.Ordinal))
                {
                    try { trees[id] = Shop.Read(e); }
                    catch (Exception x) { faults[id.StartsWith("case.", StringComparison.Ordinal) ? id["case.".Length..] : id] = x.Message; }
                }
                else if (id.StartsWith("open.", StringComparison.Ordinal) && !id.Contains(".removes-") && id is not ("open.sheet.leaves" or "open.dialog.grows")) openers.Add(id["open.".Length..]);
            }
            // Shift+Tab goes back from where Tab started, so it meets the last stop first.
            List<Stop> Page(bool back)
            {
                List<Stop> stops = [];
                string? cut;
                try
                {
                    Shop.Focus(shop.Need("start"));
                    stops = shop.Walk(back, (now, _) => now.Case == "start");
                    cut = stops.LastOrDefault() is { Id: "" } last ? last.Name : null;
                }
                catch (Exception x) { cut = x.Message; }
                if ((shop.Died() is { } how ? cut is null ? how : $"{how}; {cut}" : cut) is { } why) faults[back ? "Shift+Tab" : "Tab"] = why;
                return stops;
            }
            var forward = Page(false);
            // A new app's elements have other ids, so stops walked in one couldn't be matched to these trees.
            var back = new List<Stop>();
            if (shop.Died() is null) back = Page(true);
            else faults["Shift+Tab"] = "not walked, because Ouro Shop stopped running during Tab";
            var panels = new SortedDictionary<string, object>(StringComparer.Ordinal);
            for (var i = 0; i < openers.Count; i++)
            {
                var id = openers[i];
                // A panel is read whole in one app, so after a crash the next one gets a new app. The crash itself is already in faults.
                if (shop.Died() is not null)
                {
                    shop.Dispose();
                    try { shop = new Shop(app, arguments); }
                    catch (Exception x)
                    {
                        foreach (var left in openers.Skip(i)) faults[left] = $"Ouro Shop didn't open again: {x.Message}";
                        break;
                    }
                }
                string? wrong = null;
                try { panels[id] = Panel(shop, id); }
                catch (Exception x) { wrong = x.Message; }
                if (shop.Died() is { } how) wrong = wrong is null ? how : $"{how}; {wrong}";
                if (wrong is null) continue;
                faults[id] = wrong;
                panels.Remove(id);
                // What it left open would be in the next one's way.
                shop.Dispose();
            }
            return new { setting, arguments, trees, forward, back, panels, faults };
        }
        finally { shop.Dispose(); }
    }

    /// <summary>Whether an open panel has its buttons, and focus too when it takes it: a sheet beside the page leaves focus there.</summary>
    private static bool Settled(AutomationElement panel, string id) =>
        panel.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)) is not null
        && (!panel.Current.IsKeyboardFocusable || Shop.Focused() is { } now && Shop.Describe(now).Case == $"case.{id}");

    /// <summary>A panel opened from its button with Enter: its tree, where focus went, the stops both ways, and how it was left.</summary>
    private static object Panel(Shop shop, string id)
    {
        var opener = shop.Need($"open.{id}");
        Shop.Focus(opener);
        Hands.Press("Enter");
        var panel = Wait.For(() => Shop.ById(shop.Window, $"case.{id}"), 5000) ?? throw new InvalidOperationException($"{id} didn't open");
        // Tab walks the page faster than a slow machine finishes what each press starts, and a panel opened behind that isn't laid out yet: it has no controls, and
        // focus is still on its opener. One that never gets them is read as it is, for the claims to fail.
        Wait.For(() => Settled(panel, id) ? "" : null, 15_000);
        Thread.Sleep(600);
        // A panel that is still being sized has buttons and focus, and a scroller it then takes away again: its tree is the one it has twice in a row.
        var tree = Shop.Read(panel);
        for (var i = 0; i < 12; i++)
        {
            Thread.Sleep(300);
            var now = Shop.Read(panel);
            var same = JsonSerializer.Serialize(now, Json) == JsonSerializer.Serialize(tree, Json);
            tree = now;
            if (same) break;
        }
        object? bounds = null;
        if (id.StartsWith("sheet.", StringComparison.Ordinal))
        {
            var sheet = panel.Current.BoundingRectangle;
            var host = shop.Need("cases.viewport").Current.BoundingRectangle;
            if (!sheet.IsEmpty && !host.IsEmpty)
                bounds = new { sheet = new { sheet.X, sheet.Y, sheet.Width, sheet.Height }, host = new { host.X, host.Y, host.Width, host.Height } };
        }
        var first = Shop.Describe(Shop.Focused()!);
        var inside = first.Case == $"case.{id}";
        List<Stop> Round(bool back)
        {
            if (inside) return shop.Walk(back, (now, so) => so.Any(s => s.Id == now.Id), ring: true);
            // A panel beside the page has its place in the page's own order: after everything on it.
            Shop.Focus(shop.Need(back ? "start" : "end"));
            return shop.Walk(back, (now, _) => now.Case is "start" or "end");
        }
        var forward = Round(false);
        var back = Round(true);
        if (inside) Hands.Press("Escape");
        else
        {
            var close = panel.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().First(e => Shop.Matches(e, "Button|Close"));
            Shop.Focus(close);
            Hands.Press("Enter");
        }
        if (Wait.For(() => Shop.ById(shop.Window, $"case.{id}") is null ? "" : null, 5000) is null) throw new InvalidOperationException($"{id} didn't close");
        return new { tree, bounds, focusOnOpening = first, forward, back };
    }
}

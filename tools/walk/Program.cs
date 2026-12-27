// Reads Ouro Shop's cases page (samples/OuroShop/OuroShop.WinUI/SpecCases.cs) with a real keyboard and UI Automation, for tools/claims.mts.
// Usage: OuroShop.Walk read <app> <out.json> <setting> [<app argument>...]   each case's tree, and the stops Tab and Shift+Tab make
//        OuroShop.Walk keys <app> <out.json> <keys.json>                     what each spec's keyboard line says, done with those keys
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
        if (args.Length < 4 || args[0] is not ("read" or "keys"))
        {
            Console.Error.WriteLine("usage: OuroShop.Walk read <app> <out.json> <setting> [<app argument>...] | keys <app> <out.json> <keys.json>");
            return 2;
        }
        Hands.SetProcessDPIAware();
        var clock = Stopwatch.StartNew();
        try
        {
            var evidence = args[0] == "read" ? Read(args[1], args[3], string.Join(" ", args[4..])) : new Keys(args[1]).Run(JsonDocument.Parse(File.ReadAllText(args[3])).RootElement.GetProperty("scenarios"));
            File.WriteAllText(args[2], JsonSerializer.Serialize(evidence, Json));
            Console.WriteLine($"{args[0]} {args[3]}: {clock.Elapsed.TotalSeconds:0.0} s");
            return 0;
        }
        catch (Exception x)
        {
            Console.WriteLine($"::error::{args[0]} {args[3]}: {x.Message}{Shop.Crash()}");
            Console.Error.WriteLine(x);
            return 1;
        }
    }

    private static object Read(string app, string setting, string arguments)
    {
        using var shop = new Shop(app, arguments);
        var start = shop.Need("start");
        var end = shop.Need("end");
        var trees = new SortedDictionary<string, Node>(StringComparer.Ordinal);
        // The panels that are cases of a spec; the page's own extra ones are for keys.json.
        var stop = new List<string>();
        foreach (AutomationElement e in shop.Window.FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            var id = e.Current.AutomationId;
            if (id.StartsWith("case.", StringComparison.Ordinal) && id != "case.events" || id.StartsWith("extra.", StringComparison.Ordinal)) trees[id] = Shop.Read(e);
            else if (id.StartsWith("open.", StringComparison.Ordinal) && !id.Contains(".removes-") && id != "open.sheet.leaves") stop.Add(id["open.".Length..]);
        }
        Shop.Focus(start);
        var forward = Shop.Walk(false, (now, _) => now.Case == "start");
        // Shift+Tab goes back from where Tab started, so it meets the last stop first.
        Shop.Focus(start);
        var back = Shop.Walk(true, (now, _) => now.Case == "start");
        var panels = stop.ToDictionary(id => id, id => { try { return Panel(shop, id, start, end); } catch (Exception x) { throw new InvalidOperationException($"{id}: {x.Message}", x); } });
        return new { setting, arguments, trees, forward, back, panels };
    }

    /// <summary>A panel opened from its button with Enter: its tree, where focus went, the stops both ways, and how it was left.</summary>
    private static object Panel(Shop shop, string id, AutomationElement start, AutomationElement end)
    {
        var opener = shop.Need($"open.{id}");
        Shop.Focus(opener);
        Hands.Press("Enter");
        var panel = Wait.For(() => Shop.ById(shop.Window, $"case.{id}"), 5000) ?? throw new InvalidOperationException($"{id} didn't open");
        Thread.Sleep(600);
        var tree = Shop.Read(panel);
        var first = Shop.Describe(Shop.Focused()!);
        var inside = first.Case == $"case.{id}";
        List<Stop> Round(bool back)
        {
            if (inside) return Shop.Walk(back, (now, so) => so.Any(s => s.Id == now.Id), ring: true);
            // A panel beside the page has its place in the page's own order: after everything on it.
            Shop.Focus(back ? start : end);
            return Shop.Walk(back, (now, _) => now.Case is "start" or "end");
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
        return new { tree, focusOnOpening = first, forward, back };
    }
}

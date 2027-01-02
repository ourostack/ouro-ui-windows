// A page that gets more at its end and points something out (core's page.spec.json: more and show). --page screen-more shows it, waiting for its button,
// or asking by itself with --more near, and tools/more.ps1 uses it by touch, wheel and key. The rows are parts of the app's own: one a person can press,
// and one with a colour of its own, which the mark has to show on too.
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class MoreGallery
{
    /// <summary>A screen's catalog with the app's own rows.</summary>
    public static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog(new JsonObject
    {
        ["App.Order"] = Part("An order a person can open."),
        ["App.Late"] = Part("An order that is late, on a colour of its own."),
    });

    private static JsonObject Part(string description) => new()
    {
        ["description"] = description, ["events"] = new JsonObject(),
        ["props"] = new JsonObject { ["words"] = new JsonObject { ["description"] = "What it says.", ["type"] = new JsonObject { ["kind"] = "string" } } },
    };

    public static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
        new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };

    /// <summary>The orders from the first to the last. Number 17 is late.</summary>
    public static IEnumerable<JsonNode> Orders(int count) => Enumerable.Range(1, count).Select(i =>
        Node($"order-{i}", i == 17 ? "App.Late" : "App.Order", new JsonObject { ["words"] = i == 17 ? "Order 17: limes, late" : $"Order {i}" }));

    /// <summary>A screen that draws those rows.</summary>
    public static OuroScreen Screen()
    {
        var screen = new OuroScreen();
        screen.Parts["App.Order"] = part =>
        {
            var row = new OuroItem { Title = (string)part.Node["props"]!["words"]!, Description = "Lemons" };
            row.Click += (_, _) => { };
            return row;
        };
        screen.Parts["App.Late"] = part => new Border
        {
            Background = OuroUI.Brush(0xFF6B3F1D),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            Child = new TextBlock { Text = (string)part.Node["props"]!["words"]!, Foreground = OuroUI.Brush(0xFFFFFFFF) },
        };
        return screen;
    }

    /// <param name="more">What the page says once it has answered: press or near.</param>
    /// <param name="count">How many orders it starts with.</param>
    public static OuroScreen Page(string more, int count)
    {
        var screen = Screen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        var (loading, show) = (false, "");
        var (asked, shown) = (0, new List<string>());
        JsonObject Tree()
        {
            var props = new JsonObject { ["title"] = "Shop orders", ["more"] = loading ? "loading" : more };
            if (show.Length > 0) props["show"] = show;
            return Node("orders", "Screen.Page", props,
            [
                Node("status", "Text", new JsonObject { ["text"] = $"Asked for more: {asked}. Shown: {(shown.Count == 0 ? "none" : string.Join(", ", shown))}.", ["tone"] = "muted" }),
                Node("find-late", "Screen.Button", new JsonObject { ["label"] = "Find the late order", ["tone"] = "secondary", ["variant"] = "outline" }),
                Node("find-far", "Screen.Button", new JsonObject { ["label"] = "Find order 28", ["tone"] = "secondary", ["variant"] = "outline" }),
                .. Orders(count),
            ]);
        }
        async void Get()
        {
            await Task.Delay(1500);
            // The second time there are no more orders, though the host still says there may be.
            (loading, count) = (false, 50);
            screen.Show(Catalog, Tree());
        }
        screen.OnEvent = e =>
        {
            switch (e.Event)
            {
                case "more":
                    (loading, asked) = (true, asked + 1);
                    Get();
                    break;
                case "shown":
                    shown.Add(show);
                    show = "";
                    break;
                case "press":
                    show = e.Id == "find-late" ? "order-17" : "order-28";
                    break;
            }
            screen.Show(Catalog, Tree());
            return Task.CompletedTask;
        };
        if (screen.Show(Catalog, Tree()) is { Count: > 0 } problems) throw new InvalidOperationException($"The screen doesn't validate: {string.Join("; ", problems)}");
        return screen;
    }
}

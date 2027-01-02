// A page's footer on real controls. First every room in core's footer cases (vendor/core/screens-page.cases.json): a real page of that size, with a bar,
// content, footer and covered bottom of those heights, and where its footer is and how far it scrolls. Then what a change between the two ways keeps.
// CI runs it with --footer-check FILE --cases FILE and judges the file it writes; tools/footer.ps1 does the rest with real touch, wheel and keys.
// A hosted machine has no touch keyboard, so this sets how much of the page's bottom one covers.
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace OuroShop;

internal sealed class FooterCheck
{
    // The heights of what the page holds beside its tall part, and the gaps between (16) and around them (16).
    private const double Above = 100, Field = 44, Last = 20, Gaps = 16 * 3 + 32;
    private readonly List<object> results = new();
    private readonly Canvas canvas = new();
    private readonly OuroScreenCatalog catalog = OuroScreenRules.Catalog(new JsonObject
    {
        ["App.Block"] = new JsonObject { ["description"] = "Something as tall as the check needs.", ["props"] = new JsonObject(), ["events"] = new JsonObject() },
        ["App.Field"] = new JsonObject { ["description"] = "A field to type in.", ["props"] = new JsonObject(), ["events"] = new JsonObject() },
    });

    private OuroScreen screen = new();
    private OuroPage page = null!;
    private Border above = null!, tall = null!, last = null!;
    private TextBox field = null!;

    public static Window Start(string path, string cases)
    {
        var check = new FooterCheck();
        var window = new Window { Title = "Ouro Shop: footer check", Content = check.canvas };
        check.canvas.Loaded += async (_, _) =>
        {
            try { await check.Run(JsonNode.Parse(File.ReadAllText(cases), documentOptions: new JsonDocumentOptions { MaxDepth = 2048 })!["footers"]!.AsArray()); }
            catch (Exception e) { check.Say("The check ran to its end", false, e.ToString()); }
            File.WriteAllText(path, JsonSerializer.Serialize(check.results, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        };
        return window;
    }

    private void Say(string what, bool ok, string saw) => results.Add(new { what, ok, saw });

    private T Part<T>(string name) => (T)typeof(OuroPage).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page)!;
    private ScrollViewer Inner => Part<ScrollViewer>("scroll");
    private ScrollViewer Whole => Part<ScrollViewer>("whole");
    private Grid Foot => Part<Grid>("foot");
    private bool Line => Part<Border>("footerLine").Visibility == Visibility.Visible;
    private bool Stays => Part<bool>("stays");
    private ScrollViewer Active => Stays ? Inner : Whole;
    private double FootEnds => Y(Foot) + Foot.ActualHeight;
    private void Cover(double by) => typeof(OuroPage).GetProperty("Covered", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, by);
    private double Y(FrameworkElement e) => e.TransformToVisual(page).TransformPoint(default).Y;
    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1;

    // Past the page's own work, which it queues after layout.
    private async Task Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            await Task.Delay(30);
            canvas.UpdateLayout();
            var turn = new TaskCompletionSource();
            canvas.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, turn.SetResult);
            await turn.Task;
        }
    }

    private static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
        new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };

    private void Show(bool hideTitle = false, bool refreshable = false, bool footed = true)
    {
        var props = new JsonObject { ["title"] = "Reminders", ["hideTitle"] = hideTitle, ["refreshable"] = refreshable };
        if (footed) props["footer"] = new JsonArray("go", "note");
        var nodes = new List<JsonNode> { Node("above", "App.Block", new()), Node("field", "App.Field", new()), Node("tall", "App.Block", new()), Node("last", "App.Block", new()) };
        if (footed)
        {
            nodes.Add(Node("note", "Text", new() { ["text"] = "Later" }));
            nodes.Add(Node("go", "Screen.Button", new() { ["label"] = "Turn on" }));
        }
        if (screen.Show(catalog, Node("page", "Screen.Page", props, [.. nodes])) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join("; ", problems));
        canvas.UpdateLayout();
        page = Find<OuroPage>(screen) ?? throw new InvalidOperationException("The screen drew no page.");
    }

    private void Fresh(double width, bool hideTitle = false, bool refreshable = false)
    {
        canvas.Children.Clear();
        var blocks = new Dictionary<string, Border>();
        field = new TextBox { Height = Field, MinHeight = 0 };
        AutomationProperties.SetName(field, "Name");
        screen = new OuroScreen { Width = width, Height = 600 };
        screen.Parts["App.Block"] = part => blocks[part.Id] = new Border { Height = part.Id == "above" ? Above : Last };
        screen.Parts["App.Field"] = _ => field;
        canvas.Children.Add(screen);
        Show(hideTitle, refreshable);
        (above, tall, last) = (blocks["above"], blocks["tall"], blocks["last"]);
    }

    private void Room(double height, double keyboard, double top, double content, double footer)
    {
        screen.Height = height;
        Part<Border>("bar").Height = top;
        tall.Height = content - Gaps - Above - Field - Last;
        var panel = Part<StackPanel>("footer");
        panel.Height = footer - panel.Margin.Top - panel.Margin.Bottom;
        Cover(keyboard);
    }

    private async Task Run(JsonArray cases)
    {
        foreach (var c in cases)
        {
            double Of(string part, string key) => c![part]![key]!.GetValue<double>();
            Fresh(390, hideTitle: Of("room", "top") == 0);
            // A page that loads asks Windows for its keyboard, and there is none here.
            await Settle();
            Room(Of("room", "height"), Of("room", "keyboard"), Of("room", "top"), Of("room", "content"), Of("room", "footer"));
            await Settle();
            var (stays, from, scrolls, line) = (Stays, Y(Foot), Active.ScrollableHeight, Line);
            Active.ChangeView(null, 100000, null, true);
            await Settle();
            var clear = Y(Foot) - Y(last) - last.ActualHeight;
            var want = c!["place"]!["stays"]!.GetValue<bool>();
            // WinUI doesn't scroll a page the keyboard covers whole, and nobody sees where it would be.
            var shows = Of("room", "height") > Of("room", "keyboard");
            // At the end, the last thing stops its margin above the footer, or higher when everything fits, and a footer that scrolls has come to the bottom.
            Say(c["why"]!.GetValue<string>(), stays == want && Near(from, Of("place", "from")) && Near(scrolls, Of("place", "scrolls")) && clear >= 15
                && (!shows || Near(FootEnds, Of("room", "height") - Of("room", "keyboard"))) && line == (want && Of("place", "scrolls") > 1) && !Line,
                $"stays {stays}, from {from:0.#}, scrolls {scrolls:0.#}, line {line} then {Line}, the last thing ends {clear:0.#} above the footer, which ends at {FootEnds:0.#}");
        }
        await Changes();
        await Keyboard();
        await Bare();
        await Pull();
        await Widths();
    }

    private object? Focused => FocusManager.GetFocusedElement(canvas.XamlRoot);

    private async Task Changes()
    {
        Fresh(390);
        Room(700, 0, 44, 1400, 100);
        await Settle();
        var go = Find<OuroButton>(Foot)!;
        go.Focus(FocusState.Programmatic);
        Inner.ChangeView(null, 300, null, true);
        await Settle();
        var focused = Focused;
        Room(700, 0, 44, 1400, 400);
        await Settle();
        Say("A footer that gets too tall scrolls, and the same button has focus, still in view", !Stays && ReferenceEquals(Find<OuroButton>(Foot), go) && ReferenceEquals(Focused, focused) && Y(go) >= 43 && Y(go) + go.ActualHeight <= 701, $"stays {Stays}, button at {Y(go):0.#}, scrolled {Whole.VerticalOffset:0.#}");

        Whole.ChangeView(null, 0, null, true);
        await Settle();
        Room(640, 0, 44, 1400, 400);
        await Settle();
        Say("A page scrolled away from a focused button in its footer stays there when its height changes", !Stays && ReferenceEquals(Focused, focused) && Near(Whole.VerticalOffset, 0), $"stays {Stays}, scrolled {Whole.VerticalOffset:0.#}");

        Fresh(390);
        Room(700, 0, 44, 1400, 100);
        await Settle();
        Inner.ChangeView(null, 300, null, true);
        await Settle();
        var at = Y(last);
        Room(700, 0, 44, 1400, 400);
        await Settle();
        var (scrolled, there) = (Whole.VerticalOffset, Y(last));
        Room(700, 0, 44, 1400, 100);
        await Settle();
        Say("A change each way leaves the page scrolled as far as it was", Near(scrolled, 300) && Near(there, at) && Stays && Near(Inner.VerticalOffset, 300) && Near(Y(last), at) && Near(Whole.VerticalOffset, 0), $"{scrolled:0.#} then {Inner.VerticalOffset:0.#}; the last thing at {at:0.#}, {there:0.#}, {Y(last):0.#}");

        Fresh(390);
        Room(700, 0, 44, 1400, 60);
        above.Height = 700 - 44 - 60 - 90;
        await Settle();
        field.Focus(FocusState.Programmatic);
        await Settle();
        var low = Y(field);
        Room(700, 0, 44, 1400, 150);
        await Settle();
        Say("A footer that gets taller and still stays doesn't cover the field being typed in", Stays && low + Field > Y(Foot) && Y(field) + Field <= Y(Foot) + 1 && Y(field) >= 43, $"field from {low:0.#} to {Y(field):0.#}, footer at {Y(Foot):0.#}, stays {Stays}");

        Show(footed: false);
        await Settle();
        var (gone, tallNow) = (Foot.Visibility == Visibility.Collapsed && Stays && Near(Inner.ActualHeight, 700 - 44), Inner.ActualHeight);
        Show();
        await Settle();
        Say("A page whose footer goes has its whole height back, and one that gets a footer has it at the bottom", gone && Near(FootEnds, 700), $"gone {gone}, {tallNow:0.#} tall, back at {Y(Foot):0.#}");
    }

    private async Task Keyboard()
    {
        await AsksOutsideEvents();
        foreach (var (name, footer) in new[] { ("the footer sits on it", 60.0), ("the footer scrolls", 220.0) })
        {
            Fresh(390);
            Room(700, 0, 44, 1400, footer);
            // The field at the bottom of what shows, where a keyboard covers it.
            above.Height = 700 - 44 - footer - 90;
            await Settle();
            field.Focus(FocusState.Programmatic);
            await Settle();
            var before = Y(field);
            Cover(336);
            await Settle();
            var up = Y(field);
            var under = Stays ? Y(Foot) : 364;
            Say($"The keyboard comes up, {name}, and the field being typed in stays in view", before > 364 && ReferenceEquals(Focused, field) && up >= 43 && up + Field <= under + 1 && Stays == (footer == 60) && (!Stays || Near(FootEnds, 364)), $"field from {before:0.#} to {up:0.#}, footer at {Y(Foot):0.#}, stays {Stays}");
            Cover(0);
            await Settle();
            Say($"The keyboard goes again after {name}", ReferenceEquals(Focused, field) && Y(field) >= 43 && Y(field) + Field <= Y(Foot) + 1 && Near(FootEnds, 700), $"field {Y(field):0.#}, footer at {Y(Foot):0.#}");
        }
    }

    // Windows' keyboard answers from another process, and WinUI closes the app when a message reaches it during that wait in one of its events.
    private async Task AsksOutsideEvents()
    {
        canvas.Children.Clear();
        var asked = new OuroPage { Title = "Reminders", Width = 390, Height = 600 };
        bool Hears() => typeof(OuroPage).GetField("keyboard", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(asked) is not null;
        // These run after the page's own handlers for the same events.
        bool? loading = null, leaving = null;
        asked.Loaded += (_, _) => loading = Hears();
        asked.Unloaded += (_, _) => leaving = Hears();
        canvas.Children.Add(asked);
        await Settle();
        var loaded = Hears();
        canvas.Children.Clear();
        await Settle();
        Say("A page asks Windows for its keyboard after the event that loads it, and lets go of it after the one that takes it away", loading == false && loaded && leaving == true && !Hears(), $"has it while loading {loading}, then {loaded}, while leaving {leaving}, then {Hears()}");
    }

    private async Task Bare()
    {
        Fresh(390, hideTitle: true);
        await Settle();
        var bar = Part<Border>("bar");
        var peer = FrameworkElementAutomationPeer.CreatePeerForElement(page);
        var words = Words(peer).ToList();
        Say("With no bar the page starts at the top, and a screen reader hears its name and no title", bar.ActualHeight == 0 && Near(Y(Inner), 0) && peer.GetName() == "Reminders" && !words.Contains("Reminders"), $"scrolls from {Y(Inner):0.#}, named {peer.GetName()}, holds {string.Join(", ", words)}");
        Show();
        await Settle();
        Say("The bar comes back with the title", bar.Visibility == Visibility.Visible && Words(FrameworkElementAutomationPeer.CreatePeerForElement(page)).Contains("Reminders"), $"{bar.Visibility}");
    }

    private static IEnumerable<string> Words(AutomationPeer peer) =>
        (peer.GetChildren() ?? []).SelectMany(p => Words(p).Prepend(p.GetName())).Where(n => n.Length > 0);

    private async Task Pull()
    {
        Fresh(390, refreshable: true);
        Room(700, 0, 44, 1400, 400);
        await Settle();
        var still = Inner.VerticalOffset == 0;
        Whole.ChangeView(null, 200, null, true);
        await Settle();
        var (held, at, whole, total) = (Inner.VerticalOffset, Y(last), Whole.VerticalOffset, Whole.ScrollableHeight);
        Whole.ChangeView(null, 0, null, true);
        await Settle();
        var back = Y(last);
        Say("WinUI takes a pull only at the top of a page whose footer scrolls, and nothing moves for that", still && Near(held, 2) && Near(whole, 200) && Near(at, back - 200) && Near(total, Whole.ScrollableHeight) && Inner.VerticalOffset == 0, $"inside {held:0.#}, the last thing at {at:0.#} then {back:0.#}, scrolls {total:0.#} then {Whole.ScrollableHeight:0.#}");

        Whole.ChangeView(null, 200, null, true);
        await Settle();
        tall.Height -= 500;
        await Settle();
        Say("A page that gets much shorter while it is scrolled down ends where what it holds ends", Near(Whole.ScrollableHeight, total - 500) && Near(Inner.VerticalOffset, 2) && Near(Y(Foot) - Y(last) - last.ActualHeight, 16), $"scrolls {total:0.#} then {Whole.ScrollableHeight:0.#}, inside {Inner.VerticalOffset:0.#}, the last thing ends {Y(Foot) - Y(last) - last.ActualHeight:0.#} above the footer");

        Fresh(390, refreshable: true);
        Room(700, 0, 44, 1400, 400);
        await Settle();
        // As it is when a finger catches a page that still moves: scrolled, and not yet at rest.
        Whole.ChangeView(null, 200, null, true);
        Whole.UpdateLayout();
        var early = Inner.VerticalOffset;
        typeof(OuroPage).GetMethod("HoldPull", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
        Say("The pull is held by the time a finger that catches the page has landed", Near(Whole.VerticalOffset, 200) && Near(Inner.VerticalOffset, 2), $"scrolled {Whole.VerticalOffset:0.#}, inside {early:0.#} then {Inner.VerticalOffset:0.#}");
    }

    private async Task Widths()
    {
        foreach (var (width, want) in new[] { (320.0, 288.0), (700.0, 560.0) })
        {
            Fresh(width);
            await Settle();
            var go = Find<OuroButton>(Foot)!;
            var x = go.TransformToVisual(page).TransformPoint(default).X;
            var note = Part<StackPanel>("footer").Children.OfType<TextBlock>().First();
            Say($"At {width} wide the button is {want} wide and in the middle, with its line centred under it", Near(go.ActualWidth, want) && Near(x, (width - want) / 2) && note.TextAlignment == TextAlignment.Center && Y(note) >= Y(go) + go.ActualHeight, $"{go.ActualWidth:0.#} from {x:0.#}");
        }
    }

    private static T? Find<T>(DependencyObject from) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T hit) return hit;
            if (Find<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}

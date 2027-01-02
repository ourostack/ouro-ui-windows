// Two pages on real controls. First every room in core's layouts (vendor/core/screens-page.cases.json): real pages in a part of that size, with
// that fold, and where each is, what shows, and the order and the names UI Automation gives. Then core's changes: a person types, the room or the
// app's tree changes, and what they typed and where focus is. Last, what those leave out: how far a page had scrolled, the edge, and a page that
// was the whole screen.
// CI runs it with --two-pages-check FILE --cases FILE and judges the file it writes; tools/two-pages.ps1 does the rest in the gallery's window.
// No machine CI has folds, and Windows says nothing of one that does, so this gives the part its fold.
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

internal sealed class TwoPagesCheck
{
    private readonly List<object> results = new();
    private readonly Canvas canvas = new();
    // Has the focus while nobody is in the pages, or WinUI would give it to the first thing in them.
    private readonly Button outside = new() { Content = "Outside", Width = 80 };
    private readonly Dictionary<string, TextBox> fields = new();
    private readonly OuroScreenCatalog catalog = OuroScreenRules.Catalog(new JsonObject
    {
        // Core's cases have a Screen.TextField, which this kit doesn't draw yet.
        ["App.Field"] = new JsonObject { ["description"] = "A field to type in.", ["props"] = new JsonObject(), ["events"] = new JsonObject() },
    });

    private OuroScreen screen = new();
    private int made;

    public static Window Start(string path, string cases)
    {
        var check = new TwoPagesCheck();
        check.canvas.Children.Add(check.outside);
        var window = new Window { Title = "Ouro Shop: two pages check", Content = check.canvas };
        check.canvas.Loaded += async (_, _) =>
        {
            try { await check.Run(JsonNode.Parse(File.ReadAllText(cases), documentOptions: new JsonDocumentOptions { MaxDepth = 2048 })!); }
            catch (Exception e) { check.Say("The check ran to its end", false, e.ToString()); }
            File.WriteAllText(path, JsonSerializer.Serialize(check.results, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        };
        return window;
    }

    /// <summary>Gives a screen's two pages a fold, or takes it away.</summary>
    public static void Fold(OuroScreen screen, OuroFold? fold)
    {
        if (Find<OuroTwoPages>(screen) is { } two) typeof(OuroTwoPages).GetProperty("Fold", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(two, fold);
    }

    private void Say(string what, bool ok, string saw) => results.Add(new { what, ok, saw });

    private OuroTwoPages Two => Find<OuroTwoPages>(screen) ?? throw new InvalidOperationException("The screen drew no two pages.");
    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1;

    private async Task Settle()
    {
        for (var i = 0; i < 2; i++)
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

    private async Task Fresh(JsonObject tree)
    {
        outside.Focus(FocusState.Programmatic);
        canvas.Children.Remove(screen);
        fields.Clear();
        made = 0;
        screen = new OuroScreen { Width = 390, Height = 844 };
        screen.Parts["App.Field"] = part =>
        {
            made++;
            var field = new TextBox { MinHeight = 44 };
            AutomationProperties.SetName(field, part.Id);
            return fields[part.Id] = field;
        };
        canvas.Children.Add(screen);
        Show(tree);
        await Settle();
    }

    private void Show(JsonObject tree)
    {
        if (screen.Show(catalog, tree.DeepClone()) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join("; ", problems));
        canvas.UpdateLayout();
    }

    private async Task Room(double width, double height, OuroFold? fold = null)
    {
        (screen.Width, screen.Height) = (width, height);
        Fold(screen, fold);
        await Settle();
    }

    private Task Room(JsonNode room)
    {
        double Of(JsonNode from, string key) => from[key]!.GetValue<double>();
        return Room(Of(room, "width"), Of(room, "height"),
            room["fold"] is { } f ? new(f["runs"]!.GetValue<string>() == "upright", Of(f, "from"), Of(f, "to"), f["bent"]!.GetValue<bool>()) : null);
    }

    // What assistive technology finds, in its order: the pages by node id, each with its name.
    private List<(string Id, string Name)> Reads() =>
        (FrameworkElementAutomationPeer.CreatePeerForElement(Two).GetChildren() ?? [])
            .Select(p => (Short(p.GetAutomationId()), p.GetAutomationControlType() == AutomationControlType.Pane ? p.GetName() : $"{p.GetName()}, a {p.GetAutomationControlType()}")).ToList();

    private static string Short(string id) => id.StartsWith("screen.", StringComparison.Ordinal) ? id["screen.".Length..] : id;

    private OuroPage Page(string id) => All<OuroPage>(screen).First(p => AutomationProperties.GetAutomationId(p) == $"screen.{id}");

    private (double X, double Y, double Width, double Height) Box(FrameworkElement e)
    {
        var at = e.TransformToVisual(Two).TransformPoint(default);
        return (at.X, at.Y, e.ActualWidth, e.ActualHeight);
    }

    // Whose focus it is: a node's id, a page's for its title, or null outside both pages.
    private string? Focused()
    {
        if (FocusManager.GetFocusedElement(canvas.XamlRoot) is not FrameworkElement on || ReferenceEquals(on, outside)) return null;
        var id = Short(AutomationProperties.GetAutomationId(on));
        return id.EndsWith(".title", StringComparison.Ordinal) ? id[..^".title".Length] : id.Length > 0 ? id : on.GetType().Name;
    }

    private async Task Run(JsonNode cases)
    {
        var screens = cases["screens"]!.AsObject();
        JsonObject Tree(string name)
        {
            static void Swap(JsonNode node)
            {
                if (node["component"]!.GetValue<string>() == "Screen.TextField") (node["component"], node["props"]) = ("App.Field", new JsonObject());
                foreach (var child in node["children"]!.AsArray()) Swap(child!);
            }
            var tree = screens[name]!.DeepClone().AsObject();
            Swap(tree);
            return tree;
        }
        await Layouts(cases["layouts"]!.AsArray(), Tree("two pages"));
        foreach (var c in cases["changes"]!.AsArray()) await Change(c!, Tree(c!["screen"]!.GetValue<string>()));
        await Swapped(Tree("two pages"));
        await Scrolled();
        await Edge(Tree("two pages"));
        await Alone(Tree("two pages"));
    }

    private async Task Layouts(JsonArray cases, JsonObject tree)
    {
        var names = new Dictionary<string, string> { ["wheel"] = "Drop", ["feed"] = "The Toilet" };
        var skipped = 0;
        foreach (var c in cases)
        {
            // An app's tabs aren't drawn here yet, so nothing gives two pages a column of them (#207).
            if (c!["room"]!["tabs"] is not null)
            {
                skipped++;
                continue;
            }
            var pages = c["pages"]!;
            var props = new JsonObject { ["main"] = pages["main"]!.DeepClone() };
            if (pages["top"] is { } top) props["top"] = top.DeepClone();
            tree["props"] = props;
            await Fresh(tree);
            await Room(c["room"]!);
            var places = c["places"]!.AsArray();
            var reads = Reads();
            var ok = reads.Count == places.Count && Focused() is null;
            var saw = new List<string>();
            foreach (var id in names.Keys)
            {
                var page = Page(id);
                var box = Box(page);
                saw.Add(page.Visibility == Visibility.Visible ? $"{id} at {box.X:0.#},{box.Y:0.#}, {box.Width:0.#}x{box.Height:0.#}" : $"{id} gone");
                var place = places.FirstOrDefault(p => p!["page"]!.GetValue<string>() == id);
                double Of(string key) => place![key]!.GetValue<double>();
                ok &= place is null
                    ? page.Visibility == Visibility.Collapsed
                    : page.Visibility == Visibility.Visible && Near(box.X, Of("start")) && Near(box.Y, Of("top")) && Near(box.Width, Of("width")) && Near(box.Height, Of("height"));
            }
            ok &= reads.SequenceEqual(places.Select(p => p!["page"]!.GetValue<string>()).Select(id => (id, names[id])));
            Say(c["why"]!.GetValue<string>(), ok, $"{string.Join("; ", saw)}; reads {string.Join(", ", reads)}; focus {Focused() ?? "nowhere"}");
        }
        Say("Every room without tabs was tried", cases.Count - skipped >= 26, $"{cases.Count - skipped} of {cases.Count}");
    }

    private async Task Change(JsonNode c, JsonObject tree)
    {
        await Fresh(tree);
        var (wrong, step) = (new List<string>(), 0);
        foreach (var s in c["steps"]!.AsArray())
        {
            step++;
            var todo = s!["do"]!;
            if (todo["room"] is { } room) await Room(room);
            else if (todo["type"] is { } type)
            {
                var field = fields[type["id"]!.GetValue<string>()];
                field.Focus(FocusState.Programmatic);
                field.Text = type["text"]!.GetValue<string>();
                await Settle();
            }
            else
            {
                tree["props"] = todo["props"]!.DeepClone();
                Show(tree);
                await Settle();
            }
            var reads = string.Join(",", Reads().Select(r => r.Id));
            var want = string.Join(",", s["reads"]!.AsArray().Select(r => r!.GetValue<string>()));
            if (reads != want) wrong.Add($"step {step} reads {reads}, not {want}");
            foreach (var (id, text) in s["typed"]!.AsObject())
                if (fields[id].Text != text!.GetValue<string>()) wrong.Add($"step {step} has \"{fields[id].Text}\" in {id}");
            var focus = s["focus"]?.GetValue<string>();
            if (Focused() != focus) wrong.Add($"step {step} has focus on {Focused() ?? "nothing"}, not {focus ?? "nothing"}");
        }
        if (made != fields.Count) wrong.Add($"made {made} fields for {fields.Count}");
        Say(c["why"]!.GetValue<string>(), wrong.Count == 0, wrong.Count == 0 ? $"{step} steps" : string.Join("; ", wrong));
    }

    // The app makes the other page the main one while there is room for one, and the person has gone somewhere else since the first went.
    private async Task Swapped(JsonObject tree)
    {
        void Main(string id)
        {
            tree["props"] = new JsonObject { ["main"] = id };
            Show(tree);
        }
        await Fresh(tree);
        Main("wheel");
        await Room(1024, 768);
        fields["find"].Focus(FocusState.Programmatic);
        await Room(500, 768);
        fields["note"].Focus(FocusState.Programmatic);
        await Settle();
        Main("feed");
        await Settle();
        var swapped = Focused();
        await Room(1024, 768);
        Say("Focus goes to the title of a page that comes back as the one it was on goes, and back again", (swapped, Focused()) == ("feed", "note"), $"{swapped}, then {Focused()}");
    }

    private static JsonObject Long(string id, string title) =>
        Node(id, "Screen.Page", new JsonObject { ["title"] = title },
            [.. Enumerable.Range(1, 60).Select(i => (JsonNode)Node($"{id}-{i}", "Text", new JsonObject { ["text"] = $"Row {i} of {title}, with more words than a narrow page has room for in one line" }))]);

    // The row at the top of a page, and how far it is from it.
    private (string Id, double At) Top(string page)
    {
        var view = View(page);
        foreach (var row in All<TextBlock>(view).Where(t => AutomationProperties.GetAutomationId(t).StartsWith($"screen.{page}-", StringComparison.Ordinal)))
            if (row.TransformToVisual(view).TransformPoint(default).Y is var y && y + row.ActualHeight > 0) return (Short(AutomationProperties.GetAutomationId(row)), y);
        return ("", 0);
    }

    private ScrollViewer View(string page) => All<ScrollViewer>(Page(page)).First(v => AutomationProperties.GetAutomationId(v) == $"screen.{page}.viewport");

    private async Task Scrolled()
    {
        var far = Long("right", "Right");
        await Fresh(Node("both", "Screen.TwoPages", new JsonObject { ["main"] = "left" }, Long("left", "Left"), far.DeepClone()));
        await Room(1024, 768);
        View("left").ChangeView(null, 300, null, true);
        View("right").ChangeView(null, 700, null, true);
        await Settle();
        var (left, right) = (Top("left"), Top("right"));
        await Room(500, 768);
        var still = Top("left");
        await Room(1024, 768);
        var back = Top("right");
        Say("A page that went comes back scrolled as far as it was, and the one that stayed is where it was", right.Id.Length > 0 && back.Id == right.Id && Near(back.At, right.At) && still.Id == left.Id && Top("left").Id == left.Id, $"right {right} then {back}; left {left}, {still}, {Top("left")}");
        await Room(500, 768);
        await Room(1400, 768);
        var wide = Top("right");
        Say("It comes back at the same row when it is wider and its rows take fewer lines", wide.Id == right.Id, $"{right} then {wide}, scrolled {View("right").VerticalOffset:0.#}");
        await Room(500, 768);
        Show(far);
        await Settle();
        var whole = Top("right");
        Say("It is at the same row when the app makes it the whole screen after it had no room", whole.Id == right.Id, $"{right} then {whole}, scrolled {View("right").VerticalOffset:0.#}");
    }

    private async Task Edge(JsonObject tree)
    {
        await Fresh(tree);
        await Room(1024, 768);
        var line = (Border)typeof(OuroTwoPages).GetField("edge", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Two)!;
        var (shows, at) = (line.Visibility == Visibility.Visible, Box(line));
        await Room(951, 669, new(true, 475, 476, false));
        var around = line.Visibility == Visibility.Visible;
        await Room(500, 768);
        Say("There is an edge where two pages meet, and none around a fold or beside one page", shows && Near(at.X, 512) && Near(at.Width, 1) && Near(at.Height, 768) && !around && line.Visibility == Visibility.Collapsed, $"{at} {shows}, at a fold {around}, one page {line.Visibility}");
    }

    private async Task Alone(JsonObject tree)
    {
        var page = tree["children"]![1]!.DeepClone().AsObject();
        await Fresh(page);
        await Room(1024, 768);
        var find = fields["find"];
        find.Focus(FocusState.Programmatic);
        find.Text = "Maya";
        await Settle();
        Show(tree);
        await Settle();
        var two = (Reads: string.Join(",", Reads().Select(r => r.Id)), Focus: Focused(), Same: ReferenceEquals(fields["find"], find), find.Text);
        // The one that has no room is the whole screen next.
        await Room(500, 768);
        var gone = Focused();
        Show(page);
        await Settle();
        var shown = Page("feed");
        Say("A page that was the whole screen keeps what was typed and the focus as one of two, and is the whole screen again after it had no room",
            two == ("wheel,feed", "find", true, "Maya") && gone == "wheel" && made == 2 && shown.Visibility == Visibility.Visible && Near(shown.ActualWidth, 500) && find.Text == "Maya" && find.IsLoaded, $"{two}; then focus on {gone}; then {shown.Visibility}, {shown.ActualWidth:0.#} wide, made {made}, \"{find.Text}\"");
    }

    private static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    private static T? Find<T>(DependencyObject from) where T : DependencyObject => All<T>(from).FirstOrDefault();
}

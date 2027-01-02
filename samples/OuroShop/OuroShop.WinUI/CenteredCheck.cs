// A page's centred group on real controls: every one of core's centred layouts (vendor/core/screens-page.cases.json) that is for the text size
// Windows is set to, with the middle of each part and of every line of words measured. Then what those leave out: the gaps, the widest the words
// go, an empty group, and parts that move in and out of one.
// CI runs it with --centered-check FILE --cases FILE at the usual text size and at 225%, and judges the file it writes (tools/centered.ps1).
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Ouro.UI.Windows;
using Rect = global::Windows.Foundation.Rect;

namespace OuroShop;

internal sealed class CenteredCheck
{
    private readonly List<object> results = [];
    private readonly Canvas canvas = new();
    // What its pictures are of: read from the left whichever way the page is, and tall enough that no page scrolls.
    private readonly Grid frame = new() { Height = 2400 };
    private readonly Dictionary<TextBlock, List<(double Left, double Right, double Top)>> lines = [];
    private OuroScreen screen = new();

    public static Window Start(string path, string cases)
    {
        var check = new CenteredCheck();
        var window = new Window { Title = "Ouro Shop: centred group check", Content = check.canvas };
        check.canvas.Children.Add(check.frame);
        check.canvas.Loaded += async (_, _) =>
        {
            try { await check.Run(JsonNode.Parse(File.ReadAllText(cases), documentOptions: new JsonDocumentOptions { MaxDepth = 2048 })!); }
            catch (Exception e) { check.Say("The check ran to its end", false, e.ToString()); }
            File.WriteAllText(path, JsonSerializer.Serialize(check.results, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        };
        return window;
    }

    private void Say(string what, bool ok, string saw) => results.Add(new { what, ok, saw });

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1;

    private static bool Middle(double left, double right, double width) => Near((left + right) / 2, width / 2);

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

    private async Task Fresh(JsonObject tree, double width, bool rtl = false)
    {
        frame.Children.Clear();
        screen = CenteredGallery.Screen();
        (frame.Width, screen.FlowDirection) = (width, rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
        frame.Children.Add(screen);
        await Show(tree);
    }

    private async Task Show(JsonObject tree)
    {
        if (screen.Show(CenteredGallery.Catalog, tree.DeepClone()) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join("; ", problems));
        await Settle();
        await Read();
    }

    private async Task Run(JsonNode cases)
    {
        var largest = OuroUI.TextScale >= 2.2;
        var screens = cases["screens"]!.AsObject();
        JsonObject Tree(string name)
        {
            static void Swap(JsonNode node)
            {
                // This kit doesn't draw Screen.Picture yet (#221).
                if (node["component"]!.GetValue<string>() == "Screen.Picture") (node["component"], node["props"]) = ("App.Picture", new JsonObject { ["label"] = node["props"]!["label"]!.DeepClone() });
                foreach (var child in node["children"]!.AsArray()) Swap(child!);
            }
            var tree = screens[name]!.DeepClone().AsObject();
            Swap(tree);
            return tree;
        }
        var (size, measured) = (largest ? "largest" : "usual", 0);
        foreach (var c in cases["centered"]!.AsArray())
        {
            if (c!["text"]!.GetValue<string>() != size) continue;
            await Layout(c, Tree(c["screen"]!.GetValue<string>()));
            measured++;
        }
        await Widest(Tree("welcome, centred, with a long line"), largest);
        await SideBySide(Tree("welcome, centred, with two buttons side by side"));
        await Gaps(Tree("welcome, centred, one group in another"));
        await Empty();
        await Moved();
        Say($"Every layout for the {size} text size was measured", measured > 0, $"{measured} layouts");
    }

    private async Task Layout(JsonNode c, JsonObject tree)
    {
        var (width, rtl) = (c["width"]!.GetValue<double>(), c["direction"]!.GetValue<string>() == "rtl");
        await Fresh(tree, width, rtl);
        var (wrong, saw) = (new List<string>(), new List<string>());
        IEnumerable<string> Ids(string key) => c[key]!.AsArray().Select(n => n!.GetValue<string>());
        var inner = Inner((Panel)VisualTreeHelper.GetParent(Part(tree["children"]![0]!["id"]!.GetValue<string>())));
        if (!Near(inner.Left + inner.Right, width) || inner.Width < width - 48) wrong.Add($"the page's room goes from {inner.Left:0.#} to {inner.Right:0.#}");
        foreach (var id in Ids("centered"))
        {
            // A group in the middle of a page is as wide as the page's room, so both have one middle.
            var box = Box(Part(id));
            var lines = Words(id) is { } words ? Lines(words) : [(box.Left, box.Right, box.Top)];
            saw.Add($"{id} {Said(lines)}");
            if (lines.Count == 0 || !lines.All(l => Middle(l.Left, l.Right, width))) wrong.Add($"{id} isn't in the middle, {width / 2:0.#}");
        }
        foreach (var id in Ids("fills"))
            if (Box(Part(id)) is var box && !(Near(box.Left, inner.Left) && Near(box.Right, inner.Right))) wrong.Add($"{id} goes from {box.Left:0.#} to {box.Right:0.#}, not {inner.Left:0.#} to {inner.Right:0.#}");
        foreach (var id in Ids("starts"))
        {
            var room = Inner((Panel)VisualTreeHelper.GetParent(Part(id)));
            var lines = Lines(Words(id)!);
            saw.Add($"{id} {Said(lines)}");
            if (lines.Count == 0 || !lines.All(l => Near(rtl ? l.Right : l.Left, rtl ? room.Right : room.Left))) wrong.Add($"{id} doesn't start at {(rtl ? room.Right : room.Left):0.#}");
        }
        foreach (var id in Ids("wraps"))
            if (Lines(Words(id)!).Count < 2) wrong.Add($"{id} is on one line");
        foreach (var (t, drawn) in lines)
            if (t.IsTextTrimmed || drawn.Any(l => l.Left < -1 || l.Right > width + 1) || Cut(t, drawn)) wrong.Add($"\"{t.Text}\" is cut short");
        var texts = lines.Keys.OrderBy(t => Box(t).Top).ToList();
        foreach (var (above, below) in texts.Zip(texts.Skip(1)))
            if (Box(above).Bottom > Box(below).Top + 1 && Box(above).Right > Box(below).Left + 1 && Box(below).Right > Box(above).Left + 1) wrong.Add($"\"{above.Text}\" runs into \"{below.Text}\"");
        wrong.AddRange(ReadWrong(tree));
        Say(c["why"]!.GetValue<string>(), wrong.Count == 0, string.Join("; ", wrong.Count == 0 ? saw : [.. wrong, .. saw]));
    }

    // Whether a text lacks lines at its end: it has less height than its words need, or its last line isn't drawn at its bottom, as when what holds
    // it is too low. A line is about a quarter taller than its baseline is deep.
    private bool Cut(TextBlock t, List<(double Left, double Right, double Top)> drawn)
    {
        var (box, slot) = (Box(t), LayoutInformation.GetLayoutSlot(t));
        t.Measure(new global::Windows.Foundation.Size(slot.Width + 1, double.PositiveInfinity));
        var needs = t.DesiredSize.Height - t.Margin.Top - t.Margin.Bottom;
        t.InvalidateMeasure();
        return drawn.Count == 0 || needs > box.Height + 1 || box.Bottom - drawn[^1].Top > t.BaselineOffset * 1.5;
    }

    // What UI Automation finds: everything that shows or does something, from the top down, and no stop for a group.
    private List<string> ReadWrong(JsonObject tree)
    {
        var (want, groups) = (new List<string>(), new List<string>());
        void Walk(JsonNode node)
        {
            var (id, component) = (node["id"]!.GetValue<string>(), node["component"]!.GetValue<string>());
            if (component == "Screen.Centered") groups.Add(id);
            else if (component is "Heading" or "Text" or "Screen.Button" or "App.Picture") want.Add(id);
            foreach (var child in node["children"]!.AsArray()) Walk(child!);
        }
        Walk(tree);
        var found = new List<(string Id, AutomationPeer Peer)>();
        void Hear(AutomationPeer peer)
        {
            found.Add((Short(peer.GetAutomationId()), peer));
            foreach (var child in peer.GetChildren() ?? []) Hear(child);
        }
        Hear(FrameworkElementAutomationPeer.CreatePeerForElement(screen));
        var wrong = new List<string>();
        var heard = found.Where(f => want.Contains(f.Id)).Select(f => f.Id).ToList();
        if (!heard.SequenceEqual(want)) wrong.Add($"reads {string.Join(", ", heard)}, not {string.Join(", ", want)}");
        foreach (var (id, peer) in found)
        {
            if (groups.Contains(id)) wrong.Add($"the group {id} is a stop of its own");
            if (want.Contains(id) && peer.GetName().Length == 0) wrong.Add($"{id} has no name");
            if (want.Contains(id) && peer.IsKeyboardFocusable() != (peer.GetAutomationControlType() == AutomationControlType.Button)) wrong.Add($"{peer.GetAutomationControlType()} {id} takes the keyboard: {peer.IsKeyboardFocusable()}");
        }
        return wrong;
    }

    private async Task Widest(JsonObject tree, bool largest)
    {
        await Fresh(tree, 1024);
        var lines = Lines(Words("words")!);
        var widest = lines.Count == 0 ? 0 : lines.Max(l => l.Right - l.Left);
        Say(largest ? "At the largest text size the words use the whole width of a wide window" : "In a wide window no line of words is wider than 560",
            largest ? widest > 600 : widest is > 400 and <= 561, $"the widest is {widest:0.#}: {Said(lines)}");
    }

    private async Task SideBySide(JsonObject tree)
    {
        await Fresh(tree, 320);
        var (daily, weekend) = (Box(Part("daily")), Box(Part("weekend")));
        var narrow = weekend.Top >= daily.Bottom && Middle(daily.Left, daily.Right, 320) && Middle(weekend.Left, weekend.Right, 320);
        await Fresh(tree, 1024);
        var (one, two) = (Box(Part("daily")), Box(Part("weekend")));
        Say("Two buttons side by side are in the middle together where they fit, and one above the other where they don't",
            narrow && Near(one.Top, two.Top) && two.Left > one.Right && Middle(one.Left, two.Right, 1024), $"at 320 {daily} and {weekend}; at 1024 {one} and {two}");
    }

    private async Task Gaps(JsonObject tree)
    {
        await Fresh(tree, 390);
        var (small, large) = (Box(Part("words")).Top - Box(Part("title")).Bottom, Box(Part("title")).Top - Box(Part("face")).Bottom);
        Say("A group in a group has its own gap", Near(small, 8) && Near(large, 24), $"{small:0.#} in the one inside, {large:0.#} in the one around it");
    }

    private async Task Empty()
    {
        JsonObject Tree(params JsonNode[] held) => CenteredGallery.Node("page", "Screen.Page", new JsonObject { ["title"] = "Welcome" },
            CenteredGallery.Words("before", "Before"), CenteredGallery.Node("intro", "Screen.Centered", new JsonObject(), held), CenteredGallery.Words("after", "After"));
        double Gap() => Box(Part("after")).Top - Box(Part("before")).Bottom;
        await Fresh(Tree(), 390);
        var none = Gap();
        await Show(Tree(CenteredGallery.Node("in", "Screen.Centered", new JsonObject())));
        var nested = Gap();
        await Show(Tree(CenteredGallery.Words("words", "Now it holds something")));
        var some = Gap();
        await Show(Tree());
        Say("A group with nothing in it takes no space and no gap, and takes its place once it holds something",
            Near(none, 16) && Near(nested, 16) && some > 40 && Near(Gap(), 16), $"{none:0.#} around an empty one, {nested:0.#} around one with an empty one in it, {some:0.#} around one with words, {Gap():0.#} once it is empty again");
    }

    private async Task Moved()
    {
        JsonNode[] Parts() =>
        [
            CenteredGallery.Title("Welcome", level: 2), CenteredGallery.Words("words", "Cook with what you have, and add what you need to the list as you go. It is all one list."), CenteredGallery.Later("Not now"),
            CenteredGallery.Node("badge", "Badge", new JsonObject { ["text"] = "New" }),
            CenteredGallery.Node("row", "Stack", new JsonObject { ["direction"] = "horizontal" }, CenteredGallery.Node("go", "Screen.Button", new JsonObject { ["label"] = "Start" })),
            CenteredGallery.Node("said", "Stack", new JsonObject { ["direction"] = "horizontal" }, CenteredGallery.Words("alone", "Words alone in a row")),
        ];
        JsonObject Page(params JsonNode[] children) => CenteredGallery.Node("page", "Screen.Page", new JsonObject { ["title"] = "Shop" }, children);
        var held = Page(CenteredGallery.Node("intro", "Screen.Centered", new JsonObject(), Parts()));
        string[] ids = ["title", "words", "later", "badge", "go", "alone"];
        List<(double Left, double Right, double Top)> Of(string id) => Words(id) is { } words ? Lines(words) : [(Box(Part(id)).Left, Box(Part(id)).Right, 0)];
        bool Centred(string id) => Of(id) is { Count: > 0 } lines && lines.All(l => Middle(l.Left, l.Right, 1024));
        bool Start(string id) => Of(id) is { Count: > 0 } lines && lines.All(l => Near(l.Left, 16));
        string Where() => string.Join(", ", ids.Select(id => $"{id} {Said(Of(id))}"));

        await Fresh(held, 1024);
        var controls = ids.Select(Part).ToList();
        var (before, first) = (ids.All(Centred), Where());
        await Show(Page(Parts()));
        var (out_, second) = (ids.All(Start) && ids.Select(Part).SequenceEqual(controls) && double.IsInfinity(Part("words").MaxWidth), Where());
        await Show(held);
        Say("Parts that leave a group start where they would without it, and are in the middle again when they come back", before && out_ && ids.All(Centred) && ids.Select(Part).SequenceEqual(controls), $"in it: {first}; out of it: {second}; back in it: {Where()}");
    }

    private FrameworkElement Part(string id) => All<FrameworkElement>(screen).First(e => AutomationProperties.GetAutomationId(e) == $"screen.{id}");

    private TextBlock? Words(string id) => Part(id) switch { TextBlock t => t, UserControl { Content: TextBlock t } and not WavingHand => t, _ => null };

    private static string Short(string id) => id.StartsWith("screen.", StringComparison.Ordinal) ? id["screen.".Length..] : id;

    private Rect Box(FrameworkElement e) => e.TransformToVisual(canvas).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));

    // The room a text has for its lines: its own width is only that of its words.
    private Rect Room(TextBlock t)
    {
        var (box, slot) = (Box(t), LayoutInformation.GetLayoutSlot(t).Width - t.Margin.Left - t.Margin.Right);
        var width = t.HorizontalAlignment == HorizontalAlignment.Stretch ? Math.Max(box.Width, Math.Min(slot, t.MaxWidth)) : box.Width;
        return new Rect(screen.FlowDirection == FlowDirection.RightToLeft ? box.Right - width : box.Left, box.Top, width, box.Height);
    }

    // The room a panel gives its children.
    private Rect Inner(Panel panel)
    {
        var (box, pad) = (Box(panel), panel is StackPanel stack ? stack.Padding : default);
        return new Rect(box.X + pad.Left, box.Y + pad.Top, box.Width - pad.Left - pad.Right, box.Height - pad.Top - pad.Bottom);
    }

    private List<(double Left, double Right, double Top)> Lines(TextBlock t) => lines.GetValueOrDefault(t) ?? [];

    // Each line of words, from the pixels it draws. A letter has a little room of its own on each side of its ink, so the same words are drawn
    // against the left and the right edge as well, which shows how much there is at each end of each line.
    private async Task Read()
    {
        lines.Clear();
        var texts = All<TextBlock>(screen).Where(t => t.ActualWidth > 0 && t.Text.Trim().Length > 0).ToList();
        var own = texts.ConvertAll(t => t.ReadLocalValue(TextBlock.TextAlignmentProperty));
        var (drawn, scale) = await Ink(texts);
        foreach (var t in texts) t.TextAlignment = TextAlignment.Left;
        var (one, _) = await Ink(texts);
        foreach (var t in texts) t.TextAlignment = TextAlignment.Right;
        var (other, _) = await Ink(texts);
        for (var i = 0; i < texts.Count; i++)
        {
            if (own[i] == DependencyProperty.UnsetValue) texts[i].ClearValue(TextBlock.TextAlignmentProperty);
            else texts[i].SetValue(TextBlock.TextAlignmentProperty, own[i]);
        }
        canvas.UpdateLayout();
        for (var i = 0; i < texts.Count; i++)
        {
            var (now, a, b, box) = (drawn[i], one[i], other[i], Room(texts[i]));
            if (a.Count != now.Count || b.Count != now.Count) throw new InvalidOperationException($"\"{texts[i].Text}\" draws {now.Count} lines, {a.Count} against one edge and {b.Count} against the other.");
            lines[texts[i]] = now.Select((l, n) => (
                box.Left + (l.Left - Math.Min(a[n].Left, b[n].Left)) / scale,
                box.Right - (Math.Max(a[n].Right, b[n].Right) - l.Right) / scale,
                l.Top / scale)).ToList();
        }
    }

    // Where each text has ink in a picture of the whole page.
    private async Task<(List<List<(int Left, int Right, int Top, int Bottom)>> Texts, double Scale)> Ink(List<TextBlock> texts)
    {
        canvas.UpdateLayout();
        var picture = new RenderTargetBitmap();
        await picture.RenderAsync(frame);
        var (pixels, wide, high) = ((await picture.GetPixelsAsync()).ToArray(), picture.PixelWidth, picture.PixelHeight);
        var scale = wide / frame.ActualWidth;
        return (texts.ConvertAll(t =>
        {
            var box = Room(t);
            var (from, to, top, bottom) = (Math.Max(0, (int)(box.Left * scale)), Math.Min(wide, (int)Math.Ceiling(box.Right * scale)), Math.Max(0, (int)(box.Top * scale)), Math.Min(high, (int)Math.Ceiling(box.Bottom * scale)));
            var found = new List<(int Left, int Right, int Top, int Bottom)>();
            for (var y = top; y < bottom; y++)
            {
                var (left, right) = (-1, -1);
                for (var x = from; x < to; x++)
                {
                    // What is behind the words is the colour of the row above them.
                    var (here, behind) = ((y * wide + x) * 4, (top * wide + x) * 4);
                    if (Enumerable.Range(0, 4).All(c => Math.Abs(pixels[here + c] - pixels[behind + c]) < 48)) continue;
                    if (left < 0) left = x;
                    right = x + 1;
                }
                if (left < 0) continue;
                // The gap under the dot of an i isn't a new line.
                if (found.Count > 0 && found[^1] is var l && y - l.Bottom <= t.FontSize * scale * 0.1) found[^1] = (Math.Min(l.Left, left), Math.Max(l.Right, right), l.Top, y);
                else found.Add((left, right, y, y));
            }
            return found;
        }), scale);
    }


    private static string Said(List<(double Left, double Right, double Top)> lines) => lines.Count == 0 ? "has no lines" : string.Join(" / ", lines.Select(l => $"{l.Left:0.#} to {l.Right:0.#}"));

    private static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }
}

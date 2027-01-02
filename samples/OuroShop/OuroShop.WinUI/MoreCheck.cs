// A page's more and show on real controls: when it asks, where the focus goes once more has come, and how what show names comes into view, is marked and
// takes the focus. CI runs it with --more-check FILE and judges the file it writes; tools/more.ps1 does the rest with real touch, wheel and keys.
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace OuroShop;

internal sealed class MoreCheck
{
    private const double Width = 390, Height = 600;
    private readonly List<object> results = new();
    private readonly Grid place = new() { Width = Width, Height = Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly List<OuroScreenEvent> events = new();

    private OuroScreen screen = new();
    private Func<OuroScreenEvent, Task> answer = _ => Task.CompletedTask;
    // What the next tree says.
    private int rows;
    private string more = "none", show = "";
    private JsonNode[] first = [], last = [];
    private string[] footer = [];

    public static Window Start(string path)
    {
        var check = new MoreCheck();
        var window = new Window { Title = "Ouro Shop: more and show check", Content = check.place };
        check.place.Loaded += async (_, _) =>
        {
            try
            {
                await check.Run();
                check.Say("The check ran to its end", true, $"{check.results.Count} checks");
            }
            catch (Exception e) { check.Say("The check ran to its end", false, e.ToString()); }
            finally { await ScreenFades.Animate(true); }
            File.WriteAllText(path, JsonSerializer.Serialize(check.results, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        };
        return window;
    }

    private void Say(string what, bool ok, string saw) => results.Add(new { what, ok, saw });

    private OuroPage Page => Find<OuroPage>(screen) ?? throw new InvalidOperationException("The screen drew no page.");
    private T Part<T>(string name) => (T)typeof(OuroPage).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Page)!;
    private ScrollViewer Scroll => Part<bool>("stays") ? Part<ScrollViewer>("scroll") : Part<ScrollViewer>("whole");
    private OuroButton Button => Part<OuroButton>("moreButton");
    private string Marked => Part<string>("markedId");
    private int Asked => events.Count(e => e.Event == "more");
    private int Shown => events.Count(e => e.Event == "shown");
    private string Focused => FocusManager.GetFocusedElement(place.XamlRoot) is FrameworkElement e ? AutomationProperties.GetAutomationId(e) : "";
    private FrameworkElement Row(string id) => All(screen).First(e => AutomationProperties.GetAutomationId(e) == $"screen.{id}");
    private double Y(FrameworkElement e) => e.TransformToVisual(Scroll).TransformPoint(default).Y;
    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1.5;

    private async Task Settle(int ms = 150)
    {
        await Task.Delay(ms);
        place.UpdateLayout();
        var turn = new TaskCompletionSource();
        place.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, turn.SetResult);
        await turn.Task;
    }

    private JsonObject Tree()
    {
        var props = new JsonObject { ["title"] = "Orders", ["more"] = more };
        if (show.Length > 0) props["show"] = show;
        if (footer.Length > 0) props["footer"] = new JsonArray([.. footer.Select(f => (JsonNode)f)]);
        return MoreGallery.Node("orders", "Screen.Page", props, [.. first.Select(n => n.DeepClone()), .. MoreGallery.Orders(rows), .. last.Select(n => n.DeepClone())]);
    }

    private void Draw()
    {
        if (screen.Show(MoreGallery.Catalog, Tree()) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join("; ", problems));
    }

    private void Fresh(int count, string says = "none", string shows = "", JsonNode[]? before = null, JsonNode[]? after = null, string[]? foot = null, bool hidden = false)
    {
        place.Children.Clear();
        events.Clear();
        (rows, more, show, first, last, footer) = (count, says, shows, before ?? [], after ?? [], foot ?? []);
        answer = _ => Task.CompletedTask;
        screen = MoreGallery.Screen();
        screen.OnEvent = e =>
        {
            events.Add(e);
            return answer(e);
        };
        place.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        place.Children.Add(screen);
        Draw();
        place.UpdateLayout();
        Trace();
    }

    private readonly List<string> trace = new();
    private void Trace()
    {
        trace.Clear();
        var clock = Stopwatch.StartNew();
        if (Find<OuroPage>(screen) is null) return;
        Scroll.ViewChanged += (s, e) => trace.Add($"{clock.ElapsedMilliseconds}:{((ScrollViewer)s!).VerticalOffset:0}{(e.IsIntermediate ? "" : "!")}");
        screen.AddHandler(UIElement.BringIntoViewRequestedEvent, new Windows.Foundation.TypedEventHandler<UIElement, BringIntoViewRequestedEventArgs>((_, e) => trace.Add($"{clock.ElapsedMilliseconds}:bring {e.TargetElement?.GetType().Name} {e.Handled}")), true);
    }

    private async Task Run()
    {
        await ScreenFades.Animate(true);
        await Near();
        await Press();
        await Show();
        await Waits();
        await Still();
    }

    private async Task To(double offset)
    {
        Scroll.ChangeView(null, offset, null, true);
        await Settle();
    }

    private async Task Near()
    {
        Fresh(30, "near");
        await Settle(400);
        var (atTop, room) = (Asked, Scroll.ViewportHeight);
        var end = Scroll.ScrollableHeight;
        await To(end - room - 20);
        var before = Asked;
        var answered = new TaskCompletionSource();
        answer = _ => answered.Task;
        await To(end - room + 20);
        var near = Asked;
        await To(end);
        await To(end - 200);
        await To(end);
        Say("It asks by itself once less than one screen is left below, and once however much it is scrolled there",
            atTop == 0 && before == 0 && near == 1 && Asked == 1 && events[0].Origin is null, $"{atTop} at the top, {before} just before, {near} there, {Asked} after going back and forth; {end:0} to scroll, {room:0} shows");
        Say("While it waits for the answer, a spinner takes the place of the button's words, and the button keeps its name", Button.IsBusy && Button.Label == "Show more" && Button.ActualWidth >= 44, $"busy {Button.IsBusy}, {Button.ActualWidth:0} wide");

        more = "near";
        Draw();
        answered.SetResult();
        await Settle(400);
        await To(end - 300);
        await To(end);
        Say("An answer that adds nothing doesn't make it ask again", Asked == 1 && !Button.IsBusy, $"asked {Asked}, busy {Button.IsBusy}");

        more = "loading";
        Draw();
        await Settle();
        more = "near";
        Draw();
        await Settle(300);
        Say("Nor does one that says loading first", Asked == 1, $"asked {Asked}");

        rows = 50;
        Draw();
        await Settle(300);
        var far = Asked;
        await To(Scroll.ScrollableHeight);
        Say("Once more has come it asks again, near the new end", far == 1 && Asked == 2, $"{far} once it had come, {Asked} at the new end");

        Fresh(3, "near");
        await Settle(400);
        Say("A page that doesn't fill its screen asks without being scrolled", Asked == 1, $"asked {Asked}");

        Fresh(30, "press");
        await Settle(300);
        await To(Scroll.ScrollableHeight);
        Say("One that says press waits for its button", Asked == 0 && Button.Visibility == Visibility.Visible, $"asked {Asked}");

        // The footer isn't part of what is left.
        Fresh(3, "near", foot: ["go"], after: [MoreGallery.Node("go", "Screen.Button", new() { ["label"] = "New order" })]);
        await Settle(300);
        var y = Button.TransformToVisual(Page).TransformPoint(default);
        var go = Row("go").TransformToVisual(Page).TransformPoint(default);
        Say("The button is in the middle under the last row, above the footer", y.Y + Button.ActualHeight < go.Y && Near(y.X + Button.ActualWidth / 2, Page.ActualWidth / 2), $"button at {y.X:0},{y.Y:0}, {Button.ActualWidth:0} wide; footer at {go.Y:0}");
    }

    private async Task Press()
    {
        // The focus is on the button, and it says loading for a while.
        async Task Ask(int count, string then, int wait = 200)
        {
            answer = async e =>
            {
                if (e.Event != "more") return;
                more = "loading";
                Draw();
                await Task.Delay(wait);
                (rows, more) = (count, then);
                Draw();
            };
            Button.Focus(FocusState.Keyboard);
            await Settle();
            ScreenFades.Press(Button);
            await Settle(wait / 2);
        }

        Fresh(30, "press");
        await Settle(300);
        await To(Scroll.ScrollableHeight);
        await Ask(40, "press");
        var (busy, during) = (Button.IsBusy, Focused);
        var at = Y(Row("order-30"));
        await Settle(600);
        Say("Pressed, it asks once and keeps the focus while it waits", Asked == 1 && events[0].Origin is not null && busy && during == "screen.orders.more", $"asked {Asked} by {events[0].Origin}, busy {busy}, focus on {during}");
        Say("Once more has come, the focus goes from the button to the first new row, and nothing moves", Focused == "screen.order-31" && Near(Y(Row("order-30")), at), $"focus on {Focused}, the old last row from {at:0.#} to {Y(Row("order-30")):0.#}");

        Fresh(30, "press");
        await Settle(300);
        await Ask(30, "press");
        await Settle(600);
        Say("An answer that adds nothing leaves the focus on the button", Focused == "screen.orders.more", $"focus on {Focused}");

        Fresh(30, "press");
        await Settle(300);
        await Ask(30, "none");
        await Settle(600);
        Say("When the button goes and nothing came, the focus goes to the last row", Focused == "screen.order-30" && Button.Visibility == Visibility.Collapsed, $"focus on {Focused}, the button {Button.Visibility}");

        Fresh(0, "press", before: [MoreGallery.Node("rows", "Stack", new())]);
        await Settle(300);
        answer = e =>
        {
            (first, more) = ([MoreGallery.Node("rows", "Stack", new(), [.. MoreGallery.Orders(3)])], "none");
            Draw();
            return Task.CompletedTask;
        };
        Button.Focus(FocusState.Keyboard);
        await Settle();
        ScreenFades.Press(Button);
        await Settle(600);
        Say("Into an empty group, it goes to the first thing in it", Focused == "screen.order-1", $"focus on {Focused}");

        Fresh(30, "press");
        await Settle(300);
        await Ask(40, "none", wait: 500);
        Row("order-29").Focus(FocusState.Programmatic);
        await Settle(900);
        Say("The focus stays where the person took it while more was on its way", Focused == "screen.order-29", $"focus on {Focused}");
    }

    // The host leaves show out again once it is shown.
    private Task Drop(OuroScreenEvent e)
    {
        if (e.Event == "shown")
        {
            show = "";
            Draw();
        }
        return Task.CompletedTask;
    }

    private bool InTheMiddle(FrameworkElement part) => Near(Y(part) + part.ActualHeight / 2, Scroll.ViewportHeight / 2);

    private async Task Until(Func<bool> done)
    {
        await ScreenFades.Until(done);
        await Settle(100);
    }

    private async Task Show()
    {
        Fresh(60);
        answer = Drop;
        await Settle(300);
        show = "order-45";
        Draw();
        await Until(() => Shown == 1);
        var row = Row("order-45");
        var marked = Stopwatch.StartNew();
        var (was, part) = (Marked, events.FirstOrDefault()?.Value?["part"]?.GetValue<string>());
        Say("Something far down a long page comes to the middle, marked and with the focus, and the app is told once",
            InTheMiddle(row) && was == "order-45" && Focused == "screen.order-45" && Shown == 1 && part == "order-45", $"at {Y(row):0.#} of {Scroll.ViewportHeight:0}, marked \"{was}\", focus on {Focused}, shown {Shown}: {part}");
        await Settle(1700);
        var still = Marked;
        var early = marked.ElapsedMilliseconds;
        await ScreenFades.Until(() => Marked.Length == 0);
        Say("The mark stays for two and a half seconds after show has gone, then goes", still == "order-45" && marked.ElapsedMilliseconds is > 2200 and < 4000, $"still on \"{still}\" after {early} ms, gone after {marked.ElapsedMilliseconds} ms");

        await To(0);
        show = "order-45";
        Draw();
        await Until(() => Shown == 2);
        Say("The same one can be asked for again", InTheMiddle(Row("order-45")) && Marked == "order-45" && Shown == 2, $"at {Y(Row("order-45")):0.#}, marked \"{Marked}\", shown {Shown}");

        show = "order-44";
        var at = Scroll.VerticalOffset;
        Draw();
        await Until(() => Shown == 3);
        Say("Nothing moves for one that is in view, and the mark goes to it", Near(Scroll.VerticalOffset, at) && Marked == "order-44" && Focused == "screen.order-44", $"from {at:0.#} to {Scroll.VerticalOffset:0.#}, marked \"{Marked}\", focus on {Focused}");

        show = "order-60";
        Draw();
        await Until(() => Shown == 4);
        Say("The last one comes as near the middle as the page can go", Near(Scroll.VerticalOffset, Scroll.ScrollableHeight) && Marked == "order-60", $"{Scroll.VerticalOffset:0.#} of {Scroll.ScrollableHeight:0.#}");

        Fresh(30, shows: "order-25");
        answer = Drop;
        await Until(() => Shown == 1);
        Say("A page that opens with something to show goes there", InTheMiddle(Row("order-25")) && Focused == "screen.order-25", $"at {Y(Row("order-25")):0.#}, focus on {Focused}");

        Fresh(30, before: [.. MoreGallery.Orders(0), MoreGallery.Node("all", "Stack", new(), [.. Enumerable.Range(1, 40).Select(i => MoreGallery.Node($"line-{i}", "Text", new() { ["text"] = $"Line {i}" }))])]);
        answer = Drop;
        await Settle(300);
        await To(400);
        show = "all";
        Draw();
        await Until(() => Shown == 1);
        Say("Something taller than what shows has its top at the top", Near(Y(Row("all")), 0), $"its top is at {Y(Row("all")):0.#}");

        Fresh(30, before: [MoreGallery.Node("find", "Screen.TextField", new() { ["label"] = "Find an order" })]);
        answer = Drop;
        await Settle(300);
        var box = Find<TextBox>(screen)!;
        box.Focus(FocusState.Programmatic);
        await Settle();
        show = "order-25";
        Draw();
        await Until(() => Shown == 1);
        Say("Somebody who is typing keeps the focus in the field", ReferenceEquals(FocusManager.GetFocusedElement(place.XamlRoot), box) && InTheMiddle(Row("order-25")) && Marked == "order-25", $"focus on {Focused}, the row at {Y(Row("order-25")):0.#}, shown {Shown}, marked {Marked}; {string.Join(" ", trace)}");

        // The app changes the page while it is on its way there.
        Fresh(60);
        answer = Drop;
        await Settle(300);
        show = "order-45";
        Draw();
        // Late on its way, when the order can be seen and isn't in the middle yet.
        await ScreenFades.Until(() => Y(Row("order-45")) < Scroll.ViewportHeight * 0.9);
        first = [.. Enumerable.Range(1, 10).Select(i => MoreGallery.Node($"new-{i}", "Text", new() { ["text"] = $"A new line {i}" }))];
        Draw();
        await Until(() => Shown == 1);
        Say("It still gets there when the page changes on the way", InTheMiddle(Row("order-45")) && Shown == 1, $"at {Y(Row("order-45")):0.#}, shown {Shown}; {string.Join(" ", trace)}");

        // One comes in above and one goes below, so the page keeps its height and moves to keep what is in view in its place.
        Fresh(60);
        answer = Drop;
        await Settle(300);
        show = "order-45";
        Draw();
        await ScreenFades.Until(() => Scroll.VerticalOffset > 200);
        (first, rows) = ([MoreGallery.Node("newest", "App.Order", new() { ["words"] = "The newest order" })], 59);
        Draw();
        await Until(() => Shown == 1);
        Say("And when it changes but keeps its height", InTheMiddle(Row("order-45")) && Focused == "screen.order-45", $"at {Y(Row("order-45")):0.#}, focus on {Focused}; {string.Join(" ", trace)}");

        // Words are no Tab stop, before or after they have been shown.
        JsonNode Words(string words) => MoreGallery.Node("words", "Text", new() { ["text"] = words });
        Fresh(30, before: [Words("Limes are in")]);
        answer = Drop;
        await Settle(300);
        foreach (var time in new[] { 1, 2 })
        {
            show = "words";
            Draw();
            await Until(() => Shown == time);
        }
        var had = ReferenceEquals(FocusManager.GetFocusedElement(place.XamlRoot), Row("words"));
        Row("order-1").Focus(FocusState.Programmatic);
        await Settle();
        Say("Words that were shown twice are no Tab stop once the focus has moved on", had && !Row("words").IsTabStop, $"had the focus {had}, a stop {Row("words").IsTabStop}");

        await ScreenFades.Until(() => Part<bool>("fading"));
        var faded = Part<bool>("fading");
        first = [Words("Limes are in again")];
        Draw();
        await Settle(600);
        Say("The mark fades, and goes too when what it is on changes meanwhile", faded && Marked.Length == 0 && Part<object?>("mark") is null, $"faded {faded}, marked \"{Marked}\"");
    }

    private async Task Waits()
    {
        Fresh(30, "near", "order-25", hidden: true);
        answer = Drop;
        await Settle(600);
        var before = events.Count;
        place.Visibility = Visibility.Visible;
        await Until(() => Shown == 1);
        Say("A page that is hidden waits with both, and goes on when it shows", before == 0 && InTheMiddle(Row("order-25")) && Shown == 1, $"{before} events while hidden, then the row at {Y(Row("order-25")):0.#}, shown {Shown}");

        Fresh(30);
        answer = Drop;
        await Settle(300);
        place.Visibility = Visibility.Collapsed;
        await Settle(300);
        show = "order-25";
        Draw();
        await Settle(300);
        before = events.Count;
        place.Visibility = Visibility.Visible;
        await Until(() => Shown == 1);
        Say("So does one that was idle when it was hidden", before == 0 && Shown == 1 && InTheMiddle(Row("order-25")), $"{before} events while hidden, then shown {Shown}");

        // Anything else that moves the page on the way is the person.
        async Task Elsewhere(string who, Action scroll, Func<double> to)
        {
            var from = 0.0;
            // A machine that stalls can draw it there in one go, and then there was no way to catch it on.
            for (var go = 0; go < 5; go++)
            {
                Fresh(60);
                answer = Drop;
                await Settle(300);
                show = "order-50";
                Draw();
                await ScreenFades.Until(() => Scroll.VerticalOffset > 200);
                from = Scroll.VerticalOffset;
                if (from < Scroll.ScrollableHeight / 2) break;
            }
            scroll();
            await Until(() => Shown == 1);
            await Settle(800);
            Say($"A page {who} takes elsewhere on the way isn't pulled back", from < Scroll.ScrollableHeight / 2 && Near(Scroll.VerticalOffset, to()) && Shown == 1 && Marked == "order-50",
                $"from {from:0.#}, now at {Scroll.VerticalOffset:0.#} of {Scroll.ScrollableHeight:0}, shown {Shown}, marked \"{Marked}\"; {string.Join(" ", trace)}");
        }
        await Elsewhere("the person", () => Scroll.ChangeView(null, 100, null, true), () => 100);
        await Elsewhere("the person, just as the app changes it,", () =>
        {
            Scroll.ChangeView(null, 100, null, true);
            Scroll.UpdateLayout();
            rows = 61;
            Draw();
        }, () => 100);
        await Elsewhere("the person, and the app changes as it lands,", () =>
        {
            EventHandler<ScrollViewerViewChangedEventArgs>? once = null;
            once = (_, _) =>
            {
                if (!Near(Scroll.VerticalOffset, 100)) return;
                Scroll.ViewChanged -= once;
                rows = 61;
                Draw();
            };
            Scroll.ViewChanged += once;
            Scroll.ChangeView(null, 100, null, true);
        }, () => 100);
        await Elsewhere("a screen reader", () => ((IScrollProvider)new ScrollViewerAutomationPeer(Scroll)).SetScrollPercent(-1, 90), () => Scroll.ScrollableHeight * 0.9);
    }

    private async Task Still()
    {
        await ScreenFades.Animate(false);
        Fresh(60);
        answer = Drop;
        await Settle(300);
        show = "order-45";
        var clock = Stopwatch.StartNew();
        Draw();
        var stops = new HashSet<double>();
        while (Shown == 0 && clock.ElapsedMilliseconds < 3000)
        {
            stops.Add(Math.Round(Scroll.VerticalOffset));
            await Task.Delay(1);
        }
        await Settle(100);
        Say("With Windows' animations off the page is there at once", InTheMiddle(Row("order-45")) && Marked == "order-45" && stops.Count <= 2, $"{clock.ElapsedMilliseconds} ms, seen at {string.Join(", ", stops)}");
        var fades = false;
        while (Marked.Length > 0 && clock.ElapsedMilliseconds < 6000)
        {
            fades |= Part<bool>("fading");
            await Task.Delay(1);
        }
        Say("And its mark goes without a fade", Marked.Length == 0 && !fades, $"marked \"{Marked}\", faded {fades}");
    }

    private static IEnumerable<FrameworkElement> All(DependencyObject from)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is FrameworkElement e) yield return e;
            foreach (var deeper in All(child)) yield return deeper;
        }
    }

    private static T? Find<T>(DependencyObject from) where T : DependencyObject => All(from).OfType<T>().FirstOrDefault();
}

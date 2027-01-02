// One page of an app's own screen fading in over another (Screen.Page's fadesIn). --fades FILE --cases FILE replays core's
// fades cases on real OuroScreen controls, writes what each step drew and leaves; --page screen-fades is the one tools/screen.ps1
// presses with a finger. The replay turns Windows' own animations setting off and on again, so run it on a machine of its own.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class ScreenFades
{
    // The cases that need a part or a prop this kit doesn't draw yet, and the issue each waits for. One that can be drawn fails
    // the replay until it is taken out of here.
    private static readonly Dictionary<string, string> Waits = new()
    {
        ["A page that shows something in it: focus goes there and skips the title"] = "show, #226",
        ["From the last question to the tabs"] = "tabs, #207",
        ["A second page during a fade fades in over both"] = "tabs, #207",
        ["A third page after going back: the one fading out stays as it is, and doesn't come up again"] = "tabs, #207",
    };

    private static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog();

    private static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
        new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };

    private static JsonObject Button(string id, string label) => Node(id, "Screen.Button", new JsonObject { ["label"] = label });

    private static JsonObject Words(string id, string text) => Node(id, "Text", new JsonObject { ["text"] = text });

    private static JsonObject Page(string id, string title, bool fadesIn, params JsonNode[] children) =>
        Node(id, "Screen.Page", new JsonObject { ["title"] = title, ["fadesIn"] = fadesIn, ["fill"] = id == "join" ? "#6b3f1d" : "#1d4f6b" }, children);

    /// <summary>Two pages that fade into one another. Both have a button with the id go, in the same place.</summary>
    public static OuroScreen Sample()
    {
        var pressed = "nothing";
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        JsonObject Join(bool fadesIn) => Page("join", "Welcome aboard", fadesIn,
            Button("go", "Start"), Button("later", "Start in a moment"), Button("peek", "Look ahead and come back"), Words("said", $"Pressed: {pressed}"));
        JsonObject Ask() => Page("ask", "One last question", true,
            Button("go", "Yes, remind me"), Button("back", "Back"), Words("said", $"Pressed: {pressed}"));
        screen.OnEvent = async e =>
        {
            var on = screen.Tree!["id"]!.GetValue<string>();
            pressed = $"{on} {e.Id}";
            if (e.Id == "later")
            {
                _ = Later();
                return;
            }
            if (e.Id == "peek")
            {
                _ = Peek();
                return;
            }
            await Task.Yield();
            screen.Show(Catalog, e.Id == "back" ? Join(true) : Ask());
        };
        async Task Later()
        {
            await Task.Delay(1500);
            screen.Show(Catalog, Ask());
        }
        // Back before the other page is all there, so this one is the same page.
        async Task Peek()
        {
            await Task.Delay(1500);
            screen.Show(Catalog, Ask());
            await Task.Delay(100);
            screen.Show(Catalog, Join(true));
        }
        screen.Show(Catalog, Join(false));
        return screen;
    }

    /// <summary>Replays the cases in a window of its own.</summary>
    public static Window Start(string path, string casesPath)
    {
        var window = new Window { Title = "Ouro Shop: fades", Content = new Grid() };
        window.Activated += Once;
        return window;

        async void Once(object sender, WindowActivatedEventArgs e)
        {
            window.Activated -= Once;
            var results = new List<object>();
            var failed = new List<string>();
            try { await Replay(window, casesPath, results, failed); }
            catch (Exception error) { failed.Add($"The replay stopped: {error}"); }
            finally { SetAnimations(true); }
            File.WriteAllText(path, JsonSerializer.Serialize(new { failed, results }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        }
    }

    private static async Task Replay(Window window, string casesPath, List<object> results, List<string> failed)
    {
        var place = (Grid)window.Content;
        var cases = JsonNode.Parse(File.ReadAllText(casesPath), documentOptions: new JsonDocumentOptions { MaxDepth = 2048 })!;
        if (!await Animate(true)) failed.Add("Windows' animations didn't turn on.");
        var drawn = new HashSet<string>();
        foreach (var c in cases["fades"]!.AsArray())
        {
            var why = c!["why"]!.GetValue<string>();
            var steps = c["steps"]!.AsArray();
            var missing = steps.Select(s => s!["do"]!["screen"]?.GetValue<string>()).OfType<string>().Distinct()
                .SelectMany(s => OuroScreenRules.TreeProblems(Catalog, cases["screens"]![s]).Select(p => $"{s}: {p}")).ToArray();
            if (Waits.TryGetValue(why, out var wait))
            {
                if (missing.Length == 0) failed.Add($"{why}: this kit can draw it now. Fix: take it out of ScreenFades.Waits.");
                results.Add(new { why, waits = wait });
                continue;
            }
            if (missing.Length > 0)
            {
                failed.Add($"{why}: {string.Join("; ", missing)}");
                continue;
            }
            drawn.Add(why);
            await Animate(true);
            var screen = await Fresh(place);
            var seen = new List<object>();
            foreach (var step in steps)
            {
                var act = step!["do"]!;
                var before = Focused(place);
                if (act["screen"] is { } name) screen.Show(Catalog, cases["screens"]![name.GetValue<string>()]);
                if (act["reducedMotion"] is { } on && !await Animate(!on.GetValue<bool>())) failed.Add($"{why}: Windows' animations setting didn't change.");
                if (act["type"] is { } type)
                {
                    await Until(() => Box(screen, type["id"]!.GetValue<string>()) is { IsLoaded: true });
                    var box = Box(screen, type["id"]!.GetValue<string>())!;
                    box.Focus(FocusState.Programmatic);
                    box.Text = type["text"]!.GetValue<string>();
                }
                if (act["ends"] is not null) await Until(() => Drawn(screen).Length == 1);
                var wants = step["focus"]?.GetValue<string>();
                await Until(() => screen.IsLoaded && Drawn(screen).All(p => p.IsLoaded));
                if (wants is not null) await Until(() => Focused(place) != before);
                else await Frames(2);
                var focus = Focused(place);
                var pages = Drawn(screen).Select(Id).ToArray();
                var (readPages, readControls) = Read(screen);
                var touched = Touched(screen, place);
                seen.Add(new { did = act.ToJsonString(), pages, readPages, readControls, touched, focus });
                void Check(bool right, string what)
                {
                    if (!right) failed.Add($"{why}: {act.ToJsonString()}: {what}");
                }
                Check(pages.SequenceEqual(Strings(step["pages"])), $"drew {string.Join(", ", pages)}");
                Check(readPages.SequenceEqual(new[] { step["current"]!.GetValue<string>() }), $"a screen reader finds {string.Join(", ", readPages)}");
                Check(readControls.SequenceEqual(Strings(step["uses"])), $"a screen reader can use {string.Join(", ", readControls)}");
                Check(touched.SequenceEqual(Strings(step["uses"])), $"a finger can use {string.Join(", ", touched)}");
                // Core names the page for its title too; with no bar it is the page itself.
                var titled = wants == screen.Tree!["id"]!.GetValue<string>() && screen.Tree["props"]!["hideTitle"]?.GetValue<bool>() != true;
                if (step.AsObject().ContainsKey("focus"))
                    Check(focus == (wants is null ? before : $"screen.{wants}{(titled ? ".title" : "")}"), $"focus went from {before} to {focus}");
                foreach (var (id, text) in step["typed"]?.AsObject() ?? [])
                    Check(Box(screen, id)?.Text == text!.GetValue<string>(), $"{id} holds \"{Box(screen, id)?.Text}\"");
                // Somebody was using the first page.
                if (seen.Count == 1) Buttons(screen).First().Focus(FocusState.Programmatic);
            }
            results.Add(new { why, seen });
        }
        foreach (var gone in Waits.Keys.Except(cases["fades"]!.AsArray().Select(c => c!["why"]!.GetValue<string>()))) failed.Add($"{gone}: core has no such case. Fix: take it out of ScreenFades.Waits.");
        if (drawn.Count == 0) failed.Add("No case was replayed.");
        await Animate(true);
        results.Add(await TheFadeItself(place, failed));
        results.Add(await EndsWithTheSetting(place, failed));
        results.Add(await ComesBack(place, failed));
        results.Add(await OldPageIsGone(place, failed));
        results.Add(await NoBar(place, failed));
    }

    // The new page goes from clear to full over a full old one, in core's 300 ms.
    private static async Task<object> TheFadeItself(Grid place, List<string> failed)
    {
        var screen = await Fresh(place);
        screen.Show(Catalog, Page("join", "Welcome aboard", false, Button("go", "Start")));
        await Until(() => screen.IsLoaded);
        var frames = new List<double[]>();
        var clock = new Stopwatch();
        void Frame(object? sender, object e)
        {
            var now = Drawn(screen).Select(p => ((FrameworkElement)VisualTreeHelper.GetParent(p)).Opacity).ToArray();
            if (now.Length == 2 && now[1] > 0 && !clock.IsRunning) clock.Start();
            if (now.Length == 1) clock.Stop();
            frames.Add(now);
        }
        screen.Show(Catalog, Page("ask", "One last question", true, Button("yes", "Yes")));
        CompositionTarget.Rendering += Frame;
        await Until(() => Drawn(screen).Length == 1);
        await Frames(2);
        CompositionTarget.Rendering -= Frame;
        var during = frames.Where(f => f.Length == 2).ToArray();
        if (!during.All(f => f[0] == 1)) failed.Add("The fade: the page behind didn't stay full.");
        if (during.Count(f => f[1] is > 0 and < 1) < 2) failed.Add("The fade: the new page was never between clear and full.");
        if (!during.Zip(during.Skip(1)).All(p => p.Second[1] >= p.First[1])) failed.Add("The fade: the new page didn't only go up.");
        // Hosted machines draw few frames a second, so only far too short or long is wrong.
        if (clock.ElapsedMilliseconds is < 150 or > 1000) failed.Add($"The fade: it took {clock.ElapsedMilliseconds} ms.");
        return new { why = "The fade itself", ms = clock.ElapsedMilliseconds, newPage = during.Select(f => Math.Round(f[1], 3)) };
    }

    // Windows' setting turned off partway ends the fade there: the new page is never drawn nearly full, and it is over sooner than 300 ms after
    // it was asked for, which no fade that runs its time can be. A hosted machine can stall through a whole fade, so it has a few tries.
    private static async Task<object> EndsWithTheSetting(Grid place, List<string> failed)
    {
        var tries = new List<object>();
        var caught = false;
        for (var i = 0; i < 5 && !caught; i++)
        {
            await Animate(true);
            var screen = await Fresh(place);
            screen.Show(Catalog, Page("join", "Welcome aboard", false, Button("go", "Start")));
            await Until(() => Buttons(screen).Any());
            var last = 0.0;
            void Frame(object? sender, object e)
            {
                if (Drawn(screen) is { Length: 2 } two) last = ((FrameworkElement)VisualTreeHelper.GetParent(two[1])).Opacity;
            }
            CompositionTarget.Rendering += Frame;
            var took = Stopwatch.StartNew();
            screen.Show(Catalog, Page("ask", "One last question", true, Button("yes", "Yes")));
            await Until(() => last > 0);
            var turnedOffAt = last;
            var setting = Task.Run(() => SetAnimations(false));
            await Until(() => Drawn(screen).Length == 1);
            took.Stop();
            CompositionTarget.Rendering -= Frame;
            await setting;
            caught = turnedOffAt > 0 && last < 0.95 && took.ElapsedMilliseconds < 300;
            tries.Add(new { turnedOffAt = Math.Round(turnedOffAt, 3), lastOpacity = Math.Round(last, 3), endedAfter = took.ElapsedMilliseconds });
        }
        await Animate(true);
        if (!caught) failed.Add("Animations turned off during a fade: no fade ended early.");
        return new { why = "Windows' animations turned off partway", tries };
    }

    // A page that comes back before it has gone is the same one, where the person had scrolled it. Once gone it starts afresh.
    private static async Task<object> ComesBack(Grid place, List<string> failed)
    {
        var screen = await Fresh(place);
        JsonObject Join(bool fadesIn) => Page("join", "Welcome aboard", fadesIn, [Button("go", "Start"), .. Enumerable.Range(1, 60).Select(i => Words($"row-{i}", $"Row {i}"))]);
        var ask = Page("ask", "One last question", true, Button("yes", "Yes"));
        screen.Show(Catalog, Join(false));
        await Until(() => screen.IsLoaded);
        await Frames(2);
        var first = Drawn(screen)[0];
        var scroll = All<ScrollViewer>(first).First(s => s.ScrollableHeight > 200);
        scroll.ChangeView(null, 200, null, true);
        await Until(() => scroll.VerticalOffset > 199);
        screen.Show(Catalog, ask);
        await Frames(3);
        var twoDuring = Drawn(screen).Length == 2;
        screen.Show(Catalog, Join(true));
        var same = ReferenceEquals(Drawn(screen)[0], first) && Math.Abs(scroll.VerticalOffset - 200) < 1;
        await Until(() => Drawn(screen).Length == 1);
        var kept = ReferenceEquals(Drawn(screen)[0], first) && Math.Abs(scroll.VerticalOffset - 200) < 1;
        screen.Show(Catalog, ask);
        await Until(() => Drawn(screen).Length == 1);
        screen.Show(Catalog, Join(true));
        var afresh = !ReferenceEquals(Drawn(screen)[^1], first);
        if (!twoDuring || !same || !kept) failed.Add($"A page that came back during a fade didn't stay as it was (two pages drawn: {twoDuring}, at once: {same}, after: {kept}, scrolled to {scroll.VerticalOffset}).");
        if (!afresh) failed.Add("A page that had gone didn't start afresh.");
        return new { why = "A page that comes back keeps its scroll place", twoDuring, same, kept, afresh };
    }

    // Both pages have a button with the id go. The old one does nothing, and Tab never lands on it.
    private static async Task<object> OldPageIsGone(Grid place, List<string> failed)
    {
        var screen = await Fresh(place);
        var got = new List<string>();
        screen.OnEvent = e => { got.Add($"{screen.Tree!["id"]} {e.Id}"); return Task.CompletedTask; };
        screen.Show(Catalog, Page("join", "Welcome aboard", false, Button("go", "Start"), Button("other", "Other")));
        await Until(() => Buttons(screen).Count() == 2);
        var old = Buttons(screen).First();
        old.Focus(FocusState.Programmatic);
        screen.Show(Catalog, Page("ask", "One last question", true, Button("go", "Yes"), Button("no", "No")));
        await Until(() => Focused(place) == "screen.ask.title" && Buttons(screen).Count() == 4);
        Press(old);
        var oldPressed = got.Count;
        // Past the page's last stop and back past its first, where Tab comes round again.
        var stops = await TabThrough(screen, place);
        old.Focus(FocusState.Programmatic);
        var stolen = ReferenceEquals(FocusManager.GetFocusedElement(place.XamlRoot), old);
        var during = Drawn(screen).Length == 2;
        Press(Buttons(screen).Last(b => Id(b) == "go"));
        await Until(() => Drawn(screen).Length == 1);
        if (!during) failed.Add("The old page: the fade was over before every check.");
        if (oldPressed > 0) failed.Add("The old page: its button reached the app.");
        if (!got.SequenceEqual(new[] { "ask go" })) failed.Add($"The new page during a fade: the app got {string.Join(", ", got)}.");
        if (stolen || stops.Any(s => s.EndsWith("old page", StringComparison.Ordinal))) failed.Add($"The old page took focus: {string.Join(", ", stops)}{(stolen ? ", and when asked to" : "")}.");
        if (stops.Skip(1).Any(s => s == "screen.ask.title")) failed.Add($"Tab stopped on the title: {string.Join(", ", stops)}.");
        // A page with only words leaves Tab nowhere to go but round.
        screen = await Fresh(place);
        screen.Show(Catalog, Page("join", "Welcome aboard", false, Button("go", "Start"), Button("other", "Other")));
        await Until(() => Buttons(screen).Count() == 2);
        Buttons(screen).First().Focus(FocusState.Programmatic);
        screen.Show(Catalog, Page("ask", "All done", true, Words("words", "Nothing to press here.")));
        await Until(() => Focused(place) == "screen.ask.title");
        var onlyWords = await TabThrough(screen, place);
        if (Drawn(screen).Length != 2) failed.Add("A page with only words: the fade was over before every check.");
        if (onlyWords.Any(s => s.EndsWith("old page", StringComparison.Ordinal))) failed.Add($"The old page took focus from a page with only words: {string.Join(", ", onlyWords)}.");
        // Back before it has gone, the first page has its stops again.
        screen.Show(Catalog, Page("join", "Welcome aboard", true, Button("go", "Start"), Button("other", "Other")));
        await Until(() => Drawn(screen).Length == 1);
        var back = Buttons(screen).Select(b => $"{Id(b)} {b.Focus(FocusState.Programmatic)}").ToArray();
        if (!back.SequenceEqual(new[] { "go True", "other True" })) failed.Add($"A page that came back can't be used by key: {string.Join(", ", back)}.");
        return new { why = "The page before acts as if it has gone", got, stops, stolen, during, onlyWords, back };
    }

    // A page with no bar takes the focus itself, or its heading does. Tab goes on to its first button from there, and never comes back to either.
    private static async Task<object> NoBar(Grid place, List<string> failed)
    {
        static JsonObject Bare() => new() { ["title"] = "One last question", ["hideTitle"] = true, ["fadesIn"] = true, ["footer"] = new JsonArray("later") };
        var seen = new List<object>();
        foreach (var (takes, held) in new[] { ("screen.ask", Array.Empty<JsonNode>()), ("screen.own", [Node("own", "Heading", new JsonObject { ["text"] = "One last thing", ["level"] = 1 })]) })
        {
            var screen = await Fresh(place);
            screen.Show(Catalog, Page("join", "Welcome aboard", false, Button("go", "Start")));
            await Until(() => Buttons(screen).Any());
            Buttons(screen).First().Focus(FocusState.Programmatic);
            screen.Show(Catalog, Node("ask", "Screen.Page", Bare(), [.. held, Button("yes", "Yes"), Button("later", "Not now")]));
            await Until(() => Focused(place) == takes && Buttons(screen).Count() == 3);
            var first = Focused(place);
            var stops = await TabThrough(screen, place);
            if (first != takes || stops[0] != "screen.yes" || stops.Contains(takes)) failed.Add($"A page with no bar: focus went to {first}, and Tab from there to {string.Join(", ", stops)}.");
            seen.Add(new { takes, first, stops });
        }
        // A long page whose only button is in its footer: the heading is no reason to leave out the stop that scrolls by key.
        var tall = await Fresh(place);
        tall.Show(Catalog, Page("join", "Welcome aboard", false, Button("go", "Start")));
        await Until(() => Buttons(tall).Any());
        tall.Show(Catalog, Node("ask", "Screen.Page", Bare(), [Node("own", "Heading", new JsonObject { ["text"] = "One last thing", ["level"] = 1 }), .. Enumerable.Range(1, 60).Select(i => Words($"row-{i}", $"Row {i}")), Button("later", "Not now")]));
        await Until(() => Focused(place) == "screen.own" && Drawn(tall).Length == 1);
        await Frames(3);
        var on = Focused(place);
        var scrolls = await TabThrough(tall, place);
        if (on != "screen.own" || !scrolls.Contains("screen.ask.viewport") || !scrolls.Contains("screen.later") || scrolls.Contains("screen.own"))
            failed.Add($"A long page with no bar: focus went to {on}, and Tab from there to {string.Join(", ", scrolls)}.");
        seen.Add(new { takes = "screen.own", first = on, stops = scrolls });
        return new { why = "A page with no bar is no Tab stop", seen };
    }

    // Where Tab lands three times on, then Shift+Tab three times back.
    private static async Task<List<string>> TabThrough(OuroScreen screen, Grid place)
    {
        var stops = new List<string>();
        foreach (var way in new[] { FocusNavigationDirection.Next, FocusNavigationDirection.Next, FocusNavigationDirection.Next, FocusNavigationDirection.Previous, FocusNavigationDirection.Previous, FocusNavigationDirection.Previous })
        {
            var left = FocusManager.GetFocusedElement(place.XamlRoot);
            FocusManager.TryMoveFocus(way, new FindNextElementOptions { SearchRoot = place });
            var at = FocusManager.GetFocusedElement(place.XamlRoot) as DependencyObject;
            stops.Add($"{Focused(place)}{(at is not null && IsIn(at, Drawn(screen)[0]) && Drawn(screen).Length == 2 ? " on the old page" : "")}");
            // A title, or a page with no bar, stops being a stop in an event that comes some time after the focus has left it.
            if (left is UserControl once && !ReferenceEquals(once, at)) await Until(() => !once.IsTabStop);
        }
        return stops;
    }

    internal static void Press(ButtonBase b) => ((IInvokeProvider)FrameworkElementAutomationPeer.CreatePeerForElement(b).GetPattern(PatternInterface.Invoke)).Invoke();

    internal static async Task<OuroScreen> Fresh(Grid place)
    {
        place.Children.Clear();
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        place.Children.Add(screen);
        await Until(() => screen.IsLoaded);
        return screen;
    }

    private static string[] Strings(JsonNode? list) => list!.AsArray().Select(s => s!.GetValue<string>()).ToArray();

    private static string Id(FrameworkElement e) => AutomationProperties.GetAutomationId(e) is var id && id.StartsWith("screen.", StringComparison.Ordinal) ? id["screen.".Length..] : id;

    private static OuroPage[] Drawn(OuroScreen screen) => All<OuroPage>(screen).ToArray();

    // The app's own buttons, and not a page's refresh.
    internal static IEnumerable<OuroButton> Buttons(OuroScreen screen) => All<OuroButton>(screen).Where(b => b.Visibility == Visibility.Visible && !Id(b).EndsWith(".refresh", StringComparison.Ordinal));

    /// <summary>The box a person types in, in the newest page's field with this id.</summary>
    internal static TextBox? Box(OuroScreen screen, string id) => All<TextBox>(screen).LastOrDefault(b => b.Visibility == Visibility.Visible && Id(b) == id);

    // What a person can press or type in, in the order it is drawn.
    private static IEnumerable<Control> Controls(OuroScreen screen)
    {
        var buttons = Buttons(screen).ToHashSet();
        return All<Control>(screen).Where(c => c is OuroButton b ? buttons.Contains(b) : c is TextBox { Visibility: Visibility.Visible });
    }

    internal static string Focused(Grid place) => FocusManager.GetFocusedElement(place.XamlRoot) is FrameworkElement e ? AutomationProperties.GetAutomationId(e) : "";

    // What UI Automation is told: the pages, and the buttons and fields under the screen's own peer.
    private static (string[] Pages, string[] Controls) Read(OuroScreen screen)
    {
        var pages = new List<string>();
        var controls = new List<string>();
        void Walk(AutomationPeer peer)
        {
            if (peer is FrameworkElementAutomationPeer { Owner: OuroPage page }) pages.Add(Id(page));
            if (peer is FrameworkElementAutomationPeer { Owner: OuroButton button } && !Id(button).EndsWith(".refresh", StringComparison.Ordinal)) controls.Add(Id(button));
            if (peer is FrameworkElementAutomationPeer { Owner: TextBox box }) controls.Add(Id(box));
            foreach (var child in peer.GetChildren() ?? []) Walk(child);
        }
        Walk(FrameworkElementAutomationPeer.CreatePeerForElement(screen));
        return ([.. pages], [.. controls]);
    }

    // The buttons and fields a finger in their middle would reach, on any page that is drawn.
    private static string[] Touched(OuroScreen screen, Grid place) => Controls(screen).Where(b =>
    {
        var middle = b.TransformToVisual(null).TransformPoint(new global::Windows.Foundation.Point(b.ActualWidth / 2, b.ActualHeight / 2));
        return VisualTreeHelper.FindElementsInHostCoordinates(middle, place).Any(e => ReferenceEquals(e, b));
    }).Select(Id).ToArray();

    private static bool IsIn(DependencyObject e, DependencyObject outer)
    {
        for (var p = e; p is not null; p = VisualTreeHelper.GetParent(p))
            if (ReferenceEquals(p, outer)) return true;
        return false;
    }

    internal static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    internal static async Task Until(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < 5000) await Task.Delay(1);
    }

    internal static async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var next = new TaskCompletionSource();
            void Frame(object? sender, object e) => next.TrySetResult();
            CompositionTarget.Rendering += Frame;
            await next.Task;
            CompositionTarget.Rendering -= Frame;
        }
    }

    private static async Task<bool> Animate(bool on)
    {
        if (OuroUI.AnimationsEnabled == on) return true;
        await Task.Run(() => SetAnimations(on));
        await Until(() => OuroUI.AnimationsEnabled == on);
        // The kit hears of it in an event of its own.
        await Frames(3);
        return OuroUI.AnimationsEnabled == on;
    }

    // SPI_SETCLIENTAREAANIMATION, saved and told to every window: what Settings, Accessibility, Visual effects does.
    private static void SetAnimations(bool on) => SystemParametersInfo(0x1043, 0, on ? 1 : 0, 3);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, nint value, uint flags);
}

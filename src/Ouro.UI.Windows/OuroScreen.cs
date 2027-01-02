// An app's own screen, drawn from Ouro's composed tree with Ouro HX: core's screen parts, a preview (decision
// 2026-12-29-screen-components.md). The app's own code sends the tree; OuroScreen draws it once it passes core's check
// (OuroScreenRules.TreeProblems), and keeps the last good one when it doesn't. A person's press, by pointer, touch, keyboard or
// screen reader, becomes one event, checked against the newest tree when its turn comes, after the app has answered the
// one before (OuroScreenTurns); only one that counts reaches the app.
//
// It has its own map of parts and shares none with OuroComposedSurface: a card never draws Screen.Button, and a screen
// never draws an agent's ActionButton. Controls are kept by node id, so a part that moves keeps its focus and state.
//
// A root with fadesIn fades in over the one before (OuroScreenPages). Each root on the screen is a layer with controls of its
// own, so one that goes keeps what it holds until it has gone, and two can use the same id. Only the newest can be used.
//
// A text field shows what a person types at once and keeps it whatever tree comes (OuroScreenTyping). The app hears of it after
// a pause, when the field leaves, and before anything else they do.
using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Hx.Tokens;

namespace Ouro.UI.Windows;

/// <summary>
/// What the control for one of the app's own parts (an <c>App.</c> name) is given: its node as the app sent it, its
/// children drawn, and a way to say what a person did. When a new tree keeps the node's id, the same control stays and
/// <see cref="Changed"/> says its node or children changed.
/// </summary>
public sealed class OuroScreenPartContext
{
    private readonly Action<OuroScreenEvent> act;

    internal OuroScreenPartContext(Action<OuroScreenEvent> act, string id, JsonObject node, IReadOnlyList<FrameworkElement> children)
    {
        this.act = act;
        Id = id;
        Node = node;
        Children = children;
    }

    /// <summary>The node's id.</summary>
    public string Id { get; }

    /// <summary>The node, a copy of what the app sent.</summary>
    public JsonObject Node { get; private set; }

    /// <summary>
    /// Its children, drawn, in order. Put them in a <see cref="Panel"/> of the part's own; when a new tree moves one
    /// elsewhere, the screen takes it from there.
    /// </summary>
    public IReadOnlyList<FrameworkElement> Children { get; private set; }

    /// <summary>A new tree kept the node, and its props or children may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Says what a person did: one of the part's events, with its value. It reaches the app only if it counts when its
    /// turn comes (<see cref="OuroScreenRules.EventProblems"/>). A screen reader's action sends the same event as a finger.
    /// </summary>
    public void Send(string name, JsonObject? value = null, OuroPressOrigin? origin = null) => act(new OuroScreenEvent(Id, name, value, origin));

    internal void Set(JsonObject node, IReadOnlyList<FrameworkElement> children)
    {
        Node = node;
        Children = children;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// An app's own screen, drawn from Ouro's composed tree with Ouro HX (core's screen parts, a preview): HX's components
/// that only show things, Ouro's <c>Screen.</c> parts, and the app's own <c>App.</c> parts, made by <see cref="Parts"/>.
/// What a person does reaches <see cref="OnEvent"/> one event at a time, and only when it counts.
/// </summary>
/// <example>
/// <code>
/// var screen = new OuroScreen
/// {
///     OnEvent = async e => { if (e.Id == "send") screen.Show(catalog, await SendAsync()); },
/// };
/// screen.Parts["App.Wheel"] = part => new Wheel(part);
/// var problems = screen.Show(OuroScreenRules.Catalog(parts), tree);   // empty, or why the last good tree stays
/// </code>
/// </example>
public sealed partial class OuroScreen : UserControl
{
    private readonly Grid root = new();
    private readonly OuroScreenTurns turns = new();
    // From the back to the front; more than one only during a fade.
    private readonly List<Layer> layers = [];
    private Layer? current;
    // How many times another page has taken the place of the one before.
    private int turnsOver;
    private OuroScreenPages? showing;
    // Something in the newest tree covers its pages.
    private bool covered;
    private bool fading;
    private long? fadeBegan;
    // The newest root's controls: current's.
    private Dictionary<string, Drawn> drawn = new(StringComparer.Ordinal);
    private readonly Dictionary<FrameworkElement, Panel> holder = [];
    // The newest tree's text fields, and the ones of the tree before while it is drawn.
    private Dictionary<string, Typing> typing = new(StringComparer.Ordinal);
    private Dictionary<string, Typing> typedBefore = new(StringComparer.Ordinal);
    // Fields that left with words the app hasn't heard yet.
    private readonly Dictionary<string, Typing> leaving = new(StringComparer.Ordinal);
    private XamlRoot? watched;

    // A pause in the typing, in milliseconds, after which the app hears of it.
    private const int Pause = 400;

    // What a person is typing in one field, and the control that shows it: during a fade both pages can have one.
    private sealed class Typing(string id, DispatcherQueueTimer pause)
    {
        public OuroScreenTyping Words { get; } = new(id);
        public DispatcherQueueTimer Pause { get; } = pause;
        public OuroTextField? Box { get; set; }
        // The screen is putting words in the box, so nobody typed them.
        public bool Filling { get; set; }
    }

    // One root on the screen.
    private sealed class Layer
    {
        public Grid Frame { get; } = new();
        public string Id { get; set; } = "";
        public Dictionary<string, Drawn> Drawn { get; set; } = new(StringComparer.Ordinal);
        // Where the fade takes it from, and to.
        public double From { get; set; } = 1;
        public double To { get; set; } = 1;
        // The Tab stops taken from it while another page has its place.
        public List<UIElement> Stops { get; } = [];
    }

    // One control the screen drew, by the id of its node.
    private sealed class Drawn(string component, FrameworkElement element)
    {
        public string Component { get; } = component;
        public FrameworkElement Element { get; } = element;
        // What decides whether a kept node's control can stay: a part that only shows things is drawn again when it changes.
        public string Shape { get; init; } = "";
        public Panel? Holds { get; init; }
        public OuroScreenPartContext? Context { get; init; }
        public Action? Paint { get; init; }
        public Typing? Typing { get; set; }
        // It holds no other node, so it is a row or a part of one, which a page can keep in place.
        public bool Leaf { get; set; }
        // Gives it back the alignment it had before a page's footer or a centred group set its own.
        public Action? Realign { get; set; }
    }

    public OuroScreen()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        Content = root;
        turns.Changed += Report;
        OuroUI.Follow(this, Repaint);
        Loaded += (_, _) => Watch(XamlRoot);
        Unloaded += (_, _) =>
        {
            EndFade();
            Watch(null);
            foreach (var t in typing.Values) if (t.Words.Unsent) _ = Tell(t);
            Answer(turns.Run());
        };
    }

    /// <summary>
    /// The control for each of the app's own parts, by its <c>App.</c> name. A tree with an <c>App.</c> part that has no
    /// control here isn't drawn.
    /// </summary>
    public IDictionary<string, Func<OuroScreenPartContext, FrameworkElement>> Parts { get; } = new Dictionary<string, Func<OuroScreenPartContext, FrameworkElement>>(StringComparer.Ordinal);

    /// <summary>
    /// What a person did, once it counts: checked against the newest tree when its turn comes. The next event waits until
    /// this task ends, so answer with the tree it leads to (<see cref="Show"/>) before it does: a reply that starts a send
    /// disables or removes its button, so a second tap is refused. If it throws, the presses waiting behind it are dropped, what
    /// was typed still comes, and the app gets the error.
    /// </summary>
    public Func<OuroScreenEvent, Task>? OnEvent
    {
        get => turns.Answer;
        set => turns.Answer = value;
    }

    /// <summary>
    /// Tells the app what a person has typed and it hasn't answered yet, and waits until it has had its turn. The screen does this
    /// before each event, when the field or the screen leaves, and when the window is minimised. Call it before what the
    /// screen can't see, such as the app's own Back or a link, or closing the window. Don't wait for it inside
    /// <see cref="OnEvent"/>, where it would wait for itself.
    /// </summary>
    public Task SendTyped()
    {
        var told = Owed();
        return Task.WhenAll(told, turns.Run());
    }

    /// <summary>The catalog the tree drawn now passed with, or null before the first.</summary>
    public OuroScreenCatalog? Catalog => turns.Catalog;

    /// <summary>A copy of the tree drawn now, just as the app sent it, or null before the first.</summary>
    public JsonObject? Tree => turns.Tree?.DeepClone() as JsonObject;

    /// <summary>Why the last tree wasn't drawn; empty when it was.</summary>
    public IReadOnlyList<OuroTreeProblem> Problems { get; private set; } = [];

    /// <summary>
    /// Draws a tree that passes core's check against the catalog (<see cref="OuroScreenRules.TreeProblems"/>) and has a control
    /// for each of its <c>App.</c> parts. A tree with problems isn't drawn: the last good one stays. Returns the problems,
    /// empty when it drew. A part whose id is still there keeps its control, its focus and its place.
    /// </summary>
    public IReadOnlyList<OuroTreeProblem> Show(OuroScreenCatalog catalog, JsonNode? tree)
    {
        var problems = OuroScreenRules.TreeProblems(catalog, tree).ToList();
        if (problems.Count == 0) Unmade(tree!, "", problems);
        Problems = problems;
        if (problems.Count == 0)
        {
            // What was typed in a field that leaves goes with the tree it was typed in.
            var fields = new HashSet<string>(StringComparer.Ordinal);
            Fields(tree!, fields);
            var left = typing.Where(t => !fields.Contains(t.Key)).Select(t => t.Value).ToList();
            foreach (var t in left)
            {
                t.Pause.Stop();
                if (t.Words.Unsent) _ = Tell(t);
                // A page that comes back mid-fade fills its box again.
                t.Box = null;
                leaving[t.Words.Id] = t;
            }
            // One that comes back before the app has heard it still has its words and their number.
            foreach (var id in leaving.Keys.Where(id => !turns.Waits(id)).ToList()) leaving.Remove(id);
            turns.Catalog = catalog;
            turns.Tree = (JsonObject)tree!.DeepClone();
            Render(turns.Tree);
            // In a turn of its own, so the app isn't called from inside its own call.
            if (left.Count > 0) DispatcherQueue.TryEnqueue(() => Answer(turns.Run()));
        }
        Report();
        return problems;
    }

    // A press that began on a page does nothing once another has taken its place, even where that one has a part with the same id.
    private void Act(Layer on, OuroScreenEvent e)
    {
        _ = Owed();
        Answer(turns.Act(e, Still(on)));
    }

    private Task<bool> ActAndWait(Layer on, OuroScreenEvent e)
    {
        _ = Owed();
        return turns.ActAndWait(e, Still(on));
    }

    // Puts what was typed and not yet answered in line, ahead of what comes next.
    private Task Owed() => Task.WhenAll(typing.Values.Where(t => t.Words.Owed).Select(Tell).ToArray());

    private Task Tell(Typing t)
    {
        t.Pause.Stop();
        var again = !t.Words.Unsent;
        return turns.Add(t.Words.Change(), again);
    }

    private static void Fields(JsonNode node, HashSet<string> ids)
    {
        if (node["component"]!.GetValue<string>() is "Screen.TextField" or "Screen.OtpField") ids.Add(node["id"]!.GetValue<string>());
        foreach (var child in node["children"]!.AsArray()) Fields(child!, ids);
    }

    // A minimised window may never come back, so the app hears first.
    private void Watch(XamlRoot? now)
    {
        if (watched is not null) watched.Changed -= Seen;
        watched = now;
        if (now is not null) now.Changed += Seen;
    }

    private void Seen(XamlRoot now, XamlRootChangedEventArgs e)
    {
        if (!now.IsHostVisible) Answer(SendTyped());
    }

    // Asked when the event's turn comes, as the app may have changed the page while it waited.
    private Func<bool> Still(Layer on)
    {
        var (here, then) = (ReferenceEquals(on, current), turnsOver);
        return () => here && then == turnsOver;
    }

    // The app's answer runs on, and anything it throws reaches the app as a Click handler's would.
    private static async void Answer(Task turn) => await turn;

    // An App. part with no control to draw it.
    private void Unmade(JsonNode node, string at, List<OuroTreeProblem> problems)
    {
        var component = node["component"]!.GetValue<string>();
        if (component.StartsWith("App.", StringComparison.Ordinal) && !Parts.ContainsKey(component))
            problems.Add(new($"{at}/component", $"{component} has no control here. Fix: add one to OuroScreen.Parts."));
        var children = node["children"]!.AsArray();
        for (var i = 0; i < children.Count; i++) Unmade(children[i]!, $"{at}/children/{i}", problems);
    }

    private void Render(JsonObject tree)
    {
        var focused = XamlRoot is { } xamlRoot && FocusManager.GetFocusedElement(xamlRoot) is Control f ? f : null;
        var before = IsLoaded ? showing : null;
        var next = OuroScreenPages.Next(before, tree, !OuroUI.AnimationsEnabled);
        var takesFocus = OuroScreenPages.TakesFocus(before, tree);
        var changes = showing?.Current != next.Current;
        // A page that comes back before it has gone is still here. One that fades in starts afresh, and any other change keeps the
        // controls of the ids it still has.
        var layer = layers.Find(l => l.Id == next.Current) ?? (takesFocus ? null : current);
        if (layer is null)
        {
            layer = new Layer();
            layer.Frame.Opacity = next.Pages.Count > 1 ? 0 : 1;
            layers.Add(layer);
            root.Children.Add(layer.Frame);
            OnlyWhileCurrent(layer);
        }
        // Focus on a page that is going stays out of this one, which may have a part with the same id.
        if (takesFocus || focused is null || !Within(focused, layer.Frame)) focused = null;
        var focusedId = focused is null ? "" : AutomationProperties.GetAutomationId(focused);
        var state = focused?.FocusState ?? FocusState.Unfocused;
        var isPage = tree["component"]!.GetValue<string>() is "Screen.Page" or "Screen.TwoPages";
        // A page, or two, fills the screen and scrolls itself. Anything else is as tall as it needs.
        layer.Frame.VerticalAlignment = isPage ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        if (!ReferenceEquals(layer, current)) turnsOver++;
        current = layer;
        layer.Id = next.Current;
        var was = layer.Drawn;
        drawn = layer.Drawn = new Dictionary<string, Drawn>(StringComparer.Ordinal);
        typedBefore = typing;
        typing = new(StringComparer.Ordinal);
        covered = OuroScreenMore.IsCovered(tree, Catalog!);
        var top = Draw(tree, was);
        if (layer.Frame.Children.Count != 1 || !ReferenceEquals(layer.Frame.Children[0], top))
        {
            Detach(top);
            layer.Frame.Children.Clear();
            layer.Frame.Children.Add(top);
        }
        showing = next;
        foreach (var l in layers) Usable(l, ReferenceEquals(l, layer));
        if (next.Pages.Count == 1) EndFade();
        else if (changes) Fade();
        ForgetHolders();
        if (changes) FrameworkElementAutomationPeer.FromElement(this)?.RaiseStructureChangedEvent(AutomationStructureChangeType.ChildrenInvalidated, null);
        var two = top as OuroTwoPages;
        // A page that was one of two, and is the whole screen now.
        if (top is OuroPage alone)
        {
            alone.KeysGoTo = null;
            if (!alone.HasRoom)
            {
                alone.HasRoom = true;
                alone.ComeBack(Rows(layer.Drawn));
            }
        }
        if (takesFocus && (two?.Main ?? top as OuroPage) is { Brings: false } titled) titled.FocusTitle(() => OwnHeading(layer, titled), () => ReferenceEquals(layer, current));
        AutomationProperties.SetName(this, isPage ? "" : FirstHeading(tree) ?? "");
        // The part that had focus has it again, wherever it is now.
        if (focusedId.StartsWith("screen.", StringComparison.Ordinal) && drawn.GetValueOrDefault(focusedId["screen.".Length..])?.Element is Control again && state != FocusState.Unfocused && two?.Shows(again) != false && !Focused(again))
        {
            var how = state == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
            if (again.IsLoaded) DispatcherQueue.TryEnqueue(() => { if (!Focused(again)) Refocus(again, how); });
            else
            {
                RoutedEventHandler? once = null;
                once = (_, _) =>
                {
                    again.Loaded -= once;
                    Refocus(again, how);
                };
                again.Loaded += once;
            }
        }
        if (IsLoaded) Repaint();
    }

    // The level 1 heading the page holds, for one with no bar.
    private static OuroHeading? OwnHeading(Layer on, OuroPage page) =>
        on.Drawn.Values.Select(d => d.Element).OfType<OuroHeading>().FirstOrDefault(h => OuroFocus.Holds(page, h));

    private static bool Focused(Control part) => part.XamlRoot is { } root
        && FocusManager.GetFocusedElement(root) is DependencyObject now && (ReferenceEquals(now, part) || Within(now, part));

    // A text field's focus is in the box inside it, and a heading is no Tab stop.
    private static void Refocus(Control part, FocusState how)
    {
        if (part is OuroTextField field) field.FocusInput(how);
        else if (part is OuroOtpField code) code.FocusInput(how);
        else if (part is OuroHeading) OuroFocus.Take(part);
        else part.Focus(how);
    }

    // The new page goes to full and each one in front of it to clear, from where they are now; any behind it stays as it is.
    private void Fade()
    {
        var at = layers.IndexOf(current!);
        for (var i = 0; i < layers.Count; i++)
        {
            layers[i].From = layers[i].Frame.Opacity;
            layers[i].To = i < at ? layers[i].From : i == at ? 1 : 0;
        }
        fadeBegan = null;
        if (fading) return;
        fading = true;
        CompositionTarget.Rendering += Step;
    }

    private void Step(object? sender, object e)
    {
        // Animations turned off during a fade end it. Windows' event for that can come after the fade is over, so each frame asks.
        if (!OuroUI.AnimationsEnabled)
        {
            EndFade();
            return;
        }
        // The clock starts with the new page's first frame, so one that is slow to lay out still fades.
        if (!current!.Frame.IsLoaded) return;
        fadeBegan ??= Stopwatch.GetTimestamp();
        var ease = OuroTokens.Ease.Out;
        var t = Stopwatch.GetElapsedTime(fadeBegan.Value).TotalMilliseconds / OuroTokens.Duration.Slow;
        var done = OuroScreenPages.Ease(t, ease.X1, ease.Y1, ease.X2, ease.Y2);
        foreach (var l in layers) l.Frame.Opacity = l.From + (l.To - l.From) * done;
        if (t >= 1) EndFade();
    }

    // Only the current page is drawn from here on. Nothing is said and the focus stays where it is.
    private void EndFade()
    {
        if (fading) CompositionTarget.Rendering -= Step;
        fading = false;
        if (current is null || showing is null) return;
        current.Frame.Opacity = 1;
        if (layers.Count == 1) return;
        foreach (var gone in layers.Where(l => !ReferenceEquals(l, current)).ToArray())
        {
            layers.Remove(gone);
            root.Children.Remove(gone.Frame);
        }
        showing = new OuroScreenPages(new[] { current.Id }, current.Id);
        ForgetHolders();
        Report();
    }

    private void ForgetHolders()
    {
        var kept = layers.SelectMany(l => l.Drawn.Values).Select(d => d.Element).ToHashSet();
        foreach (var gone in holder.Keys.Where(e => !kept.Contains(e)).ToArray()) holder.Remove(gone);
    }

    // A page that is going has no Tab stops (Usable). One it makes later gives way to the first or last of the current page.
    private void OnlyWhileCurrent(Layer layer) => layer.Frame.GettingFocus += (_, e) =>
    {
        if (ReferenceEquals(layer, current) || current is null) return;
        var to = e.Direction is FocusNavigationDirection.Previous or FocusNavigationDirection.Up or FocusNavigationDirection.Left
            ? FocusManager.FindLastFocusableElement(current.Frame) : FocusManager.FindFirstFocusableElement(current.Frame);
        if (to is null || !e.TrySetNewFocusedElement(to)) e.TryCancel();
    };

    private static void Usable(Layer layer, bool usable)
    {
        if (layer.Frame.IsHitTestVisible == usable) return;
        layer.Frame.IsHitTestVisible = usable;
        // A press that began on it ends here, so that it can't count if the page comes back before the finger lifts.
        if (!usable) LetGo(layer.Frame);
        // Tab past the last stop of a window comes in again at its first, and no GettingFocus handler can turn that away. So the page
        // has no stops until it comes back. What has the focus keeps it until the new page takes it.
        if (!usable) TakeStops(layer.Frame, layer.Stops);
        else
        {
            foreach (var stop in layer.Stops) stop.IsTabStop = true;
            layer.Stops.Clear();
        }
        foreach (var d in layer.Drawn.Values) if (d.Element is OuroPage page) page.Gone = !usable;
    }

    private static void TakeStops(DependencyObject from, List<UIElement> stops)
    {
        if (from is UIElement { IsTabStop: true } stop)
        {
            stop.IsTabStop = false;
            // A heading, a page with no bar, or what a page brought into view is one only while it has the focus.
            if (stop is not (OuroHeading or OuroPage) && !OuroFocus.IsTakenOnce(stop)) stops.Add(stop);
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++) TakeStops(VisualTreeHelper.GetChild(from, i), stops);
    }

    private static void LetGo(DependencyObject from)
    {
        if (from is UIElement e)
        {
            e.ReleasePointerCaptures();
            // A scroll that a finger or its flick began stops where it is: the page's own, and any inside it.
            e.CancelDirectManipulations();
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++) LetGo(VisualTreeHelper.GetChild(from, i));
    }

    /// <summary>Whether UI Automation finds this part of the screen: everything but a page that is going.</summary>
    internal bool Finds(DependencyObject part) => !layers.Any(l => !ReferenceEquals(l, current) && (ReferenceEquals(l.Frame, part) || Within(part, l.Frame)));

    private FrameworkElement Draw(JsonObject node, Dictionary<string, Drawn> was)
    {
        var id = node["id"]!.GetValue<string>();
        var component = node["component"]!.GetValue<string>();
        var props = node["props"]!.AsObject();
        var old = was.GetValueOrDefault(id) is { } w && w.Component == component ? w : null;
        var children = node["children"]!.AsArray().OfType<JsonObject>().ToArray();
        old?.Realign?.Invoke();
        Drawn d;
        switch (component)
        {
            case "Card":
            case "Stack":
                var row = component == "Stack" && Text(props, "direction") == "horizontal";
                var shape = $"{component}:{(row ? "row" : "column")}";
                d = old?.Shape == shape ? old : Container(component, row, shape);
                var gap = component == "Card" ? 16 : Gap(Text(props, "gap"));
                if (d.Holds is StackPanel column) column.Spacing = gap;
                else if (d.Holds is OuroWrapPanel wrap && wrap.Spacing != gap)
                {
                    wrap.Spacing = gap;
                    wrap.InvalidateMeasure();
                }
                drawn[id] = d;
                Sync(d.Holds!, children.Select(c => Draw(c, was)).ToList());
                if (component == "Card") AutomationProperties.SetName(d.Element, FirstHeading(node) ?? "");
                break;
            case "Screen.Centered":
                var middle = old?.Element as OuroCentered ?? new OuroCentered();
                d = old ?? new Drawn(component, middle);
                middle.Spacing = Gap(Text(props, "gap"));
                drawn[id] = d;
                Sync(middle, children.Select(c => Draw(c, was)).ToList());
                foreach (var held in children.Select(c => drawn[c["id"]!.GetValue<string>()]))
                {
                    var undo = middle.Centre(held.Element, words: held.Component is "Heading" or "Text");
                    held.Realign = () =>
                    {
                        undo();
                        held.Realign = null;
                    };
                }
                middle.Centred();
                break;
            case "Screen.Button":
                d = old ?? Button(id);
                drawn[id] = d;
                var button = (OuroButton)d.Element;
                button.Label = Text(props, "label");
                button.Tone = Text(props, "tone") switch { "secondary" => OuroTone.Secondary, "destructive" => OuroTone.Destructive, "success" => OuroTone.Success, "warning" => OuroTone.Warning, _ => OuroTone.Primary };
                button.Variant = Text(props, "variant") switch { "soft" => OuroVariant.Soft, "outline" => OuroVariant.Outline, "plain" => OuroVariant.Plain, _ => OuroVariant.Solid };
                button.Size = Text(props, "size") switch { "sm" => OuroSize.Small, "lg" => OuroSize.Large, _ => OuroSize.Medium };
                button.IsEnabled = !Flag(props, "disabled");
                button.IsBusy = Flag(props, "busy");
                break;
            case "Screen.TextField":
            case "Screen.OtpField":
                // The same field on the page before carries on here, and one on a page that comes back holds what it held.
                var typed = typedBefore.GetValueOrDefault(id) ?? (leaving.Remove(id, out var back) ? back : old?.Typing) ?? StartTyping(id);
                d = old ?? Field(id, component == "Screen.OtpField");
                d.Typing = typing[id] = typed;
                drawn[id] = d;
                Fill(typed, d.Element is OuroOtpField otp ? otp.Field : (OuroTextField)d.Element, props);
                break;
            case "Screen.Page":
                var page = old?.Element as OuroPage ?? new OuroPage();
                // Read before anything moves: the rows first, then what holds them.
                var places = page.HasRoom ? page.Places(Rows(was)) : null;
                d = old ?? new Drawn(component, page);
                drawn[id] = d;
                page.SetNodeId(id);
                page.Title = Text(props, "title");
                page.HideTitle = Flag(props, "hideTitle");
                page.Fill = Text(props, "fill");
                page.Refreshable = Flag(props, "refreshable");
                page.Refreshing = Flag(props, "refreshing");
                page.RefreshLabel = Text(props, "refreshLabel") is { Length: > 0 } refreshLabel ? refreshLabel : "Refresh";
                page.RefreshingLabel = Text(props, "refreshingLabel") is { Length: > 0 } refreshingLabel ? refreshingLabel : "Refreshing";
                var on = current!;
                page.OnRefresh = origin => ActAndWait(on, new OuroScreenEvent(id, "refresh", null, origin));
                page.SetLayout(Text(props, "layout"));
                var kidsById = children.ToDictionary(c => c["id"]!.GetValue<string>(), StringComparer.Ordinal);
                var footed = (props["footer"] as JsonArray ?? new JsonArray()).Select(n => n!.GetValue<string>()).ToList();
                Sync(page.ChildrenPanel, children.Where(c => !footed.Contains(c["id"]!.GetValue<string>())).Select(c => Draw(c, was)).ToList());
                var footer = footed.Select(f => Draw(kidsById[f], was)).ToList();
                foreach (var f in footed) Foot(drawn[f]);
                Sync(page.FooterPanel, footer);
                page.FooterChanged();
                page.Keep(places, kept => drawn.GetValueOrDefault(kept)?.Element);
                page.Find = named => on.Drawn.GetValueOrDefault(named)?.Element;
                page.Own = () => OwnHeading(on, page);
                page.OnMore = origin => ActAndWait(on, new OuroScreenEvent(id, "more", null, origin));
                page.OnShown = part => ActAndWait(on, new OuroScreenEvent(id, "shown", new JsonObject { ["part"] = part }));
                page.SetMore(Text(props, "more"), Text(props, "moreLabel"), Text(props, "loadingMoreLabel"), OuroScreenMore.FromTheEnd(node, Catalog!), OuroScreenMore.EndsOpen(node, Catalog!), covered);
                page.SetShow(Text(props, "show"));
                break;
            case "Screen.TwoPages":
                var two = old?.Element as OuroTwoPages ?? new OuroTwoPages();
                d = old ?? new Drawn(component, two);
                drawn[id] = d;
                var both = current!;
                two.OwnHeading = of => OwnHeading(both, of);
                two.Parts = () => Rows(both.Drawn);
                var pages = children.Select(c => (c["id"]!.GetValue<string>(), (OuroPage)Draw(c, was))).ToList();
                // One that was the whole screen until now.
                foreach (var (_, one) in pages) if (!Within(one, two)) Detach(one);
                two.Set(pages, Text(props, "main"), Text(props, "top"));
                break;
            default:
                if (component.StartsWith("App.", StringComparison.Ordinal))
                {
                    var made = old;
                    drawn[id] = made ?? new Drawn(component, new Border());
                    var kids = children.Select(c => Draw(c, was)).ToList();
                    if (made?.Context is { } context)
                    {
                        // Children the part doesn't hold now come out of where they were, for the part to place.
                        foreach (var kid in kids) if (!Within(kid, made.Element)) Detach(kid);
                        context.Set((JsonObject)node.DeepClone(), kids);
                    }
                    else
                    {
                        foreach (var kid in kids) Detach(kid);
                        var of = current!;
                        var part = new OuroScreenPartContext(e => Act(of, e), id, (JsonObject)node.DeepClone(), kids);
                        made = new Drawn(component, Parts[component](part)) { Context = part };
                    }
                    drawn[id] = made;
                    d = made;
                    break;
                }
                var words = OuroJson.Write(props);
                d = old?.Shape == words ? old : Shown(component, node);
                drawn[id] = d;
                break;
        }
        d.Leaf = children.Length == 0;
        // What UI Automation reads.
        AutomationProperties.SetAutomationId(d.Element, "screen." + id);
        var label = props["@label"] is JsonValue l ? OuroComposed.AsText(l) : null;
        if (component == "Screen.Button") AutomationProperties.SetName(d.Element, label ?? Text(props, "label"));
        else if (d.Element is OuroTextField named) named.SpokenName = label;
        else if (d.Element is OuroOtpField code) code.Field.SpokenName = label;
        // A centred group is no stop for a screen reader, so a name on it would say nothing.
        else if (label is not null && component != "Screen.Centered") AutomationProperties.SetName(d.Element, label);
        return d.Element;
    }

    // What can keep a page's place: the rows first, then what holds them.
    private static IEnumerable<(string Id, FrameworkElement Element)> Rows(Dictionary<string, Drawn> parts) =>
        parts.OrderBy(p => p.Value.Leaf ? 0 : 1).Select(p => (p.Key, p.Value.Element));

    // A page's footer centres a line of words, and makes anything else as wide as itself.
    private static void Foot(Drawn part)
    {
        var (line, element) = (part.Element as TextBlock, part.Element);
        var (words, across) = (line?.TextAlignment ?? default, element.HorizontalAlignment);
        if (line is not null) line.TextAlignment = TextAlignment.Center;
        else element.HorizontalAlignment = HorizontalAlignment.Stretch;
        part.Realign = () =>
        {
            if (line is not null) line.TextAlignment = words;
            else element.HorizontalAlignment = across;
            part.Realign = null;
        };
    }

    private Drawn Container(string component, bool row, string shape)
    {
        Panel holds = row ? new OuroWrapPanel() : new StackPanel();
        FrameworkElement element = component == "Card" ? new OuroCard { Density = OuroDensity.Small, Content = holds } : holds;
        return new Drawn(component, element) { Shape = shape, Holds = holds };
    }

    private Drawn Button(string id)
    {
        // As wide as its words need, from the leading edge of a column (core's Stack).
        var button = new OuroButton { HorizontalAlignment = HorizontalAlignment.Left };
        var on = current!;
        button.Click += (_, _) => Act(on, new OuroScreenEvent(id, "press", null, button.PressOrigin));
        return new Drawn("Screen.Button", button);
    }

    private Drawn Field(string id, bool code)
    {
        var otp = code ? new OuroOtpField() : null;
        var box = otp?.Field ?? new OuroTextField();
        var on = current!;
        // Another control may show the field by now, as on the next page of a fade.
        Typing? Here() => typing.GetValueOrDefault(id) is { } t && ReferenceEquals(t.Box, box) ? t : null;
        box.TextChanged += (_, text) =>
        {
            if (Here() is not { Filling: false } t || !t.Words.Type(text)) return;
            if (code && text.Length == 6)
            {
                _ = Tell(t);
                // Queue the app's answer after the native property's callback has finished.
                DispatcherQueue.TryEnqueue(() => Answer(turns.Run()));
            }
            else t.Pause.Start();
        };
        box.ComposingChanged += composing =>
        {
            if (Here() is not { } t) return;
            if (composing) t.Words.Compose();
            // Windows can say that a word is finished before its last letters are in the box.
            else DispatcherQueue.TryEnqueue(() => Composed(t, box));
        };
        if (!code) box.Submitted += (_, _) => Act(on, new OuroScreenEvent(id, "submit"));
        return new Drawn(code ? "Screen.OtpField" : "Screen.TextField", (FrameworkElement?)otp ?? box);
    }

    private Typing StartTyping(string id)
    {
        var pause = DispatcherQueue.CreateTimer();
        pause.Interval = TimeSpan.FromMilliseconds(Pause);
        pause.IsRepeating = false;
        var t = new Typing(id, pause);
        pause.Tick += (_, _) =>
        {
            // A half-composed word is finished first: Composed starts the pause again.
            if (t.Words.Composing || !t.Words.Unsent) return;
            _ = Tell(t);
            Answer(turns.Run());
        };
        return t;
    }

    private static void Composed(Typing t, OuroTextField box)
    {
        // Another word may have begun, or another control may show the field.
        if (box.IsComposing || !ReferenceEquals(t.Box, box)) return;
        if (t.Words.Composed()) Fill(t, box);
        if (t.Words.Unsent) t.Pause.Start();
    }

    private static void Fill(Typing t, OuroTextField box, JsonObject props)
    {
        var another = !ReferenceEquals(t.Box, box);
        t.Box = box;
        // A word half composed in the page before ends there.
        if (another) t.Words.Composed();
        t.Filling = true;
        box.Label = Text(props, "label");
        box.Placeholder = Text(props, "placeholder");
        box.Description = Text(props, "description");
        box.Error = Text(props, "error");
        box.Type = box.CodeLength > 0 ? OuroTextFieldType.Number : Text(props, "type") switch { "email" => OuroTextFieldType.Email, "password" => OuroTextFieldType.Password, "tel" => OuroTextFieldType.Tel, "url" => OuroTextFieldType.Url, "search" => OuroTextFieldType.Search, _ => OuroTextFieldType.Text };
        box.Variant = Text(props, "variant") == "plain" ? OuroFrame.Plain : OuroFrame.Outline;
        box.Size = Text(props, "size") == "lg" ? OuroTextFieldSize.Large : OuroTextFieldSize.Medium;
        box.IsRequired = Flag(props, "required");
        box.HideLabel = Flag(props, "hideLabel");
        box.IsClearable = Flag(props, "clearable");
        box.IsEnabled = !Flag(props, "disabled");
        t.Filling = false;
        if (t.Words.Take(Text(props, "text"), Text(props, "edit")) || another) Fill(t, box);
    }

    private static void Fill(Typing t, OuroTextField box)
    {
        t.Filling = true;
        box.Text = t.Words.Text;
        t.Filling = false;
    }

    // A part that only shows things, drawn as OuroComposedSurface draws it, from its own map.
    private Drawn Shown(string component, JsonObject node)
    {
        var props = node["props"]!.AsObject();
        Action? paint = null;
        FrameworkElement e;
        switch (component)
        {
            case "Heading":
                var level = OuroComposed.AsText(props["level"]) switch { "1" => 1, "3" => 3, _ => 2 };
                var heading = new TextBlock { Text = Text(props, "text"), TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = level switch { 1 => 24, 3 => 16, _ => 20 } };
                paint = () => heading.Foreground = OuroUI.Brush(OuroUI.SurfacePaint(heading).Text);
                e = level == 1 ? new OuroHeading(heading) : heading;
                AutomationProperties.SetHeadingLevel(e, level switch { 1 => AutomationHeadingLevel.Level1, 3 => AutomationHeadingLevel.Level3, _ => AutomationHeadingLevel.Level2 });
                if (level == 1) AutomationProperties.SetName(e, heading.Text);
                break;
            case "Text":
                var muted = Text(props, "tone") == "muted";
                var text = new TextBlock { Text = Text(props, "text"), TextWrapping = TextWrapping.Wrap };
                paint = () =>
                {
                    var p = OuroUI.SurfacePaint(text);
                    text.Foreground = OuroUI.Brush(muted ? p.Muted : p.Text);
                };
                e = text;
                break;
            case "Image":
                var image = new OuroComposedImage(Text(props, "url"), Text(props, "description"), Text(props, "aspect") switch { "square" => 1, "portrait" => 3.0 / 4, "wide" => 21.0 / 9, _ => 4.0 / 3 });
                paint = image.Paint;
                e = image;
                break;
            case "Badge":
                e = new OuroBadge { Text = Text(props, "text"), Tone = Tone(Text(props, "tone")), HorizontalAlignment = HorizontalAlignment.Left };
                break;
            case "List":
                var list = new OuroComposedList((props["items"] as JsonArray ?? new JsonArray()).Select(OuroComposed.AsText).ToArray(), Flag(props, "ordered"));
                paint = list.Paint;
                e = list;
                break;
            case "DescriptionList":
                e = new OuroDescriptionList { Items = (props["items"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(t => new OuroDescriptionItem(OuroComposed.AsText(t["term"]), OuroComposed.AsText(t["detail"]))).ToArray() };
                break;
            case "Alert":
                var alert = new OuroComposedAlert(Text(props, "title"), Text(props, "text"), Tone(Text(props, "tone") is { Length: > 0 } given ? given : "info"));
                paint = alert.Paint;
                e = alert;
                break;
            default:
                e = new OuroSeparator();
                break;
        }
        if (paint is { } draw) e.Loaded += (_, _) => draw();
        return new Drawn(component, e) { Shape = OuroJson.Write(props), Paint = paint };
    }

    // Puts a container's children in order, moving only what moved, so a kept control stays where it can.
    private void Sync(Panel panel, List<FrameworkElement> kids)
    {
        var items = panel.Children;
        if (items.Count == kids.Count && items.Zip(kids).All(p => ReferenceEquals(p.First, p.Second))) return;
        var wanted = kids.ToHashSet();
        for (var i = items.Count - 1; i >= 0; i--)
            if (items[i] is not FrameworkElement f || !wanted.Contains(f)) items.RemoveAt(i);
        for (var i = 0; i < kids.Count; i++)
        {
            var kid = kids[i];
            if (i < items.Count && ReferenceEquals(items[i], kid)) continue;
            var at = items.IndexOf(kid);
            if (at >= 0) items.Move((uint)at, (uint)i);
            else
            {
                Detach(kid);
                items.Insert(i, kid);
            }
            holder[kid] = panel;
        }
    }

    // Takes a kept control out of the panel that held it, so it can go somewhere else.
    private void Detach(FrameworkElement e)
    {
        var from = holder.GetValueOrDefault(e) ?? VisualTreeHelper.GetParent(e) as Panel;
        from?.Children.Remove(e);
        holder.Remove(e);
    }

    private static bool Within(DependencyObject e, DependencyObject outer)
    {
        for (var p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
            if (p == outer) return true;
        return false;
    }

    private void Repaint()
    {
        foreach (var d in layers.SelectMany(l => l.Drawn.Values)) d.Paint?.Invoke();
    }

    private void Report() => OuroUI.Report(this, "", "screen",
        ("parts", drawn.Count), ("pages", string.Join(",", layers.Select(l => l.Id))), ("current", current?.Id ?? ""), ("problems", Problems.Count), ("counted", turns.Counted), ("refused", turns.Refused), ("refusal", turns.Refusal?.Message ?? ""));

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroScreenAutomationPeer(this);

    private static string Text(JsonObject props, string key) => props[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private static bool Flag(JsonObject props, string key) => props[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    private static string? FirstHeading(JsonObject n) =>
        n["component"]!.GetValue<string>() == "Heading" ? Text(n["props"]!.AsObject(), "text") : n["children"]!.AsArray().OfType<JsonObject>().Select(FirstHeading).FirstOrDefault(h => h is not null);

    private static double Gap(string gap) => gap switch { "none" => 0, "small" => 8, "large" => 24, _ => 16 };

    private static OuroTone Tone(string tone) => tone switch
    {
        "info" => OuroTone.Primary,
        "success" => OuroTone.Success,
        "warning" => OuroTone.Warning,
        "danger" => OuroTone.Destructive,
        _ => OuroTone.Secondary,
    };
}

/// <summary>The screen to UI Automation: a Group named by the tree's first heading.</summary>
public sealed partial class OuroScreenAutomationPeer(OuroScreen owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(OuroScreen);

    // From the first moment of a fade a screen reader finds only the new page.
    protected override IList<AutomationPeer> GetChildrenCore() =>
        (base.GetChildrenCore() ?? []).Where(p => p is not FrameworkElementAutomationPeer { Owner: { } part } || owner.Finds(part)).ToList();
}

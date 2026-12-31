// An app's own screen, drawn from Ouro's composed tree with Ouro HX: core's screen parts, a preview (decision
// 2026-12-29-screen-components.md). The app's own code sends the tree; OuroScreen draws it once it passes core's check
// (OuroScreenRules.TreeProblems), and keeps the last good one when it doesn't. A person's press, by pointer, touch, keyboard or
// screen reader, becomes one event, checked against the newest tree when its turn comes, after the app has answered the
// one before (OuroScreenTurns); only one that counts reaches the app.
//
// It has its own map of parts and shares none with OuroComposedSurface: a card never draws Screen.Button, and a screen
// never draws an agent's ActionButton. Controls are kept by node id, so a part that moves keeps its focus and state.
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>
/// What the control for one of the app's own parts (an <c>App.</c> name) is given: its node as the app sent it, its
/// children drawn, and a way to say what a person did. When a new tree keeps the node's id, the same control stays and
/// <see cref="Changed"/> says its node or children changed.
/// </summary>
public sealed class OuroScreenPartContext
{
    private readonly OuroScreen screen;

    internal OuroScreenPartContext(OuroScreen screen, string id, JsonObject node, IReadOnlyList<FrameworkElement> children)
    {
        this.screen = screen;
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
    public void Send(string name, JsonObject? value = null, OuroPressOrigin? origin = null) => screen.Act(new OuroScreenEvent(Id, name, value, origin));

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
    private readonly StackPanel root = new();
    private readonly OuroScreenTurns turns = new();
    private readonly Dictionary<string, TextFieldBinding> textFields = new(StringComparer.Ordinal);
    private Dictionary<string, Drawn> drawn = new(StringComparer.Ordinal);
    private readonly Dictionary<FrameworkElement, Panel> holder = [];

    private sealed class TextFieldBinding(string id, OuroTextField field, OuroScreenTextFieldState state, DispatcherQueueTimer timer)
    {
        public string Id { get; } = id;
        public OuroTextField Field { get; } = field;
        public OuroScreenTextFieldState State { get; } = state;
        public DispatcherQueueTimer Timer { get; } = timer;
        public bool ApplyingTree { get; set; }
        public long? QueuedEdit { get; set; }

        public void SetText(string text)
        {
            ApplyingTree = true;
            try { Field.Text = text; }
            finally { ApplyingTree = false; }
        }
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
        public TextFieldBinding? TextField { get; init; }
    }

    public OuroScreen()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        Content = root;
        turns.Changed += Report;
        turns.Processed += TextFieldProcessed;
        Unloaded += (_, _) => FlushTextFields();
        OuroUI.Follow(this, Repaint);
    }

    /// <summary>
    /// The control for each of the app's own parts, by its <c>App.</c> name. A tree with an <c>App.</c> part that has no
    /// control here isn't drawn.
    /// </summary>
    public IDictionary<string, Func<OuroScreenPartContext, FrameworkElement>> Parts { get; } = new Dictionary<string, Func<OuroScreenPartContext, FrameworkElement>>(StringComparer.Ordinal);

    /// <summary>
    /// What a person did, once it counts: checked against the newest tree when its turn comes. The next event waits until
    /// this task ends, so answer with the tree it leads to (<see cref="Show"/>) before it does: a reply that starts a send
    /// disables or removes its button, so a second tap is refused.
    /// </summary>
    public Func<OuroScreenEvent, Task>? OnEvent
    {
        get => turns.Answer;
        set => turns.Answer = value;
    }

    /// <summary>The catalog the tree drawn now passed with, or null before the first.</summary>
    public OuroScreenCatalog? Catalog => turns.Catalog;

    /// <summary>A copy of the tree drawn now, just as the app sent it, or null before the first.</summary>
    public JsonObject? Tree => turns.Tree?.DeepClone() as JsonObject;

    /// <summary>Why the last tree wasn't drawn; empty when it was.</summary>
    public IReadOnlyList<OuroTreeProblem> Problems { get; private set; } = [];

    /// <summary>
    /// Sends any text edit not yet answered by the newest tree. Await this before the app navigates away, follows a link,
    /// or enters the background.
    /// </summary>
    public Task FlushTextFieldsAsync()
    {
        FlushTextFields();
        return turns.WhenIdle;
    }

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
            var nextTree = (JsonObject)tree!.DeepClone();
            var removed = textFields.Keys.Except(TextFieldIds(nextTree), StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
            if (removed.Count > 0)
            {
                FlushTextFields(turns.Tree, removed);
                foreach (var id in removed)
                {
                    textFields[id].Timer.Stop();
                    textFields.Remove(id);
                }
            }
            turns.Catalog = catalog;
            turns.Tree = nextTree;
            Render(turns.Tree);
        }
        Report();
        return problems;
    }

    internal void Act(OuroScreenEvent e)
    {
        FlushTextFields();
        Answer(turns.Act(e));
    }

    private void FlushTextFields(JsonObject? removedTree = null, HashSet<string>? removed = null)
    {
        foreach (var binding in textFields.Values)
        {
            var tree = removed?.Contains(binding.Id) == true ? removedTree : null;
            QueueTextChange(binding, tree);
        }
    }

    private void QueueTextChange(TextFieldBinding binding, JsonObject? treeOverride = null)
    {
        if (binding.State.Change(binding.Id) is not { } change || binding.QueuedEdit == binding.State.Edit) return;
        binding.Timer.Stop();
        binding.QueuedEdit = binding.State.Edit;
        Answer(turns.Act(change, treeOverride));
    }

    private void TextFieldProcessed(OuroScreenEvent e)
    {
        if (e.Event == "change" && textFields.TryGetValue(e.Id, out var binding) &&
            e.Value?["edit"] is JsonValue value && value.TryGetValue<long>(out var edit) && binding.QueuedEdit == edit)
            binding.QueuedEdit = null;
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
        var focusedId = focused is null ? "" : AutomationProperties.GetAutomationId(focused);
        var state = focused?.FocusState ?? FocusState.Unfocused;
        var was = drawn;
        drawn = new Dictionary<string, Drawn>(StringComparer.Ordinal);
        var top = Draw(tree, was);
        if (root.Children.Count != 1 || !ReferenceEquals(root.Children[0], top))
        {
            Detach(top);
            root.Children.Clear();
            root.Children.Add(top);
        }
        var kept = drawn.Values.Select(d => d.Element).ToHashSet();
        foreach (var gone in holder.Keys.Where(e => !kept.Contains(e)).ToArray()) holder.Remove(gone);
        AutomationProperties.SetName(this, FirstHeading(tree) ?? "");
        // The part that had focus has it again, wherever it is now.
        if (focusedId.StartsWith("screen.", StringComparison.Ordinal) && drawn.GetValueOrDefault(focusedId["screen.".Length..])?.Element is Control again && state != FocusState.Unfocused)
        {
            var how = state == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
            if (again.IsLoaded) DispatcherQueue.TryEnqueue(() => { if (!ReferenceEquals(FocusManager.GetFocusedElement(again.XamlRoot), again)) again.Focus(how); });
            else
            {
                RoutedEventHandler? once = null;
                once = (_, _) =>
                {
                    again.Loaded -= once;
                    again.Focus(how);
                };
                again.Loaded += once;
            }
        }
        if (IsLoaded) Repaint();
    }

    private FrameworkElement Draw(JsonObject node, Dictionary<string, Drawn> was)
    {
        var id = node["id"]!.GetValue<string>();
        var component = node["component"]!.GetValue<string>();
        var props = node["props"]!.AsObject();
        var old = was.GetValueOrDefault(id) is { } w && w.Component == component ? w : null;
        var children = node["children"]!.AsArray().OfType<JsonObject>().ToArray();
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
                d = TextField(id, props, old);
                drawn[id] = d;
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
                        var part = new OuroScreenPartContext(this, id, (JsonObject)node.DeepClone(), kids);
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
        // What UI Automation reads.
        AutomationProperties.SetAutomationId(d.Element, "screen." + id);
        var label = props["@label"] is JsonValue l ? OuroComposed.AsText(l) : null;
        if (component == "Screen.Button") AutomationProperties.SetName(d.Element, label ?? Text(props, "label"));
        else if (label is not null) AutomationProperties.SetName(d.Element, label);
        return d.Element;
    }

    private Drawn Container(string component, bool row, string shape)
    {
        Panel holds = row ? new OuroWrapPanel() : new StackPanel();
        FrameworkElement element = component == "Card" ? new OuroCard { Density = OuroDensity.Small, Content = holds } : holds;
        return new Drawn(component, element) { Shape = shape, Holds = holds };
    }

    private Drawn Button(string id)
    {
        var button = new OuroButton();
        button.Click += (_, _) => Act(new OuroScreenEvent(id, "press", null, button.PressOrigin));
        return new Drawn("Screen.Button", button);
    }

    private Drawn TextField(string id, JsonObject props, Drawn? old)
    {
        var binding = old?.TextField ?? NewTextField(id);
        textFields[id] = binding;
        if (binding.State.ReceiveTree(Text(props, "text"), Text(props, "edit")))
            binding.SetText(binding.State.Text);

        binding.Field.Label = Text(props, "label");
        binding.Field.Placeholder = Text(props, "placeholder");
        binding.Field.Description = Text(props, "description");
        binding.Field.Error = Text(props, "error");
        binding.Field.Type = Text(props, "type") switch
        {
            "email" => OuroTextFieldType.Email,
            "password" => OuroTextFieldType.Password,
            "tel" => OuroTextFieldType.Tel,
            "url" => OuroTextFieldType.Url,
            "search" => OuroTextFieldType.Search,
            _ => OuroTextFieldType.Text,
        };
        binding.Field.Variant = Text(props, "variant") == "plain" ? OuroFrame.Plain : OuroFrame.Outline;
        binding.Field.Size = Text(props, "size") == "lg" ? OuroTextFieldSize.Large : OuroTextFieldSize.Medium;
        binding.Field.IsRequired = Flag(props, "required");
        binding.Field.HideLabel = Flag(props, "hideLabel");
        binding.Field.IsClearable = Flag(props, "clearable");
        binding.Field.IsEnabled = !Flag(props, "disabled");
        return new Drawn("Screen.TextField", binding.Field) { TextField = binding };
    }

    private TextFieldBinding NewTextField(string id)
    {
        var field = new OuroTextField();
        var state = new OuroScreenTextFieldState();
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(350);
        var binding = new TextFieldBinding(id, field, state, timer);
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            FlushTextFields();
        };
        field.TextChanged += (_, text) =>
        {
            if (binding.ApplyingTree || !state.UserChanged(text)) return;
            timer.Stop();
            if (!state.IsComposing) timer.Start();
        };
        field.CompositionStarted += (_, _) =>
        {
            state.CompositionStarted();
            timer.Stop();
        };
        field.CompositionEnded += (_, _) =>
        {
            if (state.CompositionEnded()) binding.SetText(state.Text);
            if (state.Change(id) is not null) timer.Start();
        };
        field.InputLostFocus += (_, _) =>
        {
            timer.Stop();
            FlushTextFields();
        };
        field.Submitted += (_, _) => Act(new OuroScreenEvent(id, "submit"));
        return binding;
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
                AutomationProperties.SetHeadingLevel(heading, level switch { 1 => AutomationHeadingLevel.Level1, 3 => AutomationHeadingLevel.Level3, _ => AutomationHeadingLevel.Level2 });
                paint = () => heading.Foreground = OuroUI.Brush(OuroUI.SurfacePaint(heading).Text);
                e = heading;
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
                e = new OuroBadge { Text = Text(props, "text"), Tone = Tone(Text(props, "tone")) };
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
        foreach (var d in drawn.Values) d.Paint?.Invoke();
    }

    private void Report() => OuroUI.Report(this, "", "screen",
        ("parts", drawn.Count), ("problems", Problems.Count), ("counted", turns.Counted), ("refused", turns.Refused), ("refusal", turns.Refusal?.Message ?? ""));

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroScreenAutomationPeer(this);

    private static string Text(JsonObject props, string key) => props[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private static bool Flag(JsonObject props, string key) => props[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    private static HashSet<string> TextFieldIds(JsonObject tree)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        void Visit(JsonObject node)
        {
            if (Text(node, "component") == "Screen.TextField") ids.Add(Text(node, "id"));
            foreach (var child in node["children"]!.AsArray().OfType<JsonObject>()) Visit(child);
        }
        Visit(tree);
        return ids;
    }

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
}

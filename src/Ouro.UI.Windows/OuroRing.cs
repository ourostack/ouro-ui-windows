// A ring of things laid out round a centre and turned until one clicks into place at the top, such as a picker wheel: core's Turn rule (OuroTurn, a preview) drawn and
// driven on Windows. A finger, a pen or a mouse turns it; let go with speed and it coasts, then settles on Turn's spring, with a light tick each time a new thing reaches the
// top where the pen or the device can make one. A tap on a thing turns it to the top the short way. The thing at the top is the chosen one, and the ring is one tab stop, on
// it: the arrow keys and Home and End move to another, as a screen reader's up and down do. UI Automation sees a List named by the ring's label, with the Selection
// pattern, of ListItems that can each be selected. With Windows' animations off it doesn't coast, and eases to its stop. What an app's wheel looks like stays in the app.
using System.Diagnostics;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Devices.Haptics;
using Windows.Foundation;
using Windows.System;

namespace Ouro.UI.Windows;

/// <summary>One thing on a ring: its value, and the words on it.</summary>
public sealed record OuroRingItem(string Value, string Label);

/// <summary>Things round a centre, turned until one clicks into place at the top. The one at the top is chosen. A preview, as core's Turn is.</summary>
public sealed partial class OuroRing : Control
{
    /// <summary>The least each thing is across, in effective pixels: a target a finger can hit.</summary>
    public const double Target = 44;

    private readonly Canvas canvas = new() { Background = OuroUI.Brush(0) };
    private readonly Ellipse track = new() { StrokeThickness = 1, IsHitTestVisible = false };
    private readonly List<OuroRingThing> things = [];
    private Grid? root;
    private IReadOnlyList<OuroRingItem> items = [];
    private string value = "";
    private int chosen = -1;
    private double diameter = 240;

    // How far the ring has turned, in degrees clockwise, and the thing at its top as drawn.
    private double rotation;
    private int top = -1;
    private double centre, radius;

    // The finger, pen or mouse that has the ring, where it came down, and whether it has gone further than a tap.
    private Pointer? finger;
    private OuroTurning turning;
    private Point down;
    private bool moved, caught, ticking;
    private SimpleHapticsController? haptics;
    private SimpleHapticsControllerFeedback? click;

    // Where the ring is going once let go: a coast, then the spring or, with animations off, an ease.
    private enum Motion { None, Coast, Spring, Ease }
    private Motion motion;
    private double from, to, speed, coastFor;
    private readonly Stopwatch clock = new();

    public OuroRing()
    {
        DefaultStyleKey = typeof(OuroRing);
        IsTabStop = false;
        XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Disabled;
        // Not System: a finger that lands on the ring turns it, and doesn't scroll the page it sits in.
        ManipulationMode = ManipulationModes.TranslateX | ManipulationModes.TranslateY;
        canvas.Children.Add(track);
        AutomationProperties.SetAccessibilityView(track, AccessibilityView.Raw);
        KeyDown += OnKeyDown;
        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCanceled += (_, e) => Lost(e.Pointer);
        PointerCaptureLost += (_, e) => Lost(e.Pointer);
        Unloaded += (_, _) =>
        {
            Stop();
            if (chosen >= 0) Put(OuroTurn.StopFor(chosen, rotation, things.Count));
        };
        OuroUI.Follow(this, () => { Layout(); Refresh(); });
    }

    /// <summary>Names the ring for a screen reader, such as "Size".</summary>
    public string Label
    {
        get => label;
        set { label = value; Refresh(); }
    }
    private string label = "";

    /// <summary>The things, clockwise from the top.</summary>
    public IReadOnlyList<OuroRingItem> Items
    {
        get => items;
        set { items = value; Build(); }
    }

    /// <summary>The chosen thing's value. Setting it turns that thing to the top.</summary>
    public string Value
    {
        get => value;
        set
        {
            var at = items.ToList().FindIndex(i => i.Value == value);
            if (at >= 0) Choose(at, Turn.Settle, quiet: true);
            else this.value = value;
        }
    }

    /// <summary>How far across the ring is, in effective pixels. Default 240.</summary>
    public double Diameter
    {
        get => diameter;
        set { diameter = value; Layout(); }
    }

    /// <summary>How the ring feels: core's <see cref="OuroTurn.Defaults"/> unless the app gives its own.</summary>
    public OuroTurnSettings Settings { get; set; } = OuroTurn.Defaults;

    /// <summary>A person chose another thing, with its value: by a drag, a tap, a key or a screen reader.</summary>
    public event EventHandler<string>? Changed;

    internal IReadOnlyList<OuroRingThing> Things => things;

    internal int Chosen => chosen;

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        root = GetTemplateChild("Root") as Grid;
        if (root is null) return;
        root.Children.Clear();
        root.Children.Add(canvas);
        Layout();
        Refresh();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroRingAutomationPeer(this);

    private enum Turn { Settle, Key, Jump }

    private void Build()
    {
        var focused = things.Any(t => t.FocusState != FocusState.Unfocused);
        foreach (var thing in things) canvas.Children.Remove(thing);
        things.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            var thing = new OuroRingThing(this, i, items[i].Label);
            AutomationProperties.SetPositionInSet(thing, i + 1);
            AutomationProperties.SetSizeOfSet(thing, items.Count);
            thing.SizeChanged += (_, _) => Layout();
            things.Add(thing);
            canvas.Children.Add(thing);
        }
        chosen = -1;
        top = -1;
        var at = items.ToList().FindIndex(i => i.Value == value);
        if (items.Count > 0) Choose(at < 0 ? 0 : at, Turn.Jump, quiet: true);
        Layout();
        if (focused && chosen >= 0) things[chosen].Focus(FocusState.Programmatic);
    }

    private void Layout()
    {
        canvas.Width = canvas.Height = diameter;
        var widest = Target;
        foreach (var thing in things)
        {
            thing.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, Math.Max(thing.DesiredSize.Width, thing.DesiredSize.Height));
        }
        centre = diameter / 2;
        radius = Math.Max(0, (diameter - widest) / 2);
        track.Width = track.Height = radius * 2;
        Canvas.SetLeft(track, centre - radius);
        Canvas.SetTop(track, centre - radius);
        Put(rotation);
    }

    // Draws the ring turned this far, the thing at the top as the chosen one, and ticks when a turn by hand brings a new thing there.
    private void Put(double at)
    {
        rotation = at;
        var count = things.Count;
        for (var i = 0; i < count; i++)
        {
            var turn = (OuroTurn.Place(i, count).Angle + at) * Math.PI / 180;
            var thing = things[i];
            var size = thing.DesiredSize;
            Canvas.SetLeft(thing, centre + radius * Math.Sin(turn) - size.Width / 2);
            Canvas.SetTop(thing, centre - radius * Math.Cos(turn) - size.Height / 2);
        }
        if (count == 0) return;
        var now = OuroTurn.OnTop(at, count);
        if (now == top) return;
        var was = top;
        top = now;
        if (was >= 0 && ticking && click is not null) haptics?.SendHapticFeedback(click);
        Paint();
    }

    // Chooses thing `index`, and turns the ring there: on Turn's spring, at once, or, from a key, the short way from where it is going.
    private void Choose(int index, Turn how, bool quiet = false)
    {
        if (index < 0 || index >= things.Count) return;
        var was = chosen;
        chosen = index;
        value = items[index].Value;
        var focused = things.FirstOrDefault(t => t.FocusState != FocusState.Unfocused);
        for (var i = 0; i < things.Count; i++) things[i].IsTabStop = i == index;
        if (how != Turn.Settle || motion == Motion.None || to != OuroTurn.StopFor(index, to, things.Count))
        {
            var stop = OuroTurn.StopFor(index, motion == Motion.None ? rotation : to, things.Count);
            if (how == Turn.Jump || !IsLoaded) { Stop(); Put(stop); }
            else Go(stop, 0);
        }
        if (focused is not null && focused != things[index]) things[index].Focus(focused.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic);
        if (was == index || quiet) { Refresh(); return; }
        Announce(was, focused is null);
        Changed?.Invoke(this, value);
        Refresh();
    }

    // Tells UI Automation, and through it a screen reader, which thing is now chosen. When focus is on the ring the move of focus says it; otherwise a notification does.
    private void Announce(int was, bool tell)
    {
        if (FrameworkElementAutomationPeer.FromElement(this) is not { } ring) return;
        if (was >= 0 && was < things.Count && FrameworkElementAutomationPeer.FromElement(things[was]) is { } old)
            old.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, true, false);
        if (FrameworkElementAutomationPeer.CreatePeerForElement(things[chosen]) is { } now)
        {
            now.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, false, true);
            now.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
        }
        if (tell) ring.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, $"{label}: {items[chosen].Label}", "OuroRingChosen");
    }

    /// <summary>Chooses a thing for a tap on it, or for a screen reader or an agent selecting it.</summary>
    internal void Pick(int index) => Choose(index, Turn.Settle);

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var count = things.Count;
        if (count == 0) return;
        var flip = FlowDirection == FlowDirection.RightToLeft;
        int? next = e.Key switch
        {
            VirtualKey.Down => chosen + 1,
            VirtualKey.Up => chosen - 1,
            VirtualKey.Right => flip ? chosen - 1 : chosen + 1,
            VirtualKey.Left => flip ? chosen + 1 : chosen - 1,
            VirtualKey.Home => 0,
            VirtualKey.End => count - 1,
            _ => null,
        };
        if (next is not { } n) return;
        e.Handled = true;
        ticking = false;
        Choose(((n % count) + count) % count, Turn.Key);
    }

    private static double Seconds(PointerPoint p) => p.Timestamp / 1e6;

    private double AngleAt(Point p) => OuroTurn.AngleOf(p.X - centre, p.Y - centre);

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(canvas);
        if (finger is not null || things.Count == 0 || (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !p.Properties.IsLeftButtonPressed)) return;
        e.Handled = true;
        finger = e.Pointer;
        CapturePointer(e.Pointer);
        // A ring still turning stops under the finger, where it is.
        caught = motion != Motion.None;
        Stop();
        (down, moved) = (p.Position, false);
        turning = OuroTurn.Grab(rotation, AngleAt(p.Position), Seconds(p));
        (haptics, click) = Haptics(e.Pointer);
        ticking = true;
        if (chosen >= 0 && things[chosen].FocusState == FocusState.Unfocused) things[chosen].Focus(FocusState.Pointer);
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != finger?.PointerId) return;
        e.Handled = true;
        // Every report since the last, oldest first, so the speed is the finger's and not the frame rate's.
        var points = e.GetIntermediatePoints(canvas);
        for (var i = points.Count - 1; i >= 0; i--)
        {
            var p = points[i];
            var t = Seconds(p);
            if (t <= turning.At) continue;
            if (Math.Abs(p.Position.X - down.X) >= Settings.TapWithin || Math.Abs(p.Position.Y - down.Y) >= Settings.TapWithin) moved = true;
            turning = OuroTurn.Follow(turning, AngleAt(p.Position), t);
        }
        Put(turning.Rotation);
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != finger?.PointerId) return;
        e.Handled = true;
        var p = e.GetCurrentPoint(canvas);
        finger = null;
        ReleasePointerCapture(e.Pointer);
        var count = things.Count;
        if (!moved)
        {
            // A tap on a turning ring only stops it; on a ring at rest it chooses the thing under it, unless it lands in the middle, where there is none.
            var x = p.Position.X - centre;
            var y = p.Position.Y - centre;
            if (caught || Math.Sqrt(x * x + y * y) < radius / 2) Choose(OuroTurn.OnTop(OuroTurn.NearestStop(rotation, count), count), Turn.Settle);
            else Choose(OuroTurn.Under(AngleAt(p.Position), rotation, count), Turn.Settle);
            return;
        }
        var release = OuroTurn.Release(turning, Seconds(p), count, !OuroUI.AnimationsEnabled, Settings);
        to = release.Rest;
        if (release.CoastFor > 0)
        {
            (motion, from, speed, coastFor) = (Motion.Coast, turning.Rotation, turning.Speed, release.CoastFor);
            Start();
        }
        else Go(release.Rest, 0);
        Choose(OuroTurn.OnTop(release.Rest, count), Turn.Settle);
    }

    // Windows took the pointer away, which isn't a person letting go: the ring settles on the nearest stop, with no coast.
    private void Lost(Pointer pointer)
    {
        if (pointer.PointerId != finger?.PointerId) return;
        finger = null;
        var count = things.Count;
        Choose(OuroTurn.OnTop(OuroTurn.NearestStop(rotation, count), count), Turn.Settle);
    }

    // Takes the ring to a stop from where it is, at the speed it has: on Turn's spring, or with Windows' animations off an ease.
    private void Go(double stop, double at)
    {
        Stop();
        to = stop;
        if (!IsLoaded || stop == rotation)
        {
            Put(stop);
            Refresh();
            return;
        }
        (motion, from, speed) = (OuroUI.AnimationsEnabled ? Motion.Spring : Motion.Ease, rotation, at);
        Start();
    }

    private void Start()
    {
        clock.Restart();
        CompositionTarget.Rendering -= Frame;
        CompositionTarget.Rendering += Frame;
        Refresh();
    }

    private void Stop()
    {
        if (motion == Motion.None) return;
        motion = Motion.None;
        CompositionTarget.Rendering -= Frame;
    }

    private void Frame(object? sender, object e)
    {
        var t = clock.Elapsed.TotalSeconds;
        switch (motion)
        {
            case Motion.Coast when t < coastFor:
                Put(OuroTurn.Coast(from, speed, t, Settings));
                return;
            case Motion.Coast:
                // The coast is over, at the slowest speed: the spring takes it from there to its stop.
                Put(OuroTurn.Coast(from, speed, coastFor, Settings));
                (motion, from, speed) = (Motion.Spring, rotation, OuroTurn.CoastSpeed(speed, coastFor, Settings));
                clock.Restart();
                return;
            case Motion.Spring:
                var (now, at) = OuroTurn.Spring(from, to, speed, t, Settings);
                if (!OuroTurn.AtRest(now, to, at)) { Put(now); return; }
                break;
            case Motion.Ease when t < Settings.ReducedFor:
                Put(OuroTurn.Ease(from, to, t, Settings));
                return;
        }
        Stop();
        Put(to);
        Refresh();
    }

    // What can tick for this pointer: a pen with haptics, or the device's own vibration for a finger. A mouse, and a device with neither, has none.
    private static (SimpleHapticsController?, SimpleHapticsControllerFeedback?) Haptics(Pointer pointer)
    {
        SimpleHapticsController? controller = null;
        try
        {
            if (pointer.PointerDeviceType == PointerDeviceType.Pen && global::Windows.Foundation.Metadata.ApiInformation.IsPropertyPresent("Windows.Devices.Input.PenDevice", "SimpleHapticsController"))
                controller = global::Windows.Devices.Input.PenDevice.GetFromPointerId(pointer.PointerId)?.SimpleHapticsController;
            else if (pointer.PointerDeviceType == PointerDeviceType.Touch && Vibration.IsCompletedSuccessfully)
                controller = Vibration.Result;
        }
        catch (Exception)
        {
            controller = null;
        }
        var feedback = controller?.SupportedFeedback.FirstOrDefault(f => f.Waveform == KnownSimpleHapticsControllerWaveforms.Click);
        return feedback is null ? (null, null) : (controller, feedback);
    }

    private static readonly Task<SimpleHapticsController?> Vibration = FindVibration();

    private static async Task<SimpleHapticsController?> FindVibration()
    {
        try
        {
            if (await VibrationDevice.RequestAccessAsync() != VibrationAccessStatus.Allowed) return null;
            return (await VibrationDevice.GetDefaultAsync())?.SimpleHapticsController;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // The thing at the top drawn as chosen, the rest plain, and the track as a line.
    private void Paint()
    {
        var chosenPaint = OuroUI.Paint(this, OuroTone.Primary, OuroVariant.Solid);
        var p = OuroUI.SurfacePaint(this);
        track.Stroke = OuroUI.Brush(p.Line);
        for (var i = 0; i < things.Count; i++)
            things[i].Draw(i == top ? chosenPaint.Fill : p.Field, i == top ? chosenPaint.Label : p.Text, i == top ? chosenPaint.Edge : p.Edge);
    }

    private void Refresh()
    {
        if (root is null) return;
        Paint();
        var chosenPaint = OuroUI.Paint(this, OuroTone.Primary, OuroVariant.Solid);
        var p = OuroUI.SurfacePaint(this);
        OuroUI.Report(this, "", "ring",
            ("chosen", chosen >= 0 ? items[chosen].Label : ""), ("index", chosen), ("count", things.Count), ("rotation", rotation), ("atRest", motion == Motion.None && finger is null),
            ("fill", OuroPaint.Hex(chosenPaint.Fill)), ("label", OuroPaint.Hex(chosenPaint.Label)), ("thing", OuroPaint.Hex(p.Field)), ("thingText", OuroPaint.Hex(p.Text)),
            ("edge", OuroPaint.Hex(p.Edge)), ("behind", OuroPaint.Hex(p.Behind)), ("reduced", !OuroUI.AnimationsEnabled),
            ("trimmed", things.Any(t => t.Trimmed)));
    }
}

/// <summary>One thing on a ring: its words in a round mark, at least a finger's target across. Only the chosen one is a tab stop.</summary>
public sealed partial class OuroRingThing : ContentControl
{
    private readonly Border mark = new() { MinWidth = OuroRing.Target, MinHeight = OuroRing.Target, Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(1) };
    private readonly TextBlock words = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.NoWrap };

    internal OuroRingThing(OuroRing ring, int index, string label)
    {
        Ring = ring;
        Index = index;
        Label = label;
        IsTabStop = false;
        UseSystemFocusVisuals = true;
        words.Text = label;
        AutomationProperties.SetAccessibilityView(words, AccessibilityView.Raw);
        mark.Child = words;
        mark.SizeChanged += (_, e) => mark.CornerRadius = new CornerRadius(e.NewSize.Height / 2);
        Content = mark;
        AutomationProperties.SetName(this, label);
    }

    internal OuroRing Ring { get; }

    internal int Index { get; }

    /// <summary>The words on the thing, which name it.</summary>
    public string Label { get; }

    internal bool IsChosen => Ring.Chosen == Index;

    internal bool Trimmed => words.IsTextTrimmed;

    internal void Draw(uint fill, uint text, uint edge)
    {
        mark.Background = OuroUI.Brush(fill);
        mark.BorderBrush = OuroUI.Brush(edge);
        words.Foreground = OuroUI.Brush(text);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroRingThingAutomationPeer(this);
}

/// <summary>A ring to UI Automation: a List named by its label, whose Selection pattern says which thing is chosen.</summary>
public sealed partial class OuroRingAutomationPeer(OuroRing owner) : FrameworkElementAutomationPeer(owner), ISelectionProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

    protected override string GetClassNameCore() => nameof(OuroRing);

    protected override string GetNameCore() => owner.Label;

    protected override bool IsKeyboardFocusableCore() => false;

    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Selection ? this : base.GetPatternCore(patternInterface);

    public bool CanSelectMultiple => false;

    public bool IsSelectionRequired => true;

    public IRawElementProviderSimple[] GetSelection() =>
        owner.Chosen >= 0 && owner.Chosen < owner.Things.Count ? [ProviderFromPeer(CreatePeerForElement(owner.Things[owner.Chosen]))] : [];
}

/// <summary>A thing on a ring to UI Automation: a ListItem named by its words that can be selected, or invoked, to choose it.</summary>
public sealed partial class OuroRingThingAutomationPeer(OuroRingThing owner) : FrameworkElementAutomationPeer(owner), ISelectionItemProvider, IInvokeProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

    protected override string GetClassNameCore() => nameof(OuroRingThing);

    protected override string GetNameCore() => owner.Label;

    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface is PatternInterface.SelectionItem or PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

    public bool IsSelected => owner.IsChosen;

    public IRawElementProviderSimple SelectionContainer => ProviderFromPeer(CreatePeerForElement(owner.Ring));

    public void Select() => owner.Ring.Pick(owner.Index);

    public void AddToSelection() => owner.Ring.Pick(owner.Index);

    public void RemoveFromSelection() { }

    public void Invoke() => owner.Ring.Pick(owner.Index);
}

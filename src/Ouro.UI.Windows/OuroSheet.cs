// Core's Sheet (vendor/core/components/sheet.spec.json): a panel from an edge of the window. UI Automation sees a Pane named
// by its title, with the title as a level 2 heading and a Close button. Windows has no drag-to-dismiss with a mouse (the
// spec's windows deviation): Close and Escape always work.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Ouro.UI.Windows;

/// <summary>A panel that slides in from an edge, over a scrim when modal.</summary>
public sealed partial class OuroSheet : OuroPanel
{
    private readonly TranslateTransform drag = new();
    // The fingers on the sheet that nothing else has. The first one can move the sheet.
    private readonly List<Finger> fingers = [];
    private OuroSheetSide dragSide;
    private bool dragging;

    /// <summary>A finger on the sheet, from its press until it lifts, or until a control or a scroller has it.</summary>
    private sealed class Finger(Pointer pointer, Point at, UIElement? source)
    {
        public Pointer Pointer { get; } = pointer;
        public UIElement? Source { get; } = source;
        // Where its drag is counted from when it lifts.
        public Point Landed { get; set; } = at;
        // Where the sheet moves from: where it landed, or where it was when it stopped wandering.
        public Point Start { get; set; } = at;
        public Point Last { get; set; } = at;
        // Where it was when the newest finger landed.
        public Point Beside { get; set; } = at;
        // Whether it went another way before it was a drag.
        public bool Wandered { get; set; }
        public List<ScrollViewer> Scrollers { get; } = [];
        public List<UIElement> Pressed { get; } = [];
        public double Slop => OuroPanelRules.SheetDragSlop(Pressed.Count > 0);
        public bool CanScroll => Scrollers.Any(s => s.ScrollableWidth > 0.5 || s.ScrollableHeight > 0.5 || s.ZoomMode == ZoomMode.Enabled);
        public bool Moved(Point to) => Far(Start, to, Slop);
        public static bool Far(Point from, Point to, double slop) => Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)) >= slop;
    }

    public OuroSheet()
    {
        Frame.RenderTransform = drag;
        Frame.AddHandler(PointerPressedEvent, new PointerEventHandler(DragStarted), true);
        Frame.AddHandler(PointerMovedEvent, new PointerEventHandler(DragMoved), true);
        Frame.PointerExited += DragLeft;
        Frame.AddHandler(PointerReleasedEvent, new PointerEventHandler(DragEnded), true);
        Frame.AddHandler(PointerCanceledEvent, new PointerEventHandler(DragCanceled), true);
        Frame.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(CaptureLost), true);
        Unloaded += (_, _) => ResetDrag();
        Closed += (_, _) => ResetDrag();
    }

    public static readonly DependencyProperty SideProperty = DependencyProperty.Register(nameof(Side), typeof(OuroSheetSide), typeof(OuroSheet), new PropertyMetadata(OuroSheetSide.Bottom, (d, _) => ((OuroSheet)d).Refresh()));
    public static readonly DependencyProperty ModalProperty = DependencyProperty.Register(nameof(Modal), typeof(bool), typeof(OuroSheet), new PropertyMetadata(true, (d, _) => ((OuroSheet)d).Held()));
    public static readonly DependencyProperty CloseOnOutsidePressProperty = DependencyProperty.Register(nameof(CloseOnOutsidePress), typeof(bool?), typeof(OuroSheet), new PropertyMetadata(null));

    /// <summary>The edge it comes from. Default bottom.</summary>
    public OuroSheetSide Side { get => (OuroSheetSide)GetValue(SideProperty); set => SetValue(SideProperty, value); }

    /// <summary>Whether it sits over a scrim and holds focus. Default true; a non-modal sheet leaves the page usable.</summary>
    public bool Modal { get => (bool)GetValue(ModalProperty); set => SetValue(ModalProperty, value); }

    /// <summary>Whether a press on the scrim closes it. Default: yes when modal, no when not.</summary>
    public bool? CloseOnOutsidePress { get => (bool?)GetValue(CloseOnOutsidePressProperty); set => SetValue(CloseOnOutsidePressProperty, value); }

    public override bool ClosesOnOutsidePress => OuroPanelRules.ClosesOnOutsidePress(CloseOnOutsidePress, Modal);

    protected override string Kind => "sheet";

    protected override AutomationControlType Role => AutomationControlType.Pane;

    protected override bool TakesFocus => Modal;

    private void DragStarted(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Touch) return;
        // The first finger down: whatever was followed before has lifted, even if its end never arrived here.
        if (e.GetCurrentPoint(this).Properties.IsPrimary) ResetDrag();
        if (Read(e) is not { } finger) return;
        // A scroller takes a finger before its first move arrives here, and at the press it has nothing to cancel yet, so the touch is kept from it until its direction is known.
        if (finger.Scrollers.Count > 0) finger.Source!.ManipulationMode = ManipulationModes.None;
        if (fingers.Count == 0) dragSide = Side;
        foreach (var resting in fingers) resting.Beside = resting.Last;
        fingers.Add(finger);
    }

    /// <summary>The finger that landed, or nothing when what it is on keeps it.</summary>
    private Finger? Read(PointerRoutedEventArgs e)
    {
        var finger = new Finger(e.Pointer, e.GetCurrentPoint(this).Position, e.OriginalSource as UIElement);
        for (var node = e.OriginalSource as DependencyObject; node is not null && node != Frame; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ScrollViewer scroller)
            {
                // The panel's own scroller is off while the title and footer leave the content room, and then takes no finger.
                if (scroller.VerticalScrollMode != ScrollMode.Disabled || scroller.HorizontalScrollMode != ScrollMode.Disabled) finger.Scrollers.Add(scroller);
            }
            else if (OnlyTaps(node)) finger.Pressed.Add((UIElement)node);
            // Another finger may be keeping this same element's touches from its scroller.
            else if (KeepsTouch(node) && !fingers.Any(f => ReferenceEquals(node, f.Source))) return null;
        }
        // A control that only takes taps holds the finger it is pressed with and may still give it up; anything else that handled the press keeps it. A busy button
        // handles a press by ignoring it.
        if (e.Handled && !finger.Pressed.Any(c => c is OuroButton { IsBusy: true } || c.PointerCaptures?.Any(p => p.PointerId == e.Pointer.PointerId) == true)) return null;
        if (finger.Scrollers.Count == 0) return finger;
        var side = fingers.Count == 0 ? Side : dragSide;
        return finger.Source is not null && finger.Scrollers.All(s => OuroPanelRules.SheetScrollIsAtEdge(side, s.HorizontalOffset, s.ScrollableWidth, s.VerticalOffset, s.ScrollableHeight)) ? finger : null;
    }

    // Gives fingers to the scroller. They press nothing after that.
    private void HandOver(params Finger[] given)
    {
        foreach (var finger in given) LetGo(finger);
        foreach (var finger in given) Forget(finger);
        foreach (var finger in given) TryStartDirectManipulation(finger.Pointer);
    }

    // A control a finger can only tap, so a drag that starts on it is the sheet's or the scroller's, as it is on the words around it.
    private static bool OnlyTaps(DependencyObject node) =>
        node is ButtonBase and not RepeatButton and not OuroReorderHandle or OuroItem && node is UIElement { CanDrag: false, ManipulationMode: ManipulationModes.System };

    // Content that does something of its own with a touch: a control that is dragged or typed in, text a person can select or follow, or anything they can drag.
    private static bool KeepsTouch(DependencyObject node) => node switch
    {
        ButtonBase or RangeBase or Thumb or SwipeControl or ScrollView or OuroSwipeActions or RichTextBlock => true,
        Control { IsTabStop: true, IsEnabled: true } => true,
        TextBlock text when text.IsTextSelectionEnabled || text.Inlines.Any(HasLink) => true,
        UIElement element => element.CanDrag || element.ManipulationMode != ManipulationModes.System,
        _ => false,
    };

    private static bool HasLink(Inline inline) => inline is Hyperlink || inline is Span span && span.Inlines.Any(HasLink);

    private Finger? Followed(PointerRoutedEventArgs e) =>
        fingers.Find(f => f.Pointer.PointerId == e.Pointer.PointerId);

    private void DragMoved(object sender, PointerRoutedEventArgs e)
    {
        if (Followed(e) is not { } finger) return;
        if (Side != dragSide) { ResetDrag(); return; }
        var point = e.GetCurrentPoint(this).Position;
        Finger[] scrolling = finger.CanScroll && (!dragging || fingers[0].CanScroll) ? [.. fingers.Where(f => f.CanScroll)] : [];
        if (scrolling.Length > 1)
        {
            // Together they are the scroller's, to scroll or zoom, but a finger can rest while another taps, and two taps can overlap. So none is taken from its control, and the sheet waits where it is, until one moves further than a tap on any of them could.
            finger.Last = point;
            if (Finger.Far(finger.Beside, point, scrolling.Max(f => f.Slop))) HandOver(scrolling);
            return;
        }
        if (finger != fingers[0])
        {
            if (dragging || !finger.Moved(point)) { finger.Last = point; return; }
            // The first one is resting, so this one moves the sheet.
            fingers.Remove(finger);
            fingers.Insert(0, finger);
        }
        if (!dragging)
        {
            var (x, y) = (point.X - finger.Start.X, point.Y - finger.Start.Y);
            var before = finger.Last;
            finger.Last = point;
            if (!finger.Moved(point)) return;
            if (finger.Scrollers.Count + finger.Pressed.Count > 0 && !OuroPanelRules.SheetDragLeads(dragSide, x, y))
            {
                // With nothing to scroll that way, a finger that wanders is still pressing the control it is on, and may yet drag the sheet.
                finger.Wandered = true;
                if (finger.Scrollers.Any(s => OuroPanelRules.SheetScrollTakes(x, s.HorizontalOffset, s.ScrollableWidth, finger.Slop) || OuroPanelRules.SheetScrollTakes(y, s.VerticalOffset, s.ScrollableHeight, finger.Slop))) HandOver(finger);
                return;
            }
            // After a wander the sheet moves from where the finger is now, or it would jump all the way there at once.
            if (finger.Wandered) finger.Start = before;
            // Only once it is a drag, so a tap still reaches what it lands on.
            dragging = true;
            if (!LetGo(finger) && !Frame.CapturePointer(e.Pointer)) { Forget(finger); return; }
        }
        finger.Last = point;
        var distance = OuroPanelRules.SheetDragDistance(dragSide, point.X - finger.Start.X, point.Y - finger.Start.Y);
        drag.X = dragSide == OuroSheetSide.Left ? -distance : dragSide == OuroSheetSide.Right ? distance : 0;
        drag.Y = dragSide == OuroSheetSide.Top ? -distance : dragSide == OuroSheetSide.Bottom ? distance : 0;
    }

    private void DragEnded(object sender, PointerRoutedEventArgs e)
    {
        if (Followed(e) is not { } finger) return;
        var point = e.GetCurrentPoint(this).Position;
        var extent = dragSide is OuroSheetSide.Top or OuroSheetSide.Bottom ? ActualHeight : ActualWidth;
        // What lifting does agrees with what the sheet shows, so a sheet that was put back stays.
        var pulledOut = OuroPanelRules.SheetShowsPulledOut(OuroPanelRules.SheetDragDistance(dragSide, point.X - finger.Start.X, point.Y - finger.Start.Y), extent);
        var dismiss = finger == fingers[0] && dragging && pulledOut && Side == dragSide && OuroPanelRules.SheetDragDismisses(dragSide, point.X - finger.Landed.X, point.Y - finger.Landed.Y, extent);
        Forget(finger);
        if (dismiss) Close(OuroCloseReason.Drag);
    }

    private void DragCanceled(object sender, PointerRoutedEventArgs e)
    {
        if (Followed(e) is { } finger) Forget(finger);
    }

    // A control loses its finger in every tap, and when another control is pressed and takes the focus. The finger is still down then, so only the loss of what holds it for the drag ends one.
    private void CaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (dragging && Followed(e) is { } finger && finger == fingers[0] && (ReferenceEquals(e.OriginalSource, Frame) || finger.Pressed.Count > 0 && ReferenceEquals(e.OriginalSource, finger.Source))) DragCanceled(sender, e);
    }

    // Takes a finger from the control it presses, for a drag or for the scroller. A control isn't told when it is made to let go: it would stay pressed, and take no touch after that. So what is under the finger inside the control holds it instead, and its loss reaches the control on the way up. A release before then, which the control would take for a tap, stops here.
    private static bool LetGo(Finger finger)
    {
        // Windows refuses a finger another element holds.
        foreach (var control in finger.Pressed) control.ReleasePointerCapture(finger.Pointer);
        if (finger.Pressed.Count == 0 || finger.Source is not { } held || !held.CapturePointer(finger.Pointer)) return false;
        var id = finger.Pointer.PointerId;
        void Lifted(object sender, PointerRoutedEventArgs e) => e.Handled |= e.Pointer.PointerId == id;
        void Lost(object sender, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerId != id) return;
            held.PointerReleased -= Lifted;
            held.PointerCaptureLost -= Lost;
        }
        held.PointerReleased += Lifted;
        held.PointerCaptureLost += Lost;
        return true;
    }

    // A finger that leaves before it is a drag isn't captured, so its release never arrives here.
    private void DragLeft(object sender, PointerRoutedEventArgs e)
    {
        if (Followed(e) is not { } finger || dragging && finger == fingers[0]) return;
        var point = e.GetCurrentPoint(Frame).Position;
        if (point.X < 0 || point.Y < 0 || point.X >= Frame.ActualWidth || point.Y >= Frame.ActualHeight) Forget(finger);
    }

    // Stops following a finger. Those still down can then move the sheet, from where they are.
    private void Forget(Finger finger)
    {
        var led = finger == fingers.FirstOrDefault();
        if (!fingers.Remove(finger)) return;
        if (led) Rest();
        if (finger.Scrollers.Count > 0 && !fingers.Any(f => ReferenceEquals(f.Source, finger.Source))) finger.Source!.ManipulationMode = ManipulationModes.System;
        if (!dragging) foreach (var resting in fingers) resting.Start = resting.Landed = resting.Last;
    }

    // Puts the sheet back where it rests.
    private void Rest()
    {
        dragging = false;
        Frame.ReleasePointerCaptures();
        drag.X = 0;
        drag.Y = 0;
    }

    private void ResetDrag()
    {
        while (fingers.Count > 0) Forget(fingers[0]);
        Rest();
    }

    // Beside the page it is no focus trap: Tab passes through its controls and on, and the panel itself is no stop.
    private void Held()
    {
        IsTabStop = Modal;
        TabFocusNavigation = Modal ? KeyboardNavigationMode.Cycle : KeyboardNavigationMode.Local;
        Refresh();
    }

    internal override (string, object?)[] Facts() => [("side", Side), ("modal", Modal), ("outsidePress", ClosesOnOutsidePress)];

    internal override void Place(FrameworkElement scrim, double hostWidth, double hostHeight)
    {
        var r = OuroUI.Theme.Radius;
        HorizontalAlignment = Side switch { OuroSheetSide.Left => HorizontalAlignment.Left, OuroSheetSide.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        VerticalAlignment = Side switch { OuroSheetSide.Top => VerticalAlignment.Top, OuroSheetSide.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        Corners = Side switch
        {
            OuroSheetSide.Top => new CornerRadius(0, 0, r, r),
            OuroSheetSide.Left => new CornerRadius(0, r, r, 0),
            OuroSheetSide.Right => new CornerRadius(r, 0, 0, r),
            _ => new CornerRadius(r, r, 0, 0),
        };
        Frame.MaxWidth = Side is OuroSheetSide.Left or OuroSheetSide.Right ? 384 : double.PositiveInfinity;
        Refresh();
    }
}

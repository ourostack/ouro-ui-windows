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
    private Pointer? pointer;
    private Point start;
    // Where the finger last was before it was a drag, and whether it went another way first.
    private Point last;
    private bool wandered;
    // A second finger that landed while the first could still be tapping.
    private Pointer? second;
    private Point secondStart;
    private OuroSheetSide dragSide;
    private readonly List<ScrollViewer> scrollers = [];
    private readonly List<UIElement> pressed = [];
    private UIElement? held;
    private bool dragging;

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
        if (pointer is not null)
        {
            if (second is null) Join(e);
            return;
        }
        scrollers.Clear();
        pressed.Clear();
        for (var node = e.OriginalSource as DependencyObject; node is not null && node != Frame; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ScrollViewer scroller) scrollers.Add(scroller);
            else if (OnlyTaps(node)) pressed.Add((UIElement)node);
            else if (KeepsTouch(node)) return;
        }
        // A control that only takes taps holds the finger it is pressed with and may still give it up; anything else that handled the press keeps it. A busy button
        // handles a press by ignoring it.
        if (e.Handled && !pressed.Any(c => c is OuroButton { IsBusy: true } || c.PointerCaptures?.Any(p => p.PointerId == e.Pointer.PointerId) == true)) return;
        dragSide = Side;
        if (scrollers.Count > 0)
        {
            if (!scrollers.All(s => OuroPanelRules.SheetScrollIsAtEdge(dragSide, s.HorizontalOffset, s.ScrollableWidth, s.VerticalOffset, s.ScrollableHeight))) return;
            // A scroller takes a finger before its first move arrives here, and at the press it has nothing to cancel yet, so the touch is kept from it until its direction is known.
            held = e.OriginalSource as UIElement;
            if (held is null) return;
            held.ManipulationMode = ManipulationModes.None;
        }
        pointer = e.Pointer;
        start = last = e.GetCurrentPoint(this).Position;
    }

    // Two fingers are the scroller's, to scroll or zoom, but two taps can overlap: each finger keeps what it presses until one of them moves.
    private void Join(PointerRoutedEventArgs e)
    {
        var scroll = scrollers.Any(s => s.ScrollableWidth > 0.5 || s.ScrollableHeight > 0.5 || s.ZoomMode == ZoomMode.Enabled);
        var controls = new List<UIElement>();
        for (var node = e.OriginalSource as DependencyObject; scroll && node is not null && node != Frame; node = VisualTreeHelper.GetParent(node))
        {
            if (OnlyTaps(node)) controls.Add((UIElement)node);
            else if (node is not ScrollViewer && KeepsTouch(node)) scroll = false;
        }
        if (!scroll) { ResetDrag(); return; }
        pressed.AddRange(controls);
        second = e.Pointer;
        secondStart = e.GetCurrentPoint(this).Position;
        if (dragging) HandOver();
    }

    // Gives the fingers to the scroller. Neither presses anything after that.
    private void HandOver()
    {
        Pointer[] fingers = [.. new[] { pointer, second }.OfType<Pointer>()];
        foreach (var finger in fingers) LetGo(finger);
        ResetDrag();
        foreach (var finger in fingers) TryStartDirectManipulation(finger);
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

    private void DragMoved(object sender, PointerRoutedEventArgs e)
    {
        var isSecond = second?.PointerId == e.Pointer.PointerId;
        if (!isSecond && pointer?.PointerId != e.Pointer.PointerId) return;
        if (Side != dragSide) { ResetDrag(); return; }
        var point = e.GetCurrentPoint(this).Position;
        var slop = OuroPanelRules.SheetDragSlop(pressed.Count > 0);
        if (second is not null)
        {
            var from = isSecond ? secondStart : start;
            if (Math.Max(Math.Abs(point.X - from.X), Math.Abs(point.Y - from.Y)) >= slop) HandOver();
            return;
        }
        if (!dragging)
        {
            var (x, y) = (point.X - start.X, point.Y - start.Y);
            var before = last;
            last = point;
            if (Math.Max(Math.Abs(x), Math.Abs(y)) < slop) return;
            if (scrollers.Count + pressed.Count > 0 && !OuroPanelRules.SheetDragLeads(dragSide, x, y))
            {
                // With nothing to scroll that way, a finger that wanders is still pressing the control it is on, and may yet drag the sheet.
                wandered = true;
                if (scrollers.Any(s => OuroPanelRules.SheetScrollTakes(x, s.HorizontalOffset, s.ScrollableWidth, slop) || OuroPanelRules.SheetScrollTakes(y, s.VerticalOffset, s.ScrollableHeight, slop))) HandOver();
                return;
            }
            // After a wander the sheet moves from where the finger is now, or it would jump all the way there at once.
            if (wandered) start = before;
            // Only once it is a drag, so a tap still reaches what it lands on.
            dragging = true;
            LetGo(e.Pointer);
            if (!Frame.CapturePointer(e.Pointer)) { ResetDrag(); return; }
        }
        var distance = OuroPanelRules.SheetDragDistance(dragSide, point.X - start.X, point.Y - start.Y);
        drag.X = dragSide == OuroSheetSide.Left ? -distance : dragSide == OuroSheetSide.Right ? distance : 0;
        drag.Y = dragSide == OuroSheetSide.Top ? -distance : dragSide == OuroSheetSide.Bottom ? distance : 0;
    }

    private void DragEnded(object sender, PointerRoutedEventArgs e)
    {
        if (second?.PointerId == e.Pointer.PointerId) second = null;
        if (pointer?.PointerId != e.Pointer.PointerId) return;
        var point = e.GetCurrentPoint(this).Position;
        var extent = dragSide is OuroSheetSide.Top or OuroSheetSide.Bottom ? ActualHeight : ActualWidth;
        var dismiss = dragging && Side == dragSide && OuroPanelRules.SheetDragDismisses(dragSide, point.X - start.X, point.Y - start.Y, extent);
        ResetDrag();
        if (dismiss) Close(OuroCloseReason.Drag);
    }

    private void DragCanceled(object sender, PointerRoutedEventArgs e)
    {
        // The scroller took the second finger, so it gets the first as well.
        if (second?.PointerId == e.Pointer.PointerId) HandOver();
        else if (pointer?.PointerId == e.Pointer.PointerId) ResetDrag();
    }

    // Once it is a drag, the control it started on losing the finger is the sheet's own doing.
    private void CaptureLost(object sender, PointerRoutedEventArgs e)
    {
        // The second finger's control lets go of it in an ordinary tap too.
        if (second?.PointerId != e.Pointer.PointerId && (!dragging || ReferenceEquals(e.OriginalSource, Frame))) DragCanceled(sender, e);
    }

    // Windows refuses a finger another element holds, and a control that has lost the finger isn't pressed when it lifts.
    private void LetGo(Pointer finger)
    {
        // A copy: losing the finger can end the touch, which empties the list.
        foreach (var control in pressed.ToArray()) control.ReleasePointerCapture(finger);
    }

    // A finger that leaves before it is a drag isn't captured, so its release never arrives here.
    private void DragLeft(object sender, PointerRoutedEventArgs e)
    {
        if (pointer?.PointerId != e.Pointer.PointerId || dragging) return;
        var point = e.GetCurrentPoint(Frame).Position;
        if (point.X < 0 || point.Y < 0 || point.X >= Frame.ActualWidth || point.Y >= Frame.ActualHeight) ResetDrag();
    }

    private void ResetDrag()
    {
        pointer = second = null;
        wandered = false;
        if (held is not null) held.ManipulationMode = ManipulationModes.System;
        held = null;
        dragging = false;
        scrollers.Clear();
        pressed.Clear();
        Frame.ReleasePointerCaptures();
        drag.X = 0;
        drag.Y = 0;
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

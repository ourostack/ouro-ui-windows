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
    private uint? pointer;
    private Point start;
    private OuroSheetSide dragSide;
    private readonly List<ScrollViewer> scrollers = [];
    private bool held;
    private bool dragging;

    public OuroSheet()
    {
        Frame.RenderTransform = drag;
        Frame.AddHandler(PointerPressedEvent, new PointerEventHandler(DragStarted), true);
        Frame.AddHandler(PointerMovedEvent, new PointerEventHandler(DragMoved), true);
        Frame.AddHandler(PointerReleasedEvent, new PointerEventHandler(DragEnded), true);
        Frame.AddHandler(PointerCanceledEvent, new PointerEventHandler(DragCanceled), true);
        Frame.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(DragCanceled), true);
        Unloaded += (_, _) => ResetDrag();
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
            ResetDrag();
            return;
        }
        if (e.Handled) return;
        scrollers.Clear();
        for (var node = e.OriginalSource as DependencyObject; node is not null && node != Frame; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ScrollViewer scroller) scrollers.Add(scroller);
            else if (KeepsTouch(node)) return;
        }
        pointer = e.Pointer.PointerId;
        start = e.GetCurrentPoint(this).Position;
        dragSide = Side;
        // A scroller takes a finger before its first move arrives here, so one with nowhere left to go gives it up at the press.
        if (scrollers.Count == 0) return;
        if (AtEdge()) held = (e.OriginalSource as UIElement)?.CancelDirectManipulations() == true;
        else pointer = null;
    }

    private bool AtEdge() => scrollers.All(s => OuroPanelRules.SheetScrollIsAtEdge(dragSide, s.HorizontalOffset, s.ScrollableWidth, s.VerticalOffset, s.ScrollableHeight));

    // Content that does something of its own with a touch: a control, text a person can select or follow, or anything they can drag.
    private static bool KeepsTouch(DependencyObject node) => node switch
    {
        ButtonBase or RangeBase or Thumb or SwipeControl or ScrollView or OuroSwipeActions or RichTextBlock => true,
        Control { IsTabStop: true, IsEnabled: true } => true,
        TextBlock text when text.IsTextSelectionEnabled || text.Inlines.Any(i => i is Hyperlink) => true,
        UIElement element => element.CanDrag || element.ManipulationMode != ManipulationModes.System,
        _ => false,
    };

    private void DragMoved(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        if (Side != dragSide) { ResetDrag(); return; }
        var point = e.GetCurrentPoint(this).Position;
        if (!dragging)
        {
            var (x, y) = (point.X - start.X, point.Y - start.Y);
            if (Math.Max(Math.Abs(x), Math.Abs(y)) < 3) return;
            if (scrollers.Count > 0 && !OuroPanelRules.SheetDragLeads(dragSide, x, y))
            {
                var scroll = held;
                ResetDrag();
                if (scroll) TryStartDirectManipulation(e.Pointer);
                return;
            }
            // Only once it is a drag, so a tap still reaches what it lands on.
            if (!Frame.CapturePointer(e.Pointer)) { ResetDrag(); return; }
            dragging = true;
        }
        var distance = OuroPanelRules.SheetDragDistance(dragSide, point.X - start.X, point.Y - start.Y);
        drag.X = dragSide == OuroSheetSide.Left ? -distance : dragSide == OuroSheetSide.Right ? distance : 0;
        drag.Y = dragSide == OuroSheetSide.Top ? -distance : dragSide == OuroSheetSide.Bottom ? distance : 0;
    }

    private void DragEnded(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        var point = e.GetCurrentPoint(this).Position;
        var extent = dragSide is OuroSheetSide.Top or OuroSheetSide.Bottom ? ActualHeight : ActualWidth;
        var dismiss = dragging && Side == dragSide && OuroPanelRules.SheetDragDismisses(dragSide, point.X - start.X, point.Y - start.Y, extent);
        ResetDrag();
        if (dismiss) Close(OuroCloseReason.Drag);
    }

    private void DragCanceled(object sender, PointerRoutedEventArgs e)
    {
        if (pointer == e.Pointer.PointerId) ResetDrag();
    }

    private void ResetDrag()
    {
        pointer = null;
        held = false;
        dragging = false;
        scrollers.Clear();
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

// Core's SwipeActions (vendor/core/components/swipe-actions.spec.json): a list row whose actions a swipe reveals, and the same actions in a menu always one
// press away, so a swipe is never the only way. UI Automation sees a Group named by the row's label, with a Button ("Actions for {label}") that opens a
// MenuFlyout; the swipe is a touch gesture only. It is our own, because WinUI's SwipeControl can't both reveal several actions and run the first on a long swipe
// ("Execute items should only have one item", microsoft-ui-xaml SwipeItems.cpp). It takes sideways drags as WinUI manipulations and leaves the rest to the system, so a list
// still scrolls under a finger that lands on a row; OuroSwipeRules says where the row goes. A chosen action that removes the row moves focus to the next row, or the one before
// when it was last.
using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.UI.Hx.Tokens;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace Ouro.UI.Windows;

/// <summary>A list row whose actions a swipe reveals; the same actions are always one press away in a menu.</summary>
public sealed partial class OuroSwipeActions : Control
{
    /// <summary>Core's metric, in effective pixels: the menu button's target.</summary>
    public const double MenuTarget = 44;

    private readonly Grid track = new() { Background = OuroUI.Brush(0), MinHeight = MenuTarget };
    private readonly ContentPresenter row = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
    // Over the row while a side is open, so a tap there closes it and never reaches what the row holds.
    private readonly Border shield = new() { Background = OuroUI.Brush(0), Visibility = Visibility.Collapsed };
    private readonly TranslateTransform moved = new();
    private readonly Strip before = new(true), after = new(false);
    private readonly Button button = new() { Width = MenuTarget, Height = MenuTarget, Padding = new Thickness(0), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
    private readonly FontIcon icon = new() { Glyph = "\uE712", FontSize = 16, FontFamily = new FontFamily("Segoe Fluent Icons"), IsTextScaleFactorEnabled = false };
    // The menu button's colours under a pointer and held down, in place of WinUI's own. Its template reads them once, so the brushes stay and their colours change.
    private readonly SolidColorBrush overFill = new(), downFill = new(), overInk = new();
    private Grid? root;
    private string label = "", actionsLabel = "", leading = "", trailing = "";
    private OuroTone tone = OuroTone.Secondary;
    private UIElement? content;
    private long painted;
    private bool touched, menuOpen;

    // Where the row is, in effective pixels from rest and above 0 toward the end, and which side it is open on or going to: -1 trailing, 1 leading, 0 neither.
    private double place;
    private int open;
    // The finger that has the row, and where the row was when it took it.
    private Pointer? finger;
    // What the finger came down on, which a button in the row holds on to until it lifts.
    private DependencyObject? under;
    private bool dragging, caught, lifted;
    private double taken;
    // The spring taking a released row to rest.
    private bool springing, flicked;
    private double from, target, speed;
    private readonly System.Diagnostics.Stopwatch clock = new();
    // What an open row listens to, to close: the top of its tree and every scroller it is in.
    private UIElement? top;
    private readonly List<ScrollViewer> scrollers = [];
    private readonly List<ScrollView> views = [];
    private readonly PointerEventHandler pressedElsewhere;
    private readonly KeyEventHandler escaped;

    public OuroSwipeActions()
    {
        DefaultStyleKey = typeof(OuroSwipeActions);
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        button.Content = icon;
        button.Resources["ButtonBackground"] = OuroUI.Brush(0);
        button.Resources["ButtonBackgroundPointerOver"] = overFill;
        button.Resources["ButtonBackgroundPressed"] = downFill;
        foreach (var part in new[] { "ButtonForeground", "ButtonBorderBrush" })
            foreach (var state in new[] { "PointerOver", "Pressed" })
                button.Resources[part + state] = overInk;
        button.Flyout = Menu();
        var context = Menu();
        track.ContextFlyout = context;
        // Lifting the finger that opened the menu is a right tap. WinUI's ScrollViewer takes focus on one nobody handled, and Escape would then miss the menu (#153).
        track.RightTapped += (_, e) => e.Handled |= context.IsOpen;
        track.RenderTransform = moved;
        track.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(button, 1);
        Grid.SetColumnSpan(shield, 2);
        track.Children.Add(row);
        track.Children.Add(button);
        track.Children.Add(shield);
        shield.Tapped += (_, _) => Settle(0);
        // TranslateX takes the sideways part of a drag; System leaves the rest, such as scrolling the list, to Windows.
        ManipulationMode = ManipulationModes.TranslateX | ManipulationModes.System;
        ManipulationStarted += (_, e) => Take(e);
        ManipulationDelta += (_, e) => Move(e);
        ManipulationCompleted += (_, e) => Release(e);
        pressedElsewhere = (_, e) => { if (!Holds(e.OriginalSource as DependencyObject)) Settle(0); };
        escaped = (_, e) =>
        {
            if (e.Key != global::Windows.System.VirtualKey.Escape) return;
            // This Escape closes the row only, not a dialog or a sheet the row sits in.
            e.Handled = true;
            Settle(0);
        };
        Unloaded += (_, _) => Rest();
        button.RegisterPropertyChangedCallback(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase.IsPressedProperty, (_, _) => Press());
        button.RegisterPropertyChangedCallback(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase.IsPointerOverProperty, (_, _) => Refresh());
        button.GotFocus += (_, _) =>
        {
            Show(true);
            // An open row can have its button past the edge, where focus would not be seen.
            if (open != 0 && !dragging) Settle(0);
        };
        button.LostFocus += (_, _) => Show(!touched);
        AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            // A second finger changes nothing for the one that has the row.
            if (dragging) return;
            touched = e.Pointer.PointerDeviceType == PointerDeviceType.Touch;
            Show(!touched);
            finger = e.Pointer;
            under = e.OriginalSource as DependencyObject;
            lifted = false;
            // A row still springing to rest stops under the finger, where it is.
            if (!touched || !springing) return;
            Hold();
            caught = true;
        }), true);
        // Only a tap, or a scroll: a caught row goes on to where it was going.
        AddHandler(PointerReleasedEvent, new PointerEventHandler((_, e) =>
        {
            if (e.Pointer.PointerId != finger?.PointerId) return;
            lifted = true;
            if (caught && !dragging) Settle(open);
        }), true);
        // Windows can take the finger away mid-drag, which is not a person letting go: the row goes back to where it was and nothing runs.
        AddHandler(PointerCanceledEvent, new PointerEventHandler((_, e) =>
        {
            if (e.Pointer.PointerId == finger?.PointerId && (caught || dragging)) Settle(open);
        }), true);
        // A lift ends the capture too, and so does the row taking the finger from a button inside it.
        AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, e) =>
        {
            if (e.Pointer.PointerId != finger?.PointerId) return;
            if (dragging ? !lifted && ReferenceEquals(e.OriginalSource, this) : caught) Settle(open);
        }), true);
        // The strips' widths follow the text size.
        OuroUI.Follow(this, Build);
        SizeChanged += (_, _) =>
        {
            if (open != 0) target = open * Opening(open);
            Put(open != 0 && !dragging && !springing ? target : place);
            Refresh();
        };
        row.SizeChanged += (_, _) => Refresh();
    }

    /// <summary>Raised when the actions menu opens, from the button or by a long press or right click on the row.</summary>
    public event EventHandler? MenuOpened;

    /// <summary>Raised when an action is chosen, by a press on an action a swipe revealed, a swipe past 60% of the row's width, which runs the side's first action, or from the menu, with its label. The app does what it names.</summary>
    public event EventHandler<string>? ActionInvoked;

    /// <summary>What the row is, such as a message's subject. It names the row and the actions button.</summary>
    public string Label
    {
        get => label;
        set { label = value; Refresh(); }
    }

    /// <summary>The name of the button that opens the actions menu. Default "Actions for {label}".</summary>
    public string ActionsLabel
    {
        get => actionsLabel;
        set { actionsLabel = value; Refresh(); }
    }

    /// <summary>The actions a swipe toward the end reveals, by label, such as "Pin, Mute"; the first is the primary one.</summary>
    public string Leading
    {
        get => leading;
        set { leading = value; Build(); }
    }

    /// <summary>The actions a swipe toward the start reveals, by label, such as "Delete, Archive"; the first is the primary one.</summary>
    public string Trailing
    {
        get => trailing;
        set { trailing = value; Build(); }
    }

    /// <summary>The colour behind each side's first action, the primary one, such as destructive for Delete. The other actions are secondary.</summary>
    public OuroTone Tone
    {
        get => tone;
        set { tone = value; Build(); }
    }

    /// <summary>The row the person sees at rest, usually an Item.</summary>
    public UIElement? Content
    {
        get => content;
        set
        {
            if (content is OuroItem old) old.UnregisterPropertyChangedCallback(Control.BackgroundProperty, painted);
            content = value;
            // The menu button sits on the row, so its end of the track takes the row's colour, hover and pressed shades included.
            if (value is OuroItem item) painted = item.RegisterPropertyChangedCallback(Control.BackgroundProperty, (_, _) => Track());
            row.Content = value;
            Track();
            Refresh();
            // A group draws its lines and its heading by what its rows hold.
            if (IsLoaded || Parent is not null) OuroUI.NotifyChanged();
        }
    }

    /// <summary>The name of the actions button.</summary>
    internal string ButtonName => OuroListRules.ActionsButtonName(label, actionsLabel);

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        root = GetTemplateChild("Root") as Grid;
        if (root is null) return;
        root.Children.Clear();
        root.Children.Add(before);
        root.Children.Add(after);
        root.Children.Add(track);
        Build();
    }

    // A row takes all the width it is offered, as a list's row does, even where its parent would shrink to fit it.
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return new(double.IsInfinity(availableSize.Width) ? size.Width : Math.Max(size.Width, availableSize.Width), size.Height);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroSwipeActionsAutomationPeer(this);

    private static FrameworkElement? FirstText(DependencyObject? node)
    {
        if (node is TextBlock) return (FrameworkElement)node;
        if (node is null) return null;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FirstText(VisualTreeHelper.GetChild(node, i)) is { } found) return found;
        return null;
    }

    private MenuFlyout Menu()
    {
        var menu = new MenuFlyout();
        menu.Opened += (_, _) => OuroFocus.KeepFromPage(XamlRoot);
        menu.Closed += (_, _) => menuOpen = false;
        menu.Opening += (_, _) =>
        {
            // The menu is now the way to the actions, and the press that opened it is not a swipe.
            menuOpen = true;
            Settle(0);
            Fill(menu);
            MenuOpened?.Invoke(this, EventArgs.Empty);
        };
        return menu;
    }

    private void Fill(MenuFlyout menu)
    {
        menu.Items.Clear();
        foreach (var action in OuroListRules.Actions(leading).Concat(OuroListRules.Actions(trailing)))
        {
            var item = new MenuFlyoutItem { Text = action };
            item.Click += (_, _) => Choose(action);
            menu.Items.Add(item);
        }
    }

    // The row's place is read before the app acts, because the app removes the row from its parent as it handles the action; once the menu has closed, focus goes to
    // the row that took its place.
    private void Choose(string action, FocusState how = FocusState.Keyboard)
    {
        var parent = Parent as Panel;
        var at = parent?.Children.IndexOf(this) ?? -1;
        ActionInvoked?.Invoke(this, action);
        if (parent is null || at < 0) return;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (parent.Children.Contains(this)) return;
            var next = OuroListRules.FocusAfterRemoval(at, parent.Children.Count);
            if (next < 0) return;
            (FocusManager.FindFirstFocusableElement(parent.Children[next]) as Control)?.Focus(how);
        });
    }

    private Strip Side(double at) => at > 0 ? before : after;

    private double Opening(int side) => OuroSwipeRules.Opening(Side(side).Natural, ActualWidth);

    // A choice closes the row, and tells the app what was chosen. It was a finger's, so the focus it moves draws no ring.
    // A closing row still shows its actions until it gets there, and they are no longer offered.
    private void Pick(int side, string action)
    {
        if (open != side) return;
        Settle(0);
        Choose(action, FocusState.Pointer);
    }

    private void Take(ManipulationStartedRoutedEventArgs e)
    {
        // A mouse's way to the actions is the menu button, and a finger that opened the menu is choosing from it.
        if (e.PointerDeviceType != PointerDeviceType.Touch || menuOpen)
        {
            e.Complete();
            return;
        }
        Hold();
        caught = false;
        dragging = true;
        taken = place;
        // The row takes the finger from what it was pressing, so a swipe that starts on a button in the row does not press it.
        // Windows refuses a finger another element holds, so whatever was pressed lets go of it first.
        if (finger is not null)
        {
            for (var node = under; node is not null && !ReferenceEquals(node, this); node = VisualTreeHelper.GetParent(node)) (node as UIElement)?.ReleasePointerCapture(finger);
            CapturePointer(finger);
        }
        e.Handled = true;
    }

    private void Move(ManipulationDeltaRoutedEventArgs e)
    {
        if (!dragging) return;
        e.Handled = true;
        var wanted = taken + Toward(e.Cumulative.Translation.X);
        Put(OuroSwipeRules.Follow(wanted, ActualWidth, Side(wanted).Count > 0));
    }

    private void Release(ManipulationCompletedRoutedEventArgs e)
    {
        if (!dragging) return;
        e.Handled = true;
        var at = Toward(e.Velocities.Linear.X);
        var side = Side(place);
        var flick = OuroSwipeRules.IsFlick(at);
        var release = OuroSwipeRules.Release(place, at, ActualWidth, OuroSwipeRules.Opening(side.Natural, ActualWidth), side.Count, taken);
        var primary = side.Primary;
        Settle(release == OuroSwipeRelease.Open ? Math.Sign(place) : 0, at, flick);
        if (release == OuroSwipeRelease.Run) Choose(primary, FocusState.Pointer);
    }

    // A manipulation is told in the window's direction; the row's own runs the other way when it reads from the right.
    private double Toward(double x) => FlowDirection == FlowDirection.RightToLeft ? -x : x;

    // Stops the spring where the row is, for a finger to take.
    private void Hold()
    {
        if (!springing) return;
        springing = false;
        CompositionTarget.Rendering -= Frame;
    }

    // Takes the row to rest, on a side or closed, from where it is and at the speed the finger left it. With Windows' animations off it is there at once.
    private void Settle(int side, double at = 0, bool flick = false)
    {
        Hold();
        caught = false;
        // What settles a row under a finger, such as Escape or a scroll, stops it following. The row still holds the finger until it lifts: Windows ends a drag before it
        // tells of the lift, which would press a button in the row if the row had let go.
        dragging = false;
        open = Side(side).Count == 0 ? 0 : side;
        Listen(open != 0);
        shield.Visibility = open != 0 ? Visibility.Visible : Visibility.Collapsed;
        target = open * Opening(open);
        if (place == target || !OuroUI.AnimationsEnabled || !IsLoaded)
        {
            Put(target);
            return;
        }
        (from, speed, flicked) = (place, at, flick);
        clock.Restart();
        springing = true;
        CompositionTarget.Rendering += Frame;
    }

    private void Frame(object? sender, object e)
    {
        var (now, at) = OuroSwipeRules.Spring(from, target, speed, clock.Elapsed.TotalMilliseconds, flicked);
        if (OuroSwipeRules.AtRest(now, target, at))
        {
            Hold();
            now = target;
        }
        Put(now);
    }

    // A row taken off the page stops where it is, and comes back closed.
    private void Rest()
    {
        dragging = false;
        Hold();
        open = 0;
        Listen(false);
        shield.Visibility = Visibility.Collapsed;
        Put(0);
    }

    // Draws the row at a place, with the actions on the side it uncovered. The edges are cut only while it is away from rest, so the button's focus ring is whole.
    private void Put(double at)
    {
        place = at;
        moved.X = at;
        if (root is null) return;
        root.Clip = at == 0 ? null : new RectangleGeometry { Rect = new(0, 0, root.ActualWidth, root.ActualHeight) };
        // Only under a finger: a side wide enough to rest open past 60% of a narrow row keeps all its actions.
        before.Reveal(Math.Max(at, 0), OuroSwipeRules.Opening(before.Natural, ActualWidth), dragging && OuroSwipeRules.Commits(at, ActualWidth, before.Count, taken));
        after.Reveal(Math.Max(-at, 0), OuroSwipeRules.Opening(after.Natural, ActualWidth), dragging && OuroSwipeRules.Commits(at, ActualWidth, after.Count, taken));
    }

    // An open row closes on a press outside it, on Escape and when a list it is in scrolls.
    private void Listen(bool on)
    {
        if (on == (top is not null)) return;
        if (!on)
        {
            top!.RemoveHandler(PointerPressedEvent, pressedElsewhere);
            top.RemoveHandler(PreviewKeyDownEvent, escaped);
            foreach (var scroller in scrollers) scroller.ViewChanging -= Scrolled;
            foreach (var view in views) view.ViewChanged -= Scrolled;
            scrollers.Clear();
            views.Clear();
            top = null;
            return;
        }
        for (DependencyObject? node = this; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement element) top = element;
            if (node is ScrollViewer scroller) scrollers.Add(scroller);
            if (node is ScrollView view) views.Add(view);
        }
        top!.AddHandler(PointerPressedEvent, pressedElsewhere, true);
        top.AddHandler(PreviewKeyDownEvent, escaped, true);
        foreach (var scroller in scrollers) scroller.ViewChanging += Scrolled;
        foreach (var view in views) view.ViewChanged += Scrolled;
    }

    private void Scrolled(object? sender, ScrollViewerViewChangingEventArgs e) => Settle(0);

    private void Scrolled(ScrollView sender, object e) => Settle(0);

    private bool Holds(DependencyObject? node)
    {
        for (; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, this)) return true;
        return false;
    }

    // Under touch the button is drawn clear and takes no taps, so it never covers the row; it stays in the UI Automation tree and keeps its tab stop.
    private void Show(bool shown)
    {
        button.Opacity = shown ? 1 : 0;
        button.IsHitTestVisible = shown;
    }

    private void Track()
    {
        var filled = !OuroUI.HighContrast && content is OuroItem { FillColors: not null };
        track.Background = filled ? ((OuroItem)content!).Background : OuroUI.Brush(0);
        track.CornerRadius = filled ? ((OuroItem)content!).CornerRadius : default;
    }

    private void Press()
    {
        button.CenterPoint = new Vector3((float)button.ActualWidth / 2, (float)button.ActualHeight / 2, 0);
        var s = button.IsPressed ? OuroUI.PressScale : 1f;
        button.ScaleTransition = OuroUI.AnimationsEnabled ? new Vector3Transition { Duration = TimeSpan.FromMilliseconds(OuroTokens.Duration.Press) } : null;
        button.Scale = new Vector3(s, s, 1);
    }

    private void Build()
    {
        if (root is null) return;
        var primary = OuroUI.Paint(this, tone, OuroVariant.Solid);
        var rest = OuroUI.Paint(this, OuroTone.Secondary, OuroVariant.Solid);
        before.Fill(OuroListRules.Actions(leading), primary, rest, action => Pick(1, action));
        after.Fill(OuroListRules.Actions(trailing), primary, rest, action => Pick(-1, action));
        // An open side whose actions the app took away closes.
        if (open != 0 && !dragging) Settle(Side(open).Count == 0 ? 0 : open);
        else Put(place);
        Refresh();
    }

    private void Refresh()
    {
        if (root is null) return;
        var p = OuroUI.SurfacePaint(this);
        var primary = OuroUI.Paint(this, tone, OuroVariant.Solid);
        MinHeight = MenuTarget;
        button.Background = OuroUI.Brush(0);
        // The menu button belongs to the row: in an app-filled one it is drawn in the words' colour, on no surface.
        OuroFillContext? inFill = !OuroUI.HighContrast && content is OuroItem { FillColors: { } fill } ? new OuroFillContext(fill, false) : OuroUI.FillContext(this);
        var (menuWords, menuBehind) = inFill is { } colors ? OuroPaint.FillFocus(colors.Colors, colors.Reversed) : (p.Muted, p.Behind);
        button.Foreground = OuroUI.Brush(menuWords);
        button.BorderBrush = OuroUI.Brush(menuWords);
        button.BorderThickness = new Thickness(inFill is not null && button.IsPointerOver ? 2 : 0);
        var hc = OuroUI.HighContrast;
        var over = hc ? OuroUI.System(UIElementType.Highlight) : inFill is not null ? 0 : OuroUI.Argb(OuroUI.Colors(this).Accent);
        var overWords = hc ? OuroUI.System(UIElementType.HighlightText) : inFill is not null ? menuWords : p.Text;
        overFill.Color = ((SolidColorBrush)OuroUI.Brush(over)).Color;
        downFill.Color = ((SolidColorBrush)OuroUI.Brush(over == 0 || hc ? over : OuroPaint.Mix(over, p.Text, OuroPaint.HoverStep))).Color;
        overInk.Color = ((SolidColorBrush)OuroUI.Brush(overWords)).Color;
        OuroUI.FillFocus(button, inFill);
        OuroNames.Set(button, ButtonName);
        var words = FirstText(content);
        OuroUI.Report(this, "", "swipe-actions",
            ("action", OuroPaint.Hex(primary.Label)), ("actionFill", OuroPaint.Hex(primary.Fill)), ("menu", OuroPaint.Hex(menuWords)), ("behind", OuroPaint.Hex(menuBehind)),
            ("tone", tone), ("actions", OuroListRules.Actions(leading).Count + OuroListRules.Actions(trailing).Count), ("button", ButtonName),
            ("pressScale", OuroUI.PressScale), ("trimmed", (words as TextBlock)?.IsTextTrimmed ?? false), ("textHeight", Math.Round(words?.ActualHeight ?? 0)));
    }
}

/// <summary>
/// One side's actions, drawn beside the row at its edge and uncovered as it moves: the first is outermost, and takes the whole space when a release would run it. They
/// are for a finger; UI Automation and the keyboard have the same actions in the menu.
/// </summary>
internal sealed partial class Strip : Grid
{
    private readonly bool leading;
    private readonly TranslateTransform shift = new();

    public Strip(bool leading)
    {
        this.leading = leading;
        HorizontalAlignment = leading ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        RenderTransform = shift;
        Visibility = Visibility.Collapsed;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    /// <summary>How many actions this side has.</summary>
    public int Count { get; private set; }

    /// <summary>The side's first action, the one a long swipe runs.</summary>
    public string Primary { get; private set; } = "";

    /// <summary>The width the actions want, which is how far the row opens where it has the room.</summary>
    public double Natural { get; private set; }

    public void Fill(IReadOnlyList<string> actions, OuroPaintResult primary, OuroPaintResult rest, Action<string> chosen)
    {
        Children.Clear();
        ColumnDefinitions.Clear();
        Count = actions.Count;
        Primary = Count == 0 ? "" : actions[0];
        Natural = 0;
        // In reading order, so the first is last on the trailing side.
        foreach (var action in leading ? actions : actions.Reverse())
        {
            var paint = action == Primary ? primary : rest;
            var words = new TextBlock { Text = action, Foreground = OuroUI.Brush(paint.Label), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
            AutomationProperties.SetAccessibilityView(words, AccessibilityView.Raw);
            var cell = new Border { Background = OuroUI.Brush(paint.Fill), Padding = new Thickness(12, 0, 12, 0), Child = words };
            // Measured on the page, with the font it inherits there.
            Children.Add(cell);
            words.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            var width = Math.Max(OuroSwipeRules.ActionWidth, Math.Ceiling(words.DesiredSize.Width) + 24);
            Natural += width;
            void Press(bool down)
            {
                words.CenterPoint = new Vector3((float)words.ActualWidth / 2, (float)words.ActualHeight / 2, 0);
                words.ScaleTransition = OuroUI.AnimationsEnabled ? new Vector3Transition { Duration = TimeSpan.FromMilliseconds(OuroTokens.Duration.Press) } : null;
                var s = down ? OuroUI.PressScale : 1f;
                words.Scale = new Vector3(s, s, 1);
            }
            cell.PointerPressed += (_, _) => Press(true);
            cell.PointerReleased += (_, _) => Press(false);
            cell.PointerExited += (_, _) => Press(false);
            cell.PointerCanceled += (_, _) => Press(false);
            cell.PointerCaptureLost += (_, _) => Press(false);
            cell.Tapped += (_, _) => chosen(action);
            SetColumn(cell, ColumnDefinitions.Count);
            ColumnDefinitions.Add(new() { Width = new GridLength(width, GridUnitType.Star) });
        }
    }

    /// <summary>Shows the actions, <paramref name="whole"/> wide, with <paramref name="shown"/> effective pixels of them uncovered; <paramref name="all"/> gives the first one the whole space.</summary>
    public void Reveal(double shown, double whole, bool all)
    {
        Visibility = shown > 0 && Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Visibility == Visibility.Collapsed) return;
        Width = Math.Max(whole, shown);
        shift.X = (Width - shown) * (leading ? -1 : 1);
        var first = leading ? 0 : Count - 1;
        for (var i = 0; i < Count; i++) Children[i].Opacity = all && i != first ? 0 : 1;
        SetColumn((FrameworkElement)Children[first], all ? 0 : first);
        SetColumnSpan((FrameworkElement)Children[first], all ? Count : 1);
    }
}

/// <summary>A swipe row to UI Automation: a Group named by its label, not a tab stop; its menu button is the one control inside.</summary>
public sealed partial class OuroSwipeActionsAutomationPeer(OuroSwipeActions owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(OuroSwipeActions);

    protected override string GetNameCore() => owner.Label;

    protected override bool IsKeyboardFocusableCore() => false;
}

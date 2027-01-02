using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using InputPane = global::Windows.UI.ViewManagement.InputPane;
using InputPaneInterop = global::Windows.UI.ViewManagement.InputPaneInterop;
using InputPaneVisibilityEventArgs = global::Windows.UI.ViewManagement.InputPaneVisibilityEventArgs;
using Point = global::Windows.Foundation.Point;
using VirtualKey = global::Windows.System.VirtualKey;
using VirtualKeyModifiers = global::Windows.System.VirtualKeyModifiers;

namespace Ouro.UI.Windows;

/// <summary>A whole app screen: a fixed title bar above content that scrolls, can be refreshed and can get more at its end, and a footer that stays at the bottom.</summary>
/// <remarks>
/// Where the footer goes is core's rule (<see cref="OuroScreenRules.PageFooterPlace"/>). Both ways are one tree, so a change from one to the
/// other keeps each control, its focus and a press in progress: while the footer stays, <c>scroll</c> scrolls what is above it; otherwise
/// <c>whole</c> scrolls them both, and <c>scroll</c> is as tall as what it holds.
/// </remarks>
public sealed partial class OuroPage : UserControl
{
    private readonly Grid layout = new();
    private readonly Border bar = new();
    private readonly Grid barContents = new();
    private readonly TextBlock title = new() { FontSize = 20, LineHeight = 26, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
    private readonly OuroHeading heading;
    private readonly ScrollViewer scroll = Scroller(true);
    private readonly ScrollViewer whole = Scroller(false);
    private readonly Grid rows = new();
    private readonly Grid foot = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel footer = new() { Spacing = 8, Margin = new Thickness(16, 8, 16, 8), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Stretch };
    // Over the footer's top edge, so it comes and goes without moving anything.
    private readonly Border footerLine = new() { Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly StackPanel children = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Border viewport = new();
    private readonly RefreshContainer pull = new() { IsTabStop = false };
    private readonly OuroButton refresh = new()
    {
        Label = "Refresh",
        Tone = OuroTone.Secondary,
        Variant = OuroVariant.Plain,
        IsSymbol = true,
        // Core's ring: 2 thick, 2 outside the button, and the bar shows in between.
        FocusVisualMargin = new Thickness(-4),
        FocusVisualPrimaryThickness = new Thickness(2),
        FocusVisualSecondaryThickness = new Thickness(0),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly FontIcon refreshIcon = new() { Glyph = "\uE72C", FontSize = 16, IsTextScaleFactorEnabled = true };
    private readonly TextBlock announcement = new()
    {
        Width = 1,
        Height = 1,
        Opacity = 0,
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };
    private readonly List<KeyboardAccelerator> refreshKeys = [];
    private string fill = "";
    private string refreshLabel = "Refresh";
    private string refreshingLabel = "Refreshing";
    private bool refreshable, refreshing, localRefreshing, hideTitle, gone, hasRoom = true, comingBack;
    private IReadOnlyList<(string Id, double Top)>? leftAt;
    private bool stays = true, placing, pullHeld;
    private double margin = 16, covered, seenHeight;
    private InputPane? keyboard;
    private ulong keyboardWindow;
    private bool asking, askAgain;
    private TaskCompletionSource? refreshCleared;

    public OuroPage()
    {
        OuroFocus.OnlyFromCode(this);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        bar.MinHeight = 44;
        // 4 above and below leaves room for the button's focus ring.
        barContents.Padding = new Thickness(16, 4, 16, 4);
        heading = new OuroHeading(title) { VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        Grid.SetColumnSpan(heading, 2);
        barContents.ColumnDefinitions.Add(new ColumnDefinition());
        barContents.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        barContents.Children.Add(heading);
        Grid.SetColumn(refresh, 1);
        refresh.Content = refreshIcon;
        AutomationProperties.SetAccessibilityView(refreshIcon, AccessibilityView.Raw);
        refresh.Click += async (_, _) => await RequestRefreshAsync(refresh.PressOrigin);
        barContents.Children.Add(refresh);
        announcement.HorizontalAlignment = HorizontalAlignment.Left;
        announcement.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetLiveSetting(announcement, AutomationLiveSetting.Polite);
        bar.Child = barContents;
        layout.Children.Add(bar);
        layout.Children.Add(announcement);

        held.Spacing = 16;
        StartMore();
        // A finger that lands between the rows or under the last one pulls too: what holds them fills the view, and has a background to touch.
        children.Background = OuroUI.Brush(0);
        scroll.SizeChanged += (_, _) => { FillView(); Overflow(); };
        children.SizeChanged += (_, _) =>
        {
            HoldPull();
            Overflow();
            // What it holds got shorter than the scroller, which goes back to its top once this layout ends. Place asks again after it.
            if (pullHeld) PlaceSoon();
        };
        // A finger that catches the page while it still moves. This hears it before WinUI's pull does, which asks as the finger lands.
        children.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => HoldPull()), true);
        scroll.ViewChanged += (_, _) => ShowLine();
        whole.ViewChanged += (_, e) => { if (!e.IsIntermediate) HoldPull(); };
        SizeChanged += (_, _) =>
        {
            AskKeyboard();
            PlaceSoon();
        };
        bar.SizeChanged += (_, _) => PlaceSoon();
        foot.SizeChanged += (_, _) => PlaceSoon();
        Loaded += (_, _) =>
        {
            AskKeyboard();
            PlaceSoon();
        };
        Unloaded += (_, _) =>
        {
            Covered = 0;
            AskKeyboard();
        };
        scroll.Content = children;
        pull.Content = scroll;
        pull.RefreshRequested += OnPullRefresh;
        rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.Children.Add(viewport);
        foot.Children.Add(footer);
        foot.Children.Add(footerLine);
        Grid.SetRow(foot, 1);
        rows.Children.Add(foot);
        whole.Content = rows;
        Grid.SetRow(whole, 1);
        layout.Children.Add(whole);
        Content = layout;
        // Without this, WinUI shows the keys in a tooltip over the whole page.
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        AddRefreshKey(VirtualKey.R, VirtualKeyModifiers.Control);
        AddRefreshKey(VirtualKey.F5, VirtualKeyModifiers.None);
        OuroUI.Follow(this, Refresh);
    }

    private static ScrollViewer Scroller(bool scrolls) => new()
    {
        IsTabStop = false,
        UseSystemFocusVisuals = true,
        HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollMode = scrolls ? ScrollMode.Enabled : ScrollMode.Disabled,
        VerticalScrollBarVisibility = scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    /// <summary>The title in the bar, and the page's level 1 heading. It names the page for assistive technology.</summary>
    public string Title { get => title.Text; set { title.Text = value; Refresh(); } }

    /// <summary>Whether the page has no bar, such as a step of an app's first run. <see cref="Title"/> still names it for assistive technology.</summary>
    public bool HideTitle { get => hideTitle; set { hideTitle = value; Refresh(); } }

    /// <summary>A colour of the app's own for the bar, as # and six hex digits. Anything else leaves the theme's.</summary>
    public string Fill { get => fill; set { fill = value ?? ""; Refresh(); } }

    /// <summary>Whether the page offers pull-to-refresh and a refresh button.</summary>
    public bool Refreshable { get => refreshable; set { refreshable = value; Refresh(); } }

    /// <summary>Whether the app is loading new content.</summary>
    public bool Refreshing { get => refreshing; set { refreshing = value; Refresh(); } }

    /// <summary>The refresh button's spoken name.</summary>
    public string RefreshLabel { get => refreshLabel; set { refreshLabel = string.IsNullOrEmpty(value) ? "Refresh" : value; Refresh(); } }

    /// <summary>The polite announcement while refreshing.</summary>
    public string RefreshingLabel { get => refreshingLabel; set { refreshingLabel = string.IsNullOrEmpty(value) ? "Refreshing" : value; Refresh(); } }

    /// <summary>Raised when a person asks for new content.</summary>
    public event EventHandler? RefreshRequested;

    internal Func<OuroPressOrigin, Task>? OnRefresh { get; set; }

    internal StackPanel ChildrenPanel => held;

    /// <summary>What stays at the bottom, from the top down. Call <see cref="FooterChanged"/> when it holds other things.</summary>
    internal StackPanel FooterPanel => footer;

    /// <summary>How much of the page's bottom the docked touch keyboard covers. Ouro Shop's footer check sets it, because a hosted machine has no touch keyboard.</summary>
    internal double Covered
    {
        get => covered;
        set
        {
            if (covered == value) return;
            covered = value;
            layout.Padding = new Thickness(0, 0, 0, value);
            PlaceSoon();
        }
    }

    // What scrolls now.
    private ScrollViewer Active => stays ? scroll : whole;

    internal bool IsBusy => localRefreshing || refreshing;

    private string nodeId = "";

    /// <summary>
    /// Another page has taken this one's place and is fading in over it, or this one is fading out: nobody can refresh it.
    /// </summary>
    internal bool Gone
    {
        get => gone;
        set
        {
            if (gone == value) return;
            gone = value;
            Refresh();
        }
    }

    /// <summary>
    /// Whether the page shows. One of two pages goes when there is room for one (<see cref="OuroTwoPages"/>): it keeps everything in it, and nobody
    /// can reach it or hear it.
    /// </summary>
    internal bool HasRoom
    {
        get => hasRoom;
        set
        {
            if (hasRoom == value) return;
            hasRoom = value;
            Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        }
    }

    /// <summary>Which page the refresh keys are for, when two show. Null for this one.</summary>
    internal Func<OuroPage, OuroPage>? KeysGoTo { get; set; }

    /// <summary>Remembers how far it is scrolled, by row, because it may come back at another width.</summary>
    internal void Leave(IEnumerable<(string Id, FrameworkElement Element)> parts)
    {
        // One that hasn't been put back yet still has the place it left with.
        if (!comingBack) leftAt = Places(parts);
    }

    /// <summary>Puts its footer, what a keyboard covers and its rows where they go, now that it shows again.</summary>
    internal void ComeBack(IEnumerable<(string Id, FrameworkElement Element)> parts)
    {
        AskKeyboard();
        Place();
        if (leftAt is null || comingBack) return;
        comingBack = true;
        // Where its rows are now is known once this layout ends: a page comes back inside SizeChanged, where UpdateLayout does nothing.
        LayoutUpdated += Once;
        InvalidateArrange();
        void Once(object? sender, object e)
        {
            LayoutUpdated -= Once;
            comingBack = false;
            if (!hasRoom) return;
            Keep(leftAt, id => parts.FirstOrDefault(p => p.Id == id).Element);
            leftAt = null;
        }
    }

    /// <summary>
    /// Gives the title the focus now and returns what has it: the title, or on a page with no bar the level 1 heading it holds (<paramref name="own"/>),
    /// or the page itself when it has none.
    /// </summary>
    internal Control TakeTitle(Func<OuroHeading?> own)
    {
        var to = hideTitle ? own() ?? (Control)this : heading;
        OuroFocus.Take(to);
        return to;
    }

    /// <summary>
    /// Gives the title the focus, so a screen reader says where the person is now; at once, or when the page is on the screen. A page with no
    /// bar gives it to the level 1 heading it holds (<paramref name="own"/>, asked for then), or to itself when it has none.
    /// </summary>
    internal void FocusTitle(Func<OuroHeading?> own, Func<bool> still)
    {
        void Take()
        {
            if (still()) TakeTitle(own);
        }
        Control shown = hideTitle ? this : heading;
        if (shown.IsLoaded)
        {
            Take();
            return;
        }
        RoutedEventHandler? once = null;
        once = (_, _) =>
        {
            shown.Loaded -= once;
            Take();
        };
        shown.Loaded += once;
    }

    internal void SetNodeId(string id)
    {
        nodeId = id;
        AutomationProperties.SetAutomationId(heading, $"screen.{id}.title");
        AutomationProperties.SetAutomationId(refresh, $"screen.{id}.refresh");
        AutomationProperties.SetAutomationId(announcement, $"screen.{id}.refresh-status");
        AutomationProperties.SetAutomationId(moreButton, $"screen.{id}.more");
        AutomationProperties.SetAutomationId(moreStatus, $"screen.{id}.more-status");
        NameViewport();
    }

    private void NameViewport()
    {
        if (nodeId.Length == 0) return;
        AutomationProperties.SetAutomationId(stays ? whole : scroll, "");
        AutomationProperties.SetAutomationId(Active, $"screen.{nodeId}.viewport");
    }

    internal void SetLayout(string value)
    {
        var inset = value != "edge";
        margin = inset ? 16 : 0;
        Inset();
        held.Spacing = inset ? 16 : 0;
        HoldPull();
        FillView();
    }

    // While the footer stays, what is above it fills its view. Otherwise it is as tall as it needs, and the footer comes after it.
    private void FillView() => children.MinHeight = stays ? scroll.ActualHeight : 0;

    // Padding, because WinUI's pull sets the offset of what the scroller holds to 0, and a margin would go with it.
    private void Inset() => children.Padding = new Thickness(margin, margin + (pullHeld ? 2 : 0), margin, margin);

    private double ContentHeight => children.ActualHeight - (pullHeld ? 2 : 0);

    internal void FooterChanged()
    {
        foot.Visibility = footer.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PlaceSoon();
    }

    // Once for everything that changed in one go, after layout and before the next frame.
    private void PlaceSoon()
    {
        if (placing) return;
        placing = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () =>
        {
            placing = false;
            Place();
        });
    }

    private void Place()
    {
        if (!IsLoaded) return;
        layout.UpdateLayout();
        var footed = foot.Visibility == Visibility.Visible;
        var next = !footed || OuroScreenRules.PageFooterPlace(new(ActualHeight, covered, hideTitle ? 0 : bar.ActualHeight, ContentHeight, foot.ActualHeight)).Stays;
        var focused = Active.ActualHeight == seenHeight && next == stays ? null : FocusInView();
        if (next != stays) Turn(next);
        layout.UpdateLayout();
        seenHeight = Active.ActualHeight;
        FillView();
        HoldPull();
        Overflow();
        ShowLine();
        // After the scroller has its place again, so this moves it only when what has focus would be out of view.
        if (focused is not null)
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                if (focused.IsLoaded && goingTo is null && !shows.Waits) focused.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            });
        LookSoon();
    }

    // The footer stops staying, or stays again. The page scrolls equally far either way (core's rule), so it keeps its place.
    private void Turn(bool next)
    {
        var was = Active;
        var at = was.VerticalOffset - (pullHeld && ReferenceEquals(was, scroll) ? 2 : 0);
        var hadFocus = was.FocusState != FocusState.Unfocused;
        stays = next;
        // A scroll to what show names starts again from the other scroller, once that one has its place.
        StopGoing();
        children.MinHeight = 0;
        ReleasePull();
        foreach (var (scroller, on) in new[] { (scroll, stays), (whole, !stays) })
        {
            scroller.VerticalScrollMode = on ? ScrollMode.Enabled : ScrollMode.Disabled;
            scroller.VerticalScrollBarVisibility = on ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        }
        NameViewport();
        layout.UpdateLayout();
        FillView();
        layout.UpdateLayout();
        Active.ChangeView(null, at, null, true);
        if (hadFocus)
        {
            Active.IsTabStop = true;
            Active.Focus(FocusState.Programmatic);
        }
    }

    // What has focus, when it is on this page and was in view before the page's height, its bar or its footer changed.
    private FrameworkElement? FocusInView()
    {
        if (XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not FrameworkElement focused || ReferenceEquals(focused, this) || ReferenceEquals(focused, scroll) || ReferenceEquals(focused, whole)) return null;
        var inFoot = OuroFocus.Holds(foot, focused);
        // A footer that stays is always in view.
        if (inFoot && stays) return focused;
        if ((inFoot ? focused.TransformToVisual(whole).TransformPoint(new Point(0, 0)).Y : Top(focused)) is not { } top) return null;
        return top + focused.ActualHeight > 0 && top < seenHeight ? focused : null;
    }

    // A line above the footer while there is more of the page under it.
    private void ShowLine() =>
        footerLine.Visibility = stays && foot.Visibility == Visibility.Visible && scroll.VerticalOffset < scroll.ScrollableHeight - 1 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Keeps a pull from refreshing while the page is scrolled down and its footer scrolls with it. WinUI's RefreshContainer asks the scroller
    /// inside it, which is at its top then, so that one goes 2 down, and 2 more above what it holds keep everything where it was.
    /// </summary>
    private void HoldPull()
    {
        var hold = refreshable && !stays && whole.VerticalOffset >= 1;
        if (!hold)
        {
            if (pullHeld) ReleasePull();
            return;
        }
        if (!pullHeld)
        {
            pullHeld = true;
            // As tall as what it holds, or it would stretch to the height it gives the scroller, and each would follow the other down.
            children.VerticalAlignment = VerticalAlignment.Top;
            Inset();
            children.UpdateLayout();
        }
        else if (scroll.VerticalOffset >= 1)
        {
            scroll.Height = ContentHeight;
            return;
        }
        scroll.Height = ContentHeight;
        scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        scroll.UpdateLayout();
        scroll.ChangeView(null, 2, null, true);
        scroll.UpdateLayout();
    }

    private void ReleasePull()
    {
        pullHeld = false;
        children.VerticalAlignment = VerticalAlignment.Stretch;
        Inset();
        scroll.Height = double.NaN;
        scroll.VerticalScrollBarVisibility = stays ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }

    // Windows' touch keyboard is another process. While the page waits for its answer, this thread goes on taking messages, and one that reaches
    // WinUI while it is raising an event closes the app: a finger held as the page loaded did. So it is asked in a turn of its own, never in an event.
    private void AskKeyboard()
    {
        askAgain = true;
        if (asking) return;
        asking = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () =>
        {
            try
            {
                // The page can load, leave or change size during the wait too.
                while (askAgain)
                {
                    askAgain = false;
                    HearKeyboard();
                }
            }
            // An edition of Windows without the touch keyboard, or a window that has closed: nothing covers the page.
            catch (COMException) { }
            finally { asking = false; }
        });
    }

    private void HearKeyboard()
    {
        var window = IsLoaded && XamlRoot?.ContentIslandEnvironment is { } island ? island.AppWindowId : default;
        if (keyboard is { } old && keyboardWindow != window.Value)
        {
            keyboard = null;
            old.Showing -= OnKeyboard;
            old.Hiding -= OnKeyboard;
        }
        if (window.Value == 0) return;
        if (keyboard is null)
        {
            var pane = InputPaneInterop.GetForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(window));
            (keyboard, keyboardWindow) = (pane, window.Value);
            pane.Showing += OnKeyboard;
            pane.Hiding += OnKeyboard;
        }
        if (!keyboard.Visible) return;
        var over = keyboard.OccludedRect;
        if (IsLoaded) Cover(over);
    }

    private void OnKeyboard(InputPane sender, InputPaneVisibilityEventArgs e)
    {
        // The page keeps what has focus in it in view itself, so Windows doesn't move the window for it. Anywhere else, such as in a dialog over the page, Windows does.
        if (DispatcherQueue.HasThreadAccess && OuroFocus.Within(this)) e.EnsuredFocusedElementInView = true;
        var over = e.OccludedRect;
        DispatcherQueue.TryEnqueue(() => { if (IsLoaded) Cover(over); });
    }

    // A keyboard that is away, or floats, covers nothing: its height is 0.
    private void Cover(global::Windows.Foundation.Rect over) =>
        Covered = over.Height <= 0 ? 0 : Math.Clamp(TransformToVisual(null).TransformPoint(new Point(0, ActualHeight)).Y - over.Y, 0, ActualHeight);

    /// <summary>
    /// Where each part in view is before new content arrives, from the one that crosses the top edge down; null when the person is at the
    /// very top, where they stay and see what is new.
    /// </summary>
    internal IReadOnlyList<(string Id, double Top)>? Places(IEnumerable<(string Id, FrameworkElement Element)> parts)
    {
        if (!IsLoaded || Active.VerticalOffset <= 1) return null;
        var places = new List<(string, double)>();
        foreach (var (id, element) in parts)
            if (Top(element) is { } top && top + element.ActualHeight > 0 && top < Active.ViewportHeight) places.Add((id, top));
        return places;
    }

    /// <summary>Scrolls so that the first of those parts that is still there is where it was.</summary>
    internal void Keep(IReadOnlyList<(string Id, double Top)>? places, Func<string, FrameworkElement?> find)
    {
        if (places is null) return;
        layout.UpdateLayout();
        foreach (var (id, was) in places)
        {
            if (find(id) is not { } element || Top(element) is not { } now) continue;
            var at = Active.VerticalOffset;
            double? to = Math.Abs(now - was) > 0.5 ? Math.Clamp(at + now - was, 0, Active.ScrollableHeight) : null;
            if (to is not null) Active.ChangeView(null, to, null, true);
            GoOnFrom(at, to);
            return;
        }
    }

    // Where a part's top is in the view, or null when the page doesn't hold it.
    private double? Top(FrameworkElement element)
    {
        for (var p = VisualTreeHelper.GetParent(element); p is not null; p = VisualTreeHelper.GetParent(p))
            if (ReferenceEquals(p, children)) return element.TransformToVisual(Active).TransformPoint(new Point(0, 0)).Y;
        return null;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroPageAutomationPeer(this);

    private async void OnPullRefresh(RefreshContainer sender, RefreshRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try { await RequestRefreshAsync(OuroPressOrigin.Pointer); }
        finally { deferral.Complete(); }
    }

    private async Task RequestRefreshAsync(OuroPressOrigin origin)
    {
        if (!refreshable || gone || IsBusy) return;
        localRefreshing = true;
        Refresh();
        try
        {
            RefreshRequested?.Invoke(this, EventArgs.Empty);
            if (OnRefresh is { } handler) await handler(origin);
            if (refreshing) await (refreshCleared ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
        finally
        {
            localRefreshing = false;
            Refresh();
        }
    }

    // Said once each time the page starts to get something; gone when it ends, so nothing reads an empty line.
    private void Announce(TextBlock line, string words)
    {
        if (line.Text == words) return;
        line.Text = words;
        line.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (words.Length > 0 && hasRoom && line.IsLoaded)
            FrameworkElementAutomationPeer.CreatePeerForElement(line)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Refresh()
    {
        if (refreshing) refreshCleared ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        else
        {
            refreshCleared?.TrySetResult();
            refreshCleared = null;
        }

        // A contrast theme's colours win over the app's own.
        OuroFillPaint? own = OuroUI.HighContrast ? null : OuroPaint.Fill(Fill);
        var theme = OuroUI.SurfacePaint(this);
        uint barFill = own?.Fill ?? OuroUI.Surface(this), words = own?.Words ?? theme.Text;
        layout.Background = OuroUI.Brush(OuroUI.Surface(this));
        foot.Background = OuroUI.Brush(OuroUI.Surface(this));
        footerLine.Background = OuroUI.Brush(theme.Line);
        bar.Visibility = hideTitle ? Visibility.Collapsed : Visibility.Visible;
        bar.Background = OuroUI.Brush(barFill);
        bar.BorderThickness = new Thickness(0, 0, 0, own is null ? 1 : 0);
        bar.BorderBrush = OuroUI.Brush(theme.Line);
        title.Foreground = OuroUI.Brush(words);
        // The same room on both sides, so the title is in the middle of the bar and never under the button.
        heading.Margin = Refreshable ? new Thickness(OuroButton.MinTarget + 8, 0, OuroButton.MinTarget + 8, 0) : new Thickness(0);
        refresh.Label = RefreshLabel;
        refresh.Visibility = Refreshable ? Visibility.Visible : Visibility.Collapsed;
        refresh.OnFill = own;
        refresh.IsBusy = IsBusy;
        refresh.FocusVisualPrimaryBrush = OuroUI.Brush(own?.Words ?? theme.Focus);
        refreshIcon.Opacity = IsBusy ? 0 : 1;
        foreach (var key in refreshKeys) key.IsEnabled = Refreshable && !gone && hasRoom;
        var button = OuroUI.Paint(refresh, refresh.Tone, refresh.Variant);
        if (Refreshable)
        {
            if (ReferenceEquals(viewport.Child, scroll)) viewport.Child = null;
            if (!ReferenceEquals(pull.Content, scroll)) pull.Content = scroll;
            if (!ReferenceEquals(viewport.Child, pull)) viewport.Child = pull;
        }
        else
        {
            if (ReferenceEquals(viewport.Child, pull)) viewport.Child = null;
            if (ReferenceEquals(pull.Content, scroll)) pull.Content = null;
            if (!ReferenceEquals(viewport.Child, scroll)) viewport.Child = scroll;
        }
        AutomationProperties.SetName(this, Title);
        AutomationProperties.SetName(heading, Title);
        Announce(announcement, IsBusy ? RefreshingLabel : "");
        RefreshMore();
        var (spinner, spinnerBehind) = moreButton.SpinnerPaint;
        var (line, inner) = MarkPaint;
        OuroUI.Report(this, IsBusy ? RefreshingLabel : "", "page",
            ("title", OuroPaint.Hex(words)), ("surface", OuroPaint.Hex(barFill)),
            ("button", OuroPaint.Hex(own?.Words ?? button.Label)), ("buttonBehind", OuroPaint.Hex(own?.Fill ?? button.Behind(barFill))),
            ("hideTitle", HideTitle), ("refreshable", Refreshable), ("refreshing", IsBusy), ("refreshLabel", RefreshLabel), ("refreshTarget", Math.Round(refresh.ActualHeight)), ("pressScale", OuroUI.PressScale),
            ("more", moreButton.Visibility == Visibility.Visible), ("moreLabel", moreButton.Label), ("loadingMore", asks.Busy), ("moreSpinner", OuroPaint.Hex(spinner)), ("moreBehind", OuroPaint.Hex(spinnerBehind)),
            ("marked", markedId), ("mark", OuroPaint.Hex(line)), ("markInner", OuroPaint.Hex(inner)),
            ("trimmed", title.IsTextTrimmed), ("textHeight", Math.Round(title.ActualHeight)));
        HoldPull();
        PlaceSoon();
    }

    private void AddRefreshKey(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += async (_, e) =>
        {
            e.Handled = true;
            await (KeysGoTo?.Invoke(this) ?? this).RequestRefreshAsync(OuroPressOrigin.Keyboard);
        };
        KeyboardAccelerators.Add(accelerator);
        refreshKeys.Add(accelerator);
    }

    private void Overflow()
    {
        // A page that is going has no Tab stops, and this runs again when it comes back.
        if (!IsLoaded || gone) return;
        var active = Active;
        var idle = stays ? whole : scroll;
        idle.IsTabStop = false;
        AutomationProperties.SetName(idle, "");
        AutomationProperties.SetAccessibilityView(idle, AccessibilityView.Raw);
        var over = active.ScrollableHeight > 1;
        var focused = active.FocusState != FocusState.Unfocused;
        var stop = over && (focused || OuroFocus.FirstToStay(children) is null);
        active.IsTabStop = stop;
        AutomationProperties.SetName(active, stop ? Title : "");
        AutomationProperties.SetAccessibilityView(active, over ? AccessibilityView.Content : AccessibilityView.Raw);
        if (focused && !stop)
            (OuroFocus.FirstToStay(children) ?? OuroFocus.FirstToStay(this))?.Focus(FocusState.Programmatic);
    }
}

/// <summary>The page to UI Automation: a Pane named by its title.</summary>
public sealed partial class OuroPageAutomationPeer(OuroPage owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

    protected override string GetClassNameCore() => nameof(OuroPage);
}

/// <summary>
/// A level 1 heading: the title in a page's bar, or one the page holds. A page that fades in gives it the focus once.
/// </summary>
internal sealed partial class OuroHeading : UserControl
{
    public OuroHeading(TextBlock words)
    {
        OuroFocus.OnlyFromCode(this);
        Content = words;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroHeadingAutomationPeer(this);
}

/// <summary>The heading to UI Automation: its words, as one Text with its heading level.</summary>
internal sealed partial class OuroHeadingAutomationPeer(OuroHeading owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

    protected override string GetClassNameCore() => nameof(TextBlock);

    protected override IList<AutomationPeer> GetChildrenCore() => [];
}

// The end of a page, which can get more, and something in the page brought into view and pointed out (core's page.spec.json: more, show and
// shown). When each may happen is in OuroScreenMore.cs; this draws it.
using System.Diagnostics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Hx.Tokens;
using Color = global::Windows.UI.Color;
using Point = global::Windows.Foundation.Point;
using VirtualKey = global::Windows.System.VirtualKey;

namespace Ouro.UI.Windows;

public sealed partial class OuroPage
{
    // How long the mark stays before it fades, in milliseconds, and how many frames a step may take to be drawn.
    private const int MarkStays = 2500, MostWaits = 30;
    private const float MarkLine = 3, MarkInner = 1;

    // What the page holds, above the button for more.
    private readonly StackPanel held = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly OuroButton moreButton = new()
    {
        Label = "Show more",
        Tone = OuroTone.Secondary,
        PrimarySpinner = true,
        HorizontalAlignment = HorizontalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock moreStatus = new() { Width = 1, Height = 1, Opacity = 0, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly OuroScreenMore asks = new();
    private readonly OuroScreenShow shows = new();
    private string loadingMoreLabel = "Loading more";
    private bool coveredByPart, looking, seen;
    // The button had focus as more came or the button went: what the page held until then, the last row first. Focus goes on from there.
    private IReadOnlyList<string>? focusAfter;
    private string[] order = [];
    private bool openEnd, intoLast;

    // A scroll to what show names. The page takes each step itself, so a place it didn't put itself is where the person took it, and nothing it began runs on.
    private double? goingTo;
    private double start, put, before, tall;
    private long began;
    private int waited;
    // What takes the focus now doesn't scroll the page.
    private bool quiet;
    // A field somebody types in asks for its caret to be in view whenever the page moves or is drawn again. Until they type on, what came into view stays.
    private bool typingWaits;

    // What is marked, and what draws it.
    private string markedId = "";
    private FrameworkElement? marked;
    private ShapeVisual? mark;
    private DispatcherQueueTimer? markEnds;
    private bool fading, kept;

    /// <summary>Tells the app that a person wants more; the origin is null when the page asks by itself. Says whether it counted.</summary>
    internal Func<OuroPressOrigin?, Task<bool>>? OnMore { get; set; }

    /// <summary>Tells the app that the page is done with what show named. Says whether it counted.</summary>
    internal Func<string, Task<bool>>? OnShown { get; set; }

    /// <summary>What draws a part of the newest tree.</summary>
    internal Func<string, FrameworkElement?> Find { get; set; } = _ => null;

    /// <summary>The level 1 heading the page holds itself, for one with no bar.</summary>
    internal Func<OuroHeading?> Own { get; set; } = () => null;

    /// <summary>It has something to bring into view, which takes the focus, so its title doesn't.</summary>
    internal bool Brings => shows.Waits;

    private void StartMore()
    {
        children.Children.Add(held);
        children.Children.Add(moreButton);
        moreButton.Click += async (_, _) => await AskMore(moreButton.PressOrigin);
        moreStatus.HorizontalAlignment = HorizontalAlignment.Left;
        moreStatus.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetLiveSetting(moreStatus, AutomationLiveSetting.Polite);
        layout.Children.Add(moreStatus);
        scroll.ViewChanged += (_, _) => LookSoon();
        whole.ViewChanged += (_, _) => LookSoon();
        // Before the scroller hears it, so that the page's own steps don't fight it.
        children.AddHandler(PointerWheelChangedEvent, new PointerEventHandler((_, _) => Interrupt()), true);
        children.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse) Interrupt();
        }), true);
        PreviewKeyDown += (_, e) =>
        {
            typingWaits = false;
            if (Scrolls(e.Key)) Interrupt();
        };
        GotFocus += (_, _) => typingWaits = false;
        children.BringIntoViewRequested += (_, e) => { if (quiet || typingWaits) e.Handled = true; };
        children.SizeChanged += (_, _) => LookSoon();
        // What the page is in, such as a tab, can show again with no event of its own.
        LayoutUpdated += (_, _) =>
        {
            var now = (asks.MayAsk || shows.Waits || shows.SayAgain) && Free;
            if (now && !seen) LookSoon();
            seen = now;
        };
        Unloaded += (_, _) =>
        {
            StopGoing();
            Unmark();
        };
    }

    /// <summary>
    /// What the newest tree says about more at the end. <paramref name="ids"/> is everything the page holds without its footer, the last row first and
    /// then from the end up; <paramref name="endsOpen"/> says that the last row is a group with nothing in it, which more can come into. <paramref name="isCovered"/> says that something covers the page.
    /// </summary>
    internal void SetMore(string says, string label, string loading, string[] ids, bool endsOpen, bool isCovered)
    {
        var busy = asks.Busy;
        asks.Set(says, ids.Length > 0 ? ids[0] : null);
        moreButton.Label = label.Length > 0 ? label : "Show more";
        (loadingMoreLabel, coveredByPart) = (loading.Length > 0 ? loading : "Loading more", isCovered);
        if (focusAfter is null && (busy || !asks.Offers) && moreButton.Visibility == Visibility.Visible && OuroFocus.Within(moreButton)) (focusAfter, intoLast) = (order, openEnd);
        if (focusAfter is not null) DispatcherQueue.TryEnqueue(FocusGoesOn);
        (order, openEnd) = (ids, endsOpen);
        Refresh();
    }

    /// <summary>What the newest tree wants in view; empty for nothing.</summary>
    internal void SetShow(string id)
    {
        var ask = shows.Ask;
        shows.Set(id);
        if (ask != shows.Ask && goingTo is not null)
            StopGoing();
        // Drawn again, so the mark goes on it where it is now.
        if (marked is not null && Find(markedId) is var now && !ReferenceEquals(now, marked))
        {
            if (now is null || fading) Unmark();
            else PutMark(now);
        }
        LookSoon();
    }

    // The page shows, and nothing is over it.
    private bool Free
    {
        get
        {
            if (!IsLoaded || !hasRoom || gone || coveredByPart || Active.ViewportHeight <= 0) return false;
            for (DependencyObject? p = this; p is not null; p = VisualTreeHelper.GetParent(p))
                if (p is UIElement { Visibility: Visibility.Collapsed }) return false;
            return true;
        }
    }

    // Once for everything that changed in one go, and after the footer has its place, because that says what is in view.
    private void LookSoon()
    {
        if (looking) return;
        looking = DispatcherQueue.TryEnqueue(() =>
        {
            looking = false;
            // Place asks again when it is done.
            if (placing || !Free) return;
            Bring();
            if (asks.MayAsk && Left < Active.ViewportHeight) Answer(AskMore(null));
        });
    }

    // How much of the page is below what shows, without the footer.
    private double Left => Active.ScrollableHeight - Active.VerticalOffset - (stays ? 0 : foot.ActualHeight);

    private async Task AskMore(OuroPressOrigin? by)
    {
        if (gone || OnMore is not { } tell || !asks.Start(itself: by is null)) return;
        Refresh();
        var counted = true;
        try { counted = await tell(by); }
        finally
        {
            asks.End(counted, by is null);
            Refresh();
        }
    }

    private void RefreshMore()
    {
        // The theme's margins are around it in both layouts: with inset the page's own are there already.
        moreButton.Margin = margin > 0 ? new Thickness(0, held.Children.Count > 0 ? 16 : 0, 0, 0) : new Thickness(16);
        moreButton.Visibility = asks.Offers || focusAfter is not null ? Visibility.Visible : Visibility.Collapsed;
        moreButton.IsBusy = asks.Busy;
        Announce(moreStatus, asks.Busy ? loadingMoreLabel : "");
        PaintMark();
    }

    // To the first thing a person can use after what was the last row. With nothing there it stays, or once the button has gone, it goes to the last thing
    // they can use in the page, or to its title.
    private void FocusGoesOn()
    {
        if (focusAfter is not { } after) return;
        // Gone, or the person has moved on.
        if (!IsLoaded || gone || !OuroFocus.Within(moreButton))
        {
            Done();
            return;
        }
        layout.UpdateLayout();
        var from = after.Select(Find).FirstOrDefault(e => e is not null && OuroFocus.Holds(held, e));
        var to = from is null ? OuroFocus.FirstToStay(held) : (intoLast && ReferenceEquals(from, Find(after[0])) ? OuroFocus.FirstToStay(from) : null) ?? After(from);
        if (to is null && !asks.Offers) to = FocusManager.FindLastFocusableElement(held) as Control;
        if (to is null)
        {
            if (!asks.Offers) TakeTitle(Own);
            Done();
            return;
        }
        // New to the page, and it can't take the focus until it has loaded.
        if (!to.IsLoaded)
        {
            RoutedEventHandler? once = null;
            once = (_, _) =>
            {
                to.Loaded -= once;
                FocusGoesOn();
            };
            to.Loaded += once;
            return;
        }
        // Nothing moves for it while the person can see some of it.
        if (Top(to) is { } top && top + to.ActualHeight > 0 && top + Math.Min(to.ActualHeight, OuroButton.MinTarget / 2) <= Active.ViewportHeight) Quietly();
        to.Focus(moreButton.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic);
        Done();

        void Done()
        {
            focusAfter = null;
            Refresh();
        }
    }

    // The first control after the element, in the order the page holds them.
    private Control? After(FrameworkElement element)
    {
        for (DependencyObject at = element; !ReferenceEquals(at, held) && VisualTreeHelper.GetParent(at) is { } parent; at = parent)
        {
            var past = false;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (past && child is UIElement next && OuroFocus.FirstToStay(next) is { } found) return found;
                past |= ReferenceEquals(child, at);
            }
        }
        return null;
    }

    private void Quietly()
    {
        quiet = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => quiet = false);
    }

    private void Bring()
    {
        if (shows.SayAgain) Answer(Say());
        if (!shows.Waits || goingTo is not null || Find(shows.Id) is not { } part) return;
        if (!part.IsLoaded)
        {
            RoutedEventHandler? once = null;
            once = (_, _) =>
            {
                part.Loaded -= once;
                LookSoon();
            };
            part.Loaded += once;
            return;
        }
        layout.UpdateLayout();
        typingWaits = IsTyping(Focused());
        if (PlaceFor(part) is { } to) Go(to);
        else Arrive(part);
    }

    // Where the page scrolls to for the part: its middle in the middle, or its top at the top when it is taller than that. Null when it is there already,
    // or in view before the page has started; one that comes into view on the way still goes to the middle.
    private double? PlaceFor(FrameworkElement part, bool onItsWay = false)
    {
        if (stays && OuroFocus.Holds(foot, part)) return null;
        double top = part.TransformToVisual(Active).TransformPoint(new Point(0, 0)).Y, height = part.ActualHeight, room = Active.ViewportHeight;
        if (!onItsWay && top >= -0.5 && top + height <= room + 0.5) return null;
        var to = Math.Clamp(Active.VerticalOffset + top - Math.Max(0, (room - height) / 2), 0, Active.ScrollableHeight);
        return Math.Abs(to - Active.VerticalOffset) < 1 ? null : to;
    }

    private void Go(double to)
    {
        var at = Active.VerticalOffset;
        (goingTo, start, put, before, tall, began, waited, kept) = (to, at, at, at, Active.ScrollableHeight, Stopwatch.GetTimestamp(), 0, false);
        CompositionTarget.Rendering -= Step;
        CompositionTarget.Rendering += Step;
    }

    private void Step(object? sender, object e)
    {
        if (goingTo is not { } to) return;
        if (!Free || Find(shows.Id) is not { IsLoaded: true } part)
        {
            // It goes on once the page is free again.
            StopGoing();
            return;
        }
        var at = Active.VerticalOffset;
        if (kept)
        {
            // The page's own move shows a frame or so later.
            if (Math.Abs(at - put) >= 1 && ++waited <= MostWaits) return;
            layout.UpdateLayout();
            if (Elsewhere(at)) Interrupt();
            else GoOn();
            return;
        }
        if (Math.Abs(Active.ScrollableHeight - tall) >= 1)
        {
            // The page is another height now, so the part may be somewhere else.
            layout.UpdateLayout();
            if (Elsewhere(at)) Interrupt();
            else GoOn();
            return;
        }
        if (Math.Abs(at - put) >= 1)
        {
            // The step before isn't drawn yet, or the person took the page elsewhere.
            if (Math.Abs(at - before) >= 1 || ++waited > MostWaits) Interrupt();
            return;
        }
        if (Math.Abs(at - to) < 1)
        {
            GoOn();
            return;
        }
        var t = OuroUI.AnimationsEnabled ? Math.Min(1, Stopwatch.GetElapsedTime(began).TotalMilliseconds / OuroTokens.Duration.Slow) : 1;
        var ease = OuroTokens.Ease.Out;
        (before, put, waited) = (at, t < 1 ? start + (to - start) * OuroScreenPages.Ease(t, ease.X1, ease.Y1, ease.X2, ease.Y2) : to, 0);
        Active.ChangeView(null, put, null, true);

        void GoOn()
        {
            if (PlaceFor(part, onItsWay: true) is { } next) Go(next);
            else Arrive(part);
        }
    }

    // The page itself moves on the way, to keep what is in view in its place for a new tree, so it goes on from there once it has.
    private void GoOnFrom(double at, double? offset)
    {
        // When somebody else moved it, the next step sees that. The app isn't told in the middle of its own new tree.
        if (goingTo is not null && !Elsewhere(at)) (before, put, waited, kept) = (at, offset ?? put, 0, true);
    }

    // Somebody else took it there. A page that got shorter than where it was is at its new end instead.
    private bool Elsewhere(double at) => Math.Abs(at - put) >= 1 && Math.Abs(at - before) >= 1 && at < Active.ScrollableHeight - 1;

    private void StopGoing()
    {
        goingTo = null;
        CompositionTarget.Rendering -= Step;
    }

    // The person scrolls: the page's own scroll ends, and what it was going to is marked where it is.
    private void Interrupt()
    {
        if (goingTo is null) return;
        StopGoing();
        if (Find(shows.Id) is { } part) Mark(part);
        // A page that has just taken another's place still needs the focus.
        if (Focused() is not { } focused || OnPageThatWent(focused)) TakeTitle(Own);
        Answer(Say());
    }

    private bool Scrolls(VirtualKey key) => goingTo is not null && key switch
    {
        VirtualKey.PageUp or VirtualKey.PageDown => true,
        VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End or VirtualKey.Space => !IsTyping(Focused()),
        _ => false,
    };

    private void Arrive(FrameworkElement part)
    {
        StopGoing();
        Mark(part);
        GiveFocus(part);
        Answer(Say());
    }

    // What the app throws reaches it as a Click handler's would.
    private static async void Answer(Task told) => await told;

    private async Task Say()
    {
        var id = shows.Id;
        var ask = shows.Say();
        var counted = true;
        try { if (OnShown is { } tell) counted = await tell(id); }
        finally
        {
            shows.Said(ask, counted);
            LookSoon();
        }
    }

    private DependencyObject? Focused() => XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;

    private static bool OnPageThatWent(DependencyObject part)
    {
        for (DependencyObject? p = part; p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is OuroPage { Gone: true }) return true;
        return false;
    }

    private static bool IsTyping(DependencyObject? focused) =>
        focused is TextBox { IsReadOnly: false } or PasswordBox or RichEditBox { IsReadOnly: false } && !OnPageThatWent(focused);

    // Narrator goes to what is shown, and the keyboard to the first thing in it that can be used. Somebody who is typing stays where they are and hears of it.
    private void GiveFocus(FrameworkElement part)
    {
        var focused = Focused();
        if (IsTyping(focused))
        {
            if (Words(part) is { Length: > 0 } words)
                FrameworkElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, words, "ouro-page-shown");
            return;
        }
        Quietly();
        var use = part is OuroHeading ? null : OuroFocus.FirstToStay(part);
        if (use is not null) use.Focus(focused is UIElement { FocusState: FocusState.Keyboard } ? FocusState.Keyboard : FocusState.Programmatic);
        else OuroFocus.TakeOnce(part, Overflow);
        if (ReferenceEquals(use, part)) return;
        // After WinUI's own focus event, which names what has the keyboard.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => FirstPeer(part)?.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged));
    }

    // A Stack is nothing to UI Automation, so the first thing in it stands for it.
    private static AutomationPeer? FirstPeer(DependencyObject part)
    {
        if (part is UIElement element && FrameworkElementAutomationPeer.CreatePeerForElement(element) is { } peer) return peer;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            if (FirstPeer(VisualTreeHelper.GetChild(part, i)) is { } inner) return inner;
        return null;
    }

    private static string Words(DependencyObject part)
    {
        if (part is UIElement element && FrameworkElementAutomationPeer.CreatePeerForElement(element)?.GetName() is { Length: > 0 } name) return name;
        if (part is TextBlock line) return line.Text;
        return string.Join(" ", Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(part)).Select(i => Words(VisualTreeHelper.GetChild(part, i))).Where(w => w.Length > 0));
    }

    private void Mark(FrameworkElement part)
    {
        Unmark();
        markedId = shows.Id;
        PutMark(part);
        markEnds = DispatcherQueue.CreateTimer();
        markEnds.Interval = TimeSpan.FromMilliseconds(MarkStays);
        markEnds.IsRepeating = false;
        markEnds.Tick += (_, _) => FadeMark();
        markEnds.Start();
        Refresh();
    }

    // Drawn over the part with Composition, so it takes no room, moves with the part and is nothing to UI Automation.
    private void PutMark(FrameworkElement part)
    {
        TakeMark();
        marked = part;
        mark = ElementCompositionPreview.GetElementVisual(part).Compositor.CreateShapeVisual();
        ElementCompositionPreview.SetElementChildVisual(part, mark);
        part.SizeChanged += OnMarkedSize;
        PaintMark();
    }

    private void OnMarkedSize(object sender, SizeChangedEventArgs e) => PaintMark();

    private (uint Line, uint Inner) MarkPaint => (OuroUI.SurfacePaint(this).Checked, OuroUI.Surface(this));

    private void PaintMark()
    {
        if (mark is not { } visual || marked is not { } part) return;
        var compositor = visual.Compositor;
        var (width, height) = ((float)part.ActualWidth, (float)part.ActualHeight);
        var radius = (float)(part switch { Control c => c.CornerRadius, Border b => b.CornerRadius, StackPanel s => s.CornerRadius, _ => default }).TopLeft;
        var (line, inner) = MarkPaint;
        visual.Size = new(width, height);
        visual.Shapes.Clear();
        Ring(0, MarkLine, line);
        Ring(MarkLine, MarkInner, inner);

        void Ring(float inset, float thick, uint colour)
        {
            var by = inset + thick / 2;
            if (width <= by * 2 || height <= by * 2) return;
            var shape = compositor.CreateRoundedRectangleGeometry();
            shape.Offset = new(by, by);
            shape.Size = new(width - by * 2, height - by * 2);
            shape.CornerRadius = new(Math.Max(0, radius - by));
            var drawn = compositor.CreateSpriteShape(shape);
            drawn.StrokeThickness = thick;
            drawn.StrokeBrush = compositor.CreateColorBrush(Color.FromArgb(255, (byte)(colour >> 16), (byte)(colour >> 8), (byte)colour));
            visual.Shapes.Add(drawn);
        }
    }

    private void FadeMark()
    {
        if (mark is not { } fades || !OuroUI.AnimationsEnabled)
        {
            Unmark();
            return;
        }
        fading = true;
        var compositor = fades.Compositor;
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        var clear = compositor.CreateScalarKeyFrameAnimation();
        clear.InsertKeyFrame(1, 0);
        clear.Duration = TimeSpan.FromMilliseconds(OuroTokens.Duration.Slow);
        fades.StartAnimation("Opacity", clear);
        batch.Completed += (_, _) => { if (ReferenceEquals(mark, fades)) Unmark(); };
        batch.End();
    }

    private void Unmark()
    {
        markEnds?.Stop();
        var had = marked is not null;
        TakeMark();
        (markedId, fading) = ("", false);
        if (had) Refresh();
    }

    private void TakeMark()
    {
        if (marked is not null)
        {
            marked.SizeChanged -= OnMarkedSize;
            ElementCompositionPreview.SetElementChildVisual(marked, null);
        }
        (marked, mark) = (null, null);
    }
}

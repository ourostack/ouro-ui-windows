using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Point = global::Windows.Foundation.Point;
using VirtualKey = global::Windows.System.VirtualKey;
using VirtualKeyModifiers = global::Windows.System.VirtualKeyModifiers;

namespace Ouro.UI.Windows;

/// <summary>A whole app screen: a fixed title bar above content that scrolls and can be refreshed.</summary>
public sealed partial class OuroPage : UserControl
{
    private readonly Grid layout = new();
    private readonly Border bar = new();
    private readonly Grid barContents = new();
    private readonly TextBlock title = new() { FontSize = 20, LineHeight = 26, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
    private readonly OuroPageTitle heading;
    private readonly ScrollViewer scroll = new()
    {
        IsTabStop = false,
        UseSystemFocusVisuals = true,
        HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollMode = ScrollMode.Enabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
    };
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
    private bool refreshable, refreshing, localRefreshing, gone;
    private TaskCompletionSource? refreshCleared;

    public OuroPage()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        bar.MinHeight = 44;
        // 4 above and below leaves room for the button's focus ring.
        barContents.Padding = new Thickness(16, 4, 16, 4);
        heading = new OuroPageTitle(title) { VerticalAlignment = VerticalAlignment.Center };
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
        barContents.Children.Add(announcement);
        bar.Child = barContents;
        layout.Children.Add(bar);

        children.Spacing = 16;
        // A finger that lands between the rows or under the last one pulls too: what holds them fills the view, and has a background to touch.
        children.Background = OuroUI.Brush(0);
        scroll.SizeChanged += (_, _) => { FillView(); Overflow(); };
        children.SizeChanged += (_, _) => Overflow();
        Loaded += (_, _) => DispatcherQueue.TryEnqueue(Overflow);
        scroll.Content = children;
        pull.Content = scroll;
        pull.RefreshRequested += OnPullRefresh;
        Grid.SetRow(viewport, 1);
        layout.Children.Add(viewport);
        Content = layout;
        // Without this, WinUI shows the keys in a tooltip over the whole page.
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        AddRefreshKey(VirtualKey.R, VirtualKeyModifiers.Control);
        AddRefreshKey(VirtualKey.F5, VirtualKeyModifiers.None);
        OuroUI.Follow(this, Refresh);
    }

    /// <summary>The title in the bar, and the page's level 1 heading.</summary>
    public string Title { get => title.Text; set { title.Text = value; Refresh(); } }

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

    internal StackPanel ChildrenPanel => children;

    internal bool IsBusy => localRefreshing || refreshing;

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

    /// <summary>Gives the title the focus, so a screen reader says where the person is now; at once, or when the page is on the screen.</summary>
    internal void FocusTitle(Func<bool> still)
    {
        void Take()
        {
            if (still()) heading.Take();
        }
        if (heading.IsLoaded)
        {
            Take();
            return;
        }
        RoutedEventHandler? once = null;
        once = (_, _) =>
        {
            heading.Loaded -= once;
            Take();
        };
        heading.Loaded += once;
    }

    internal void SetNodeId(string id)
    {
        AutomationProperties.SetAutomationId(heading, $"screen.{id}.title");
        AutomationProperties.SetAutomationId(refresh, $"screen.{id}.refresh");
        AutomationProperties.SetAutomationId(announcement, $"screen.{id}.refresh-status");
        AutomationProperties.SetAutomationId(scroll, $"screen.{id}.viewport");
    }

    internal void SetLayout(string value)
    {
        var inset = value != "edge";
        children.Margin = inset ? new Thickness(16) : new Thickness(0);
        children.Spacing = inset ? 16 : 0;
        FillView();
    }

    private void FillView() => children.MinHeight = Math.Max(0, scroll.ActualHeight - children.Margin.Top - children.Margin.Bottom);

    /// <summary>
    /// Where each part in view is before new content arrives, from the one that crosses the top edge down; null when the person is at the
    /// very top, where they stay and see what is new.
    /// </summary>
    internal IReadOnlyList<(string Id, double Top)>? Places(IEnumerable<(string Id, FrameworkElement Element)> parts)
    {
        if (!IsLoaded || scroll.VerticalOffset <= 1) return null;
        var places = new List<(string, double)>();
        foreach (var (id, element) in parts)
            if (Top(element) is { } top && top + element.ActualHeight > 0 && top < scroll.ViewportHeight) places.Add((id, top));
        return places;
    }

    /// <summary>Scrolls so that the first of those parts that is still there is where it was.</summary>
    internal void Keep(IReadOnlyList<(string Id, double Top)>? places, Func<string, FrameworkElement?> find)
    {
        if (places is null) return;
        scroll.UpdateLayout();
        foreach (var (id, was) in places)
        {
            if (find(id) is not { } element || Top(element) is not { } now) continue;
            if (Math.Abs(now - was) > 0.5) scroll.ChangeView(null, Math.Clamp(scroll.VerticalOffset + now - was, 0, scroll.ScrollableHeight), null, true);
            return;
        }
    }

    // Where a part's top is in the view, or null when the page doesn't hold it.
    private double? Top(FrameworkElement element)
    {
        for (var p = VisualTreeHelper.GetParent(element); p is not null; p = VisualTreeHelper.GetParent(p))
            if (ReferenceEquals(p, children)) return element.TransformToVisual(scroll).TransformPoint(new Point(0, 0)).Y;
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

    // Said once each time a refresh starts; gone when it ends, so nothing reads an empty line.
    private void Announce(string words)
    {
        if (announcement.Text == words) return;
        announcement.Text = words;
        announcement.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (words.Length > 0 && announcement.IsLoaded)
            FrameworkElementAutomationPeer.CreatePeerForElement(announcement)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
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
        foreach (var key in refreshKeys) key.IsEnabled = Refreshable && !gone;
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
        Announce(IsBusy ? RefreshingLabel : "");
        OuroUI.Report(this, IsBusy ? RefreshingLabel : "", "page",
            ("title", OuroPaint.Hex(words)), ("surface", OuroPaint.Hex(barFill)),
            ("button", OuroPaint.Hex(own?.Words ?? button.Label)), ("buttonBehind", OuroPaint.Hex(own?.Fill ?? button.Behind(barFill))),
            ("refreshable", Refreshable), ("refreshing", IsBusy), ("refreshLabel", RefreshLabel), ("refreshTarget", Math.Round(refresh.ActualHeight)), ("pressScale", OuroUI.PressScale),
            ("trimmed", title.IsTextTrimmed), ("textHeight", Math.Round(title.ActualHeight)));
        DispatcherQueue.TryEnqueue(Overflow);
    }

    private void AddRefreshKey(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += async (_, e) =>
        {
            e.Handled = true;
            await RequestRefreshAsync(OuroPressOrigin.Keyboard);
        };
        KeyboardAccelerators.Add(accelerator);
        refreshKeys.Add(accelerator);
    }

    private void Overflow()
    {
        // A page that is going has no Tab stops, and this runs again when it comes back.
        if (!IsLoaded || gone) return;
        var over = scroll.ScrollableHeight > 1;
        var focused = scroll.FocusState != FocusState.Unfocused;
        var stop = over && (focused || OuroFocus.First(children) is null);
        scroll.IsTabStop = stop;
        AutomationProperties.SetName(scroll, stop ? Title : "");
        AutomationProperties.SetAccessibilityView(scroll, over ? AccessibilityView.Content : AccessibilityView.Raw);
        if (focused && !stop)
            (OuroFocus.First(children) ?? OuroFocus.First(this))?.Focus(FocusState.Programmatic);
    }
}

/// <summary>The page to UI Automation: a Pane named by its title.</summary>
public sealed partial class OuroPageAutomationPeer(OuroPage owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

    protected override string GetClassNameCore() => nameof(OuroPage);
}

/// <summary>
/// The title in the bar. It can take the focus, which a page that fades in gives it once, and is never a stop on the way
/// through the page with Tab.
/// </summary>
internal sealed partial class OuroPageTitle : UserControl
{
    public OuroPageTitle(TextBlock words)
    {
        IsTabStop = false;
        UseSystemFocusVisuals = false;
        Content = words;
        LostFocus += (_, _) =>
        {
            // Another window in front leaves it the focused part of this one.
            if (XamlRoot is { } at && FocusManager.GetFocusedElement(at) is { } now && !ReferenceEquals(now, this)) IsTabStop = false;
        };
        Unloaded += (_, _) => IsTabStop = false;
    }

    public void Take()
    {
        IsTabStop = true;
        if (!Focus(FocusState.Programmatic)) IsTabStop = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroPageTitleAutomationPeer(this);
}

/// <summary>The title to UI Automation: the page's words, as one Text with its heading level.</summary>
internal sealed partial class OuroPageTitleAutomationPeer(OuroPageTitle owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

    protected override string GetClassNameCore() => nameof(TextBlock);

    protected override IList<AutomationPeer> GetChildrenCore() => [];
}

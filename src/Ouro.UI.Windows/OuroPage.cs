using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;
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
    private readonly TextBlock title = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
    private readonly ScrollViewer scroll = new()
    {
        IsTabStop = false,
        HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollMode = ScrollMode.Enabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
    };
    private readonly StackPanel children = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ContentControl viewport = new();
    private readonly RefreshContainer pull = new() { IsTabStop = false };
    private readonly OuroButton refresh = new()
    {
        Label = "Refresh",
        Tone = OuroTone.Secondary,
        Variant = OuroVariant.Plain,
        Padding = new Thickness(0),
        MinWidth = OuroButton.MinTarget,
        MinHeight = OuroButton.MinTarget,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly FontIcon refreshIcon = new() { Glyph = "\uE72C", FontSize = 16, IsTextScaleFactorEnabled = true };
    private readonly TextBlock announcement = new()
    {
        Width = 1,
        Height = 1,
        Opacity = 0,
        IsHitTestVisible = false,
        IsTextScaleFactorEnabled = true,
    };
    private readonly Dictionary<string, FrameworkElement> childById = new(StringComparer.Ordinal);
    private readonly List<KeyboardAccelerator> refreshKeys = [];
    private string fill = "";
    private string refreshLabel = "Refresh";
    private string refreshingLabel = "Refreshing";
    private bool refreshable, refreshing, localRefreshing;
    private TaskCompletionSource? refreshCleared;

    public OuroPage()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        bar.MinHeight = 44;
        barContents.Padding = new Thickness(16, 4, 16, 4);
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        Grid.SetColumnSpan(title, 2);
        barContents.ColumnDefinitions.Add(new ColumnDefinition());
        barContents.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        barContents.Children.Add(title);
        Grid.SetColumn(refresh, 1);
        refresh.Content = refreshIcon;
        AutomationProperties.SetAccessibilityView(refreshIcon, AccessibilityView.Raw);
        refresh.FocusVisualMargin = new Thickness(-2);
        refresh.Click += async (_, _) => await RequestRefreshAsync(refresh.PressOrigin);
        barContents.Children.Add(refresh);
        announcement.HorizontalAlignment = HorizontalAlignment.Left;
        announcement.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetLiveSetting(announcement, AutomationLiveSetting.Polite);
        barContents.Children.Add(announcement);
        bar.Child = barContents;
        layout.Children.Add(bar);

        children.Spacing = 16;
        scroll.SizeChanged += (_, _) => Overflow();
        children.SizeChanged += (_, _) => Overflow();
        Loaded += (_, _) => DispatcherQueue.TryEnqueue(Overflow);
        scroll.Content = children;
        pull.Content = scroll;
        pull.RefreshRequested += OnPullRefresh;
        Grid.SetRow(viewport, 1);
        layout.Children.Add(viewport);
        Content = layout;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Content);
        AutomationProperties.SetAccessibilityView(announcement, AccessibilityView.Content);
        AddRefreshKey(VirtualKey.R, VirtualKeyModifiers.Control);
        AddRefreshKey(VirtualKey.F5, VirtualKeyModifiers.None);
        refresh.IsBusy = false;
        OuroUI.Follow(this, Refresh);
    }

    /// <summary>The title in the bar, and the page's level 1 heading.</summary>
    public string Title { get => title.Text; set { title.Text = value; Refresh(); } }

    /// <summary>An optional app-owned bar fill, as # and six hex digits.</summary>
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

    internal void SetNodeId(string id)
    {
        AutomationProperties.SetAutomationId(title, $"screen.{id}.title");
        AutomationProperties.SetAutomationId(refresh, $"screen.{id}.refresh");
        AutomationProperties.SetAutomationId(announcement, $"screen.{id}.refresh-status");
        AutomationProperties.SetAutomationId(scroll, $"screen.{id}.viewport");
    }

    internal void SetLayout(string value)
    {
        var inset = value != "edge";
        children.Margin = inset ? new Thickness(16) : new Thickness(0);
        children.Spacing = inset ? 16 : 0;
    }

    internal void SetChildIds(IEnumerable<string> ids)
    {
        var elements = children.Children.OfType<FrameworkElement>().ToArray();
        childById.Clear();
        foreach (var (id, element) in ids.Zip(elements)) childById[id] = element;
        DispatcherQueue.TryEnqueue(Overflow);
    }

    internal (string? Id, double Top, bool AtTop) CaptureAnchor()
    {
        if (scroll.VerticalOffset <= 1) return (null, 0, true);
        foreach (var element in children.Children.OfType<FrameworkElement>())
        {
            try
            {
                var top = element.TransformToVisual(scroll).TransformPoint(new Point(0, 0)).Y;
                if (top + element.ActualHeight > 0 && top < scroll.ActualHeight)
                    return (childById.FirstOrDefault(pair => ReferenceEquals(pair.Value, element)).Key, top, false);
            }
            catch (InvalidOperationException) { }
        }
        return (null, 0, false);
    }

    internal void RestoreAnchor((string? Id, double Top, bool AtTop) anchor)
    {
        if (!IsLoaded) return;
        var restored = false;
        EventHandler<object>? layoutUpdated = null;
        void Restore()
        {
            if (restored) return;
            restored = true;
            LayoutUpdated -= layoutUpdated;
            if (anchor.AtTop)
            {
                scroll.ChangeView(null, 0, null, true);
                return;
            }
            if (anchor.Id is not { } id || !childById.TryGetValue(id, out var element)) return;
            try
            {
                var top = element.TransformToVisual(scroll).TransformPoint(new Point(0, 0)).Y;
                scroll.ChangeView(null, Math.Clamp(scroll.VerticalOffset + top - anchor.Top, 0, scroll.ScrollableHeight), null, true);
            }
            catch (InvalidOperationException) { }
        }
        layoutUpdated = (_, _) => Restore();
        LayoutUpdated += layoutUpdated;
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
        if (!refreshable || IsBusy) return;
        localRefreshing = true;
        SetAnnouncement();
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

    private void SetAnnouncement()
    {
        announcement.Text = RefreshingLabel;
        if (FrameworkElementAutomationPeer.FromElement(announcement) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Refresh()
    {
        if (refreshing) refreshCleared ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        else
        {
            refreshCleared?.TrySetResult();
            refreshCleared = null;
        }

        var theme = OuroUI.SurfacePaint(this);
        var barFill = theme.Behind;
        var words = theme.Text;
        var line = theme.Line;
        OuroFillPaint? fillPaint = null;
        if (OuroUI.HighContrast)
        {
            barFill = OuroUI.System(UIElementType.Window);
            words = OuroUI.System(UIElementType.WindowText);
            line = words;
        }
        else if (Fill.Length > 0)
        {
            fillPaint = OuroPaint.Fill(Fill);
            barFill = fillPaint.Value.Fill;
            words = fillPaint.Value.Words;
            line = 0;
        }
        layout.Background = OuroUI.Brush(OuroUI.HighContrast ? OuroUI.System(UIElementType.Window) : OuroUI.Argb(OuroUI.Colors(this).Background));
        bar.Background = OuroUI.Brush(barFill);
        bar.BorderThickness = new Thickness(0, 0, 0, line == 0 ? 0 : 1);
        bar.BorderBrush = OuroUI.Brush(line);
        title.Foreground = OuroUI.Brush(words);
        title.FontSize = 20;
        title.LineHeight = 26;
        title.LineStackingStrategy = LineStackingStrategy.MaxHeight;
        title.Margin = Refreshable ? new Thickness(48, 0, 48, 0) : new Thickness(0);
        refresh.Label = RefreshLabel;
        AutomationProperties.SetName(refresh, RefreshLabel);
        refresh.Visibility = Refreshable ? Visibility.Visible : Visibility.Collapsed;
        refresh.PageFill = fillPaint;
        refresh.IsBusy = IsBusy;
        foreach (var key in refreshKeys) key.IsEnabled = Refreshable;
        refreshIcon.Foreground = OuroUI.Brush(OuroUI.HighContrast ? OuroUI.System(UIElementType.ButtonText) : words);
        refreshIcon.Opacity = IsBusy ? 0 : 1;
        refresh.FocusVisualPrimaryBrush = OuroUI.Brush(OuroUI.HighContrast ? words : Fill.Length > 0 ? words : OuroUI.Argb(OuroUI.Colors(this).Ring));
        refresh.FocusVisualSecondaryBrush = OuroUI.Brush(barFill);
        var buttonWords = OuroUI.HighContrast ? OuroUI.System(UIElementType.ButtonText) : words;
        var buttonBehind = OuroUI.HighContrast ? OuroUI.System(UIElementType.ButtonFace) : barFill;
        if (Refreshable)
        {
            if (ReferenceEquals(viewport.Content, scroll)) viewport.Content = null;
            if (!ReferenceEquals(pull.Content, scroll)) pull.Content = scroll;
            viewport.Content = pull;
        }
        else
        {
            if (ReferenceEquals(viewport.Content, pull)) viewport.Content = null;
            if (ReferenceEquals(pull.Content, scroll)) pull.Content = null;
            if (!ReferenceEquals(viewport.Content, scroll)) viewport.Content = scroll;
        }
        AutomationProperties.SetName(this, Title);
        AutomationProperties.SetName(scroll, Title);
        var busy = IsBusy;
        if (busy && announcement.Text != RefreshingLabel) SetAnnouncement();
        else if (!busy) announcement.Text = "";
        OuroUI.Report(this, busy ? RefreshingLabel : "", "page",
            ("title", OuroPaint.Hex(words)), ("surface", OuroPaint.Hex(barFill)), ("description", OuroPaint.Hex(words)),
            ("button", OuroPaint.Hex(buttonWords)), ("buttonBehind", OuroPaint.Hex(buttonBehind)), ("refreshable", Refreshable),
            ("refreshing", busy), ("refreshLabel", RefreshLabel), ("refreshTarget", Math.Round(refresh.ActualHeight)),
            ("pressScale", OuroUI.PressScale), ("trimmed", title.IsTextTrimmed), ("textHeight", Math.Round(title.ActualHeight)));
        DispatcherQueue.TryEnqueue(Overflow);
    }

    private void AddRefreshKey(VirtualKey key, VirtualKeyModifiers modifiers)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, e) =>
        {
            e.Handled = true;
            _ = RequestRefreshAsync(OuroPressOrigin.Keyboard);
        };
        KeyboardAccelerators.Add(accelerator);
        refreshKeys.Add(accelerator);
    }

    private void Overflow()
    {
        if (!IsLoaded) return;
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

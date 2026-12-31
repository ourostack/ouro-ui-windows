// The panel Core's Dialog, Sheet and ConfirmDialog share (vendor/core/components/{dialog,sheet,confirm-dialog}.spec.json): a
// surface with a title, a line under it, content and a footer, drawn in the window itself rather than in a ContentDialog,
// so it needs no XamlRoot and UI Automation reads it the same way every time. OuroOverlay puts one over a page.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.UI.ViewManagement;
using VirtualKey = global::Windows.System.VirtualKey;

namespace Ouro.UI.Windows;

/// <summary>What a Dialog, a Sheet and a ConfirmDialog have in common. Use one of them, not this.</summary>
public abstract partial class OuroPanel : UserControl
{
    private readonly Border frame = new() { BorderThickness = new Thickness(1) };
    private readonly Grid layers = new();
    private readonly OuroPanelStack stack;
    // Scrolls the whole panel, title and buttons too, where those leave the content almost no room. It fills the frame, so nothing it cuts off is short of the edge.
    private readonly ScrollViewer whole = new()
    {
        IsTabStop = false, UseSystemFocusVisuals = true, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalScrollMode = ScrollMode.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    private readonly Grid header = new();
    private readonly StackPanel heading = new() { Spacing = 4 };
    private readonly TextBlock titleText = new() { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock descriptionText = new() { TextWrapping = TextWrapping.Wrap };
    // A scroller cuts off what is drawn outside its content, so the content keeps 4 clear of its edges for a focus ring, and the scroller reaches that much further
    // out so everything stays in line with the title. On the right it reaches into the panel's padding, where its bar is clear of the content.
    private readonly ContentPresenter body = new() { Margin = new Thickness(4, 4, 16, 4) };
    private readonly ScrollViewer scroller = new()
    {
        Margin = new Thickness(-4, 12, -16, -4), IsTabStop = false, UseSystemFocusVisuals = true, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    private readonly StackPanel footerRow = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
    private readonly ContentPresenter footerContent = new();
    private OuroButton? close;
    private UIElement? page;

    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), typeof(string), "");
    public static readonly DependencyProperty DescriptionProperty = Register(nameof(Description), typeof(string), "");
    public static readonly DependencyProperty HideTitleProperty = Register(nameof(HideTitle), typeof(bool), false);
    public static readonly DependencyProperty CloseLabelProperty = Register(nameof(CloseLabel), typeof(string), "Close");
    public static readonly DependencyProperty PanelContentProperty = Register(nameof(PanelContent), typeof(object), null);
    public static readonly DependencyProperty FooterProperty = Register(nameof(Footer), typeof(object), null);

    protected OuroPanel()
    {
        IsTabStop = true;
        AutomationProperties.SetHeadingLevel(titleText, AutomationHeadingLevel.Level2);
        heading.Children.Add(titleText);
        heading.Children.Add(descriptionText);
        header.Children.Add(heading);
        footerRow.Children.Add(footerContent);
        scroller.Content = body;
        stack = new OuroPanelStack(header, scroller, body, footerRow) { VerticalAlignment = VerticalAlignment.Top };
        SizeChangedEventHandler overflow = (_, _) => DispatcherQueue.TryEnqueue(Overflow);
        scroller.SizeChanged += overflow;
        body.SizeChanged += overflow;
        whole.SizeChanged += overflow;
        layers.SizeChanged += overflow;
        layers.Children.Add(stack);
        whole.Content = layers;
        frame.Child = new OuroPanelRoom(whole, layers, stack);
        base.Content = frame;
        KeyDown += OnKeyDown;
        OuroUI.Follow(this, Refresh);
        SizeChanged += (_, _) => Refresh();
        TabFocusNavigation = KeyboardNavigationMode.Cycle;
        // A panel with nothing in it to focus takes focus itself when it opens. Tab never stops on it again: it goes to the panel's first
        // control, or with Shift to its last.
        GettingFocus += (_, e) =>
        {
            if (!ReferenceEquals(e.NewFocusedElement, this)) return;
            var stop = e.Direction switch
            {
                FocusNavigationDirection.Next => FocusManager.FindFirstFocusableElement(frame),
                FocusNavigationDirection.Previous => FocusManager.FindLastFocusableElement(frame),
                _ => null,
            };
            if (stop is not null) e.TrySetNewFocusedElement(stop);
        };
        // A control in the content can be turned on or off without changing any size, so where Tab stops is settled again as Tab is pressed.
        KeyEventHandler tab = (_, e) => { if (e.Key == VirtualKey.Tab) Overflow(); };
        Loaded += (_, _) =>
        {
            if (page is not null) page.PreviewKeyDown -= tab;
            page = XamlRoot?.Content;
            if (page is not null) page.PreviewKeyDown += tab;
            DispatcherQueue.TryEnqueue(() =>
            {
                Overflow();
                if (TakesFocus) FirstFocus().Focus(FocusState.Programmatic);
            });
        };
        Unloaded += (_, _) =>
        {
            if (page is not null) page.PreviewKeyDown -= tab;
            page = null;
        };
    }

    /// <summary>What the panel is about: its spoken name and, unless <see cref="HideTitle"/>, a level 2 heading.</summary>
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>A line under the title, in muted colour. Hidden when empty.</summary>
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>Keeps the title for screen readers and leaves it off the screen.</summary>
    public bool HideTitle { get => (bool)GetValue(HideTitleProperty); set => SetValue(HideTitleProperty, value); }

    /// <summary>The close button's spoken name.</summary>
    public string CloseLabel { get => (string)GetValue(CloseLabelProperty); set => SetValue(CloseLabelProperty, value); }

    /// <summary>The panel's content slot. It scrolls when it is taller than the room the title and the footer leave it. Where they leave almost none, as in a short window at a large text size, the whole panel scrolls.</summary>
    public object? PanelContent { get => GetValue(PanelContentProperty); set => SetValue(PanelContentProperty, value); }

    /// <summary>The panel's footer slot, such as a Save button.</summary>
    public object? Footer { get => GetValue(FooterProperty); set => SetValue(FooterProperty, value); }

    /// <summary>Whether the panel is open. <see cref="Close"/> sets it false and hides the panel.</summary>
    public bool IsOpen { get; private set; } = true;

    /// <summary>Whether a press on the scrim around the panel closes it.</summary>
    public abstract bool ClosesOnOutsidePress { get; }

    /// <summary>The panel closed, and why.</summary>
    public event EventHandler<OuroCloseReason>? Closed;

    /// <summary>Closes the panel for the reason, unless the reason can't close this one (an outside press on a panel that ignores it).</summary>
    public bool Close(OuroCloseReason reason)
    {
        if (!IsOpen || !OuroPanelRules.MayClose(reason, ClosesOnOutsidePress)) return false;
        IsOpen = false;
        HeldFocus = OuroFocus.Within(this);
        Visibility = Visibility.Collapsed;
        Closed?.Invoke(this, reason);
        return true;
    }

    /// <summary>Whether focus was in the panel as it closed, so closing it has to put focus somewhere.</summary>
    internal bool HeldFocus { get; private set; }

    /// <summary>Whether Tab stays in the panel and the panel takes focus when it opens: not a non-modal sheet.</summary>
    internal bool HoldsFocus => TakesFocus;

    /// <summary>The control that takes focus when the panel opens: its first stop, so a person starts on what the panel is for (core's focusOrder), or a confirm dialog's Cancel.</summary>
    protected virtual Control InitialFocus() => OuroFocus.First(frame) ?? this;

    // A panel that scrolls as a whole starts at its title: focus on a button further down would scroll past what it asks.
    private Control FirstFocus() => whole.IsTabStop ? whole : InitialFocus();

    /// <summary>Whether the panel takes focus when it opens: not a non-modal sheet, which leaves focus on the page.</summary>
    protected virtual bool TakesFocus => true;

    /// <summary>The kind in the self-report, and the facts the claims read beyond the shared ones.</summary>
    protected abstract string Kind { get; }

    /// <summary>The words under the title.</summary>
    protected virtual string DescriptionShown => Description;

    /// <summary>Whether the panel has a close button: a confirm dialog's Cancel does that job.</summary>
    protected virtual bool HasClose => true;

    /// <summary>Where the footer's own buttons go, before the footer slot.</summary>
    protected Panel FooterButtons => footerRow;

    /// <summary>Extra self-report facts the subclass adds.</summary>
    internal virtual (string, object?)[] Facts() => [];

    /// <summary>Places the panel in the host: its alignment and size on screen.</summary>
    internal abstract void Place(FrameworkElement scrim, double hostWidth, double hostHeight);

    /// <summary>The frame's corner radius for the sides that touch an edge of the window.</summary>
    protected CornerRadius Corners { get; set; } = new(OuroUI.Theme.Radius);

    /// <summary>The frame, so a subclass can set its width.</summary>
    protected Border Frame => frame;

    /// <summary>Whether the footer stacks its buttons: at large text sizes, so each keeps its words.</summary>
    protected static bool Stacked => OuroUI.TextScale >= OuroUI.StackAtTextScale;

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(OuroPanel), new PropertyMetadata(fallback, (d, _) => ((OuroPanel)d).Refresh()));

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape) return;
        if (Close(OuroCloseReason.Escape)) e.Handled = true;
    }

    /// <summary>Redraws the panel from its properties, the theme and the person's settings.</summary>
    protected void Refresh()
    {
        var c = OuroUI.Colors(this);
        var hc = OuroUI.HighContrast;
        uint surface = hc ? OuroUI.System(UIElementType.Window) : OuroUI.Argb(c.Background);
        uint ink = hc ? OuroUI.System(UIElementType.WindowText) : OuroUI.Argb(c.Foreground);
        uint muted = hc ? ink : OuroUI.Argb(c.MutedForeground);
        uint edge = hc ? ink : OuroUI.Argb(c.Border);
        frame.Background = OuroUI.Brush(surface);
        frame.BorderBrush = OuroUI.Brush(edge);
        frame.CornerRadius = Corners;
        layers.Margin = new Thickness(24);
        titleText.Text = Title;
        titleText.Foreground = OuroUI.Brush(ink);
        titleText.FontSize = 18;
        titleText.Visibility = string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
        // Hidden visually only: a collapsed title would leave the heading out of the UI Automation tree.
        titleText.Opacity = HideTitle ? 0 : 1;
        titleText.MaxHeight = HideTitle ? 1 : double.PositiveInfinity;
        var shown = DescriptionShown;
        descriptionText.Text = shown;
        descriptionText.Foreground = OuroUI.Brush(muted);
        descriptionText.Visibility = string.IsNullOrEmpty(shown) ? Visibility.Collapsed : Visibility.Visible;
        heading.Visibility = titleText.Visibility == Visibility.Collapsed && descriptionText.Visibility == Visibility.Collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (HasClose)
        {
            if (close is null)
            {
                close = new OuroButton { Tone = OuroTone.Secondary, Variant = OuroVariant.Plain };
                close.Click += (_, _) => Close(OuroCloseReason.Button);
                close.HorizontalAlignment = HorizontalAlignment.Right;
                close.VerticalAlignment = VerticalAlignment.Top;
                close.SizeChanged += (_, _) => MakeRoom();
                // Last in the panel, though it is drawn in the top corner: Tab and a screen reader reach the content first (core's focusOrder).
                layers.Children.Add(close);
            }
            close.Label = CloseLabel;
            MakeRoom();
        }
        // An empty slot is collapsed, not left as an empty presenter (WinUI failed to measure an empty footer, CI 2026-11-14).
        body.Content = PanelContent;
        scroller.Visibility = PanelContent is null ? Visibility.Collapsed : Visibility.Visible;
        footerContent.Content = Footer;
        footerContent.Visibility = Footer is null ? Visibility.Collapsed : Visibility.Visible;
        footerRow.Orientation = Stacked ? Orientation.Vertical : Orientation.Horizontal;
        footerRow.HorizontalAlignment = Stacked ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        footerRow.Visibility = footerRow.Children.Count > 1 || Footer is not null ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(this, Title);
        foreach (var viewer in new[] { scroller, whole }) if (viewer.IsTabStop) AutomationProperties.SetName(viewer, Title);
        // Focus goes to a control in the panel, so the panel's own title and line are what a screen reader says on the way in.
        AutomationProperties.SetHelpText(this, shown);
        AutomationProperties.SetIsDialog(this, TakesFocus);
        var facts = new List<(string, object?)>
        {
            ("title", OuroPaint.Hex(ink)), ("description", OuroPaint.Hex(muted)), ("surface", OuroPaint.Hex(surface)), ("fill", OuroPaint.Hex(surface)), ("edge", OuroPaint.Hex(edge)),
            ("hideTitle", HideTitle), ("close", HasClose ? CloseLabel : "none"), ("closeTarget", Math.Round(close?.ActualHeight ?? 0)),
            ("radius", Math.Round(OuroUI.Theme.Radius)), ("pressScale", OuroUI.PressScale),
            ("stacked", Stacked), ("trimmed", titleText.IsTextTrimmed || descriptionText.IsTextTrimmed), ("textHeight", Math.Round(titleText.ActualHeight)),
        };
        facts.AddRange(Facts());
        OuroUI.Report(this, "", Kind, [.. facts]);
    }

    // The arrow and page keys scroll what has focus, so the content is a tab stop, named by the title, while there is more than fits and nothing in it takes focus: a
    // control in it brings itself into view. The whole panel is one whenever it scrolls, because nothing at its top takes focus. With nothing to scroll, neither is
    // part of what a screen reader reads.
    private void Overflow()
    {
        if (!IsLoaded) return;
        whole.VerticalScrollMode = whole.ScrollableHeight > 1 ? ScrollMode.Enabled : ScrollMode.Disabled;
        var left = Stop(whole, true);
        left |= Stop(scroller, OuroFocus.First(body) is null);
        if (left) FirstFocus().Focus(FocusState.Programmatic);
    }

    // Whether the scroller had focus and no longer takes it.
    private bool Stop(ScrollViewer viewer, bool alone)
    {
        var focused = viewer.FocusState != FocusState.Unfocused;
        var over = viewer.ScrollableHeight > 1;
        var stop = over && (focused || alone);
        viewer.IsTabStop = stop;
        AutomationProperties.SetName(viewer, stop ? Title : "");
        AutomationProperties.SetAccessibilityView(viewer, over ? AccessibilityView.Content : AccessibilityView.Raw);
        return focused && !stop;
    }

    /// <summary>Keeps the title clear of the close button in the corner over it, whatever size its words are.</summary>
    private void MakeRoom()
    {
        if (close is null) return;
        header.Padding = new Thickness(0, 0, Math.Max(OuroButton.MinTarget, close.ActualWidth) + 8, 0);
        header.MinHeight = Math.Max(OuroButton.MinTarget, close.ActualHeight);
    }

    /// <summary>The panel to UI Automation: named by its title.</summary>
    protected abstract AutomationControlType Role { get; }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroPanelAutomationPeer(this);

    internal AutomationControlType PeerType => Role;
    internal string PeerName => Title;
}

/// <summary>The title, the content and the footer, one under the other. The title and the footer take their height first and the content scrolls in what is left, unless that is less than two controls' height and less than the content needs: then everything takes its own height, for the panel to scroll as a whole.</summary>
internal sealed partial class OuroPanelStack : Panel
{
    private readonly FrameworkElement header, scroller, body, footer;

    public OuroPanelStack(FrameworkElement header, FrameworkElement scroller, FrameworkElement body, FrameworkElement footer)
    {
        (this.header, this.scroller, this.body, this.footer) = (header, scroller, body, footer);
        Children.Add(header);
        Children.Add(scroller);
        Children.Add(footer);
    }

    /// <summary>The height the window leaves it.</summary>
    internal double Room { get; set; } = double.PositiveInfinity;

    protected override Size MeasureOverride(Size availableSize)
    {
        header.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        footer.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var ends = header.DesiredSize.Height + footer.DesiredSize.Height;
        var least = 2 * OuroButton.MinTarget + body.Margin.Top + body.Margin.Bottom + scroller.Margin.Top + scroller.Margin.Bottom;
        var left = Math.Max(least, Room - ends);
        scroller.Measure(new Size(availableSize.Width, left));
        // What the content asks for, which a scroller in less room doesn't say.
        var all = scroller.Visibility == Visibility.Collapsed ? 0 : body.DesiredSize.Height + scroller.Margin.Top + scroller.Margin.Bottom;
        if (ends + Math.Min(all, least) > Room + 0.5)
        {
            // Without a limit, so content that grows asks for its new height and this is measured again.
            left = double.PositiveInfinity;
            scroller.Measure(new Size(availableSize.Width, left));
        }
        return new Size(Children.Max(c => c.DesiredSize.Width), ends + Math.Min(all, left));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (top, bottom) = (header.DesiredSize.Height, footer.DesiredSize.Height);
        var middle = Math.Max(0, finalSize.Height - top - bottom);
        header.Arrange(new Rect(0, 0, finalSize.Width, top));
        scroller.Arrange(new Rect(0, top, finalSize.Width, middle));
        footer.Arrange(new Rect(0, top + middle, finalSize.Width, bottom));
        return finalSize;
    }
}

/// <summary>Tells the stack how high the window lets the panel be, which it can't see from inside a scroller.</summary>
internal sealed partial class OuroPanelRoom : Panel
{
    private readonly FrameworkElement whole, layers;
    private readonly OuroPanelStack stack;

    public OuroPanelRoom(FrameworkElement whole, FrameworkElement layers, OuroPanelStack stack)
    {
        (this.whole, this.layers, this.stack) = (whole, layers, stack);
        Children.Add(whole);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var room = availableSize.Height - layers.Margin.Top - layers.Margin.Bottom;
        if (room != stack.Room)
        {
            stack.Room = room;
            stack.InvalidateMeasure();
        }
        whole.Measure(availableSize);
        return whole.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        whole.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
        return finalSize;
    }
}

/// <summary>A panel to UI Automation: a Window (Dialog, ConfirmDialog) or a Pane (Sheet) named by its title, focusable unless it sits beside the page.</summary>
public sealed partial class OuroPanelAutomationPeer(OuroPanel owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => owner.PeerType;

    protected override string GetClassNameCore() => owner.GetType().Name;

    protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.PeerName;

    protected override bool IsKeyboardFocusableCore() => owner.HoldsFocus;
}

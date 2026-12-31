// Core's Item (vendor/core/components/item.spec.json): a row with a title, a description, leading media and trailing
// actions. A row someone can press (it has a Click handler) is one UI Automation Button named by its title, with its
// description as help text, the Invoke pattern, keyboard focus and a 44 epx height; otherwise it is a Group.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Windows.Foundation;
using Windows.System;
using Windows.UI.ViewManagement;

namespace Ouro.UI.Windows;

/// <summary>The leading media: a muted icon tile (hidden from assistive technology), or a 40, 64 or 112 epx picture.</summary>
public enum OuroMediaSize
{
    /// <summary>A 40 epx muted tile with a symbol, decorative.</summary>
    Icon,
    /// <summary>A 40 epx picture.</summary>
    Small,
    /// <summary>A 64 epx picture.</summary>
    Medium,
    /// <summary>A 112 epx picture.</summary>
    Large,
}

/// <summary>A row in a list; pressable when it opens something.</summary>
public sealed partial class OuroItem : Control
{
    /// <summary>Core's metrics, in effective pixels.</summary>
    public const double PressableMinHeight = 44, Gap = 16;

    /// <summary>The room at each side of a plain row a person can press, so its words stay clear of the edge of its fill. Web's is the same.</summary>
    public const double PressableInset = 12;

    internal const string TileName = "MediaTile";

    private TextBlock? title, description, mediaText;
    private FrameworkElement? media, actions;
    private ContentPresenter? content;
    private OuroItemPanel? parts;
    private Border? tile;
    private RoutedEventHandler? click;
    private bool over, down;

    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), typeof(string), "");
    public static readonly DependencyProperty DescriptionProperty = Register(nameof(Description), typeof(string), "");
    public static readonly DependencyProperty MediaProperty = Register(nameof(Media), typeof(object), null);
    public static readonly DependencyProperty ActionsProperty = Register(nameof(Actions), typeof(object), null);
    public static readonly DependencyProperty ContentProperty = Register(nameof(Content), typeof(object), null);
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(string), typeof(OuroItem), new PropertyMetadata(null, (d, _) =>
    {
        var item = (OuroItem)d;
        item.FillColors = OuroPaint.IsFillColor(item.Fill) ? OuroPaint.FillColors(item.Fill!) : null;
        item.Repaint();
    }));
    public static readonly DependencyProperty VariantProperty = Register(nameof(Variant), typeof(OuroFrame), OuroFrame.Plain);
    public static readonly DependencyProperty DensityProperty = Register(nameof(Density), typeof(OuroDensity), OuroDensity.Medium);
    public static readonly DependencyProperty MediaSizeProperty = DependencyProperty.Register(nameof(MediaSize), typeof(OuroMediaSize), typeof(OuroItem), new PropertyMetadata(OuroMediaSize.Small, (d, _) =>
    {
        var item = (OuroItem)d;
        item.Repaint();
        // A tile's symbol leaves what UI Automation reads, and a picture comes back.
        FrameworkElementAutomationPeer.FromElement(item)?.InvalidatePeer();
    }));

    public OuroItem()
    {
        DefaultStyleKey = typeof(OuroItem);
        IsTabStop = false;
        UseSystemFocusVisuals = true;
        OuroUI.Follow(this, Refresh);
        SizeChanged += (_, _) => Refresh();
    }

    /// <summary>What the row is, such as a recipe's name: its spoken name.</summary>
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>A short line under the title; the help text when pressable. Hidden when empty.</summary>
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>An icon or a picture before the words.</summary>
    public object? Media { get => GetValue(MediaProperty); set => SetValue(MediaProperty, value); }

    /// <summary>Controls after the words, such as a badge or a button. They go under the words at large text sizes.</summary>
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }

    /// <summary>More under the description, such as badges, a quote or reactions.</summary>
    public object? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }

    /// <summary>
    /// A colour of the app's own behind the whole row, such as #4eac63, the same in light and dark: # and six hex digits.
    /// Everything in the row is drawn in it and in black or white, whichever reads better on it. Under a contrast theme the
    /// system's colours win and there is no fill.
    /// </summary>
    /// <exception cref="ArgumentException">It isn't a colour. One that arrives by a binding is ignored instead.</exception>
    public string? Fill
    {
        get => (string?)GetValue(FillProperty);
        set
        {
            if (value is not null) OuroPaint.FillColors(value);
            SetValue(FillProperty, value);
        }
    }

    /// <summary>The fill's colours, or null when it has none or it isn't a colour.</summary>
    internal OuroFillColors? FillColors { get; private set; }

    /// <summary>Core's variant: plain (rows in a group) or outline (a row on its own).</summary>
    public OuroFrame Variant { get => (OuroFrame)GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    /// <summary>Core's size: medium (12 above and below) or small (8).</summary>
    public OuroDensity Density { get => (OuroDensity)GetValue(DensityProperty); set => SetValue(DensityProperty, value); }

    /// <summary>Core's mediaSize.</summary>
    public OuroMediaSize MediaSize { get => (OuroMediaSize)GetValue(MediaSizeProperty); set => SetValue(MediaSizeProperty, value); }

    /// <summary>Whether a person can press it: true once it has a Click handler.</summary>
    public bool IsPressable => click is not null;

    /// <summary>The row was pressed: a click, a tap, Enter or Space while focused, or an accessibility Invoke.</summary>
    public event RoutedEventHandler Click
    {
        add { click += value; Refresh(); }
        remove { click -= value; Refresh(); }
    }

    /// <summary>How the latest press arrived: read it while handling Click. It is a hint for a record, never proof of a person: any program that drives UI Automation reads as assistive technology.</summary>
    public OuroPressOrigin PressOrigin { get; private set; }

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(OuroItem), new PropertyMetadata(fallback, (d, _) => ((OuroItem)d).Refresh()));

    /// <summary>Presses it, as UI Automation's Invoke does.</summary>
    public void Press() => Press(OuroPressOrigin.AssistiveTechnology);

    private void Press(OuroPressOrigin origin)
    {
        if (!IsPressable) return;
        PressOrigin = origin;
        click?.Invoke(this, new RoutedEventArgs());
    }

    // What is in the row is drawn in its colours, so it draws again too.
    private void Repaint()
    {
        Refresh();
        // A group that holds it draws its lines by it, even before it is on the page.
        if (IsLoaded || Parent is not null) OuroUI.NotifyChanged();
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        title = GetTemplateChild("TitleText") as TextBlock;
        description = GetTemplateChild("DescriptionText") as TextBlock;
        media = GetTemplateChild("MediaPresenter") as FrameworkElement;
        content = GetTemplateChild("ContentPresenter") as ContentPresenter;
        actions = GetTemplateChild("ActionsPresenter") as FrameworkElement;
        tile = GetTemplateChild(TileName) as Border;
        parts = GetTemplateChild("Parts") as OuroItemPanel;
        Refresh();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroItemAutomationPeer(this);

    protected override void OnPointerEntered(PointerRoutedEventArgs e) { base.OnPointerEntered(e); over = true; Refresh(); }

    protected override void OnPointerExited(PointerRoutedEventArgs e) { base.OnPointerExited(e); over = down = false; Refresh(); }

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        // A control in the row that took the press keeps it.
        if (!IsPressable || e.Handled || StopsRowPress(e)) return;
        down = true;
        CapturePointer(e.Pointer);
        Refresh();
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!down) return;
        down = false;
        ReleasePointerCapture(e.Pointer);
        Refresh();
        // Handled when a Sheet took the finger for a drag or a scroll.
        if (over && !e.Handled) Press(OuroPressOrigin.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e) { base.OnPointerCaptureLost(e); down = false; Refresh(); }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        var focused = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) : null;
        if (ReferenceEquals(focused, this) && IsPressable && e.Key is VirtualKey.Enter or VirtualKey.Space)
        {
            e.Handled = true;
            Press(OuroPressOrigin.Keyboard);
            return;
        }
        base.OnKeyDown(e);
    }

    internal bool HidesFromUIA(DependencyObject part)
    {
        if (MediaSize != OuroMediaSize.Icon) return false;
        for (DependencyObject? p = part; p is not null && p != this; p = VisualTreeHelper.GetParent(p))
            if (p == tile) return true;
        return false;
    }

    private void Refresh()
    {
        var c = OuroUI.Colors(this);
        var hc = OuroUI.HighContrast;
        // Its own fill; or, with none, the two colours of an app-filled row it is in.
        var appFill = !hc && FillColors is not null;
        var around = appFill ? null : OuroUI.FillContext(this);
        var two = appFill ? new OuroFillContext(FillColors!.Value, false) : around;
        uint surface = hc ? OuroUI.System(UIElementType.Window) : two is { } on ? OuroPaint.FillBackground(on.Colors, on.Reversed) : OuroUI.Argb(c.Background);
        uint ink = hc ? OuroUI.System(UIElementType.WindowText) : two is { } words ? OuroPaint.InFill(words.Colors, OuroVariant.Plain, words.Reversed).Label : OuroUI.Argb(c.Foreground);
        uint muted = hc || two is not null ? ink : OuroUI.Argb(c.MutedForeground);
        uint fill = appFill ? surface : 0;
        if (IsPressable && (over || down) && around is null)
        {
            uint hover = hc ? surface : appFill ? FillColors!.Value.Hover : OuroUI.Argb(c.Accent);
            fill = !down ? hover : appFill ? FillColors!.Value.Pressed : OuroPaint.Mix(hover, ink, OuroPaint.HoverStep);
        }
        CornerRadius = new CornerRadius(appFill && Variant == OuroFrame.Plain ? 0 : OuroUI.Theme.Radius / 2);
        // SwipeActions copies both when this changes.
        Background = OuroUI.Brush(fill == 0 ? 0x00FFFFFF & surface : fill);
        Foreground = OuroUI.Brush(ink);
        // A row in an app-filled row is a control on it, so a pointer draws an edge and changes no colour.
        var pointed = around is not null && IsPressable && over;
        var rest = !appFill && Variant == OuroFrame.Outline ? 1 : 0;
        var thickness = pointed ? 2 : hc && IsPressable && FocusState != FocusState.Unfocused ? 1 : rest;
        BorderBrush = OuroUI.Brush(hc || around is not null ? ink : OuroUI.Argb(c.Border));
        BorderThickness = new Thickness(thickness);
        var y = Density == OuroDensity.Small ? 8 : 12;
        var x = appFill || Variant == OuroFrame.Outline ? 16 : IsPressable ? PressableInset : 0;
        // The padding gives up the edge's room, so the row keeps its size.
        var spare = thickness - rest;
        Padding = new Thickness(Math.Max(0, x - spare), y - spare, Math.Max(0, x - spare), y - spare);
        MinHeight = IsPressable ? PressableMinHeight : 0;
        IsTabStop = IsPressable;
        OuroUI.FillFocus(this, two);
        // A filled row's own ring is inside its edge.
        if (appFill)
        {
            FocusVisualMargin = new Thickness(0);
            FocusVisualSecondaryThickness = new Thickness(0);
        }
        if (description is not null)
        {
            description.Foreground = OuroUI.Brush(muted);
            description.Visibility = string.IsNullOrEmpty(Description) ? Visibility.Collapsed : Visibility.Visible;
        }
        if (title is not null) title.Foreground = Foreground;
        if (content is not null)
        {
            content.Visibility = Content is null ? Visibility.Collapsed : Visibility.Visible;
            content.Foreground = Foreground;
        }
        if (tile is not null)
        {
            var side = MediaSize switch { OuroMediaSize.Medium => 64, OuroMediaSize.Large => 112, _ => 40 };
            tile.Width = tile.Height = side;
            var tilePaint = two is { } row ? OuroPaint.InFill(row.Colors, OuroVariant.Solid, row.Reversed) : default;
            tile.Background = OuroUI.Brush(MediaSize == OuroMediaSize.Icon ? (hc ? surface : two is not null ? tilePaint.Fill : OuroUI.Argb(c.Muted)) : 0);
            tile.Visibility = Media is null ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetAccessibilityView(tile, MediaSize == OuroMediaSize.Icon ? AccessibilityView.Raw : AccessibilityView.Content);
            if (media is ContentPresenter presenter)
            {
                if (MediaSize == OuroMediaSize.Icon && Media is string emoji)
                {
                    mediaText ??= new TextBlock { FontSize = 18, IsTextScaleFactorEnabled = false, TextAlignment = TextAlignment.Center };
                    mediaText.Text = emoji;
                    presenter.Content = mediaText;
                }
                else presenter.Content = Media;
                presenter.Foreground = OuroUI.Brush(MediaSize != OuroMediaSize.Icon ? ink : two is not null ? tilePaint.Label : muted);
            }
        }
        var stacked = OuroUI.TextScale >= OuroUI.StackAtTextScale;
        if (actions is not null) actions.Visibility = Actions is null ? Visibility.Collapsed : Visibility.Visible;
        if (parts is not null)
        {
            // With words or more under the title, the media lines up with the top of the words, and otherwise with their middle.
            var top = Content is not null || !string.IsNullOrEmpty(Description);
            parts.Set(stacked, top ? MediaSize is OuroMediaSize.Icon or OuroMediaSize.Small ? 3 : 0 : null);
        }
        AutomationProperties.SetHelpText(this, Description);
        OuroUI.Report(this, "", "item", ("pressable", IsPressable), ("title", OuroPaint.Hex(ink)), ("description", OuroPaint.Hex(muted)),
            ("surface", OuroPaint.Hex(fill == 0 ? surface : fill)), ("appFill", appFill), ("content", Content is not null), ("actions", Actions is not null), ("stacked", stacked),
            ("trimmed", (title?.IsTextTrimmed ?? false) || (description?.IsTextTrimmed ?? false)), ("textHeight", Math.Round(title?.ActualHeight ?? 0)));
    }

    private bool StopsRowPress(PointerRoutedEventArgs e)
    {
        // WinUI hands a disabled control's press to what is behind it, so its place is asked too.
        if (VisualTreeHelper.FindElementsInHostCoordinates(e.GetCurrentPoint(null).Position, this, true).Any(under => under is Control { IsTabStop: true, IsEnabled: false })) return true;
        for (var current = e.OriginalSource as DependencyObject; current is not null && current != this; current = VisualTreeHelper.GetParent(current))
            if (current is Control { IsTabStop: true }) return true;
        return false;
    }
}

/// <summary>
/// An item's layout, made by its template: the media, the words, the content and the actions, in the order they are read.
/// The actions sit beside the words, or under everything at large text sizes; the content goes under the words, and at large
/// text sizes takes the whole width of the row.
/// </summary>
public sealed partial class OuroItemPanel : Panel
{
    // The least the actions leave the words, when the words want that much.
    private const double ContentGap = 4, StackedActionsGap = 8, WordsRoom = 96;

    private bool stacked;
    private double? drop;
    private double column, wordsTop, tileTop, contentTop, actionsTop;

    /// <summary>Whether it stacks, and how far below the top of the words the media starts: null for their middle.</summary>
    internal void Set(bool stacked, double? drop)
    {
        if (this.stacked == stacked && this.drop == drop) return;
        (this.stacked, this.drop) = (stacked, drop);
        InvalidateMeasure();
    }

    /// <summary>Measures the parts and works out where each goes.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 4) return new Size(0, 0);
        var (tile, words, content, actions) = (Children[0], Children[1], Children[2], Children[3]);
        Size Fit(UIElement part, double width)
        {
            part.Measure(new Size(Math.Max(0, width), double.PositiveInfinity));
            return part.DesiredSize;
        }
        bool Shows(UIElement part) => part.Visibility == Visibility.Visible;
        var all = availableSize.Width;
        var picture = Fit(tile, double.PositiveInfinity);
        column = Shows(tile) ? picture.Width + OuroItem.Gap : 0;
        // Beside the words, long actions wrap or shorten rather than leave the words no room.
        var room = stacked || !Shows(actions) ? 0 : OuroItem.Gap + Math.Min(Fit(words, double.PositiveInfinity).Width, Math.Min(WordsRoom, (all - column) / 2));
        var acts = Fit(actions, all - column - room);
        var beside = !stacked && Shows(actions) ? OuroItem.Gap + acts.Width : 0;
        var text = Fit(words, all - column - beside);
        var more = Fit(content, stacked ? all : all - column);
        // The words and the actions beside them share a line, each in its middle.
        var head = Math.Max(text.Height, beside > 0 ? acts.Height : 0);
        wordsTop = (head - text.Height) / 2;
        actionsTop = (head - acts.Height) / 2;
        tileTop = !Shows(tile) ? 0 : drop is { } below ? wordsTop + below : wordsTop + (text.Height - picture.Height) / 2;
        if (tileTop < 0)
        {
            wordsTop -= tileTop;
            actionsTop -= tileTop;
            head -= tileTop;
            tileTop = 0;
        }
        var tileBottom = Shows(tile) ? tileTop + picture.Height : 0;
        var bottom = stacked ? Math.Max(head, tileBottom) : head;
        contentTop = bottom + ContentGap;
        if (Shows(content)) bottom = contentTop + more.Height;
        if (stacked && Shows(actions))
        {
            actionsTop = bottom + StackedActionsGap;
            bottom = actionsTop + acts.Height;
        }
        var width = Math.Max(column + text.Width + beside, Math.Max((stacked ? 0 : column) + more.Width, stacked ? column + acts.Width : 0));
        return new Size(width, Math.Max(bottom, tileBottom));
    }

    /// <summary>Puts each part where it was measured to go.</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 4) return finalSize;
        var (tile, words, content, actions) = (Children[0], Children[1], Children[2], Children[3]);
        Rect At(double x, double y, double width, UIElement part) => new(x, y, Math.Max(0, width), part.DesiredSize.Height);
        var acts = actions.DesiredSize.Width;
        var beside = !stacked && actions.Visibility == Visibility.Visible ? OuroItem.Gap + acts : 0;
        tile.Arrange(At(0, tileTop, tile.DesiredSize.Width, tile));
        words.Arrange(At(column, wordsTop, finalSize.Width - column - beside, words));
        content.Arrange(stacked ? At(0, contentTop, finalSize.Width, content) : At(column, contentTop, finalSize.Width - column, content));
        actions.Arrange(stacked ? At(column, actionsTop, finalSize.Width - column, actions) : At(finalSize.Width - acts, actionsTop, acts, actions));
        return finalSize;
    }
}

/// <summary>An item to UI Automation: a Button with Invoke when pressable, else a Group; named by its title.</summary>
public sealed partial class OuroItemAutomationPeer(OuroItem owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => owner.IsPressable ? AutomationControlType.Button : AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(OuroItem);

    protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Title;

    protected override bool IsKeyboardFocusableCore() => owner.IsPressable;

    // An icon tile is decoration, whatever is in it: an emoji, a glyph or a part of a screen.
    protected override IList<AutomationPeer> GetChildrenCore() =>
        base.GetChildrenCore() is { } parts ? [.. parts.Where(p => p is not FrameworkElementAutomationPeer { Owner: { } e } || !owner.HidesFromUIA(e))] : [];

    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Invoke && owner.IsPressable ? this : base.GetPatternCore(patternInterface);

    /// <summary>Presses the row.</summary>
    public void Invoke() => owner.Press();
}

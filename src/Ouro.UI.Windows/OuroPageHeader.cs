// Core's PageHeader (vendor/core/components/page-header.spec.json): the top of a page or a section, with its title, a line above it,
// a sentence under it, a picture above them all and the page's actions. UI Automation sees a Group with no name of its own, so a
// screen reader says the title once, as the heading inside it; its controls keep their own peers.
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using FoundationSize = Windows.Foundation.Size;

namespace Ouro.UI.Windows;

/// <summary>What a page header heads.</summary>
public enum OuroHeadingLevel
{
    /// <summary>A page: heading level 1.</summary>
    H1,
    /// <summary>A section of a page that already has its title: heading level 2.</summary>
    H2,
}

/// <summary>How large a page header's title is.</summary>
public enum OuroPageHeaderSize
{
    /// <summary>For an app's page, the default.</summary>
    Medium,
    /// <summary>For a landing or profile page.</summary>
    Large,
}

/// <summary>The top of a page or a section: its title, with an optional line above it, a sentence under it, a picture and actions.</summary>
public sealed partial class OuroPageHeader : ContentControl
{
    /// <summary>Core's metrics, in effective pixels: between the words, and between the picture, the words and the actions.</summary>
    public const double Gap = 8, BlockGap = 16;

    /// <summary>Below this width a large title is set smaller. Web's number, measured on the header instead of the window.</summary>
    public const double NarrowWidth = 640;

    /// <summary>The width below which the actions used to go under the title. They now go under it only where they don't fit beside it.</summary>
    [Obsolete("The actions go under the title only where they don't fit beside it. For the large title's width, use NarrowWidth.")]
    public const double StackWidth = NarrowWidth;

    /// <summary>The least room the title keeps beside the actions, at most half the header's width: web's 11rem. Narrower, the actions go under it.</summary>
    public const double TitleRoom = 176;

    // Web's 65 characters, in the description's 14 epx text.
    private const double DescriptionWidth = 490;

    private readonly TextBlock probe = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.NoWrap };
    private IReadOnlyList<FrameworkElement> actions = [];
    private TextBlock? eyebrow, title, description;
    private FrameworkElement? media, content;
    private Grid? row;
    private FrameworkElement? heading;
    private OuroWrapPanel? bar;
    private Rectangle? line;

    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), typeof(string), "");
    public static readonly DependencyProperty EyebrowProperty = Register(nameof(Eyebrow), typeof(string), "");
    public static readonly DependencyProperty DescriptionProperty = Register(nameof(Description), typeof(string), "");
    public static readonly DependencyProperty LevelProperty = Register(nameof(Level), typeof(OuroHeadingLevel), OuroHeadingLevel.H1);
    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), typeof(OuroPageHeaderSize), OuroPageHeaderSize.Medium);
    public static readonly DependencyProperty DividerProperty = Register(nameof(Divider), typeof(bool), false);
    public static readonly DependencyProperty MediaProperty = Register(nameof(Media), typeof(object), null);

    public OuroPageHeader()
    {
        DefaultStyleKey = typeof(OuroPageHeader);
        IsTabStop = false;
        OuroUI.Follow(this, Refresh);
        SizeChanged += (_, _) => Refresh();
    }

    /// <summary>The page's or the section's title, a heading at its level. Required.</summary>
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>A short line above the title that says where the page sits, such as Settings. Hidden when empty.</summary>
    public string Eyebrow { get => (string)GetValue(EyebrowProperty); set => SetValue(EyebrowProperty, value); }

    /// <summary>A short sentence under the title, in muted colour. Hidden when empty.</summary>
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>The title's heading level: 1 for a page, 2 for a section.</summary>
    public OuroHeadingLevel Level { get => (OuroHeadingLevel)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    /// <summary>How large the title is.</summary>
    public OuroPageHeaderSize Size { get => (OuroPageHeaderSize)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>A line under the header, between it and the page.</summary>
    public bool Divider { get => (bool)GetValue(DividerProperty); set => SetValue(DividerProperty, value); }

    /// <summary>A picture above the title, at the header's full width with rounded corners.</summary>
    public object? Media { get => GetValue(MediaProperty); set => SetValue(MediaProperty, value); }

    /// <summary>
    /// The page's actions, such as Edit and Share buttons, in Tab order: level with the title's first line where they fit, and under
    /// it at large text sizes or where they would split a word of the title or leave it too little room. They wrap onto more rows when
    /// they need to.
    /// </summary>
    public IReadOnlyList<FrameworkElement> Actions
    {
        get => actions;
        set
        {
            actions = value;
            Fill();
            Refresh();
        }
    }

    /// <summary>Whether the actions are under the title now.</summary>
    public bool IsStacked { get; private set; }

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(OuroPageHeader), new PropertyMetadata(fallback, (d, _) => ((OuroPageHeader)d).Refresh()));

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        // A second template takes the actions over from the first.
        bar?.Children.Clear();
        eyebrow = GetTemplateChild("EyebrowText") as TextBlock;
        title = GetTemplateChild("TitleText") as TextBlock;
        description = GetTemplateChild("DescriptionText") as TextBlock;
        media = GetTemplateChild("MediaFrame") as FrameworkElement;
        content = GetTemplateChild("BodyPresenter") as FrameworkElement;
        line = GetTemplateChild("Line") as Rectangle;
        row = GetTemplateChild("Row") as Grid;
        heading = GetTemplateChild("Heading") as FrameworkElement;
        bar = new OuroWrapPanel { Spacing = Gap, Grows = false };
        row?.Children.Add(bar);
        Fill();
        Refresh();
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        Refresh();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroPageHeaderAutomationPeer(this);

    protected override FoundationSize MeasureOverride(FoundationSize availableSize)
    {
        Place(availableSize.Width);
        return base.MeasureOverride(availableSize);
    }

    private void Fill()
    {
        if (bar is null) return;
        // As in OuroItemGroup: an action that stays is never taken off the page, so it keeps focus, and focus on one that goes moves to
        // the action that took its place.
        var focused = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as Control;
        var at = focused is null ? -1 : bar.Children.ToList().FindIndex(c => OuroItemGroup.Holds(c, focused));
        foreach (var gone in bar.Children.Where(c => !actions.Any(a => ReferenceEquals(a, c))).ToList()) bar.Children.Remove(gone);
        for (var i = 0; i < actions.Count; i++)
        {
            if (i < bar.Children.Count && ReferenceEquals(bar.Children[i], actions[i])) continue;
            bar.Children.Remove(actions[i]);
            bar.Children.Insert(i, actions[i]);
        }
        if (at < 0) return;
        if (actions.Any(a => OuroItemGroup.Holds(a, focused)))
        {
            if (!ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), focused)) focused!.Focus(FocusState.Keyboard);
        }
        else if (OuroListRules.FocusAfterRemoval(at, actions.Count) is var next and >= 0)
            (FocusManager.FindFirstFocusableElement(actions[next]) as Control ?? actions[next] as Control)?.Focus(FocusState.Keyboard);
    }

    /// <summary>The title's size, and its actions beside it or under it, for the width the header has.</summary>
    private void Place(double width)
    {
        if (title is null || row is null || bar is null) return;
        var (size, lineHeight) = Size == OuroPageHeaderSize.Large ? (width < NarrowWidth ? (40d, 54d) : (60d, 81d)) : Level == OuroHeadingLevel.H2 ? (24d, 32d) : (30d, 36d);
        title.FontSize = size;
        title.LineHeight = lineHeight;
        // Larger text needs more than the line height it has at 100%.
        title.LineStackingStrategy = OuroUI.TextScale > 1 ? LineStackingStrategy.MaxHeight : LineStackingStrategy.BlockLineHeight;
        var any = actions.Count > 0;
        IsStacked = OuroUI.TextScale >= OuroUI.StackAtTextScale || any && Crowds(width, size);
        row.ColumnSpacing = any && !IsStacked ? BlockGap : 0;
        row.RowSpacing = any && IsStacked ? BlockGap : 0;
        Grid.SetRow(bar, IsStacked ? 1 : 0);
        Grid.SetColumn(bar, IsStacked ? 0 : 1);
        bar.HorizontalAlignment = IsStacked ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        bar.VerticalAlignment = VerticalAlignment.Top;
        bar.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        // Beside the title, the actions and the title's first line share a middle: whichever is shorter moves down by half the difference.
        var shift = IsStacked || !any ? 0 : (lineHeight * OuroUI.TextScale - (bar.DesiredSize.Height - bar.Margin.Top)) / 2;
        bar.Margin = new Thickness(0, Math.Max(0, shift), 0, 0);
        if (heading is not null) heading.Margin = new Thickness(0, Math.Max(0, -shift), 0, 0);
    }

    /// <summary>Whether the actions, side by side, leave the title less than its longest word, or less than its room.</summary>
    private bool Crowds(double width, double size)
    {
        var everything = new FoundationSize(double.PositiveInfinity, double.PositiveInfinity);
        probe.FontFamily = title!.FontFamily;
        probe.FontSize = size;
        probe.Text = string.Join("\n", Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        probe.Measure(everything);
        bar!.Visibility = Visibility.Visible;
        bar.Measure(everything);
        var room = Math.Max(probe.DesiredSize.Width, Math.Min(width / 2, TitleRoom * OuroUI.TextScale));
        return bar.DesiredSize.Width + BlockGap + room > width;
    }

    private void Refresh()
    {
        var p = OuroUI.SurfacePaint(this);
        var primary = OuroUI.HighContrast || OuroUI.FillContext(this) is not null ? p.Text : OuroPaint.Readable(OuroUI.Argb(OuroUI.Colors(this).Primary), p.Behind, p.Text);
        if (title is not null)
        {
            title.Foreground = OuroUI.Brush(p.Text);
            AutomationProperties.SetHeadingLevel(title, Level == OuroHeadingLevel.H2 ? AutomationHeadingLevel.Level2 : AutomationHeadingLevel.Level1);
        }
        if (eyebrow is not null)
        {
            eyebrow.Foreground = OuroUI.Brush(primary);
            eyebrow.Visibility = string.IsNullOrEmpty(Eyebrow) ? Visibility.Collapsed : Visibility.Visible;
        }
        if (description is not null)
        {
            description.Foreground = OuroUI.Brush(p.Muted);
            description.MaxWidth = DescriptionWidth * OuroUI.TextScale;
            description.Visibility = string.IsNullOrEmpty(Description) ? Visibility.Collapsed : Visibility.Visible;
        }
        if (media is Border frame)
        {
            frame.CornerRadius = new CornerRadius(OuroUI.Theme.Radius);
            frame.Visibility = Media is null ? Visibility.Collapsed : Visibility.Visible;
        }
        if (content is not null) content.Visibility = Content is null ? Visibility.Collapsed : Visibility.Visible;
        if (line is not null)
        {
            line.Fill = OuroUI.Brush(p.Line);
            line.Visibility = Divider ? Visibility.Visible : Visibility.Collapsed;
        }
        InvalidateMeasure();
        OuroUI.Report(this, "", "page-header", ("title", OuroPaint.Hex(p.Text)), ("eyebrow", OuroPaint.Hex(primary)), ("description", OuroPaint.Hex(p.Muted)), ("behind", OuroPaint.Hex(p.Behind)),
            ("level", Level == OuroHeadingLevel.H2 ? 2 : 1), ("actions", actions.Count), ("stacked", IsStacked),
            ("trimmed", (title?.IsTextTrimmed ?? false) || (eyebrow?.IsTextTrimmed ?? false) || (description?.IsTextTrimmed ?? false)), ("textHeight", Math.Round((title?.ActualHeight ?? 0) + (eyebrow?.ActualHeight ?? 0) + (description?.ActualHeight ?? 0))));
    }
}

/// <summary>A page header to UI Automation: a Group whose title is the heading inside it, so it has no name unless the app gives it one.</summary>
public sealed partial class OuroPageHeaderAutomationPeer(OuroPageHeader owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(OuroPageHeader);

    protected override string GetNameCore() => AutomationProperties.GetName(owner);
}

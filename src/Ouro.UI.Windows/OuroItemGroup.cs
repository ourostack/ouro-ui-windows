// Core's ItemGroup (vendor/core/components/item-group.spec.json): a labelled list of Items, with a line between the rows, an optional
// numbering and a message when it has none. UI Automation sees a List named by its label, each row a ListItem; the Items keep their own
// Invoke pattern. With no rows and an empty message, the message replaces the list and is a Text. The group is not a tab stop; each
// pressable row is its own, in order.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Ouro.UI.Windows;

/// <summary>A labelled list of Items, with a line between the rows, an optional numbering and a message when it has none.</summary>
public sealed partial class OuroItemGroup : Control
{
    /// <summary>Core's metrics, in effective pixels.</summary>
    public const double DividerWidth = 1, OutlineRadius = 12, EmptyPadding = 24;

    private readonly TextBlock heading = new() { TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
    private readonly StackPanel rows = new();
    private readonly Border frame = new();
    private readonly List<OuroItemGroupRow> wrapped = [];
    private StackPanel? root;
    private IReadOnlyList<FrameworkElement> items = [];
    private string label = "", empty = "";
    private OuroItemGroupVariant variant = OuroItemGroupVariant.Divided;
    private bool ordered;

    public OuroItemGroup()
    {
        DefaultStyleKey = typeof(OuroItemGroup);
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetAccessibilityView(heading, AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(message, AccessibilityView.Raw);
        frame.Child = rows;
        OuroUI.Follow(this, Refresh);
        SizeChanged += (_, _) => Refresh();
    }

    /// <summary>A short label above the list that also names it, such as "Recipes".</summary>
    public string Label
    {
        get => label;
        set { label = value; Refresh(); }
    }

    /// <summary>Whether a line is drawn between rows (divided, the default), none (plain), or the whole list sits in one bordered box (outline).</summary>
    public OuroItemGroupVariant Variant
    {
        get => variant;
        set { variant = value; Refresh(); }
    }

    /// <summary>Whether the order matters: a screen reader says each row's place, such as "2 of 5".</summary>
    public bool Ordered
    {
        get => ordered;
        set { ordered = value; Build(); }
    }

    /// <summary>What to show in place of the list when there are no rows, such as "No recipes yet".</summary>
    public string Empty
    {
        get => empty;
        set { empty = value; Refresh(); }
    }

    /// <summary>The rows, in order. Each is one list item to a screen reader; an <see cref="OuroItem"/> is named by its title.</summary>
    public IReadOnlyList<FrameworkElement> Items
    {
        get => items;
        set { items = value; Build(); }
    }

    /// <summary>Whether the empty message is shown instead of the list.</summary>
    internal bool ShowsEmpty => items.Count == 0 && empty.Length > 0;

    /// <summary>The words a screen reader reads for this group: the label, or the empty message when it replaces the list.</summary>
    internal string SpokenName => ShowsEmpty ? empty : label;

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        root?.Children.Clear();
        root = GetTemplateChild("Root") as StackPanel;
        if (root is null) return;
        root.Children.Add(heading);
        root.Children.Add(frame);
        root.Children.Add(message);
        Build();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroItemGroupAutomationPeer(this);

    internal static bool Holds(DependencyObject? ancestor, DependencyObject? node)
    {
        for (; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, ancestor)) return true;
        return false;
    }

    // A row's Item, itself or in the SwipeActions round it.
    private static OuroItem? ItemIn(FrameworkElement? row) => row as OuroItem ?? (row as OuroSwipeActions)?.Content as OuroItem;

    private static bool IsFilled(FrameworkElement? row) => !OuroUI.HighContrast && ItemIn(row)?.FillColors is not null;

    private void Build()
    {
        if (root is null) return;
        // The row that holds focus now, so focus stays in the list through a change: on the same control when it is still a row, else on
        // the row that took its place.
        var focused = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as Control;
        var at = focused is null ? -1 : wrapped.FindIndex(r => Holds(r, focused));
        // An item that stays keeps its row on the page, and only what is new, gone or moved changes. A row must let go of its item itself: once it is off the
        // page, WinUI says the item has no Parent, though adding it to another row still throws.
        foreach (var gone in wrapped.Where(r => !items.Any(i => ReferenceEquals(i, r.Item))).ToList())
        {
            wrapped.Remove(gone);
            rows.Children.Remove(gone);
            gone.Children.Clear();
        }
        foreach (var (item, i) in items.Select((item, i) => (item, i)))
        {
            var row = wrapped.Find(r => ReferenceEquals(r.Item, item));
            if (row is null)
            {
                if (item.Parent is Panel old) old.Children.Remove(item);
                row = new OuroItemGroupRow { Item = item };
                row.Children.Add(item);
            }
            (row.Index, row.Count, row.Ordered) = (i, items.Count, ordered);
            if (i < wrapped.Count && ReferenceEquals(wrapped[i], row)) continue;
            if (wrapped.Remove(row)) rows.Children.Remove(row);
            wrapped.Insert(i, row);
            rows.Children.Insert(i, row);
        }
        Refresh();
        if (at < 0) return;
        if (focused is not null && items.Any(it => Holds(it, focused)))
        {
            if (!ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), focused)) focused.Focus(FocusState.Keyboard);
        }
        else if (OuroListRules.FocusAfterRemoval(at, wrapped.Count) is var next and >= 0)
            (FocusManager.FindFirstFocusableElement(wrapped[next]) as Control)?.Focus(FocusState.Keyboard);
    }

    private void Refresh()
    {
        if (root is null) return;
        var p = OuroUI.SurfacePaint(this);
        var showsEmpty = ShowsEmpty;
        heading.Text = label;
        heading.Foreground = OuroUI.Brush(p.Text);
        heading.Visibility = label.Length > 0 && !showsEmpty ? Visibility.Visible : Visibility.Collapsed;
        // Lined up with the words of rows that have room at their sides. Beside one filled row among others it stays at the edge, where the others' words are.
        var inset = variant == OuroItemGroupVariant.Outline ? 0 : items.Count > 0 && items.All(IsFilled) ? OuroItem.Gap : items.Any(i => ItemIn(i) is { IsPressable: true }) ? OuroItem.PressableInset : 0;
        heading.Margin = new Thickness(inset, 0, inset, 8);
        message.Text = empty;
        message.Foreground = OuroUI.Brush(p.Muted);
        message.Padding = new Thickness(EmptyPadding);
        message.Visibility = showsEmpty ? Visibility.Visible : Visibility.Collapsed;
        frame.Visibility = showsEmpty ? Visibility.Collapsed : Visibility.Visible;
        frame.BorderBrush = OuroUI.Brush(p.Line);
        frame.BorderThickness = new Thickness(variant == OuroItemGroupVariant.Outline ? DividerWidth : 0);
        frame.CornerRadius = new CornerRadius(variant == OuroItemGroupVariant.Outline ? OutlineRadius : 0);
        foreach (var row in wrapped)
        {
            row.BorderBrush = OuroUI.Brush(p.Line);
            var line = OuroListRules.LineAbove(variant, row.Index, IsFilled(row.Item), row.Index > 0 && IsFilled(items[row.Index - 1]));
            row.BorderThickness = new Thickness(0, line ? DividerWidth : 0, 0, 0);
        }
        var words = showsEmpty ? message : heading;
        OuroUI.Report(this, "", "item-group",
            ("label", OuroPaint.Hex(p.Text)), ("empty", OuroPaint.Hex(p.Muted)), ("line", OuroPaint.Hex(p.Line)), ("behind", OuroPaint.Hex(p.Behind)),
            ("variant", variant), ("ordered", ordered), ("items", items.Count), ("showsEmpty", showsEmpty),
            ("trimmed", words.IsTextTrimmed), ("textHeight", Math.Round(words.ActualHeight - words.Padding.Top - words.Padding.Bottom)));
    }
}

/// <summary>One row of an item group: its Item, with the line above it, a ListItem to UI Automation.</summary>
internal sealed partial class OuroItemGroupRow : Grid
{
    public FrameworkElement? Item { get; set; }

    public int Index { get; set; }

    public int Count { get; set; }

    public bool Ordered { get; set; }

    /// <summary>The row's words: the name the app gave the element, else an <see cref="OuroItem"/>'s title.</summary>
    public string Words => Item is null ? "" : AutomationProperties.GetName(Item) is { Length: > 0 } name ? name : Item is OuroItem i ? i.Title : "";

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroItemGroupRowAutomationPeer(this);
}

/// <summary>A row to UI Automation: a ListItem named by its words, and for an ordered list its place.</summary>
internal sealed partial class OuroItemGroupRowAutomationPeer(OuroItemGroupRow owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

    protected override string GetClassNameCore() => "OuroItemGroupRow";

    protected override string GetNameCore() => OuroListRules.RowName(owner.Words, owner.Index, owner.Count, owner.Ordered);

    protected override bool IsKeyboardFocusableCore() => false;
}

/// <summary>An item group to UI Automation: a List named by its label, or its empty message as a Text when it has no rows.</summary>
public sealed partial class OuroItemGroupAutomationPeer(OuroItemGroup owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => owner.ShowsEmpty ? AutomationControlType.Text : AutomationControlType.List;

    protected override string GetClassNameCore() => nameof(OuroItemGroup);

    protected override string GetNameCore() => owner.SpokenName;

    protected override bool IsKeyboardFocusableCore() => false;
}

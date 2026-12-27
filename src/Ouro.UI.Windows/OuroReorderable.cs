// Core's Reorderable (vendor/core/components/reorderable.spec.json): a list the person puts in order. It is a WinUI ListView with CanReorderItems and
// CanDragItems, so a drag works; each row's handle is a Button that opens a MenuFlyout of moves, so dragging is never the only way; and a handle takes Space to
// pick the row up, the arrows to move it, Space to drop it and Escape to put it back. Every move is announced through UI Automation notifications with its
// place ("Position 2 of 5"), and focus stays on the moved row's handle.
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
using CoreVirtualKeyStates = global::Windows.UI.Core.CoreVirtualKeyStates;
using VirtualKey = global::Windows.System.VirtualKey;

namespace Ouro.UI.Windows;

/// <summary>One row of a reorderable list: an id the app keeps, the label the handle and the announcements use, and what the row shows.</summary>
public sealed class OuroReorderableRow
{
    public OuroReorderableRow(string id, string label, UIElement? content = null)
    {
        Id = id;
        Label = label;
        Content = content;
    }

    /// <summary>The row's id, which the app keeps across moves.</summary>
    public string Id { get; }

    /// <summary>The row's words: the handle is "Reorder {label}", and a move says it.</summary>
    public string Label { get; }

    /// <summary>What the row shows; with none, its label.</summary>
    public UIElement? Content { get; }
}

/// <summary>A row moved: the new order of ids, and the move itself.</summary>
public sealed class OuroReorderedEventArgs : EventArgs
{
    public OuroReorderedEventArgs(IReadOnlyList<string> order, string id, int from, int to)
    {
        Order = order;
        Id = id;
        From = from;
        To = to;
    }

    /// <summary>The ids in their new order.</summary>
    public IReadOnlyList<string> Order { get; }

    /// <summary>The row that moved.</summary>
    public string Id { get; }

    /// <summary>Where it was, counting from 0.</summary>
    public int From { get; }

    /// <summary>Where it is, counting from 0.</summary>
    public int To { get; }
}

/// <summary>A list the person puts in order: a drag handle on each row and a menu of moves, each move announced.</summary>
public sealed partial class OuroReorderable : Control
{
    /// <summary>Core's metrics, in effective pixels: the handle's target and its icon.</summary>
    public const double HandleTarget = 44, HandleIcon = 20;

    private readonly ListView list = new() { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false, AllowDrop = true, CanReorderItems = true, CanDragItems = true };
    private readonly Dictionary<string, (Grid Row, OuroReorderHandle Handle, OuroReorderableRow Source)> parts = new();
    private Grid? root;
    private string label = "", reason = "";
    private bool disabled;
    private IReadOnlyList<OuroReorderableRow> rows = [];
    private string? picked;
    private int pickedFrom;
    private int dragFrom = -1;
    private int moving;
    private bool space;

    public OuroReorderable()
    {
        DefaultStyleKey = typeof(OuroReorderable);
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetVerticalScrollMode(list, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Hidden);
        list.ContainerContentChanging += (_, e) =>
        {
            e.ItemContainer.IsTabStop = false;
            if (e.Item is Grid { Tag: string id } && parts.TryGetValue(id, out var part)) AutomationProperties.SetName(e.ItemContainer, part.Source.Label);
            e.ItemContainer.Padding = new Thickness(0);
            e.ItemContainer.MinHeight = 0;
            e.ItemContainer.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        };
        // Tab stops at every handle. The list is one stop to WinUI, so it is entered at the first handle, or going back at the last, and Tabs goes between them:
        // asked to make each its own stop (TabNavigation Local), WinUI's ListView sometimes kept focus on a middle row.
        list.GettingFocus += (_, e) =>
        {
            if (e.Direction is not (FocusNavigationDirection.Next or FocusNavigationDirection.Previous) || OuroFocus.Holds(list, e.OldFocusedElement) || list.Items.Count == 0) return;
            var row = (Grid)list.Items[e.Direction == FocusNavigationDirection.Next ? 0 : list.Items.Count - 1];
            if (parts.TryGetValue((string)row.Tag, out var part)) e.TrySetNewFocusedElement(part.Handle);
        };
        // The list sees every press, because its row takes the pointer; a press and release on a handle's own square opens that handle's menu.
        list.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            tapped = HandleAt(e);
            if (tapped is { } id) Press(parts[id].Handle, true);
        }), true);
        list.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, e) =>
        {
            var id = tapped;
            tapped = null;
            foreach (var part in parts.Values) Press(part.Handle, false);
            if (id is null || HandleAt(e) != id) return;
            parts[id].Handle.Focus(FocusState.Pointer);
            var handle = parts[id].Handle;
            if (!Locked) DispatcherQueue.TryEnqueue(() => Menu(id).ShowAt(handle));
        }), true);
        list.AddHandler(PointerCanceledEvent, new PointerEventHandler((_, _) => Cancel()), true);
        list.DragItemsStarting += (_, e) => dragFrom = e.Items.Count == 0 ? -1 : list.Items.IndexOf(e.Items[0]);
        list.DragItemsCompleted += (_, e) => Dropped(e.Items.Count == 0 ? null : e.Items[0] as Grid);
        OuroUI.Follow(this, Refresh);
        SizeChanged += (_, _) => Refresh();
    }

    /// <summary>Raised when a row moves, by a drag, the menu or the keyboard: once per move, and for a pick-up once when the row is dropped.</summary>
    public event EventHandler<OuroReorderedEventArgs>? Reordered;

    /// <summary>What the list is, such as "Playlist". It names the list and the move announcements.</summary>
    public string Label
    {
        get => label;
        set { label = value; Refresh(); }
    }

    /// <summary>Whether the order is locked: handles stay in the tab order but do nothing, and are marked unavailable.</summary>
    public bool Disabled
    {
        get => disabled;
        set { disabled = value; Refresh(); }
    }

    /// <summary>Why the order is locked, such as "Sorted by date"; read out as part of each handle's name. Setting it alone locks the order.</summary>
    public string DisabledReason
    {
        get => reason;
        set { reason = value; Refresh(); }
    }

    /// <summary>The rows, in order.</summary>
    public IReadOnlyList<OuroReorderableRow> Rows
    {
        get => rows;
        set { rows = value; Build(); }
    }

    internal bool Locked => OuroListRules.Locked(disabled, reason);

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        root = GetTemplateChild("Root") as Grid;
        if (root is null) return;
        root.Children.Clear();
        root.Children.Add(list);
        Build();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroReorderableAutomationPeer(this);

    private IReadOnlyList<string> Order => list.Items.OfType<Grid>().Select(g => (string)g.Tag).ToList();

    private static FrameworkElement? FirstText(DependencyObject? node)
    {
        if (node is TextBlock text) return text;
        if (node is null) return null;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FirstText(VisualTreeHelper.GetChild(node, i)) is { } found) return found;
        return null;
    }

    private void Announce(string words)
    {
        if (FrameworkElementAutomationPeer.CreatePeerForElement(this) is { } peer)
            peer.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, words, "ouro-reorder");
    }

    private string Moved(string id) => $"{label}: {parts[id].Source.Label}. {OuroListRules.Position(list.Items.IndexOf(parts[id].Row), list.Items.Count)}";

    // A move takes the row out of the list and puts it back, which drops focus from its handle; the handle takes it again once the row is laid out, and a pick-up
    // is not ended by the focus that leaves in between.
    private void FocusHandle(string id)
    {
        moving++;
        void Land(int tries) => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (parts.TryGetValue(id, out var part))
            {
                list.UpdateLayout();
                // The list may not have made the row's container yet, and then the handle can't take focus; ten passes is far more than it has needed.
                if (!part.Handle.Focus(FocusState.Keyboard) && tries > 1)
                {
                    Land(tries - 1);
                    return;
                }
            }
            moving--;
        });
        Land(10);
    }

    private void Place(string id, int to, bool raise)
    {
        var part = parts[id];
        var from = list.Items.IndexOf(part.Row);
        to = Math.Clamp(to, 0, list.Items.Count - 1);
        if (from < 0 || from == to) return;
        moving++;
        list.Items.RemoveAt(from);
        list.Items.Insert(to, part.Row);
        moving--;
        Refresh();
        Announce(Moved(id));
        if (raise) Reordered?.Invoke(this, new OuroReorderedEventArgs(Order, id, from, to));
        FocusHandle(id);
    }

    private void Dropped(Grid? row)
    {
        var from = dragFrom;
        dragFrom = -1;
        if (row?.Tag is not string id || from < 0) return;
        var to = list.Items.IndexOf(row);
        if (to < 0 || to == from) return;
        Refresh();
        Announce(Moved(id));
        Reordered?.Invoke(this, new OuroReorderedEventArgs(Order, id, from, to));
        FocusHandle(id);
    }

    private void Release(string id, bool keep)
    {
        if (picked != id) return;
        picked = null;
        var at = list.Items.IndexOf(parts[id].Row);
        if (!keep) Place(id, pickedFrom, false);
        else if (at != pickedFrom) Reordered?.Invoke(this, new OuroReorderedEventArgs(Order, id, pickedFrom, at));
        Announce(keep ? $"{parts[id].Source.Label} dropped. {OuroListRules.Position(at, list.Items.Count)}" : $"{parts[id].Source.Label} put back. {OuroListRules.Position(pickedFrom, list.Items.Count)}");
    }

    // Tab from one row's handle to the next, or the one before; past the ends Tab leaves the list by itself.
    private void Tabs(int at, KeyRoutedEventArgs e)
    {
        var back = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        var to = at + (back ? -1 : 1);
        if (to < 0 || to >= list.Items.Count) return;
        e.Handled = parts[(string)((Grid)list.Items[to]).Tag].Handle.Focus(FocusState.Keyboard);
    }

    private void Keys(string id, KeyRoutedEventArgs e)
    {
        var at = list.Items.IndexOf(parts[id].Row);
        if (e.Key == VirtualKey.Tab) Tabs(at, e);
        if (Locked) return;
        switch (e.Key)
        {
            case VirtualKey.Space:
                space = true;
                e.Handled = true;
                if (e.KeyStatus.WasKeyDown) break;
                if (picked == id) Release(id, true);
                else
                {
                    picked = id;
                    pickedFrom = at;
                    Announce($"{parts[id].Source.Label} picked up. {OuroListRules.Position(at, list.Items.Count)}");
                }
                break;
            case VirtualKey.Escape when picked == id:
                e.Handled = true;
                Release(id, false);
                break;
            case VirtualKey.Up or VirtualKey.Down when picked == id:
                e.Handled = true;
                Place(id, OuroListRules.MoveTarget(at, list.Items.Count, e.Key == VirtualKey.Up ? OuroMove.Up : OuroMove.Down), false);
                break;
        }
    }

    private MenuFlyout Menu(string id)
    {
        var menu = new MenuFlyout();
        // However it closes (a move, Escape or a press outside), focus is back on the row's handle, wherever the row went.
        menu.Closed += (_, _) => FocusHandle(id);
        var at = list.Items.IndexOf(parts[id].Row);
        foreach (var (text, move) in new[] { ("Move up", OuroMove.Up), ("Move down", OuroMove.Down), ("Move to top", OuroMove.Top), ("Move to bottom", OuroMove.Bottom) })
        {
            var target = OuroListRules.MoveTarget(at, list.Items.Count, move);
            var item = new MenuFlyoutItem { Text = text, IsEnabled = target != at };
            item.Click += (_, _) => Place(id, target, true);
            menu.Items.Add(item);
        }
        return menu;
    }

    private OuroReorderHandle Handle(string id)
    {
        var handle = new OuroReorderHandle { Width = HandleTarget, Height = HandleTarget, Padding = new Thickness(0), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, UseSystemFocusVisuals = true };
        var icon = new FontIcon { Glyph = "\uE76F", FontSize = HandleIcon, FontFamily = new FontFamily("Segoe Fluent Icons"), IsTextScaleFactorEnabled = false };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        handle.Content = icon;
        handle.Click += (_, _) =>
        {
            if (space || Locked) return;
            Menu(id).ShowAt(handle);
        };
        handle.Key = e => Keys(id, e);
        handle.AddHandler(KeyUpEvent, new KeyEventHandler((_, _) => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => space = false)), true);
        handle.LostFocus += (_, _) =>
        {
            if (moving == 0) Release(id, true);
        };
        handle.RegisterPropertyChangedCallback(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase.IsPressedProperty, (_, _) => Press(handle, handle.IsPressed));
        // A pointer never reaches the handle: a Button takes the pointer on a press, and then the list's drag, which starts from the row, never begins (#72). The
        // row passes a press or tap on the handle's own square to it instead; UI Automation and the keyboard still reach the Button itself.
        handle.IsHitTestVisible = false;
        return handle;
    }

    private string? tapped;

    private string? HandleAt(PointerRoutedEventArgs e) => parts.FirstOrDefault(p => OnHandle(p.Value.Handle, e.GetCurrentPoint(p.Value.Handle).Position)).Key;

    private void Cancel()
    {
        tapped = null;
        foreach (var part in parts.Values) Press(part.Handle, false);
    }

    private void Press(OuroReorderHandle handle, bool pressed)
    {
        handle.CenterPoint = new Vector3((float)handle.ActualWidth / 2, (float)handle.ActualHeight / 2, 0);
        var s = pressed && !Locked ? OuroUI.PressScale : 1f;
        handle.ScaleTransition = OuroUI.AnimationsEnabled ? new Vector3Transition { Duration = TimeSpan.FromMilliseconds(OuroTokens.Duration.Press) } : null;
        handle.Scale = new Vector3(s, s, 1);
    }

    private static bool OnHandle(OuroReorderHandle handle, global::Windows.Foundation.Point at) => at.X >= 0 && at.Y >= 0 && at.X <= handle.ActualWidth && at.Y <= handle.ActualHeight;

    private void Build()
    {
        if (root is null) return;
        var focused = parts.Where(p => p.Value.Handle.FocusState != FocusState.Unfocused).Select(p => p.Key).FirstOrDefault();
        moving++;
        picked = null;
        parts.Clear();
        list.Items.Clear();
        foreach (var source in rows)
        {
            var handle = Handle(source.Id);
            var row = new Grid { Tag = source.Id, MinHeight = HandleTarget, ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } } };
            var words = source.Content ?? new TextBlock { Text = source.Label, TextWrapping = TextWrapping.Wrap, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
            if (words is FrameworkElement shown) shown.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(words);
            Grid.SetColumn(handle, 1);
            row.Children.Add(handle);
            parts[source.Id] = (row, handle, source);
            list.Items.Add(row);
        }
        moving--;
        Refresh();
        if (focused is not null && parts.ContainsKey(focused)) FocusHandle(focused);
    }

    private void Refresh()
    {
        if (root is null) return;
        var p = OuroUI.SurfacePaint(this);
        var locked = Locked;
        MinHeight = HandleTarget;
        AutomationProperties.SetName(list, label);
        list.CanReorderItems = !locked;
        list.CanDragItems = !locked;
        list.Background = OuroUI.Brush(0);
        foreach (var key in new[] { "ListViewItemBackground", "ListViewItemBackgroundPointerOver", "ListViewItemBackgroundPressed", "ListViewItemBackgroundSelected", "ListViewItemBackgroundSelectedPointerOver", "ListViewItemBackgroundSelectedPressed", "ListViewItemBackgroundDisabled" })
            list.Resources[key] = OuroUI.Brush(0);
        foreach (var (row, handle, source) in list.Items.OfType<Grid>().Select(g => parts[(string)g.Tag]))
        {
            var index = list.Items.IndexOf(row);
            row.BorderBrush = OuroUI.Brush(p.Line);
            row.BorderThickness = new Thickness(0, OuroListRules.LineAbove(OuroItemGroupVariant.Divided, index) ? 1 : 0, 0, 0);
            handle.Locked = locked;
            handle.Opacity = locked ? 0.5 : 1;
            handle.Background = OuroUI.Brush(0);
            handle.Foreground = OuroUI.Brush(p.Muted);
            foreach (var key in new[] { "ButtonBackground", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed" }) handle.Resources[key] = OuroUI.Brush(0);
            foreach (var key in new[] { "ButtonForegroundPointerOver", "ButtonForegroundPressed" }) handle.Resources[key] = OuroUI.Brush(p.Muted);
            OuroNames.Set(handle, OuroListRules.HandleName(source.Label, reason));
            if (row.Children[0] is TextBlock words) words.Foreground = OuroUI.Brush(p.Text);
        }
        var firstWords = list.Items.OfType<Grid>().FirstOrDefault() is { } first ? FirstText(first.Children[0]) : null;
        var names = list.Items.OfType<Grid>().Select(g => parts[(string)g.Tag]).ToList();
        OuroUI.Report(this, "", "reorderable",
            ("label", label), ("words", OuroPaint.Hex(p.Text)), ("handle", OuroPaint.Hex(p.Muted)), ("behind", OuroPaint.Hex(p.Behind)), ("locked", locked), ("rows", names.Count),
            ("rowLabels", string.Join("|", names.Select(n => n.Source.Label))), ("handleNames", string.Join("|", names.Select(n => OuroListRules.HandleName(n.Source.Label, reason)))),
            ("pressScale", OuroUI.PressScale), ("trimmed", (firstWords as TextBlock)?.IsTextTrimmed ?? false), ("textHeight", Math.Round(firstWords?.ActualHeight ?? 0)));
    }
}

/// <summary>A row's handle: a Button that stays in the tab order while the order is locked, and says it is unavailable.</summary>
internal sealed class OuroReorderHandle : Button
{
    /// <summary>Whether the order is locked, so the handle is marked unavailable.</summary>
    internal bool Locked { get; set; }

    /// <summary>Sees each key before the Button does, which would take Space as a press and never raise KeyDown for it.</summary>
    internal Action<KeyRoutedEventArgs>? Key { get; set; }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        Key?.Invoke(e);
        if (!e.Handled) base.OnKeyDown(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroReorderHandleAutomationPeer(this);
}

internal sealed class OuroReorderHandleAutomationPeer : ButtonAutomationPeer
{
    private readonly OuroReorderHandle owner;

    public OuroReorderHandleAutomationPeer(OuroReorderHandle owner) : base(owner) => this.owner = owner;

    protected override bool IsEnabledCore() => !owner.Locked && base.IsEnabledCore();
}

/// <summary>A reorderable list to UI Automation: a Group named by its label, not a tab stop; each row's handle is a tab stop.</summary>
public sealed partial class OuroReorderableAutomationPeer(OuroReorderable owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(OuroReorderable);

    protected override string GetNameCore() => owner.Label;

    protected override bool IsKeyboardFocusableCore() => false;
}

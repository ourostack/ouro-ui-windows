// Core's MessageList (vendor/core/components/message-list.spec.json): a conversation, the messages in order in a labelled,
// scrolling region that opens at the newest one. UI Automation sees a List named by its label with a ListItem per message; a
// message from someone else that arrives after the list is in use raises one polite notification, "author: text", and the
// person's own messages and the history the list opened with raise none. A "Jump to latest" button appears once the reader
// scrolls up and a "Load older messages" button sits above the first message when older ones can be loaded; both are at least
// 44 by 44 epx and reachable by Tab.
using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using VirtualKey = global::Windows.System.VirtualKey;

namespace Ouro.UI.Windows;

/// <summary>A conversation of <see cref="OuroMessage"/>s that opens at the newest. Use <see cref="OuroMessage"/> alone for a single note.</summary>
public sealed partial class OuroMessageList : Control
{
    private readonly Rows list = new() { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false, IsTabStop = false, ItemContainerTransitions = new() };
    // Tab into a ListView looks for a row to focus, and a message takes no focus, so Tab would pass the list by. This is the stop instead.
    private readonly RowsPane pane = new() { IsTabStop = false, UseSystemFocusVisuals = true, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ObservableCollection<OuroListMessage> rows = [];
    private readonly HashSet<ListViewItem> realized = [];
    private readonly OuroButton older = new() { Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly OuroButton jump = new() { Tone = OuroTone.Primary, Variant = OuroVariant.Solid, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8) };
    private Grid? root;
    private ScrollViewer? scroller;
    private ItemsUpdatingScrollMode scrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
    private string label = "", jumpLabel = "Jump to latest", olderLabel = "Load older messages", slot = "";
    private bool hasOlder;
    private bool openAtNewest;
    private bool refreshing;
    private long heightChanged;
    private int notified;
    private IReadOnlyList<OuroListMessage> messages = [];

    public OuroMessageList()
    {
        DefaultStyleKey = typeof(OuroMessageList);
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        list.ItemTemplate = (DataTemplate)XamlReader.Load("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Grid /></DataTemplate>");
        // Windows' own row paints itself under the pointer; a message is not something to press.
        list.ItemContainerStyle = (Style)XamlReader.Load("""
            <Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ListViewItem'>
              <Setter Property='Template'>
                <Setter.Value>
                  <ControlTemplate TargetType='ListViewItem'>
                    <ContentPresenter Content='{TemplateBinding Content}' ContentTemplate='{TemplateBinding ContentTemplate}' HorizontalContentAlignment='Stretch' />
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>
            """);
        list.ItemsSource = rows;
        list.ContainerContentChanging += (_, e) =>
        {
            if (e.ItemContainer is not ListViewItem item) return;
            if (e.InRecycleQueue)
            {
                realized.Remove(item);
                return;
            }
            if (e.Item is not OuroListMessage message) return;
            realized.Add(item);
            Fill(item, message);
            e.Handled = true;
        };
        list.Loaded += (_, _) => OnListLoaded();
        pane.Content = list;
        pane.PreviewKeyDown += OnPanePreviewKeyDown;
        older.Click += (_, _) => LoadOlder?.Invoke(this, EventArgs.Empty);
        jump.Click += (_, _) => ToNewest();
        OuroUI.Follow(this, Refresh);
        SizeChanged += (_, _) => Refresh();
    }

    /// <summary>What the conversation is, spoken: "Conversation with Ouro". Required.</summary>
    public string Label
    {
        get => label;
        set { label = value; Refresh(); }
    }

    /// <summary>The jump button's name, for other languages.</summary>
    public string JumpLabel
    {
        get => jumpLabel;
        set { jumpLabel = value; Refresh(); }
    }

    /// <summary>Older messages can be loaded: a button above the first message raises <see cref="LoadOlder"/>.</summary>
    public bool HasOlder
    {
        get => hasOlder;
        set
        {
            // The button's room goes to the list when it leaves, so the messages would move up.
            var place = hasOlder && !value ? Place() : null;
            hasOlder = value;
            Refresh();
            Restore(place);
        }
    }

    /// <summary>The load-older button's name, for other languages.</summary>
    public string OlderLabel
    {
        get => olderLabel;
        set { olderLabel = value; Refresh(); }
    }

    /// <summary>The messages, one per line as "id: author | time | text | mine" separated by semicolons or new lines.</summary>
    public string Messages
    {
        get => slot;
        set => Update(value);
    }

    /// <summary>The load-older button was pressed.</summary>
    public event EventHandler? LoadOlder;

    /// <summary>A message from someone else arrived while the list is in use; the event argument is the words announced, "author: text".</summary>
    public event EventHandler<string>? NewMessage;

    internal bool Trimmed => realized.Any(item => item.ContentTemplateRoot is Grid grid && grid.Children.OfType<OuroMessage>().Any(m => m.Trimmed));

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        root = GetTemplateChild("Root") as Grid;
        if (root is not null && !root.Children.Contains(pane))
        {
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(pane, 1);
            Grid.SetRow(jump, 1);
            root.Children.Add(older);
            root.Children.Add(pane);
            root.Children.Add(jump);
        }
        Refresh();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroMessageListAutomationPeer(this);

    private void Update(string value)
    {
        var before = messages;
        var wasAtBottom = before.Count == 0 || scroller is null || OuroChatRules.AtBottom(scroller.VerticalOffset, scroller.ScrollableHeight);
        slot = value;
        messages = OuroChatRules.ParseMessages(value);
        var follow = OuroChatRules.FollowsNewest(before, messages, wasAtBottom);
        var place = follow ? null : Place();
        SetScrollMode(follow ? ItemsUpdatingScrollMode.KeepLastItemInView : ItemsUpdatingScrollMode.KeepItemsInView);
        OuroChatRules.ReconcileMessages(rows, messages);
        foreach (var m in OuroChatRules.ToAnnounce(before, messages)) Announce(m);
        if (follow)
        {
            openAtNewest = true;
            if (list.IsLoaded)
            {
                list.UpdateLayout();
                ToNewest();
                openAtNewest = false;
            }
        }
        else Restore(place);
        Refresh();
    }

    /// <summary>The first message in view and how far down it starts, or nothing before the list is on screen.</summary>
    private (string Id, double Top)? Place()
    {
        if (scroller is null || !list.IsLoaded) return null;
        var top = list.TransformToVisual(this).TransformPoint(default).Y;
        return realized.Where(item => item.IsLoaded && list.ItemFromContainer(item) is OuroListMessage)
            .Select(item => (((OuroListMessage)list.ItemFromContainer(item)).Id, Top: Top(item), item.ActualHeight))
            .Where(row => row.Top + row.ActualHeight > top + 0.5 && row.Top < top + list.ActualHeight)
            .OrderBy(row => row.Top)
            .Select(row => ((string, double)?)(row.Id, row.Top))
            .FirstOrDefault();
    }

    private double Top(ListViewItem item) => item.TransformToVisual(this).TransformPoint(default).Y;

    // The panel keeps the place only while its rows' heights are known and it isn't at the very top, so put it back exactly.
    private void Restore((string Id, double Top)? place)
    {
        if (place is not { } kept || scroller is null) return;
        var at = 0;
        while (at < rows.Count && rows[at].Id != kept.Id) at++;
        if (at == rows.Count) return;
        for (var tries = 0; tries < 3; tries++)
        {
            list.UpdateLayout();
            if (list.ContainerFromIndex(at) is not ListViewItem item)
            {
                list.ScrollIntoView(rows[at], ScrollIntoViewAlignment.Leading);
                continue;
            }
            var moved = Top(item) - kept.Top;
            if (Math.Abs(moved) < 0.5) return;
            scroller.ChangeView(null, scroller.VerticalOffset + moved, null, true);
        }
    }

    private void OnListLoaded()
    {
        var viewer = FindScrollViewer(list);
        if (!ReferenceEquals(scroller, viewer))
        {
            if (scroller is not null)
            {
                scroller.ViewChanged -= OnViewChanged;
                scroller.UnregisterPropertyChangedCallback(ScrollViewer.ScrollableHeightProperty, heightChanged);
            }
            scroller = viewer;
            if (scroller is not null)
            {
                scroller.ViewChanged += OnViewChanged;
                heightChanged = scroller.RegisterPropertyChangedCallback(ScrollViewer.ScrollableHeightProperty, (_, _) => RefreshSoon());
            }
        }
        SetScrollMode(scrollMode);
        if (openAtNewest)
        {
            list.UpdateLayout();
            ToNewest();
            openAtNewest = false;
        }
        Refresh();
    }

    // Larger text or a narrower window can make the rows taller with no scroll and no new message. The height changes during layout, so wait for that to end.
    private void RefreshSoon()
    {
        if (refreshing) return;
        refreshing = DispatcherQueue.TryEnqueue(() =>
        {
            refreshing = false;
            RefreshPlace();
        });
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e) => RefreshPlace();

    // Both run while a person scrolls, as rows are built and their heights learned, where only these can change. The self-report reads every built row.
    private void RefreshPlace()
    {
        if (OuroUI.SelfReport)
        {
            Refresh();
            return;
        }
        ShowTabStop();
        ShowJump();
    }

    private void ShowTabStop() => pane.IsTabStop = scroller is { ScrollableHeight: > 1 };

    private void ShowJump() => Show(jump, scroller is not null && !OuroChatRules.AtBottom(scroller.VerticalOffset, scroller.ScrollableHeight));

    private void SetScrollMode(ItemsUpdatingScrollMode mode)
    {
        scrollMode = mode;
        if (list.ItemsPanelRoot is ItemsStackPanel panel) panel.ItemsUpdatingScrollMode = mode;
    }

    private void ToNewest()
    {
        if (rows.Count == 0) return;
        list.ScrollIntoView(rows[^1]);
        list.UpdateLayout();
        scroller?.ChangeView(null, scroller.ScrollableHeight, null, true);
    }

    private void ToOldest()
    {
        if (rows.Count == 0) return;
        list.ScrollIntoView(rows[0]);
        scroller?.ChangeView(null, 0, null, true);
    }

    private void OnPanePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (scroller is null) return;
        var offset = scroller.VerticalOffset;
        switch (e.Key)
        {
            case VirtualKey.Up:
                scroller.ChangeView(null, Math.Max(0, offset - 48), null, true);
                break;
            case VirtualKey.Down:
                scroller.ChangeView(null, Math.Min(scroller.ScrollableHeight, offset + 48), null, true);
                break;
            case VirtualKey.PageUp:
                scroller.ChangeView(null, Math.Max(0, offset - scroller.ViewportHeight), null, true);
                break;
            case VirtualKey.PageDown:
                scroller.ChangeView(null, Math.Min(scroller.ScrollableHeight, offset + scroller.ViewportHeight), null, true);
                break;
            case VirtualKey.Home:
                ToOldest();
                break;
            case VirtualKey.End:
                ToNewest();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer viewer) return viewer;
            if (FindScrollViewer(child) is { } found) return found;
        }
        return null;
    }

    private static void Fill(ListViewItem item, OuroListMessage message)
    {
        item.Padding = new Thickness(0);
        item.Margin = new Thickness(0, 0, 0, OuroChatRules.MessageGap);
        item.MinHeight = 0;
        item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        item.IsTabStop = false;
        AutomationProperties.SetName(item, OuroChatRules.MessageName(message.Author, message.Time, message.Text, false, false));
        if (item.ContentTemplateRoot is not Grid grid) return;
        if (grid.Children.OfType<OuroMessage>().FirstOrDefault() is not { } view)
        {
            view = new OuroMessage();
            AutomationProperties.SetAccessibilityView(view, AccessibilityView.Raw);
            grid.Children.Add(view);
        }
        view.Fill(message);
    }

    private void Announce(OuroListMessage m)
    {
        var words = OuroChatRules.Announcement(m);
        notified++;
        if (FrameworkElementAutomationPeer.CreatePeerForElement(this) is { } peer)
            peer.RaiseNotificationEvent(AutomationNotificationKind.ItemAdded, AutomationNotificationProcessing.All, words, "ouro-message");
        NewMessage?.Invoke(this, words);
    }

    // A button that goes while focus is on it hands focus to the conversation, not to the top of the page.
    private void Show(OuroButton button, bool shown)
    {
        if (!shown && button.FocusState != FocusState.Unfocused) pane.Focus(FocusState.Programmatic);
        button.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Refresh()
    {
        if (root is null) return;
        var p = OuroUI.SurfacePaint(this);
        older.Label = olderLabel;
        ShowTabStop();
        AutomationProperties.SetName(pane, label);
        Show(older, hasOlder);
        jump.Label = jumpLabel;
        ShowJump();
        OuroUI.Report(this, "", "message-list",
            ("words", OuroPaint.Hex(p.Text)), ("behind", OuroPaint.Hex(p.Behind)),
            ("messages", messages.Count), ("hasOlder", hasOlder), ("olderName", olderLabel),
            ("announce", "polite"), ("notified", notified),
            ("realized", realized.Count), ("trimmed", Trimmed),
            ("textHeight", Math.Round(realized
                .Where(item => item.ContentTemplateRoot is Grid)
                .SelectMany(item => ((Grid)item.ContentTemplateRoot).Children.OfType<OuroMessage>())
                .Sum(m => m.TextHeight))));
    }
}

/// <summary>What Tab stops at in a list longer than its view, where the keys scroll it.</summary>
internal sealed partial class RowsPane : ContentControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new RowsPaneAutomationPeer(this);
}

internal sealed partial class RowsPaneAutomationPeer(RowsPane owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
}

/// <summary>The list's rows. The message list is already the List a screen reader hears, so this is the pane it scrolls in.</summary>
internal sealed partial class Rows : ListView
{
    protected override AutomationPeer OnCreateAutomationPeer() => new RowsAutomationPeer(this);
}

internal sealed partial class RowsAutomationPeer(Rows owner) : ListViewAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
}

/// <summary>A message list to UI Automation: a List named by its label, never a tab stop. Its messages are ListItems in order.</summary>
public sealed partial class OuroMessageListAutomationPeer(OuroMessageList owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

    protected override string GetClassNameCore() => nameof(OuroMessageList);

    protected override string GetNameCore() => owner.Label;

    protected override bool IsKeyboardFocusableCore() => false;
}

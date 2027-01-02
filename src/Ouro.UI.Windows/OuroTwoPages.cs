// Two of an app's own pages, side by side or above and below a fold where there is room for both, and the main one alone where there
// isn't (core's Screen.TwoPages). Where they go is core's rule (OuroScreenRules.TwoPagesLayout), from the part's own size: a docked touch
// keyboard covers the page it is over and never changes which pages show.
//
// A page without room is Collapsed and never taken away, so its text, its choices and everything it has loaded are as they were. Its
// scroll place is kept by what was at the top of it, because the page may come back at another width.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Ouro.Actions;
using Rect = global::Windows.Foundation.Rect;
using Size = global::Windows.Foundation.Size;

namespace Ouro.UI.Windows;

/// <summary>Two pages of an app's own, side by side or above and below a fold where there is room for both, and the main one alone where there isn't.</summary>
public sealed partial class OuroTwoPages : UserControl
{
    private readonly PagesPanel panel;
    // Over the second page's first edge, so it takes no room from either.
    private readonly Border edge = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    // The app's order: the first is at the start of a wide window.
    private readonly List<(string Id, OuroPage Page)> pages = [];
    private readonly Dictionary<OuroPage, IReadOnlyList<(string Id, double Top)>?> places = [];
    private string main = "", top = "";
    private OuroFold? fold;
    // What had focus on the page that went, and the title that has it since.
    private (Control Control, FocusState How, OuroPage Page)? left;
    private Control? movedTo;
    private bool laying, layAgain;

    public OuroTwoPages()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        panel = new PagesPanel(this);
        panel.Children.Add(edge);
        panel.SizeChanged += (_, _) => Lay(Focused());
        Content = panel;
        OuroUI.Follow(this, Paint);
    }

    /// <summary>
    /// The fold that crosses this part, or null. Neither Windows nor the Windows App SDK says where one is, so nothing sets it but Ouro Shop's
    /// check and its picture of two pages around a fold.
    /// </summary>
    internal OuroFold? Fold
    {
        get => fold;
        set
        {
            if (fold == value) return;
            fold = value;
            panel.InvalidateMeasure();
            // A device that folds changes the room with the fold, so neither is used without the other.
            panel.UpdateLayout();
            Lay(Focused());
        }
    }

    /// <summary>The page that is read first, and the one that shows when there is room for one.</summary>
    internal OuroPage? Main => pages.Find(p => p.Id == main).Page;

    /// <summary>The level 1 heading a page holds itself, for one with no bar.</summary>
    internal Func<OuroPage, OuroHeading?> OwnHeading { get; set; } = _ => null;

    /// <summary>What the pages hold, by node id, the rows first.</summary>
    internal Func<IEnumerable<(string Id, FrameworkElement Element)>> Parts { get; set; } = () => [];

    /// <summary>Whether the element is on a page that shows.</summary>
    internal bool Shows(UIElement element) => pages.Exists(p => p.Page.HasRoom && OuroFocus.Holds(p.Page, element));

    /// <summary>The pages in the app's order, which is main and which goes above a fold. A page that stays keeps its control, its place and the focus.</summary>
    internal void Set(IReadOnlyList<(string Id, OuroPage Page)> next, string mainId, string topId)
    {
        // Read before anything moves.
        var focused = Focused();
        foreach (var (_, page) in pages.Where(p => next.All(n => !ReferenceEquals(n.Page, p.Page))).ToArray())
        {
            if (ReferenceEquals(left?.Page, page)) left = null;
            places.Remove(page);
            page.KeysGoTo = null;
            page.HasRoom = true;
            panel.Children.Remove(page);
        }
        pages.Clear();
        pages.AddRange(next);
        (main, top) = (mainId, topId);
        // The main one is first in the tree, so a screen reader and Tab reach it first, whichever side it is on.
        var order = pages.OrderBy(p => p.Id == main ? 0 : 1).Select(p => p.Page).ToList();
        for (var i = 0; i < order.Count; i++)
        {
            order[i].KeysGoTo = Refreshes;
            var at = panel.Children.IndexOf(order[i]);
            if (at < 0) panel.Children.Insert(i, order[i]);
            else if (at != i) panel.Children.Move((uint)at, (uint)i);
        }
        panel.InvalidateMeasure();
        Lay(focused);
    }

    private IReadOnlyList<OuroPagePlace> Places(Size size) =>
        pages.Count < 2 ? [] : OuroScreenRules.TwoPagesLayout(pages[0].Id, pages[1].Id, main, top.Length > 0 ? top : null, new(size.Width, size.Height, 0, fold));

    private Control? Focused() => XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as Control : null;

    // Ctrl+R and F5 refresh the page a person is on, or the main one when they are on neither or theirs can't be refreshed.
    private OuroPage Refreshes(OuroPage heard)
    {
        bool Can(OuroPage? page) => page is { HasRoom: true, Refreshable: true };
        return pages.Find(p => Can(p.Page) && OuroFocus.Within(p.Page)).Page ?? (Can(Main) ? Main! : heard);
    }

    // Which pages show, once the part has its size; and where focus and the scroll place go as one comes or goes.
    private void Lay(Control? focused)
    {
        if (laying)
        {
            layAgain = true;
            return;
        }
        if (pages.Count < 2 || panel.ActualWidth <= 0 || panel.ActualHeight <= 0) return;
        laying = true;
        try
        {
            do
            {
                layAgain = false;
                Turn(focused);
                focused = Focused();
            }
            while (layAgain);
        }
        finally { laying = false; }
        Paint();
    }

    private void Turn(Control? focused)
    {
        var shown = Places(new Size(panel.ActualWidth, panel.ActualHeight)).Select(p => p.Page).ToHashSet();
        var comes = pages.Where(p => shown.Contains(p.Id) && !p.Page.HasRoom).Select(p => p.Page).ToList();
        var goes = pages.Where(p => !shown.Contains(p.Id) && p.Page.HasRoom).Select(p => p.Page).ToList();
        var state = focused?.FocusState ?? FocusState.Unfocused;
        foreach (var page in goes) places[page] = page.Places(Parts());
        foreach (var page in comes) page.HasRoom = true;
        if (comes.Count > 0)
        {
            panel.UpdateLayout();
            foreach (var page in comes)
            {
                page.ComeBack();
                if (places.Remove(page, out var was)) page.Keep(was, id => Parts().FirstOrDefault(p => p.Id == id).Element);
            }
        }
        // Focus leaves a page before it goes, or WinUI would put it where it likes.
        if (left is { } back && shown.Contains(pages.Find(p => ReferenceEquals(p.Page, back.Page)).Id ?? ""))
        {
            // Unless the person has gone somewhere else since.
            if (focused is not null && ReferenceEquals(focused, movedTo)) Give(back.Control, back.How);
            (left, movedTo) = (null, null);
        }
        else if (focused is not null && goes.Find(p => OuroFocus.Holds(p, focused)) is { } going && Main is { } stays)
        {
            left = (focused, state, going);
            movedTo = stays.TakeTitle(() => OwnHeading(stays));
        }
        // Moving a page in the tree can take the focus off what is in it.
        else if (focused is { IsLoaded: true } && Shows(focused) && !ReferenceEquals(Focused(), focused)) Give(focused, state);
        foreach (var page in goes) page.HasRoom = false;
    }

    private static void Give(Control to, FocusState how)
    {
        if (!to.IsLoaded) return;
        // A title is a stop only while it has the focus.
        if (to is OuroHeading or OuroPage) OuroFocus.Take(to);
        else to.Focus(how == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic);
    }

    private void Paint()
    {
        var line = OuroUI.SurfacePaint(this).Line;
        panel.Background = OuroUI.Brush(OuroUI.Surface(this));
        edge.Background = OuroUI.Brush(line);
        var shown = Places(new Size(panel.ActualWidth, panel.ActualHeight));
        edge.Visibility = Meet(shown) is null ? Visibility.Collapsed : Visibility.Visible;
        OuroUI.Report(this, "", "two-pages",
            ("reads", string.Join(",", shown.Select(p => p.Page))), ("main", main), ("edge", edge.Visibility == Visibility.Visible), ("line", OuroPaint.Hex(line)), ("surface", OuroPaint.Hex(OuroUI.Surface(this))),
            ("places", string.Join(";", shown.Select(p => $"{Math.Round(p.Start)},{Math.Round(p.Top)},{Math.Round(p.Width)},{Math.Round(p.Height)}"))));
    }

    // Where two pages side by side touch. Around a fold they never do: the theme's background is between them, and no edge.
    private static double? Meet(IReadOnlyList<OuroPagePlace> shown)
    {
        if (shown.Count < 2) return null;
        var (start, end) = shown[0].Start < shown[1].Start ? (shown[0], shown[1]) : (shown[1], shown[0]);
        return start.Top == end.Top && start.Start + start.Width == end.Start ? end.Start : null;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroTwoPagesAutomationPeer(this);

    private sealed partial class PagesPanel(OuroTwoPages owner) : Panel
    {
        // Where a page was last, for one that is on its way out: it stays there until Lay has taken the focus off it.
        private readonly Dictionary<UIElement, Rect> was = [];

        private Rect In(OuroPage page, string id, IReadOnlyList<OuroPagePlace> shown, Size size)
        {
            foreach (var p in shown)
                if (p.Page == id) return new Rect(p.Start, p.Top, p.Width, p.Height);
            return was.GetValueOrDefault(page) is { Width: > 0 } before ? before : new Rect(0, 0, size.Width, size.Height);
        }

        protected override Size MeasureOverride(Size available)
        {
            // Nothing says how tall it may be, as in something that scrolls: as tall as what it holds, and its size then says which pages show.
            if (double.IsInfinity(available.Width) || double.IsInfinity(available.Height))
            {
                double width = 0, height = 0;
                foreach (var child in Children)
                {
                    child.Measure(available);
                    (width, height) = (Math.Max(width, child.DesiredSize.Width), Math.Max(height, child.DesiredSize.Height));
                }
                return new Size(width, height);
            }
            var shown = owner.Places(available);
            foreach (var (id, page) in owner.pages)
            {
                var place = In(page, id, shown, available);
                page.Measure(new Size(place.Width, place.Height));
            }
            owner.edge.Measure(new Size(1, available.Height));
            return available;
        }

        protected override Size ArrangeOverride(Size size)
        {
            var shown = owner.Places(size);
            foreach (var (id, page) in owner.pages)
            {
                var place = In(page, id, shown, size);
                page.Arrange(place);
                was[page] = place;
            }
            owner.edge.Arrange(new Rect(Meet(shown) ?? 0, 0, 1, size.Height));
            foreach (var gone in was.Keys.Where(p => !Children.Contains(p)).ToArray()) was.Remove(gone);
            return size;
        }
    }
}

/// <summary>A group with no name of its own: each page is named by its title.</summary>
internal sealed partial class OuroTwoPagesAutomationPeer(OuroTwoPages owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(OuroTwoPages);

    protected override string GetNameCore() => "";
}

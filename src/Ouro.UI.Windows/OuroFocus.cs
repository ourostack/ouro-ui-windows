// Where focus goes when a panel or a menu closes (core's claim focus.returns): back to the control that opened it, or, when that
// control has gone, to what took its place.
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Ouro.UI.Windows;

/// <summary>Remembers the control focus was on and where it sat, so focus can go back to it or to what took its place.</summary>
internal sealed class OuroFocus
{
    private readonly Control? opener;
    private readonly List<(Panel Panel, UIElement Child, int At)> places = [];

    /// <summary>Remembers what has focus now.</summary>
    internal OuroFocus(XamlRoot? root)
    {
        opener = root is null ? null : FocusManager.GetFocusedElement(root) as Control;
        for (DependencyObject? child = opener; child is not null; child = VisualTreeHelper.GetParent(child))
            if (VisualTreeHelper.GetParent(child) is Panel panel && child is UIElement element) places.Add((panel, element, panel.Children.IndexOf(element)));
    }

    /// <summary>Puts focus back now, and again once the app has finished what it was doing, which may have taken the opener away.</summary>
    internal void Return()
    {
        if (opener is null) return;
        if (opener.IsLoaded) opener.Focus(FocusState.Programmatic);
        opener.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!opener.IsLoaded) Replacement()?.Focus(FocusState.Programmatic);
        });
    }

    /// <summary>The first control in what took the opener's place: the next row, or the one before when it was last, looking outward until something can take focus.</summary>
    private Control? Replacement()
    {
        foreach (var (panel, child, at) in places)
        {
            if (!panel.IsLoaded) continue;
            var next = panel.Children.Contains(child) ? panel.Children.IndexOf(child) : OuroListRules.FocusAfterRemoval(at, panel.Children.Count);
            if (next >= 0 && First(panel.Children[next]) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// Says where Tab and Shift+Tab land in a list that is one stop: on what <paramref name="stop"/> gives for the way focus is going, or where WinUI puts it when that is null.
    /// A list whose row can't take focus yet gives <paramref name="unbuilt"/>: focus stays where it is, and that lays the row out and focuses it.
    /// </summary>
    /// <remarks>
    /// WinUI's ListView sends that focus to the row that had it last and marks the event handled, and every change of target raises the event again. A handler that doesn't
    /// hear handled events is heard only every other time: it and the ListView then send focus back and forth until the stack runs out and the app is gone (#109).
    /// This one hears them all, after the ListView, so its target is the same each time and the second time changes nothing.
    /// </remarks>
    internal static void EnterAt(ListViewBase list, Func<FocusNavigationDirection, Control?> stop, Action? unbuilt = null) =>
        list.AddHandler(UIElement.GettingFocusEvent, new TypedEventHandler<UIElement, GettingFocusEventArgs>((_, e) =>
        {
            if (e.Direction is not (FocusNavigationDirection.Next or FocusNavigationDirection.Previous) || Holds(list, e.OldFocusedElement)) return;
            if (stop(e.Direction) is { } target)
            {
                if (!ReferenceEquals(target, e.NewFocusedElement)) e.TrySetNewFocusedElement(target);
            }
            else if (unbuilt is not null && e.TryCancel()) unbuilt();
        }), true);

    [ThreadStatic]
    private static Action? letGo;

    /// <summary>
    /// Call when a menu or a list opens that a press outside it closes: the page can't take the keyboard when that press is let go.
    /// </summary>
    /// <remarks>
    /// The press closes the menu, and focus goes back to what opened it, but the page behind still gets the press's release. WinUI's ScrollViewer takes focus on a release when
    /// it believes a button is down, and an earlier click whose release something else handled leaves it believing so (still in Windows App SDK 2.7.2, #116). This refuses that
    /// one move. It ends there, or at the next press on the page, which is a new click.
    /// </remarks>
    internal static void KeepFromPage(XamlRoot? root)
    {
        letGo?.Invoke();
        if (root?.Content is not { } page) return;
        PointerEventHandler pressed = (_, _) => letGo?.Invoke();
        EventHandler<LosingFocusEventArgs> losing = (_, e) =>
        {
            if (e.FocusState != FocusState.Pointer || e.NewFocusedElement is not ScrollViewer) return;
            letGo?.Invoke();
            e.TryCancel();
        };
        letGo = () =>
        {
            letGo = null;
            page.RemoveHandler(UIElement.PointerPressedEvent, pressed);
            FocusManager.LosingFocus -= losing;
        };
        page.AddHandler(UIElement.PointerPressedEvent, pressed, true);
        FocusManager.LosingFocus += losing;
    }

    /// <summary>Makes a control one that <see cref="Take"/> can give the focus, and never a stop on the way through the page with Tab.</summary>
    internal static void OnlyFromCode(Control control)
    {
        control.IsTabStop = false;
        control.UseSystemFocusVisuals = false;
        control.LostFocus += (_, _) =>
        {
            // Another window in front leaves it the focused part of this one.
            if (control.XamlRoot is { } at && FocusManager.GetFocusedElement(at) is { } now && !ReferenceEquals(now, control)) control.IsTabStop = false;
        };
        control.Unloaded += (_, _) => control.IsTabStop = false;
    }

    /// <summary>Gives the focus to a control that is a Tab stop only while it has it (<see cref="OnlyFromCode"/>).</summary>
    internal static void Take(Control control)
    {
        control.IsTabStop = true;
        if (!control.Focus(FocusState.Programmatic)) control.IsTabStop = false;
    }

    /// <summary>
    /// Gives the focus to something that is no Tab stop of its own, such as a line of words, with no ring, until the focus moves on.
    /// <paramref name="then"/> runs after that.
    /// </summary>
    internal static void TakeOnce(FrameworkElement element, Action then)
    {
        if (element is OuroHeading or OuroPage)
        {
            Take((Control)element);
            return;
        }
        // It still has the focus from the last time, and what it was before that is what it goes back to.
        if (IsTakenOnce(element))
        {
            element.Focus(FocusState.Programmatic);
            return;
        }
        takenOnce.Add(element, element);
        var (stop, ring) = (element.IsTabStop, element.UseSystemFocusVisuals);
        element.IsTabStop = true;
        element.UseSystemFocusVisuals = false;
        element.LostFocus += Lost;
        element.Unloaded += Left;
        if (!element.Focus(FocusState.Programmatic)) Back();

        void Lost(object sender, RoutedEventArgs e)
        {
            // Another window in front leaves it the focused part of this one.
            if (element.XamlRoot is { } at && ReferenceEquals(FocusManager.GetFocusedElement(at), element)) return;
            Back();
        }
        void Left(object sender, RoutedEventArgs e) => Back();
        void Back()
        {
            element.LostFocus -= Lost;
            element.Unloaded -= Left;
            takenOnce.Remove(element);
            (element.IsTabStop, element.UseSystemFocusVisuals) = (stop, ring);
            then();
        }
    }

    private static readonly ConditionalWeakTable<UIElement, UIElement> takenOnce = new();

    /// <summary>It is a Tab stop only until the focus <see cref="TakeOnce"/> gave it moves on.</summary>
    internal static bool IsTakenOnce(UIElement element) => takenOnce.TryGetValue(element, out _);

    internal static Control? First(UIElement element) =>
        element is Control { IsTabStop: true, IsEnabled: true, Visibility: Visibility.Visible } control ? control : FocusManager.FindFirstFocusableElement(element) as Control;

    /// <summary>The first thing in the element that Tab can come back to, so not a heading that is a stop only while it has the focus.</summary>
    internal static Control? FirstToStay(UIElement element)
    {
        var found = First(element);
        if (found is not OuroHeading) return found;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            if (VisualTreeHelper.GetChild(element, i) is UIElement part and not OuroHeading && FirstToStay(part) is { } next) return next;
        return null;
    }

    /// <summary>Whether focus is on the element or inside it.</summary>
    internal static bool Within(UIElement element) => element.XamlRoot is { } root && Holds(element, FocusManager.GetFocusedElement(root) as DependencyObject);

    /// <summary>Whether <paramref name="found"/> is the element or inside it.</summary>
    internal static bool Holds(UIElement element, DependencyObject? found)
    {
        for (var node = found; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, element)) return true;
        return false;
    }
}

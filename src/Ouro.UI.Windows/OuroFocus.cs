// Where focus goes when a panel or a menu closes (core's claim focus.returns): back to the control that opened it, or, when that
// control has gone, to what took its place.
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
    /// A list that knows its row but hasn't built it gives <paramref name="unbuilt"/>: focus stays where it is, and that builds the row and focuses it.
    /// </summary>
    /// <remarks>
    /// WinUI's ListView sends that focus to the row that had it last and marks the event handled, and every change of target raises the event again. A handler that doesn't
    /// hear handled events is heard only every other time: it and the ListView then send focus back and forth until the stack runs out and the app is gone (#109).
    /// This one hears them all, after the ListView, so its target is the same each time and the second time changes nothing.
    /// </remarks>
    internal static void EnterAt(ListViewBase list, Func<FocusNavigationDirection, Control?> stop, Action? unbuilt = null) =>
        list.AddHandler(UIElement.GettingFocusEvent, new TypedEventHandler<UIElement, GettingFocusEventArgs>((_, e) =>
        {
            Say($"getting {e.Direction} old={Name(e.OldFocusedElement)} new={Name(e.NewFocusedElement)} target={Name(stop(e.Direction))} handled={e.Handled} cancel={e.Cancel}");
            if (e.Direction is not (FocusNavigationDirection.Next or FocusNavigationDirection.Previous) || Holds(list, e.OldFocusedElement)) return;
            if (stop(e.Direction) is { } target)
            {
                if (!ReferenceEquals(target, e.NewFocusedElement)) Say($"set {e.TrySetNewFocusedElement(target)}");
            }
            else if (unbuilt is not null) { var ok = e.TryCancel(); Say($"cancel {ok}"); if (ok) unbuilt(); }
        }), true);

    internal static void Say(string what) => Console.Error.WriteLine($"DIAG {Environment.TickCount64} {what}");

    internal static string Name(DependencyObject? d) => d is null ? "null" : $"{d.GetType().Name}[{Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(d)}]" + (d is Control c ? $"(loaded={c.IsLoaded} vis={c.Visibility} tab={c.IsTabStop} parent={VisualTreeHelper.GetParent(c) is not null} at={c.ActualOffset} h={c.ActualHeight})" : "");

    internal static Control? First(UIElement element) =>
        element is Control { IsTabStop: true, IsEnabled: true, Visibility: Visibility.Visible } control ? control : FocusManager.FindFirstFocusableElement(element) as Control;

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

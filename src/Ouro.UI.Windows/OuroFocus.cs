// Where focus goes when a panel or a menu closes (core's claim focus.returns): back to the control that opened it, or, when that
// control has gone, to what took its place.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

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

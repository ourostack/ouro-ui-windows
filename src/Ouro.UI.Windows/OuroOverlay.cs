// Puts an OuroPanel over a page: a scrim across the host and the panel placed on it, drawn in the window itself.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Ouro.UI.Windows;

/// <summary>Shows a Dialog, Sheet or ConfirmDialog over a page.</summary>
public static class OuroOverlay
{
    /// <summary>
    /// Adds the panel and its scrim to the host grid (which should span the page). Closing the panel removes both and puts focus back on
    /// the control that had it, or, when the app has taken that away, on what took its place.
    /// </summary>
    public static void Show(Grid host, OuroPanel panel)
    {
        var modal = panel is not OuroSheet { Modal: false };
        var opener = new OuroFocus(host.XamlRoot);
        Border? scrim = null;
        if (modal)
        {
            uint colour = OuroUI.HighContrast ? (OuroUI.System(global::Windows.UI.ViewManagement.UIElementType.Window) & 0x00FFFFFF) | 0xB3000000 : 0x66000000;
            scrim = new Border { Background = OuroUI.Brush(colour) };
            scrim.Tapped += (_, _) => panel.Close(OuroCloseReason.OutsidePress);
            Grid.SetRowSpan(scrim, Math.Max(1, host.RowDefinitions.Count));
            Grid.SetColumnSpan(scrim, Math.Max(1, host.ColumnDefinitions.Count));
            host.Children.Add(scrim);
        }
        Grid.SetRowSpan(panel, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(panel, Math.Max(1, host.ColumnDefinitions.Count));
        host.Children.Add(panel);
        panel.Place(scrim ?? (FrameworkElement)panel, host.ActualWidth, host.ActualHeight);
        KeyEventHandler escape = (_, e) =>
        {
            if (e.Key == global::Windows.System.VirtualKey.Escape && panel.Close(OuroCloseReason.Escape)) e.Handled = true;
        };
        if (modal) host.KeyDown += escape;
        // A sheet beside the page that closes on an outside press has no scrim to catch one: it closes when the person presses the page or focus moves out to it.
        PointerEventHandler pressed = (_, e) =>
        {
            if (!OuroFocus.Holds(panel, e.OriginalSource as DependencyObject)) panel.Close(OuroCloseReason.OutsidePress);
        };
        RoutedEventHandler left = (_, _) => panel.DispatcherQueue.Later(() =>
        {
            if (panel.XamlRoot is { } root && FocusManager.GetFocusedElement(root) is DependencyObject now && !OuroFocus.Holds(panel, now)) panel.Close(OuroCloseReason.OutsidePress);
        });
        if (!modal && panel.ClosesOnOutsidePress)
        {
            host.AddHandler(UIElement.PointerPressedEvent, pressed, true);
            panel.LostFocus += left;
        }
        var gone = false;
        void Leave()
        {
            if (gone) return;
            gone = true;
            host.KeyDown -= escape;
            host.RemoveHandler(UIElement.PointerPressedEvent, pressed);
            panel.LostFocus -= left;
            // A panel beside the page that closes while the person is elsewhere leaves their focus where it is.
            if (modal || panel.HeldFocus) opener.Return();
            host.Children.Remove(panel);
            if (scrim is not null) host.Children.Remove(scrim);
        }
        panel.Closed += (_, _) => Leave();
        panel.Left = Leave;
    }
}

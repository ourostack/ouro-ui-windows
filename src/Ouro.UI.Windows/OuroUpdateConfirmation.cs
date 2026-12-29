using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Ouro.UI.Windows;

/// <summary>Confirms an update on the first launch after the app installs it.</summary>
public static class OuroUpdateConfirmation
{
    private static readonly OuroUpdateConfirmationGate Gate = new();

    /// <summary>
    /// Shows the confirmation once in this process, without taking focus. Call only when the updater knows this is
    /// the first launch on the new version. The host grid should cover the window. A false result means it was
    /// already shown, the version is missing, or the host was not visible; retry a deferred confirmation when visible.
    /// </summary>
    public static Task<bool> AnnounceUpdatedAsync(Grid host, string appName, string version)
    {
        var message = OuroUpdateRules.Confirmation(appName, version);
        if (message is null || !host.IsLoaded || host.XamlRoot is not { IsHostVisible: true } || !Gate.TryReserve())
            return Task.FromResult(false);

        var words = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextScaleFactorEnabled = true };
        var notice = new Border
        {
            Child = words,
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(OuroUI.Theme.Radius),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            MaxWidth = 400,
            IsHitTestVisible = false,
        };
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        bool shown = false;

        void Remove()
        {
            timer.Stop();
            host.Unloaded -= HostUnloaded;
            host.Children.Remove(notice);
            if (!shown)
            {
                Gate.Release();
                completion.TrySetResult(false);
            }
        }

        void HostUnloaded(object sender, RoutedEventArgs e) => Remove();

        void Paint()
        {
            // It floats over whatever the app shows, so its edge is one a person can find.
            var paint = OuroUI.SurfacePaint(notice);
            notice.Background = OuroUI.Brush(paint.Behind);
            notice.BorderBrush = OuroUI.Brush(paint.Edge);
            notice.BorderThickness = new Thickness(1);
            words.Foreground = OuroUI.Brush(paint.Text);
        }

        timer.Tick += (_, _) => Remove();
        notice.Loaded += (_, _) =>
        {
            if (host.XamlRoot is not { IsHostVisible: true })
            {
                Remove();
                return;
            }
            shown = true;
            FrameworkElementAutomationPeer.CreatePeerForElement(words)?.RaiseNotificationEvent(
                AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.All, message, "ouro-update-confirmation");
            timer.Start();
            completion.TrySetResult(true);
        };
        OuroUI.Follow(notice, Paint);
        Grid.SetRowSpan(notice, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(notice, Math.Max(1, host.ColumnDefinitions.Count));
        host.Unloaded += HostUnloaded;
        try { host.Children.Add(notice); }
        catch
        {
            host.Unloaded -= HostUnloaded;
            Gate.Release();
            throw;
        }
        return completion.Task;
    }
}

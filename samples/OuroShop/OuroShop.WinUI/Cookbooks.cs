// The sheet core's scrolling-cookbooks case draws (the fixture in core's standard/hx/behaviour.md): a row for each cookbook, more of them than the sheet shows at once.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.UI.Windows;
using VirtualKey = global::Windows.System.VirtualKey;

namespace OuroShop;

internal static class Cookbooks
{
    private const double RowHeight = 44, Shown = 240;

    /// <summary>A bottom sheet with a row for each word, held to a height where its body shows 240 of them.</summary>
    public static OuroSheet Sheet(string title, string words, Action? pressed = null)
    {
        var rows = new StackPanel();
        foreach (var word in words.Split(", ")) rows.Children.Add(new OuroButton { Label = word, Tone = OuroTone.Secondary, Variant = OuroVariant.Plain, Height = RowHeight, HorizontalAlignment = HorizontalAlignment.Stretch, IsTabStop = rows.Children.Count == 0 });
        // Every row is the app's own, in the case's content; the first is where Tab stops.
        for (var i = 0; i < rows.Children.Count; i++) AutomationProperties.SetAutomationId(rows.Children[i], i == 0 ? "slot.content" : $"slot.content.{i + 1}");
        foreach (var row in rows.Children.Cast<OuroButton>()) row.Click += (_, _) => pressed?.Invoke();
        rows.KeyDown += Move;
        var sheet = new OuroSheet { Title = title, Side = OuroSheetSide.Bottom, PanelContent = rows };
        // The sheet's own body is what scrolls, so what the body shows is set by the sheet's height.
        sheet.Loaded += (_, _) =>
        {
            sheet.UpdateLayout();
            if (Scroller(rows) is { } body) sheet.MaxHeight = sheet.ActualHeight - body.ActualHeight + Shown;
        };
        return sheet;
    }

    // The list is one tab stop, and the arrow keys move in it.
    private static void Move(object sender, KeyRoutedEventArgs e)
    {
        var rows = ((StackPanel)sender).Children.Cast<OuroButton>().ToList();
        var at = rows.FindIndex(r => r.FocusState != FocusState.Unfocused);
        var to = e.Key switch { VirtualKey.Down => at + 1, VirtualKey.Up => at - 1, VirtualKey.Home => 0, VirtualKey.End => rows.Count - 1, _ => at };
        if (at < 0 || to == at) return;
        e.Handled = true;
        if (to < 0 || to >= rows.Count) return;
        rows[to].IsTabStop = true;
        rows[to].Focus(FocusState.Keyboard);
        rows[at].IsTabStop = false;
    }

    private static ScrollViewer? Scroller(DependencyObject node)
    {
        for (var up = VisualTreeHelper.GetParent(node); up is not null; up = VisualTreeHelper.GetParent(up))
            if (up is ScrollViewer scroller) return scroller;
        return null;
    }
}

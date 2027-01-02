// Part of an app's own page with everything in the middle (core's Screen.Centered, vendor/core/components/centered.spec.json): a vertical Stack
// whose own children are centred, and every line of its own Headings and Texts. It reaches no further: the words in a card or a Stack it holds
// start where they would anywhere else. It is a panel without an automation peer, so assistive technology finds only what it holds.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Ouro.UI.Windows;

/// <summary>Part of a page with everything in the middle, such as the picture, the title and the words that open a welcome page. <see cref="OuroScreen"/> draws it for <c>Screen.Centered</c>.</summary>
public sealed partial class OuroCentered : StackPanel
{
    /// <summary>The widest its own words go below the accessibility text sizes, in effective pixels (core's <c>maximumTextWidth</c>).</summary>
    public const double MaxTextWidth = 560;

    // Its own Headings and Texts.
    private readonly List<FrameworkElement> words = [];

    public OuroCentered()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        OuroUI.Follow(this, Limit);
        SizeChanged += (_, _) => Report();
    }

    /// <summary>Puts a child in the middle, and gives back what returns it to how it was. What fills the width still does.</summary>
    internal Action Centre(FrameworkElement child, bool words)
    {
        if (words)
        {
            var line = Line(child);
            var (lines, widest) = (line.TextAlignment, child.MaxWidth);
            line.TextAlignment = TextAlignment.Center;
            this.words.Add(child);
            return () =>
            {
                this.words.Remove(child);
                line.TextAlignment = lines;
                child.MaxWidth = widest;
                if (OuroUI.SelfReport) child.ClearValue(AutomationProperties.ItemStatusProperty);
            };
        }
        if (child is OuroWrapPanel row)
        {
            row.CentresLines = true;
            return () => row.CentresLines = false;
        }
        var across = child.HorizontalAlignment;
        if (across is HorizontalAlignment.Stretch or HorizontalAlignment.Center) return () => { };
        child.HorizontalAlignment = HorizontalAlignment.Center;
        return () => child.HorizontalAlignment = across;
    }

    /// <summary>Call when every child is centred. With nothing to show it takes no space, nor a gap in what holds it.</summary>
    internal void Centred()
    {
        words.RemoveAll(w => !Children.Contains(w));
        Visibility = Children.All(c => c is OuroCentered { Visibility: Visibility.Collapsed }) ? Visibility.Collapsed : Visibility.Visible;
        Limit();
    }

    // At the accessibility text sizes the words use the whole width.
    private void Limit()
    {
        foreach (var w in words) w.MaxWidth = OuroUI.TextScale >= OuroUI.StackAtTextScale ? double.PositiveInfinity : MaxTextWidth;
        Report();
    }

    private void Report()
    {
        if (!OuroUI.SelfReport) return;
        // Not its headings: without the width limit one can take fewer lines at a larger text size, so its height says nothing of that size.
        foreach (var w in words.OfType<TextBlock>().Where(w => AutomationProperties.GetHeadingLevel(w) == AutomationHeadingLevel.None))
            OuroUI.Report(w, "", "centered", ("trimmed", w.IsTextTrimmed), ("textHeight", Math.Round(w.ActualHeight)));
    }

    // A level 1 heading holds its words in a control of its own.
    private static TextBlock Line(FrameworkElement words) => words as TextBlock ?? (TextBlock)((UserControl)words).Content;
}

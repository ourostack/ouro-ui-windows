// The screen of a core journey (--page journey --journey <file>), such as vendor/core/journeys/list.journey.json: what the journey says the screen holds, in a
// frame of the journey's size at the top left of the window. Start, End and the line the tests read are beside the frame, so they are no part of the screen.
// tools/walk reads it after each step, and core's comparison holds that reading to web's.
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class JourneyPage
{
    public static Grid Page(Brush background, string file)
    {
        var screen = JsonNode.Parse(File.ReadAllText(file))!["screen"]!;
        double width = (double)screen["width"]!, height = (double)screen["height"]!;
        // The list a button on the page adds to.
        OuroItemGroup? list = null;
        // Web's page: 16 around it, and 24 between its header and its list.
        // Its own background, so UI Automation gives the frame the size of the screen and not of what is on it.
        var column = new StackPanel { Background = background, Spacing = 24, Padding = new Thickness(16) };
        foreach (var part in screen["content"]!.AsArray())
            column.Children.Add((string?)part!["component"] switch
            {
                "page-header" => Header(part, () => Add(list!)),
                "item-group" => list = new OuroItemGroup { Label = (string)part["props"]!["label"]!, Items = part["slots"]!["items"]!.AsArray().Select(i => (FrameworkElement)Row((string)i!["props"]!["title"]!, (string?)i["props"]!["description"] ?? "")).ToArray() },
                var other => throw new ArgumentException($"{file}: this page can't draw a {other}. Fix: add it to JourneyPage."),
            });
        var frame = new CaseFrame("journey.screen", column) { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var line = new TextBlock { Text = "0 page: no events yet" };
        return new Grid
        {
            Background = background,
            Children =
            {
                Beside(new OuroButton { Label = "Start" }, "start", width, 16), frame, Beside(new OuroButton { Label = "End" }, "end", width, 72), Beside(line, "case.events", width, 128),
            },
        };
    }

    private static void Log(string words) => File.AppendAllText(Environment.GetEnvironmentVariable("OURO_DIAG")!, words + "\n");

    private static void Tree(DependencyObject e, int depth)
    {
        var f = e as FrameworkElement;
        Log($"{new string(' ', depth)}{e.GetType().Name} {f?.ActualWidth}x{f?.ActualHeight} {f?.Visibility} loaded {f?.IsLoaded} parent {f?.Parent?.GetType().Name}");
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++) Tree(VisualTreeHelper.GetChild(e, i), depth + 1);
    }

    private static void Add(OuroItemGroup list)
    {
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> first = (_, e) => Log($"FIRST CHANCE {e.Exception}");
        AppDomain.CurrentDomain.FirstChanceException += first;
        try { list.Items = list.Items.Append(Row("Untitled recipe", "")).ToArray(); }
        catch (Exception x) { Log($"THROWN {x}"); throw; }
        finally { AppDomain.CurrentDomain.FirstChanceException -= first; }
        Log("JUST AFTER"); Tree(list, 0);
        list.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { Log("SETTLED"); Tree(list, 0); });
    }

    private static T Beside<T>(T e, string id, double width, double top) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(e, id);
        e.Margin = new Thickness(width + 32, top, 0, 0);
        e.HorizontalAlignment = HorizontalAlignment.Left;
        e.VerticalAlignment = VerticalAlignment.Top;
        return e;
    }

    private static OuroItem Row(string title, string description)
    {
        var row = new OuroItem { Title = title, Description = description };
        row.Click += (_, _) => { };
        return row;
    }

    /// <summary>The kit has no page header yet, so this is an app's own: a heading in core's sizes, and its actions under it, as web puts them at this width.</summary>
    private static StackPanel Header(JsonNode part, Action add)
    {
        var props = part["props"]!;
        var title = new TextBlock { Text = (string)props["title"]!, FontSize = 30, LineHeight = 36, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(title, (string?)props["level"] == "h2" ? AutomationHeadingLevel.Level2 : AutomationHeadingLevel.Level1);
        var header = new StackPanel { Spacing = 16, Children = { title } };
        foreach (var action in part["slots"]!["actions"]!.AsArray())
        {
            var button = new OuroButton { Label = (string)action!["props"]!["label"]!, HorizontalAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => add();
            header.Children.Add(button);
        }
        return header;
    }
}

// How much of each frame a long conversation takes: 2,000 messages scrolled for 600 frames, then 100 older ones loaded above, then one new
// one. CI runs it on the release build with --time-scroll FILE and judges the file it writes. A hosted machine has no 120 Hz screen, so this
// is the UI thread's work in each frame, which is what has to fit in 120 Hz's 8.33 ms.
using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class ScrollTiming
{
    private const int Settle = 60, Frames = 600, After = 30;

    public static Window Start(string path)
    {
        var messages = string.Join("; ", Enumerable.Range(1, 2000).Select(i => $"m{i}: Guest | 9:{i % 60:00} | Message {i}.{string.Concat(Enumerable.Repeat(" More words to wrap.", i % 7 * 2))}{(i % 2 == 0 ? " | mine" : "")}"));
        var list = new OuroMessageList { Label = "Long chat", Messages = messages };
        var window = new Window { Title = "Ouro Shop: scroll timing", Content = new Grid { Children = { list } } };
        var work = new List<double>();
        var reported = new List<double>();
        var clock = new Stopwatch();
        var frame = 0;
        var most = 0;
        double loadCall = 0, newCall = 0, from = 0, to = 0;
        CompositionTarget.Rendering += (_, _) =>
        {
            clock.Restart();
            if (Find<ScrollViewer>(list) is not { } scroller || Find<ItemsStackPanel>(list) is not { } panel) return;
            frame++;
            if (frame == Settle) from = scroller.VerticalOffset / 2;
            if (frame >= Settle && frame < Settle + Frames) scroller.ChangeView(null, from + (frame - Settle) * 60, null, true);
            if (frame == Settle + Frames) to = scroller.VerticalOffset;
            if (frame == Settle + Frames)
            {
                var older = string.Join("; ", Enumerable.Range(1, 100).Select(i => $"older{i}: Guest | 8:00 | Earlier {i}."));
                var call = Stopwatch.StartNew();
                list.Messages = messages = older + "; " + messages;
                loadCall = call.Elapsed.TotalMilliseconds;
            }
            if (frame == Settle + Frames + After)
            {
                var call = Stopwatch.StartNew();
                list.Messages = messages + "; new: Guest | 9:59 | A new one.";
                newCall = call.Elapsed.TotalMilliseconds;
            }
            most = Math.Max(most, panel.Children.Count);
        };
        CompositionTarget.Rendered += (_, e) =>
        {
            if (frame < Settle) return;
            work.Add(clock.Elapsed.TotalMilliseconds);
            reported.Add(e.FrameDuration.TotalMilliseconds);
            if (work.Count != Frames + After * 2) return;
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                messages = 2000,
                mostRowsRealized = most,
                scrolledPixels = Math.Round(to - from),
                scroll = Sum(work.Take(Frames)),
                scrollAsWindowsReportsIt = Sum(reported.Take(Frames)),
                loadOlder = new { callMs = Math.Round(loadCall, 2), longestFrameMs = Math.Round(work.Skip(Frames).Take(After).Max(), 2) },
                newMessage = new { callMs = Math.Round(newCall, 2), longestFrameMs = Math.Round(work.Skip(Frames + After).Max(), 2) },
                framesMs = work.Select(ms => Math.Round(ms, 2)),
            }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        };
        return window;
    }

    private static object Sum(IEnumerable<double> frames)
    {
        var sorted = frames.Order().ToList();
        return new
        {
            frames = sorted.Count,
            medianMs = Math.Round(sorted[sorted.Count / 2], 2),
            p95Ms = Math.Round(sorted[(int)Math.Ceiling(sorted.Count * 0.95) - 1], 2),
            longestMs = Math.Round(sorted[^1], 2),
            over8Point33 = sorted.Count(ms => ms > 1000 / 120.0),
        };
    }

    private static T? Find<T>(DependencyObject from) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child as T is { } hit) return hit;
            if (Find<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}

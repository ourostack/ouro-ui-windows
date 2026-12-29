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
    private const int Settle = 60, Frames = 600, After = 30, Seconds = 90;

    public static Window Start(string path)
    {
        var messages = string.Join("; ", Enumerable.Range(1, 2000).Select(i => $"m{i}: Guest | 9:{i % 60:00} | Message {i}.{string.Concat(Enumerable.Repeat(" More words to wrap.", i % 7 * 2))}{(i % 2 == 0 ? " | mine" : "")}"));
        var list = new OuroMessageList { Label = "Long chat", Messages = messages };
        var window = new Window { Title = "Ouro Shop: scroll timing", Content = new Grid { Children = { list } } };
        var work = new List<(int Frame, double Ms, double Reported)>();
        var clock = new Stopwatch();
        var frame = 0;
        var most = 0;
        double loadCall = 0, newCall = 0, from = 0, to = 0;
        var wall = Stopwatch.StartNew();
        double settled = 0, scrolled = 0;
        // Off the UI thread, so a stuck one is reported too.
        var late = new Timer(_ =>
        {
            File.WriteAllText(path + ".late.json", JsonSerializer.Serialize(new { afterSeconds = Seconds, frame, framesTimed = work.Count, settledAtSeconds = settled, scrolledAtSeconds = scrolled, mostRowsRealized = most }));
            Environment.Exit(2);
        }, null, Seconds * 1000, Timeout.Infinite);
        CompositionTarget.Rendering += (_, _) =>
        {
            clock.Restart();
            if (Find<ScrollViewer>(list) is not { } scroller || Find<ItemsStackPanel>(list) is not { } panel) return;
            if (++frame == Settle + Frames + After * 2)
            {
                Write();
                return;
            }
            if (frame == Settle) (from, settled) = (scroller.VerticalOffset / 2, wall.Elapsed.TotalSeconds);
            if (frame >= Settle && frame < Settle + Frames) scroller.ChangeView(null, from + (frame - Settle) * 60, null, true);
            if (frame == Settle + Frames) (to, scrolled) = (scroller.VerticalOffset, wall.Elapsed.TotalSeconds);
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
        // Windows raises this only for a frame that drew something, so the end is a count of frames, not of these.
        CompositionTarget.Rendered += (_, e) =>
        {
            if (frame >= Settle) work.Add((frame - Settle, clock.Elapsed.TotalMilliseconds, e.FrameDuration.TotalMilliseconds));
        };
        return window;

        void Write()
        {
            List<double> Between(int start, int end) => work.Where(w => w.Frame >= start && w.Frame < end).Select(w => w.Ms).ToList();
            late.Dispose();
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                messages = 2000,
                scrollSeconds = Math.Round(scrolled - settled, 1),
                mostRowsRealized = most,
                scrolledPixels = Math.Round(to - from),
                scroll = Sum(Between(0, Frames)),
                scrollAsWindowsReportsIt = Sum(work.Where(w => w.Frame < Frames).Select(w => w.Reported)),
                loadOlder = new { callMs = Math.Round(loadCall, 2), longestFrameMs = Math.Round(Between(Frames, Frames + After).Max(), 2) },
                newMessage = new { callMs = Math.Round(newCall, 2), longestFrameMs = Math.Round(Between(Frames + After, Frames + After * 2).Max(), 2) },
                framesMs = work.Select(w => Math.Round(w.Ms, 2)),
            }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        }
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
            if (child is T hit) return hit;
            if (Find<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}

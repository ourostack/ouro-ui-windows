// How much of each frame a long conversation takes: 2,000 messages scrolled for 600 frames, then 100 older ones loaded above, then one new
// one read at the bottom. CI runs it on the release build with --time-scroll FILE and judges the file it writes. A hosted machine has no
// 120 Hz screen, so this is the UI thread's time from the start of each frame until what the frame queued has run too, which is what has to
// fit in 120 Hz's 8.33 ms.
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI.Dispatching;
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
        var samples = new List<object>();
        var ui = DispatcherQueue.GetForCurrentThread();
        long began = 0;
        var beganWork = Snapshot.Now();
        _ = beganWork.Since(); // Warm the diagnostics before measuring frames.
        // Counting these takes milliseconds, so it happens a few frames before and after each update, never in its frame.
        uint read = 0;
        var diskReads = new Dictionary<string, uint>();
        var frame = 0;
        var most = 0;
        double loadCall = 0, newCall = 0, from = 0, to = 0;
        var newestInView = false;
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
            began = Stopwatch.GetTimestamp();
            beganWork = Snapshot.Now();
            if (Find<ScrollViewer>(list) is not { } scroller || Find<ItemsStackPanel>(list) is not { } panel) return;
            if (++frame == Settle + Frames + After * 3)
            {
                newestInView = panel.LastVisibleIndex == 2100;
                Write();
                return;
            }
            // The jump to the middle is this test's own, so it is over before the timing starts.
            if (frame == Settle / 2) scroller.ChangeView(null, scroller.VerticalOffset / 2, null, true);
            if (frame == Settle) (from, settled) = (scroller.VerticalOffset, wall.Elapsed.TotalSeconds);
            if (frame >= Settle && frame < Settle + Frames) scroller.ChangeView(null, from + (frame - Settle) * 60, null, true);
            if (frame == Settle + Frames) (to, scrolled) = (scroller.VerticalOffset, wall.Elapsed.TotalSeconds);
            if (frame == Settle + Frames)
            {
                var older = string.Join("; ", Enumerable.Range(1, 100).Select(i => $"older{i}: Guest | 8:00 | Earlier {i}."));
                var before = Snapshot.Now();
                var call = Stopwatch.StartNew();
                list.Messages = messages = older + "; " + messages;
                loadCall = call.Elapsed.TotalMilliseconds;
                samples.Add(new { operation = "loadOlder", wallMs = loadCall, work = before.Since() });
            }
            // The rows' heights are only guessed until they are built, so the bottom moves as it is reached.
            if (frame >= Settle + Frames + After && frame < Settle + Frames + After + After / 2) scroller.ChangeView(null, scroller.ScrollableHeight, null, true);
            if (frame == Settle + Frames + After * 2)
            {
                var before = Snapshot.Now();
                var call = Stopwatch.StartNew();
                list.Messages = messages + "; new: Guest | 9:59 | A new one.";
                newCall = call.Elapsed.TotalMilliseconds;
                samples.Add(new { operation = "newMessage", wallMs = newCall, work = before.Since() });
            }
            if (frame is Settle + Frames - 5 or Settle + Frames + After * 2 - 5) read = DiskReads();
            if (frame == Settle + Frames + 5) diskReads["loadOlder"] = DiskReads() - read;
            if (frame == Settle + Frames + After * 2 + 5) diskReads["newMessage"] = DiskReads() - read;
            most = Math.Max(most, panel.Children.Count);
        };
        // Windows raises this only for a frame that drew something, so the end is a count of frames, not of these.
        CompositionTarget.Rendered += (_, e) =>
        {
            if (frame < Settle) return;
            var (at, start, reported, before) = (frame - Settle, began, e.FrameDuration.TotalMilliseconds, beganWork);
            // The list puts off some work until layout ends; that was queued before this, so it has run by now.
            ui.TryEnqueue(() =>
            {
                var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                work.Add((at, ms, reported));
                if (ms >= 8.33) samples.Add(new
                {
                    frame = at, wallMs = ms, reportedMs = reported, work = before.Since(),
                });
            });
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
                newMessage = new { callMs = Math.Round(newCall, 2), longestFrameMs = Math.Round(Between(Frames + After * 2, Frames + After * 3).Max(), 2), inView = newestInView },
                framesMs = work.Select(w => Math.Round(w.Ms, 2)),
                diskReads,
                diagnostics = samples,
            }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        }
    }

    private readonly record struct Snapshot(ulong Cpu, ulong Cycles, long Allocated, TimeSpan Pause, int Gen0, int Gen1, int Gen2, TimeSpan Jit, long Compiled)
    {
        // Thread CPU time is coarse and excludes waits. These diagnostics never replace the wall-clock verdict.
        public static Snapshot Now()
        {
            if (!GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user) ||
                !QueryThreadCycleTime(GetCurrentThread(), out var cycles))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return new(kernel + user, cycles, GC.GetAllocatedBytesForCurrentThread(), GC.GetTotalPauseDuration(),
                GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2),
                JitInfo.GetCompilationTime(currentThread: true), JitInfo.GetCompiledMethodCount(currentThread: true));
        }

        public object Since()
        {
            var end = Now();
            return new
            {
                cpuMs = (end.Cpu - Cpu) / 10000.0,
                cycles = end.Cycles - Cycles,
                allocatedBytes = end.Allocated - Allocated,
                gcPauseMs = (end.Pause - Pause).TotalMilliseconds,
                compileMs = (end.Jit - Jit).TotalMilliseconds,
                compiledMethods = end.Compiled - Compiled,
                collections = new[] { end.Gen0 - Gen0, end.Gen1 - Gen1, end.Gen2 - Gen2 },
            };
        }
    }

    /// <summary>How often this process has waited for a page of a file to come from disk, or 0 when Windows doesn't say.</summary>
    private static uint DiskReads()
    {
        const int processes = 5, size = 4 << 20, next = 0, hardFaults = 16, id = 80;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQuerySystemInformation(processes, buffer, size, out _) != 0) return 0;
            for (var at = buffer; ; at += Marshal.ReadInt32(at, next))
            {
                if (Marshal.ReadInt64(at, id) == Environment.ProcessId) return (uint)Marshal.ReadInt32(at, hardFaults);
                if (Marshal.ReadInt32(at, next) == 0) return 0;
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int size, out int needed);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(IntPtr thread, out ulong creation, out ulong exit, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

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

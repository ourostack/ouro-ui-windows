// Where an exception goes when it is thrown outside the screen's own events. WinUI hands Application.UnhandledException what its events and timers throw.
// It never hears what a queued callback or an async void method throws after an await: Windows ends the app there, with the message nowhere. So the kit
// queues with Later, never DispatcherQueue.TryEnqueue, and answers an event with Run, never async void.
using System.Runtime.ExceptionServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Ouro.UI.Windows;

internal static class OuroErrors
{
    /// <summary>
    /// Writes this to stderr, then throws it again from a timer's tick, where <see cref="Application.UnhandledException"/> hears it. Call it on the window's
    /// thread. The task ends once the app has handled it; when the app doesn't, Windows ends the app first.
    /// </summary>
    public static Task Raise(Exception error)
    {
        // First, because Windows says nothing of the message when the app has no handler, and no timer ticks once the last window has closed.
        Console.Error.WriteLine(error);
        var thrown = ExceptionDispatchInfo.Capture(error);
        var handled = new TaskCompletionSource();
        var timer = new DispatcherTimer();
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            DispatcherQueue.GetForCurrentThread().TryEnqueue(() => handled.SetResult());
            thrown.Throw();
        };
        timer.Start();
        return handled.Task;
    }

    /// <summary>Queues work, whose exception reaches the app as an event's would. False when the queue is shutting down.</summary>
    public static bool Later(this DispatcherQueue queue, Action work) => queue.Later(DispatcherQueuePriority.Normal, work);

    /// <inheritdoc cref="Later(DispatcherQueue, Action)"/>
    public static bool Later(this DispatcherQueue queue, DispatcherQueuePriority priority, Action work) => queue.TryEnqueue(priority, () =>
    {
        try { work(); }
        catch (Exception error) { _ = Raise(error); }
    });

    /// <summary>Awaits an app's answer to an event; what it throws reaches the app as a Click handler's would.</summary>
    public static async void Run(Func<Task> answer)
    {
        try { await answer(); }
        catch (Exception error) { _ = Raise(error); }
    }
}

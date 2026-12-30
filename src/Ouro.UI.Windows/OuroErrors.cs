// Where an exception goes when it is thrown outside the screen's own events. WinUI hands Application.UnhandledException what its events and timers throw.
// It never hears what a queued callback or an async void method throws after an await: Windows ends the app there, with the message nowhere.
using System.Runtime.ExceptionServices;
using Microsoft.UI.Xaml;

namespace Ouro.UI.Windows;

internal static class OuroErrors
{
    /// <summary>Throws this again from a timer's tick, where <see cref="Application.UnhandledException"/> hears it. Call it on the window's thread.</summary>
    public static void Raise(Exception error)
    {
        var thrown = ExceptionDispatchInfo.Capture(error);
        var timer = new DispatcherTimer();
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            thrown.Throw();
        };
        timer.Start();
    }

    /// <summary>Awaits an app's answer to an event; what it throws reaches the app as a Click handler's would.</summary>
    public static async void Run(Func<Task> answer)
    {
        try { await answer(); }
        catch (Exception error) { Raise(error); }
    }
}

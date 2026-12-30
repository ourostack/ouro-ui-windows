using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Ouro.UI.Windows;

namespace Lost;

public partial class App : Application
{
    private static readonly string[] Args = Environment.GetCommandLineArgs().Skip(1).ToArray();
    private Window? window;
    private static void Say(string line) => File.AppendAllText(Args[2], line.Replace("\r", " ").Replace("\n", " ") + "\n");

    public App()
    {
        if (Args[1] != "nohandler")
        {
            UnhandledException += (_, e) => { Say($"APP-UNHANDLED message='{e.Message}' exception='{e.Exception?.GetType().Name}: {e.Exception?.Message}'"); e.Handled = Args[1] == "handled"; };
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Say($"DOMAIN-UNHANDLED {e.ExceptionObject}");
        }
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var root = new StackPanel();
        window = new Window { Content = root };
        window.Activate();
        Say($"checks names: {OuroUI.ChecksNames}");
        var start = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        start.Tick += (_, _) => { start.Stop(); Go(root); };
        start.Start();
        var alive = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        alive.Tick += (_, _) => { Say("STILL RUNNING"); Environment.Exit(7); };
        alive.Start();
    }

    private static void Throw() => throw new ArgumentException("PROBE says what to fix.");

    private static async void Later() { await Task.Yield(); Throw(); }

    private static void Go(StackPanel root)
    {
        Say($"context: {SynchronizationContext.Current?.GetType().FullName}");
        switch (Args[0])
        {
            case "kit": root.Children.Add(new OuroItem { Title = "" }); break;
            case "event": Throw(); break;
            case "queue": DispatcherQueue.GetForCurrentThread().TryEnqueue(DispatcherQueuePriority.Low, Throw); break;
            case "post": SynchronizationContext.Current!.Post(_ => Throw(), null); break;
            case "later": Later(); break;
            case "timer": var t = new DispatcherTimer(); t.Tick += (_, _) => { t.Stop(); Throw(); }; t.Start(); break;
            case "layout": root.LayoutUpdated += (_, _) => Throw(); root.InvalidateMeasure(); break;
        }
    }
}

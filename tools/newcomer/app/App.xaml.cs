// What a blank WinUI app starts with; the README's files are the rest of the app.
using Microsoft.UI.Xaml;

namespace HelloOuro;

public partial class App : Application
{
    private Window? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new MainWindow();
        window.Activate();
    }
}

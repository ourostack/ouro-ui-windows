// Ouro Shop's start: one action runtime for the app, a window, and an App Action launch when there is one.
// Arguments (for CI and for trying it): --theme light|dark, --page list|gallery|fields|nav|lists|overlays|confirms|forms|chat|tables|composed|a2ui|cases|sheet|ring|screen|screen-plain|screen-fades|screen-footer|screen-first-run|screen-more|screen-two-pages|screen-centered|screen-typing|screen-typing-silent, --fold upright|across (with screen-two-pages: a fold through the middle of the window, half folded), --more press|near|loading (with screen-more: what the page says about more), --orders 30 (with it: how many it starts with), --direction rtl (with screen-centered: in Arabic, read from the right), --ouro-theme pearl|abyss|brass|chart|cookbook|coral, --self-report (the controls report what they drew to UI
// Automation), --time-scroll FILE (scroll a long conversation, write what each frame took, and leave), --fades FILE --cases FILE (replay core's fades cases, write what each step drew, and leave), --footer-check FILE --cases FILE (replay core's page footer cases on real pages, and leave), --two-pages-check FILE --cases FILE (the same for two pages), --centered-check FILE --cases FILE (the same for a centred group), --more-check FILE (go through a page's more and show on real pages, and leave), --typing FILE (check typing on an app's own screen, write what happened, and leave), and an ouro-shop:// URI when run unpackaged (packaged, Windows passes the URI as protocol activation).
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Ouro.Actions;
using Ouro.UI.Hx.Tokens;
using Ouro.UI.Windows;
using OuroShop.Actions;

namespace OuroShop;

public partial class App : Application
{
    private static readonly string[] Args = Environment.GetCommandLineArgs().Skip(1).ToArray();
    private Window? window;

    /// <summary>Where the app writes an exception it could not handle, so CI (and a person) can read why it stopped.</summary>
    public static string CrashLog { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OuroShop", "crash.txt");

    private static void Crashed(object? error)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(CrashLog)!); File.AppendAllText(CrashLog, $"[{DateTimeOffset.Now:O}] {error}\n\n"); } catch (IOException) { }
    }

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crashed(e.ExceptionObject);
        UnhandledException += (_, e) => Crashed(e.Exception);
        var theme = Arg("--theme");
        if (theme == "dark") RequestedTheme = ApplicationTheme.Dark;
        else if (theme == "light") RequestedTheme = ApplicationTheme.Light;
        if (Arg("--ouro-theme") is { } look) OuroUI.Theme = OuroTokens.Theme(Enum.Parse<OuroThemeName>(look, ignoreCase: true));
        OuroUI.ChecksNames = true;
        OuroUI.SelfReport = Args.Contains("--self-report");
        InitializeComponent();
    }

    internal static string? Arg(string name) => Array.IndexOf(Args, name) is var i and >= 0 && i + 1 < Args.Length ? Args[i + 1] : null;

    /// <summary>The app's one runtime: the buttons, the App Actions and the MCP server's calls all go through one like it.</summary>
    public static OuroActionRuntime Runtime { get; } = new(OuroActions.Catalog, ShoppingHandler.Handle,
        new OuroJsonlAudit(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OuroShop", "audit.jsonl")));

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { Launch(); } catch (Exception e) { Crashed(e); throw; }
    }

    private void Launch()
    {
        if (Arg("--ideas-proof") is { } ideasProof)
        {
            window = IdeasGallery.Proof(ideasProof);
            window.Activate();
            return;
        }
        if (Arg("--time-scroll") is { } times)
        {
            window = ScrollTiming.Start(times);
            window.Activate();
            return;
        }
        if (Arg("--footer-check") is { } footers)
        {
            window = FooterCheck.Start(footers, Arg("--cases") ?? throw new ArgumentException("--footer-check needs --cases <file>"));
            window.Activate();
            return;
        }
        if (Arg("--more-check") is { } mores)
        {
            window = MoreCheck.Start(mores);
            window.Activate();
            return;
        }
        if (Arg("--two-pages-check") is { } pages)
        {
            window = TwoPagesCheck.Start(pages, Arg("--cases") ?? throw new ArgumentException("--two-pages-check needs --cases <file>"));
            window.Activate();
            return;
        }
        if (Arg("--centered-check") is { } groups)
        {
            window = CenteredCheck.Start(groups, Arg("--cases") ?? throw new ArgumentException("--centered-check needs --cases <file>"));
            window.Activate();
            return;
        }
        if (Arg("--fades") is { } fades)
        {
            window = ScreenFades.Start(fades, Arg("--cases") ?? throw new ArgumentException("--fades FILE needs --cases FILE, core's screens cases"));
            window.Activate();
            return;
        }
        if (Arg("--typing") is { } typing)
        {
            window = ScreenTyping.Start(typing);
            window.Activate();
            return;
        }
        var w = new MainWindow(Arg("--page") ?? "list");
        window = w;
        Runtime.Confirm = OuroPerson.Dialog(() => w.Content?.XamlRoot);
        w.Activate();
        var activated = AppInstance.GetCurrent().GetActivatedEventArgs();
        var uri = activated.Kind == ExtendedActivationKind.Protocol && activated.Data is global::Windows.ApplicationModel.Activation.IProtocolActivatedEventArgs p
            ? p.Uri
            : Args.Where(a => a.StartsWith(OuroActions.Catalog.Scheme + "://", StringComparison.Ordinal)).Select(a => new Uri(a)).FirstOrDefault();
        if (uri is not null) w.Launched(uri);
    }
}

// Core's accessible-name rule (name.well-formed) where a control is built: every control needs a name a person can hear and say, and WinUI's XAML
// can't make a property required, so the kit checks the name when the control is on screen, in the app its developer runs.
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Ouro.Actions;

namespace Ouro.UI.Windows;

internal static class OuroNames
{
    // A message's name holds what a person wrote, which no developer can fix.
    private static readonly HashSet<string> Written = ["message"];
    // These may go without a name: a line, a list of terms, a card with no title, and a screen with no heading.
    private static readonly HashSet<string> Nameless = ["separator", "description-list", "card", "screen"];

    /// <summary>Checks a control's name once its properties have settled, and throws when a person couldn't hear or say it (<see cref="OuroUI.ChecksNames"/>).</summary>
    public static void Check(FrameworkElement e, string kind)
    {
        if (!OuroUI.ChecksNames || Written.Contains(kind) || !e.IsLoaded) return;
        DispatcherQueue.GetForCurrentThread()?.Later(DispatcherQueuePriority.Low, () =>
        {
            // A page header's name is its title, on the heading inside it.
            if (!e.IsLoaded || (e is OuroPageHeader h ? h.Title : FrameworkElementAutomationPeer.CreatePeerForElement(e)?.GetName()) is not { } name) return;
            if (name.Length == 0 && Nameless.Contains(kind)) return;
            Refuse(e, name, Shown(e));
        });
    }

    /// <summary>Names a control's own part, such as a clear button, and refuses a name a person couldn't hear or say.</summary>
    public static void Set(FrameworkElement part, string name)
    {
        if (OuroUI.ChecksNames) Refuse(part, name, null);
        AutomationProperties.SetName(part, name);
    }

    // Raised, not thrown here: the caller may be a method of the app's that has awaited, whose exceptions Windows loses. Written to stderr too, because Windows
    // says nothing of the message when the app has no handler for it.
    private static void Refuse(FrameworkElement e, string name, string? shown)
    {
        if (OuroAccessibleName.Fault(name, shown) is not { } fault) return;
        var message = $"The name of this {e.GetType().Name}, \"{name}\", {fault}";
        Console.Error.WriteLine($"Ouro: {message}");
        OuroErrors.Raise(new ArgumentException(message));
    }

    // The words the control shows, which its name has to hold even when the app gives it another.
    private static string? Shown(FrameworkElement e) => e switch
    {
        OuroButton { Label.Length: > 0 } b => b.Label,
        OuroBadge { Text.Length: > 0 } b => b.Text,
        OuroItem { Title.Length: > 0 } i => i.Title,
        OuroCard { Title.Length: > 0 } c => c.Title,
        OuroCheckbox { HideLabel: false, Label.Length: > 0 } c => c.Label,
        OuroSwitch { HideLabel: false, Label.Length: > 0 } s => s.Label,
        OuroPanel { HideTitle: false, Title.Length: > 0 } p => p.Title,
        _ => null,
    };
}

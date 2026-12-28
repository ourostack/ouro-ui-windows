// Keeps an app readable to screen readers and agents when something asks about its window as it opens (#158).
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ouro.UI.Windows;

internal static class OuroReadable
{
    /// <summary>UI Automation's id for Name, as uiautomationcore.h gives it.</summary>
    private static readonly Guid Name = new("c3a6921b-4a99-44f1-bca6-61187052c431");

    [DllImport("uiautomationcore.dll")] private static extern int UiaLookupId(int type, in Guid id);

    /// <summary>
    /// Has Windows load UI Automation when an app first uses the kit, which is before its window can be asked anything. WinUI looks its
    /// ids up once for each window and never checks them, and with the touch keyboard running about 1 window in 40 opened with every
    /// name, role and id empty until it closed. A module initializer, so an app has nothing to call and can't forget it.
    /// </summary>
#pragma warning disable CA2255 // Meant for apps, but the kit is where every app gets this.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Load() => _ = UiaLookupId(0, Name);
}

// Fails unless using the kit is what loads UI Automation. Makes no window, because WinUI may load it for one.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

if (Loaded())
{
    Console.WriteLine("::error::UI Automation was loaded before this app used the kit, so this check can't tell what loaded it (#158).");
    return 1;
}
UseKit();
if (!Loaded())
{
    Console.WriteLine("::error::Using the kit no longer loads UI Automation, so an app's window can open unreadable to screen readers (#158).");
    return 1;
}
Console.WriteLine("Using the kit loads UI Automation.");
return 0;

static bool Loaded() => GetModuleHandle("uiautomationcore.dll") != 0;

// A method of its own, so nothing touches the kit before the first look.
[MethodImpl(MethodImplOptions.NoInlining)] static void UseKit() => _ = Ouro.UI.Windows.OuroUI.SelfReport;

[DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string name);

// Fails unless UI Automation is already loaded when the app's own code starts, before it could make a window.
using System.Runtime.InteropServices;

if (GetModuleHandle("uiautomationcore.dll") != 0)
{
    Console.WriteLine("UI Automation is loaded before the app's own code runs.");
    return 0;
}
Console.WriteLine("::error::An app that installs the kit starts without UI Automation loaded, so its first window can open unreadable (#158).");
return 1;

[DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string name);

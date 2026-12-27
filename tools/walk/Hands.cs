// A person's hands: real key presses and mouse clicks through SendInput, which reach whatever window is in front, as a keyboard's and a mouse's do.
using System.Runtime.InteropServices;

namespace OuroShop.Walk;

internal static class Hands
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Mouse { public int X, Y; public uint Data, Flags, Time; public nint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public nint Extra; }

    [StructLayout(LayoutKind.Explicit)]
    private struct Either { [FieldOffset(0)] public Mouse Mouse; [FieldOffset(0)] public Keyboard Keyboard; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public Either Of; }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint kind);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    /// <summary>The process whose window is in front, which is where keys go.</summary>
    public static int InFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var process);
        return (int)process;
    }

    private const uint Up = 2, Extended = 1, Unicode = 4;

    private static readonly Dictionary<string, (ushort Key, bool Extended)> Names = new()
    {
        ["Tab"] = (0x09, false), ["Enter"] = (0x0D, false), ["Escape"] = (0x1B, false), ["Space"] = (0x20, false),
        ["PageUp"] = (0x21, true), ["PageDown"] = (0x22, true), ["End"] = (0x23, true), ["Home"] = (0x24, true),
        ["Left"] = (0x25, true), ["Up"] = (0x26, true), ["Right"] = (0x27, true), ["Down"] = (0x28, true),
        ["Menu"] = (0x5D, true), ["F10"] = (0x79, false), ["Shift"] = (0x10, false), ["Ctrl"] = (0x11, false), ["A"] = (0x41, false),
    };

    /// <summary>Presses and lets go of a key, or a chord such as Shift+F10.</summary>
    public static void Press(string chord)
    {
        var keys = chord.Split('+').Select(k => Names.TryGetValue(k, out var key) ? key : throw new ArgumentException($"No key named {k}")).ToList();
        Send(keys.Select(k => Key(k, 0)).Concat(Enumerable.Reverse(keys).Select(k => Key(k, Up))).ToArray());
    }

    /// <summary>Types text, a character at a time.</summary>
    public static void Type(string text)
    {
        foreach (var c in text)
        {
            Send([new Input { Type = 1, Of = new Either { Keyboard = new Keyboard { Scan = c, Flags = Unicode } } }, new Input { Type = 1, Of = new Either { Keyboard = new Keyboard { Scan = c, Flags = Unicode | Up } } }]);
            Thread.Sleep(20);
        }
    }

    /// <summary>Clicks the left button at a point on the screen.</summary>
    public static void Click(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(60);
        Send([new Input { Type = 0, Of = new Either { Mouse = new Mouse { Flags = 2 } } }]);
        Thread.Sleep(40);
        Send([new Input { Type = 0, Of = new Either { Mouse = new Mouse { Flags = 4 } } }]);
    }

    private static Input Key((ushort Key, bool Extended) key, uint flags) =>
        new() { Type = 1, Of = new Either { Keyboard = new Keyboard { Key = key.Key, Scan = (ushort)MapVirtualKeyW(key.Key, 0), Flags = flags | (key.Extended ? Extended : 0) } } };

    private static void Send(Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length) throw new InvalidOperationException($"SendInput was refused, error {Marshal.GetLastWin32Error()}");
    }
}

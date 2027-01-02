// A person's hands: real key presses and mouse clicks through SendInput, which reach whatever window is in front, as a keyboard's and a mouse's do, and a
// finger through Windows' touch injection, which reaches the window under it.
using System.Diagnostics;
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
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint which);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(nint window, out Edges edges);

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    /// <summary>The whole window, title bar and borders too. UI Automation sometimes gives only the page inside them for the same window, and a click on its "title bar" then lands on the page.</summary>
    public static System.Windows.Rect Frame(nint window)
    {
        const uint root = 2;
        if (!GetWindowRect(GetAncestor(window, root), out var at)) throw new System.ComponentModel.Win32Exception();
        return new(at.Left, at.Top, at.Right - at.Left, at.Bottom - at.Top);
    }

    /// <summary>The process whose window is in front, which is where keys go.</summary>
    public static int InFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var process);
        return (int)process;
    }

    private const uint Up = 2, Extended = 1, Unicode = 4;

    private static readonly Dictionary<string, (ushort Key, bool Extended)> Names = new()
    {
        ["Tab"] = (0x09, false), ["Enter"] = (0x0D, false), ["Escape"] = (0x1B, false), ["Space"] = (0x20, false), ["Backspace"] = (0x08, false),
        ["PageUp"] = (0x21, true), ["PageDown"] = (0x22, true), ["End"] = (0x23, true), ["Home"] = (0x24, true),
        ["Left"] = (0x25, true), ["Up"] = (0x26, true), ["Right"] = (0x27, true), ["Down"] = (0x28, true),
        ["Menu"] = (0x5D, true), ["F5"] = (0x74, false), ["F10"] = (0x79, false), ["Shift"] = (0x10, false), ["Ctrl"] = (0x11, false), ["A"] = (0x41, false), ["R"] = (0x52, false), ["V"] = (0x56, false),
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

    /// <summary>Clicks the left button, or the right one, at a point on the screen.</summary>
    public static void Click(int x, int y, bool right = false)
    {
        SetCursorPos(x, y);
        Thread.Sleep(60);
        Send([new Input { Type = 0, Of = new Either { Mouse = new Mouse { Flags = right ? 8u : 2u } } }]);
        Thread.Sleep(40);
        Send([new Input { Type = 0, Of = new Either { Mouse = new Mouse { Flags = right ? 16u : 4u } } }]);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pointer
    {
        public uint Type, Id, Frame, Flags;
        public nint Device, Target;
        public Point Pixel, Himetric, RawPixel, RawHimetric;
        public uint Time, History;
        public int Data;
        public uint KeyStates;
        public ulong Counter;
        public uint Change;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Finger
    {
        public Pointer At;
        public uint Flags, Mask;
        public Area Contact, RawContact;
        public uint Orientation, Pressure;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool InitializeTouchInjection(uint fingers, uint feedback);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool InjectTouchInput(uint count, Finger[] fingers);

    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    private const uint InRange = 2, InContact = 4, FingerDown = 0x10000, FingerMoved = 0x20000, FingerUp = 0x40000, Canceled = 0x8000;
    private static bool touching;

    /// <summary>
    /// Puts a finger down at the first point, takes it through the others, one every <paramref name="frame"/> ms, and holds it at the last for
    /// <paramref name="hold"/> ms before it lifts, so a hold of zero is a flick. With <paramref name="taken"/> Windows cancels the touch in place of the lift.
    /// Returns when each move after the first point went out and then when the finger lifted, in ms from when it landed.
    /// </summary>
    public static IReadOnlyList<long> Touch(IReadOnlyList<(int X, int Y)> path, int hold, int frame = 10, bool taken = false)
    {
        // 3 is TOUCH_FEEDBACK_NONE: Windows draws no ring under the finger, so a screenshot shows the app alone.
        if (!touching && !InitializeTouchInjection(1, 3)) throw new InvalidOperationException($"Windows refused touch injection, error {Marshal.GetLastWin32Error()}");
        touching = true;
        // Without this a sleep ends on Windows' own tick, up to 16 ms late. Each move also waits for its own time from the first, so what one is late by isn't added to the next.
        timeBeginPeriod(1);
        Inject(path[0], FingerDown | InRange | InContact);
        var clock = Stopwatch.StartNew();
        var sent = new List<long>();
        for (var i = 1; i < path.Count; i++)
        {
            if (i * frame - clock.ElapsedMilliseconds is > 0 and var left) Thread.Sleep((int)left);
            Inject(path[i], FingerMoved | InRange | InContact);
            sent.Add(clock.ElapsedMilliseconds);
        }
        // Windows lifts an injected finger it hears nothing from, so a held one keeps saying where it is.
        for (var held = 0; held < hold; held += frame)
        {
            Thread.Sleep(frame);
            Inject(path[^1], FingerMoved | InRange | InContact);
        }
        Inject(path[^1], taken ? FingerUp | Canceled : FingerUp);
        sent.Add(clock.ElapsedMilliseconds);
        timeEndPeriod(1);
        return sent;
    }

    private static void Inject((int X, int Y) at, uint flags)
    {
        var around = new Area { Left = at.X - 2, Top = at.Y - 2, Right = at.X + 2, Bottom = at.Y + 2 };
        var finger = new Finger { At = new Pointer { Type = 2, Flags = flags, Pixel = new Point { X = at.X, Y = at.Y } }, Mask = 7, Contact = around, Orientation = 90, Pressure = 32000 };
        if (!InjectTouchInput(1, [finger])) throw new InvalidOperationException($"Windows refused a touch at {at.X},{at.Y}, error {Marshal.GetLastWin32Error()}");
    }

    private static Input Key((ushort Key, bool Extended) key, uint flags) =>
        new() { Type = 1, Of = new Either { Keyboard = new Keyboard { Key = key.Key, Scan = (ushort)MapVirtualKeyW(key.Key, 0), Flags = flags | (key.Extended ? Extended : 0) } } };

    private static void Send(Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length) throw new InvalidOperationException($"SendInput was refused, error {Marshal.GetLastWin32Error()}");
    }
}

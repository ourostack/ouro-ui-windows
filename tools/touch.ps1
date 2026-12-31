# Fingers on a touch screen, injected as Windows sees them. Dot-source this.
Add-Type @"
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
public static class OuroTouch {
  [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] struct PointerInfo {
    public uint Type, Id, FrameId, Flags;
    public IntPtr Source, Target;
    public Point Pixel, Himetric, PixelRaw, HimetricRaw;
    public uint Time, HistoryCount;
    public int InputData;
    public uint KeyStates;
    public ulong PerformanceCount;
    public uint ButtonChangeType;
  }
  [StructLayout(LayoutKind.Sequential)] struct TouchInfo {
    public PointerInfo Pointer;
    public uint TouchFlags, TouchMask;
    public Rect Contact, ContactRaw;
    public uint Orientation, Pressure;
  }
  [DllImport("user32.dll", SetLastError=true)] static extern bool InitializeTouchInjection(uint count, uint feedback);
  [DllImport("user32.dll", SetLastError=true)] static extern bool InjectTouchInput(uint count, TouchInfo[] contacts);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
  const uint Down = 0x10006, Move = 0x20006, Up = 0x40000;
  static TouchInfo Finger(uint id, int x, int y, uint flags) {
    return new TouchInfo { Pointer = new PointerInfo { Type = 2, Id = id, Flags = flags, Pixel = new Point { X = x, Y = y } } };
  }
  static void Send(params TouchInfo[] fingers) {
    if (!InjectTouchInput((uint)fingers.Length, fingers)) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  static void Send(int x, int y, uint flags) { Send(Finger(0, x, y, flags)); }
  public static void Init() {
    if (!InitializeTouchInjection(3, 3)) throw new Win32Exception(Marshal.GetLastWin32Error());
  }
  static readonly Point[] at = new Point[3];
  static readonly bool[] down = new bool[3];
  // Every finger that is down has to be in every frame.
  static void Frame(int id, uint flags) {
    var all = new System.Collections.Generic.List<TouchInfo>();
    for (int i = 0; i < 3; i++) if (down[i]) all.Add(Finger((uint)i, at[i].X, at[i].Y, i == id ? flags : Move));
    Send(all.ToArray());
  }
  // One step at a time, for up to three fingers: "0 down 100 200", "0 move 0 -50" (from where it is), "0 up".
  public static void Play(params string[] steps) {
    foreach (string step in steps) {
      string[] part = step.Split(' ');
      int id = int.Parse(part[0]);
      if (part[1] == "up") {
        Frame(id, Up);
        down[id] = false;
      } else {
        int x = int.Parse(part[2]), y = int.Parse(part[3]);
        if (part[1] == "down") {
          at[id] = new Point { X = x, Y = y };
          down[id] = true;
          Frame(id, Down);
        } else {
          Point from = at[id];
          int count = Math.Min(20, Math.Max(Math.Abs(x), Math.Abs(y)));
          for (int i = 1; i <= count; i++) {
            Thread.Sleep(20);
            at[id] = new Point { X = from.X + x * i / count, Y = from.Y + y * i / count };
            Frame(id, Move);
          }
        }
      }
      Thread.Sleep(50);
    }
  }
  // Each finger goes its own distance, and both lift at the end.
  public static void TwoFingerDrag(int x, int y, int x2, int y2, int dy, int dy2) {
    Send(x, y, Down);
    Thread.Sleep(50);
    Send(Finger(0, x, y, Move), Finger(1, x2, y2, Down));
    for (int i = 1; i <= 20; i++) {
      Thread.Sleep(20);
      Send(Finger(0, x, y + dy * i / 20, Move), Finger(1, x2, y2 + dy2 * i / 20, Move));
    }
    Send(Finger(0, x, y + dy, Up), Finger(1, x2, y2 + dy2, Up));
  }
  static Thread holding;
  static volatile bool held;
  static volatile Exception lost;
  // Goes across, then down, and stays there until Lift. Windows drops a finger that sends nothing for a while, so it keeps sending.
  public static void AcrossThenDown(int x, int y, int dx, int dy) { AcrossThenDown(x, y, dx, dy, 0, 0); }
  // The same, and then back towards where it landed: up by backY and across by backX.
  public static void AcrossThenDown(int x, int y, int dx, int dy, int backX, int backY) {
    Send(x, y, Down);
    for (int i = 1; i <= 20; i++) { Thread.Sleep(20); Send(x + dx * i / 20, y, Move); }
    for (int i = 1; i <= dy; i++) { Thread.Sleep(10); Send(x + dx, y + i, Move); }
    int steps = Math.Max(backX, backY);
    for (int i = 1; i <= steps; i++) { Thread.Sleep(10); Send(x + dx - backX * i / steps, y + dy - backY * i / steps, Move); }
    int endX = x + dx - backX, endY = y + dy - backY;
    held = true;
    lost = null;
    holding = new Thread(() => {
      try {
        while (held) { Send(endX, endY, Move); Thread.Sleep(20); }
        Send(endX, endY, Up);
      } catch (Exception e) { lost = e; }
    });
    holding.Start();
  }
  public static void Lift() {
    held = false;
    holding.Join();
    if (lost != null) throw lost;
  }
  public static void Drag(int x, int y, int dx, int dy) {
    Send(x, y, 0x10006);
    Thread.Sleep(50);
    for (int i = 1; i <= 20; i++) { Send(x + dx * i / 20, y + dy * i / 20, 0x20006); Thread.Sleep(20); }
    Send(x + dx, y + dy, 0x40000);
  }
}
"@

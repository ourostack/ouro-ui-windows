// Ouro Shop's cases page as assistive technology sees it: its window, its elements, the element with keyboard focus, and what it announces.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using Com = Interop.UIAutomationClient;

namespace OuroShop.Walk;

/// <summary>One element in a case's tree, as the evidence keeps it.</summary>
internal sealed record Node(string Id, string AutomationId, string Role, string Name, IReadOnlyList<string> States, IReadOnlyList<string> Actions, bool Focusable, IReadOnlyList<Node> Children);

/// <summary>Where keyboard focus stopped: the element, the case it is in and the slot it fills, if any.</summary>
internal sealed record Stop(string Id, string AutomationId, string Role, string Name, string? Case, string? Slot);

internal sealed class Shop : IDisposable
{
    private readonly Process process;
    private readonly ConcurrentQueue<string> said = new(), told = new();
    private Com.CUIAutomation8? com;
    private Listener? listener;

    private readonly nint handle;

    /// <summary>The app's window, looked up each time: Windows can drop an element that is kept, and every search under it then finds nothing (#116).</summary>
    public AutomationElement Window => AutomationElement.FromHandle(handle);

    public Shop(string app, string arguments, string page = "cases")
    {
        foreach (var old in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app)))
        {
            old.Kill();
            old.WaitForExit();
        }
        logged = File.Exists(CrashLog) ? new FileInfo(CrashLog).Length : 0;
        process = Process.Start(new ProcessStartInfo(app, $"--page {page} {arguments}") { UseShellExecute = false })!;
        var window = Wait.For(() => AutomationElement.RootElement.FindFirst(TreeScope.Children, Mine) is { } w && ById(w, "end") is not null ? w : null, 60_000)
            ?? throw new TimeoutException($"Ouro Shop's {page} page didn't open in 60 s{Crash()}");
        handle = window.Current.NativeWindowHandle;
        Thread.Sleep(1500);
        ToFront();
    }

    private Condition Mine => new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id);

    private static readonly string CrashLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OuroShop", "crash.txt");
    private static long logged;

    /// <summary>What the app wrote when it crashed, so a failure says why; not what an earlier run wrote.</summary>
    public static string Crash()
    {
        if (!File.Exists(CrashLog)) return "";
        using var log = new StreamReader(new FileStream(CrashLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        log.BaseStream.Seek(Math.Min(logged, log.BaseStream.Length), SeekOrigin.Begin);
        return log.ReadToEnd().Trim() is { Length: > 0 } text ? $". Its crash log: {text}" : "";
    }

    public bool Running => !process.HasExited;

    /// <summary>How the app died, or null while it runs. A crashed app's page is gone before Windows is done with its process, so an app whose page doesn't answer gets time to end.</summary>
    public string? Died()
    {
        if (!process.HasExited && (Answers() || !process.WaitForExit(30_000))) return null;
        return $"Ouro Shop stopped running, exit code 0x{process.ExitCode:X8}{Crash()}";
    }

    private bool Answers()
    {
        try { return ById(Window, "start") is not null; }
        catch (Exception x) when (x is ElementNotAvailableException or System.Runtime.InteropServices.COMException or TimeoutException) { return false; }
    }

    /// <summary>A click on the title bar puts the window in front, as a person's would; keys go to the window in front.</summary>
    private void ToFront()
    {
        for (var i = 0; i < 10; i++)
        {
            if (i % 2 == 1) try { Window.SetFocus(); } catch (InvalidOperationException) { }
            var r = Hands.Frame(handle);
            Hands.Click((int)(r.X + r.Width / 2), (int)r.Y + 14);
            if (Wait.For(() => Hands.InFront() == process.Id ? "" : null, 1000) is not null) return;
        }
        var front = AutomationElement.FromHandle(Hands.GetForegroundWindow()).Current;
        throw new InvalidOperationException($"Ouro Shop's window didn't come to the front; \"{front.Name}\" ({front.ClassName}, process {front.ProcessId}) is there and Ouro Shop is process {process.Id}");
    }

    /// <summary>A press on the empty edge of the page, outside anything open over it.</summary>
    public void PressOutside()
    {
        var r = Hands.Frame(handle);
        Hands.Click((int)r.X + 20, (int)r.Y + 140);
    }

    public static AutomationElement? ById(AutomationElement root, string id) => root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));

    /// <summary>
    /// The element with this automation id, or null when the page has none. A search sometimes finds nothing in a page that is there, for a moment (#116),
    /// while the window itself still answers (#128). So each search looks for the events line too, which is always on the page: without it the page wasn't
    /// read, and this throws for <see cref="Wait.For"/> to ask again instead of saying "not there".
    /// </summary>
    public AutomationElement? InPage(string id)
    {
        var found = Window.FindAll(TreeScope.Descendants, new OrCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, id), Line)).Cast<AutomationElement>().ToList();
        if (!found.Any(IsLine)) throw Unread();
        return found.FirstOrDefault(e => e.Current.AutomationId == id);
    }

    private const string LineId = "case.events";
    private static readonly Condition Line = new PropertyCondition(AutomationElement.AutomationIdProperty, LineId);

    private static bool IsLine(AutomationElement e) => e.Current.AutomationId == LineId;

    private static ElementNotAvailableException Unread() => new("Ouro Shop's page couldn't be read");

    /// <summary>What the events line says. It is never empty, so an empty one wasn't read either.</summary>
    public string Events() => InPage(LineId)!.Current.Name is { Length: > 0 } said ? said : throw Unread();

    public AutomationElement Need(string id) => ById(Window, id) ?? throw new InvalidOperationException($"No element with the automation id {id}");

    /// <summary>
    /// An element by what a check calls it: #id for an automation id, or its role and name, "Button|Save". A name that ends in * is the start of
    /// one. It is looked for in the case first, then in the page and in what is open over it.
    /// </summary>
    public AutomationElement? Find(string what, string scope)
    {
        if (what.StartsWith('#')) return InPage(what[1..]);
        if (InPage(scope) is { } at && Within(at, what) is { } here) return here;
        var read = false;
        foreach (AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children, Mine))
            foreach (AutomationElement e in top.FindAll(TreeScope.Descendants, new OrCondition(Like(what), Line)))
            {
                if (Matches(e, what)) return e;
                read |= IsLine(e);
            }
        return read ? null : throw Unread();
    }

    /// <summary>Whether the case itself has no such element, whatever else on the page does. A case that reads as empty wasn't read.</summary>
    public bool Without(string what, string scope)
    {
        var parts = (InPage(scope) ?? throw Unread()).FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().ToList();
        return parts.Count == 0 ? throw Unread() : !parts.Any(e => Matches(e, what));
    }

    /// <summary>Every element on the page and in what is open over it, in reading order.</summary>
    public List<AutomationElement> All()
    {
        var all = AutomationElement.RootElement.FindAll(TreeScope.Children, Mine).Cast<AutomationElement>().SelectMany(top => top.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>()).ToList();
        return all.Any(IsLine) ? all : throw Unread();
    }

    private static AutomationElement? Within(AutomationElement root, string what) => root.FindAll(TreeScope.Descendants, Like(what)).Cast<AutomationElement>().FirstOrDefault(e => Matches(e, what));

    // What UI Automation can look for by itself: a whole name. The start of one is matched here, element by element.
    private static Condition Like(string what) => what.EndsWith('*') ? Condition.TrueCondition : new PropertyCondition(AutomationElement.NameProperty, Named(what).Name);

    private static (string Role, string Name) Named(string what) => what.IndexOf('|') is var bar and > 0 ? (what[..bar], what[(bar + 1)..]) : throw new ArgumentException($"{what} is no role|name");

    public static bool Matches(AutomationElement e, string what)
    {
        if (what.StartsWith('#')) return e.Current.AutomationId == what[1..];
        var (role, name) = Named(what);
        return (role == "*" || Role(e) == role) && (name.EndsWith('*') ? e.Current.Name.StartsWith(name[..^1], StringComparison.Ordinal) : e.Current.Name == name);
    }

    public static string Role(AutomationElement e) => e.Current.ControlType.ProgrammaticName["ControlType.".Length..];

    public static string Id(AutomationElement e) => string.Join(".", e.GetRuntimeId());

    /// <summary>The element with keyboard focus, or null while it moves.</summary>
    public static AutomationElement? Focused()
    {
        try
        {
            var e = AutomationElement.FocusedElement;
            _ = e?.Current.Name;
            return e;
        }
        catch (Exception x) when (x is ElementNotAvailableException or System.Runtime.InteropServices.COMException or TimeoutException) { return null; }
    }

    /// <summary>Puts focus on an element through UI Automation, to start from; what is checked comes after, by key.</summary>
    public static void Focus(AutomationElement e)
    {
        var id = Id(e);
        for (var i = 0; i < 3; i++)
        {
            try { e.SetFocus(); } catch (InvalidOperationException) { }
            if (Wait.For(() => Focused() is { } now && Id(now) == id ? now : null, 1000) is not null) return;
        }
        throw new InvalidOperationException($"{Role(e)} \"{e.Current.Name}\" didn't take focus; it is on {(Focused() is { } f ? $"{Role(f)} \"{f.Current.Name}\"" : "nothing")}");
    }

    /// <summary>Describes a stop: its nearest ancestor with a case's, an opener's or an extra's id says where it is.</summary>
    public static Stop Describe(AutomationElement e)
    {
        string? at = null, slot = null;
        for (var up = e; up is not null && at is null; up = TreeWalker.RawViewWalker.GetParent(up))
        {
            var id = up.Current.AutomationId;
            if (id.StartsWith("slot.", StringComparison.Ordinal)) slot ??= id["slot.".Length..];
            // OuroScreen gives each part its node's id, and a page case's own content is the node "content", and its footer's button the node "footer".
            else if (id is "screen.content" or "screen.footer") slot ??= id["screen.".Length..];
            else if (id is "start" or "end" || id.StartsWith("case.", StringComparison.Ordinal) || id.StartsWith("extra.", StringComparison.Ordinal) || id.StartsWith("open.", StringComparison.Ordinal)) at = id;
        }
        return new(Id(e), e.Current.AutomationId, Role(e), e.Current.Name, at, slot);
    }

    /// <summary>Presses Tab or Shift+Tab and gives the element focus moved to, or null when it didn't move.</summary>
    public static AutomationElement? Tab(bool back)
    {
        var was = Focused() is { } f ? Id(f) : "";
        Hands.Press(back ? "Shift+Tab" : "Tab");
        return Wait.For(() => Focused() is { } now && Id(now) != was ? now : null, 5000);
    }

    /// <summary>
    /// The stops from the focused element until <paramref name="end"/> says to stop; in a panel they are a ring. A walk that can't go on keeps the stops it made and ends
    /// with one that has no id and says why.
    /// </summary>
    public List<Stop> Walk(bool back, Func<Stop, List<Stop>, bool> end, bool ring = false)
    {
        var stops = new List<Stop>();
        string After() => stops.Count == 0 ? "at the first press" : $"after {stops[^1].Role} \"{stops[^1].Name}\" in {stops[^1].Case}";
        List<Stop> Cut(string why)
        {
            stops.Add(new("", "", "", why, null, null));
            return stops;
        }
        try
        {
            // More stops than the page has, so a walk that never gets back ends and says so.
            while (stops.Count < 400)
            {
                if (Tab(back) is not { } now)
                {
                    // A panel with one control: Tab comes round to where it was.
                    if (stops.Count < 2 && ring && Focused() is { } only && (stops.Count == 0 || stops[0].Id == Id(only))) return [Describe(only)];
                    return Cut($"focus didn't move from {(Focused() is { } on ? $"{Role(on)} \"{on.Current.Name}\" in {Describe(on).Case}" : "nothing")}, {After()}");
                }
                // The app died, and Windows gave focus to another window.
                if (now.Current.ProcessId != process.Id) return Cut($"focus left Ouro Shop {After()}");
                var stop = Describe(now);
                if (end(stop, stops)) return stops;
                stops.Add(stop);
            }
        }
        catch (Exception x) when (x is ElementNotAvailableException or System.Runtime.InteropServices.COMException or TimeoutException) { return Cut($"{x.Message} {After()}"); }
        return Cut("the walk never got back");
    }

    private static readonly (AutomationProperty Has, string Action)[] Patterns =
    [
        (AutomationElement.IsInvokePatternAvailableProperty, "invoke"), (AutomationElement.IsTogglePatternAvailableProperty, "toggle"),
        (AutomationElement.IsExpandCollapsePatternAvailableProperty, "expandCollapse"), (AutomationElement.IsSelectionItemPatternAvailableProperty, "select"),
        (AutomationElement.IsSelectionPatternAvailableProperty, "selection"), (AutomationElement.IsValuePatternAvailableProperty, "setValue"),
        (AutomationElement.IsRangeValuePatternAvailableProperty, "setRangeValue"), (AutomationElement.IsScrollPatternAvailableProperty, "scroll"),
        (AutomationElement.IsScrollItemPatternAvailableProperty, "scrollIntoView"), (AutomationElement.IsTextPatternAvailableProperty, "text"),
        (AutomationElement.IsGridPatternAvailableProperty, "grid"), (AutomationElement.IsGridItemPatternAvailableProperty, "gridItem"),
        (AutomationElement.IsTablePatternAvailableProperty, "table"), (AutomationElement.IsTableItemPatternAvailableProperty, "tableItem"),
        (AutomationElement.IsWindowPatternAvailableProperty, "window"), (AutomationElement.IsTransformPatternAvailableProperty, "transform"),
    ];

    /// <summary>An element's tree in the control view, read in one go.</summary>
    public static Node Read(AutomationElement e)
    {
        var request = new CacheRequest { TreeScope = TreeScope.Subtree, TreeFilter = Automation.ControlViewCondition, AutomationElementMode = AutomationElementMode.None };
        foreach (var p in new[] { AutomationElement.RuntimeIdProperty, AutomationElement.AutomationIdProperty, AutomationElement.ControlTypeProperty, AutomationElement.NameProperty, AutomationElement.IsEnabledProperty, AutomationElement.IsKeyboardFocusableProperty,
            AutomationElement.HeadingLevelProperty, AutomationElement.IsRequiredForFormProperty, AutomationElement.HelpTextProperty, AutomationElement.ItemStatusProperty, AutomationElement.IsPasswordProperty,
            TogglePattern.ToggleStateProperty, ExpandCollapsePattern.ExpandCollapseStateProperty, SelectionItemPattern.IsSelectedProperty, ValuePattern.ValueProperty, ValuePattern.IsReadOnlyProperty }) request.Add(p);
        foreach (var (has, _) in Patterns) request.Add(has);
        return Keep(e.GetUpdatedCache(request));
    }

    private static Node Keep(AutomationElement e)
    {
        bool Has(AutomationProperty p) => e.GetCachedPropertyValue(p) is true;
        var states = new List<string>();
        if (!e.Cached.IsEnabled) states.Add("disabled");
        if (Has(AutomationElement.IsTogglePatternAvailableProperty)) states.Add($"toggle {e.GetCachedPropertyValue(TogglePattern.ToggleStateProperty)}");
        if (Has(AutomationElement.IsExpandCollapsePatternAvailableProperty)) states.Add($"{e.GetCachedPropertyValue(ExpandCollapsePattern.ExpandCollapseStateProperty)}");
        if (Has(AutomationElement.IsSelectionItemPatternAvailableProperty)) states.Add(e.GetCachedPropertyValue(SelectionItemPattern.IsSelectedProperty) is true ? "selected" : "not selected");
        if (Has(AutomationElement.IsValuePatternAvailableProperty))
        {
            states.Add($"value \"{e.GetCachedPropertyValue(ValuePattern.ValueProperty)}\"");
            if (Has(ValuePattern.IsReadOnlyProperty)) states.Add("read only");
        }
        if (e.Cached.IsRequiredForForm) states.Add("required");
        if (e.Cached.IsPassword) states.Add("password");
        if (e.GetCachedPropertyValue(AutomationElement.HeadingLevelProperty) is { } level && $"{level}" is not ("None" or "0")) states.Add($"heading {level}");
        if (e.Cached.HelpText is { Length: > 0 } help) states.Add($"help \"{help}\"");
        if (e.Cached.ItemStatus is { Length: > 0 } status) states.Add($"status \"{status}\"");
        var id = e.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty) as int[] ?? [];
        return new(string.Join(".", id), e.Cached.AutomationId, e.Cached.ControlType.ProgrammaticName["ControlType.".Length..], e.Cached.Name, states,
            Patterns.Where(p => Has(p.Has)).Select(p => p.Action).ToList(), e.Cached.IsKeyboardFocusable, e.CachedChildren.Cast<AutomationElement>().Select(Keep).ToList());
    }

    /// <summary>Hears what the window announces to a screen reader (UI Automation's Notification event).</summary>
    public void Listen()
    {
        com = new Com.CUIAutomation8();
        listener = new(said, told);
        ((Com.IUIAutomation5)com).AddNotificationEventHandler(com.GetRootElement(), Com.TreeScope.TreeScope_Subtree, com.CreateCacheRequest(), listener);
        // A live region's words, kept with the event, so a line corrected afterwards still shows what was said first.
        var words = com.CreateCacheRequest();
        words.AddProperty(Com.UIA_PropertyIds.UIA_NamePropertyId);
        com.AddAutomationEventHandler(Com.UIA_EventIds.UIA_LiveRegionChangedEventId, com.GetRootElement(), Com.TreeScope.TreeScope_Subtree, words, listener);
        // What shows the connection works when nothing is announced: Windows tells the same client about every focus change.
        com.AddFocusChangedEventHandler(null, listener);
    }

    /// <summary>What was announced since the last call to <see cref="Hush"/>.</summary>
    public IReadOnlyList<string> Said => [.. said];

    /// <summary>How many focus changes the same client heard about.</summary>
    public int Heard => listener?.FocusChanges ?? 0;

    /// <summary>The words of each live region that changed since the last call to <see cref="Hush"/>.</summary>
    public IReadOnlyList<string> Told => [.. told];

    public void Hush()
    {
        said.Clear();
        told.Clear();
    }

    [System.Runtime.InteropServices.ComVisible(true)]
    public sealed class Listener(ConcurrentQueue<string> said, ConcurrentQueue<string> told) : Com.IUIAutomationNotificationEventHandler, Com.IUIAutomationEventHandler, Com.IUIAutomationFocusChangedEventHandler
    {
        public int FocusChanges;

        public void HandleFocusChangedEvent(Com.IUIAutomationElement sender) => Interlocked.Increment(ref FocusChanges);

        public void HandleAutomationEvent(Com.IUIAutomationElement sender, int eventId) => told.Enqueue(sender.CachedName);

        public void HandleNotificationEvent(Com.IUIAutomationElement sender, Com.NotificationKind notificationKind, Com.NotificationProcessing notificationProcessing, string displayString, string activityId) => said.Enqueue(displayString);
    }

    public void Dispose()
    {
        if (com is not null) try { com.RemoveAllEventHandlers(); } catch (System.Runtime.InteropServices.COMException) { }
        if (!process.HasExited)
        {
            process.Kill();
            process.WaitForExit();
        }
    }
}

internal static class Wait
{
    /// <summary>Asks until there is an answer or the time is up.</summary>
    public static T? For<T>(Func<T?> ask, int milliseconds) where T : class
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                if (ask() is { } answer) return answer;
            }
            catch (Exception x) when (x is ElementNotAvailableException or System.Runtime.InteropServices.COMException) { }
            if (clock.ElapsedMilliseconds > milliseconds) return null;
            Thread.Sleep(15);
        }
    }
}

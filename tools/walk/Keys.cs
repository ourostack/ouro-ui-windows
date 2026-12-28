// Runs keys.json: what each spec's accessibility.keyboard says, done with those keys at the real window. Each scenario names the case it is done on
// and the words of the spec it shows, then its steps. tools/claims.mts judges the record this writes.
//   focus X      start here (through UI Automation)          keys K K     press these keys, one after another
//   type T       type this text                              click X      press the mouse on X, or on "outside", the page's empty edge
//   hit X        verify X's clickable point                  clickhit X   click X at its verified clickable point
//   reveal       bring this case into the page's viewport
//   at X         keyboard focus is on X                      state X = S  X reports S, such as "toggle On" or "selected"
//   rememberbounds K X   remember X's screen bounds as K     samebounds K P   X has not moved by more than P pixels
//   movedbounds K P      X has moved by more than P pixels
//   shown X      X is there                                  gone X       X is not
//   hears E      the control raised E since the last keys    quiet        it raised nothing
//   says W       a screen reader was told W since the last keys
// X is Role|Name, Role|Start of a name*, *|Name for any role, or #automationId. {case} is the scenario's component.case.
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using Com = Interop.UIAutomationClient;

namespace OuroShop.Walk;

internal sealed class Keys(string app)
{
    private Shop shop = Open(app);
    private readonly Com.CUIAutomation8 automation = new();
    private int before;
    private readonly Dictionary<string, (string Target, double X, double Y, double Width, double Height)> bounds = [];

    private static Shop Open(string app)
    {
        var shop = new Shop(app, "--theme light");
        shop.Listen();
        return shop;
    }

    public object Run(JsonElement scenarios)
    {
        var done = new List<object>();
        foreach (var s in scenarios.EnumerateArray())
        {
            if (!s.TryGetProperty("do", out var steps)) continue;
            foreach (var on in s.GetProperty("cases").EnumerateObject())
            {
                bounds.Clear();
                var at = $"{s.GetProperty("component").GetString()}.{on.Name}";
                var record = new List<object>();
                string? failed = null;
                foreach (var step in steps.EnumerateArray())
                {
                    var words = on.Value.EnumerateObject().Aggregate(step.GetString()!.Replace("{case}", at), (text, v) => text.Replace($"{{{v.Name}}}", v.Value.GetString()));
                    string got;
                    try
                    {
                        failed = Do(words, at, out got) ? null : words;
                    }
                    catch (Exception x)
                    {
                        got = x.Message;
                        failed = words;
                    }
                    record.Add(new { step = words, got });
                    if (failed is not null) break;
                }
                Console.WriteLine($"{(failed is null ? "ok  " : "FAIL")} {at}: {(failed is null ? $"{steps.GetArrayLength()} steps" : JsonSerializer.Serialize(record[^1], Program.Json))}");
                done.Add(new { component = s.GetProperty("component").GetString(), on = on.Name, says = s.GetProperty("says"), ok = failed is null, steps = record });
                // What a failure left open or half done would fail the next ones too.
                if (failed is null && shop.Running) continue;
                shop.Dispose();
                shop = Open(app);
                before = 0;
            }
        }
        shop.Dispose();
        return done;
    }

    private static T Sure<T>(Func<T> ask) where T : class => Wait.For(ask, 3000) ?? throw new InvalidOperationException("Ouro Shop's page didn't answer for 3 s");

    private List<(int N, string Text)> Events() => Sure(() =>
        shop.Events().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => (N: int.Parse(l[..l.IndexOf(' ')]), Text: l[(l.IndexOf(' ') + 1)..])).ToList());

    private void Mark()
    {
        before = Events()[^1].N;
        shop.Hush();
    }

    private static bool Usable(AutomationElement element)
    {
        var current = element.Current;
        var rect = current.BoundingRectangle;
        return Bounds.Usable(rect.X, rect.Y, rect.Width, rect.Height, current.IsOffscreen);
    }

    private Point? HitPoint(AutomationElement target, out string detail)
    {
        var current = target.Current;
        var rect = current.BoundingRectangle;
        var usable = Bounds.Usable(rect.X, rect.Y, rect.Width, rect.Height, current.IsOffscreen);
        var hasPoint = target.TryGetClickablePoint(out var point);
        detail = $"rect {rect.X:0.##},{rect.Y:0.##} {rect.Width:0.##}x{rect.Height:0.##}; offscreen {current.IsOffscreen}; usable {usable}; point " +
            (hasPoint ? $"{point.X:0.##},{point.Y:0.##}" : "unavailable");
        if (!hasPoint && usable)
        {
            point = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
            detail += $"; center {point.X:0.##},{point.Y:0.##}";
            hasPoint = true;
        }
        if (!hasPoint || !double.IsFinite(point.X) || !double.IsFinite(point.Y) ||
            point.X < int.MinValue || point.X > int.MaxValue || point.Y < int.MinValue || point.Y > int.MaxValue)
        {
            detail += "; hit unavailable";
            return null;
        }
        point = new Point((int)point.X, (int)point.Y);
        var managedHit = AutomationElement.FromPoint(point);
        if (managedHit is not null)
            detail += $"; managed hit {Shop.Role(managedHit)}|{managedHit.Current.Name}; class {managedHit.Current.ClassName}";
        var hit = automation.ElementFromPoint(new Com.tagPOINT { x = (int)point.X, y = (int)point.Y });
        if (hit is null) detail += "; hit unavailable";
        else
        {
            var hitRect = hit.CurrentBoundingRectangle;
            detail += $"; COM hit {hit.CurrentName}; class {hit.CurrentClassName}; id {hit.CurrentAutomationId}; " +
                $"rect {hitRect.left},{hitRect.top} {hitRect.right - hitRect.left}x{hitRect.bottom - hitRect.top}";
        }
        var targetId = Shop.Id(target);
        for (var ancestor = hit; ancestor is not null; ancestor = automation.RawViewWalker.GetParentElement(ancestor))
            if (string.Join(".", ancestor.GetRuntimeId()) == targetId)
            {
                detail += "; in target subtree";
                return usable ? point : null;
            }
        detail += "; outside target subtree";
        return null;
    }

    private bool Do(string step, string at, out string got)
    {
        var space = step.IndexOf(' ');
        var (verb, what) = space < 0 ? (step, "") : (step[..space], step[(space + 1)..]);
        // An extra's frame, where the app put one, else the spec's case.
        var scope = Sure(() => shop.InPage($"extra.{at}") is not null ? $"extra.{at}" : $"case.{at}");
        got = "";
        const int wait = 3000;
        switch (verb)
        {
            case "reveal":
            {
                var frame = Wait.For(() => shop.InPage(scope), wait) ?? throw new InvalidOperationException($"no {scope}");
                if (!frame.TryGetCurrentPattern(ScrollItemPattern.Pattern, out var pattern))
                    throw new InvalidOperationException($"{scope} cannot scroll into view");
                ((ScrollItemPattern)pattern).ScrollIntoView();
                return true;
            }
            case "focus":
                Shop.Focus(Wait.For(() => shop.Find(what, scope), wait) ?? throw new InvalidOperationException($"no {what}"));
                return true;
            case "keys":
                Mark();
                foreach (var key in what.Split(' '))
                {
                    Hands.Press(key);
                    Thread.Sleep(150);
                }
                return true;
            case "type":
                Mark();
                Hands.Type(what);
                Thread.Sleep(150);
                return true;
            case "click":
                Mark();
                if (what == "outside") shop.PressOutside();
                else
                {
                    var r = (Wait.For(() => shop.Find(what, scope), wait) ?? throw new InvalidOperationException($"no {what}")).Current.BoundingRectangle;
                    Hands.Click((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
                }
                Thread.Sleep(150);
                return true;
            case "hit":
            {
                var target = Wait.For(() => shop.Find(what, scope), wait);
                if (target is null) { got = $"no {what}"; return false; }
                var point = HitPoint(target, out got);
                return point is not null;
            }
            case "clickhit":
            {
                Mark();
                var target = Wait.For(() => shop.Find(what, scope), wait) ?? throw new InvalidOperationException($"no {what}");
                var point = HitPoint(target, out got);
                if (point is null) return false;
                Hands.Click((int)point.Value.X, (int)point.Value.Y);
                Thread.Sleep(150);
                return true;
            }
            case "rememberbounds":
            {
                var cut = what.IndexOf(' ');
                var key = what[..cut];
                var target = what[(cut + 1)..];
                var element = Wait.For(() => shop.Find(target, scope) is { } found && Usable(found) ? found : null, wait)
                    ?? throw new InvalidOperationException($"no visible finite nonempty bounds for {target}");
                var rect = element.Current.BoundingRectangle;
                bounds[key] = (target, rect.X, rect.Y, rect.Width, rect.Height);
                got = $"{rect.X:0.##},{rect.Y:0.##} {rect.Width:0.##}x{rect.Height:0.##}";
                return true;
            }
            case "samebounds":
            {
                var cut = what.LastIndexOf(' ');
                var key = what[..cut];
                var tolerance = double.Parse(what[(cut + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                var movement = double.NaN;
                var stableSince = Stopwatch.StartNew();
                var stable = false;
                var stayed = Wait.For(() =>
                {
                    var anchor = bounds[key];
                    var element = shop.Find(anchor.Target, scope);
                    if (element is null || !Usable(element))
                    {
                        stable = false;
                        movement = double.NaN;
                        return null;
                    }
                    var rect = element.Current.BoundingRectangle;
                    movement = new[]
                    {
                        Math.Abs(rect.X - anchor.X), Math.Abs(rect.Y - anchor.Y),
                        Math.Abs(rect.Width - anchor.Width), Math.Abs(rect.Height - anchor.Height),
                    }.Max();
                    if (!double.IsFinite(movement) || movement > tolerance)
                    {
                        stable = false;
                        return null;
                    }
                    if (!stable)
                    {
                        stable = true;
                        stableSince.Restart();
                    }
                    return stableSince.ElapsedMilliseconds >= 250 ? element : null;
                }, wait);
                got = double.IsNaN(movement) ? "anchor not found" : $"{movement:0.##} px";
                return stayed is not null;
            }
            case "movedbounds":
            {
                var cut = what.LastIndexOf(' ');
                var key = what[..cut];
                var tolerance = double.Parse(what[(cut + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                var movement = double.NaN;
                var moved = Wait.For(() =>
                {
                    var anchor = bounds[key];
                    var element = shop.Find(anchor.Target, scope);
                    if (element is null || !Usable(element))
                    {
                        movement = double.NaN;
                        return null;
                    }
                    var rect = element.Current.BoundingRectangle;
                    movement = new[]
                    {
                        Math.Abs(rect.X - anchor.X), Math.Abs(rect.Y - anchor.Y),
                        Math.Abs(rect.Width - anchor.Width), Math.Abs(rect.Height - anchor.Height),
                    }.Max();
                    return double.IsFinite(movement) && movement > tolerance ? element : null;
                }, wait);
                got = double.IsNaN(movement) ? "anchor not found" : $"{movement:0.##} px";
                return moved is not null;
            }
            case "at":
            {
                var found = Wait.For(() => Shop.Focused() is { } now && Shop.Matches(now, what) && Mine(now, scope) ? now : null, wait);
                // It has to stay there: a menu's close or an app's change may still move it.
                if (found is not null) Thread.Sleep(250);
                var on = Shop.Focused();
                got = on is null ? "nothing" : $"{Shop.Role(on)}|{on.Current.Name}";
                return found is not null && on is not null && Shop.Matches(on, what);
            }
            case "shown":
                got = Wait.For(() => shop.Find(what, scope), wait) is null ? "not there" : "there";
                return got == "there";
            case "gone":
                got = Wait.For(() => shop.Find(what, scope) is null ? "gone" : null, wait) ?? "still there";
                return got == "gone";
            case "state":
            {
                var cut = what.LastIndexOf(" = ", StringComparison.Ordinal);
                var (which, state) = (what[..cut], what[(cut + 3)..]);
                var states = "";
                var found = Wait.For(() =>
                {
                    var node = shop.Find(which, scope) is { } e ? Shop.Read(e) : null;
                    states = node is null ? "not there" : string.Join(", ", node.States);
                    return node?.States.Contains(state) == true ? node : null;
                }, wait);
                got = states;
                return found is not null;
            }
            case "hears":
            {
                var found = Wait.For(() => Events().Any(e => e.N > before && e.Text == $"{at}: {what}") ? "" : null, wait);
                got = string.Join("; ", Events().Where(e => e.N > before).Select(e => e.Text));
                return found is not null;
            }
            case "quiet":
                Thread.Sleep(500);
                got = string.Join("; ", Events().Where(e => e.N > before).Select(e => e.Text));
                return got.Length == 0;
            case "says":
            {
                var found = Wait.For(() => shop.Said.Contains(what) ? "" : null, wait);
                got = shop.Said.Count > 0 ? string.Join("; ", shop.Said) : $"nothing, while {shop.Heard} focus changes were heard";
                return found is not null;
            }
            default:
                throw new ArgumentException($"no step {verb}");
        }
    }

    // Two cases can hold controls of one name, so an element in a case must be in this one; a menu's or a panel's own is in none.
    private static bool Mine(AutomationElement e, string scope) => Shop.Describe(e).Case is not { } at || at.StartsWith(scope, StringComparison.Ordinal) || at.StartsWith(scope.Replace("extra.", "case."), StringComparison.Ordinal) || at is "start" or "end" || at.StartsWith("open.", StringComparison.Ordinal);
}

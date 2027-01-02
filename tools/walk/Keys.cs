// Runs keys.json: what each spec's accessibility.keyboard says, done with those keys at the real window. Each scenario names the case it is done on
// and the words of the spec it shows, then its steps. tools/claims.mts judges the record this writes.
//   focus X      start here (through UI Automation)          keys K K     press these keys, one after another
//   type T       type this text                              click X      press the mouse on X, or on "outside", the page's empty edge
//   reveal       bring this case into the page's viewport
//   rightclick X press the right button on X
//   swipe X by F take a finger across X by F of its width, toward the start when F is below 0, stop, and lift it; "flick X by F" lifts it as it moves
//   rush X by F  a swipe, then a tap on the action at the edge it uncovered, while the row is still moving
//   lose X by F  a swipe that Windows cancels before the finger lifts
//   tap X at F   put a finger on X, F of its width from its start edge, and lift it; "hold X at F" lifts it after a second and a half
//   pan X        take a finger that starts on X up or down, and the page scrolls
//   at X         keyboard focus is on X                      state X = S  X reports S, such as "toggle On" or "selected"
//   rememberbounds K X   remember X's screen bounds as K     samebounds K P   X has not moved by more than P pixels
//   movedbounds K P      X has moved by more than P pixels
//   sameplace K P        X has not moved by more than P pixels in the pane it scrolls in, though the page around that may have scrolled
//   shown X      X is there                                  gone X       X is not
//   left X       X is not in this case, though the page may have one like it
//   hears E      the control raised E since the last keys    quiet        it raised nothing
//   once E       it raised E, once, and nothing else
//   says W       a screen reader was told W since the last keys
//   tells W      a live region changed once since the last keys, and its words were W; "tells nothing" when none did
// X is Role|Name, Role|Start of a name*, *|Name for any role, or #automationId. {case} is the scenario's component.case.
using System.Text.Json;
using System.Windows.Automation;

namespace OuroShop.Walk;

internal sealed class Keys(string app)
{
    private Shop shop = Open(app);
    private int before;
    private readonly Dictionary<string, (string Target, System.Windows.Rect At)> bounds = [];
    private readonly Dictionary<string, System.Windows.Point> places = [];
    private System.Windows.Rect row = System.Windows.Rect.Empty;

    private static Shop Open(string app)
    {
        var shop = new Shop(app, "--theme light");
        shop.Listen();
        return shop;
    }

    public object Run(IEnumerable<JsonElement> scenarios)
    {
        var done = new List<object>();
        foreach (var s in scenarios)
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
                row = System.Windows.Rect.Empty;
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

    /// <summary>How far the remembered element's bounds have moved, or why they can't be read.</summary>
    private (double Moved, string Got) Moved(string key, string scope)
    {
        var (target, was) = bounds[key];
        if (shop.Find(target, scope) is not { } element) return (double.NaN, $"{target} is not there");
        var now = element.Current.BoundingRectangle;
        if (!Usable(element)) return (double.NaN, $"{target} is there but not in view: {now}");
        var moved = new[] { now.X - was.X, now.Y - was.Y, now.Width - was.Width, now.Height - was.Height }.Max(d => Math.Abs(d));
        return (moved, $"{moved:0.##} px, from {was} to {now}");
    }

    private (double Moved, string Got) MovedInPane(string key, string scope)
    {
        var (onScreen, got) = Moved(key, scope);
        if (double.IsNaN(onScreen) || shop.Find(bounds[key].Item1, scope) is not { } element) return (double.NaN, got);
        var (was, now) = (places[key], Place(element));
        var moved = Math.Max(Math.Abs(now.X - was.X), Math.Abs(now.Y - was.Y));
        return (moved, $"{moved:0.##} px in its pane, from {was} to {now}; on the screen {got}");
    }

    /// <summary>Where an element is from the top left of the nearest pane around it.</summary>
    private static System.Windows.Point Place(AutomationElement element)
    {
        var at = element.Current.BoundingRectangle;
        var pane = TreeWalker.RawViewWalker.GetParent(element);
        while (pane is not null && pane.Current.ControlType != ControlType.Pane) pane = TreeWalker.RawViewWalker.GetParent(pane);
        var from = pane?.Current.BoundingRectangle ?? new System.Windows.Rect(0, 0, 0, 0);
        return new System.Windows.Point(at.X - from.X, at.Y - from.Y);
    }

    private static bool Usable(AutomationElement element)
    {
        var at = element.Current.BoundingRectangle;
        return !element.Current.IsOffscreen && !at.IsEmpty && at.Width > 0 && at.Height > 0;
    }

    /// <summary>Where X is on the screen, scrolled there first: UI Automation gives an element out of view an empty rectangle, and focusing it doesn't scroll.</summary>
    private System.Windows.Rect InView(string what, string scope)
    {
        var on = Wait.For(() => shop.Find(what, scope), 3000) ?? throw new InvalidOperationException($"no {what}");
        var page = TreeWalker.RawViewWalker.GetParent(on);
        while (page is not null && !(page.TryGetCurrentPattern(ScrollPattern.Pattern, out var p) && ((ScrollPattern)p).Current.VerticallyScrollable)) page = TreeWalker.RawViewWalker.GetParent(page);
        if (page is not null)
        {
            var scroll = (ScrollPattern)page.GetCurrentPattern(ScrollPattern.Pattern);
            var view = page.Current.BoundingRectangle;
            bool Clear(System.Windows.Rect r) => !r.IsEmpty && r.Top > view.Top + view.Height / 4 && r.Bottom < view.Bottom - view.Height / 8;
            var focused = Shop.Focused();
            var step = Math.Max(scroll.Current.VerticalViewSize / 3, 0.05);
            for (var at = 0.0; at <= 100 && !Clear(on.Current.BoundingRectangle); at += step)
            {
                scroll.SetScrollPercent(ScrollPattern.NoScroll, at);
                Thread.Sleep(60);
            }
            Thread.Sleep(400);
            // Scrolling through UI Automation moves focus to the page's first control, which no finger does.
            if (focused is not null && Shop.Focused() is { } now && !Automation.Compare(now, focused)) Shop.Focus(focused);
        }
        var r = on.Current.BoundingRectangle;
        return r.IsEmpty ? throw new InvalidOperationException($"{what} isn't in view") : r;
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
            case "paste":
                Mark();
                Exception? clipboardError = null;
                var clipboard = new Thread(() =>
                {
                    try { System.Windows.Clipboard.SetText(what); }
                    catch (Exception error) { clipboardError = error; }
                });
                clipboard.SetApartmentState(ApartmentState.STA);
                clipboard.Start();
                clipboard.Join();
                if (clipboardError is not null) throw new InvalidOperationException("Could not put the code on the clipboard.", clipboardError);
                Hands.Press("Ctrl+V");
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
            case "rememberbounds":
            {
                var cut = what.IndexOf(' ');
                var target = what[(cut + 1)..];
                var element = Wait.For(() => shop.Find(target, scope) is { } found && Usable(found) ? found : null, wait)
                    ?? throw new InvalidOperationException($"no {target} in view");
                bounds[what[..cut]] = (target, element.Current.BoundingRectangle);
                places[what[..cut]] = Place(element);
                got = $"{element.Current.BoundingRectangle}";
                return true;
            }
            case "samebounds":
            case "movedbounds":
            case "sameplace":
            {
                var cut = what.LastIndexOf(' ');
                var pixels = double.Parse(what[(cut + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                var last = "";
                var held = 0;
                // A place that is only passed through is not kept, so it has to hold for a few looks.
                var ok = Wait.For(() =>
                {
                    (var moved, last) = verb == "sameplace" ? MovedInPane(what[..cut], scope) : Moved(what[..cut], scope);
                    held = (verb == "movedbounds" ? moved > pixels : moved <= pixels) ? held + 1 : 0;
                    return held >= 5 ? last : null;
                }, wait);
                got = last;
                return ok is not null;
            }
            case "rightclick":
            {
                Mark();
                var r = InView(what, scope);
                Hands.Click((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2), right: true);
                Thread.Sleep(600);
                return true;
            }
            case "swipe" or "flick" or "rush" or "lose" or "tap" or "hold":
            {
                Mark();
                var cut = what.LastIndexOf(verb is "tap" or "hold" ? " at " : " by ", StringComparison.Ordinal);
                var by = double.Parse(what[(cut + 4)..], System.Globalization.CultureInfo.InvariantCulture);
                // An open row's parts have moved, so a tap goes by where the row was when it was last swiped. A hold finds it again: focus may have scrolled the page since.
                var r = verb is "tap" && !row.IsEmpty ? row : row = InView(what[..cut], scope);
                // A swipe is centred on X, so it starts and ends on it whichever way it goes.
                var (from, to) = verb is "tap" or "hold" ? (by, by) : (0.5 - by / 2, 0.5 + by / 2);
                var steps = verb switch { "swipe" or "rush" or "lose" => 40, "flick" => 8, _ => 0 };
                var path = Enumerable.Range(0, steps + 1).Select(i => ((int)(r.X + r.Width * (from + (to - from) * i / Math.Max(steps, 1))), (int)(r.Y + r.Height / 2))).ToList();
                Hands.Touch(path, verb switch { "swipe" or "rush" or "lose" => 300, "flick" => 0, "hold" => 1500, _ => 60 }, taken: verb == "lose");
                if (verb == "rush")
                {
                    Thread.Sleep(40);
                    Hands.Touch([((int)(r.X + r.Width * (by < 0 ? 0.94 : 0.06)), path[0].Item2)], 20);
                }
                got = $"{r.Width:0} px wide, {path[0].Item1},{path[0].Item2} to {path[^1].Item1},{path[^1].Item2}";
                Thread.Sleep(600);
                return true;
            }
            case "pan":
            {
                Mark();
                var r = InView(what, scope);
                var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
                // Toward the middle of the page, so there is always somewhere to scroll to.
                var window = shop.Window.Current.BoundingRectangle;
                var way = y > window.Y + window.Height / 2 ? -1 : 1;
                Hands.Touch(Enumerable.Range(0, 31).Select(i => (x, y + way * i * 4)).ToList(), 300);
                Thread.Sleep(600);
                var now = shop.Find(what, scope)!.Current.BoundingRectangle;
                got = now.IsEmpty ? "out of view" : $"{now.Y - r.Y:0} px";
                row = now;
                return now.IsEmpty || Math.Abs(now.Y - r.Y) > 40;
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
            case "left":
                got = Wait.For(() => shop.Without(what, scope) ? "left" : null, wait) ?? "still in it";
                return got == "left";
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
            case "once":
                Wait.For(() => Events().Any(e => e.N > before) ? "" : null, wait);
                Thread.Sleep(500);
                got = string.Join("; ", Events().Where(e => e.N > before).Select(e => e.Text));
                return got == $"{at}: {what}";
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
            case "tells":
            {
                if (what != "nothing") Wait.For(() => shop.Told.Count > 0 ? "" : null, wait);
                Thread.Sleep(500);
                got = shop.Told.Count > 0 ? string.Join("; ", shop.Told) : "nothing";
                return got == what;
            }
            default:
                throw new ArgumentException($"no step {verb}");
        }
    }

    // Two cases can hold controls of one name, so an element in a case must be in this one; a menu's or a panel's own is in none.
    private static bool Mine(AutomationElement e, string scope) => Shop.Describe(e).Case is not { } at || at.StartsWith(scope, StringComparison.Ordinal) || at.StartsWith(scope.Replace("extra.", "case."), StringComparison.Ordinal) || at is "start" or "end" || at.StartsWith("open.", StringComparison.Ordinal);
}

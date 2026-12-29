// Runs keys.json: what each spec's accessibility.keyboard says, done with those keys at the real window. Each scenario names the case it is done on
// and the words of the spec it shows, then its steps. tools/claims.mts judges the record this writes.
//   focus X      start here (through UI Automation)          keys K K     press these keys, one after another
//   type T       type this text                              click X      press the mouse on X, or on "outside", the page's empty edge
//   reveal       bring this case into the page's viewport
//   at X         keyboard focus is on X                      state X = S  X reports S, such as "toggle On" or "selected"
//   rememberbounds K X   remember X's screen bounds as K     samebounds K P   X has not moved by more than P pixels
//   movedbounds K P      X has moved by more than P pixels
//   shown X      X is there                                  gone X       X is not
//   hears E      the control raised E since the last keys    quiet        it raised nothing
//   says W       a screen reader was told W since the last keys
// X is Role|Name, Role|Start of a name*, *|Name for any role, or #automationId. {case} is the scenario's component.case.
using System.Text.Json;
using System.Windows.Automation;

namespace OuroShop.Walk;

internal sealed class Keys(string app)
{
    private Shop shop = Open(app);
    private int before;
    private readonly Dictionary<string, (string Target, System.Windows.Rect At)> bounds = [];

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

    private static bool Usable(AutomationElement element)
    {
        var at = element.Current.BoundingRectangle;
        return !element.Current.IsOffscreen && !at.IsEmpty && at.Width > 0 && at.Height > 0;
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
            case "rememberbounds":
            {
                var cut = what.IndexOf(' ');
                var target = what[(cut + 1)..];
                var element = Wait.For(() => shop.Find(target, scope) is { } found && Usable(found) ? found : null, wait)
                    ?? throw new InvalidOperationException($"no {target} in view");
                bounds[what[..cut]] = (target, element.Current.BoundingRectangle);
                got = $"{element.Current.BoundingRectangle}";
                return true;
            }
            case "samebounds":
            case "movedbounds":
            {
                var cut = what.LastIndexOf(' ');
                var pixels = double.Parse(what[(cut + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                var last = "";
                var held = 0;
                // A place that is only passed through is not kept, so it has to hold for a few looks.
                var ok = Wait.For(() =>
                {
                    (var moved, last) = Moved(what[..cut], scope);
                    held = (verb == "samebounds" ? moved <= pixels : moved > pixels) ? held + 1 : 0;
                    return held >= 5 ? last : null;
                }, wait);
                got = last;
                return ok is not null;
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

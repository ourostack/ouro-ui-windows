// The rules the list components share, as plain values so they are tested off Windows too (core's list specs, vendor/core/components/item-group.spec.json,
// swipe-actions.spec.json, reorderable.spec.json and conversation-list.spec.json). The controls turn the answers into names, lines and focus.
namespace Ouro.UI.Windows;

/// <summary>How an item group draws its rows.</summary>
public enum OuroItemGroupVariant
{
    /// <summary>A line between rows, the default.</summary>
    Divided,
    /// <summary>No lines.</summary>
    Plain,
    /// <summary>The whole list in one bordered box, with a line between rows.</summary>
    Outline,
}

/// <summary>A move a person can make to a reorderable row.</summary>
public enum OuroMove
{
    /// <summary>One place toward the start.</summary>
    Up,
    /// <summary>One place toward the end.</summary>
    Down,
    /// <summary>To the start.</summary>
    Top,
    /// <summary>To the end.</summary>
    Bottom,
}

/// <summary>What a list says and draws, as plain numbers and words.</summary>
public static class OuroListRules
{
    /// <summary>A row's spoken name: its words, and for an ordered list its place, such as "Lemon orzo, 2 of 3". Places count from 1.</summary>
    public static string RowName(string words, int index, int count, bool ordered) => ordered ? $"{words}, {index + 1} of {count}" : words;

    /// <summary>Whether a line is drawn above the row at <paramref name="index"/>: between rows in the divided and outline variants, never above the first.</summary>
    public static bool LineAbove(OuroItemGroupVariant variant, int index) => index > 0 && variant != OuroItemGroupVariant.Plain;

    /// <summary>Whether a line is drawn above an unfilled row, leaving filled rows edge to edge.</summary>
    public static bool LineAbove(OuroItemGroupVariant variant, int index, bool filled, bool aboveFilled) =>
        LineAbove(variant, index) && !filled && !aboveFilled;

    /// <summary>
    /// The row that takes focus after the focused one at <paramref name="removed"/> leaves a list that now has <paramref name="count"/> rows: the row that took its
    /// place, or the one before it when it was last, or -1 when none is left.
    /// </summary>
    public static int FocusAfterRemoval(int removed, int count) => count <= 0 ? -1 : Math.Min(Math.Max(removed, 0), count - 1);

    /// <summary>The actions a list of labels names, such as "Delete, Archive": each label trimmed, in order, with empty ones left out.</summary>
    public static IReadOnlyList<string> Actions(string? labels) =>
        (labels ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether a side has an action for a long swipe to run, as every side with actions does. <see cref="OuroSwipeRules.Commits"/> also takes how far the row went.</summary>
    public static bool SwipeCommits(int actions) => actions > 0;

    /// <summary>The name of a row's actions button: the name the app gave it, else "Actions for {label}".</summary>
    public static string ActionsButtonName(string label, string? actionsLabel) => string.IsNullOrEmpty(actionsLabel) ? $"Actions for {label}" : actionsLabel;

    /// <summary>Where the row at <paramref name="from"/> in a list of <paramref name="count"/> rows lands after <paramref name="move"/>; a move off either end stays where it is.</summary>
    public static int MoveTarget(int from, int count, OuroMove move) => count <= 0 ? from : move switch
    {
        OuroMove.Up => Math.Max(from - 1, 0),
        OuroMove.Down => Math.Min(from + 1, count - 1),
        OuroMove.Top => 0,
        _ => count - 1,
    };

    /// <summary>Whether the order is locked: <paramref name="disabled"/>, or any reason given, which alone locks it.</summary>
    public static bool Locked(bool disabled, string? reason) => disabled || !string.IsNullOrEmpty(reason);

    /// <summary>A row's handle name, "Reorder Intro", with the reason the order is locked after it when there is one.</summary>
    public static string HandleName(string row, string? reason) => string.IsNullOrEmpty(reason) ? $"Reorder {row}" : $"Reorder {row}, {reason}";

    /// <summary>A row's place as it is announced, "Position 2 of 5". Places count from 1.</summary>
    public static string Position(int index, int count) => $"Position {index + 1} of {count}";

    /// <summary>A conversation row's name: its title, then the unread label when it has new messages, then its time and preview, then "current" for the open one.</summary>
    public static string ConversationName(string title, bool unread, string? unreadLabel, string? time, string? preview, bool current)
    {
        var parts = new List<string> { title };
        if (unread) parts.Add(string.IsNullOrEmpty(unreadLabel) ? "Unread" : unreadLabel);
        if (!string.IsNullOrEmpty(time)) parts.Add(time);
        if (!string.IsNullOrEmpty(preview)) parts.Add(preview);
        if (current) parts.Add("current");
        return string.Join(", ", parts);
    }

    /// <summary>The name of a conversation's more button: the label (default "More options for"), then the row's title.</summary>
    public static string MoreName(string title, string? moreLabel) => $"{(string.IsNullOrEmpty(moreLabel) ? "More options for" : moreLabel)} {title}";

    /// <summary>What a list with no conversations shows: the app's words, else "Nothing here yet".</summary>
    public static string EmptyText(string? empty) => string.IsNullOrEmpty(empty) ? "Nothing here yet" : empty;
}

/// <summary>What a swipe does when the finger lifts.</summary>
public enum OuroSwipeRelease
{
    /// <summary>The row goes back to rest.</summary>
    Close,
    /// <summary>The side the row was moved to stays open, its actions there to press.</summary>
    Open,
    /// <summary>The side's first action runs, and the row goes back to rest.</summary>
    Run,
}

/// <summary>
/// The swipe on a row, as web's SwipeActions and its spring.ts have it. A row's place is how far it is from rest, in effective pixels, above 0 toward the end; a speed
/// is in effective pixels a millisecond, the same way round.
/// </summary>
public static class OuroSwipeRules
{
    /// <summary>Core's metric: how much of the row's width a swipe passes for its release to run the side's first action.</summary>
    public const double CommitFraction = 0.6;

    /// <summary>Core's metric: the least width of a revealed action.</summary>
    public const double ActionWidth = 80;

    /// <summary>The slowest release that is a flick, whose direction decides however short the swipe was.</summary>
    public const double Flick = 0.11;

    /// <summary>How much further a row that is already open has to go for a release to run the first action, so a touch that barely moves it runs nothing.</summary>
    public const double Further = 40;

    /// <summary>How much of a row stays in view when its actions are wider than it, for a finger to press or drag it back.</summary>
    public const double Kept = 44;

    private const double Resistance = 0.55, Response = 0.3, RestDistance = 0.5, RestSpeed = 0.01;

    /// <summary>Whether a release at this speed is a flick.</summary>
    public static bool IsFlick(double speed) => Math.Abs(speed) >= Flick;

    /// <summary>How far a row opens on a side whose actions want <paramref name="wanted"/>: all of it, or less where that would push the row out of view.</summary>
    public static double Opening(double wanted, double width) => Math.Min(wanted, Math.Max(width - Kept, 0));

    /// <summary>
    /// Whether a release here would run the first action of a side that has <paramref name="actions"/> actions: past 60% of the row, and further than
    /// <paramref name="taken"/>, where the finger took the row, when that was already on this side.
    /// </summary>
    public static bool Commits(double place, double width, int actions, double taken = 0) =>
        actions > 0 && width > 0 && Math.Abs(place) >= Math.Max(width * CommitFraction, taken * Math.Sign(place) > 0 ? Math.Abs(taken) + Further : 0);

    /// <summary>Where the row is when the finger has taken it to <paramref name="wanted"/>: under the finger, resisting past its own width, and all the way on a side with no actions.</summary>
    public static double Follow(double wanted, double width, bool actions) =>
        !actions ? Resist(wanted, width) : Math.Abs(wanted) <= width ? wanted : Math.Sign(wanted) * (width + Resist(Math.Abs(wanted) - width, width));

    private static double Resist(double over, double width) => width <= 0 ? 0 : over * width * Resistance / (width + Resistance * Math.Abs(over));

    /// <summary>
    /// What a release does. Past 60% of the row it runs the first action, unless the finger was flicking the row back. Short of that, a flick goes the way it was
    /// moving and a slow release opens past half of the actions' width. <paramref name="taken"/> is where the finger took the row.
    /// </summary>
    public static OuroSwipeRelease Release(double place, double speed, double width, double strip, int actions, double taken = 0)
    {
        if (actions == 0 || place == 0) return OuroSwipeRelease.Close;
        var flick = IsFlick(speed);
        var opening = Math.Sign(speed) == Math.Sign(place);
        if (Commits(place, width, actions, taken) && (opening || !flick)) return OuroSwipeRelease.Run;
        return (flick ? opening : Math.Abs(place) > strip / 2) ? OuroSwipeRelease.Open : OuroSwipeRelease.Close;
    }

    /// <summary>
    /// Where a row let go at <paramref name="from"/> at <paramref name="speed"/> is on its spring to <paramref name="to"/> after <paramref name="elapsed"/> ms, and how
    /// fast it is moving. It is the exact solution, so it does not depend on the frame rate. After a flick it bounces a little.
    /// </summary>
    public static (double Place, double Speed) Spring(double from, double to, double speed, double elapsed, bool flick)
    {
        var t = elapsed / 1000;
        var v = speed * 1000;
        var omega = 2 * Math.PI / Response;
        var offset = from - to;
        if (!flick)
        {
            var rate = v + omega * offset;
            var fade = Math.Exp(-omega * t);
            return (to + (offset + rate * t) * fade, (rate - omega * (offset + rate * t)) * fade / 1000);
        }
        const double damping = 0.8;
        var damped = omega * Math.Sqrt(1 - damping * damping);
        var sine = (v + damping * omega * offset) / damped;
        var decay = Math.Exp(-damping * omega * t);
        var (sin, cos) = Math.SinCos(damped * t);
        return (to + decay * (offset * cos + sine * sin), decay * ((sine * damped - damping * omega * offset) * cos - (offset * damped + damping * omega * sine) * sin) / 1000);
    }

    /// <summary>Whether a spring this near its end and this slow has come to rest.</summary>
    public static bool AtRest(double place, double to, double speed) => Math.Abs(place - to) < RestDistance && Math.Abs(speed) < RestSpeed;
}

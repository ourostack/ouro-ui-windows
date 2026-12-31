namespace OuroShop.Walk;

/// <summary>Whether a finger's moves kept the pace a case asks for.</summary>
public static class Pace
{
    /// <summary>
    /// What was late in a drag of equal moves over <paramref name="asked"/> ms that lifts straight after the last, or null when nothing was. <paramref name="sent"/> is when
    /// each move went out and then the lift, in ms from when the finger landed.
    /// </summary>
    /// <remarks>
    /// A late move is caught up by the next ones, so the total alone can't show a pause, and a pause before the lift takes away the drag's speed. Half as long again in all and
    /// three moves' time in one wait are room for a busy machine; chosen by the kit on 2026-12-31 to be well short of a slow or a halting drag, not measured.
    /// </remarks>
    public static string? Late(IReadOnlyList<long> sent, int asked)
    {
        if (sent[^1] > asked * 1.5) return $"it took {sent[^1]} ms and the case's takes {asked}";
        for (var i = 0; i < sent.Count; i++)
        {
            var wait = sent[i] - (i == 0 ? 0 : sent[i - 1]);
            if (wait > 3 * asked / (sent.Count - 1)) return $"it waited {wait} ms before {(i == sent.Count - 1 ? "it lifted" : $"move {i + 1}")}";
        }
        return null;
    }
}

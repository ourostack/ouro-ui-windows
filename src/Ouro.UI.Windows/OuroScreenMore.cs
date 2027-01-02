// When a page asks for more by itself, and what it still has to bring into view (core's page.spec.json: more, show and shown).
// Plain .NET, so it is tested off Windows (tests/Ouro.Tests/ScreenMoreTests.cs). OuroPage draws it.
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>Whether a page has more to ask for, and whether it may ask by itself now.</summary>
internal sealed class OuroScreenMore
{
    private string more = "none";
    private string? last;
    // The last row the page asked for by itself. An empty page has none, so it isn't the same as not having asked.
    private (bool Yes, string? Row) asked;
    // An ask was refused, so the page waits for a tree newer than the ask. One may come before the refusal does.
    private bool refused, newer;

    /// <summary>Whether the button shows.</summary>
    public bool Offers => more is "near" or "press" or "loading";

    /// <summary>More is on its way: asked for and not answered yet, or the host is still getting it.</summary>
    public bool Busy => Offers && (Sending || more == "loading");

    /// <summary>An ask is waiting for its answer.</summary>
    public bool Sending { get; private set; }

    /// <summary>The page may ask by itself once a person is near its end.</summary>
    public bool MayAsk => more == "near" && !Sending && !refused && asked != (true, last);

    /// <summary>The id of the last row, or null for a page that holds nothing.</summary>
    public string? Last => last;

    /// <summary>A newer tree says whether there is more, and what the last row is.</summary>
    public void Set(string says, string? row)
    {
        (more, last, refused, newer) = (says, row, false, true);
        if (!Offers || says == "press") asked = default;
    }

    /// <summary>Begins an ask, and returns false when it can't. <paramref name="itself"/> says nobody pressed the button.</summary>
    public bool Start(bool itself)
    {
        if (itself ? !MayAsk : !Offers || Busy) return false;
        if (itself) asked = (true, last);
        newer = false;
        return Sending = true;
    }

    /// <summary>The host has answered it, or it didn't count.</summary>
    public void End(bool counted, bool itself)
    {
        Sending = false;
        if (counted) return;
        refused = !newer;
        if (itself) asked = default;
    }

    /// <summary>
    /// The id of the last row: the last thing the page holds, and while that is a Stack or a centred group with something in it, the last thing in
    /// that. The footer and what covers the page are never it. Null for a page that holds nothing.
    /// </summary>
    public static string? LastRow(JsonObject page, OuroScreenCatalog catalog)
    {
        var footer = Footer(page);
        JsonObject? LastIn(JsonObject node) => node["children"]!.AsArray().OfType<JsonObject>()
            .LastOrDefault(c => !Covers(c, catalog) && !(ReferenceEquals(node, page) && footer.Contains(Id(c))));
        var row = LastIn(page);
        while (row?["component"]!.GetValue<string>() is "Stack" or "Screen.Centered" && LastIn(row) is { } inner) row = inner;
        return row is null ? null : Id(row);
    }

    /// <summary>Everything the page holds without its footer, the last row first and then from the end up. Empty for a page that holds nothing.</summary>
    public static string[] FromTheEnd(JsonObject page, OuroScreenCatalog catalog)
    {
        static IEnumerable<string> Up(IEnumerable<JsonObject> nodes) => nodes.Reverse().SelectMany(n => Up(n["children"]!.AsArray().OfType<JsonObject>()).Append(Id(n)));
        var footer = Footer(page);
        return LastRow(page, catalog) is { } last ? [last, .. Up(page["children"]!.AsArray().OfType<JsonObject>().Where(c => !footer.Contains(Id(c))))] : [];
    }

    /// <summary>The last row is a Stack or a centred group with nothing in it.</summary>
    public static bool EndsOpen(JsonObject page, OuroScreenCatalog catalog)
    {
        var last = LastRow(page, catalog);
        return last is not null && Opens(page);

        bool Opens(JsonObject node) => Id(node) == last
            ? node["component"]!.GetValue<string>() is "Stack" or "Screen.Centered"
            : node["children"]!.AsArray().OfType<JsonObject>().Any(Opens);
    }

    private static HashSet<string> Footer(JsonObject page) => (page["props"]!["footer"] as JsonArray ?? []).Select(f => f!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);

    private static string Id(JsonObject node) => node["id"]!.GetValue<string>();

    /// <summary>Whether something in the tree covers its pages, such as a sheet.</summary>
    public static bool IsCovered(JsonObject tree, OuroScreenCatalog catalog) =>
        Covers(tree, catalog) || tree["children"]!.AsArray().OfType<JsonObject>().Any(c => IsCovered(c, catalog));

    private static bool Covers(JsonObject node, OuroScreenCatalog catalog) =>
        catalog.Components.GetValueOrDefault(node["component"]!.GetValue<string>())?.Covers == true;
}

/// <summary>What a page has to bring into view and point out, and whether it has said it is done.</summary>
internal sealed class OuroScreenShow
{
    private bool done, refused, newer;

    /// <summary>The id the newest tree's show names; empty for none.</summary>
    public string Id { get; private set; } = "";

    /// <summary>Which ask this is: the same id left out and given again is another.</summary>
    public int Ask { get; private set; }

    /// <summary>It isn't in view and marked yet.</summary>
    public bool Waits => Id.Length > 0 && !done;

    /// <summary>The host didn't take that it is done, and a newer tree still asks: say it again, and do nothing else.</summary>
    public bool SayAgain { get; private set; }

    /// <summary>A newer tree's show.</summary>
    public void Set(string id)
    {
        if (id != Id)
        {
            (Id, done, refused, SayAgain) = (id, false, false, false);
            Ask++;
        }
        else if (refused) (refused, SayAgain) = (false, true);
        newer = true;
    }

    /// <summary>It is done, so the page says so. Returns which ask that was.</summary>
    public int Say()
    {
        (done, SayAgain, newer) = (true, false, false);
        return Ask;
    }

    /// <summary>Whether what the page said counted.</summary>
    public void Said(int ask, bool counted)
    {
        if (ask == Ask && !counted) (refused, SayAgain) = (!newer, newer);
    }
}

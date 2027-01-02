// Which pages OuroScreen draws while one fades in over another: core's screenPages, in C#. Plain .NET, so it is tested off
// Windows against core's fades cases (tests/Ouro.Tests/ScreenFadeTests.cs).
using System.Text.Json.Nodes;

namespace Ouro.UI.Windows;

/// <summary>The roots that are drawn, by id.</summary>
/// <param name="Pages">
/// From the back to the front. During a fade <see cref="Current"/> goes to full and each one in front of it goes to clear, both
/// from where they are now, and each one behind it stays as it is. The one at the back is always full.
/// </param>
/// <param name="Current">The only one a person can use, and the only one a screen reader or the keyboard finds.</param>
internal sealed record OuroScreenPages(IReadOnlyList<string> Pages, string Current)
{
    /// <summary>
    /// The pages to draw once <paramref name="root"/> is the newest tree. <paramref name="showing"/> is what was drawn until
    /// now, null for an app's first tree. Once every page has got to where it was going, only the current one is drawn.
    /// </summary>
    public static OuroScreenPages Next(OuroScreenPages? showing, JsonObject root, bool reducedMotion)
    {
        var current = root["id"]!.GetValue<string>();
        var alone = new OuroScreenPages(new[] { current }, current);
        if (showing is null || reducedMotion) return alone;
        if (current == showing.Current) return showing;
        if (!FadesIn(root)) return alone;
        return new(showing.Pages.Contains(current) ? showing.Pages : showing.Pages.Append(current).ToArray(), current);
    }

    /// <summary>Whether focus goes to the root's title: a page that fades in says where the person is now, with reduced motion too.</summary>
    public static bool TakesFocus(OuroScreenPages? showing, JsonObject root) =>
        showing is not null && showing.Current != root["id"]!.GetValue<string>() && FadesIn(root);

    /// <summary>How far a fade is at <paramref name="t"/> of its time, by a cubic Bézier curve such as core's ease-out.</summary>
    public static double Ease(double t, double x1, double y1, double x2, double y2)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        static double At(double s, double a, double b) => 3 * (1 - s) * (1 - s) * s * a + 3 * (1 - s) * s * s * b + s * s * s;
        double low = 0, high = 1;
        for (var i = 0; i < 24; i++)
        {
            var mid = (low + high) / 2;
            if (At(mid, x1, x2) < t) low = mid;
            else high = mid;
        }
        return At((low + high) / 2, y1, y2);
    }

    private static bool FadesIn(JsonObject root) => root["props"]?["fadesIn"] is JsonValue v && v.TryGetValue<bool>(out var fades) && fades;
}

// How a tone and a variant become colours, as plain ARGB numbers so the rules are tested off Windows too (the tests
// run them over every theme core ships). The controls turn the answer into brushes; nothing else picks colours.
//
// The rule that keeps text readable: a label takes the tone's own colour only where that reads at 4.5:1 or better on
// what is behind it, and otherwise the theme's foreground. So no theme, tone or variant can draw unreadable words.
namespace Ouro.UI.Windows;

/// <summary>A colour role from the theme (core's tone property).</summary>
public enum OuroTone
{
    /// <summary>colors.primary.</summary>
    Primary,
    /// <summary>colors.secondary.</summary>
    Secondary,
    /// <summary>colors.destructive.</summary>
    Destructive,
    /// <summary>colors.success.</summary>
    Success,
    /// <summary>colors.warning.</summary>
    Warning,
}

/// <summary>Visual weight (core's variant property). Badges take Solid, Soft and Outline.</summary>
public enum OuroVariant
{
    /// <summary>Filled with the tone.</summary>
    Solid,
    /// <summary>Tinted with the tone.</summary>
    Soft,
    /// <summary>The tone's edge, no fill.</summary>
    Outline,
    /// <summary>Words only.</summary>
    Plain,
}

/// <summary>A tone's colours in one mode, and the surface they sit on, as 0xAARRGGBB.</summary>
public readonly record struct OuroToneSource(uint Tone, uint ToneForeground, uint Background, uint Foreground);

/// <summary>What a control draws: its fill (0 for none), its words, and its edge (0 for none); and the hover and pressed fills.</summary>
public readonly record struct OuroPaintResult(uint Fill, uint Label, uint Edge, uint Hover, uint Pressed)
{
    /// <summary>What the words sit on: the fill, or the surface when there is none.</summary>
    public uint Behind(uint background) => Fill == 0 ? background : Fill;
}

/// <summary>The fill a row uses, its readable words, and its hover and pressed shades.</summary>
public readonly record struct OuroFillColors(uint Fill, uint Words, uint Hover, uint Pressed);

/// <summary>
/// A theme's colours for what sits on a surface, as 0xAARRGGBB: what it sits on (the page, or a card), a field's own fill,
/// and the roles fields, checkboxes, lines and lists draw with. Translucent roles (a border at 18%) are laid over the
/// surface first.
/// </summary>
public readonly record struct OuroSurfaceSource(uint Behind, uint Field, uint Foreground, uint MutedForeground, uint Border, uint Input, uint Ring, uint Primary, uint PrimaryForeground, uint Destructive);

/// <summary>
/// What a field, a checkbox, a line or a list draws: its words, muted words, a placeholder on the field's fill, a hairline,
/// a field's or a box's edge, the focus ring, an error, a checked box's fill and its tick.
/// </summary>
public readonly record struct OuroSurfacePaint(uint Behind, uint Field, uint Text, uint Muted, uint Placeholder, uint Line, uint Edge, uint Focus, uint Error, uint Checked, uint Tick);

/// <summary>The theme roles an update surface draws with, as 0xAARRGGBB.</summary>
public readonly record struct OuroUpdateSource(uint Card, uint CardForeground, uint Foreground, uint Warning, uint Success, uint Destructive);

/// <summary>What an update surface draws: what its words sit on, its line, description, banner dot, the edge a contrast theme needs to find it by (0 for none), its bar and track, its quiet words, and the hairline round a banner and above What's New.</summary>
public readonly record struct OuroUpdatePaint(uint Surface, uint Words, uint Description, uint Dot, uint Edge, uint Bar, uint Track, uint Quiet, uint Line);

/// <summary>The colour rules for a tone and a variant.</summary>
public static class OuroPaint
{
    /// <summary>WCAG's minimum for body text.</summary>
    public const double MinContrast = 4.5;

    /// <summary>WCAG's minimum for a control's edge and a graphic a person must see, such as a checkbox's box and tick.</summary>
    public const double GraphicContrast = 3.0;

    /// <summary>How much of the tone a soft fill takes, over the surface.</summary>
    public const double SoftTint = 0.16;

    /// <summary>How much a hover, then a press, moves a fill toward the words' colour: "a step stronger".</summary>
    public const double HoverStep = 0.08, PressedStep = 0.16;

    /// <summary>Whether a colour is one # followed by six hexadecimal digits.</summary>
    public static bool IsFillColor(string? value)
    {
        if (value is not { Length: 7 } || value[0] != '#') return false;
        for (var i = 1; i < value.Length; i++)
        {
            var digit = value[i];
            if (!((digit >= '0' && digit <= '9') || (digit >= 'a' && digit <= 'f') || (digit >= 'A' && digit <= 'F'))) return false;
        }
        return true;
    }

    /// <summary>The readable words and hover and pressed shades for an app-chosen row fill.</summary>
    public static OuroFillColors FillColors(string fill, bool moreContrast = false)
    {
        if (!IsFillColor(fill)) throw new ArgumentException($"{System.Text.Json.JsonSerializer.Serialize(fill)} isn't # and six hex digits, such as #4eac63.", nameof(fill));
        var given = new[] { Convert.ToInt32(fill.Substring(1, 2), 16), Convert.ToInt32(fill.Substring(3, 2), 16), Convert.ToInt32(fill.Substring(5, 2), 16) };
        static double Linear(int channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        static double Light(int[] rgb) => 0.2126 * Linear(rgb[0]) + 0.7152 * Linear(rgb[1]) + 0.0722 * Linear(rgb[2]);
        static int[] Toward(int[] rgb, int end, int percent) =>
            rgb.Select(channel => (int)Math.Floor((channel * (100 - percent) + end * percent + 50) / 100.0)).ToArray();
        static uint Argb(int[] rgb) => 0xFF000000u | (uint)rgb[0] << 16 | (uint)rgb[1] << 8 | (uint)rgb[2];

        var luminance = Light(given);
        var white = 1.05 / (luminance + 0.05) >= (luminance + 0.05) / 0.05;
        double Contrast(int[] rgb) => white ? 1.05 / (Light(rgb) + 0.05) : (Light(rgb) + 0.05) / 0.05;
        var wordsEnd = white ? 255 : 0;
        var farEnd = white ? 0 : 255;
        var least = moreContrast ? 7 : 4.5;
        var basis = given;
        for (var percent = 1; Contrast(basis) < least; percent++)
            basis = Toward(given, farEnd, percent);
        var end = Contrast(Toward(basis, wordsEnd, 16)) >= least ? wordsEnd : farEnd;
        return new OuroFillColors(
            Argb(basis),
            white ? 0xFFFFFFFFu : 0xFF000000u,
            Argb(Toward(basis, end, 8)),
            Argb(Toward(basis, end, 16)));
    }

    /// <summary>The colours of a control in an app-filled row; a surface swaps them. At rest a surface has no edge of its own; under a pointer the control draws one in its words' colour.</summary>
    public static OuroPaintResult InFill(OuroFillColors colors, OuroVariant variant, bool reversed = false)
    {
        var fill = reversed ? colors.Words : colors.Fill;
        var words = reversed ? colors.Fill : colors.Words;
        var surface = variant is OuroVariant.Solid or OuroVariant.Soft;
        var background = surface ? words : 0;
        var label = surface ? fill : words;
        var edge = surface ? background : variant == OuroVariant.Outline ? label : 0;
        return new OuroPaintResult(background, label, edge, background, background);
    }

    /// <summary>The background of the current layer in a filled row.</summary>
    public static uint FillBackground(OuroFillColors colors, bool reversed = false) => reversed ? colors.Words : colors.Fill;

    /// <summary>The row's words and background for a focus ring, with the words outside it.</summary>
    public static (uint Words, uint Background) FillFocus(OuroFillColors colors, bool reversed = false) =>
        (InFill(colors, OuroVariant.Plain, reversed).Label, FillBackground(colors, reversed));

    /// <summary>The words and roles for a control without its own surface in a filled row.</summary>
    public static OuroSurfacePaint SurfaceInFill(OuroFillColors colors, bool reversed = false)
    {
        var background = FillBackground(colors, reversed);
        var words = InFill(colors, OuroVariant.Plain, reversed).Label;
        return new OuroSurfacePaint(background, background, words, words, words, words, words, words, words, words, background);
    }

    /// <summary>The colours for a tone and a variant over a surface.</summary>
    public static OuroPaintResult Resolve(OuroToneSource s, OuroVariant variant)
    {
        uint fill, label, edge;
        switch (variant)
        {
            case OuroVariant.Solid:
                fill = s.Tone;
                label = s.ToneForeground;
                edge = s.Tone;
                break;
            case OuroVariant.Soft:
                fill = Mix(s.Background, s.Tone, SoftTint);
                label = Readable(s.Tone, fill, s.Foreground);
                edge = fill;
                break;
            case OuroVariant.Outline:
                fill = 0;
                label = Readable(s.Tone, s.Background, s.Foreground);
                edge = Readable(s.Tone, s.Background, s.Foreground, 3.0);
                break;
            default:
                fill = 0;
                label = Readable(s.Tone, s.Background, s.Foreground);
                edge = 0;
                break;
        }
        var under = fill == 0 ? s.Background : fill;
        return new OuroPaintResult(fill, label, edge, Mix(under, label, HoverStep), Mix(under, label, PressedStep));
    }

    /// <summary>
    /// The colours on a surface. Words take the theme's colours where they read at 4.5:1 and otherwise the foreground; an
    /// edge, the focus ring and a checked box take theirs where they reach 3:1, so a field and a box can always be found.
    /// </summary>
    public static OuroSurfacePaint Surface(OuroSurfaceSource s)
    {
        var muted = Readable(s.MutedForeground, s.Behind, s.Foreground);
        var check = Readable(s.Primary, s.Behind, s.Foreground, GraphicContrast);
        return new OuroSurfacePaint(
            Behind: s.Behind,
            Field: s.Field,
            Text: s.Foreground,
            Muted: muted,
            Placeholder: Readable(s.MutedForeground, s.Field, s.Foreground),
            Line: Over(s.Border, s.Behind),
            Edge: Readable(Over(s.Input, s.Behind), s.Behind, muted, GraphicContrast),
            Focus: Readable(s.Ring, s.Behind, s.Foreground, GraphicContrast),
            Error: Readable(s.Destructive, s.Behind, s.Foreground),
            Checked: check,
            Tick: Readable(s.PrimaryForeground, check, s.Behind, GraphicContrast));
    }

    /// <summary>A colour laid over an opaque one: its alpha blended away.</summary>
    public static uint Over(uint top, uint under) => Mix(under, top, (top >> 24) / 255.0);

    /// <summary>The tone's colour when it reads at <paramref name="min"/>:1 on the background, else the foreground.</summary>
    public static uint Readable(uint tone, uint background, uint foreground, double min = MinContrast) =>
        Contrast(tone, background) >= min ? tone : foreground;

    /// <summary><paramref name="t"/> of the way from <paramref name="a"/> to <paramref name="b"/>, opaque.</summary>
    public static uint Mix(uint a, uint b, double t)
    {
        static uint Channel(uint x, uint y, int shift, double t) => (uint)Math.Round(((x >> shift) & 0xFF) * (1 - t) + ((y >> shift) & 0xFF) * t) << shift;
        return 0xFF000000 | Channel(a, b, 16, t) | Channel(a, b, 8, t) | Channel(a, b, 0, t);
    }

    /// <summary>How much of a banner's state colour its line and dot take, and how much washes its card.</summary>
    public const double BannerTone = 0.80, BannerWash = 0.08;

    /// <summary>
    /// An update surface's colours. A banner sits on the card, washed with the state's colour when there is something to
    /// act on; its line and dot take that colour mixed with the foreground where it reads, else the card's own text colour.
    /// Under a contrast theme everything is the system's.
    /// </summary>
    public static OuroUpdatePaint Update(OuroSurfacePaint page, OuroUpdateSource theme, OuroUpdateState state, bool banner, bool warning, bool systemColors)
    {
        if (systemColors)
            return new OuroUpdatePaint(page.Behind, page.Text, page.Text, page.Text, banner ? page.Text : 0, page.Checked, page.Behind, page.Text, page.Text);

        var surface = page.Behind;
        var words = page.Text;
        var dot = page.Text;
        var muted = page.Muted;
        var fallback = page.Text;
        if (banner)
        {
            var (tone, wash) = state switch
            {
                OuroUpdateState.UpdateAvailable or OuroUpdateState.ReadyToRelaunch => (theme.Warning, true),
                OuroUpdateState.Failed => (theme.Destructive, true),
                OuroUpdateState.Current or OuroUpdateState.Installed => (theme.Success, false),
                _ => (0u, false)
            };
            var card = Over(theme.Card, page.Behind);
            surface = wash ? Mix(card, tone, BannerWash) : card;
            fallback = theme.CardForeground;
            var mixed = tone == 0 ? fallback : Mix(theme.Foreground, tone, BannerTone);
            words = Readable(mixed, surface, fallback);
            dot = Readable(mixed, surface, fallback, GraphicContrast);
            muted = Readable(page.Muted, surface, fallback);
        }

        var description = warning ? Readable(theme.Warning, surface, fallback) : muted;
        var fill = Readable(Readable(page.Checked, surface, page.Text, GraphicContrast), page.Line, page.Text, GraphicContrast);
        return new OuroUpdatePaint(surface, words, description, dot, 0, fill, page.Line, muted, page.Line);
    }

    /// <summary>WCAG 2 contrast ratio between two opaque colours.</summary>
    public static double Contrast(uint a, uint b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>WCAG 2 relative luminance.</summary>
    public static double Luminance(uint argb)
    {
        static double Linear(uint c)
        {
            var v = c / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear((argb >> 16) & 0xFF) + 0.7152 * Linear((argb >> 8) & 0xFF) + 0.0722 * Linear(argb & 0xFF);
    }

    /// <summary>#AARRGGBB, as the controls report it to UI Automation.</summary>
    public static string Hex(uint argb) => $"#{argb:X8}";
}

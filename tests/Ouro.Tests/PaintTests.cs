using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

public class PaintTests
{
    /// <summary>Every theme's light and dark colours, read from the vendored OuroTokens.cs (it needs Windows to compile).</summary>
    private static Dictionary<string, Dictionary<string, uint>> Modes([CallerFilePath] string here = "")
    {
        var text = File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Ouro.UI.Windows", "Vendor", "OuroTokens.cs"));
        var modes = new Dictionary<string, Dictionary<string, uint>>();
        foreach (Match theme in Regex.Matches(text, @"public static readonly OuroTheme (\w+) = new\(([\s\S]*?)Radius:"))
            foreach (Match mode in Regex.Matches(theme.Groups[2].Value, @"(Light|Dark): new OuroColors\(([\s\S]*?)\)\s*,\s*(?=Dark:|$)"))
                modes[$"{theme.Groups[1].Value} {mode.Groups[1].Value}"] = Regex.Matches(mode.Groups[2].Value, @"(\w+): Color\.FromArgb\(0x(..), 0x(..), 0x(..), 0x(..)\)")
                    .ToDictionary(m => m.Groups[1].Value, m => Convert.ToUInt32(m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value + m.Groups[5].Value, 16));
        return modes;
    }

    [Fact]
    public void Every_tone_and_variant_reads_at_4_5_to_1_in_every_theme_core_ships()
    {
        var modes = Modes();
        Assert.Equal(12, modes.Count);
        var failures = new List<string>();
        foreach (var (name, c) in modes)
            foreach (var tone in Enum.GetValues<OuroTone>())
                foreach (var variant in Enum.GetValues<OuroVariant>())
                {
                    var t = tone.ToString();
                    var s = new OuroToneSource(c[t], c[t + "Foreground"], c["Background"], c["Foreground"]);
                    var p = OuroPaint.Resolve(s, variant);
                    var ratio = OuroPaint.Contrast(p.Label, p.Behind(s.Background));
                    if (ratio < OuroPaint.MinContrast) failures.Add($"{name} {tone} {variant}: {ratio:0.00}:1");
                }
        Assert.Empty(failures);
    }

    [Fact]
    public void Fields_checkboxes_lines_and_lists_read_on_the_page_and_on_a_card_in_every_theme_core_ships()
    {
        var failures = new List<string>();
        foreach (var (name, c) in Modes())
            foreach (var behind in new[] { "Background", "Card" })
            {
                var p = OuroPaint.Surface(new OuroSurfaceSource(c[behind], c["Background"], c["Foreground"], c["MutedForeground"], c["Border"], c["Input"], c["Ring"], c["Primary"], c["PrimaryForeground"], c["Destructive"]));
                foreach (var (what, fg, bg, min) in new[]
                {
                    ("text", p.Text, p.Behind, OuroPaint.MinContrast), ("text in a field", p.Text, p.Field, OuroPaint.MinContrast),
                    ("muted", p.Muted, p.Behind, OuroPaint.MinContrast), ("placeholder", p.Placeholder, p.Field, OuroPaint.MinContrast),
                    ("error", p.Error, p.Behind, OuroPaint.MinContrast), ("edge", p.Edge, p.Behind, OuroPaint.GraphicContrast),
                    ("focus", p.Focus, p.Behind, OuroPaint.GraphicContrast), ("checked", p.Checked, p.Behind, OuroPaint.GraphicContrast),
                    ("tick", p.Tick, p.Checked, OuroPaint.GraphicContrast),
                })
                    if (OuroPaint.Contrast(fg, bg) < min) failures.Add($"{name} on {behind}: {what} {OuroPaint.Contrast(fg, bg):0.00}:1");
                if (p.Line >> 24 != 0xFF) failures.Add($"{name}: the line is still translucent");
            }
        Assert.Empty(failures);
    }

    [Fact]
    public void A_translucent_colour_is_laid_over_the_surface_and_an_edge_that_would_vanish_takes_the_muted_words()
    {
        Assert.Equal(0xFF7F7F7Fu, OuroPaint.Over(0x80000000, 0xFFFFFFFF));
        Assert.Equal(0xFF123456u, OuroPaint.Over(0xFF123456, 0xFFFFFFFF));
        var p = OuroPaint.Surface(new OuroSurfaceSource(0xFFFFFFFF, 0xFFFFFFFF, 0xFF1D1D1F, 0xFF6A6A6F, 0xFFE3E3E8, 0xFFD2D2D7, 0xFF0071E3, 0xFF0071E3, 0xFFFFFFFF, 0xFFD70015));
        Assert.Equal(0xFF6A6A6Fu, p.Edge);
        Assert.Equal(0xFF0071E3u, p.Checked);
    }

    [Fact]
    public void A_label_falls_back_to_the_foreground_where_the_tone_would_not_read()
    {
        const uint white = 0xFFFFFFFF, ink = 0xFF1D1D1F, paleGrey = 0xFFF2F2F5;
        var p = OuroPaint.Resolve(new OuroToneSource(paleGrey, ink, white, ink), OuroVariant.Plain);
        Assert.Equal(ink, p.Label);
        Assert.Equal(0u, p.Fill);
        Assert.Equal(0u, p.Edge);
    }

    [Fact]
    public void Hover_and_press_are_each_a_step_stronger_and_contrast_matches_wcag()
    {
        var p = OuroPaint.Resolve(new OuroToneSource(0xFF0066CC, 0xFFFFFFFF, 0xFFFFFFFF, 0xFF1D1D1F), OuroVariant.Solid);
        Assert.Equal(0xFF0066CCu, p.Fill);
        Assert.True(OuroPaint.Contrast(p.Hover, p.Fill) > 1 && OuroPaint.Contrast(p.Pressed, p.Fill) > OuroPaint.Contrast(p.Hover, p.Fill));
        Assert.Equal(21.0, OuroPaint.Contrast(0xFF000000, 0xFFFFFFFF), 2);
        Assert.Equal("#FF0066CC", OuroPaint.Hex(p.Fill));
    }

    [Fact]
    public void App_chosen_fills_match_core_cases_and_keep_words_readable_on_every_shade()
    {
        static uint Color(string value) => Convert.ToUInt32("FF" + value[1..], 16);
        var cases = new (string Fill, bool MoreContrast, string ExpectedFill, string Words, string Hover, string Pressed)[]
        {
            ("#4eac63", false, "#4eac63", "#000000", "#489e5b", "#429053"),
            ("#51554d", false, "#51554d", "#ffffff", "#5f635b", "#6d7069"),
            ("#61AFAE", false, "#61afae", "#000000", "#59a1a0", "#519392"),
            ("#ffffff", false, "#ffffff", "#000000", "#ebebeb", "#d6d6d6"),
            ("#000000", false, "#000000", "#ffffff", "#141414", "#292929"),
            ("#767676", false, "#767676", "#000000", "#818181", "#8c8c8c"),
            ("#757575", false, "#757575", "#ffffff", "#6c6c6c", "#626262"),
            ("#6b8166", true, "#899a85", "#000000", "#92a28f", "#9caa99"),
            ("#0066cc", true, "#0057ad", "#ffffff", "#00509f", "#004991"),
            ("#61afae", true, "#61afae", "#000000", "#6eb5b4", "#7abcbb"),
            ("#529c01", false, "#529c01", "#000000", "#60a415", "#6eac2a"),
            ("#0c4604", true, "#0c4604", "#ffffff", "#1f5518", "#33642c"),
        };
        foreach (var c in cases)
        {
            var actual = OuroPaint.FillColors(c.Fill, c.MoreContrast);
            Assert.Equal(Color(c.ExpectedFill), actual.Fill);
            Assert.Equal(Color(c.Words), actual.Words);
            Assert.Equal(Color(c.Hover), actual.Hover);
            Assert.Equal(Color(c.Pressed), actual.Pressed);
            var least = c.MoreContrast ? 7 : OuroPaint.MinContrast;
            Assert.All(new[] { actual.Fill, actual.Hover, actual.Pressed }, shade => Assert.True(OuroPaint.Contrast(actual.Words, shade) >= least));
        }
    }

    [Fact]
    public void App_chosen_fill_accepts_only_six_hex_digits()
    {
        Assert.True(OuroPaint.IsFillColor("#4eac63"));
        Assert.True(OuroPaint.IsFillColor("#61AFAE"));
        Assert.False(OuroPaint.IsFillColor("green"));
        Assert.False(OuroPaint.IsFillColor("#4ea"));
        Assert.False(OuroPaint.IsFillColor("#4eac6380"));
        Assert.False(OuroPaint.IsFillColor("#4eac6 "));
        Assert.Throws<ArgumentException>(() => OuroPaint.FillColors("green"));
    }

    [Fact]
    public void Controls_on_a_filled_row_use_its_two_colours_and_nested_surfaces_swap_them()
    {
        var colors = OuroPaint.FillColors("#4eac63");
        var solid = OuroPaint.InFill(colors, OuroVariant.Solid);
        Assert.Equal(0xFF000000u, solid.Fill);
        Assert.Equal(0xFF4EAC63u, solid.Label);
        Assert.Equal(0xFF4EAC63u, solid.Edge);
        var outline = OuroPaint.InFill(colors, OuroVariant.Outline);
        Assert.Equal(0u, outline.Fill);
        Assert.Equal(0xFF000000u, outline.Label);
        Assert.Equal(0xFF000000u, outline.Edge);
        var nested = OuroPaint.InFill(colors, OuroVariant.Solid, reversed: true);
        Assert.Equal(0xFF4EAC63u, nested.Fill);
        Assert.Equal(0xFF000000u, nested.Label);
        Assert.Equal(0xFF000000u, nested.Edge);
        var surface = OuroPaint.SurfaceInFill(colors);
        Assert.Equal(0xFF4EAC63u, surface.Behind);
        Assert.Equal(0xFF000000u, surface.Text);
        Assert.Equal(0xFF000000u, surface.Line);
        Assert.Equal((0xFF000000u, 0xFF4EAC63u), OuroPaint.FillFocus(colors));
    }
}

// What every Ouro control shares: the theme it draws from, the person's Windows settings it follows (dark mode, a
// contrast theme, text size, animations), and the self-report the checks read through UI Automation.
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Ouro.UI.Hx.Tokens;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Ouro.UI.Windows;

internal readonly record struct OuroFillContext(OuroFillColors Colors, bool Reversed);

/// <summary>The kit's settings, and the Windows settings its controls follow.</summary>
public static class OuroUI
{
    private static readonly UISettings Settings = new();
    private static readonly AccessibilitySettings Accessibility = new();
    private static OuroTheme theme = OuroTokens.Theme(OuroTokens.DefaultTheme);

    /// <summary>The theme every control draws from: Pearl unless the app picks another of core's themes.</summary>
    public static OuroTheme Theme
    {
        get => theme;
        set { theme = value; Changed?.Invoke(); }
    }

    /// <summary>
    /// When true, each control writes what it drew (its colours, press scale, text scale and whether its words are cut
    /// off) into its UI Automation ItemStatus, for the claims checks. Off for people: a screen reader would read it.
    /// </summary>
    public static bool SelfReport { get; set; }

    /// <summary>
    /// When true, a control whose name a person couldn't hear or say (none, two lines, only symbols, a machine id, or without the words it shows)
    /// throws <see cref="ArgumentException"/> saying what to fix. On in a debug build of the app; off for the people who use it, unless the app sets it.
    /// </summary>
    public static bool ChecksNames { get; set; } = global::System.Reflection.Assembly.GetEntryAssembly()?.GetCustomAttributes(typeof(global::System.Diagnostics.DebuggableAttribute), false).OfType<global::System.Diagnostics.DebuggableAttribute>().Any(d => d.IsJITOptimizerDisabled) == true;

    /// <summary>Whether Windows animations are on (Settings, Accessibility, Visual effects, Animation effects).</summary>
    public static bool AnimationsEnabled => Settings.AnimationsEnabled;

    /// <summary>The person's text size (Settings, Accessibility, Text size): 1 to 2.25.</summary>
    public static double TextScale => Settings.TextScaleFactor;

    /// <summary>The text size at which side-by-side parts stack, so words keep their room.</summary>
    public const double StackAtTextScale = 1.5;

    /// <summary>Whether a Windows contrast theme is on. Under one, the controls draw the person's system colours.</summary>
    public static bool HighContrast => Accessibility.HighContrast;

    /// <summary>The scale a press shrinks to: core's press scale, or none when Windows animations are off.</summary>
    public static float PressScale => AnimationsEnabled ? (float)OuroTokens.Press.Scale : 1f;

    internal static event Action? Changed;

    internal static void NotifyChanged() => Changed?.Invoke();

    static OuroUI()
    {
        Settings.ColorValuesChanged += (_, _) => Changed?.Invoke();
        Settings.TextScaleFactorChanged += (_, _) => Changed?.Invoke();
        Settings.AnimationsEnabledChanged += (_, _) => Changed?.Invoke();
    }

    /// <summary>The theme's colours for the element's light or dark mode.</summary>
    public static OuroColors Colors(FrameworkElement e) => Theme.Colors(e.ActualTheme == ElementTheme.Dark);

    /// <summary>The nearest app-filled row's colours, reversed for each surface inside it.</summary>
    internal static OuroFillContext? FillContext(FrameworkElement e)
    {
        if (HighContrast) return null;
        var reversed = false;
        var inTile = false;
        for (var parent = VisualTreeHelper.GetParent(e); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is Border { Name: OuroItem.TileName }) inTile = true;
            if (parent is OuroItem item)
            {
                // An icon tile is a surface; a picture's isn't.
                if (inTile && item.MediaSize == OuroMediaSize.Icon) reversed = !reversed;
                inTile = false;
                if (item.FillColors is { } colors) return new OuroFillContext(colors, reversed);
            }
            if (parent is OuroCard { Variant: OuroFrame.Outline } ||
                parent is OuroButton { Variant: OuroVariant.Solid or OuroVariant.Soft } ||
                parent is OuroBadge { Variant: OuroVariant.Solid or OuroVariant.Soft })
                reversed = !reversed;
        }
        return null;
    }

    internal static void FillFocus(Control control, OuroFillContext? row)
    {
        if (row is not { } context)
        {
            control.ClearValue(Control.FocusVisualPrimaryBrushProperty);
            control.ClearValue(Control.FocusVisualSecondaryBrushProperty);
            control.ClearValue(Control.FocusVisualPrimaryThicknessProperty);
            control.ClearValue(Control.FocusVisualSecondaryThicknessProperty);
            control.ClearValue(Control.FocusVisualMarginProperty);
            return;
        }
        var focus = OuroPaint.FillFocus(context.Colors, context.Reversed);
        control.FocusVisualPrimaryBrush = Brush(focus.Words);
        // The gap shows what is around the control, which can be the row's hover shade.
        control.FocusVisualSecondaryBrush = Brush(0);
        control.FocusVisualPrimaryThickness = new Thickness(2);
        control.FocusVisualSecondaryThickness = new Thickness(2);
        control.FocusVisualMargin = new Thickness(-4);
    }

    /// <summary>A control's ring and pointer edge in an app-filled row: the edge is <paramref name="pointed"/>, laid over it by its template.</summary>
    internal static void InFill(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase control, Border? pointed)
    {
        var row = FillContext(control);
        FillFocus(control, row);
        if (pointed is null) return;
        pointed.Visibility = row is not null && control.IsEnabled && control.IsPointerOver ? Visibility.Visible : Visibility.Collapsed;
        if (row is { } on) pointed.BorderBrush = Brush(OuroPaint.FillFocus(on.Colors, on.Reversed).Words);
    }

    /// <summary>A tone's colours, and the surface they sit on, for the element's mode.</summary>
    public static OuroToneSource Source(FrameworkElement e, OuroTone tone)
    {
        var c = Colors(e);
        var (t, f) = tone switch
        {
            OuroTone.Secondary => (c.Secondary, c.SecondaryForeground),
            OuroTone.Destructive => (c.Destructive, c.DestructiveForeground),
            OuroTone.Success => (c.Success, c.SuccessForeground),
            OuroTone.Warning => (c.Warning, c.WarningForeground),
            _ => (c.Primary, c.PrimaryForeground),
        };
        return new OuroToneSource(Argb(t), Argb(f), Argb(c.Background), Argb(c.Foreground));
    }

    /// <summary>
    /// The colours under a contrast theme: a solid control takes the highlight pair, anything else the button pair with
    /// a text-coloured edge. Hover and press keep the same pair; WinUI's focus ring and the edge carry the state.
    /// </summary>
    public static OuroPaintResult SystemPaint(OuroVariant variant)
    {
        uint Sys(UIElementType t) => Argb(Settings.UIElementColor(t));
        return variant == OuroVariant.Solid
            ? new OuroPaintResult(Sys(UIElementType.Highlight), Sys(UIElementType.HighlightText), Sys(UIElementType.Highlight), Sys(UIElementType.Highlight), Sys(UIElementType.Highlight))
            : new OuroPaintResult(Sys(UIElementType.ButtonFace), Sys(UIElementType.ButtonText), Sys(UIElementType.ButtonText), Sys(UIElementType.ButtonFace), Sys(UIElementType.ButtonFace));
    }

    /// <summary>A system colour, as 0xAARRGGBB: window, window text, gray text.</summary>
    public static uint System(UIElementType type) => Argb(Settings.UIElementColor(type));

    /// <summary>What the element sits on: the theme's background, the colour under it in an app-filled row, or the system window colour under a contrast theme.</summary>
    public static uint Surface(FrameworkElement e) =>
        HighContrast ? System(UIElementType.Window) : FillContext(e) is { } row ? OuroPaint.FillBackground(row.Colors, row.Reversed) : Argb(Colors(e).Background);

    /// <summary>
    /// What the element's words sit on: the colour under them in an app-filled row, an outlined card's surface when it is
    /// inside one, else the page's background; the system window colour under a contrast theme.
    /// </summary>
    public static uint Behind(FrameworkElement e)
    {
        if (HighContrast) return System(UIElementType.Window);
        if (FillContext(e) is { } row) return OuroPaint.FillBackground(row.Colors, row.Reversed);
        for (var p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is OuroCard { Variant: OuroFrame.Outline }) return Argb(Colors(e).Card);
        return Argb(Colors(e).Background);
    }

    /// <summary>
    /// What a field, a checkbox, a line or a list draws (<see cref="OuroPaint.Surface"/>): the theme's, or under a contrast
    /// theme the system's, where an error and every other word take the window text and a checked box the highlight pair.
    /// </summary>
    public static OuroSurfacePaint SurfacePaint(FrameworkElement e)
    {
        if (HighContrast)
        {
            uint window = System(UIElementType.Window), text = System(UIElementType.WindowText), highlight = System(UIElementType.Highlight);
            return new OuroSurfacePaint(window, window, text, text, text, text, text, highlight, text, highlight, System(UIElementType.HighlightText));
        }
        return FillContext(e) is { } row ? OuroPaint.SurfaceInFill(row.Colors, row.Reversed) : ThemePaint(e, Behind(e));
    }

    /// <summary>The theme's surface, whatever filled row the element is in: for what opens over the page. Not for a contrast theme.</summary>
    internal static OuroSurfacePaint PagePaint(FrameworkElement e) => ThemePaint(e, Argb(Colors(e).Background));

    private static OuroSurfacePaint ThemePaint(FrameworkElement e, uint behind)
    {
        var c = Colors(e);
        return OuroPaint.Surface(new OuroSurfaceSource(behind, Argb(c.Background), Argb(c.Foreground), Argb(c.MutedForeground), Argb(c.Border), Argb(c.Input), Argb(c.Ring), Argb(c.Primary), Argb(c.PrimaryForeground), Argb(c.Destructive)));
    }

    /// <summary>Paint for the element: the theme's, or the system's under a contrast theme.</summary>
    public static OuroPaintResult Paint(FrameworkElement e, OuroTone tone, OuroVariant variant) =>
        HighContrast ? SystemPaint(variant) : FillContext(e) is { } row ? OuroPaint.InFill(row.Colors, variant, row.Reversed) : OuroPaint.Resolve(Source(e, tone), variant);

    /// <summary>0xAARRGGBB of a colour.</summary>
    public static uint Argb(Color c) => (uint)c.A << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;

    /// <summary>A brush for 0xAARRGGBB; 0 is transparent.</summary>
    public static Brush Brush(uint argb) => new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

    /// <summary>Which of light, dark or a contrast theme the element draws in.</summary>
    public static string Mode(FrameworkElement e) => HighContrast ? "HighContrast" : e.ActualTheme.ToString();

    /// <summary>
    /// Calls <paramref name="refresh"/> when the element loads and whenever the theme, the element's mode, a contrast
    /// theme, the text size or animations change, while it is loaded.
    /// </summary>
    internal static void Follow(FrameworkElement e, Action refresh)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        void OnChanged() => queue?.TryEnqueue(() => refresh());
        e.Loaded += (_, _) => { Changed += OnChanged; refresh(); };
        e.Unloaded += (_, _) => Changed -= OnChanged;
        e.ActualThemeChanged += (_, _) => refresh();
    }

    /// <summary>Writes the self-report, when it is on, after the control's own status (such as Busy).</summary>
    internal static void Report(FrameworkElement e, string status, string kind, params (string Key, object? Value)[] facts)
    {
        OuroNames.Check(e, kind);
        if (!SelfReport)
        {
            AutomationProperties.SetItemStatus(e, status);
            return;
        }
        var report = string.Join(";", facts.Select(f => $"{f.Key}={f.Value switch { bool b => b ? "true" : "false", double d => d.ToString("0.00", global::System.Globalization.CultureInfo.InvariantCulture), float d => d.ToString("0.00", global::System.Globalization.CultureInfo.InvariantCulture), _ => f.Value }}"));
        AutomationProperties.SetItemStatus(e, $"{status}{(status.Length > 0 ? " " : "")}ouro:{kind};mode={Mode(e)};textScale={TextScale.ToString("0.00", global::System.Globalization.CultureInfo.InvariantCulture)};{report}");
    }
}

// Core's Button (vendor/core/components/button.spec.json) as a templated WinUI Button, so it keeps WinUI's keyboard
// handling, focus ring and UI Automation peer (ControlType.Button with Invoke). Give it an Action and a Runtime and a
// press runs that action through the person's door; its words, hint and automation id come from the declaration.
using System.Numerics;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Hx.Tokens;
using VirtualKey = global::Windows.System.VirtualKey;

namespace Ouro.UI.Windows;

/// <summary>Button heights: every size keeps a 44 epx target.</summary>
public enum OuroSize
{
    /// <summary>Small: tighter padding, same 44 epx target.</summary>
    Small,
    /// <summary>Medium, the default.</summary>
    Medium,
    /// <summary>Large.</summary>
    Large,
}

/// <summary>A control a person presses to do one thing, such as Add to list or Place order.</summary>
public sealed partial class OuroButton : Button
{
    /// <summary>Core's minimum target, in effective pixels.</summary>
    public const double MinTarget = 44;

    // No backplate: under a contrast theme the button already draws the system highlight pair, and WinUI's own backplate
    // put a black box behind the words on the highlight fill (CI, 2026-11-14).
    private readonly TextBlock label = new() { TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, IsTextScaleFactorEnabled = true, HighContrastAdjustment = ElementHighContrastAdjustment.None };
    private ProgressRing? spinner;
    private OuroPaintResult paint;
    private OuroFillPaint? onFill;
    private OuroActionInfo? action;

    public static readonly DependencyProperty LabelProperty = Register(nameof(Label), typeof(string), "");
    public static readonly DependencyProperty ToneProperty = Register(nameof(Tone), typeof(OuroTone), OuroTone.Primary);
    public static readonly DependencyProperty VariantProperty = Register(nameof(Variant), typeof(OuroVariant), OuroVariant.Solid);
    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), typeof(OuroSize), OuroSize.Medium);
    public static readonly DependencyProperty IsBusyProperty = Register(nameof(IsBusy), typeof(bool), false);

    public OuroButton()
    {
        DefaultStyleKey = typeof(OuroButton);
        Content = label;
        CornerRadius = new CornerRadius(OuroUI.Theme.Radius);
        OuroUI.Follow(this, Refresh);
        RegisterPropertyChangedCallback(IsPointerOverProperty, (_, _) => Refresh());
        RegisterPropertyChangedCallback(IsPressedProperty, (_, _) => Press());
        RegisterPropertyChangedCallback(IsEnabledProperty, (_, _) => Refresh());
        // Its peer says it is unavailable while busy, and UI Automation won't focus an unavailable element unless this is set.
        RegisterPropertyChangedCallback(IsBusyProperty, (_, _) => AllowFocusWhenDisabled = IsBusy);
        SizeChanged += (_, _) => Refresh();
        Click += OnClick;
    }

    /// <summary>The words on it, which are also its spoken name. Set by <see cref="Action"/> when it has one.</summary>
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>The declared action it runs: its label, description and id become the words, the hint and the automation id.</summary>
    public OuroActionInfo? Action
    {
        get => action;
        set { action = value; Changed(); }
    }

    /// <summary>The colour role from the theme.</summary>
    public OuroTone Tone { get => (OuroTone)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    /// <summary>Solid, soft, outline or plain.</summary>
    public OuroVariant Variant { get => (OuroVariant)GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    /// <summary>Small, medium or large; all keep a 44 epx target.</summary>
    public OuroSize Size { get => (OuroSize)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>Its action is running: a spinner in place of the words, the same width, and it can't be pressed again.</summary>
    public bool IsBusy { get => (bool)GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }

    /// <summary>The app's own colour it sits on, in a page's bar: everything on it takes that colour's words, and a pointer over it gives it an edge.</summary>
    internal OuroFillPaint? OnFill
    {
        get => onFill;
        set { onFill = value; Refresh(); }
    }

    /// <summary>Its spinner takes the theme's primary in place of its words' colour.</summary>
    internal bool PrimarySpinner { get; init; }

    /// <summary>What its spinner and its fill are drawn in.</summary>
    internal (uint Spinner, uint Fill) SpinnerPaint => Spin(OuroUI.Paint(this, Tone, Variant));

    private (uint Spinner, uint Fill) Spin(OuroPaintResult on)
    {
        var fill = on.Behind(OuroUI.Surface(this));
        return (PrimarySpinner && !OuroUI.HighContrast ? OuroPaint.Readable(OuroUI.Argb(OuroUI.Colors(this).Primary), fill, on.Label, OuroPaint.GraphicContrast) : on.Label, fill);
    }

    /// <summary>It shows a symbol in place of its words, as wide as it is high.</summary>
    internal bool IsSymbol { get; init; }

    /// <summary>The runtime a press of <see cref="Action"/> goes through, at the person's door.</summary>
    public OuroActionRuntime? Runtime { get; set; }

    /// <summary>The input for a press of <see cref="Action"/>, such as the text in a field. Empty when not set.</summary>
    public Func<JsonObject>? Input { get; set; }

    /// <summary>How the latest press arrived: read it while handling Click. It is a hint for a record, never proof of a person: any program that drives UI Automation reads as assistive technology.</summary>
    public OuroPressOrigin PressOrigin { get; private set; }

    /// <summary>What a press of <see cref="Action"/> answered.</summary>
    public event EventHandler<OuroOutcome>? Ran;

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroButtonAutomationPeer(this);

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(OuroButton), new PropertyMetadata(fallback, (d, _) => ((OuroButton)d).Changed()));

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        spinner = GetTemplateChild("Spinner") as ProgressRing;
        Refresh();
    }

    private void Changed()
    {
        if (Action is { } a)
        {
            AutomationProperties.SetAutomationId(this, a.AutomationId);
            AutomationProperties.SetHelpText(this, a.Description);
        }
        var words = Action is { } action && string.IsNullOrEmpty(Label) ? action.Label : Label;
        label.Text = words;
        AutomationProperties.SetName(this, words);
        Refresh();
    }

    // While busy it takes no press, but it stays enabled to WinUI, which would move focus off a disabled control: the person whose press started
    // the work keeps their place. UI Automation hears that it is unavailable (OuroButtonAutomationPeer), and can still focus it.
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (IsBusy && e.Key is (VirtualKey.Enter or VirtualKey.Space)) e.Handled = true;
        else From(OuroPressOrigin.Keyboard, () => base.OnKeyDown(e));
    }

    protected override void OnKeyUp(KeyRoutedEventArgs e) => From(OuroPressOrigin.Keyboard, () => base.OnKeyUp(e));

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        if (IsBusy) e.Handled = true;
        else From(OuroPressOrigin.Pointer, () => base.OnPointerPressed(e));
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e) => From(OuroPressOrigin.Pointer, () => base.OnPointerReleased(e));

    // WinUI raises Click while it handles the key or the pointer that made it. A Click with neither under way is UI Automation's Invoke.
    private OuroPressOrigin? arriving;

    private void From(OuroPressOrigin origin, Action handle)
    {
        arriving = origin;
        try { handle(); }
        finally { arriving = null; }
    }

    private async void OnClick(object sender, RoutedEventArgs e)
    {
        PressOrigin = arriving ?? OuroPressOrigin.AssistiveTechnology;
        if (Action is not { } action || Runtime is not { } runtime || IsBusy) return;
        IsBusy = true;
        try
        {
            var outcome = await runtime.InvokeAsync(new OuroCall(action.Id, Input?.Invoke() ?? new JsonObject(), OuroDoor.Person) { Caller = "person", Origin = PressOrigin });
            Ran?.Invoke(this, outcome);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Press()
    {
        CenterPoint = new Vector3((float)ActualWidth / 2, (float)ActualHeight / 2, 0);
        var s = IsPressed && !IsBusy ? OuroUI.PressScale : 1f;
        ScaleTransition = OuroUI.AnimationsEnabled ? new Vector3Transition { Duration = TimeSpan.FromMilliseconds(OuroTokens.Duration.Press) } : null;
        Scale = new Vector3(s, s, 1);
        Refresh();
    }

    private void Refresh()
    {
        paint = OuroUI.Paint(this, Tone, Variant);
        // On a fill only the edge says a pointer is over it, 2 thick and in the words' colour (core's standard/hx/fills.md).
        if (onFill is { } own) paint = new OuroPaintResult(0, own.Words, IsPointerOver && !IsBusy ? own.Words : 0, 0, 0);
        var fill = IsBusy ? paint.Fill : IsPressed ? paint.Pressed : IsPointerOver ? paint.Hover : paint.Fill;
        Background = OuroUI.Brush(fill);
        Foreground = OuroUI.Brush(paint.Label);
        label.Foreground = Foreground;
        BorderBrush = OuroUI.Brush(paint.Edge);
        BorderThickness = new Thickness(paint.Edge == 0 ? 0 : onFill is null ? 1 : 2);
        Padding = IsSymbol ? new Thickness(0) : Size switch
        {
            OuroSize.Small => new Thickness(12, 6, 12, 6),
            OuroSize.Large => new Thickness(24, 14, 24, 14),
            _ => new Thickness(16, 10, 16, 10),
        };
        MinWidth = MinHeight = MinTarget;
        Opacity = IsEnabled || IsBusy ? 1 : 0.5;
        label.Opacity = IsBusy ? 0 : 1;
        if (spinner is not null)
        {
            spinner.IsActive = IsBusy;
            spinner.Visibility = IsBusy ? Visibility.Visible : Visibility.Collapsed;
            spinner.Foreground = OuroUI.Brush(Spin(paint).Spinner);
        }
        OuroUI.Report(this, IsBusy ? "Busy" : "", "button",
            ("tone", Tone), ("variant", Variant), ("fill", OuroPaint.Hex(paint.Fill)), ("label", OuroPaint.Hex(paint.Label)),
            ("edge", OuroPaint.Hex(paint.Edge)), ("behind", OuroPaint.Hex(onFill?.Fill ?? paint.Behind(OuroUI.Surface(this)))),
            ("pressScale", OuroUI.PressScale), ("symbol", IsSymbol), ("trimmed", label.IsTextTrimmed), ("textHeight", Math.Round(label.ActualHeight)));
    }
}

/// <summary>A button to UI Automation: WinUI's own, except that it is unavailable while busy, though it keeps its tab stop and UI Automation can still focus it.</summary>
public sealed partial class OuroButtonAutomationPeer(OuroButton owner) : ButtonAutomationPeer(owner)
{
    protected override bool IsEnabledCore() => !owner.IsBusy && base.IsEnabledCore();

    // The spinner is decoration, as its template says, but WinUI still lists the picture inside it, which has no name; the button says Busy itself.
    protected override IList<AutomationPeer> GetChildrenCore() =>
        base.GetChildrenCore() is { } parts ? [.. parts.Where(p => p is not FrameworkElementAutomationPeer { Owner: ProgressRing })] : [];
}

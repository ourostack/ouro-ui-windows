// Core's UpdateSurface (vendor/core/components/update-surface.spec.json): an app-owned update snapshot
// with one moving action, polite state changes and no action that starts outside the app's callbacks.
//
// The tree is built once and only shown, hidden and re-placed after that: a button that stays on screen keeps focus,
// and no element is ever given a second parent.
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Ouro.UI.Windows;

/// <summary>Where an app's own update has got to, and the button that moves it on.</summary>
public sealed partial class OuroUpdateSurface : UserControl
{
    public const double Gap = 12, WindowGap = 8, WindowPadding = 16, WindowMaxWidth = 384,
        BannerPaddingX = 16, BannerPaddingY = 12, BannerRowGap = 8, Target = 44;

    private const double DotSize = 8, DotGap = 8, SmallText = 12;

    private readonly Border frame = new();
    private readonly Grid body = new() { ColumnSpacing = Gap };
    private readonly Grid header = new() { ColumnSpacing = Gap };
    private readonly Border dot = new() { Width = DotSize, Height = DotSize, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center };
    private readonly OuroBadge badge = new() { Variant = OuroVariant.Soft, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock line = Words();
    private readonly TextBlock description = Words();
    private readonly TextBlock probe = new() { TextWrapping = TextWrapping.NoWrap };
    private readonly OuroUpdateProgressBar bar = new() { MinHeight = 4, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel details = new() { Spacing = 4 };
    private readonly TextBlock currentPair = Words(), latestPair = Words(), channelPair = Words(), checkedText = Words();
    private readonly TextBlock[] facts;
    private readonly StackPanel whats = new() { Spacing = 4 };
    private readonly TextBlock whatsTitle = Words();
    private readonly StackPanel whatsItems = new() { Spacing = 4 };
    private readonly StackPanel actions = new() { Spacing = 8 };
    private readonly OuroButton primary = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly OuroButton back = new() { Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly OuroButton notes = new() { Label = "View release notes", Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left };

    private OuroUpdateState state = OuroUpdateState.NotChecked;
    private OuroUpdateBefore? before;
    private string appName = "", currentText = "", version = "", channel = "", message = "", detail = "",
        warning = "", checkedAt = "", whatsNewText = "", whatsNewVersion = "", backVersion = "";
    private double? progressValue;
    private OuroUpdatePresentation presentation = OuroUpdatePresentation.Inline;
    private bool mounted, announcing;
    private OuroUpdateState announced;
    private int notified;
    private OuroUpdatePaint paint;

    private EventHandler? checkPressed, downloadPressed, relaunchPressed, goBackPressed, openReleasePressed;

    public OuroUpdateSurface()
    {
        IsTabStop = false;
        UseSystemFocusVisuals = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(this, "Update status");
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        line.FontWeight = whatsTitle.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        line.VerticalAlignment = description.VerticalAlignment = VerticalAlignment.Center;
        facts = [currentPair, latestPair, channelPair, checkedText];
        foreach (var fact in facts) fact.FontSize = SmallText;

        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(line, 1);
        header.Children.Add(dot);
        header.Children.Add(badge);
        header.Children.Add(line);

        foreach (var fact in facts) details.Children.Add(fact);
        whats.BorderThickness = new Thickness(0, 1, 0, 0);
        whats.Padding = new Thickness(0, Gap, 0, 0);
        whats.Children.Add(whatsTitle);
        whats.Children.Add(whatsItems);
        actions.Children.Add(primary);
        actions.Children.Add(back);
        actions.Children.Add(notes);

        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), GridLength.Auto })
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        foreach (var child in new FrameworkElement[] { header, description, bar, details, whats, actions }) body.Children.Add(child);

        frame.Child = body;
        Content = frame;

        primary.Click += (_, _) => PressPrimary();
        back.Click += (_, _) => goBackPressed?.Invoke(this, EventArgs.Empty);
        notes.Click += (_, _) => openReleasePressed?.Invoke(this, EventArgs.Empty);
        KeepWordsWhileBusy(primary);

        LostFocus += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, this)) IsTabStop = false;
        };
        // What it opens with, or comes back with, isn't news.
        Loaded += (_, _) =>
        {
            mounted = true;
            announced = state;
            Refresh();
        };
        Unloaded += (_, _) => mounted = IsLoaded;
        SizeChanged += (_, _) => Refresh();
        line.SizeChanged += (_, _) => Report();
        actions.SizeChanged += (_, _) => Report();
        OuroUI.Follow(this, Refresh);
        Refresh();
    }

    public OuroUpdateState State
    {
        get => state;
        set
        {
            var next = OuroUpdateRules.Normalize(value);
            if (next == state) return;
            state = next;
            Refresh();
            if (announcing || !mounted) return;
            // Said once the app has set everything it is setting, so the words are the ones that stay on screen.
            announcing = DispatcherQueue.TryEnqueue(Announce);
        }
    }

    public OuroUpdateBefore? Before { get => before; set { before = value; Refresh(); } }
    public string AppName { get => appName; set { appName = value ?? ""; Refresh(); } }
    public string Current { get => currentText; set { currentText = value ?? ""; Refresh(); } }
    public string Version { get => version; set { version = value ?? ""; Refresh(); } }
    public string Channel { get => channel; set { channel = value ?? ""; Refresh(); } }
    public double? Progress
    {
        get => progressValue;
        set { progressValue = OuroUpdateRules.Progress(value); Refresh(); }
    }
    public string Message { get => message; set { message = value ?? ""; Refresh(); } }
    public string Detail { get => detail; set { detail = value ?? ""; Refresh(); } }
    public string Warning { get => warning; set { warning = value ?? ""; Refresh(); } }
    public string CheckedAt { get => checkedAt; set { checkedAt = value ?? ""; Refresh(); } }
    public string WhatsNew { get => whatsNewText; set { whatsNewText = value ?? ""; Refresh(); } }
    public string WhatsNewVersion { get => whatsNewVersion; set { whatsNewVersion = value ?? ""; Refresh(); } }
    public string BackVersion { get => backVersion; set { backVersion = value ?? ""; Refresh(); } }
    public OuroUpdatePresentation Presentation { get => presentation; set { presentation = value; Refresh(); } }

    /// <summary>Check for updates or Try again was pressed.</summary>
    public event EventHandler? CheckPressed { add { checkPressed += value; Refresh(); } remove { checkPressed -= value; RefreshSoon(); } }
    /// <summary>Download update was pressed.</summary>
    public event EventHandler? DownloadPressed { add { downloadPressed += value; Refresh(); } remove { downloadPressed -= value; RefreshSoon(); } }
    /// <summary>Relaunch to update was pressed.</summary>
    public event EventHandler? RelaunchPressed { add { relaunchPressed += value; Refresh(); } remove { relaunchPressed -= value; RefreshSoon(); } }
    /// <summary>Go back was pressed.</summary>
    public event EventHandler? GoBackPressed { add { goBackPressed += value; Refresh(); } remove { goBackPressed -= value; RefreshSoon(); } }
    /// <summary>View release notes was pressed.</summary>
    public event EventHandler? OpenReleasePressed { add { openReleasePressed += value; Refresh(); } remove { openReleasePressed -= value; RefreshSoon(); } }

    /// <summary>The state and versions, with only the actions whose app callback is present.</summary>
    public OuroUpdateAgentRead AgentRead()
    {
        return OuroUpdateRules.Read(State, Current, Version, Progress, OuroUpdateRules.Support(Warning, Message, Detail),
            WhatsNew, WhatsNewVersion, BackVersion, a => a switch
            {
                "check" => checkPressed is not null,
                "download" => downloadPressed is not null,
                "relaunch" => relaunchPressed is not null,
                "go-back" => goBackPressed is not null,
                _ => false
            });
    }

    /// <summary>The agent snapshot as JSON, using core's camelCase state names.</summary>
    public JsonObject AgentReadJson()
    {
        var r = AgentRead();
        return new JsonObject
        {
            ["state"] = OuroUpdateRules.ToSpecState(r.State),
            ["label"] = r.Label,
            ["current"] = r.Current,
            ["version"] = r.Version,
            ["progress"] = r.Progress,
            ["message"] = r.Message,
            ["whatsNew"] = new JsonArray(r.WhatsNew.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["whatsNewVersion"] = r.WhatsNewVersion,
            ["back"] = r.Back,
            ["actions"] = new JsonArray(r.Actions.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray())
        };
    }

    /// <summary>Runs a state-gated private app action. It never adds consent or opens a door.</summary>
    public bool TryRunAgentAction(string action)
    {
        if (!AgentRead().Actions.Contains(action)) return false;
        var handler = action switch
        {
            "check" => checkPressed,
            "download" => downloadPressed,
            "relaunch" => relaunchPressed,
            _ => goBackPressed
        };
        handler?.Invoke(this, EventArgs.Empty);
        return handler is not null;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroUpdateSurfaceAutomationPeer(this);

    private bool IsBanner => OuroUpdateRules.EffectivePresentation(State, Presentation) == OuroUpdatePresentation.Prominent;

    private string BarName => State switch
    {
        OuroUpdateState.Checking => "Checking for updates",
        OuroUpdateState.Installing => "Installing update",
        _ => ""
    };

    private static TextBlock Words() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        IsTextScaleFactorEnabled = true,
        HighContrastAdjustment = ElementHighContrastAdjustment.None
    };

    private OuroButton[] Buttons() => [primary, back, notes];

    private static void Show(FrameworkElement e, bool shown) => e.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;

    private static void Say(TextBlock text, string words, uint colour)
    {
        text.Text = words;
        text.Foreground = OuroUI.Brush(colour);
        Show(text, words.Length > 0);
    }

    private void PressPrimary()
    {
        if (primary.IsBusy) return;
        var handler = State switch
        {
            OuroUpdateState.UpdateAvailable => downloadPressed,
            OuroUpdateState.ReadyToRelaunch => relaunchPressed,
            _ => checkPressed
        };
        handler?.Invoke(this, EventArgs.Empty);
    }

    // Core keeps the words while checking, dimmed, where OuroButton's busy look swaps them for a spinner.
    private static void KeepWordsWhileBusy(OuroButton button)
    {
        var words = (TextBlock)button.Content;
        words.RegisterPropertyChangedCallback(UIElement.OpacityProperty, (_, _) =>
        {
            if (button.IsBusy && words.Opacity == 0) words.Opacity = 0.5;
        });
        button.SizeChanged += (_, _) =>
        {
            if (Find(button, "Spinner") is { } spinner) spinner.Opacity = 0;
        };
    }

    private static FrameworkElement? Find(DependencyObject root, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement e && e.Name == name) return e;
            if (Find(child, name) is { } found) return found;
        }
        return null;
    }

    private void Announce()
    {
        announcing = false;
        var before = announced;
        announced = state;
        // Never into installed: the app's toast says that one.
        if (!OuroUpdateRules.ShouldAnnounce(before, state, mounted)) return;
        notified++;
        FrameworkElementAutomationPeer.CreatePeerForElement(line)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        Report();
    }

    private void MoveFocus(FocusState how)
    {
        UpdateLayout();
        var next = Buttons().FirstOrDefault(b => b.Visibility == Visibility.Visible && !b.IsBusy);
        if (next is not null)
        {
            next.Focus(how);
            return;
        }
        IsTabStop = true;
        Focus(how);
    }

    // An app that swaps a handler removes one and adds another. Waiting for both keeps the button, and the focus on it.
    private void RefreshSoon()
    {
        if (!DispatcherQueue.TryEnqueue(Refresh)) Refresh();
    }

    private void Refresh()
    {
        var focused = Buttons().FirstOrDefault(b => b.FocusState != FocusState.Unfocused);
        var how = focused?.FocusState ?? FocusState.Programmatic;
        var presented = OuroUpdateRules.EffectivePresentation(State, Presentation);
        var banner = presented == OuroUpdatePresentation.Prominent;
        var window = presented == OuroUpdatePresentation.Window;
        var theme = OuroUI.Colors(this);
        paint = OuroPaint.Update(OuroUI.SurfacePaint(this),
            new OuroUpdateSource(OuroUI.Argb(theme.Card), OuroUI.Argb(theme.CardForeground), OuroUI.Argb(theme.Foreground),
                OuroUI.Argb(theme.Warning), OuroUI.Argb(theme.Success), OuroUI.Argb(theme.Destructive)),
            State, banner, !string.IsNullOrWhiteSpace(Warning), OuroUI.HighContrast);

        frame.Background = OuroUI.Brush(banner ? paint.Surface : 0);
        frame.BorderBrush = OuroUI.Brush(paint.Edge != 0 ? paint.Edge : paint.Line);
        frame.BorderThickness = new Thickness(banner ? 1 : 0);
        // Rounded corners cut off what is in them, and without a banner's padding that is the badge.
        frame.CornerRadius = new CornerRadius(banner ? OuroUI.Theme.Radius : 0);
        frame.Padding = banner ? new Thickness(BannerPaddingX, BannerPaddingY, BannerPaddingX, BannerPaddingY)
            : new Thickness(window ? WindowPadding : 0);
        frame.MaxWidth = window ? WindowMaxWidth : double.PositiveInfinity;
        body.RowSpacing = banner ? BannerRowGap : window ? WindowGap : Gap;

        header.ColumnSpacing = banner ? DotGap : Gap;
        Show(dot, banner);
        dot.Background = OuroUI.Brush(paint.Dot);
        Show(badge, !banner);
        badge.Text = OuroUpdateRules.Badge(State);
        badge.Tone = OuroUpdateRules.BadgeTone(State);
        Say(line, OuroUpdateRules.Title(State, Before, AppName, Version), paint.Words);
        Say(description, OuroUpdateRules.Support(Warning, Message, Detail), paint.Description);

        Show(bar, OuroUpdateRules.IsBusy(State));
        AutomationProperties.SetName(bar, BarName);
        bar.SetPaint(OuroUI.Brush(paint.Bar), OuroUI.Brush(paint.Track));
        // A hidden bar that slides still costs frames.
        bar.IsIndeterminate = State == OuroUpdateState.Checking || (State == OuroUpdateState.Installing && Progress is null);
        AutomationProperties.SetItemStatus(bar, bar.IsIndeterminate ? "Busy" : "");
        // Left where it was when an install ends: a fall to 0 would be told as progress.
        if (State == OuroUpdateState.Installing && Progress is { } done) bar.Value = done;

        Pair(currentPair, "Current", Current, true);
        Pair(latestPair, "Latest", Version, State is not (OuroUpdateState.NotChecked or OuroUpdateState.Current));
        Pair(channelPair, "Channel", Channel, true);
        Say(checkedText, CheckedAt, paint.Quiet);
        Show(details, !banner && details.Children.Any(c => c.Visibility == Visibility.Visible));

        var changes = OuroUpdateRules.WhatsNew(WhatsNew);
        whats.BorderBrush = OuroUI.Brush(paint.Line);
        Show(whats, !banner && OuroUpdateRules.HasWhatsNew(State) && changes.Count > 0);
        Say(whatsTitle, string.IsNullOrWhiteSpace(WhatsNewVersion) ? "What's new" : $"What's new in {WhatsNewVersion}", paint.Words);
        whatsItems.Children.Clear();
        foreach (var change in changes)
        {
            var item = Words();
            Say(item, change, paint.Quiet);
            whatsItems.Children.Add(item);
        }

        RefreshButtons(banner);
        Arrange(banner);
        Report();
        // A button that stays, relabelled or not, keeps focus; only one that went hands it on, whatever took it away.
        if (mounted && focused is { Visibility: Visibility.Collapsed }) MoveFocus(how);
    }

    private void Pair(TextBlock text, string term, string value, bool wanted)
    {
        var shown = wanted && !string.IsNullOrWhiteSpace(value);
        Say(text, shown ? $"{term} " : "", paint.Quiet);
        if (shown) text.Inlines.Add(new Run { Text = value, Foreground = OuroUI.Brush(paint.Words) });
        AutomationProperties.SetName(text, shown ? $"{term}, {value}" : "");
    }

    private void RefreshButtons(bool banner)
    {
        var (words, handled, solid) = State switch
        {
            OuroUpdateState.UpdateAvailable => ("Download update", downloadPressed is not null, true),
            OuroUpdateState.ReadyToRelaunch => ("Relaunch to update", relaunchPressed is not null, true),
            OuroUpdateState.Failed => ("Try again", checkPressed is not null, true),
            OuroUpdateState.Installing or OuroUpdateState.Unavailable => ("", false, false),
            _ => ("Check for updates", checkPressed is not null, false)
        };
        Show(primary, handled);
        if (handled)
        {
            primary.Label = words;
            primary.Variant = solid ? OuroVariant.Solid : OuroVariant.Outline;
        }
        var checking = State == OuroUpdateState.Checking;
        primary.IsBusy = checking;
        AutomationProperties.SetHelpText(primary, checking ? "Checking for updates…" : "");

        var canGoBack = !banner && State != OuroUpdateState.Installing && !string.IsNullOrWhiteSpace(BackVersion) && goBackPressed is not null;
        Show(back, canGoBack);
        if (canGoBack) back.Label = $"Go back to {BackVersion}";
        Show(notes, !banner && openReleasePressed is not null);
    }

    // Side by side only where it fits: a narrow or large-text surface stacks, so nothing is cut off.
    private void Arrange(bool banner)
    {
        var shown = Buttons().Where(b => b.Visibility == Visibility.Visible).ToArray();
        Show(actions, shown.Length > 0);
        var stacked = OuroUI.TextScale >= OuroUI.StackAtTextScale;

        var needed = actions.Spacing * Math.Max(0, shown.Length - 1);
        foreach (var button in shown)
        {
            button.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            needed += button.DesiredSize.Width;
        }
        var available = Math.Min(ActualWidth, frame.MaxWidth) - frame.Padding.Left - frame.Padding.Right - frame.BorderThickness.Left - frame.BorderThickness.Right;
        actions.Orientation = stacked || (ActualWidth > 0 && needed > available) ? Orientation.Vertical : Orientation.Horizontal;

        // At large text the badge would squeeze the line, so the line goes under it. A banner's dot stays beside it.
        var under = stacked && !banner;
        Grid.SetRow(line, under ? 1 : 0);
        Grid.SetColumn(line, under ? 0 : 1);
        Grid.SetColumnSpan(line, under ? 2 : 1);

        var place = banner && !stacked && shown.Length > 0
            ? OuroUpdateRules.Banner(available, DotSize + DotGap + OneLine(line), OneLine(description), needed, Gap)
            : OuroUpdateBannerPlace.Under;
        var beside = place != OuroUpdateBannerPlace.Under;
        var together = place == OuroUpdateBannerPlace.AllBeside && description.Visibility == Visibility.Visible;
        header.VerticalAlignment = beside ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        body.ColumnDefinitions[0].Width = together ? GridLength.Auto : new GridLength(1, GridUnitType.Star);

        // Only shown parts take a row: a grid spaces its empty rows too.
        var row = 0;
        Place(header, row, 0, together ? 1 : beside ? 2 : 3);
        if (together) Place(description, row, 1, 1);
        if (beside) Place(actions, row, 2, 1);
        foreach (var part in banner
            ? new FrameworkElement[] { description, actions, bar }
            : [description, bar, details, whats, actions])
        {
            if (part.Visibility != Visibility.Visible || (together && part == description) || (beside && part == actions)) continue;
            Place(part, ++row, 0, 3);
        }
        while (body.RowDefinitions.Count <= row) body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        while (body.RowDefinitions.Count > row + 1) body.RowDefinitions.RemoveAt(body.RowDefinitions.Count - 1);
    }

    /// <summary>How wide a text is on one line, measured apart so the one on screen keeps its layout; 0 when it isn't shown.</summary>
    private double OneLine(TextBlock text)
    {
        if (text.Visibility != Visibility.Visible) return 0;
        probe.FontFamily = text.FontFamily;
        probe.FontSize = text.FontSize;
        probe.FontWeight = text.FontWeight;
        probe.Text = text.Text;
        probe.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(probe.DesiredSize.Width);
    }

    private static void Place(FrameworkElement e, int row, int column, int span)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, column);
        Grid.SetColumnSpan(e, span);
    }

    private void Report()
    {
        var banner = IsBanner;
        var badgePaint = OuroUI.Paint(this, OuroUpdateRules.BadgeTone(State), OuroVariant.Soft);
        var barShown = OuroUpdateRules.IsBusy(State);
        var texts = new[] { line, description, whatsTitle }.Concat(facts)
            .Concat(whatsItems.Children.OfType<TextBlock>());
        var shown = Buttons().Where(b => b.Visibility == Visibility.Visible).ToArray();
        // Read from where the parts are, so a layout that keeps them side by side can't say otherwise.
        var stacked = (banner || Grid.GetRow(line) > 0)
            && (shown.Length == 0 || Grid.GetColumn(actions) == 0)
            && (shown.Length < 2 || actions.Orientation == Orientation.Vertical);
        // As laid out, before anything around them cuts them off; UI Automation's rectangles are what is left after.
        var spans = shown.Select(b => (At: b.TransformToVisual(actions).TransformPoint(default), b.ActualWidth, b.ActualHeight)).ToArray();
        var wide = spans.Length == 0 ? 0 : spans.Max(s => s.At.X + s.ActualWidth) - spans.Min(s => s.At.X);
        var tall = spans.Length == 0 ? 0 : spans.Max(s => s.At.Y + s.ActualHeight) - spans.Min(s => s.At.Y);
        OuroUI.Report(this, barShown ? "Busy" : "", "update-surface",
            ("announce", "polite"),
            ("notified", notified),
            ("buttonNames", string.Join("|", shown.Select(b => b.Label))),
            ("barName", BarName),
            ("title", OuroPaint.Hex(paint.Words)),
            ("description", OuroPaint.Hex(paint.Description)),
            ("descriptionShown", description.Visibility == Visibility.Visible),
            ("quiet", OuroPaint.Hex(paint.Quiet)),
            ("surface", OuroPaint.Hex(paint.Surface)),
            ("edge", OuroPaint.Hex(paint.Edge)),
            ("edgeShown", paint.Edge != 0),
            ("hairline", OuroPaint.Hex(paint.Line)),
            ("badge", !banner),
            ("badgeText", OuroPaint.Hex(badgePaint.Label)),
            ("badgeFill", OuroPaint.Hex(badgePaint.Behind(paint.Surface))),
            ("dot", banner),
            ("dotColor", OuroPaint.Hex(paint.Dot)),
            ("dotBehind", OuroPaint.Hex(paint.Surface)),
            ("barShown", barShown),
            ("bar", OuroPaint.Hex(paint.Bar)),
            ("barBehind", OuroPaint.Hex(paint.Track)),
            ("pressScale", OuroUI.PressScale),
            ("textHeight", Math.Round(line.ActualHeight)),
            ("trimmed", texts.Any(t => t.IsTextTrimmed)),
            ("stacked", stacked),
            ("buttonsWide", Math.Round(wide)),
            ("buttonsTall", Math.Round(tall)),
            ("room", Math.Round(Math.Min(ActualWidth, frame.MaxWidth) - frame.Padding.Left - frame.Padding.Right)),
            ("accessory", false));
    }
}

/// <summary>A UI Automation Group named "Update status"; the progress and buttons are real child peers.</summary>
public sealed partial class OuroUpdateSurfaceAutomationPeer(OuroUpdateSurface owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
    protected override string GetClassNameCore() => nameof(OuroUpdateSurface);
    protected override string GetNameCore() => "Update status";
    protected override bool IsKeyboardFocusableCore() => owner.IsTabStop;
}

internal sealed partial class OuroUpdateProgressBar : UserControl
{
    private readonly ProgressBar native = new() { Minimum = 0, Maximum = 1, MinHeight = 4, VerticalAlignment = VerticalAlignment.Stretch };

    public OuroUpdateProgressBar()
    {
        AutomationProperties.SetAccessibilityView(native, AccessibilityView.Raw);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        Content = native;
    }

    public bool IsIndeterminate
    {
        get => native.IsIndeterminate;
        set => native.IsIndeterminate = value;
    }

    public double Value
    {
        get => native.Value;
        set
        {
            double before = native.Value;
            native.Value = value;
            if (!IsIndeterminate && before != native.Value)
                FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, before, native.Value);
        }
    }

    public void SetPaint(Brush foreground, Brush background)
    {
        native.Foreground = foreground;
        native.Background = background;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroUpdateProgressBarAutomationPeer(this);
}

internal sealed partial class OuroUpdateProgressBarAutomationPeer(OuroUpdateProgressBar owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;

    protected override string GetNameCore() => AutomationProperties.GetName(owner);

    protected override bool IsKeyboardFocusableCore() => false;

    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.RangeValue ? (owner.IsIndeterminate ? null : this) : base.GetPatternCore(patternInterface);

    public bool IsReadOnly => true;
    public double LargeChange => double.NaN;
    public double Maximum => 1;
    public double Minimum => 0;
    public double SmallChange => double.NaN;
    public double Value => owner.Value;
    public void SetValue(double value) => throw new InvalidOperationException("Update progress is read-only.");
}

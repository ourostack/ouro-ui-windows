namespace Ouro.UI.Windows;

public enum OuroUpdateState
{
    NotChecked, Checking, Current, UpdateAvailable, Installing, ReadyToRelaunch, Installed, Unavailable, Failed
}

public enum OuroUpdatePresentation
{
    Inline, Prominent, Window
}

public enum OuroUpdateBefore
{
    Checking, Installing, ReadyToRelaunch
}

/// <summary>Where a banner's message and button go: both beside the line, only the button, or both under it.</summary>
public enum OuroUpdateBannerPlace
{
    Under, ButtonBeside, AllBeside
}

public sealed record OuroUpdateAgentRead(
    OuroUpdateState State,
    string Label,
    string? Current,
    string? Version,
    double? Progress,
    string? Message,
    IReadOnlyList<string> WhatsNew,
    string? WhatsNewVersion,
    string? Back,
    IReadOnlyList<string> Actions);

/// <summary>
/// Pure update-state decisions shared with off-WinUI tests. It owns the words, failure wording,
/// allowed private agent actions, presentation fallback and live/focus state rules.
/// </summary>
public static class OuroUpdateRules
{
    public static string? Confirmation(string? appName, string? version) =>
        string.IsNullOrWhiteSpace(version) ? null
            : $"{(string.IsNullOrWhiteSpace(appName) ? "This app" : appName)} updated to {version}";

    public static string ToSpecState(OuroUpdateState state) => Normalize(state) switch
    {
        OuroUpdateState.NotChecked => "notChecked",
        OuroUpdateState.Checking => "checking",
        OuroUpdateState.Current => "current",
        OuroUpdateState.UpdateAvailable => "updateAvailable",
        OuroUpdateState.Installing => "installing",
        OuroUpdateState.ReadyToRelaunch => "readyToRelaunch",
        OuroUpdateState.Installed => "installed",
        OuroUpdateState.Unavailable => "unavailable",
        _ => "failed"
    };

    public static OuroUpdateState FromSpecState(string? state) => state switch
    {
        "notChecked" => OuroUpdateState.NotChecked,
        "checking" => OuroUpdateState.Checking,
        "current" => OuroUpdateState.Current,
        "updateAvailable" => OuroUpdateState.UpdateAvailable,
        "installing" => OuroUpdateState.Installing,
        "readyToRelaunch" => OuroUpdateState.ReadyToRelaunch,
        "installed" => OuroUpdateState.Installed,
        "unavailable" => OuroUpdateState.Unavailable,
        "failed" => OuroUpdateState.Failed,
        _ => OuroUpdateState.NotChecked
    };
    public static OuroUpdateState Normalize(OuroUpdateState state) => state switch
    {
        OuroUpdateState.NotChecked or OuroUpdateState.Checking or OuroUpdateState.Current
            or OuroUpdateState.UpdateAvailable or OuroUpdateState.Installing
            or OuroUpdateState.ReadyToRelaunch or OuroUpdateState.Installed
            or OuroUpdateState.Unavailable or OuroUpdateState.Failed => state,
        _ => OuroUpdateState.NotChecked
    };

    public static string Badge(OuroUpdateState state) => Normalize(state) switch
    {
        OuroUpdateState.NotChecked => "Not checked",
        OuroUpdateState.Checking => "Checking",
        OuroUpdateState.Current => "Current",
        OuroUpdateState.UpdateAvailable => "Available",
        OuroUpdateState.Installing => "Installing",
        OuroUpdateState.ReadyToRelaunch => "Ready",
        OuroUpdateState.Installed => "Installed",
        OuroUpdateState.Unavailable => "Unavailable",
        _ => "Failed"
    };

    public static string Title(OuroUpdateState state, OuroUpdateBefore? before, string appName, string version)
    {
        var name = string.IsNullOrWhiteSpace(appName) ? "This app" : appName;
        var hasVersion = !string.IsNullOrWhiteSpace(version);
        return Normalize(state) switch
        {
            OuroUpdateState.NotChecked => "Updates have not been checked yet.",
            OuroUpdateState.Checking => "Checking for updates…",
            OuroUpdateState.Current => $"{name} is up to date.",
            OuroUpdateState.UpdateAvailable => hasVersion ? $"Update {version} is available." : "An update is available.",
            OuroUpdateState.Installing => "Installing update…",
            OuroUpdateState.ReadyToRelaunch => hasVersion
                ? $"Update {version} is downloaded and ready to install."
                : "The update is downloaded and ready to install.",
            OuroUpdateState.Installed => hasVersion ? $"Updated to {version} on this launch." : "Updated on this launch.",
            OuroUpdateState.Unavailable => "Updates are unavailable.",
            OuroUpdateState.Failed => before switch
            {
                OuroUpdateBefore.Checking => "Couldn't check for updates.",
                OuroUpdateBefore.Installing => hasVersion ? $"Update {version} failed." : "The update failed.",
                OuroUpdateBefore.ReadyToRelaunch => hasVersion ? $"Update {version} failed." : "The update failed.",
                _ => "The update check or install failed."
            },
            _ => "Updates have not been checked yet."
        };
    }

    public static string Support(string warning, string message, string detail)
    {
        if (!string.IsNullOrWhiteSpace(warning)) return warning;
        if (!string.IsNullOrWhiteSpace(message)) return message;
        return detail ?? "";
    }

    public static IReadOnlyList<string> WhatsNew(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        return value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim()).Where(v => v.Length > 0).ToArray();
    }

    public static IReadOnlyList<string> Actions(OuroUpdateState state, string backVersion)
    {
        var result = new List<string>();
        var normalized = Normalize(state);
        if (normalized is OuroUpdateState.NotChecked or OuroUpdateState.Current or OuroUpdateState.Installed or OuroUpdateState.Failed)
            result.Add("check");
        if (normalized == OuroUpdateState.UpdateAvailable)
            result.Add("download");
        if (normalized == OuroUpdateState.ReadyToRelaunch)
            result.Add("relaunch");
        if (!string.IsNullOrWhiteSpace(backVersion) && normalized != OuroUpdateState.Installing)
            result.Add("go-back");
        return result;
    }

    /// <summary>The states that show What's New.</summary>
    public static bool HasWhatsNew(OuroUpdateState state) =>
        Normalize(state) is OuroUpdateState.UpdateAvailable or OuroUpdateState.ReadyToRelaunch or OuroUpdateState.Installed;

    /// <summary>What an agent reads: only what the state has to show, and only the actions the app handles.</summary>
    public static OuroUpdateAgentRead Read(OuroUpdateState state, string current, string version, double? progress, string support,
        string whatsNew, string whatsNewVersion, string backVersion, Func<string, bool> handled)
    {
        var now = Normalize(state);
        var allowed = Actions(now, backVersion).Where(handled).ToArray();
        var changes = HasWhatsNew(now) ? WhatsNew(whatsNew) : [];
        return new OuroUpdateAgentRead(
            now,
            Badge(now),
            OrNull(current),
            now is OuroUpdateState.NotChecked or OuroUpdateState.Current ? null : OrNull(version),
            now == OuroUpdateState.Installing ? progress : null,
            OrNull(support),
            changes,
            changes.Count > 0 ? OrNull(whatsNewVersion) : null,
            allowed.Contains("go-back") ? backVersion : null,
            allowed);
    }

    private static string? OrNull(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    public static OuroUpdatePresentation EffectivePresentation(OuroUpdateState state, OuroUpdatePresentation presentation) =>
        Normalize(state) == OuroUpdateState.Installed ? OuroUpdatePresentation.Inline : presentation;

    /// <summary>How far installing has got, held between 0 and 1; null while nobody knows.</summary>
    public static double? Progress(double? value) =>
        value is { } v && !double.IsNaN(v) ? Math.Clamp(v, 0, 1) : null;

    /// <summary>What fits beside a banner's line without wrapping it. A message of width 0 is one it doesn't have.</summary>
    public static OuroUpdateBannerPlace Banner(double available, double line, double message, double button, double gap)
    {
        if (line + gap + button > available) return OuroUpdateBannerPlace.Under;
        return message == 0 || line + gap + message + gap + button <= available
            ? OuroUpdateBannerPlace.AllBeside
            : OuroUpdateBannerPlace.ButtonBeside;
    }

    public static bool ShouldAnnounce(OuroUpdateState previous, OuroUpdateState next, bool initialized) =>
        initialized && Normalize(previous) != Normalize(next) && Normalize(next) != OuroUpdateState.Installed;

    public static bool IsBusy(OuroUpdateState state) =>
        Normalize(state) is OuroUpdateState.Checking or OuroUpdateState.Installing;

    public static OuroTone BadgeTone(OuroUpdateState state) => Normalize(state) switch
    {
        OuroUpdateState.Current or OuroUpdateState.Installed => OuroTone.Success,
        OuroUpdateState.UpdateAvailable or OuroUpdateState.ReadyToRelaunch => OuroTone.Warning,
        OuroUpdateState.Failed => OuroTone.Destructive,
        _ => OuroTone.Secondary
    };
}

internal sealed class OuroUpdateConfirmationGate
{
    private int reserved;

    public bool TryReserve() => Interlocked.CompareExchange(ref reserved, 1, 0) == 0;
    public void Release() => Interlocked.Exchange(ref reserved, 0);
}

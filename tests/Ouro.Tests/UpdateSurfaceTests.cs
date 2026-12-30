using Xunit;
using Ouro.UI.Windows;

namespace Ouro.Tests;

public class UpdateSurfaceTests
{
    [Fact]
    public void Confirmation_uses_the_app_and_version_and_requires_a_version()
    {
        Assert.Equal("Tandem updated to 1.4", OuroUpdateRules.Confirmation("Tandem", "1.4"));
        Assert.Equal("This app updated to 1.4", OuroUpdateRules.Confirmation("", "1.4"));
        Assert.Null(OuroUpdateRules.Confirmation("Tandem", ""));
        Assert.Null(OuroUpdateRules.Confirmation("Tandem", "  "));
    }

    [Fact]
    public void Confirmation_is_reserved_once_but_can_retry_if_not_shown()
    {
        var gate = new OuroUpdateConfirmationGate();
        Assert.True(gate.TryReserve());
        Assert.False(gate.TryReserve());
        gate.Release();
        Assert.True(gate.TryReserve());
        Assert.False(gate.TryReserve());
    }

    [Fact]
    public void Only_one_window_can_reserve_the_confirmation()
    {
        var gate = new OuroUpdateConfirmationGate();
        var reserved = 0;
        Parallel.For(0, 32, _ => { if (gate.TryReserve()) Interlocked.Increment(ref reserved); });
        Assert.Equal(1, reserved);
    }

    [Fact]
    public void Unknown_state_and_presentation_fail_safe()
    {
        Assert.Equal(OuroUpdateState.NotChecked, OuroUpdateRules.Normalize((OuroUpdateState)999));
        Assert.Equal(OuroUpdatePresentation.Inline, OuroUpdateRules.EffectivePresentation(OuroUpdateState.Installed, OuroUpdatePresentation.Prominent));
    }

    [Fact]
    public void Every_spec_state_has_a_camel_case_state_name()
    {
        Assert.Equal("notChecked", OuroUpdateRules.ToSpecState(OuroUpdateState.NotChecked));
        Assert.Equal("updateAvailable", OuroUpdateRules.ToSpecState(OuroUpdateState.UpdateAvailable));
        Assert.Equal("readyToRelaunch", OuroUpdateRules.ToSpecState(OuroUpdateState.ReadyToRelaunch));
        Assert.Equal(OuroUpdateState.NotChecked, OuroUpdateRules.FromSpecState("other"));
    }

    [Theory]
    [InlineData(OuroUpdateBefore.Checking, "Couldn't check for updates.")]
    [InlineData(OuroUpdateBefore.Installing, "Update 1.4 failed.")]
    [InlineData(OuroUpdateBefore.ReadyToRelaunch, "Update 1.4 failed.")]
    public void Failure_before_state_names_the_failed_phase(OuroUpdateBefore before, string expected)
    {
        Assert.Equal(expected, OuroUpdateRules.Title(OuroUpdateState.Failed, before, "Tandem", "1.4"));
    }

    [Fact]
    public void Unknown_failure_has_no_guessed_phase()
    {
        Assert.Equal("The update check or install failed.", OuroUpdateRules.Title(OuroUpdateState.Failed, null, "Tandem", ""));
        Assert.Equal("The update failed.", OuroUpdateRules.Title(OuroUpdateState.Failed, OuroUpdateBefore.Installing, "Tandem", ""));
    }

    [Fact]
    public void Agent_actions_are_state_gated_and_back_is_excluded_while_installing()
    {
        Assert.Equal(["check"], OuroUpdateRules.Actions(OuroUpdateState.Current, ""));
        Assert.Equal(["check", "go-back"], OuroUpdateRules.Actions(OuroUpdateState.Current, "1.3"));
        Assert.Equal(["download"], OuroUpdateRules.Actions(OuroUpdateState.UpdateAvailable, ""));
        Assert.Equal(["relaunch"], OuroUpdateRules.Actions(OuroUpdateState.ReadyToRelaunch, ""));
        Assert.Equal(["check"], OuroUpdateRules.Actions(OuroUpdateState.Failed, ""));
        Assert.DoesNotContain("go-back", OuroUpdateRules.Actions(OuroUpdateState.Installing, "1.3"));
        Assert.DoesNotContain("relaunch", OuroUpdateRules.Actions(OuroUpdateState.UpdateAvailable, ""));
    }

    private static OuroUpdateAgentRead Read(OuroUpdateState state, string whatsNew = "Faster.", params string[] handled) =>
        OuroUpdateRules.Read(state, "1.3", "1.4", 0.4, "", whatsNew, "1.4", "1.2", a => handled.Contains(a));

    [Theory]
    [InlineData(OuroUpdateState.NotChecked, false, false)]
    [InlineData(OuroUpdateState.Current, false, false)]
    [InlineData(OuroUpdateState.Checking, true, false)]
    [InlineData(OuroUpdateState.Installing, true, false)]
    [InlineData(OuroUpdateState.UpdateAvailable, true, true)]
    [InlineData(OuroUpdateState.Installed, true, true)]
    public void An_agent_reads_the_version_and_whats_new_only_where_a_person_does(OuroUpdateState state, bool version, bool whatsNew)
    {
        var read = Read(state);
        Assert.Equal(version ? "1.4" : null, read.Version);
        Assert.Equal(whatsNew ? "1.4" : null, read.WhatsNewVersion);
        Assert.Equal(whatsNew, read.WhatsNew.Count > 0);
        Assert.Null(Read(state, whatsNew: "").WhatsNewVersion);
    }

    [Fact]
    public void An_agent_reads_a_version_to_go_back_to_only_when_it_can()
    {
        Assert.Equal("1.2", Read(OuroUpdateState.Current, handled: "go-back").Back);
        Assert.Null(Read(OuroUpdateState.Current).Back);
        Assert.Null(Read(OuroUpdateState.Installing, handled: "go-back").Back);
        Assert.Equal(["check"], Read(OuroUpdateState.Current, handled: "check").Actions);
    }

    [Fact]
    public void Whats_new_is_one_change_per_nonempty_line()
    {
        Assert.Equal(["Search finds a chat.", "It is faster."], OuroUpdateRules.WhatsNew("Search finds a chat.\r\nIt is faster.\n"));
    }

    [Fact]
    public void Warning_replaces_message_and_detail()
    {
        Assert.Equal("Disk is full.", OuroUpdateRules.Support("Disk is full.", "offline", "more"));
        Assert.Equal("offline", OuroUpdateRules.Support("", "offline", "more"));
        Assert.Equal("more", OuroUpdateRules.Support("", "", "more"));
    }

    [Fact]
    public void Live_region_never_announces_on_mount_or_installed()
    {
        Assert.False(OuroUpdateRules.ShouldAnnounce(OuroUpdateState.NotChecked, OuroUpdateState.NotChecked, false));
        Assert.False(OuroUpdateRules.ShouldAnnounce(OuroUpdateState.Current, OuroUpdateState.Installed, true));
        Assert.True(OuroUpdateRules.ShouldAnnounce(OuroUpdateState.Current, OuroUpdateState.UpdateAvailable, true));
    }

    private static readonly OuroSurfacePaint Page = new(0xFFFFFFFF, 0xFFFFFFFF, 0xFF111111, 0xFF555555, 0xFF555555, 0xFFE5E5E5, 0xFF888888, 0xFF000000, 0xFFB00020, 0xFF111111, 0xFFFFFFFF);
    private static readonly OuroUpdateSource Theme = new(0xFFFAFAFA, 0xFF101010, 0xFF111111, 0xFFF5C542, 0xFF22C55E, 0xFFDC2626);

    [Theory]
    [InlineData(OuroUpdateState.UpdateAvailable, true)]
    [InlineData(OuroUpdateState.Failed, true)]
    [InlineData(OuroUpdateState.Current, false)]
    [InlineData(OuroUpdateState.Checking, false)]
    public void Banner_washes_only_what_needs_action_and_stays_readable(OuroUpdateState state, bool washed)
    {
        var paint = OuroPaint.Update(Page, Theme, state, banner: true, warning: false, systemColors: false);

        Assert.Equal(washed, paint.Surface != Theme.Card);
        Assert.True(OuroPaint.Contrast(paint.Words, paint.Surface) >= OuroPaint.MinContrast);
        Assert.True(OuroPaint.Contrast(paint.Description, paint.Surface) >= OuroPaint.MinContrast);
        Assert.True(OuroPaint.Contrast(paint.Quiet, paint.Surface) >= OuroPaint.MinContrast);
        Assert.True(OuroPaint.Contrast(paint.Dot, paint.Surface) >= OuroPaint.GraphicContrast);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(double.NaN, null)]
    [InlineData(-0.1, 0.0)]
    [InlineData(0.4, 0.4)]
    [InlineData(1.0000001, 1.0)]
    public void Progress_is_held_between_none_and_all(double? given, double? shown) =>
        Assert.Equal(shown, OuroUpdateRules.Progress(given));

    [Theory]
    [InlineData(400, 0, OuroUpdateBannerPlace.AllBeside)]
    [InlineData(332, 0, OuroUpdateBannerPlace.AllBeside)]
    [InlineData(331, 0, OuroUpdateBannerPlace.Under)]
    [InlineData(444, 100, OuroUpdateBannerPlace.AllBeside)]
    [InlineData(443, 100, OuroUpdateBannerPlace.ButtonBeside)]
    [InlineData(331, 100, OuroUpdateBannerPlace.Under)]
    [InlineData(0, 0, OuroUpdateBannerPlace.Under)]
    public void Banner_puts_beside_its_line_only_what_fits(double available, double message, OuroUpdateBannerPlace expected) =>
        Assert.Equal(expected, OuroUpdateRules.Banner(available, line: 180, message, button: 140, gap: 12));

    [Fact]
    public void Contrast_theme_draws_only_the_system_colours()
    {
        var paint = OuroPaint.Update(Page, Theme, OuroUpdateState.Failed, banner: true, warning: true, systemColors: true);

        Assert.Equal(new OuroUpdatePaint(Page.Behind, Page.Text, Page.Text, Page.Text, Page.Text, Page.Checked, Page.Behind, Page.Text, Page.Text), paint);
    }
}

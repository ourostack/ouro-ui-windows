using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

public class ListTests
{
    [Fact]
    public void An_ordered_row_says_its_place_counting_from_one()
    {
        Assert.Equal("Lemon orzo, 2 of 3", OuroListRules.RowName("Lemon orzo", 1, 3, true));
        Assert.Equal("Lemon orzo", OuroListRules.RowName("Lemon orzo", 1, 3, false));
    }

    [Theory]
    [InlineData(OuroItemGroupVariant.Divided, 0, false)]
    [InlineData(OuroItemGroupVariant.Divided, 1, true)]
    [InlineData(OuroItemGroupVariant.Outline, 2, true)]
    [InlineData(OuroItemGroupVariant.Plain, 2, false)]
    public void A_line_sits_between_rows_except_in_the_plain_variant(OuroItemGroupVariant variant, int index, bool line) =>
        Assert.Equal(line, OuroListRules.LineAbove(variant, index));

    [Theory]
    [InlineData(OuroItemGroupVariant.Divided, 1, false, false, true)]
    [InlineData(OuroItemGroupVariant.Divided, 1, true, false, false)]
    [InlineData(OuroItemGroupVariant.Divided, 2, false, true, false)]
    [InlineData(OuroItemGroupVariant.Outline, 2, false, false, true)]
    [InlineData(OuroItemGroupVariant.Plain, 2, false, false, false)]
    public void Filled_rows_have_no_line_above_or_below(OuroItemGroupVariant variant, int index, bool filled, bool aboveFilled, bool line) =>
        Assert.Equal(line, OuroListRules.LineAbove(variant, index, filled, aboveFilled));

    [Theory]
    [InlineData(-239, 0, 2, OuroSwipeRelease.Open)]
    [InlineData(-240, 0, 2, OuroSwipeRelease.Run)]
    [InlineData(240, 0, 1, OuroSwipeRelease.Run)]
    [InlineData(-300, -1, 2, OuroSwipeRelease.Run)]
    [InlineData(-300, 0.05, 2, OuroSwipeRelease.Run)]
    [InlineData(-300, 1, 2, OuroSwipeRelease.Close)]
    [InlineData(-300, 0, 0, OuroSwipeRelease.Close)]
    [InlineData(-80, 0, 2, OuroSwipeRelease.Close)]
    [InlineData(-81, 0, 2, OuroSwipeRelease.Open)]
    [InlineData(-20, -0.11, 2, OuroSwipeRelease.Open)]
    [InlineData(-150, 0.11, 2, OuroSwipeRelease.Close)]
    [InlineData(20, 0.5, 2, OuroSwipeRelease.Open)]
    public void A_swipe_past_60_percent_runs_the_first_action_and_a_shorter_one_opens_or_closes(double place, double speed, int actions, OuroSwipeRelease release) =>
        Assert.Equal(release, OuroSwipeRules.Release(place, speed, 400, 160, actions));

    [Theory]
    [InlineData(-160, -163, OuroSwipeRelease.Open)]
    [InlineData(-160, -199, OuroSwipeRelease.Open)]
    [InlineData(-160, -200, OuroSwipeRelease.Run)]
    [InlineData(0, -160, OuroSwipeRelease.Run)]
    [InlineData(160, -160, OuroSwipeRelease.Run)]
    public void A_row_already_open_past_60_percent_runs_its_first_action_only_when_dragged_further(double taken, double place, OuroSwipeRelease release) =>
        Assert.Equal(release, OuroSwipeRules.Release(place, 0, 260, 160, 2, taken));

    [Fact]
    public void Actions_wider_than_the_row_leave_part_of_it_in_view()
    {
        Assert.Equal(160, OuroSwipeRules.Opening(160, 400));
        Assert.Equal(156, OuroSwipeRules.Opening(400, 200));
        Assert.Equal(0, OuroSwipeRules.Opening(160, 20));
        Assert.True(OuroListRules.SwipeCommits(2));
        Assert.False(OuroListRules.SwipeCommits(0));
    }

    [Fact]
    public void A_swiped_row_follows_the_finger_and_resists_where_there_is_nothing()
    {
        Assert.Equal(-250, OuroSwipeRules.Follow(-250, 400, true));
        Assert.InRange(OuroSwipeRules.Follow(-500, 400, true), -455, -401);
        Assert.InRange(OuroSwipeRules.Follow(100, 400, false), 1, 55);
        Assert.Equal(0, OuroSwipeRules.Follow(100, 0, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_released_row_starts_where_it_was_let_go_and_rests_where_it_should(bool flick)
    {
        var start = OuroSwipeRules.Spring(-120, -160, -0.5, 0, flick);
        Assert.Equal(-120, start.Place, 6);
        Assert.Equal(-0.5, start.Speed, 6);
        Assert.False(OuroSwipeRules.AtRest(start.Place, -160, start.Speed));
        var end = OuroSwipeRules.Spring(-120, -160, -0.5, 1000, flick);
        Assert.True(OuroSwipeRules.AtRest(end.Place, -160, end.Speed));
    }

    [Theory]
    [InlineData(1, 4, 1)]
    [InlineData(4, 4, 3)]
    [InlineData(0, 0, -1)]
    public void Focus_goes_to_the_row_that_took_the_place_or_the_one_before_when_it_was_last(int removed, int count, int next) =>
        Assert.Equal(next, OuroListRules.FocusAfterRemoval(removed, count));

    [Fact]
    public void Actions_are_the_trimmed_labels_in_order()
    {
        Assert.Equal(["Delete", "Archive"], OuroListRules.Actions(" Delete , Archive,, "));
        Assert.Empty(OuroListRules.Actions(null));
    }

    [Fact]
    public void The_actions_button_is_named_by_the_app_or_by_the_row()
    {
        Assert.Equal("Actions for Lunch plans", OuroListRules.ActionsButtonName("Lunch plans", null));
        Assert.Equal("Actions for Lunch plans", OuroListRules.ActionsButtonName("Lunch plans", ""));
        Assert.Equal("More for lunch", OuroListRules.ActionsButtonName("Lunch plans", "More for lunch"));
    }

    [Theory]
    [InlineData(2, 5, OuroMove.Up, 1)]
    [InlineData(0, 5, OuroMove.Up, 0)]
    [InlineData(2, 5, OuroMove.Down, 3)]
    [InlineData(4, 5, OuroMove.Down, 4)]
    [InlineData(3, 5, OuroMove.Top, 0)]
    [InlineData(1, 5, OuroMove.Bottom, 4)]
    [InlineData(0, 0, OuroMove.Bottom, 0)]
    public void A_move_lands_in_place_and_stops_at_the_ends(int from, int count, OuroMove move, int to) => Assert.Equal(to, OuroListRules.MoveTarget(from, count, move));

    [Fact]
    public void A_reason_alone_locks_the_order_and_names_each_handle()
    {
        Assert.False(OuroListRules.Locked(false, null));
        Assert.True(OuroListRules.Locked(true, null));
        Assert.True(OuroListRules.Locked(false, "Sorted by date"));
        Assert.Equal("Reorder Intro", OuroListRules.HandleName("Intro", null));
        Assert.Equal("Reorder Intro, Sorted by date", OuroListRules.HandleName("Intro", "Sorted by date"));
        Assert.Equal("Position 2 of 5", OuroListRules.Position(1, 5));
    }

    [Fact]
    public void A_conversation_is_named_by_title_unread_time_preview_and_current_in_that_order()
    {
        Assert.Equal("Ari, Unread, 9:41, Lunch at noon?", OuroListRules.ConversationName("Ari", true, null, "9:41", "Lunch at noon?", false));
        Assert.Equal("Sam, Mon, Notes from Monday, current", OuroListRules.ConversationName("Sam", false, null, "Mon", "Notes from Monday", true));
        Assert.Equal("Sam, New", OuroListRules.ConversationName("Sam", true, "New", "", null, false));
        Assert.Equal("More options for Ari", OuroListRules.MoreName("Ari", null));
        Assert.Equal("More about Ari", OuroListRules.MoreName("Ari", "More about"));
        Assert.Equal("Nothing here yet", OuroListRules.EmptyText(""));
        Assert.Equal("No conversations yet", OuroListRules.EmptyText("No conversations yet"));
    }
}

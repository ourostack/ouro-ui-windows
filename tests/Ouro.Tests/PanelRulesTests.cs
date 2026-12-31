using Ouro.Actions;
using Ouro.UI.Windows;
using OuroShop.Actions;
using Xunit;

namespace Ouro.Tests;

public class PanelRulesTests
{
    [Theory]
    [InlineData(OuroDialogSize.Small, 384)]
    [InlineData(OuroDialogSize.Medium, 448)]
    [InlineData(OuroDialogSize.Large, 512)]
    [InlineData(OuroDialogSize.ExtraLarge, 672)]
    [InlineData(OuroDialogSize.Auto, 512)]
    public void ADialogsWidthFollowsItsSize(OuroDialogSize size, double width) => Assert.Equal(width, OuroPanelRules.MaxWidth(size));

    [Fact]
    public void FullHasNoMaximum() => Assert.True(double.IsPositiveInfinity(OuroPanelRules.MaxWidth(OuroDialogSize.Full)));

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void OutsidePressDefaultsToModal(bool? asked, bool modal, bool closes) => Assert.Equal(closes, OuroPanelRules.ClosesOnOutsidePress(asked, modal));

    [Fact]
    public void AnOutsidePressNeverClosesAPanelThatIgnoresIt()
    {
        Assert.False(OuroPanelRules.MayClose(OuroCloseReason.OutsidePress, false));
        Assert.True(OuroPanelRules.MayClose(OuroCloseReason.OutsidePress, true));
        Assert.True(OuroPanelRules.MayClose(OuroCloseReason.Escape, false));
        Assert.True(OuroPanelRules.MayClose(OuroCloseReason.Button, false));
        Assert.True(OuroPanelRules.MayClose(OuroCloseReason.Drag, false));
    }

    [Theory]
    [InlineData(OuroSheetSide.Bottom, 0, 80, true)]
    [InlineData(OuroSheetSide.Top, 0, -80, true)]
    [InlineData(OuroSheetSide.Left, -80, 0, true)]
    [InlineData(OuroSheetSide.Right, 80, 0, true)]
    [InlineData(OuroSheetSide.Bottom, 0, -100, false)]
    [InlineData(OuroSheetSide.Top, 0, 100, false)]
    [InlineData(OuroSheetSide.Left, 100, 0, false)]
    [InlineData(OuroSheetSide.Right, -100, 0, false)]
    [InlineData(OuroSheetSide.Bottom, 0, 79, false)]
    [InlineData(OuroSheetSide.Bottom, 100, 80, false)]
    public void SheetDragsDismissTowardTheirEdge(OuroSheetSide side, double x, double y, bool dismisses) =>
        Assert.Equal(dismisses, OuroPanelRules.SheetDragDismisses(side, x, y, 400));

    [Theory]
    [InlineData(OuroSheetSide.Bottom, 50, 0, true)]
    [InlineData(OuroSheetSide.Bottom, 0, 20, false)]
    [InlineData(OuroSheetSide.Top, 0, 100, true)]
    [InlineData(OuroSheetSide.Top, 50, 80, false)]
    [InlineData(OuroSheetSide.Right, 0, 50, true)]
    [InlineData(OuroSheetSide.Right, 20, 0, false)]
    [InlineData(OuroSheetSide.Left, 100, 0, true)]
    [InlineData(OuroSheetSide.Left, 80, 50, false)]
    public void ScrollingContentLetsTheSheetMoveOnceItHasNoMoreToShow(OuroSheetSide side, double left, double top, bool atEdge) =>
        Assert.Equal(atEdge, OuroPanelRules.SheetScrollIsAtEdge(side, left, 100, top, 100));

    [Theory]
    [InlineData(-40, 0, true)]
    [InlineData(40, 0, false)]
    [InlineData(40, 50, true)]
    [InlineData(-40, 100, false)]
    [InlineData(-9, 0, false)]
    [InlineData(9, 50, false)]
    public void AFingerOnAControlScrollsOnlyWhereThereIsMoreToShow(double moved, double offset, bool takes) =>
        Assert.Equal(takes, OuroPanelRules.SheetScrollTakes(moved, offset, 100, OuroPanelRules.SheetDragSlop(true)));

    [Fact]
    public void SmallSheetsNeedOnlyAQuarterOfTheirExtent()
    {
        Assert.False(OuroPanelRules.SheetDragDismisses(OuroSheetSide.Bottom, 0, 24, 100));
        Assert.True(OuroPanelRules.SheetDragDismisses(OuroSheetSide.Bottom, 0, 25, 100));
        Assert.False(OuroPanelRules.SheetShowsPulledOut(39, 400));
        Assert.True(OuroPanelRules.SheetShowsPulledOut(40, 400));
        Assert.True(OuroPanelRules.SheetShowsPulledOut(13, 100));
        Assert.False(OuroPanelRules.SheetDragDismisses(OuroSheetSide.Bottom, 0, 100, 0));
    }

    [Fact]
    public void AConfirmDialogAsksTheActionsConfirmText()
    {
        var share = OuroActions.Catalog.Find("share_shopping_list")!;
        Assert.Equal("Share your shopping list with someone in your household.", OuroPanelRules.Question(OuroActions.Catalog.ConfirmText(share), "ignored"));
        Assert.Equal("Sure?", OuroPanelRules.Question(null, "Sure?"));
    }
}

using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using Xunit;

namespace Ouro.Tests;

/// <summary>When a page asks for more by itself, and when it says something is shown (src/Ouro.UI.Windows/OuroScreenMore.cs).</summary>
public class ScreenMoreTests
{
    private static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog(JsonNode.Parse("""{"App.Sheet":{"description":"A sheet.","props":{"title":{"type":{"kind":"string"},"description":"Its title.","required":true}},"namedBy":"title","covers":true}}""")!.AsObject());

    private static OuroScreenMore Near(string? last = "a")
    {
        var more = new OuroScreenMore();
        more.Set("near", last);
        return more;
    }

    [Theory]
    [InlineData("a")]
    [InlineData(null)]
    public void AsksByItselfOnceForALastRow(string? last)
    {
        var more = Near(last);
        Assert.True(more.Start(itself: true));
        Assert.False(more.Start(itself: true));
        more.Set("loading", last);
        more.End(counted: true, itself: true);
        more.Set("near", last);
        Assert.False(more.MayAsk);
        Assert.True(more.Start(itself: false));
        more.End(counted: true, itself: false);
        more.Set("near", "b");
        Assert.True(more.MayAsk);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("press")]
    public void MayAskAgainForTheSameRowAfterItStoppedAsking(string between)
    {
        var more = Near();
        more.Start(itself: true);
        more.End(counted: true, itself: true);
        more.Set(between, "a");
        Assert.False(more.MayAsk);
        more.Set("near", "a");
        Assert.True(more.MayAsk);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusedAskWaitsForATreeNewerThanIt(bool treeFirst)
    {
        var more = Near();
        more.Start(itself: true);
        if (treeFirst) more.Set("near", "a");
        more.End(counted: false, itself: true);
        Assert.Equal(treeFirst, more.MayAsk);
        more.Set("near", "a");
        Assert.True(more.MayAsk);
    }

    [Fact]
    public void TheButtonDoesNothingWhileMoreIsOnItsWay()
    {
        var more = Near();
        more.Set("loading", "a");
        Assert.True(more.Busy);
        Assert.False(more.Start(itself: false));
        more.Set("none", "a");
        Assert.False(more.Start(itself: false));
    }

    [Theory]
    [InlineData("""{"id":"a","component":"Text","props":{},"children":[]}""", "a")]
    [InlineData("""{"id":"s","component":"Stack","props":{},"children":[{"id":"c","component":"Screen.Centered","props":{},"children":[{"id":"a","component":"Text","props":{},"children":[]}]}]}""", "a")]
    [InlineData("""{"id":"s","component":"Stack","props":{},"children":[]}""", "s")]
    [InlineData("""{"id":"l","component":"List","props":{},"children":[{"id":"a","component":"Text","props":{},"children":[]}]}""", "l")]
    [InlineData("""{"id":"s","component":"Stack","props":{},"children":[{"id":"x","component":"App.Sheet","props":{},"children":[]}]}""", "s")]
    [InlineData(null, null)]
    public void TheLastRowIsNeverTheFooterOrWhatCovers(string? row, string? last)
    {
        var page = JsonNode.Parse("""{"id":"p","component":"Screen.Page","props":{"footer":["f"]},"children":[{"id":"f","component":"Text","props":{},"children":[]}]}""")!.AsObject();
        if (row is not null) page["children"]!.AsArray().Insert(0, JsonNode.Parse(row));
        Assert.Equal(last, OuroScreenMore.LastRow(page, Catalog));
    }

    [Fact]
    public void ShownIsSaidOnceForAnAskAndAgainOnlyWhenRefused()
    {
        var show = new OuroScreenShow();
        show.Set("a");
        Assert.True(show.Waits);
        var ask = show.Say();
        show.Set("a");
        Assert.False(show.Waits || show.SayAgain);
        show.Said(ask, counted: false);
        Assert.True(show.SayAgain);
        show.Said(show.Say(), counted: false);
        Assert.False(show.SayAgain);
        show.Set("a");
        Assert.True(show.SayAgain);
        show.Said(show.Say(), counted: true);
        show.Set("a");
        Assert.False(show.Waits || show.SayAgain);
        show.Set("");
        show.Set("a");
        Assert.True(show.Waits);
    }
}

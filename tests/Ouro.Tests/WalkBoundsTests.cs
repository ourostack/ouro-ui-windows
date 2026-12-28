using OuroShop.Walk;
using Xunit;

namespace Ouro.Tests;

public class WalkBoundsTests
{
    [Theory]
    [InlineData(0, 0, 10, 10, false, true)]
    [InlineData(-20, -10, 10, 10, false, true)]
    [InlineData(0, 0, 10, 10, true, false)]
    [InlineData(0, 0, 0, 10, false, false)]
    [InlineData(0, 0, 10, -1, false, false)]
    [InlineData(double.PositiveInfinity, 0, 10, 10, false, false)]
    [InlineData(0, double.NaN, 10, 10, false, false)]
    [InlineData(0, 0, double.NegativeInfinity, 10, false, false)]
    [InlineData(double.MaxValue, 0, double.MaxValue, 10, false, false)]
    public void Bounds_must_be_visible_finite_and_nonempty(double x, double y, double width, double height, bool offscreen, bool expected) =>
        Assert.Equal(expected, Bounds.Usable(x, y, width, height, offscreen));
}

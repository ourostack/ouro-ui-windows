using OuroShop.Walk;
using Xunit;

namespace Ouro.Tests;

public class PaceTests
{
    [Theory]
    [InlineData(null, 20, 40, 60, 80, 100, 120, 140, 160, 180, 200, 201)]
    [InlineData(null, 20, 40, 95, 95, 100, 120, 140, 160, 180, 215, 216)]
    [InlineData("it waited 150 ms before move 3", 20, 40, 190, 190, 190, 190, 190, 190, 190, 200, 201)]
    [InlineData("it took 350 ms", 20, 40, 60, 80, 100, 120, 140, 160, 180, 200, 350)]
    [InlineData("it waited 105 ms before it lifted", 10, 20, 40, 60, 80, 100, 120, 140, 160, 180, 285)]
    [InlineData("it waited 100 ms before it lifted", 20, 40, 60, 80, 100, 120, 140, 160, 180, 200, 300)]
    [InlineData("it waited 100 ms before move 2", 20, 120, 120, 120, 120, 120, 220, 220, 220, 220, 221)]
    [InlineData("it took 321 ms", 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 321)]
    public void ADragIsTheCasesOnlyAtItsPace(string? late, params int[] sent)
    {
        var said = Pace.Late([.. sent.Select(ms => (long)ms)], 200);
        if (late is null) Assert.Null(said);
        else Assert.StartsWith(late, said);
    }
}

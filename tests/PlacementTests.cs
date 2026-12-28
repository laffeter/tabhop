using Tabhop.Core;
using Xunit;

public class PlacementTests
{
    // Opened at 300-700 on a screen that is 1000 high, with a margin of 30.
    private static Placement Grown(double wanted) => new Placement { Top = 300, Height = 400 }.Grow(wanted, 0, 1000);

    [Theory]
    [InlineData(200, 300, 400)] // fits already: stays as it was opened
    [InlineData(500, 300, 500)] // room below: the top stays
    [InlineData(800, 170, 800)] // not enough room below: moves up just enough
    [InlineData(5000, 30, 940)] // more than the screen: fills it, the rest scrolls
    public void Grows_down_first_then_up(double wanted, double top, double height)
    {
        var grown = Grown(wanted);
        Assert.Equal(top, grown.Top, 3);
        Assert.Equal(height, grown.Height, 3);
    }

    [Fact]
    public void Works_on_a_screen_above_the_main_one()
    {
        var grown = new Placement { Top = -700, Height = 400 }.Grow(5000, -1000, 0);
        Assert.Equal(-970, grown.Top, 3);
        Assert.Equal(940, grown.Height, 3);
    }
}

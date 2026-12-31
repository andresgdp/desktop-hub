using GameHub.Core;

namespace GameHub.Tests;

public class LegibleTests
{
    [Fact]
    public void Contrast_is_the_one_of_the_guides()
    {
        Assert.Equal(21, Legible.Contrast(1, 0), 3);
        Assert.Equal(1, Legible.Contrast(0.4, 0.4), 3);
    }

    [Theory]
    [InlineData(0.05)] [InlineData(0.24)]
    public void A_board_can_be_read_over_any_pane(double dark)
    {
        for (var pane = 0.0; pane <= 1; pane += 0.05)
        {
            var sheet = Legible.Sheet(pane, dark);
            var behind = pane * (1 - sheet) + dark * sheet;
            Assert.True(Legible.Contrast(1, 0.8, behind) >= 4.5, $"{pane:0.00}: {Legible.Contrast(1, 0.8, behind):0.0}");
            // A button on the sheet is a little lighter than it.
            Assert.True(Legible.Contrast(1, 0.8, behind + (1 - behind) * 0.12) >= 4.5, $"button over {pane:0.00}");
        }
    }

    [Fact]
    public void The_ink_of_a_pane_is_always_the_one_that_can_be_read()
    {
        for (var pane = 0.0; pane <= 1; pane += 0.01)
            foreach (var now in new[] { true, false })
                Assert.True(Legible.Contrast(Legible.DarkInk(pane, now) ? 0.05 : 1, pane) >= 4, $"{pane:0.00}");
    }

    [Fact]
    public void Glass_with_the_colour_of_the_wallpaper_does_not_keep_turning()
    {
        Assert.True(Legible.PaleGlass(0.65, null));
        Assert.False(Legible.PaleGlass(0.55, null));
        // A moving wallpaper goes a little to one side and the other.
        foreach (var behind in new[] { 0.52, 0.6, 0.68 }) foreach (var now in new[] { true, false }) Assert.Equal(now, Legible.PaleGlass(behind, now));
        Assert.True(Legible.PaleGlass(0.85, false));
        Assert.False(Legible.PaleGlass(0.3, true));
    }
}

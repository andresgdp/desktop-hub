using GameHub.Core;

namespace GameHub.Tests;

public class FogTests
{
    [Fact]
    public void FogKeepsWhatTheUserChoseAboutColourShapeAndMovement()
    {
        var clear = new GlassConfig { Tint = 12, Round = 40, Color = GlassColor.Custom, Custom = "#2B3A55", Motion = GlassMotion.Calm };
        var fog = clear.Foggy();
        Assert.True(clear.TooClear);
        Assert.False(fog.TooClear);
        Assert.Equal((12d, 40d, GlassColor.Custom, "#2B3A55", GlassMotion.Calm), (fog.Tint, fog.Round, fog.Color, fog.Custom, fog.Motion));
        // The choice itself is still there for when the bar goes back behind the windows.
        Assert.Equal(("claro", 0d), (clear.Style, clear.Blur));
    }

    [Theory]
    [InlineData("claro", true), InlineData("prisma", true), InlineData("niebla", false), InlineData("humo", false), InlineData("solido", false)]
    public void OnlyTransparentStylesTurnIntoFog(string style, bool turns)
    {
        var glass = new GlassConfig();
        glass.Apply(style);
        Assert.Equal(turns, glass.TooClear);
    }
}

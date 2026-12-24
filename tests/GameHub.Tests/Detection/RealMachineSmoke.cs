using GameHub.Core.Detection;
using Xunit.Abstractions;

namespace GameHub.Tests.Detection;

public class RealMachineSmoke(ITestOutputHelper output)
{
    private const string GamesFolder = @"C:\Users\Windows 10\Desktop\Juegos";

    [RealMachineFact]
    public void ScansThisMachine()
    {
        var result = new LibraryScanner().Scan(LibraryScanner.DefaultPaths(GamesFolder));

        output.WriteLine("id | title | platform | state | utility | cover");
        foreach (var game in result.Games)
        {
            output.WriteLine(
                $"{game.Id} | {game.Title} | {game.Platform} | {game.State} | {game.IsUtility} | {game.Artwork.Cover is not null}");
        }
        var steam = result.Games.Where(g => g.Platform == GameHub.Core.GamePlatform.Steam).ToList();
        output.WriteLine($"Steam: {steam.Count(g => g.PlatformMinutes is not null)} with playtime, "
            + $"{steam.Count(g => g.PlatformLastPlayed is not null)} with last played, "
            + $"{steam.Count(g => g.Artwork.Hero is not null)} with hero, {steam.Count(g => g.Artwork.Logo is not null)} with logo");
        foreach (var error in result.Errors) output.WriteLine("ERROR " + error);

        Assert.Empty(result.Errors);
        Assert.NotEmpty(result.Games);
    }

    private sealed class RealMachineFactAttribute : FactAttribute
    {
        public RealMachineFactAttribute()
        {
            if (!Directory.Exists(GamesFolder)) Skip = "Real games folder not present.";
        }
    }
}

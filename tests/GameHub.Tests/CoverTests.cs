using System.Text.Json;
using GameHub.Core;

namespace GameHub.Tests;

public class CoverTests
{
    [Theory]
    [InlineData("VALORANT", "Valorant", true)]
    [InlineData("Minecraft: Java Edition for PC", "Minecraft Java Edition", true)]
    [InlineData("ELDEN RING™", "Elden Ring", true)]
    [InlineData("ELDEN RING NIGHTREIGN", "Elden Ring", false)]
    [InlineData("Mafia II", "Mafia", false)]
    [InlineData("PC", "", false)]
    public void Only_the_same_title_counts_as_the_same_game(string found, string wanted, bool same) =>
        Assert.Equal(same, OnlineArtwork.SameGame(found, wanted));

    [Fact]
    public void Posters_are_read_wherever_the_store_puts_them()
    {
        const string json = """
            [{"Payload":{"Cards":[
              {"Title":"VALORANT","Images":[{"ImageType":"logo","Url":"https://x/logo"},{"ImageType":"poster","Url":"//store-images.example/a?h=1"}]},
              {"Title":"VALORANT","Images":[{"ImageType":"Poster","Url":"https://store-images.example/a"}]},
              {"Title":"Other","Images":[{"ImageType":"Poster","Url":"https://store-images.example/b"}]},
              {"Title":"No poster","Images":[{"ImageType":"tile","Url":"https://x/t"}]},
              {"Title":null,"Images":[]}
            ]}}]
            """;
        using var document = JsonDocument.Parse(json);
        var covers = OnlineArtwork.MicrosoftCovers(document.RootElement, "Valorant");
        Assert.Equal(["VALORANT", "Other"], covers.Select(c => c.Title));
        Assert.StartsWith("https://store-images.example/a?w=", covers[0].Url);
        Assert.True(covers[0].Exact);
        Assert.False(covers[1].Exact);
    }
}

public class ItemOrderTests
{
    [Fact]
    public void Broken_shortcuts_go_last_unless_pinned()
    {
        var section = new HubSection { Id = "s", Name = "S" };
        HubItem Item(string title, bool missing, bool pinned = false) => new() { Id = title, Title = title, SectionId = "s", Path = $@"C:\{title}.lnk", Missing = missing, Pinned = pinned };
        var order = ItemLibrary.InSection([Item("a", true), Item("b", false), Item("c", true, pinned: true), Item("d", false)], section);
        Assert.Equal(["c", "b", "d", "a"], order.Select(i => i.Title));
    }
}

using GameHub.Core;

namespace GameHub.Tests;

public class BoardFitTests
{
    private static readonly Area Board = new(14, 14, 792, 360);

    [Fact]
    public void A_card_close_to_another_keeps_the_same_distance_and_line()
    {
        Area[] others = [new(18, 18, 210, 100)];
        var (x, y, lineX, lineY) = BoardFit.Snap(new Area(243, 20, 210, 80), others, 820);
        Assert.Equal((244.0, 18.0), (x, y));
        Assert.NotNull(lineX);
        Assert.NotNull(lineY);
        Assert.Equal((300.0, 60.0), (BoardFit.Snap(new Area(300, 60, 210, 80), others, 820).X, BoardFit.Snap(new Area(300, 60, 210, 80), others, 820).Y));
    }

    [Fact]
    public void The_next_card_takes_the_exact_size_of_the_hole_left()
    {
        // Two columns taken and a hole between them.
        Area[] others = [new(14, 14, 282, 360), new(524, 14, 282, 360)];
        var place = BoardFit.Fit(others, Board, _ => 90, 14, 14)!.Value;
        Assert.Equal((312.0, 14.0, 196.0), (place.X, place.Y, place.Width));
    }

    [Fact]
    public void A_long_text_gets_a_wider_card_when_it_is_too_tall()
    {
        // Only a strip of 100 is left at the bottom.
        Area[] others = [new(14, 14, 792, 246)];
        var place = BoardFit.Fit(others, Board, width => 29000 / width, 14, 276)!.Value;
        Assert.True(place.Width >= 300 && place.Bottom <= 374.5 && place.Y == 276);
    }

    [Fact]
    public void Cards_never_overlap_and_a_full_board_says_so()
    {
        var cards = new List<Area>();
        while (BoardFit.Fit(cards, Board, _ => 80, 14, 14) is { } next && cards.Count < 50)
        {
            Assert.DoesNotContain(cards, c => c.Touches(next, BoardFit.Gap - 0.1));
            Assert.True(next.X >= 14 && next.Right <= 806.1 && next.Bottom <= 374.1);
            cards.Add(next);
        }
        Assert.InRange(cards.Count, 9, 20);
    }
}

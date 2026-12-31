namespace GameHub.Core;

public readonly record struct Area(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool Touches(Area o, double gap = 0) => X < o.Right + gap && o.X < Right + gap && Y < o.Bottom + gap && o.Y < Bottom + gap;
}

/// <summary>Keeps the cards of a board tidy: the same distance between all of them and with the sides.</summary>
public static class BoardFit
{
    /// <summary>Between the cards, and between them and the sides.</summary>
    public const double Gap = 16, Side = 18, Reach = 10, Least = 150, Most = 460, Usual = 210;

    /// <summary>
    /// Where a card that is being moved goes. Close enough to a side of the board, or in line with or beside another
    /// card, it takes that exact place; otherwise it stays where the hand leaves it.
    /// </summary>
    /// <returns>Also the lines it was drawn to, to show them.</returns>
    public static (double X, double Y, double? LineX, double? LineY) Snap(Area card, IReadOnlyList<Area> others, double wide)
    {
        List<(double At, double Line)> across = [(Side, Side), (wide - Side - card.Width, wide - Side)], down = [(Side, Side)];
        foreach (var o in others)
        {
            // Only what is near counts, or every card would pull at all the others.
            if (card.Y < o.Bottom + 160 && o.Y < card.Bottom + 160)
                across.AddRange([(o.X, o.X), (o.Right - card.Width, o.Right), (o.Right + Gap, o.Right + Gap), (o.X - Gap - card.Width, o.X - Gap)]);
            if (card.X < o.Right + 260 && o.X < card.Right + 260)
                down.AddRange([(o.Y, o.Y), (o.Bottom - card.Height, o.Bottom), (o.Bottom + Gap, o.Bottom + Gap), (o.Y - Gap - card.Height, o.Y - Gap)]);
        }
        var (x, lineX) = Nearest(across, card.X);
        var (y, lineY) = Nearest(down, card.Y);
        return (x, y, lineX, lineY);

        static (double, double?) Nearest(List<(double At, double Line)> places, double at)
        {
            var best = places.Where(p => p.At >= 0).OrderBy(p => Math.Abs(p.At - at)).FirstOrDefault((double.MaxValue, 0));
            return Math.Abs(best.At - at) <= Reach ? (best.At, best.Line) : (at, null);
        }
    }

    /// <summary>The largest empty places among the cards, already with their distance taken off.</summary>
    public static List<Area> Holes(IReadOnlyList<Area> cards, Area within)
    {
        var holes = new List<Area>();
        var lefts = cards.Select(c => c.Right + Gap).Prepend(within.X).Where(x => x >= within.X).Distinct().ToList();
        var rights = cards.Select(c => c.X - Gap).Prepend(within.Right).Where(x => x <= within.Right).Distinct().ToList();
        foreach (var left in lefts)
            foreach (var right in rights)
            {
                if (right - left < Least) continue;
                var top = within.Y;
                foreach (var c in cards.Where(c => c.X < right + Gap - 0.01 && c.Right > left - Gap + 0.01).OrderBy(c => c.Y))
                {
                    if (c.Y - Gap > top) holes.Add(new Area(left, top, right - left, Math.Min(c.Y - Gap, within.Bottom) - top));
                    top = Math.Max(top, c.Bottom + Gap);
                    if (top >= within.Bottom) break;
                }
                if (top < within.Bottom) holes.Add(new Area(left, top, right - left, within.Bottom - top));
            }
        return holes;
    }

    /// <summary>
    /// The place and the width with which a card fits among the others, as near as possible to a point. It fills the
    /// hole from side to side when that suits it, and gets wider when what it says needs it.
    /// </summary>
    /// <param name="tall">How tall it is with a given width.</param>
    /// <param name="holding">Only holes that hold that point.</param>
    public static Area? Fit(IReadOnlyList<Area> others, Area within, Func<double, double> tall, double x, double y, bool holding = false)
    {
        (Area Place, double Cost)? best = null;
        foreach (var hole in Holes(others, within))
        {
            if (holding && (x < hole.X - 1 || x > hole.Right || y < hole.Y - 1 || y > hole.Bottom)) continue;
            // A hole a little wider than usual is filled; a much wider one leaves room for another card.
            var width = hole.Width < 2 * Least + Gap ? hole.Width : Usual;
            var most = Math.Min(hole.Width, Most);
            while (tall(width) > hole.Height && width < most) width = Math.Min(most, width + 15);
            if (hole.Width - width < Least + Gap && hole.Width <= Most) width = hole.Width;
            var height = tall(width);
            if (height > hole.Height + 0.5) continue;
            double atX = Math.Clamp(x, hole.X, hole.Right - width), atY = Math.Clamp(y, hole.Y, hole.Bottom - height);
            // Against the nearest side of the hole, so that no crooked distances are left.
            if (atX - hole.X < Least + Gap) atX = hole.X; else if (hole.Right - width - atX < Least + Gap) atX = hole.Right - width;
            if (atY - hole.Y < 90) atY = hole.Y;
            var cost = Math.Abs(atX - x) + 1.6 * Math.Abs(atY - y) + 0.3 * Math.Abs(width - Usual);
            if (best is null || cost < best.Value.Cost) best = (new Area(atX, atY, width, height), cost);
        }
        return best?.Place;
    }
}

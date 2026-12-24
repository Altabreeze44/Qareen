using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class GeometryTests
{
    [Fact]
    public void A_plain_room_is_named_in_its_middle()
    {
        var at = RoomCentre.Widest([[(10, 10), (16, 10), (16, 14), (10, 14)]], 0.01)!.Value;
        Assert.Equal(13, at.X, 1e-6); Assert.Equal(12, at.Y, 1e-6);
    }

    [Fact]
    public void An_L_shaped_room_is_named_in_its_wide_leg_not_on_the_corner()
    {
        // The centre of gravity of this room is beside its inner corner.
        var at = RoomCentre.Widest([[(0, 0), (10, 0), (10, 1.5), (4, 1.5), (4, 9), (0, 9)]], 0.01)!.Value;
        Assert.InRange(at.X, 1.5, 2.5); Assert.InRange(at.Y, 1.0, 8.0);
    }

    [Fact]
    public void A_room_around_a_shaft_is_not_named_on_the_shaft()
    {
        var at = RoomCentre.Widest([[(0, 0), (12, 0), (12, 8), (0, 8)], [(4, 2), (8, 2), (8, 6), (4, 6)]], 0.01)!.Value;
        Assert.False(at.X is > 4 and < 8 && at.Y is > 2 and < 6);
    }

    [Fact]
    public void Nothing_is_answered_for_a_line_or_for_nothing()
    {
        Assert.Null(RoomCentre.Widest([], 0.01));
        Assert.Null(RoomCentre.Widest([[(0, 0), (5, 0), (9, 0)]], 0.01));
        Assert.Null(RoomCentre.Widest([[(0, 0), (double.NaN, 0), (9, 5)]], 0.01));
    }

    [Fact]
    public void Fifty_two_equal_sheets_make_a_drawing_shaped_like_a_screen()
    {
        var rows = SheetRows.Best(Enumerable.Repeat((42.0, 29.7), 52).ToList(), 3);
        Assert.Equal(52, rows.Sum()); Assert.InRange(rows.Count, 6, 9);
    }
}

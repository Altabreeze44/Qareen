using System;
using System.Collections.Generic;
using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class SectionLayoutTests
{
    private static readonly LevelInfo[] Villa =
    [
        new("roof", "السطح العلوي", 12.45), new("annex", "الملحق العلوي", 8.45), new("first", "الدور الأول", 4.45), new("ground", "الدور الأرضي", 0.45),
        new("stair", "منسوب الدرج", 0.30), new("yard", "منسوب الحوش", 0.15), new("zero", "الصفر المعماري", 0), new("street", "منسوب الشارع", -0.15),
        new("road", "منسوب الأسفلت", -0.30), new("lift", "منسوب المصعد", -1.50), new("septic", "منسوب البيارة", -2.00), new("tank", "منسوب خزان المياه", -3.00),
    ];

    private static SectionLayout Draw(double height = 480, Dictionary<string, double>? edited = null, string? held = null, double metres = 0) => new(Villa, edited, height, 19, 40, 24, held, metres);

    [Fact]
    public void Lines_are_true_to_scale_and_labels_never_overlap()
    {
        var drawing = Draw();
        for (var i = 1; i < drawing.Lines.Count; i++)
        {
            var (upper, lower) = (drawing.Lines[i - 1], drawing.Lines[i]);
            Assert.Equal((upper.Metres - lower.Metres) * drawing.PerMetre, lower.Y - upper.Y, 6);
            Assert.True(lower.LabelY - upper.LabelY >= 19 - 1e-6);
        }
        Assert.All(drawing.Lines, l => Assert.InRange(l.LabelY, 19, 476));
        Assert.Equal(40, drawing.Lines[0].Y, 6);
        Assert.Equal(456, drawing.Lines[11].Y, 6);
        Assert.Equal(4.45, drawing.Metres(drawing.Y(4.45)), 6);
    }

    [Fact]
    public void A_label_with_room_stays_on_its_line() => Assert.All(Draw().Lines.Take(3), l => Assert.Equal(l.Y, l.LabelY, 6));

    [Theory]
    [InlineData(new double[] { 99, 101 }, new double[] { 90, 110 }, 200)]
    [InlineData(new double[] { 5, 6, 100 }, new double[] { 0, 20, 100 }, 200)]
    [InlineData(new double[] { 198, 199, 200 }, new double[] { 160, 180, 200 }, 200)]
    [InlineData(new double[] { 5, 5, 5 }, new double[] { 0, 10, 20 }, 20)]
    [InlineData(new double[0], new double[0], 200)]
    public void Spread_moves_a_crowd_evenly_and_stays_inside(double[] wanted, double[] expected, double max)
    {
        var got = SectionLayout.Spread(wanted, 20, 0, max);
        Assert.Equal(expected.Length, got.Count);
        for (var i = 0; i < got.Count; i++) Assert.Equal(expected[i], got[i], 6);
    }

    [Theory]
    [InlineData(4.62, 0.05, 4.60)]
    [InlineData(4.62, 0.01, 4.62)]
    [InlineData(20, 0.05, 8.40)]
    [InlineData(20, 0.01, 8.44)]
    [InlineData(-9, 0.05, 0.50)]
    public void A_level_snaps_and_never_touches_a_neighbour(double wanted, double step, double expected) => Assert.Equal(expected, SectionLayout.Snap(wanted, 4.45, 0.45, 8.45, step), 6);

    [Fact]
    public void A_level_with_no_room_stays() => Assert.Equal(0.32, SectionLayout.Snap(0.4, 0.32, 0.31, 0.34, 0.05), 6);

    [Fact]
    public void The_end_levels_are_free_outwards() => Assert.Equal(-7.35, SectionLayout.Snap(-7.36, -3, null, -2, 0.05), 6);

    [Fact]
    public void Slabs_are_the_storeys_only()
    {
        Assert.Equal(["annex", "first", "ground", "roof"], SectionLayout.Floors(Villa).OrderBy(k => k));
        Assert.Equal(["b", "f", "g"], SectionLayout.Floors([new("b", "القبو", -3.2), new("t", "الخزان", -3), new("g", "الأرضي", 0), new("f", "الأول", 4), new("p", "الدروة", 5)]).OrderBy(k => k));
    }

    [Fact]
    public void Dragging_keeps_the_scale_and_reports_the_move()
    {
        var still = Draw();
        var held = Draw(held: "roof", metres: 13.2);
        Assert.Equal(still.PerMetre, held.PerMetre, 6);
        Assert.True(held.Lines[0].IsMoved);
        Assert.True(Draw(edited: new() { ["roof"] = 13.2 }).PerMetre < still.PerMetre);
        Assert.False(Draw(edited: new() { ["roof"] = 12.45 }).Lines[0].IsMoved);
    }

    [Fact]
    public void An_empty_project_still_has_a_scale() => Assert.True(new SectionLayout([], null, 300, 19, 40, 24).PerMetre > 0);

    [Fact]
    public void The_wall_flows_from_the_right_at_one_scale()
    {
        (double, double)[] papers = [(841, 594), (420, 297), (420, 297), (841, 594)];
        var scale = WallLayout.Scale(papers.Select(p => p.Item1), 312, 12);
        var places = WallLayout.Flow(papers, scale, 312, 12, 24, 10, out var bottom);
        Assert.Equal(312, places[0].X + places[0].Width, 6);
        Assert.Equal(841.0 / 420, places[0].Width / places[1].Width, 6);
        Assert.True(places[1].X + places[1].Width <= places[0].X - 11.9);
        Assert.Equal(places[0].Y + places[0].Height, places[1].Y + places[1].Height, 6);
        Assert.Equal([0, 0, 0, 1], places.Select(p => p.Row));
        (double, double)[] small = [(420, 297), (420, 297), (420, 297), (420, 297), (420, 297)];
        var row = WallLayout.Flow(small, scale, 312, 12, 24, 10, out _);
        Assert.Equal(0, row[3].X, 1);
        Assert.Equal([0, 0, 0, 0, 1], row.Select(p => p.Row));
        Assert.All(places, p => Assert.True(p.X >= -0.01 && p.Y >= 10 && p.Y + p.Height + 24 <= bottom + 0.01));
        Assert.Empty(WallLayout.Flow([], scale, 312, 12, 24, 10, out var none));
        Assert.Equal(10, none);
    }
}

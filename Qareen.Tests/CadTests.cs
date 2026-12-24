using System;
using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class CadTests
{
    private static string[] File(params string[] entities) => string.Join("\n", new[] { "0\nSECTION\n2\nHEADER\n0\nENDSEC\n0\nSECTION\n2\nENTITIES" }.Concat(entities).Concat(["0\nENDSEC\n0\nEOF"])).Split('\n');
    private static string Window(int id, double px, double py, double w, double h, double x, double y, double seen) => FormattableString.Invariant($"0\nVIEWPORT\n67\n1\n10\n{px}\n20\n{py}\n40\n{w}\n41\n{h}\n69\n{id}\n12\n{x}\n22\n{y}\n45\n{seen}");
    private static string Text(string words, double x, double y, bool paper = false) => FormattableString.Invariant($"0\nMTEXT\n{(paper ? "67\n1\n" : "")}10\n{x}\n20\n{y}\n1\n{words}");

    [Fact]
    public void The_paper_grows_by_the_scale_and_the_model_keeps_its_length()
    {
        var parts = DxfSheet.Split(File(Text("frame", 5, 5, true), Window(1, 6, 4, 12, 9, 6, 4, 12), Window(2, 215, 172, 340, 220, 0, 0, 22000), Text("wall", 100, 100)));
        Assert.Equal(2, parts.Count);
        Assert.Equal((100, 0, 0), (parts[0].Scale, parts[0].X, parts[0].Y));
        Assert.Contains("frame", parts[0].Lines); Assert.DoesNotContain("wall", parts[0].Lines); Assert.DoesNotContain("VIEWPORT", parts[0].Lines);
        Assert.Equal((1, 21500, 17200), (parts[1].Scale, parts[1].X, parts[1].Y));
        Assert.Contains("wall", parts[1].Lines); Assert.Contains("EOF", parts[1].Lines);
    }

    [Fact]
    public void Each_window_takes_what_it_shows_even_past_its_edge()
    {
        const string hatch = "0\nHATCH\n10\n0\n20\n0\n30\n0\n10\n40100\n20\n10\n1\nfill";
        var parts = DxfSheet.Split(File(Window(2, 100, 100, 200, 50, 0, 0, 5000), Window(3, 300, 100, 100, 50, 40000, 0, 2500), Text("one", 5200, 0), Text("two", 39000, 0), hatch, "0\nVERTEX\n10\n0\n20\n0", "0\nSEQEND"));
        Assert.Equal(3, parts.Count);
        Assert.Contains("one", parts[1].Lines); Assert.Contains("two", parts[2].Lines); Assert.Contains("fill", parts[2].Lines); Assert.Contains("SEQEND", parts[2].Lines);
        // A detail at half the sheet's scale is drawn twice as large beside the plan, as on paper.
        Assert.Equal(2, parts[2].Scale); Assert.False(parts[2].IsReal); Assert.True(parts[1].IsReal);
        Assert.Equal(300 * 100 - 40000 * 2, parts[2].X);
    }

    [Fact]
    public void A_sheet_without_a_scale_takes_the_usual_one()
    {
        CadPart Part(double scale) => new([], scale, 0, 0);
        var agreed = DxfSheet.Agree([[Part(100), Part(1)], [Part(100), Part(1)], [Part(50), Part(1)], [Part(1)]]);
        Assert.Equal([100, 100, 50, 100], agreed.Select(s => s[0].Scale));
        Assert.Equal(1, DxfSheet.Agree([[Part(1)]])[0][0].Scale);
    }

    [Fact]
    public void A_sheet_of_tables_is_only_paper()
    {
        var part = Assert.Single(DxfSheet.Split(File(Text("table", 1, 1, true), Window(2, 1, 1, 10, 10, 0, 0, 1000))));
        Assert.Contains("table", part.Lines);
        Assert.Throws<FormatException>(() => DxfSheet.Split(["0", "EOF"]));
    }

    [Fact]
    public void The_largest_view_keeps_its_real_length_and_nothing_vanishes_quietly()
    {
        var parts = DxfSheet.Split(File(Window(2, 200, 150, 300, 200, 0, 0, 20000), Window(3, 380, 40, 60, 40, 100000, 0, 20000), Text("plan", 0, 0), Text("site", 100000, 0),
            "0\nPOLYLINE\n10\n0\n20\n0", "0\nVERTEX\n10\n100000\n20\n5\n1\ncorner", "0\nSEQEND", "0\nINSERT\n67\n1\n10\n5\n20\n5", "0\nATTRIB\n1\nnumber", "0\nSEQEND"));
        Assert.Equal((1, true), (parts[1].Scale, parts[1].IsReal)); Assert.Contains("plan", parts[1].Lines);
        Assert.False(parts[2].IsReal); Assert.Contains("corner", parts[2].Lines);
        Assert.Contains("number", parts[0].Lines); Assert.Equal(0, parts[0].LeftOut);
        Assert.Equal(1, DxfSheet.Split(File(Text("lost", 1, 1)))[0].LeftOut);
    }
}

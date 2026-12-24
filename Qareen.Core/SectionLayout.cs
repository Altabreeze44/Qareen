using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

/// <summary>One level on the section: its true place, and the place its label was given.</summary>
public sealed class SectionLine
{
    internal SectionLine(LevelInfo level, double metres, bool isFloor) { Level = level; Metres = metres; IsFloor = isFloor; }
    public LevelInfo Level { get; }

    /// <summary>The height on show: dragged, edited, or as saved.</summary>
    public double Metres { get; }

    /// <summary>A slab is drawn here.</summary>
    public bool IsFloor { get; }
    public bool IsMoved => Math.Abs(Metres - Level.Metres) >= SectionLayout.Same;
    public double Y { get; internal set; }
    public double LabelY { get; internal set; }
}

/// <summary>Where everything on the level section goes. Lines are true to scale; only labels are moved apart.</summary>
public sealed class SectionLayout
{
    internal const double Same = 0.0005;
    private const double Storey = 2.0, Plinth = 1.5, Apart = 0.005;
    private readonly double _zeroY;

    /// <param name="levels">The levels as saved.</param>
    /// <param name="edited">Heights changed but not saved, by level key.</param>
    /// <param name="height">Height of the drawing.</param>
    /// <param name="pitch">Least distance between two labels.</param>
    /// <param name="head">Free space above the highest line.</param>
    /// <param name="foot">Free space below the lowest line.</param>
    /// <param name="heldKey">A level being dragged. It does not change the scale, so the drawing stays still under the pointer.</param>
    /// <param name="heldMetres">Where the dragged level is.</param>
    public SectionLayout(IReadOnlyList<LevelInfo> levels, IReadOnlyDictionary<string, double>? edited, double height, double pitch, double head, double foot, string? heldKey = null, double heldMetres = 0)
    {
        double Settled(LevelInfo l) => edited != null && edited.TryGetValue(l.Key, out var metres) ? metres : l.Metres;
        var all = levels.Select(l => l.Metres).Concat(levels.Select(Settled)).Concat([0.0]).ToList();
        double top = all.Max(), bottom = all.Min();
        PerMetre = Math.Max(1, height - head - foot) / Math.Max(Storey, top - bottom);
        _zeroY = head + top * PerMetre;

        var floors = Floors(levels);
        Lines = levels.Select(l => new SectionLine(l, l.Key == heldKey ? heldMetres : Settled(l), floors.Contains(l.Key)))
            .OrderByDescending(l => l.Metres).ThenBy(l => l.Level.Name, StringComparer.Ordinal).ToList();
        foreach (var line in Lines) line.Y = Y(line.Metres);
        var places = Spread(Lines.Select(l => l.Y).ToList(), pitch, pitch, height - 4);
        for (var i = 0; i < Lines.Count; i++) Lines[i].LabelY = places[i];
    }

    /// <summary>Highest first.</summary>
    public IReadOnlyList<SectionLine> Lines { get; }
    public double PerMetre { get; }
    public double Y(double metres) => _zeroY - metres * PerMetre;
    public double Metres(double y) => (_zeroY - y) / PerMetre;

    /// <summary>A comfortable height: near 1:150 on screen, but never too short for the labels.</summary>
    public static double Preferred(IReadOnlyCollection<LevelInfo> levels, double perMetre, double pitch, double head, double foot)
    {
        var all = levels.Select(l => l.Metres).Concat([0.0]).ToList();
        return Math.Max((levels.Count + 1) * pitch, Math.Min(560, Math.Max(200, (all.Max() - all.Min()) * perMetre))) + head + foot;
    }

    /// <summary>
    /// Moves places apart until no two are closer than the gap, keeping their order and the smallest total (squared) displacement.
    /// When the room is too small for all of them the gap shrinks evenly.
    /// </summary>
    public static IReadOnlyList<double> Spread(IReadOnlyList<double> wanted, double gap, double min, double max)
    {
        if (wanted.Count == 0) return [];
        if (wanted.Count > 1) gap = Math.Min(gap, Math.Max(0, max - min) / (wanted.Count - 1));
        // Without the gaps the rule is "never decreasing": neighbours that break it share their mean.
        var blocks = new List<(double Sum, int Count)>();
        for (var i = 0; i < wanted.Count; i++)
        {
            var block = (Sum: wanted[i] - i * gap, Count: 1);
            while (blocks.Count > 0 && blocks[blocks.Count - 1] is var last && last.Sum / last.Count > block.Sum / block.Count) { block = (last.Sum + block.Sum, last.Count + block.Count); blocks.RemoveAt(blocks.Count - 1); }
            blocks.Add(block);
        }
        var highest = Math.Max(min, max - (wanted.Count - 1) * gap);
        return blocks.SelectMany(b => Enumerable.Repeat(b.Sum / b.Count, b.Count)).Select((y, i) => Math.Max(min, Math.Min(highest, y)) + i * gap).ToList();
    }

    /// <summary>The nearest height on the step that touches neither neighbour, or the current one when they leave no such height.</summary>
    public static double Snap(double wanted, double current, double? below, double? above, double step)
    {
        const double tiny = 1e-6;
        var index = Math.Round(wanted / step, MidpointRounding.AwayFromZero);
        var low = below is { } b ? Math.Ceiling((b + Apart) / step - tiny) : double.NegativeInfinity;
        var high = above is { } a ? Math.Floor((a - Apart) / step + tiny) : double.PositiveInfinity;
        return low > high ? current : Math.Round(Math.Max(low, Math.Min(high, index)) * step, 4);
    }

    /// <summary>
    /// Which levels carry a slab: the highest one of the plinth, then each one at least a storey above the last.
    /// So yard, stair and parapet levels stay lines. Below zero only a named basement is a floor; the rest are pits and tanks.
    /// </summary>
    public static ISet<string> Floors(IEnumerable<LevelInfo> levels)
    {
        var up = levels.OrderBy(l => l.Metres).ToList();
        var floors = new HashSet<string>(up.Where(l => l.Metres < 0 && ArabicSearch.Normalize(l.Name) is var name && (name.Contains("قبو") || name.Contains("بدروم") || name.Contains("سرداب"))).Select(l => l.Key));
        var last = up.LastOrDefault(l => l.Metres >= 0 && l.Metres <= Plinth);
        if (last != null) floors.Add(last.Key);
        foreach (var level in up.Where(l => l.Metres >= 0 && (last is null || l.Metres > last.Metres)).ToList())
        {
            if (last != null && level.Metres - last.Metres < Storey) continue;
            floors.Add(level.Key);
            last = level;
        }
        return floors;
    }
}

/// <summary>Place of one sheet on the wall, measured from the left; captions go under it.</summary>
public readonly struct WallPlace
{
    public WallPlace(int row, double x, double y, double width, double height) { Row = row; X = x; Y = y; Width = width; Height = height; }
    public int Row { get; }
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }
}

/// <summary>Sheets pinned from right to left. One scale for the whole wall, so an A1 really is twice an A3.</summary>
public static class WallLayout
{
    /// <summary>Pixels for a millimetre of paper: two large sheets, or three small ones, side by side; more on a wide panel.</summary>
    public static double Scale(IEnumerable<double> paperWidths, double width, double gap)
    {
        var all = paperWidths.DefaultIfEmpty(420).ToList();
        double widest = all.Max(), narrowest = all.Min();
        var (least, comfortable) = widest > 600 ? (2, 170.0) : (3, 112.0);
        var across = Math.Max(least, Math.Floor((width + gap) / (comfortable + gap)));
        var scale = Math.Max(1, (width - (across - 1) * gap) / across) / widest;
        // In a mixed set, a little less lets four small sheets share a row instead of three and a hole.
        var four = (width - 3 * gap) / 4;
        return widest > 600 && across == 2 && narrowest * scale > four && four >= 66 && four > 0.85 * narrowest * scale ? four / narrowest : scale;
    }

    /// <summary>Papers in one row stand on the same line, so their numbers read as one line too.</summary>
    public static IReadOnlyList<WallPlace> Flow(IReadOnlyList<(double Width, double Height)> papers, double scale, double width, double gap, double caption, double top, out double bottom)
    {
        var places = new List<WallPlace>(papers.Count);
        var row = 0;
        bottom = top;
        for (var first = 0; first < papers.Count; row++)
        {
            int next = first;
            double used = 0, tall = 0;
            while (next < papers.Count && (next == first || used + gap + papers[next].Width * scale <= width + 0.01))
            {
                used += (next == first ? 0 : gap) + papers[next].Width * scale;
                tall = Math.Max(tall, papers[next].Height * scale);
                next++;
            }
            // A full row reaches both edges; the last one keeps the plain gap.
            var slack = width - used;
            var apart = next < papers.Count && next - first > 1 && slack < width / 6 ? gap + slack / (next - first - 1) : gap;
            var right = width;
            for (var i = first; i < next; i++)
            {
                double w = Math.Min(width, papers[i].Width * scale), h = papers[i].Height * scale;
                places.Add(new WallPlace(row, right - w, bottom + tall - h, w, h));
                right -= w + apart;
            }
            bottom += tall + caption;
            first = next;
        }
        return places;
    }
}

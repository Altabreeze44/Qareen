using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

/// <summary>Where a name fits best inside a room of any shape.</summary>
public static class RoomCentre
{
    private readonly struct Cell
    {
        public Cell(double x, double y, double half, double clear) { X = x; Y = y; Half = half; Clear = clear; }
        public double X { get; }
        public double Y { get; }
        public double Half { get; }
        public double Clear { get; }

        /// <summary>No point of the cell can be farther from the walls than this.</summary>
        public double Best => Clear + Half * 1.4142135623730951;
    }

    /// <summary>
    /// The centre of the largest shape that stands inside the outline and outside its holes, found by dividing the room into cells and
    /// dropping each cell that cannot hold a better place. A name is wide, so the shape is an ellipse <paramref name="wide"/> times wider
    /// than it is high. The centre of gravity is kept whenever it is nearly as good, because there a name looks centred.
    /// </summary>
    public static (double X, double Y)? Widest(IReadOnlyList<IReadOnlyList<(double X, double Y)>> rings, double exact, double wide = 2)
    {
        var flat = rings.Where(r => r.Count >= 3).Select(r => r.Select(p => (X: p.X / wide, p.Y)).ToArray()).ToList();
        if (flat.Count == 0 || exact <= 0 || flat.Any(r => r.Any(p => !IsReal(p.X) || !IsReal(p.Y)))) return null;
        double left = flat.Min(r => r.Min(p => p.X)), right = flat.Max(r => r.Max(p => p.X)), low = flat.Min(r => r.Min(p => p.Y)), high = flat.Max(r => r.Max(p => p.Y));
        var size = Math.Min(right - left, high - low);
        if (size <= 0) return null;
        // A long corridor would start with thousands of cells.
        size = Math.Max(size, Math.Max(right - left, high - low) / 64);

        Cell At(double x, double y, double half) => new(x, y, half, Clear(flat, x, y));
        var middle = Gravity(flat) is { } g ? At(g.X, g.Y, 0) : At((left + right) / 2, (low + high) / 2, 0);
        var best = middle;
        var waiting = new SortedDictionary<double, Stack<Cell>>();
        void Add(Cell cell)
        {
            if (cell.Clear > best.Clear) best = cell;
            if (cell.Best - best.Clear <= exact) return;
            if (!waiting.TryGetValue(-cell.Best, out var same)) waiting[-cell.Best] = same = new Stack<Cell>();
            same.Push(cell);
        }
        for (var x = left; x < right; x += size) for (var y = low; y < high; y += size) Add(At(x + size / 2, y + size / 2, size / 2));
        for (var turn = 0; waiting.Count > 0 && turn < 20000; turn++)
        {
            var first = waiting.First();
            var cell = first.Value.Pop();
            if (first.Value.Count == 0) waiting.Remove(first.Key);
            if (cell.Best - best.Clear <= exact) break;
            var half = cell.Half / 2;
            Add(At(cell.X - half, cell.Y - half, half)); Add(At(cell.X + half, cell.Y - half, half)); Add(At(cell.X - half, cell.Y + half, half)); Add(At(cell.X + half, cell.Y + half, half));
        }
        if (best.Clear <= 0) return null;
        var chosen = middle.Clear >= best.Clear * 0.9 ? middle : best;
        return (chosen.X * wide, chosen.Y);
    }

    private static bool IsReal(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>Distance to the nearest wall; negative outside the room and inside a hole.</summary>
    private static double Clear(List<(double X, double Y)[]> rings, double x, double y)
    {
        var inside = false;
        var least = double.PositiveInfinity;
        foreach (var ring in rings)
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var (ax, ay) = ring[i];
                var (bx, by) = ring[j];
                if (ay > y != by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
                double dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
                var along = length > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) / length)) : 0;
                double ex = x - ax - along * dx, ey = y - ay - along * dy;
                least = Math.Min(least, ex * ex + ey * ey);
            }
        return (inside ? 1 : -1) * Math.Sqrt(least);
    }

    private static (double X, double Y)? Gravity(List<(double X, double Y)[]> rings)
    {
        // The outline is the ring with the largest area; holes are taken away from it.
        var areas = rings.Select(ring =>
        {
            double area = 0, x = 0, y = 0;
            // Measured from its own corner: far from the origin the products lose their last digits.
            var (ox, oy) = ring[0];
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                double ax = ring[i].X - ox, ay = ring[i].Y - oy, bx = ring[j].X - ox, by = ring[j].Y - oy, cross = bx * ay - ax * by;
                area += cross / 2; x += (ax + bx) * cross / 6; y += (ay + by) * cross / 6;
            }
            var sign = area < 0 ? -1 : 1;
            return (Area: area * sign, X: x * sign + ox * area * sign, Y: y * sign + oy * area * sign);
        }).OrderByDescending(a => a.Area).ToList();
        var whole = areas[0].Area - areas.Skip(1).Sum(a => a.Area);
        return whole <= areas[0].Area * 1e-6 ? null : ((areas[0].X - areas.Skip(1).Sum(a => a.X)) / whole, (areas[0].Y - areas.Skip(1).Sum(a => a.Y)) / whole);
    }
}

/// <summary>Where a camera stands and what its picture frames. Slopes are sideways or upward movement for each unit of depth.</summary>
public sealed class LensFrame
{
    public LensFrame(double back, double side, double rise, double left, double right, double bottom, double top) { Back = back; Side = side; Rise = rise; Left = left; Right = right; Bottom = bottom; Top = top; }

    /// <summary>From the point looked at: how far back, how far to the right, how far up.</summary>
    public double Back { get; }
    public double Side { get; }
    public double Rise { get; }
    public double Left { get; }
    public double Right { get; }
    public double Bottom { get; }
    public double Top { get; }
}

/// <summary>Fits a building in a picture exactly, instead of guessing a distance from its size.</summary>
public static class Lens
{
    /// <summary>
    /// Points are given along the camera's own right, up and forward. The nearest place from which all of them stay within the lens is the
    /// solution of a small linear programme that has a closed form: each point asks for a distance and a sidestep, and the two strictest on
    /// opposite sides decide. <paramref name="holdHeight"/> keeps the eye at zero height, as a person standing on the ground.
    /// </summary>
    public static LensFrame Frame(IReadOnlyList<(double Right, double Up, double Ahead)> points, double halfWidth, double halfHeight, double aspect, double margin, double nearest, bool holdHeight)
    {
        if (points.Count == 0) throw new ArgumentException("Nothing to frame.", nameof(points));
        double rightMost = points.Max(p => p.Right - halfWidth * p.Ahead), leftMost = points.Min(p => p.Right + halfWidth * p.Ahead);
        var back = Math.Max((rightMost - leftMost) / (2 * halfWidth), nearest - points.Min(p => p.Ahead));
        var highest = points.Max(p => p.Up - halfHeight * p.Ahead);
        var lowest = points.Min(p => p.Up + halfHeight * p.Ahead);
        back = Math.Max(back, holdHeight ? Math.Max(highest, -lowest) / halfHeight : (highest - lowest) / (2 * halfHeight));
        var side = (rightMost + leftMost) / 2;
        var rise = holdHeight ? 0 : (highest + lowest) / 2;

        double Across((double Right, double Up, double Ahead) p) => (p.Right - side) / (back + p.Ahead);
        double Upward((double Right, double Up, double Ahead) p) => (p.Up - rise) / (back + p.Ahead);
        double left = points.Min(Across), right = points.Max(Across), bottom = points.Min(Upward), top = points.Max(Upward);
        // Air around the building, then the shape of the picture; what is added above is sky, so it gets the larger part.
        double width = (right - left) * (1 + 2 * margin), height = (top - bottom) * (1 + 2 * margin);
        // A single point has no size of its own.
        width = Math.Max(width, halfWidth / 100);
        if (width < height * aspect) width = height * aspect; else height = width / aspect;
        double x = (left + right) / 2, spare = height - (top - bottom), share = holdHeight ? 0.36 : 0.5;
        return new LensFrame(back, side, rise, x - width / 2, x + width / 2, bottom - spare * share, top + spare * (1 - share));
    }
}

/// <summary>Sheets in rows, in their own order.</summary>
public static class SheetRows
{
    /// <summary>
    /// How many sheets stand in each row so that the whole drawing is close to <paramref name="aspect"/> and rows end together. For each
    /// possible width the best breaks are found by dynamic programming, as a typesetter breaks a paragraph; the best width then wins.
    /// </summary>
    public static IReadOnlyList<int> Best(IReadOnlyList<(double Width, double Height)> sheets, double gap, double aspect = 1.7)
    {
        var n = sheets.Count;
        if (n == 0) return [];
        var ends = new double[n + 1];
        for (var i = 0; i < n; i++) ends[i + 1] = ends[i] + sheets[i].Width + gap;
        double Row(int from, int to) => ends[to] - ends[from] - gap;

        IReadOnlyList<int> best = [n];
        var least = double.PositiveInfinity;
        void Weigh(IReadOnlyList<int> rows)
        {
            double high = -gap, wide = 0;
            var at = 0;
            foreach (var count in rows) { high += sheets.Skip(at).Take(count).Max(s => s.Height) + gap; wide = Math.Max(wide, Row(at, at + count)); at += count; }
            var used = sheets.Sum(s => s.Width * s.Height);
            var score = (wide * high - used) / used + Math.Abs(Math.Log(wide / high / aspect));
            if (score < least - 1e-9) { least = score; best = rows; }
        }
        // Even rows are weighed too: with mixed papers the fullest rows can make a drawing too tall.
        for (var each = 1; each <= n; each++) Weigh(Enumerable.Range(0, (n + each - 1) / each).Select(i => Math.Min(each, n - i * each)).ToList());
        foreach (var width in Enumerable.Range(1, n).Select(k => Row(0, k)).Concat([sheets.Max(s => s.Width)]).Distinct().OrderBy(w => w))
        {
            if (width < sheets.Max(s => s.Width) - 1e-9) continue;
            var cost = Enumerable.Repeat(double.PositiveInfinity, n + 1).ToArray();
            var cut = new int[n + 1];
            cost[0] = 0;
            for (var to = 1; to <= n; to++)
            {
                double tall = 0, filled = 0;
                for (var from = to - 1; from >= 0; from--)
                {
                    if (Row(from, to) > width + 1e-9) break;
                    tall = Math.Max(tall, sheets[from].Height);
                    filled += sheets[from].Width * sheets[from].Height;
                    // Empty paper in the row; the last row may end early, as a paragraph does.
                    var empty = (to == n ? tall * Row(from, to) : tall * width) - filled;
                    var total = cost[from] + empty + tall * gap;
                    if (total < cost[to]) { cost[to] = total; cut[to] = from; }
                }
            }
            if (double.IsInfinity(cost[n])) continue;
            var rows = new List<int>();
            for (var to = n; to > 0; to = cut[to]) rows.Insert(0, to - cut[to]);
            Weigh(rows);
        }
        return best;
    }
}

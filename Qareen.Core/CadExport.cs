using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Qareen.Core;

public enum CadVersion { R2018, R2013, R2010, R2007 }
public enum CadUnit { Millimeter, Centimeter, Meter, Inch, Foot }

/// <summary>What the user chose, in the order the window asks for it.</summary>
public sealed class CadRequest
{
    public CadRequest(string name, IReadOnlyList<string> sheetKeys, CadVersion version, CadUnit unit, string setup) { Name = name; SheetKeys = sheetKeys; Version = version; Unit = unit; Setup = setup; }
    public string Name { get; }
    public IReadOnlyList<string> SheetKeys { get; }
    public CadVersion Version { get; }
    public CadUnit Unit { get; }

    /// <summary>One of the project's own DWG export setups; empty means as the sheets look in Revit.</summary>
    public string Setup { get; }
}

/// <summary>A piece of a sheet as a drawing file of its own, and where it belongs once the frame is at real size.</summary>
public sealed class CadPart
{
    public CadPart(IReadOnlyList<string> lines, double scale, double x, double y) { Lines = lines; Scale = scale; X = x; Y = y; }
    public IReadOnlyList<string> Lines { get; }
    public double Scale { get; }
    public double X { get; }
    public double Y { get; }
    /// <summary>1 when a length in it is real. A view at another scale than its sheet's main view is enlarged or reduced, as on paper.</summary>
    public bool IsReal { get; set; } = true;

    /// <summary>Things on the sheet that no window shows; they are left out.</summary>
    public int LeftOut { get; set; }
    public CadPart At(double scale) => new(Lines, scale, X, Y);
}

/// <summary>
/// Revit writes a sheet as paper (frame, tables, titles) plus windows onto the model. To stand beside other sheets in one drawing, a sheet
/// is split into its paper and what each window shows. The paper is enlarged by the sheet's scale, so a wall still measures its real length.
/// </summary>
public static class DxfSheet
{
    private sealed class Item { public string Kind = ""; public bool OnPaper; public int From, To; public double X, Y; public int Window = -1; }
    private sealed class Window { public double PaperX, PaperY, Width, Height, X, Y, Seen; public double Scale => Seen / Height; }

    /// <summary>Tables and covers have no scale of their own; they take the one most sheets beside them use, or they would be specks.</summary>
    public static IReadOnlyList<IReadOnlyList<CadPart>> Agree(IReadOnlyList<IReadOnlyList<CadPart>> sheets)
    {
        var usual = sheets.Where(s => s.Count > 1).GroupBy(s => Math.Round(s[0].Scale, 3)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).FirstOrDefault();
        return sheets.Select(s => s.Count > 1 || usual <= 0 ? s : [s[0].At(usual)]).ToList();
    }

    /// <summary>The paper first, then one part for each window that shows something.</summary>
    public static IReadOnlyList<CadPart> Split(IReadOnlyList<string> lines)
    {
        var (start, end) = Entities(lines);
        var items = new List<Item>();
        var windows = new List<Window>();
        for (var i = start; i < end;)
        {
            var next = i + 2;
            while (next < end && lines[next].Trim() != "0") next += 2;
            items.Add(Read(lines, i, next, windows));
            i = next;
        }
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            // Corners and labels belong to the item they follow.
            if (i > 0 && item.Kind is "VERTEX" or "ATTRIB" or "SEQEND") { item.OnPaper = items[i - 1].OnPaper; item.Window = items[i - 1].Window; continue; }
            if (item.OnPaper || windows.Count == 0) continue;
            // An old polyline carries its place only in its corners.
            item.Window = Nearest(windows, item.Kind == "POLYLINE" && i + 1 < items.Count && items[i + 1].Kind == "VERTEX" ? items[i + 1] : item);
        }
        var seen = windows.Where((_, w) => items.Any(i => !i.OnPaper && i.Window == w)).ToList();
        var scale = seen.Count == 0 ? 1 : seen.OrderByDescending(w => w.Width * w.Height).First().Scale;
        var parts = new List<CadPart> { new(Keep(lines, start, end, items.Where(i => i.OnPaper && i.Kind != "VIEWPORT")), scale, 0, 0) { LeftOut = items.Count(i => !i.OnPaper && i.Window < 0) } };
        for (var w = 0; w < windows.Count; w++)
        {
            var shown = items.Where(i => !i.OnPaper && i.Window == w).ToList();
            if (shown.Count == 0) continue;
            var window = windows[w];
            var size = scale / window.Scale;
            parts.Add(new CadPart(Keep(lines, start, end, shown), size, window.PaperX * scale - window.X * size, window.PaperY * scale - window.Y * size) { IsReal = Math.Abs(size - 1) < 0.001 });
        }
        return parts;
    }

    private static (int Start, int End) Entities(IReadOnlyList<string> lines)
    {
        for (var i = 0; i + 3 < lines.Count; i += 2)
        {
            if (lines[i].Trim() != "0" || lines[i + 1].Trim() != "SECTION" || lines[i + 3].Trim() != "ENTITIES") continue;
            var end = i + 4;
            while (end + 1 < lines.Count && !(lines[end].Trim() == "0" && lines[end + 1].Trim() == "ENDSEC")) end += 2;
            if (end + 1 < lines.Count) return (i + 4, end);
        }
        throw new FormatException("The drawing file has no entities.");
    }

    private static Item Read(IReadOnlyList<string> lines, int from, int to, List<Window> windows)
    {
        var item = new Item { Kind = lines[from + 1].Trim(), From = from, To = to };
        // The first point of a hatch is only its height above the floor.
        var skip = item.Kind == "HATCH" ? 1 : 0;
        int xs = 0, ys = 0, id = 0;
        var mirrored = false;
        var window = new Window();
        for (var i = from + 2; i + 1 < to; i += 2)
        {
            var code = lines[i].Trim();
            var text = lines[i + 1].Trim();
            if (code == "67" && text == "1") item.OnPaper = true;
            else if (code == "10" && xs++ == skip) item.X = Number(text);
            else if (code == "20" && ys++ == skip) item.Y = Number(text);
            else if (code == "230" && item.Kind is "ARC" or "CIRCLE" or "INSERT" or "LWPOLYLINE" or "SOLID" or "TEXT") mirrored = Number(text) < 0;
            else if (item.Kind == "VIEWPORT")
                switch (code)
                {
                    case "12": window.X = Number(text); break;
                    case "22": window.Y = Number(text); break;
                    case "40": window.Width = Number(text); break;
                    case "41": window.Height = Number(text); break;
                    case "45": window.Seen = Number(text); break;
                    case "69": id = (int)Number(text); break;
                }
        }
        // Mirrored things are written as seen from behind.
        if (mirrored) item.X = -item.X;
        // Number 1 is the paper itself.
        if (item.Kind == "VIEWPORT") { item.OnPaper = true; if (id != 1 && window.Height > 0 && window.Seen > 0) { window.PaperX = item.X; window.PaperY = item.Y; windows.Add(window); } }
        return item;
    }

    /// <summary>Revit sets the views of a sheet side by side in the model, so each thing belongs to the window it is in or closest to.</summary>
    private static int Nearest(List<Window> windows, Item item)
    {
        double Away(Window w) => Math.Max(0, Math.Max(Math.Abs(item.X - w.X) - w.Width * w.Scale / 2, Math.Abs(item.Y - w.Y) - w.Seen / 2));
        return Enumerable.Range(0, windows.Count).OrderBy(i => Away(windows[i])).ThenBy(i => Math.Abs(item.X - windows[i].X) + Math.Abs(item.Y - windows[i].Y)).First();
    }

    private static IReadOnlyList<string> Keep(IReadOnlyList<string> lines, int start, int end, IEnumerable<Item> items)
    {
        var kept = new List<string>(lines.Take(start));
        foreach (var item in items) for (var i = item.From; i < item.To; i++) kept.Add(lines[i]);
        kept.AddRange(lines.Skip(end));
        return kept;
    }

    private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}

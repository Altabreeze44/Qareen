using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>
/// Reads where things sit on each sheet, for drawing it in miniature. It runs while Revit is idle: four collectors for the
/// whole project, never one per sheet, and nothing is changed or regenerated.
/// </summary>
internal static class LayoutReader
{
    private const double MmPerFoot = 304.8;

    /// <summary>Keyed by the sheet's UniqueId. A sheet whose paper size cannot be known is left out.</summary>
    internal static IReadOnlyDictionary<string, SheetPicture> Read(Document doc, IEnumerable<ViewSheet> sheets)
    {
        var frames = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().ToLookup(e => e.OwnerViewId);
        var views = new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().ToLookup(v => v.SheetId);
        var schedules = new FilteredElementCollector(doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>().Where(s => !s.IsTitleblockRevisionSchedule).ToLookup(s => s.OwnerViewId);
        var images = new FilteredElementCollector(doc).OfClass(typeof(ImageInstance)).ToLookup(i => i.OwnerViewId);

        var pictures = new Dictionary<string, SheetPicture>();
        foreach (var sheet in sheets)
        {
            if (Try(() => PaperOf(sheet, frames[sheet.Id])) is not { } paper) continue;
            var boxes = views[sheet.Id].Select(v => (Area: Try(() => Area.Of(v.GetBoxOutline())), Kind: SheetBoxKind.View))
                .Concat(schedules[sheet.Id].Select(s => (Area: Try(() => Area.Of(s.get_BoundingBox(sheet))), Kind: SheetBoxKind.Schedule)))
                .Concat(images[sheet.Id].Select(i => (Area: Try(() => Area.Of(i.get_BoundingBox(sheet))), Kind: SheetBoxKind.Picture)))
                .Select(b => b.Area is { } area ? Place(area, paper, b.Kind) : null).OfType<SheetBox>()
                // Large boxes first, so a small one lying on them is still seen.
                .OrderByDescending(b => b.Width * b.Height).ToList();
            pictures[sheet.UniqueId] = new SheetPicture(sheet.UniqueId, paper.Width * MmPerFoot, paper.Height * MmPerFoot, boxes);
        }
        return pictures;
    }

    /// <summary>One element Revit cannot measure costs only itself.</summary>
    private static Area? Try(Func<Area?> measure)
    {
        try { return measure(); }
        catch (Autodesk.Revit.Exceptions.ApplicationException) { return null; }
    }

    private static Area? PaperOf(ViewSheet sheet, IEnumerable<Autodesk.Revit.DB.Element> frames)
    {
        // A second frame on a sheet is usually a stamp or a key plan: the largest is the paper.
        var frame = frames.Select(f => (Element: f, Width: Length(f, BuiltInParameter.SHEET_WIDTH), Height: Length(f, BuiltInParameter.SHEET_HEIGHT))).OrderByDescending(f => f.Width * f.Height).FirstOrDefault();
        var outline = Area.Of(sheet.Outline);
        if (frame.Element is null || frame.Width * frame.Height <= 0) return outline;

        var drawn = Area.Of(frame.Element.get_BoundingBox(sheet));
        double width = frame.Width, height = frame.Height;
        if (drawn is { } turned && !turned.Matches(width, height) && turned.Matches(height, width)) (width, height) = (height, width);
        // The parameters give the size but not the place. Marks drawn outside the paper enlarge the frame's box, and then the sheet's own outline may fit.
        var place = drawn is { } d && d.Matches(width, height) ? d : outline is { } o && o.Matches(width, height) ? o : drawn ?? outline;
        if (place is not { } found) return null;
        double x = (found.Left + found.Right) / 2, y = (found.Bottom + found.Top) / 2;
        return new Area(x - width / 2, y - height / 2, x + width / 2, y + height / 2);
    }

    private static double Length(Autodesk.Revit.DB.Element frame, BuiltInParameter side) => frame.get_Parameter(side)?.AsDouble() ?? 0;

    /// <summary>From Revit's feet, upwards, to millimetres from the paper's top-left corner; null when nothing of it is on the paper.</summary>
    private static SheetBox? Place(Area area, Area paper, SheetBoxKind kind)
    {
        double left = Math.Max(area.Left, paper.Left), right = Math.Min(area.Right, paper.Right), bottom = Math.Max(area.Bottom, paper.Bottom), top = Math.Min(area.Top, paper.Top);
        double width = (right - left) * MmPerFoot, height = (top - bottom) * MmPerFoot;
        return width < 1 || height < 1 ? null : new SheetBox((left - paper.Left) * MmPerFoot, (paper.Top - top) * MmPerFoot, width, height, kind);
    }

    /// <summary>A rectangle on the sheet in Revit's feet.</summary>
    private readonly struct Area
    {
        public Area(double left, double bottom, double right, double top) { Left = left; Bottom = bottom; Right = right; Top = top; }
        public double Left { get; }
        public double Bottom { get; }
        public double Right { get; }
        public double Top { get; }
        public double Width => Right - Left;
        public double Height => Top - Bottom;

        /// <summary>Within 2 mm: line thickness and rounding, not another paper size.</summary>
        public bool Matches(double width, double height) => Math.Abs(Width - width) * MmPerFoot < 2 && Math.Abs(Height - height) * MmPerFoot < 2;

        public static Area? Of(Outline? o) => o is null ? null : Of(o.MinimumPoint.X, o.MinimumPoint.Y, o.MaximumPoint.X, o.MaximumPoint.Y);
        public static Area? Of(BoundingBoxXYZ? b) => b is null ? null : Of(b.Min.X, b.Min.Y, b.Max.X, b.Max.Y);
        public static Area? Of(BoundingBoxUV? b) => b is null ? null : Of(b.Min.U, b.Min.V, b.Max.U, b.Max.V);
        private static Area? Of(double left, double bottom, double right, double top) => right > left && top > bottom ? new Area(left, bottom, right, top) : null;
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>Writes whole pictures of 3D views. Cameras it adds stay in the project; how a view looks is changed only for the picture.</summary>
internal sealed class ShotWriter
{
    private const double MetresPerFoot = 0.3048;
    private static readonly BuiltInCategory[] Building = [BuiltInCategory.OST_Walls, BuiltInCategory.OST_Roofs, BuiltInCategory.OST_Floors, BuiltInCategory.OST_Columns, BuiltInCategory.OST_CurtainWallPanels];
    private readonly Document _doc;
    public ShotWriter(Document doc) => _doc = doc;

    public IReadOnlyList<string> Take(ShotRequest request, string folder)
    {
        var views = request.CameraKeys.Select(_doc.GetElement).OfType<View3D>().Where(v => !v.IsTemplate).ToList();
        if (request.AroundBuilding) views.AddRange(Surround().Where(v => views.All(o => o.Id != v.Id)));
        if (views.Count == 0) throw new Refused("لم تعد الكاميرات المختارة موجودة.");
        var files = new List<string>();
        using (var group = new TransactionGroup(_doc, "القرين: لقطات"))
        {
            group.Start();
            try
            {
                var dressed = request.Look == ShotLook.AsShown ? views : Dress(views, request.Look);
                for (var i = 0; i < views.Count; i++) files.Add(Write(dressed[i], views[i].Name, request.Width, folder));
            }
            finally { group.RollBack(); }
        }
        File.WriteAllText(Path.Combine(folder, "وصف الرندر.txt"), ShotRequest.Prompt, new UTF8Encoding(true));
        return files;
    }

    /// <summary>Copies are dressed, never the user's views: a colleague may hold one of them.</summary>
    private List<View3D> Dress(IReadOnlyList<View3D> views, ShotLook look)
    {
        var copies = new List<View3D>();
        Companion.Change(_doc, "شكل اللقطة", () =>
        {
        foreach (var original in views)
        {
            var view = (View3D)_doc.GetElement(original.Duplicate(ViewDuplicateOption.Duplicate));
            copies.Add(view);
            // A view template would hold the old look.
            var style = view.ViewTemplateId;
            if (style != ElementId.InvalidElementId) view.ViewTemplateId = ElementId.InvalidElementId;
            view.DisplayStyle = look == ShotLook.Lines ? DisplayStyle.HLR : DisplayStyle.ShadingWithEdges;
            foreach (var hidden in new[] { BuiltInCategory.OST_Levels, BuiltInCategory.OST_SectionBox, BuiltInCategory.OST_Grids })
                if (view.CanCategoryBeHidden(new ElementId(hidden))) view.SetCategoryHidden(new ElementId(hidden), true);
        }
        return "";
        });
        return copies;
    }

    private string Write(View3D view, string title, int width, string folder)
    {
        var name = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim();
        var work = Directory.CreateDirectory(Path.Combine(folder, "~" + view.Id)).FullName;
        try
        {
            using var options = new ImageExportOptions { ExportRange = ExportRange.SetOfViews, FilePath = Path.Combine(work, "shot"), HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG, ImageResolution = ImageResolution.DPI_300, ZoomType = ZoomFitType.FitToPage, FitDirection = FitDirectionType.Horizontal, PixelSize = width };
            options.SetViewsAndSheets([view.Id]);
            _doc.ExportImage(options);
            var written = Directory.GetFiles(work).FirstOrDefault() ?? throw new Refused($"لم يكتب Revit صورة «{title}».");
            var file = Path.Combine(folder, name + ".png");
            for (var n = 2; File.Exists(file); n++) file = Path.Combine(folder, $"{name} {n}.png");
            File.Move(written, file);
            return file;
        }
        finally { try { Directory.Delete(work, true); } catch (IOException) { /* An empty folder stays. */ } }
    }

    /// <summary>Four corners at eye level and one from above. A camera that is already there is used as the user left it.</summary>
    private IReadOnlyList<View3D> Surround()
    {
        var known = new FilteredElementCollector(_doc).OfClass(typeof(View3D)).Cast<View3D>().Where(v => !v.IsTemplate).ToList();
        var all = new[] { ("أمامية يمين", 1, -1), ("أمامية يسار", -1, -1), ("خلفية يمين", 1, 1), ("خلفية يسار", -1, 1), ("من الأعلى", 0, 0) }.Select(c => (Name: "لقطة - " + c.Item1, X: c.Item2, Y: c.Item3)).ToList();
        var ready = all.Select(c => known.FirstOrDefault(v => v.Name == c.Name)).ToList();
        if (ready.All(v => v != null)) return ready!;
        var kind = new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional) ?? throw new Refused("لا يوجد نوع 3D View في هذا المشروع.");
        var box = Extent(known);
        var made = new List<View3D>();
        Companion.Change(_doc, "كاميرات حول المبنى", () =>
        {
            for (var i = 0; i < all.Count; i++)
            {
                if (ready[i] is { } there) { made.Add(there); continue; }
                var (name, x, y) = all[i];
                var middle = (box.Min + box.Max) / 2;
                var size = Math.Max(box.Max.DistanceTo(box.Min), 10 / MetresPerFoot);
                var above = x == 0;
                // Far enough for the whole building in a normal lens; eyes stand 1.7 m above the ground.
                var away = above ? new XYZ(0.75, -0.95, 0.95).Normalize() * size * 1.6 : new XYZ(x * 0.8, y, 0).Normalize() * size * 1.2;
                var eye = above ? middle + away : new XYZ(middle.X + away.X, middle.Y + away.Y, box.Min.Z + 1.7 / MetresPerFoot);
                var target = above ? middle : new XYZ(middle.X, middle.Y, box.Min.Z + Math.Max((box.Max.Z - box.Min.Z) * 0.42, 1.7 / MetresPerFoot));
                var forward = (target - eye).Normalize();
                var up = forward.CrossProduct(XYZ.BasisZ).CrossProduct(forward).Normalize();
                var view = View3D.CreatePerspective(_doc, kind.Id);
                view.Name = name;
                view.SetOrientation(new ViewOrientation3D(eye, up, forward));
                // A 16:9 picture.
                var crop = view.CropBox;
                var half = (crop.Max.X - crop.Min.X) / 2;
                crop.Max = new XYZ(half * 1.15, half * 1.15 * 9 / 16, crop.Max.Z);
                crop.Min = new XYZ(-half * 1.15, -half * 1.15 * 9 / 16, crop.Min.Z);
                view.CropBox = crop;
                view.CropBoxActive = true;
                view.CropBoxVisible = false;
                // A large building must not be cut at the back.
                view.get_Parameter(BuiltInParameter.VIEWER_BOUND_ACTIVE_FAR)?.Set(0);
                made.Add(view);
            }
            return "";
        });
        return made;
    }

    /// <summary>The building as the project's own 3D view shows it: the template hides its sample elements there.</summary>
    private BoundingBoxXYZ Extent(IReadOnlyList<View3D> views)
    {
        var shown = views.Where(v => !v.IsPerspective).OrderByDescending(v => v.GetFilters().Count).ThenBy(v => v.Name == "{3D}" ? 0 : 1).FirstOrDefault();
        using var kinds = new ElementMulticategoryFilter(Building);
        var boxes = (shown is null ? new FilteredElementCollector(_doc) : new FilteredElementCollector(_doc, shown.Id)).WherePasses(kinds).WhereElementIsNotElementType().Select(e => e.get_BoundingBox(null)).Where(b => b != null).ToList();
        if (boxes.Count == 0) throw new Refused("لا يوجد مبنى مرسوم بعد لتوضع الكاميرات حوله.");
        return new BoundingBoxXYZ { Min = new XYZ(boxes.Min(b => b.Min.X), boxes.Min(b => b.Min.Y), boxes.Min(b => b.Min.Z)), Max = new XYZ(boxes.Max(b => b.Max.X), boxes.Max(b => b.Max.Y), boxes.Max(b => b.Max.Z)) };
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>
/// Revit writes one drawing file for each sheet. Here every sheet is taken apart by <see cref="DxfSheet"/>, laid beside the others in a
/// drafting view that exists only during the export, and that view is written as one DWG. The project ends exactly as it was.
/// </summary>
internal sealed class CadWriter
{
    private const double MmPerFoot = 304.8;
    private readonly Document _doc;
    public CadWriter(Document doc) => _doc = doc;

    public (string Message, string File) Export(CadRequest request, string folder)
    {
        if (_doc.IsReadOnly) throw new Refused("المشروع مفتوح للقراءة فقط.");
        var sheets = request.SheetKeys.Select(_doc.GetElement).OfType<ViewSheet>().Where(s => !s.IsPlaceholder).OrderBy(s => s.SheetNumber, StringComparer.OrdinalIgnoreCase).ToList();
        if (sheets.Count == 0) throw new Refused("لم تعد اللوحات المختارة موجودة.");
        var name = Package.FileName(request.Name, DateTime.Now);
        var work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "qareen-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var skipped = new List<string>();
            var apart = DxfSheet.Agree(sheets.Select(s => TakeApart(s, request, work, skipped)).ToList());
            var pieces = sheets.Select((s, i) => (Sheet: s, Parts: apart[i])).ToList();
            var mixed = pieces.Where(p => p.Parts.Any(x => !x.IsReal)).Select(p => p.Sheet.SheetNumber).ToList();
            using var group = new TransactionGroup(_doc, "القرين: DWG");
            group.Start();
            try
            {
                var view = Lay(pieces, skipped);
                using var options = Final(request);
                if (!_doc.Export(folder, name, [view], options)) throw new Refused("لم يكتمل تصدير DWG.");
            }
            finally { group.RollBack(); }
            var file = Path.Combine(folder, name + ".dwg");
            if (!File.Exists(file)) throw new Refused("لم يكتب Revit ملف DWG.");
            return ($"جُمعت {Counted.Sheets(sheets.Count)} في ملف واحد:\n{file}\n"
                + (mixed.Count == 0 ? "الأطوال داخله حقيقية." : $"الأطوال حقيقية، إلا المناظر الأصغر المرسومة بمقياس آخر في: {string.Join("، ", mixed)}. خذ أبعادها من الأرقام المكتوبة.")
                + " صورة الشعار لا ينقلها Revit إلى DWG."
                + (skipped.Count > 0 ? $"\nلم يُقرأ جزء من: {string.Join("، ", skipped.Distinct())}" : ""), file);
        }
        finally
        {
            try { Directory.Delete(work, true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Windows clears its temporary folder. */ }
        }
    }

    private IReadOnlyList<CadPart> TakeApart(ViewSheet sheet, CadRequest request, string work, List<string> skipped)
    {
        using var options = request.Setup.Length > 0 ? DXFExportOptions.GetPredefinedOptions(_doc, request.Setup) : new DXFExportOptions { Colors = ExportColorMode.TrueColorPerView, PropOverrides = PropOverrideMode.ByEntity };
        options.FileVersion = ACADVersion.R2018;
        options.TargetUnit = ExportUnit.Millimeter;
        options.TextTreatment = TextTreatment.Exact;
        options.SharedCoords = false;
        var name = sheet.Id.ToString();
        if (!_doc.Export(work, name, [sheet.Id], options)) throw new Refused($"تعذّر تصدير اللوحة {sheet.SheetNumber}.");
        var whole = Path.Combine(work, name + ".dxf");
        IReadOnlyList<CadPart> parts;
        try { parts = DxfSheet.Split(File.ReadAllLines(whole)); }
        catch (FormatException) { throw new Refused($"تعذّرت قراءة اللوحة {sheet.SheetNumber}."); }
        if (parts[0].LeftOut > 0) skipped.Add(sheet.SheetNumber);
        // Hundreds of sheets would not fit in memory together, so only each part's place is kept.
        var safe = string.Concat(sheet.SheetNumber.Split(Path.GetInvalidFileNameChars()));
        var folder = Directory.CreateDirectory(Path.Combine(work, "p" + name)).FullName;
        File.Delete(whole);
        return parts.Select((part, p) =>
        {
            // The block in AutoCAD takes the file's name: the sheet, then its views.
            var file = Path.Combine(folder, p == 0 ? safe + ".dxf" : $"{safe}-{p}.dxf");
            File.WriteAllLines(file, part.Lines, new UTF8Encoding(false));
            return new CadPart([file], part.Scale, part.X, part.Y) { IsReal = part.IsReal };
        }).ToList();
    }

    private ElementId Lay(IReadOnlyList<(ViewSheet Sheet, IReadOnlyList<CadPart> Parts)> pieces, List<string> skipped)
    {
        var kind = new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(t => t.ViewFamily == ViewFamily.Drafting) ?? throw new Refused("لا يوجد نوع Drafting View في هذا المشروع.");
        using var change = new Transaction(_doc, "DWG");
        change.Start();
        var view = ViewDrafting.Create(_doc, kind.Id);
        // Small on paper, or Revit refuses views this wide.
        view.Scale = 1000;
        double left = 0, top = 0, deepest = 0;
        // The paper's size at real scale, before anything is brought in.
        var sizes = pieces.Select(p => (Width: (p.Sheet.Outline.Max.U - p.Sheet.Outline.Min.U) * p.Parts[0].Scale, Height: (p.Sheet.Outline.Max.V - p.Sheet.Outline.Min.V) * p.Parts[0].Scale)).ToList();
        var gap = sizes.Average(s => s.Width) * 0.08;
        var starts = new HashSet<int>();
        foreach (var count in SheetRows.Best(sizes, gap)) starts.Add(starts.Count == 0 ? count : starts.Max() + count);
        for (var n = 0; n < pieces.Count; n++)
        {
            if (starts.Contains(n)) { left = 0; top -= deepest + gap; deepest = 0; }
            var (sheet, parts) = pieces[n];
            var placed = new List<Autodesk.Revit.DB.Element>();
            for (var p = 0; p < parts.Count; p++)
            {
                var file = parts[p].Lines[0];
                using var import = new DWGImportOptions { ColorMode = ImportColorMode.Preserved, Placement = ImportPlacement.Origin, Unit = ImportUnit.Millimeter, ThisViewOnly = true };
                if (!_doc.Import(file, import, view, out var id) || _doc.GetElement(id) is not { } drawing) { skipped.Add(sheet.SheetNumber); continue; }
                drawing.Pinned = false;
                if (Math.Abs(parts[p].Scale - 1) > 1e-6)
                {
                    if (_doc.GetElement(drawing.GetTypeId())?.get_Parameter(BuiltInParameter.IMPORT_SCALE) is not { IsReadOnly: false } scale) throw new Refused("لم يسمح Revit بتكبير الإطار.");
                    scale.Set(parts[p].Scale);
                    _doc.Regenerate();
                }
                ElementTransformUtils.MoveElement(_doc, id, new XYZ(parts[p].X / MmPerFoot, parts[p].Y / MmPerFoot, 0));
                placed.Add(drawing);
            }
            _doc.Regenerate();
            if (placed.Count == 0 || placed[0].get_BoundingBox(view) is not { } frame) continue;
            ElementTransformUtils.MoveElements(_doc, placed.Select(d => d.Id).ToList(), new XYZ(left - frame.Min.X, top - frame.Max.Y, 0));
            left += frame.Max.X - frame.Min.X + gap;
            deepest = Math.Max(deepest, frame.Max.Y - frame.Min.Y);
        }
        if (change.Commit() != TransactionStatus.Committed) throw new Refused("لم يقبل Revit تجميع اللوحات.");
        return view.Id;
    }

    private DWGExportOptions Final(CadRequest request)
    {
        var options = request.Setup.Length > 0 ? DWGExportOptions.GetPredefinedOptions(_doc, request.Setup) : new DWGExportOptions { Colors = ExportColorMode.TrueColorPerView, PropOverrides = PropOverrideMode.ByEntity };
        options.MergedViews = true;
        options.SharedCoords = false;
        options.TextTreatment = TextTreatment.Exact;
        options.FileVersion = request.Version switch { CadVersion.R2013 => ACADVersion.R2013, CadVersion.R2010 => ACADVersion.R2010, CadVersion.R2007 => ACADVersion.R2007, _ => ACADVersion.R2018 };
        options.TargetUnit = request.Unit switch { CadUnit.Centimeter => ExportUnit.Centimeter, CadUnit.Meter => ExportUnit.Meter, CadUnit.Inch => ExportUnit.Inch, CadUnit.Foot => ExportUnit.Foot, _ => ExportUnit.Millimeter };
        return options;
    }
}

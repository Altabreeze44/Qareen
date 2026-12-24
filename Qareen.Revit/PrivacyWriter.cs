using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>Finds and removes names, logos and computer paths from the template file, so it can be shared with everyone.</summary>
internal sealed class PrivacyWriter
{
    private readonly Document _doc;
    public PrivacyWriter(Document doc) => _doc = doc;

    public static IReadOnlyList<string> Find(Document doc, IReadOnlyList<Field> fields, IEnumerable<ContainerCode> containers)
    {
        var found = fields.Where(PrivacyRules.IsPersonal).Select(f => $"{f.Label}: {f.Value}").ToList();
        if (Text(doc.ProjectInformation.Author).Length > 0) found.Add("المؤلف: " + doc.ProjectInformation.Author);
        if (Mark(doc) != null) found.Add("الشعار المرسوم في إطارات اللوحات");
        var codes = containers.Count(c => PrivacyRules.CleanContainer(c.Code) != null);
        if (codes > 0) found.Add($"رمز المكتب في كود {codes} لوحة");
        found.AddRange(People(doc).GroupBy(p => p.Box.AsString().Trim()).Select(g => $"اسم في خانات اللوحات: {g.Key} ({g.Count()})"));
        found.AddRange(Pictures(doc).Select(p => (p.IsUsed ? "صورة موضوعة تحمل مسار جهاز: " : "صورة غير مستخدمة تحمل مسار جهاز: ") + p.Type.Path));
        found.AddRange(Links(doc).Select(l => "ملف مرتبط بمسار جهاز، غيّره من Manage: " + l));
        var idle = IdleFrames(doc);
        if (idle.Count > 0) found.Add("إطارات لا تستعملها أي لوحة وقد تحمل شعارًا قديمًا، احذفها: " + string.Join("، ", idle));
        return found;
    }

    public string Clean(ProjectState state)
    {
        var info = _doc.ProjectInformation;
        var kept = 0;
        // One step: if the names cannot be removed, the logo comes back too.
        using var whole = new TransactionGroup(_doc, "القرين: إزالة البيانات الخاصة");
        whole.Start();
        // Logos first: if a title block refuses, nothing else has changed yet.
        var logo = Path.Combine(Path.GetTempPath(), $"qareen-{Guid.NewGuid():N}.png");
        try
        {
            DrawPlaceholder(logo);
            new IdentityWriter(_doc).Apply(logo, state.Main, state.Accent);
        }
        finally { try { File.Delete(logo); } catch (IOException) { /* Windows clears its temporary folder. */ } }

        var said = Companion.Change(_doc, "إزالة البيانات الخاصة", () =>
        {
            foreach (var field in state.Fields.Where(PrivacyRules.IsPersonal))
            {
                var builtIn = Reader.BuiltIn.FirstOrDefault(b => "built:" + b.Name == field.Key);
                var parameter = builtIn.Name != null ? info.get_Parameter(builtIn.Id) : info.get_Parameter(new Guid(field.Key));
                if (parameter?.Set(PrivacyRules.Neutral(field.Name)) != true) throw new Refused($"لا يمكن الكتابة في {field.Name}.");
            }
            info.Author = "";
            foreach (var sheet in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
                if (sheet.get_Parameter(Template.SheetContainer) is { IsReadOnly: false } code && PrivacyRules.CleanContainer(code.AsString() ?? "") is { } clean) code.Set(clean);
            foreach (var (box, role) in People(_doc)) if (box.IsReadOnly || !box.Set(role)) throw new Refused($"لا يمكن الكتابة في {box.Definition.Name}.");
            var pictures = Pictures(_doc);
            kept = pictures.Count(p => p.IsUsed);
            _doc.Delete(pictures.Where(p => !p.IsUsed).Select(p => p.Type.Id).ToList());
            if (Mark(_doc) is { } mark) _doc.Delete(mark.Id);
            // Every schedule stores the values it last showed, and old names would stay in the file; a redraw replaces them.
            foreach (var schedule in new FilteredElementCollector(_doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>().Where(s => !s.IsInternalKeynoteSchedule).ToList())
            {
                var shown = schedule.Definition.ShowHeaders;
                schedule.Definition.ShowHeaders = !shown;
                _doc.Regenerate();
                schedule.Definition.ShowHeaders = shown;
                schedule.RefreshData();
            }
            return "نُزعت الأسماء من بيانات المشروع وخانات اللوحات، والشعار من الإطارات المستعملة، ومسارات الصور. لا يصل هذا إلى ما بداخل العائلات المحمّلة ولا إلى مسارات الملفات المرتبطة. احفظ الملف باسم جديد، ثم أعد الفحص عليه."
                + (kept > 0 ? $"\nبقيت {kept} صورة موضوعة في لوحات أو مناظر، راجعها بنفسك." : "");
        });
        whole.Assimilate();
        return said;
    }

    /// <summary>The four signature boxes of every sheet that hold a person's name, with the role to write instead.</summary>
    private static IReadOnlyList<(Parameter Box, string Role)> People(Document doc)
    {
        (BuiltInParameter Id, string Role)[] boxes = [(BuiltInParameter.SHEET_DESIGNED_BY, "المصمم"), (BuiltInParameter.SHEET_DRAWN_BY, "الرسام"), (BuiltInParameter.SHEET_CHECKED_BY, "المراجع"), (BuiltInParameter.SHEET_APPROVED_BY, "المعتمد")];
        return new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).SelectMany(s => boxes.Select(b => (Box: s.get_Parameter(b.Id), b.Role))).Where(b => b.Box != null && PrivacyRules.IsPerson(b.Box.AsString())).ToList();
    }

    private static IReadOnlyList<string> Links(Document doc) => ExternalFileUtils.GetAllExternalFileReferences(doc).Select(id => doc.GetElement(id)?.GetExternalFileReference())
        .Where(r => r != null && r.PathType == PathType.Absolute).Select(r => ModelPathUtils.ConvertModelPathToUserVisiblePath(r!.GetPath())).Where(p => PrivacyRules.NamesOwner(p)).ToList();

    private static IReadOnlyList<string> IdleFrames(Document doc)
    {
        var worn = new HashSet<ElementId>(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Select(t => t.Symbol.Family.Id));
        return new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().Where(f => f.FamilyCategory?.Id == new ElementId(BuiltInCategory.OST_TitleBlocks) && !worn.Contains(f.Id)).Select(f => f.Name).ToList();
    }

    private static string Text(string? value) => (value ?? "").Trim();
    private static Family? Mark(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().FirstOrDefault(f => f.Name == Template.LogoFamily);

    private static IReadOnlyList<(ImageType Type, bool IsUsed)> Pictures(Document doc)
    {
        var placed = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(ImageInstance)).Select(i => i.GetTypeId()));
        return new FilteredElementCollector(doc).OfClass(typeof(ImageType)).Cast<ImageType>().Where(i => PrivacyRules.NamesOwner(i.Path) && !i.Path.StartsWith(IdentityWriter.Neutral, StringComparison.OrdinalIgnoreCase)).Select(i => (i, placed.Contains(i.Id))).ToList();
    }

    /// <summary>A white frame that says where the office's logo goes; it is printed on the main colour.</summary>
    private static void DrawPlaceholder(string file)
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(null, new Pen(Brushes.White, 8), new Rect(24, 24, 552, 552));
            var text = new System.Windows.Media.FormattedText("شعار\nالمكتب", CultureInfo.GetCultureInfo("ar-SA"), FlowDirection.RightToLeft, new Typeface("Dubai, Segoe UI"), 118, Brushes.White, 1) { TextAlignment = TextAlignment.Center };
            context.DrawText(text, new System.Windows.Point(300, (600 - text.Height) / 2));
        }
        var bitmap = new RenderTargetBitmap(600, 600, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        png.Save(stream);
    }
}

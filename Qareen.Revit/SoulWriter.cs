using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>Improves a file that was not made from the Arabic template: single settings, or the template's own standards brought in.</summary>
internal static class SoulWriter
{
    public static string MakeMetric(Document doc)
    {
        var units = new Units(UnitSystem.Metric);
        units.SetFormatOptions(SpecTypeId.Length, new FormatOptions(UnitTypeId.Meters) { Accuracy = 0.01 });
        doc.SetUnits(units);
        return "صارت الأطوال بالمتر والمساحات بالمتر المربع. لم يتغير حجم أي عنصر.";
    }

    public static string MoveTo(Document doc, Core.City city)
    {
        var site = doc.SiteLocation;
        site.Latitude = city.Latitude * Math.PI / 180;
        site.Longitude = city.Longitude * Math.PI / 180;
        site.PlaceName = city.Name;
        // Revit works the zone out again from the coordinates; the Kingdom has one.
        site.TimeZone = 3;
        return $"موقع المشروع الآن: {city.Name}.";
    }

    /// <summary>Copies the file as last saved, beside itself. Null when there is no local file to copy.</summary>
    public static string? Backup(Document doc)
    {
        if (!Path.IsPathRooted(doc.PathName) || !File.Exists(doc.PathName)) return null;
        var copy = Path.Combine(Path.GetDirectoryName(doc.PathName)!, Package.FileName(Path.GetFileNameWithoutExtension(doc.PathName) + " - قبل القرين", DateTime.Now) + Path.GetExtension(doc.PathName));
        try { File.Copy(doc.PathName, copy, false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new Refused("لم تُحفظ نسخة احتياطية، فلم يبدأ التغيير: " + error.Message); }
        return copy;
    }

    public static string Delete(Document doc, IReadOnlyList<string> keys)
    {
        // Asked again now: something may have been placed since the list was shown.
        var spare = SoulReader.Spares(doc).ToDictionary(s => s.Key);
        var going = keys.Where(spare.ContainsKey).Select(k => doc.GetElement(k)).Where(e => e != null).Select(e => e.Id).ToList();
        if (going.Count == 0) throw new Refused("لم يعد في المحدد ما هو غير مستخدم، فلم يُحذف شيء.");
        var copy = Backup(doc);
        return Companion.Change(doc, "حذف غير المستخدم", () =>
        {
            doc.Delete(going);
            var kept = keys.Count - going.Count;
            return $"حُذف {going.Count}." + (kept > 0 ? $" وبقي {kept} صار مستخدمًا." : "") + Kept(copy);
        });
    }

    private static string Kept(string? copy) => copy is null ? " للرجوع: Ctrl+Z." : $" للرجوع: Ctrl+Z، أو النسخة المحفوظة:\n{copy}";

    private sealed class Offer
    {
        public Offer(GiftKind kind, string name, ElementId id) { Kind = kind; Name = name; Id = id; }
        public GiftKind Kind { get; }
        public string Name { get; }
        public ElementId Id { get; }
    }

    public static IReadOnlyList<Gift> Inspect(UIApplication app, Document doc, string templateFile) => With(app, doc, templateFile, source =>
        Missing(source, doc).GroupBy(o => o.Kind).Select(g => new Gift(g.Key, g.Select(o => o.Name).ToList()))
            .Concat([new Gift(GiftKind.Parameters, MissingBindings(source, doc).Select(b => b.Parameter.Name).ToList())]).Where(g => g.Names.Count > 0 || g.IsRequired).OrderBy(g => g.Kind).ToList());

    public static string Give(UIApplication app, Document doc, string templateFile, IReadOnlyList<GiftKind> kinds) => With(app, doc, templateFile, source =>
    {
        if (doc.IsReadOnly) throw new Refused("المشروع مفتوح للقراءة فقط.");
        var offers = Missing(source, doc).Where(o => kinds.Contains(o.Kind)).ToList();
        var copy = Backup(doc);
        return Companion.Change(doc, "روح التمبلت", () =>
        {
            var bound = Bind(app, source, doc);
            doc.Regenerate();
            foreach (var kind in offers.GroupBy(o => o.Kind).OrderBy(g => g.Key))
            {
                using var options = new CopyPasteOptions();
                options.SetDuplicateTypeNamesHandler(new KeepOwn());
                ElementTransformUtils.CopyElements(source, kind.Select(o => o.Id).ToList(), doc, Transform.Identity, options);
            }
            doc.Regenerate();
            Label(source, doc, offers.Where(o => o.Kind == GiftKind.Elements));
            var staged = Stage(source, doc);
            return $"دخلت روح التمبلت: {bound} بارامتر و{offers.Count} من القوالب والإطارات والعناصر والأنماط." + (staged > 0 ? $" ودخلت {staged} لوحة في خطة العمل." : "") + Kept(copy);
        });
    });

    /// <summary>The file's own type stays when both have the name.</summary>
    private sealed class KeepOwn : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args) => DuplicateTypeAction.UseDestinationTypes;
    }

    private static string FullName(ElementType type) => $"{type.FamilyName}: {type.Name}";

    /// <summary>Everything the template offers, by name; frames only if its own sheets wear them, view templates only if not retired.</summary>
    private static IEnumerable<Offer> Offers(Document doc, bool everything)
    {
        foreach (var view in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => v.IsTemplate && (everything || GiftRules.IsArabic(v.Name) && !Reader.IsOld(v.Name)))) yield return new Offer(GiftKind.ViewTemplates, view.Name, view.Id);
        var worn = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().Select(t => t.GetTypeId()).ToHashSet();
        foreach (var type in new FilteredElementCollector(doc).WhereElementIsElementType().OfType<ElementType>())
        {
            if (type.Category?.Id == new ElementId(BuiltInCategory.OST_TitleBlocks)) { if (everything || worn.Contains(type.Id)) yield return new Offer(GiftKind.Frames, FullName(type), type.Id); }
            else if (type is TextNoteType or DimensionType) { if (everything || GiftRules.IsArabic(type.Name)) yield return new Offer(GiftKind.Styles, FullName(type), type.Id); }
            else if (everything || Reader.Text(type, Template.ElementCode).Trim().Length > 0) yield return new Offer(GiftKind.Elements, FullName(type), type.Id);
        }
    }

    private static IReadOnlyList<Offer> Missing(Document source, Document doc)
    {
        var present = Offers(doc, true).ToLookup(o => o.Kind, o => o.Name);
        return Offers(source, false).GroupBy(o => o.Kind).SelectMany(g =>
        {
            var lacking = new HashSet<string>(GiftRules.Missing(g.Select(o => o.Name), present[g.Key]));
            return g.Where(o => lacking.Remove(o.Name));
        }).ToList();
    }

    private static IEnumerable<(SharedParameterElement Parameter, InternalDefinition Definition, ElementBinding Binding)> Bindings(Document doc)
    {
        var each = doc.ParameterBindings.ForwardIterator();
        while (each.MoveNext())
            if (each.Key is InternalDefinition definition && each.Current is ElementBinding binding && doc.GetElement(definition.Id) is SharedParameterElement shared) yield return (shared, definition, binding);
    }

    private static IReadOnlyList<(SharedParameterElement Parameter, InternalDefinition Definition, ElementBinding Binding)> MissingBindings(Document source, Document doc)
    {
        var have = Bindings(doc).Select(b => b.Parameter.GuidValue).ToHashSet();
        return Bindings(source).Where(b => !have.Contains(b.Parameter.GuidValue)).ToList();
    }

    /// <summary>Same GUIDs as the template, so everything the companion knows works at once. The user's own shared parameter file is put back.</summary>
    private static int Bind(UIApplication app, Document source, Document doc)
    {
        var missing = MissingBindings(source, doc);
        if (missing.Count == 0) return 0;
        var bound = 0;
        var revit = app.Application;
        var own = revit.SharedParametersFilename;
        var file = Path.Combine(Path.GetTempPath(), $"qareen-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(file, "");
            revit.SharedParametersFilename = file;
            var group = revit.OpenSharedParameterFile().Groups.Create("Qareen");
            foreach (var (parameter, definition, binding) in missing)
            {
                var categories = revit.Create.NewCategorySet();
                foreach (Category category in binding.Categories) if (Category.GetCategory(doc, category.Id) is { AllowsBoundParameters: true } same) categories.Insert(same);
                if (categories.IsEmpty) continue;
                var copy = group.Definitions.Create(new ExternalDefinitionCreationOptions(definition.Name, definition.GetDataType()) { GUID = parameter.GuidValue, Visible = definition.Visible });
                Binding target = binding is TypeBinding ? revit.Create.NewTypeBinding(categories) : revit.Create.NewInstanceBinding(categories);
                if (!doc.ParameterBindings.Insert(copy, target, definition.GetGroupTypeId())) throw new Refused($"لم يقبل Revit البارامتر {definition.Name}.");
                bound++;
            }
            return bound;
        }
        finally
        {
            revit.SharedParametersFilename = own;
            try { File.Delete(file); } catch (IOException) { /* Windows clears its temporary folder. */ }
        }
    }

    /// <summary>Copied types arrive without the values of parameters that were bound a moment ago.</summary>
    private static void Label(Document source, Document doc, IEnumerable<Offer> elements)
    {
        var here = new FilteredElementCollector(doc).WhereElementIsElementType().OfType<ElementType>().ToLookup(FullName, StringComparer.OrdinalIgnoreCase);
        foreach (var offer in elements)
        {
            var from = (ElementType)source.GetElement(offer.Id);
            foreach (var to in here[offer.Name].Where(t => t.Category?.Id == from.Category?.Id))
                foreach (var id in new[] { Template.ElementCode, Template.ElementUse, Template.ElementStage })
                    if (to.get_Parameter(id) is { IsReadOnly: false } parameter && string.IsNullOrEmpty(parameter.AsString())) parameter.Set(Reader.Text(from, id));
        }
    }

    /// <summary>Old sheets join the work plan by what they show; a sheet that says nothing stays outside for the user.</summary>
    private static int Stage(Document source, Document doc)
    {
        static IEnumerable<ViewSheet> Sheets(Document d) => new FilteredElementCollector(d).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => !s.IsPlaceholder);
        static ViewRole Shows(ViewSheet s)
        {
            var main = GiftRules.MainRole(s.GetAllPlacedViews().Select(id => Reader.RoleOf(s.Document.GetElement(id) as View)));
            return main != ViewRole.None ? main : new FilteredElementCollector(s.Document, s.Id).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>().Any(i => !i.IsTitleblockRevisionSchedule) ? ViewRole.Schedule : ViewRole.None;
        }
        var stages = GiftRules.StagesByRole(Sheets(source).Select(s => (Shows(s), Reader.Text(s, Template.SheetStage))));
        var count = 0;
        foreach (var sheet in Sheets(doc).ToList())
        {
            if (sheet.get_Parameter(Template.SheetStage) is not { IsReadOnly: false } stage || !string.IsNullOrWhiteSpace(stage.AsString()) || !stages.TryGetValue(Shows(sheet), out var title)) continue;
            stage.Set(title);
            if (sheet.get_Parameter(Template.SheetStatus) is { IsReadOnly: false } status && string.IsNullOrWhiteSpace(status.AsString())) status.Set(SheetStates.Name(SheetState.NotStarted));
            count++;
        }
        return count;
    }

    /// <summary>Opens the template unseen, unless it is already open, and closes it unsaved.</summary>
    private static T With<T>(UIApplication app, Document doc, string file, Func<Document, T> use)
    {
        if (string.Equals(doc.PathName, file, StringComparison.OrdinalIgnoreCase)) throw new Refused("هذا هو ملف التمبلت نفسه.");
        if (app.Application.Documents.Cast<Document>().FirstOrDefault(d => string.Equals(d.PathName, file, StringComparison.OrdinalIgnoreCase)) is { } open) return Checked(open);
        app.DialogBoxShowing += SkipLostLinks;
        Document? source = null;
        try
        {
            try { source = app.Application.OpenDocumentFile(file); }
            catch (Autodesk.Revit.Exceptions.ApplicationException error) { throw new Refused("تعذّر فتح التمبلت، وقد يكون محفوظًا بإصدار أحدث من Revit: " + error.Message); }
            return Checked(source);
        }
        finally { app.DialogBoxShowing -= SkipLostLinks; source?.Close(false); }

        T Checked(Document template) => new FilteredElementCollector(template).OfClass(typeof(SharedParameterElement)).Cast<SharedParameterElement>().Any(p => p.GuidValue == Template.SheetStage)
            ? use(template) : throw new Refused("هذا الملف ليس التمبلت العربي. اختر ملف التمبلت نفسه.");
    }

    /// <summary>A missing picture inside the template does not concern this file: "ignore and continue".</summary>
    private static void SkipLostLinks(object? sender, DialogBoxShowingEventArgs e) { if (e is TaskDialogShowingEventArgs { DialogId: "TaskDialog_Unresolved_References" } dialog) dialog.OverrideResult(1002); }
}

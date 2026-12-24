using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Qareen.Core;
using Opening = Qareen.Core.Opening;

namespace Qareen.Revit;

/// <summary>Reads the door and window types, and carries out an <see cref="OpeningPlan"/> as one undo step.</summary>
internal static class OpeningWriter
{
    private const double MmPerFoot = 304.8;

    /// <summary>What may differ between two copies of one type: its names and numbers. Notes count, they may be all that tells steel from wood.</summary>
    private static readonly HashSet<ElementId> Labels = new(new[]
    {
        BuiltInParameter.ALL_MODEL_TYPE_MARK,
        BuiltInParameter.SYMBOL_NAME_PARAM, BuiltInParameter.ALL_MODEL_TYPE_NAME, BuiltInParameter.SYMBOL_FAMILY_AND_TYPE_NAMES_PARAM, BuiltInParameter.IFC_TYPE_GUID,
        BuiltInParameter.FAMILY_WIDTH_PARAM, BuiltInParameter.FAMILY_HEIGHT_PARAM, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.WINDOW_HEIGHT,
    }.Select(p => new ElementId(p)));

    public static IReadOnlyList<Opening> Read(Document doc)
    {
        var found = new List<Opening>();
        var legends = new HashSet<ElementId>(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_LegendComponents).WhereElementIsNotElementType().Select(l => l.get_Parameter(BuiltInParameter.LEGEND_COMPONENT)?.AsElementId() ?? ElementId.InvalidElementId));
        foreach (var category in new[] { BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows })
        {
            var drawn = new FilteredElementCollector(doc).OfCategory(category).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToLookup(i => i.GetTypeId());
            foreach (var type in new FilteredElementCollector(doc).OfCategory(category).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>())
            {
                var door = category == BuiltInCategory.OST_Doors;
                found.Add(new Opening(type.UniqueId, door, type.FamilyName, type.Name)
                {
                    Code = Text(type, Template.ElementCode), Use = Text(type, Template.ElementUse), Mark = type.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK)?.AsString() ?? "",
                    Width = Measure(type, BuiltInParameter.FAMILY_WIDTH_PARAM, door ? BuiltInParameter.DOOR_WIDTH : BuiltInParameter.WINDOW_WIDTH),
                    Height = Measure(type, BuiltInParameter.FAMILY_HEIGHT_PARAM, door ? BuiltInParameter.DOOR_HEIGHT : BuiltInParameter.WINDOW_HEIGHT),
                    Count = drawn[type.Id].Count(), Drawn = drawn[type.Id].Select(i => i.UniqueId).ToList(), Nature = Nature(type),
                    IsHeld = legends.Contains(type.Id) || drawn[type.Id].Any(i => i.GroupId != ElementId.InvalidElementId || i.SuperComponent != null),
                });
            }
        }
        return found;
    }

    /// <summary>Call inside one change: anything refused undoes all of it.</summary>
    public static string Write(Document doc, OpeningPlan plan)
    {
        var moved = 0;
        foreach (var (from, to) in plan.Merges)
        {
            var old = Find(doc, from);
            var kept = Find(doc, to);
            foreach (var one in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(i => i.GetTypeId() == old.Id).ToList()) { one.ChangeTypeId(kept.Id); moved++; }
        }
        doc.Regenerate();
        var gone = plan.Merges.Select(m => Find(doc, m.From)).Select(t => t.Id).ToList();
        int Placed() => new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).GetElementCount();
        var before = Placed();
        if (gone.Count > 0) doc.Delete(gone);
        if (Placed() != before) throw new Refused("حذف النوع المكرر كان سيحذف معه عناصر مرسومة، فلم يتغير شيء.");
        foreach (var (type, code) in plan.Codes) Set(Find(doc, type).get_Parameter(Template.ElementCode), code, "عنصر_الكود");
        foreach (var (type, mark) in plan.Marks) Set(Find(doc, type).get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK), mark, "Type Mark");
        foreach (var (type, name) in plan.Names) Find(doc, type).Name = name;
        return $"الأبواب والنوافذ: دُمج {plan.Merges.Count} نوع مكرر وانتقل {moved} عنصر، وصُحّح {plan.Names.Count} اسم و{plan.Codes.Count} كود و{plan.Marks.Count} رمز. الجداول محدّثة.";
    }

    private static FamilySymbol Find(Document doc, Opening opening) => doc.GetElement(opening.Key) as FamilySymbol ?? throw new Refused($"النوع «{opening.Name}» لم يعد في المشروع. أعد الفحص.");
    private static string Text(Autodesk.Revit.DB.Element element, Guid id) => (element.get_Parameter(id)?.AsString() ?? "").Trim();

    private static void Set(Parameter? parameter, string value, string name)
    {
        if (parameter is null) throw new Refused($"البارامتر {name} غير موجود في هذا المشروع.");
        if (parameter.IsReadOnly || !parameter.Set(value)) throw new Refused($"لا يمكن الكتابة في {name}.");
    }

    private static double? Measure(FamilySymbol type, params BuiltInParameter[] ids) => ids.Select(id => type.get_Parameter(id)).Where(p => p is { HasValue: true, StorageType: StorageType.Double } && p.AsDouble() > 0).Select(p => (double?)(p!.AsDouble() * MmPerFoot)).FirstOrDefault();

    private static string Nature(FamilySymbol type) => string.Join("|", type.Parameters.Cast<Parameter>()
        .Where(p => p.HasValue && !Labels.Contains(p.Id) && !IsOwnKeynote(type, p) && !(p.IsShared && (p.GUID == Template.ElementCode || p.GUID == Template.ElementUse)))
        .Select(p => p.Definition.Name + "=" + Raw(p)).Where(t => !t.EndsWith("=", StringComparison.Ordinal)).OrderBy(t => t, StringComparer.Ordinal));

    /// <summary>The template's keynotes repeat the code, and Revit leaves them out of a copy.</summary>
    private static bool IsOwnKeynote(FamilySymbol type, Parameter p) => p.Id == new ElementId(BuiltInParameter.KEYNOTE_PARAM) && p.AsString() is { Length: > 0 } key && key == Text(type, Template.ElementCode);

    /// <summary>The stored value: what Revit shows is rounded to the project's units, and 40 mm would equal 44.</summary>
    private static string Raw(Parameter p) => p.StorageType switch
    {
        StorageType.String => p.AsString() ?? "",
        StorageType.Double => Math.Round(p.AsDouble(), 6).ToString(System.Globalization.CultureInfo.InvariantCulture),
        StorageType.Integer => p.AsInteger().ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => p.AsElementId() is { } id && id != ElementId.InvalidElementId ? id.ToString() : "",
    };
}

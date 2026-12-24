using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Qareen.Core;
using Place = Qareen.Core.Place;

namespace Qareen.Revit;

/// <summary>Reads the settings of any project or template, and what nothing in it uses. Never changes it.</summary>
internal static class SoulReader
{
    private static IEnumerable<T> All<T>(Document doc) where T : Autodesk.Revit.DB.Element => new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>();

    public static SoulFacts Read(Document doc)
    {
        var views = All<View>(doc).ToList();
        var templates = views.Where(v => v.IsTemplate).ToList();
        var sheets = views.OfType<ViewSheet>().Where(s => !s.IsPlaceholder).ToList();
        var placed = sheets.SelectMany(s => s.GetAllPlacedViews()).ToHashSet();
        var titled = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().Select(t => t.OwnerViewId).ToHashSet();
        var filled = All<ScheduleSheetInstance>(doc).Where(s => !s.IsTitleblockRevisionSchedule).Select(s => s.OwnerViewId)
            .Concat(new FilteredElementCollector(doc).WherePasses(new ElementMulticlassFilter([typeof(TextNote), typeof(ImageInstance)])).Select(e => e.OwnerViewId)).ToHashSet();
        var planned = views.OfType<ViewPlan>().Where(p => !p.IsTemplate && p.GenLevel != null).Select(p => p.GenLevel.Id).ToHashSet();
        var worn = WornTemplates(doc, views);
        var levels = All<Level>(doc).ToList();
        var used = All<FamilyInstance>(doc).Select(i => i.Symbol.Family.Id).ToHashSet();
        var families = All<Family>(doc).ToList();
        var warnings = doc.GetWarnings();
        var info = doc.ProjectInformation;
        var printed = new[] { ("اسم المشروع", info.Name), ("رقم المشروع", info.Number), ("العميل", info.ClientName), ("العنوان", info.Address) };
        string[] untouched = ["Project Name", "Project Number", "Owner", "Enter address here", "0001"];

        static Place Of(Autodesk.Revit.DB.Element e, string? name = null) => new(name ?? e.Name, e.UniqueId);
        static string Sheet(ViewSheet s) => $"{s.SheetNumber} {s.Name}";
        return new SoulFacts
        {
            IsTemplateFile = doc.PathName.EndsWith(".rte", StringComparison.OrdinalIgnoreCase),
            HasModel = All<Wall>(doc).Any() || All<Floor>(doc).Any(),
            IsMetric = doc.DisplayUnitSystem == DisplayUnit.METRIC,
            LengthUnit = LabelUtils.GetLabelForUnit(doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId()),
            Place = doc.SiteLocation.PlaceName,
            PlaceIsInside = Core.City.IsInside(Degrees(doc.SiteLocation.Latitude), Degrees(doc.SiteLocation.Longitude)),
            NorthDegrees = Degrees(doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero)?.Angle ?? 0),
            Phases = doc.Phases.Cast<Phase>().Select(p => p.Name).ToList(),
            StartingView = doc.GetElement(StartingViewSettings.GetStartingViewSettings(doc).ViewId)?.Name ?? "",
            EmptyInfo = printed.Where(p => string.IsNullOrWhiteSpace(p.Item2) || untouched.Contains(p.Item2.Trim(), StringComparer.OrdinalIgnoreCase)).Select(p => p.Item1).ToList(),
            Levels = levels.Select(l => new LevelInfo(l.UniqueId, l.Name, l.Elevation * Reader.MetresPerFoot)).ToList(),
            LevelsWithoutPlan = levels.Where(l => !planned.Contains(l.Id)).Select(l => l.Name).ToList(),
            ViewTemplates = templates.Select(v => v.Name).OrderBy(n => n, StringComparer.CurrentCulture).ToList(),
            UnusedViewTemplates = templates.Where(v => !worn.Contains(v.Id)).Select(v => v.Name).ToList(),
            LooseViews = views.Where(v => placed.Contains(v.Id) && v.ViewTemplateId == ElementId.InvalidElementId && Reader.RoleOf(v) is ViewRole.Plan or ViewRole.Elevation or ViewRole.Section or ViewRole.Model3D).Select(v => Of(v)).ToList(),
            ViewsOffSheets = views.Count(v => !v.IsTemplate && !placed.Contains(v.Id) && Reader.RoleOf(v) is ViewRole.Plan or ViewRole.Elevation or ViewRole.Section or ViewRole.Model3D or ViewRole.Drafting),
            ViewBrowser = BrowserOrganization.GetCurrentBrowserOrganizationForViews(doc)?.Name ?? "",
            SheetCount = sheets.Count,
            SheetsWithoutFrame = sheets.Where(s => !titled.Contains(s.Id)).Select(s => Of(s, Sheet(s))).ToList(),
            EmptySheets = sheets.Where(s => s.GetAllPlacedViews().Count == 0 && !filled.Contains(s.Id)).Select(s => Of(s, Sheet(s))).ToList(),
            Frames = families.Where(f => f.FamilyCategory?.Id == new ElementId(BuiltInCategory.OST_TitleBlocks)).Select(f => f.Name).ToList(),
            SheetBrowser = BrowserOrganization.GetCurrentBrowserOrganizationForSheets(doc)?.Name ?? "",
            PrintSets = All<ViewSheetSet>(doc).Select(s => s.Name).ToList(),
            Revisions = All<Revision>(doc).Count(),
            TextStyles = All<TextNoteType>(doc).Select(t => t.Name).ToList(),
            LostFonts = LostFonts(doc),
            DimensionStyles = All<DimensionType>(doc).Count(),
            LineStyles = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines).SubCategories.Size,
            ImportedLineStyles = All<LinePatternElement>(doc).Count(p => p.Name.StartsWith("IMPORT-", StringComparison.OrdinalIgnoreCase)),
            Filters = All<ParameterFilterElement>(doc).Count(),
            KeynoteFile = KeynoteFile(doc),
            Families = families.Count(f => !f.IsInPlace),
            UnusedFamilies = families.Count(f => !f.IsInPlace && !used.Contains(f.Id)),
            InPlaceFamilies = families.Where(f => f.IsInPlace).Select(f => new Place(f.Name, All<FamilyInstance>(doc).FirstOrDefault(i => i.Symbol.Family.Id == f.Id)?.UniqueId ?? f.UniqueId)).ToList(),
            Materials = All<Material>(doc).Select(m => m.Name).ToList(),
            Warnings = warnings.GroupBy(w => w.GetDescriptionText()).Select(g => $"{g.Key} ({g.Count()})").ToList(),
            WarningKeys = warnings.SelectMany(w => w.GetFailingElements()).Distinct().Select(doc.GetElement).Where(e => e != null).Select(e => e.UniqueId).ToList(),
            LostLinks = Reader.MissingLinks(doc).Select(p => Path.GetFileName(p)).ToList(),
            ImportedCad = All<ImportInstance>(doc).Where(i => !i.IsLinked).Select(i => Of(i, i.Category?.Name ?? i.Name)).ToList(),
            LooseRooms = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<SpatialElement>().Where(r => r.Area <= 0).Select(r => Of(r)).ToList(),
            Megabytes = File.Exists(doc.PathName) ? new FileInfo(doc.PathName).Length / 1048576.0 : 0,
        };
    }

    private static double Degrees(double radians) => radians * 180 / Math.PI;

    private static string KeynoteFile(Document doc)
    {
        if (KeynoteTable.GetKeynoteTable(doc) is not { } table || !table.IsExternalFileReference()) return "";
        return Path.GetFileName(ModelPathUtils.ConvertModelPathToUserVisiblePath(table.GetExternalFileReference().GetPath()));
    }

    /// <summary>Compared with both font lists of Windows: one names "Arial Narrow", the other only "Arial".</summary>
    private static IReadOnlyList<string> LostFonts(Document doc)
    {
        using var installed = new System.Drawing.Text.InstalledFontCollection();
        var known = new HashSet<string>(installed.Families.Select(f => f.Name).Concat(System.Windows.Media.Fonts.SystemFontFamilies.SelectMany(f => f.FamilyNames.Values)), StringComparer.OrdinalIgnoreCase);
        return All<TextNoteType>(doc).Select(t => (Type: t.Name, Font: t.get_Parameter(BuiltInParameter.TEXT_FONT)?.AsString() ?? "")).Where(t => t.Font.Length > 0 && !known.Contains(t.Font))
            .GroupBy(t => t.Font, StringComparer.OrdinalIgnoreCase).Select(g => $"{g.Key} ({g.Count()} نمط)").ToList();
    }

    private static HashSet<ElementId> WornTemplates(Document doc, IEnumerable<View> views) =>
        views.Where(v => !v.IsTemplate).Select(v => v.ViewTemplateId).Concat(All<ViewFamilyType>(doc).Select(t => t.DefaultTemplateId)).ToHashSet();

    private static readonly BuiltInCategory[] Modelled =
    [
        BuiltInCategory.OST_Furniture, BuiltInCategory.OST_FurnitureSystems, BuiltInCategory.OST_Casework, BuiltInCategory.OST_GenericModel, BuiltInCategory.OST_SpecialityEquipment, BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_LightingFixtures, BuiltInCategory.OST_ElectricalFixtures, BuiltInCategory.OST_ElectricalEquipment, BuiltInCategory.OST_MechanicalEquipment, BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_StructConnections, BuiltInCategory.OST_Planting, BuiltInCategory.OST_Parking, BuiltInCategory.OST_Site, BuiltInCategory.OST_Entourage,
    ];

    /// <summary>What nothing uses, by Revit's own reckoning where it offers one.</summary>
    public static IReadOnlyList<Spare> Spares(Document doc)
    {
        var modelled = Modelled.Select(c => new ElementId(c)).ToHashSet();
        var frames = new ElementId(BuiltInCategory.OST_TitleBlocks);
        var unused = Unused(doc, modelled, frames);
        var found = new List<Spare>();
        foreach (var family in All<Family>(doc).Where(f => !f.IsInPlace))
        {
            var types = family.GetFamilySymbolIds();
            // A family goes only when none of its types is used.
            if (types.Count == 0 || !types.All(unused.Contains)) continue;
            var isFrame = family.FamilyCategory?.Id == frames;
            found.Add(new Spare(family.UniqueId, family.Name, isFrame ? SpareKind.Frame : SpareKind.Family, family.FamilyCategory?.Name ?? "")
            {
                IsCoded = types.Any(t => Reader.Text(doc.GetElement(t), Template.ElementCode).Trim().Length > 0),
                IsSymbol = !isFrame && (family.FamilyCategory is not { } category || !modelled.Contains(category.Id)),
            });
        }
        var views = All<View>(doc).ToList();
        var worn = WornTemplates(doc, views);
        found.AddRange(views.Where(v => v.IsTemplate && !worn.Contains(v.Id)).Select(v => new Spare(v.UniqueId, v.Name, SpareKind.ViewTemplate)));
        found.AddRange(unused.Select(doc.GetElement).OfType<Material>().Select(m => new Spare(m.UniqueId, m.Name, SpareKind.Material)));
        found.AddRange(unused.Select(doc.GetElement).Where(e => e is TextNoteType or DimensionType).Select(e => new Spare(e.UniqueId, e.Name, SpareKind.Style)));
        return found;
    }

#if REVIT2024_UP
    private static HashSet<ElementId> Unused(Document doc, HashSet<ElementId> modelled, ElementId frames) => doc.GetUnusedElements(new HashSet<ElementId>()).ToHashSet();
#else
    /// <summary>Revit 2023 does not say what is unused, so only things that stand in the model or on sheets are counted, legends included.</summary>
    private static HashSet<ElementId> Unused(Document doc, HashSet<ElementId> modelled, ElementId frames)
    {
        var used = new FilteredElementCollector(doc).WhereElementIsNotElementType().Select(e => e.GetTypeId())
            .Concat(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_LegendComponents).WhereElementIsNotElementType().Select(e => e.get_Parameter(BuiltInParameter.LEGEND_COMPONENT)?.AsElementId() ?? ElementId.InvalidElementId)).ToHashSet();
        return All<FamilySymbol>(doc).Where(s => s.Category is { } c && (modelled.Contains(c.Id) || c.Id == frames) && !used.Contains(s.Id)).Select(s => s.Id).ToHashSet();
    }
#endif
}

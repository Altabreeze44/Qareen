using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Qareen.Core;
using Qareen.Pane;
using Panel = Qareen.Pane.Panel;
using CoreElement = Qareen.Core.Element;
using Color = Autodesk.Revit.DB.Color;

namespace Qareen.Revit;

/// <summary>Reads the open project. Never changes it.</summary>
internal sealed class Reader
{
    public const double MetresPerFoot = 0.3048;

    /// <summary>Project Information values that every project has, shown under the template's own groups.</summary>
    public static readonly (string Name, BuiltInParameter Id)[] BuiltIn =
    [
        ("عميل_اسم العميل", BuiltInParameter.CLIENT_NAME), ("عميل_العنوان", BuiltInParameter.PROJECT_ADDRESS),
        ("هوية_الاسم تحت الشعار", BuiltInParameter.PROJECT_ORGANIZATION_NAME), ("مشروع_اسم المشروع", BuiltInParameter.PROJECT_NAME), ("مشروع_رقم المشروع", BuiltInParameter.PROJECT_NUMBER),
        ("مشروع_المرحلة", BuiltInParameter.PROJECT_STATUS), ("مشروع_تاريخ المشروع", BuiltInParameter.PROJECT_ISSUE_DATE),
    ];

    private static readonly (Guid Id, string Name)[] Required =
    [
        (Template.ElementCode, "عنصر_الكود"), (Template.ElementUse, "عنصر_الاستخدام"), (Template.ElementStage, "عنصر_المرحلة"),
        (Template.SheetStage, "خطة_المرحلة"), (Template.SheetStatus, "خطة_الحالة"), (Template.SheetOwner, "خطة_المسؤول"),
        (Template.OfficeName, "هوية_اسم_المكتب"), (Template.MainColour, "هوية_لون_أساسي"),
    ];

    private static readonly BuiltInCategory[] CodedCategories =
    [
        BuiltInCategory.OST_Walls, BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows, BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_Parking, BuiltInCategory.OST_GenericModel, BuiltInCategory.OST_DetailComponents,
    ];

    private readonly Dictionary<string, ImageSource> _pictures = [];
    private readonly HashSet<string> _tried = [];
    private string _picturesOf = "", _logoOf = "";
    private ImageSource? _logo;

    public IReadOnlyDictionary<string, ImageSource> Pictures => _pictures;

    /// <summary>Facts and layouts are null unless <paramref name="audit"/> asks for them: they cost more than the rest together.</summary>
    public (ProjectState State, AuditFacts? Facts, ImageSource? Logo, IReadOnlyDictionary<string, SheetPicture>? Layouts) Read(UIDocument ui, string key, bool audit)
    {
        var doc = ui.Document;
        if (doc.IsFamilyDocument) return (new ProjectState { ProjectKey = key, IsFamily = true }, null, null, null);

        var info = doc.ProjectInformation;
        var view = ui.ActiveGraphicalView;
        var state = new ProjectState
        {
            ProjectKey = key,
            IsTemplateFile = doc.PathName.EndsWith(".rte", StringComparison.OrdinalIgnoreCase),
            FileName = doc.Title,
            ProjectName = info.Name ?? "",
            OfficeName = Text(info, Template.OfficeName),
            ViewName = view is ViewSheet open ? $"{open.SheetNumber} - {open.Name}" : view?.Name ?? "",
            ViewRole = RoleOf(view),
            OpenSheetKey = (view as ViewSheet)?.UniqueId,
        };
        if (_picturesOf != state.ProjectKey) { _pictures.Clear(); _tried.Clear(); (_logo, _logoOf) = (null, ""); _picturesOf = state.ProjectKey; }

        var sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => !s.IsPlaceholder).ToList();
        state.Sheets = sheets.Select(s => new PlanSheet(s.UniqueId, s.SheetNumber, s.Name, Text(s, Template.SheetStage), Text(s, Template.SheetStatus), Text(s, Template.SheetOwner))).ToList();
        state.Elements = ReadElements(doc);
        state.IsFromTemplate = state.Elements.Count > 0 || sheets.Any(s => s.get_Parameter(Template.SheetStage) != null);
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        state.Levels = levels.Select(l => new LevelInfo(l.UniqueId, l.Name, l.Elevation * MetresPerFoot)).ToList();
        state.Packages = new FilteredElementCollector(doc).OfClass(typeof(ViewSheetSet)).Cast<ViewSheetSet>()
            .Select(set => new Package(set.Name, SheetsOf(set).Select(s => s.UniqueId).ToList())).ToList();
        state.Fields = ReadFields(info);
        state.CadSetups = BaseExportOptions.GetPredefinedSetupNames(doc).ToList();
        state.Unit = UnitOf(doc);
        state.Cameras = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().Where(v => !v.IsTemplate).Select(v => new Core.Camera(v.UniqueId, v.Name, v.IsPerspective)).ToList();
        if (view != null && view is not ViewSheet)
            state.ViewTemplates = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => v.IsTemplate && view.IsValidViewTemplate(v.Id) && (!IsOld(v.Name) || v.Id == view.ViewTemplateId))
                .OrderBy(v => v.Name, StringComparer.CurrentCulture).Select(v => new NamedItem(v.UniqueId, v.Name, v.Id == view.ViewTemplateId)).ToList();
        // Everything above is plain Revit and serves any file; the rest is the template's own.
        if (!state.IsFromTemplate) return (state, null, null, audit ? LayoutReader.Read(doc, sheets) : null);

        state.Main = StyleColour(doc, Template.FrameStyle) ?? Ink.DefaultMain;
        state.Accent = StyleColour(doc, Template.AccentStyle) ?? Ink.DefaultAccent;
        return (state, audit ? ReadFacts(doc, state, sheets, levels) : null, ReadLogo(doc), audit ? LayoutReader.Read(doc, sheets) : null);
    }

    private static CadUnit UnitOf(Document doc)
    {
        var unit = doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId();
        return unit == UnitTypeId.Meters || unit == UnitTypeId.MetersCentimeters ? CadUnit.Meter : unit == UnitTypeId.Centimeters ? CadUnit.Centimeter
            : unit == UnitTypeId.Feet || unit == UnitTypeId.FeetFractionalInches ? CadUnit.Foot : unit == UnitTypeId.Inches || unit == UnitTypeId.FractionalInches ? CadUnit.Inch : CadUnit.Millimeter;
    }

    private IReadOnlyList<CoreElement> ReadElements(Document doc)
    {
        var found = new List<CoreElement>();
        using var filter = new ElementMulticategoryFilter(CodedCategories);
        foreach (var type in new FilteredElementCollector(doc).WherePasses(filter).WhereElementIsElementType().OfType<ElementType>())
        {
            var code = Text(type, Template.ElementCode);
            if (code.Trim().Length == 0) continue;
            var isDetail = type.Category?.Id == new ElementId(BuiltInCategory.OST_DetailComponents);
            found.Add(new CoreElement(type.UniqueId, code, Text(type, Template.ElementUse), Text(type, Template.ElementStage), type.Name, isDetail));
            if (_tried.Add(type.UniqueId) && Picture(type) is { } picture) _pictures[type.UniqueId] = picture;
        }
        return ElementRules.Sort(found);
    }

    /// <summary>The template's parameters are discovered by prefix, so one added to the template later shows up without a new build.</summary>
    private static IReadOnlyList<Field> ReadFields(ProjectInfo info) =>
        BuiltIn.Select(b => (b.Name, Parameter: info.get_Parameter(b.Id))).Where(b => b.Parameter is { IsReadOnly: false })
            .Select(b => new Field("built:" + b.Name, b.Name, b.Parameter!.AsString()))
            .Concat(info.Parameters.Cast<Parameter>().Where(p => p.IsShared && !p.IsReadOnly && p.StorageType == StorageType.String && FieldRules.GroupOf(p.Definition.Name) != null)
                .Select(p => new Field(p.GUID.ToString(), p.Definition.Name, p.AsString()))).ToList();

    private static AuditFacts ReadFacts(Document doc, ProjectState state, List<ViewSheet> sheets, List<Level> levels)
    {
        var titled = new HashSet<ElementId>(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().Select(t => t.OwnerViewId));
        var scheduled = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>().Where(s => !s.IsTitleblockRevisionSchedule).Select(s => s.OwnerViewId));
        var planned = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(p => !p.IsTemplate && p.GenLevel != null).Select(p => p.GenLevel.Id));
        var bound = new HashSet<Guid>(new FilteredElementCollector(doc).OfClass(typeof(SharedParameterElement)).Cast<SharedParameterElement>().Select(p => p.GuidValue));

        // Detail items are left out: tags, symbols and generic details need no code.
        var coded = new HashSet<string>(state.Elements.Select(e => e.Key));
        using var modelled = new ElementMulticategoryFilter(CodedCategories.Where(c => c is not (BuiltInCategory.OST_DetailComponents or BuiltInCategory.OST_GenericModel)).ToList());
        var used = new FilteredElementCollector(doc).WherePasses(modelled).WhereElementIsNotElementType().ToList()
            .GroupBy(e => e.GetTypeId()).Where(g => doc.GetElement(g.Key) is ElementType t && !coded.Contains(t.UniqueId)).Select(g => (Type: (ElementType)doc.GetElement(g.Key), Elements: g.ToList())).ToList();
        var warnings = doc.GetWarnings();
        // A cover carries only its title block, or text and pictures drawn on the sheet.
        var written = new HashSet<ElementId>(new FilteredElementCollector(doc).WherePasses(new ElementMulticlassFilter([typeof(TextNote), typeof(ImageInstance)])).Select(e => e.OwnerViewId)
            .Concat(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(t => t.Symbol.FamilyName.StartsWith("غلاف", StringComparison.Ordinal)).Select(t => t.OwnerViewId)));

        static string Name(ViewSheet s) => $"{s.SheetNumber} {s.Name}";
        var containers = sheets.Select(s => new ContainerCode(s.UniqueId, Name(s), Text(s, Template.SheetContainer))).ToList();
        var leftovers = state.IsTemplateFile ? Leftovers(doc) : [];
        var unnamed = RoomTagger.Unnamed(doc);
        return new AuditFacts
        {
            LostParameters = Required.Where(r => !bound.Contains(r.Id)).Select(r => r.Name).ToList(),
            UncodedUsedTypes = used.Select(u => $"{u.Type.Category?.Name}: {u.Type.Name} ({u.Elements.Count})").OrderBy(n => n, StringComparer.CurrentCulture).ToList(),
            SheetsWithoutTitleBlock = sheets.Where(s => !titled.Contains(s.Id)).Select(Name).ToList(),
            EmptySheets = sheets.Where(s => s.GetAllPlacedViews().Count == 0 && !scheduled.Contains(s.Id) && !written.Contains(s.Id)).Select(Name).ToList(),
            LevelsWithoutPlan = levels.Where(l => !planned.Contains(l.Id)).Select(l => l.Name).ToList(),
            RecordedColour = Text(doc.ProjectInformation, Template.MainColour),
            UncodedKeys = used.SelectMany(u => u.Elements).Select(e => e.UniqueId).ToList(),
            ProjectNumber = doc.ProjectInformation.Number ?? "",
            Containers = containers,
            MissingLinks = MissingLinks(doc),
            Warnings = warnings.GroupBy(w => w.GetDescriptionText()).Select(g => $"{g.Key} ({g.Count()})").ToList(),
            WarningKeys = warnings.SelectMany(w => w.GetFailingElements()).Distinct().Select(doc.GetElement).Where(e => e != null).Select(e => e.UniqueId).ToList(),
            Leftovers = leftovers.Select(l => l.Name).ToList(),
            LeftoverKeys = leftovers.Select(l => l.Key).ToList(),
            PrivateData = state.IsTemplateFile ? PrivacyWriter.Find(doc, state.Fields, containers) : [],
            ForeignPlace = PlaceOutside(doc),
            Openings = OpeningWriter.Read(doc),
            HiddenRooms = RoomTagger.Missing(doc).GroupBy(m => m.View.Id).Select(g => $"{g.First().View.Name}: {string.Join("، ", g.Select(m => m.Room.Name))}").ToList(),
            UnnamedRooms = unnamed.Select(r => $"{r.Level?.Name}: {r.Number}").ToList(),
            UnnamedRoomKeys = unnamed.Select(r => r.UniqueId).ToList(),
        };
    }

    /// <summary>The template marks retired view templates with this word.</summary>
    internal static bool IsOld(string name) => name.StartsWith("قديم", StringComparison.Ordinal);

    internal static IReadOnlyList<string> MissingLinks(Document doc)
    {
        var missing = new List<string>();
        foreach (var image in new FilteredElementCollector(doc).OfClass(typeof(ImageType)).Cast<ImageType>().Where(i => i.Source == ImageTypeSource.Link))
            if (image.Status == ImageTypeStatus.FailedToLoad) missing.Add(image.Path);
        foreach (var id in ExternalFileUtils.GetAllExternalFileReferences(doc))
            if (doc.GetElement(id)?.GetExternalFileReference() is { } link && link.GetLinkedFileStatus() == LinkedFileStatus.NotFound) missing.Add(ModelPathUtils.ConvertModelPathToUserVisiblePath(link.GetPath()));
        return missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Empty inside a box around Saudi Arabia.</summary>
    private static string PlaceOutside(Document doc)
    {
        double latitude = doc.SiteLocation.Latitude * 180 / Math.PI, longitude = doc.SiteLocation.Longitude * 180 / Math.PI;
        return Core.City.IsInside(latitude, longitude) ? "" : $"{doc.SiteLocation.PlaceName} ({latitude:0.0}, {longitude:0.0})";
    }

    private static IReadOnlyList<(string Name, string Key)> Leftovers(Document doc)
    {
        var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().ToList();
        var worn = new HashSet<ElementId>(views.Where(v => !v.IsTemplate).Select(v => v.ViewTemplateId));
        var frames = new HashSet<ElementId>(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().Select(t => t.GetTypeId()));
        return views.Where(v => v.IsTemplate && IsOld(v.Name) && !worn.Contains(v.Id)).Select(v => ("قالب منظر: " + v.Name, v.UniqueId))
            .Concat(new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsElementType().Cast<ElementType>().Where(t => !frames.Contains(t.Id)).Select(t => ("إطار: " + t.FamilyName, t.UniqueId))).ToList();
    }

    /// <summary>In the order the user gave the set, or by sheet number when the set has none.</summary>
    public static IReadOnlyList<ViewSheet> SheetsOf(ViewSheetSet set)
    {
        var sheets = (set.IsAutomatic ? set.Views.Cast<View>() : set.OrderedViewList).OfType<ViewSheet>().Where(s => !s.IsPlaceholder);
        return (set.IsAutomatic ? sheets.OrderBy(s => s.SheetNumber, StringComparer.OrdinalIgnoreCase) : sheets).ToList();
    }

    public static ViewRole RoleOf(View? view) => view?.ViewType switch
    {
        ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.EngineeringPlan or ViewType.AreaPlan => ViewRole.Plan,
        ViewType.Elevation => ViewRole.Elevation,
        ViewType.Section or ViewType.Detail => ViewRole.Section,
        ViewType.ThreeD => ViewRole.Model3D,
        ViewType.DrawingSheet => ViewRole.Sheet,
        ViewType.DraftingView or ViewType.Legend => ViewRole.Drafting,
        ViewType.Schedule => ViewRole.Schedule,
        _ => ViewRole.None,
    };

    public static string Text(Autodesk.Revit.DB.Element element, Guid parameter) => element.get_Parameter(parameter)?.AsString() ?? "";

    public static Ink? StyleColour(Document doc, string style)
    {
        var styles = doc.Settings.Categories.get_Item(BuiltInCategory.OST_TitleBlocks).SubCategories;
        return styles.Contains(style) && styles.get_Item(style).LineColor is { IsValid: true } c ? new Ink(c.Red, c.Green, c.Blue) : null;
    }

    private ImageSource? ReadLogo(Document doc)
    {
        var logo = new FilteredElementCollector(doc).OfClass(typeof(ImageType)).Cast<ImageType>().FirstOrDefault(i => i.Name.StartsWith(IdentityRules.LogoPicture, StringComparison.Ordinal) && !i.Name.Contains("-white"));
        if ((logo?.UniqueId ?? "") == _logoOf) return _logo;
        using var bitmap = logo?.GetImage();
        (_logo, _logoOf) = (bitmap is null ? null : ToPicture(bitmap), logo?.UniqueId ?? "");
        return _logo;
    }

    private static ImageSource? Picture(ElementType type)
    {
        // Revit has no preview for hatches: show their pattern colour instead.
        if (type is FilledRegionType { ForegroundPatternColor: { IsValid: true } c })
        {
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.Red, c.Green, c.Blue));
            var swatch = new DrawingImage(new GeometryDrawing(brush, null, new RectangleGeometry(new System.Windows.Rect(0, 0, 40, 40))));
            swatch.Freeze();
            return swatch;
        }
        using var bitmap = type.GetPreviewImage(new System.Drawing.Size(96, 96));
        return bitmap is null ? null : ToPicture(bitmap);
    }

    private static ImageSource ToPicture(System.Drawing.Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return Panel.LoadPicture(stream.ToArray());
    }

    public static Color ToRevit(Ink ink) => new(ink.R, ink.G, ink.B);
}

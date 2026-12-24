using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Qareen.Core;

using Part = Qareen.Core.Part;

namespace Qareen.Revit;

/// <summary>
/// Prepares the project for the "معتمد" design matching engine: its parameters, identifiers and IFC file. The rules are
/// in <see cref="Mutamad"/>; this class only measures and writes.
/// </summary>
internal sealed class MutamadWriter
{
    private const string Id = "element_id", RelatedTo = "relatedto", Emergency = "Emergency_exit", Opened = "opened_area";

    /// <summary>
    /// Names exactly as the guide's screenshots show them. The engine reads names from the IFC file, so parameters the
    /// official template already brought are used as they are and these GUIDs only serve projects without them.
    /// </summary>
    private static readonly (string Name, string Guid, ForgeTypeId Type, BuiltInCategory[] Categories)[] Parameters =
    [
        (Id, "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e101", SpecTypeId.String.Text, Named),
        (RelatedTo, "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e102", SpecTypeId.String.Text, Named),
        ("Mechanical_Ventilation", "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e103", SpecTypeId.Boolean.YesNo, [BuiltInCategory.OST_Rooms]),
        (Emergency, "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e104", SpecTypeId.Boolean.YesNo, [BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows, BuiltInCategory.OST_Stairs]),
        ("Hinged", "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e105", SpecTypeId.Boolean.YesNo, [BuiltInCategory.OST_Doors]),
        (Opened, "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e106", SpecTypeId.Number, [BuiltInCategory.OST_Windows, BuiltInCategory.OST_Walls]),
        ("distance_adjacent", "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e107", SpecTypeId.Length, [BuiltInCategory.OST_PlumbingFixtures]),
        ("distance_front", "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e108", SpecTypeId.Length, [BuiltInCategory.OST_PlumbingFixtures]),
        ("Height", "5b0f7d1e-2f0a-4c55-9d3e-6a1b8c40e109", SpecTypeId.Number, [BuiltInCategory.OST_StairsRailing]),
    ];

    private static BuiltInCategory[] Named =>
    [
        BuiltInCategory.OST_Rooms, BuiltInCategory.OST_Areas, BuiltInCategory.OST_SiteProperty, BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows, BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_Floors, BuiltInCategory.OST_Walls, BuiltInCategory.OST_Stairs, BuiltInCategory.OST_Ramps, BuiltInCategory.OST_StairsRailing,
    ];

    private readonly Document _doc;
    public MutamadWriter(Document doc) => _doc = doc;

    public (string Message, IReadOnlyList<Finding> Findings) Prepare()
    {
        if (_doc.IsFamilyDocument) throw new Refused("افتح مشروعًا، لا عائلة.");
        IReadOnlyList<Finding> findings = [];
        var message = Companion.Change(_doc, "تجهيز معتمد", () =>
        {
            var added = AddParameters();
            _doc.Regenerate();
            var plan = Mutamad.Name(Read());
            var changed = plan.Names.Where(n => n.IsNew).ToList();
            var refused = changed.Where(n => !Write(n)).Select(n => n.Id).ToList();
            var types = NameTypes();
            findings = Mutamad.Check(plan);
            return $"معتمد: {plan.Names.Count} عنصر مرمّز، منها {changed.Count - refused.Count} الآن." + (added > 0 ? $"\nأُضيفت {added} خاصية يقرؤها المحرك." : "") + (types > 0 ? $"\nوحمل {types} نوع رمزه الرسمي في اسمه." : "")
                + (refused.Count > 0 ? $"\nلم يسمح Revit بترميز: {string.Join("، ", refused.Take(6))}" : "");
        });
        return (message, findings);
    }

    public (string Message, IReadOnlyList<Finding> Findings, string File) Export(string home)
    {
        var (_, findings) = Prepare();
        var ids = Mutamad.Name(Read()).Names.Select(n => n.Id).ToList();
        if (ids.Count == 0) throw new Refused("لا توجد عناصر مرمّزة للتصدير. ارسم الغرف والأبواب والنوافذ أولًا.");
        var folder = Directory.CreateDirectory(Path.Combine(home, "معتمد")).FullName;
        var name = Package.FileName(string.IsNullOrWhiteSpace(_doc.ProjectInformation.Name) ? "المشروع" : _doc.ProjectInformation.Name, DateTime.Now);
        // The IFC file takes the project's units and the guide wants metres (page 9). The change exists only during the export.
        using (var transaction = new Transaction(_doc, "القرين: تصدير معتمد"))
        {
            transaction.Start();
            var units = _doc.GetUnits();
            units.SetFormatOptions(SpecTypeId.Length, new FormatOptions(UnitTypeId.Meters));
            units.SetFormatOptions(SpecTypeId.Area, new FormatOptions(UnitTypeId.SquareMeters));
            units.SetFormatOptions(SpecTypeId.Volume, new FormatOptions(UnitTypeId.CubicMeters));
            _doc.SetUnits(units);
            LetPropertiesOut();
            var options = new IFCExportOptions { FileVersion = IFCVersion.IFC4RV, ExportBaseQuantities = true, SpaceBoundaryLevel = 1 };
            options.AddOption("ExportInternalRevitPropertySets", "true");
            options.AddOption("ExportIFCCommonPropertySets", "true");
            var done = _doc.Export(folder, name, options);
            transaction.RollBack();
            if (!done) throw new Refused("لم يكتمل تصدير IFC.");
        }
        var file = Path.Combine(folder, name + ".ifc");
        if (!File.Exists(file)) throw new Refused("لم يكتب Revit ملف IFC.");
        var problems = MutamadFile.Problems(File.ReadLines(file), ids);
        return ((problems.Count == 0 ? $"صُدّر IFC4 بالمتر، وقُرئت منه كل الرموز ({ids.Count})." : "صُدّر الملف لكنه لا يصلح للرفع: " + string.Join("؛ ", problems))
            + $"\n{file}\nيُرفع معه ملف Revit نفسه.", findings, file);
    }

    /// <summary>
    /// Two silent traps, both leaving the file without a single code: the exporter skips parameters grouped under "IFC", and
    /// from Revit 2026 it takes the choice of properties from a template in the project and ignores the export options.
    /// That class does not exist in earlier years, so it is reached by name. Undone with the export's own change.
    /// </summary>
    private void LetPropertiesOut()
    {
#if REVIT2024_UP
        var grouped = new List<InternalDefinition>();
        var each = _doc.ParameterBindings.ForwardIterator();
        while (each.MoveNext()) if (each.Key is InternalDefinition definition && definition.GetGroupTypeId() == GroupTypeId.Ifc && Parameters.Any(p => p.Name == definition.Name)) grouped.Add(definition);
        foreach (var definition in grouped) definition.SetGroupTypeId(GroupTypeId.Data);
#else
        var each = _doc.ParameterBindings.ForwardIterator();
        var grouped = new List<(InternalDefinition Definition, Binding Binding)>();
        while (each.MoveNext()) if (each.Key is InternalDefinition definition && each.Current is Binding binding && definition.ParameterGroup == BuiltInParameterGroup.PG_IFC && Parameters.Any(p => p.Name == definition.Name)) grouped.Add((definition, binding));
        // The group is read-only before 2024; binding again with the same categories moves it and keeps the values.
        foreach (var (definition, binding) in grouped) _doc.ParameterBindings.ReInsert(definition, binding, BuiltInParameterGroup.PG_DATA);
#endif
        if (typeof(Document).Assembly.GetType("Autodesk.Revit.DB.IFCParameterTemplate") is not { } kind) return;
        const string name = "Qareen";
        var template = kind.GetMethod("FindByName", [typeof(Document), typeof(string)])?.Invoke(null, [_doc, name]) ?? kind.GetMethod("Create", [typeof(Document), typeof(string)])?.Invoke(null, [_doc, name]);
        if (template is null) return;
        foreach (var choice in new[] { "ExportRevitElementParameters", "ExportIFCCommonPropertySets", "ExportIFCBaseQuantities" }) kind.GetProperty(choice)?.SetValue(template, true);
        kind.GetMethod("SetActiveTemplate", Type.EmptyTypes)?.Invoke(template, null);
    }

    private int AddParameters()
    {
        var bound = new Dictionary<string, (Definition Definition, ElementBinding Binding)>(StringComparer.Ordinal);
        var each = _doc.ParameterBindings.ForwardIterator();
        while (each.MoveNext()) if (each.Key is { } definition && each.Current is ElementBinding binding) bound[definition.Name] = (definition, binding);

        var app = _doc.Application;
        var before = app.SharedParametersFilename;
        var file = Path.Combine(Path.GetTempPath(), $"qareen-{Guid.NewGuid():N}.txt");
        var added = 0;
        try
        {
            File.WriteAllText(file, "");
            app.SharedParametersFilename = file;
            var group = app.OpenSharedParameterFile().Groups.Create("Mutamad");
            foreach (var (name, guid, type, wanted) in Parameters)
            {
                var known = bound.TryGetValue(name, out var old);
                // A type parameter of the same name belongs to someone else's standard; it is left alone.
                if (known && old.Binding is not InstanceBinding) throw new Refused($"في المشروع بارامتر نوع باسم {name}. المحرك يحتاجه بارامتر عنصر.");
                var categories = app.Create.NewCategorySet();
                if (known) foreach (Category c in old.Binding.Categories) categories.Insert(c);
                var missing = wanted.Select(c => Category.GetCategory(_doc, c)).Where(c => c is { AllowsBoundParameters: true } && !categories.Contains(c)).ToList();
                if (missing.Count == 0) continue;
                foreach (var c in missing) categories.Insert(c);
                var binding = app.Create.NewInstanceBinding(categories);
                var definition = known ? old.Definition : group.Definitions.Create(new ExternalDefinitionCreationOptions(name, type) { GUID = new Guid(guid) });
#if REVIT2024_UP
                var done = known ? _doc.ParameterBindings.ReInsert(definition, binding, GroupTypeId.Data) : _doc.ParameterBindings.Insert(definition, binding, GroupTypeId.Data);
#else
                var done = known ? _doc.ParameterBindings.ReInsert(definition, binding, BuiltInParameterGroup.PG_DATA) : _doc.ParameterBindings.Insert(definition, binding, BuiltInParameterGroup.PG_DATA);
#endif
                if (!done) throw new Refused($"لم يقبل Revit إضافة الخاصية {name}.");
                if (!known) added++;
            }
        }
        finally
        {
            app.SharedParametersFilename = before;
            try { File.Delete(file); } catch (IOException) { /* A leftover temporary file harms nothing. */ }
        }
        // Copies inside a group need their own identifiers.
        each = _doc.ParameterBindings.ForwardIterator();
        while (each.MoveNext())
            if (each.Key is InternalDefinition { VariesAcrossGroups: false } definition && Parameters.Any(p => p.Name == definition.Name))
                try { definition.SetAllowVaryBetweenGroups(_doc, true); } catch (Autodesk.Revit.Exceptions.ArgumentException) { /* Not every kind of value can vary. */ }
        return added;
    }

    private static bool Write(PartName name, Autodesk.Revit.DB.Element element) => Set(element, Id, name.Id) & Set(element, RelatedTo, name.RelatedTo);
    private bool Write(PartName name) => _doc.GetElement(name.Part.Key) is { } element && Write(name, element);
    private static bool Set(Autodesk.Revit.DB.Element element, string name, string value) => element.LookupParameter(name) is { IsReadOnly: false, StorageType: StorageType.String } p && (p.AsString() == value || p.Set(value));

    /// <summary>Only the template's own coded types; the link is by GUID, so a new type name breaks nothing.</summary>
    private int NameTypes()
    {
        var count = 0;
        foreach (var type in new FilteredElementCollector(_doc).WhereElementIsElementType().Cast<ElementType>().ToList())
        {
            var code = type.get_Parameter(Template.ElementCode)?.AsString() ?? "";
            if (code.Length == 0 || Kind(type.Category) is not { } kind) continue;
            if (MutamadCodes.TypeName(kind, type.get_Parameter(Template.ElementUse)?.AsString() ?? type.Name, code, type.Name) is not { } name) continue;
            try { type.Name = name; count++; } catch (Autodesk.Revit.Exceptions.ArgumentException) { /* The name is taken; the element's own code still stands. */ }
        }
        return count;
    }

    private static PartKind? Kind(Category? category) => category?.BuiltInCategory switch
    {
        BuiltInCategory.OST_Doors => PartKind.Door, BuiltInCategory.OST_Windows => PartKind.Window, BuiltInCategory.OST_PlumbingFixtures => PartKind.Fixture,
        BuiltInCategory.OST_Floors => PartKind.Floor, BuiltInCategory.OST_Walls => PartKind.Wall, BuiltInCategory.OST_Stairs => PartKind.Stair,
        BuiltInCategory.OST_Ramps => PartKind.Ramp, BuiltInCategory.OST_StairsRailing => PartKind.Railing, _ => null,
    };

    private List<Part> Read()
    {
        var parts = new List<Part>();
        foreach (var element in new FilteredElementCollector(_doc).WherePasses(new ElementMulticategoryFilter(Named)).WhereElementIsNotElementType())
        {
            // Options and phases: what is demolished or in a secondary option is not submitted.
            if (element.DesignOption is { IsPrimary: false } || element.DemolishedPhaseId != ElementId.InvalidElementId) continue;
            Part? part = element switch
            {
                Room { Area: > 0 } room => ReadRoom(room),
                Area { Area: > 0 } area => ReadArea(area),
                PropertyLine => new Part(element.UniqueId, PartKind.Boundary, "") { Area = SquareMetres(element) },
                FamilyInstance { SuperComponent: null } or Floor or Wall or Stairs or Railing => ReadBuilt(element),
                _ => element.Category?.BuiltInCategory == BuiltInCategory.OST_Ramps ? ReadBuilt(element) : null,
            };
            if (part is null) continue;
            if (part.Id.Length == 0) part.Id = element.LookupParameter(Id)?.AsString() ?? "";
            part.RelatedTo = element.LookupParameter(RelatedTo)?.AsString() ?? "";
            var level = _doc.GetElement(element.LevelId) as Level;
            part.Level = level?.UniqueId ?? "";
            var at = element.Location is LocationPoint point ? point.Point : element.get_BoundingBox(null) is { } box ? (box.Min + box.Max) / 2 : XYZ.Zero;
            // Reading a plan: storey by storey, top to bottom.
            part.Order = (level?.Elevation ?? at.Z) * 1e6 - Math.Round(at.Y) * 1e3 + at.X;
            parts.Add(part);
        }
        // One uncoded property line can only be the plot.
        var lines = parts.Where(p => p.Kind == PartKind.Boundary && p.Level.Length == 0).ToList();
        if (lines.Count == 1) lines[0].TypeCode = MutamadCodes.Land;
        return parts;
    }

    private static Part ReadRoom(Room room)
    {
        var outline = room.GetBoundarySegments(new SpatialElementBoundaryOptions()).Select(l => l.SelectMany(s => s.GetCurve().Tessellate()).Select(p => (p.X * Reader.MetresPerFoot, p.Y * Reader.MetresPerFoot)).ToList())
            .Select(l => Mutamad.WidthOf(l)).DefaultIfEmpty(0).Max();
        return new Part(room.UniqueId, PartKind.Room, room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? "") { Area = room.Area * Square, Width = outline, Height = room.UnboundedHeight * Reader.MetresPerFoot };
    }

    private static Part ReadArea(Area area)
    {
        var name = area.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? "";
        var scheme = area.AreaScheme;
        return new Part(area.UniqueId, PartKind.Boundary, name)
        {
            Area = area.Area * Square,
            Id = MutamadCodes.PrefixOf(area.LookupParameter(Id)?.AsString()).Length == 0 && MutamadCodes.PrefixOf(name).Length > 0 ? name.Trim() : "",
            TypeCode = scheme is null ? "" : scheme.IsGrossBuildingArea ? MutamadCodes.Level : scheme.Name.IndexOf("Rentable", StringComparison.OrdinalIgnoreCase) >= 0 ? MutamadCodes.Unit : "",
        };
    }

    private Part? ReadBuilt(Autodesk.Revit.DB.Element element)
    {
        if (Kind(element.Category) is not { } kind) return null;
        var type = _doc.GetElement(element.GetTypeId());
        var code = type?.get_Parameter(Template.ElementCode)?.AsString() ?? "";
        var use = type?.get_Parameter(Template.ElementUse)?.AsString();
        var part = new Part(element.UniqueId, kind, !string.IsNullOrWhiteSpace(use) ? use! : $"{(element as FamilyInstance)?.Symbol.FamilyName} {type?.Name}".Trim())
        {
            TypeCode = code, TypeKey = type?.UniqueId ?? "", Emergency = element.LookupParameter(Emergency)?.AsInteger() == 1, Opened = element.LookupParameter(Opened)?.AsDouble(),
        };
        switch (element)
        {
            case FamilyInstance instance:
                var inside = kind == PartKind.Fixture ? [instance.Room] : new[] { instance.FromRoom, instance.ToRoom };
                part.Rooms = inside.Where(r => r != null).Select(r => r.UniqueId).Distinct().ToList();
                part.Exterior = kind == PartKind.Door && inside.Count(r => r != null) == 1;
                part.Width = Length(instance, BuiltInParameter.FAMILY_WIDTH_PARAM) ?? Length(instance, BuiltInParameter.DOOR_WIDTH) ?? Length(instance, BuiltInParameter.WINDOW_WIDTH);
                part.Height = Length(instance, BuiltInParameter.FAMILY_HEIGHT_PARAM) ?? Length(instance, BuiltInParameter.DOOR_HEIGHT) ?? Length(instance, BuiltInParameter.WINDOW_HEIGHT);
                part.Sill = Length(instance, BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
                break;
            case Wall wall:
                part.Height = Length(wall, BuiltInParameter.WALL_USER_HEIGHT_PARAM);
                // The template draws some windows as glazed walls and codes them G-.
                part.IsCurtain = wall.WallType.Kind == WallKind.Curtain && code.StartsWith("G-", StringComparison.OrdinalIgnoreCase);
                if (part.IsCurtain && wall.Location is LocationCurve { Curve: { } line })
                {
                    part.Width = line.Length * Reader.MetresPerFoot;
                    var middle = line.Evaluate(0.5, true) + XYZ.BasisZ * 3;
                    part.Rooms = new[] { wall.Orientation, -wall.Orientation }.Select(side => _doc.GetRoomAtPoint(middle + side * 1.5)).Where(r => r != null).Select(r => r.UniqueId).Distinct().ToList();
                }
                break;
            case Floor floor: part.Slope = SlopeOf(floor); break;
            case Stairs stairs:
                part.Tread = stairs.ActualTreadDepth * Reader.MetresPerFoot;
                part.Riser = stairs.ActualRiserHeight * Reader.MetresPerFoot;
                part.Width = stairs.GetStairsRuns().Select(id => (_doc.GetElement(id) as StairsRun)?.ActualRunWidth ?? 0).Where(w => w > 0).Select(w => (double?)(w * Reader.MetresPerFoot)).Min();
                break;
            case Railing railing:
                part.Host = railing.HasHost ? _doc.GetElement(railing.HostId)?.UniqueId : null;
                part.Height = (type as RailingType)?.TopRailHeight * Reader.MetresPerFoot;
                break;
        }
        return part;
    }

    private double? Length(Autodesk.Revit.DB.Element element, BuiltInParameter id)
    {
        var own = element.get_Parameter(id);
        var value = own is { HasValue: true, StorageType: StorageType.Double } ? own : _doc.GetElement(element.GetTypeId())?.get_Parameter(id);
        return value is { HasValue: true, StorageType: StorageType.Double } && value.AsDouble() > 0 ? value.AsDouble() * Reader.MetresPerFoot : null;
    }

    private static double? SquareMetres(Autodesk.Revit.DB.Element element) => element.get_Parameter(BuiltInParameter.PROPERTY_AREA)?.AsDouble() * Square;
    private const double Square = Reader.MetresPerFoot * Reader.MetresPerFoot;

    /// <summary>Fall of the largest top face; null when the surface is not flat.</summary>
    private static double? SlopeOf(Floor floor)
    {
        var top = HostObjectUtils.GetTopFaces(floor).Select(r => floor.GetGeometryObjectFromReference(r)).OfType<Face>().OrderByDescending(f => f.Area).FirstOrDefault();
        return top is PlanarFace { FaceNormal: { } n } && Math.Abs(n.Z) > 1e-6 ? Math.Sqrt(n.X * n.X + n.Y * n.Y) / Math.Abs(n.Z) : null;
    }
}

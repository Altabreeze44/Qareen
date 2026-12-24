using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>
/// Revit tags a room only in the view it was placed in. The same floor is printed for the municipality, the client and the
/// site, so every printed plan is checked for rooms whose name does not show.
/// </summary>
internal static class RoomTagger
{
    public static IReadOnlyList<(Room Room, ViewPlan View)> Missing(Document doc)
    {
        var rooms = Rooms(doc);
        if (rooms.Count == 0) return [];
        // One pass over the project: asking view by view would redraw every plan.
        var named = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RoomTags).WhereElementIsNotElementType().OfType<RoomTag>().ToLookup(t => t.OwnerViewId, t => t.TaggedLocalRoomId);
        var missing = new List<(Room, ViewPlan)>();
        foreach (var view in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().SelectMany(s => s.GetAllPlacedViews()).Distinct().Select(doc.GetElement).OfType<ViewPlan>())
        {
            // A site plan shows the building as one mass.
            if (view.ViewType != ViewType.FloorPlan || view.GenLevel is not { } level || view.Name.Contains("موقع") || view.AreAnnotationCategoriesHidden || view.GetCategoryHidden(new ElementId(BuiltInCategory.OST_RoomTags))) continue;
            var phase = view.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            var shown = new HashSet<ElementId>(named[view.Id].Concat(named[view.GetPrimaryViewId()]));
            missing.AddRange(rooms.Where(r => r.LevelId == level.Id && r.get_Parameter(BuiltInParameter.ROOM_PHASE)?.AsElementId() == phase && !shown.Contains(r.Id) && Shows(view, Middle(r))).Select(r => (r, view)));
        }
        return missing;
    }

    /// <summary>Rooms still carrying the word Revit gives every new one.</summary>
    public static IReadOnlyList<Room> Unnamed(Document doc) => Rooms(doc).Where(r => (r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? "").Trim() is "" or "Room" or "غرفة").ToList();

    /// <summary>Call inside one change.</summary>
    public static string Write(Document doc)
    {
        var missing = Missing(doc);
        var made = new List<(RoomTag Tag, Room Room, ViewPlan View, XYZ At)>();
        foreach (var (room, view) in missing)
        {
            var at = Widest(room, view);
            if (doc.Create.NewRoomTag(new LinkElementId(room.Id), new UV(at.X, at.Y), view.Id) is { } tag) made.Add((tag, room, view, at));
        }
        if (made.Count > 0) doc.Regenerate();
        // A tag is held by a point of its own family, often the number under the name; what is seen is its middle.
        foreach (var (tag, room, view, at) in made)
        {
            if (tag.get_BoundingBox(view) is not { } box) continue;
            var off = at - (box.Min + box.Max) / 2;
            // Its point stays inside the room, or Revit warns; a narrow room moves its name only part of the way.
            foreach (var part in new[] { 1, 0.75, 0.5, 0.25 })
            {
                var by = new XYZ(off.X, off.Y, 0) * part;
                var to = tag.TagHeadPosition + by;
                if (!room.IsPointInRoom(new XYZ(to.X, to.Y, at.Z + 0.5))) continue;
                // TagHeadPosition itself refuses every point when the floor is not at zero.
                ElementTransformUtils.MoveElement(doc, tag.Id, by);
                break;
            }
        }
        if (made.Count == 0 && missing.Count > 0) throw new Refused("لم يضع Revit أي وسم. حمّل وسم فراغات (Room Tag) في المشروع ثم أعد الضغط.");
        return $"ظهر اسم الفراغ {made.Count} مرة في {missing.Select(m => m.View.Id).Distinct().Count()} مسقط.";
    }

    private static IReadOnlyList<Room> Rooms(Document doc) => new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>().Where(r => r.Area > 0 && r.Location is LocationPoint && r.DesignOption is not { IsPrimary: false }).ToList();

    /// <summary>The roomiest place for a name as this plan is turned; the room's own cross when its outline cannot be read or the plan cuts it off.</summary>
    private static XYZ Widest(Room room, ViewPlan view)
    {
        var cross = Middle(room);
        XYZ right = view.RightDirection, up = view.UpDirection;
        var rings = room.GetBoundarySegments(new SpatialElementBoundaryOptions())?.Select(loop => (IReadOnlyList<(double, double)>)loop.SelectMany(s => s.GetCurve().Tessellate().Skip(1)).Select(p => (p.DotProduct(right), p.DotProduct(up))).ToList()).ToList();
        if (rings is null || RoomCentre.Widest(rings, 0.1) is not { } best) return cross;
        var at = right * best.X + up * best.Y + XYZ.BasisZ * cross.Z;
        return room.IsPointInRoom(at + XYZ.BasisZ * 0.5) && Shows(view, at) ? at : cross;
    }

    private static XYZ Middle(Room room) => ((LocationPoint)room.Location).Point;

    private static bool Shows(View view, XYZ point)
    {
        if (!view.CropBoxActive) return true;
        var box = view.CropBox;
        var p = box.Transform.Inverse.OfPoint(point);
        return p.X > box.Min.X && p.X < box.Max.X && p.Y > box.Min.Y && p.Y < box.Max.Y;
    }
}

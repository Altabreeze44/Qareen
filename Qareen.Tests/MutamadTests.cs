using System.Collections.Generic;
using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class MutamadTests
{
    [Theory]
    [InlineData("غرفة نوم رئيسية", "A-BR")]
    [InlineData("حمام غرفة النوم", "A-TR")]
    [InlineData("دورة مياه الضيوف", "A-WC")]
    [InlineData("مجلس الرجال", "A-LV")]
    [InlineData("معيشة وطعام", "A-LD")]
    [InlineData("غرفة الطعام", "A-DR")]
    [InlineData("مطبخ تحضيري", "A-KI")]
    [InlineData("غرفة الغسيل", "A-LR")]
    [InlineData("غرفة نوم العاملة", "A-MR")]
    [InlineData("غرفة السائق", "A-GR")]
    [InlineData("موزع", "A-CO")]
    [InlineData("مستودع", "A-SG")]
    [InlineData("بيت الدرج", "A-SS")]
    [InlineData("Living Room", "A-LV")]
    [InlineData("غرفة ملابس", null)]
    [InlineData("Room", null)]
    public void Rooms_take_the_guides_code(string name, string? code) => Assert.Equal(code, MutamadCodes.Room(name));

    [Theory]
    [InlineData(PartKind.Floor, "بلاطة الرصيف", "A-SW")]
    [InlineData(PartKind.Floor, "بلاطة الحوش", "A-YA")]
    [InlineData(PartKind.Floor, "أرضية السطح", "A-RF")]
    [InlineData(PartKind.Floor, "بلاطة الدور", null)]
    [InlineData(PartKind.Door, "باب الكراج", "A-ED")]
    [InlineData(PartKind.Door, "باب الحمام", "A-DO")]
    [InlineData(PartKind.Fixture, "مرحاض", "A-TO")]
    [InlineData(PartKind.Fixture, "مغسلة ركنية صغيرة", "A-SI")]
    [InlineData(PartKind.Fixture, "رأس دش", "A-BH")]
    [InlineData(PartKind.Fixture, "حوض استحمام ركني", "A-BH")]
    [InlineData(PartKind.Wall, "سترة السطح", "A-PA")]
    [InlineData(PartKind.Wall, "جدار المبنى", null)]
    public void The_templates_types_take_the_guides_code(PartKind kind, string use, string? code) => Assert.Equal(code, MutamadCodes.Type(kind, use));

    [Theory]
    [InlineData("A-DO-02-01", "A-DO")]
    [InlineData("A-DO-02", "")]
    [InlineData("A-BR-01", "A-BR")]
    [InlineData("A-BR-", "")]
    [InlineData("A-XX-01", "")]
    [InlineData("D-02", "")]
    public void Only_complete_codes_count(string id, string prefix) => Assert.Equal(prefix, MutamadCodes.PrefixOf(id));

    [Fact]
    public void Type_names_carry_the_code_once()
    {
        Assert.Equal("A-SW رصيف 15 سم", MutamadCodes.TypeName(PartKind.Floor, "بلاطة الرصيف", "F-01", "رصيف 15 سم"));
        Assert.Equal("A-DO-02 0.90x2.10", MutamadCodes.TypeName(PartKind.Door, "باب الغرف", "D-02", "0.90x2.10"));
        Assert.Null(MutamadCodes.TypeName(PartKind.Door, "باب الغرف", "D-02", "A-DO-02 0.90x2.10"));
        Assert.Null(MutamadCodes.TypeName(PartKind.Floor, "بلاطة الدور", "F-03", "دور"));
    }

    private static Part Room(string key, string name, double area = 20, double width = 4, string id = "") => new(key, PartKind.Room, name) { Area = area, Width = width, Height = 3.2, Id = id };
    private static Part Door(string key, string code, string use, params string[] rooms) => new(key, PartKind.Door, use) { TypeCode = code, Rooms = rooms, Width = 1, Height = 2.2 };

    private static Dictionary<string, PartName> Named(params Part[] parts) => Mutamad.Name(parts).Names.ToDictionary(n => n.Part.Key);

    [Fact]
    public void Elements_are_numbered_and_related()
    {
        var entrance = Door("e", "D-03", "باب زجاجي", "hall"); entrance.Exterior = true;
        var names = Named(Room("bed", "غرفة نوم"), Room("hall", "ممر"), Room("bath", "حمام"),
            Door("d1", "D-02", "باب الغرف", "hall", "bed"), Door("d2", "D-02", "باب الغرف", "bath"), entrance,
            new Part("wc", PartKind.Fixture, "مرحاض") { Rooms = ["bath"] }, new Part("w", PartKind.Window, "شباك") { TypeKey = "t9", Rooms = ["bath"] },
            new Part("slab", PartKind.Floor, "بلاطة الدور"), new Part("walk", PartKind.Floor, "بلاطة الرصيف"),
            new Part("st", PartKind.Stair, ""), new Part("rail", PartKind.Railing, "") { Host = "st" });
        Assert.Equal(("A-DO-02-01", "A-BR-01"), (names["d1"].Id, names["d1"].RelatedTo));
        Assert.Equal("A-DO-02-02", names["d2"].Id);
        Assert.Equal("A-IE-01", names["e"].Id);
        // Only a toilet inside: the guide's definition makes it a water closet whatever it is called.
        Assert.Equal("A-WC-01", names["bath"].Id);
        Assert.Equal(("A-TO-01", "A-WC-01"), (names["wc"].Id, names["wc"].RelatedTo));
        Assert.Equal("A-BW-01-01", names["w"].Id);
        Assert.Equal("A-RU-01", names["bed"].RelatedTo);
        Assert.Equal(("A-SW-01", "A-LA-01"), (names["walk"].Id, names["walk"].RelatedTo));
        Assert.Equal("A-ST-01", names["rail"].RelatedTo);
        Assert.False(names.ContainsKey("slab"));
    }

    [Fact]
    public void Existing_codes_stay_and_copies_are_renumbered()
    {
        var names = Named(Room("a", "غرفة نوم", id: "A-BR-05"), Room("b", "غرفة نوم", id: "A-BR-05"), Room("c", "غرفة نوم"), Room("d", "غرفة ملابس", id: "A-SG-01"));
        Assert.Equal(["A-BR-05", "A-BR-01", "A-BR-02", "A-SG-01"], new[] { "a", "b", "c", "d" }.Select(k => names[k].Id));
    }

    [Fact]
    public void Naming_twice_changes_nothing()
    {
        var parts = new[] { Room("a", "غرفة نوم"), Room("b", "مطبخ"), Door("d", "D-02", "باب", "a") };
        foreach (var n in Mutamad.Name(parts).Names) { n.Part.Id = n.Id; n.Part.RelatedTo = n.RelatedTo; }
        Assert.DoesNotContain(Mutamad.Name(parts).Names, n => n.IsNew);
    }

    [Fact]
    public void Several_units_are_not_guessed()
    {
        var names = Named(new Part("u1", PartKind.Boundary, "") { Id = "A-RU-01" }, new Part("u2", PartKind.Boundary, "") { Id = "A-RU-02" }, Room("a", "غرفة نوم"));
        Assert.Equal("", names["a"].RelatedTo);
    }

    [Fact]
    public void Certain_violations_are_reported_with_their_measure()
    {
        var found = Mutamad.Check(Mutamad.Name([Room("a", "غرفة نوم", 6, 2.1), Room("b", "ممر", 5, 0.8), new Part("s", PartKind.Stair, "") { Width = 1, Tread = 0.27, Riser = 0.19 }]));
        Assert.Contains(found, f => f.Title.StartsWith("مساحة غرفة النوم") && f.Places[0] == "غرفة نوم (A-BR-01): 6.00 م²" && f.Keys[0] == "a");
        Assert.DoesNotContain(found, f => f.Title.StartsWith("عرض غرفة النوم"));
        Assert.Contains(found, f => f.Title.StartsWith("عرض الممر"));
        Assert.Contains(found, f => f.Title.StartsWith("عمق الدرجة"));
        Assert.Contains(found, f => f.Title.StartsWith("ارتفاع القائمة"));
        Assert.Contains(found, f => f.Title.StartsWith("زجاج أقل"));
    }

    [Fact]
    public void Width_is_measured_across_the_room()
    {
        Assert.Equal(3, Mutamad.WidthOf([(0, 0), (5, 0), (5, 3), (0, 3)]), 6);
        Assert.Equal(1, Mutamad.WidthOf([(0, 0), (3, 3), (3 - 0.70710678, 3 + 0.70710678), (-0.70710678, 0.70710678)]), 5);
    }

    [Fact]
    public void Each_floors_unit_owns_its_own_rooms()
    {
        Part On(Part p, string level) { p.Level = level; return p; }
        var names = Named(On(new Part("u1", PartKind.Boundary, "") { TypeCode = "A-RU" }, "0"), On(new Part("u2", PartKind.Boundary, "") { TypeCode = "A-RU" }, "1"), On(Room("a", "غرفة نوم"), "1"), On(Room("b", "مطبخ"), "0"));
        Assert.Equal(("A-RU-02", "A-RU-01"), (names["a"].RelatedTo, names["b"].RelatedTo));
    }

    [Fact]
    public void The_exported_file_is_read_back()
    {
        string[] good = ["FILE_SCHEMA(('IFC4'));", "#9=IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.);", "#50=IFCPROPERTYSINGLEVALUE('element_id',$,IFCTEXT('A-BR-01'),$);"];
        Assert.Empty(MutamadFile.Problems(good, ["A-BR-01"]));
        Assert.Contains("A-BR-02", Assert.Single(MutamadFile.Problems(good, ["A-BR-01", "A-BR-02"])));
        Assert.Equal(3, MutamadFile.Problems(["FILE_SCHEMA(('IFC2X3'));", "#9=IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.);"], ["A-BR-01"]).Count);
    }
}

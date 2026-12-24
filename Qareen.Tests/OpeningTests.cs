using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class OpeningTests
{
    private static Opening Door(string key, string name, double? w, double? h, string code = "", string use = "", int count = 1, string nature = "", string family = "Single") =>
        new(key, true, family, name) { Code = code, Use = use, Mark = code, Width = w, Height = h, Count = count, Nature = nature };

    [Fact]
    public void A_repeated_type_joins_the_coded_one()
    {
        var plan = OpeningRules.Plan([Door("a", "باب", 900, 2200, use: "باب غرفة", count: 5), Door("b", "D-01 باب غرفة 90×220", 900, 2200, "D-01", "باب غرفة")]);
        var merge = Assert.Single(plan.Merges);
        Assert.Equal("a", merge.From.Key);
        Assert.Equal("b", merge.To.Key);
        Assert.Empty(plan.Codes);
    }

    [Fact]
    public void Another_use_family_material_or_kind_is_never_merged()
    {
        Assert.Empty(OpeningRules.Merges([Door("a", "أ", 900, 2200, "D-01", "غرفة"), Door("b", "ب", 900, 2200, "D-02", "حمام")]));
        Assert.Empty(OpeningRules.Merges([Door("a", "أ", 900, 2200), Door("b", "ب", 900, 2200, family: "Sliding")]));
        Assert.Empty(OpeningRules.Merges([Door("a", "أ", 900, 2200, nature: "Fire Rating=60"), Door("b", "ب", 900, 2200)]));
        Assert.Empty(OpeningRules.Merges([Door("a", "أ", 900, 2200), new Opening("b", false, "Single", "ب") { Width = 900, Height = 2200, Count = 1 }]));
        Assert.Empty(OpeningRules.Merges([Door("a", "أ", null, null), Door("b", "ب", null, null)]));
    }

    [Fact]
    public void Names_state_the_real_size_and_keep_the_official_prefix()
    {
        var plan = OpeningRules.Plan([Door("a", "A-DO-01 باب 80 سم", 900, 2200, "D-01", "باب الحمام"), Door("b", "0762 x 2032mm", 915, 2134)]);
        Assert.Equal(["A-DO-01 باب الحمام 90×220", "D-02 باب 91.5×213.4"], plan.Names.Select(n => n.Name));
        Assert.Equal(["D-02"], plan.Marks.Select(m => m.Mark));
    }

    [Fact]
    public void A_second_press_finds_nothing()
    {
        Assert.True(OpeningRules.Plan([Door("a", "A-DO-01 باب الحمام 90×220", 900, 2200, "D-01", "باب الحمام")]).IsEmpty);
        Assert.True(OpeningRules.Plan([Door("a", "0915 x 2134mm", 915, 2134, count: 0)]).IsEmpty);
    }

    [Fact]
    public void A_repeated_code_stays_with_the_most_drawn_type()
    {
        var plan = OpeningRules.Plan([Door("a", "أ", 800, 2200, "D-01", "أ", 1), Door("b", "ب", 900, 2200, "D-01", "ب", 6), Door("c", "ج", 1000, 2200, "D-02", "ج", 1)]);
        var given = Assert.Single(plan.Codes);
        Assert.Equal("a", given.Type.Key);
        Assert.Equal("D-03", given.Code);
    }

    [Fact]
    public void Equal_names_in_one_family_are_told_apart_by_code()
    {
        var plan = OpeningRules.Plan([Door("a", "A-DO باب", 900, 2200, "D-01", "باب", nature: "خشب"), Door("b", "A-DO باب 80×200", 900, 2200, "D-02", "باب", nature: "حديد")]);
        Assert.Equal(["A-DO باب 90×220", "A-DO باب 90×220 D-02"], plan.Names.Select(n => n.Name));
        Assert.Single(OpeningRules.Lookalikes([Door("a", "أ", 900, 2200, "D-01", nature: "خشب"), Door("b", "ب", 900, 2200, "D-02", nature: "حديد")]));
    }

    [Fact]
    public void What_differs_in_use_number_or_place_is_kept()
    {
        Assert.Empty(OpeningRules.Merges([Door("a", "باب غرفة نوم خشب", 900, 2200, count: 6), Door("b", "D-01 باب الحمام", 900, 2200, "D-01", "باب الحمام")]));
        Assert.Empty(OpeningRules.Merges([Door("a", "أ", 900, 2200, "D-01", "باب"), Door("b", "ب", 900, 2200, "D-05", "باب")]));
        var wood = Door("a", "خشب", 900, 2200); wood.Mark = "D1";
        var steel = Door("b", "حديد", 900, 2200); steel.Mark = "D2";
        Assert.Empty(OpeningRules.Merges([wood, steel]));
        var held = Door("a", "باب", 900, 2200); held.IsHeld = true;
        var free = Door("b", "باب 2", 900, 2200, count: 9);
        Assert.Equal("a", Assert.Single(OpeningRules.Merges([held, free])).To.Key);
        free.IsHeld = true;
        Assert.Empty(OpeningRules.Merges([held, free]));
    }

    [Fact]
    public void A_new_code_is_never_one_another_element_has() =>
        Assert.Equal("G-02", Assert.Single(OpeningRules.Plan([new Opening("a", false, "Window", "ن") { Width = 600, Height = 1200, Count = 1 }], ["G-01"]).Codes).Code);

    [Fact]
    public void A_name_still_held_by_a_repeated_type_waits_for_the_merge()
    {
        var original = Door("a", "D-01 باب غرفة 90×220", 900, 2200, "D-01", "باب غرفة", 1);
        var plan = OpeningRules.Plan([original, Door("b", "D-01 باب غرفة 80×220", 900, 2200, "D-01", "باب غرفة", 5)]);
        Assert.Single(plan.Merges);
        Assert.Empty(plan.Names);
    }

    [Theory]
    [InlineData("D-01 باب غرفة خشب زان 90×220", "D-01 باب غرفة خشب زان 90×220")]
    [InlineData("D-01 باب غرفة خشب زان 80×220", "D-01 باب غرفة خشب زان 90×220")]
    [InlineData("D-01 باب غرفة خشب زان ٨٠×٢٢٠ 2", "D-01 باب غرفة خشب زان 90×220")]
    [InlineData("D-01 باب 900×2200", "D-01 باب 900×2200")]
    [InlineData("D-01 Single 800 x 2200mm", "D-01 باب غرفة 90×220")]
    public void Only_what_is_wrong_in_a_name_changes(string was, string now) => Assert.Equal(now, OpeningRules.Name(Door("a", was, 900, 2200, "D-01", "باب غرفة"), "D-01"));

    [Fact]
    public void The_official_number_follows_a_new_code() =>
        Assert.Equal("A-DO-02 باب غرفة 80×220", OpeningRules.Name(Door("a", "A-DO-01 باب غرفة 90×220 2", 800, 2200, "D-01", "باب غرفة"), "D-02"));

    [Theory]
    [InlineData("0915 x 2134mm", 915, 2134, false)]
    [InlineData("باب 90×220", 900, 2200, false)]
    [InlineData("باب 0.9*2.2", 900, 2200, false)]
    [InlineData("باب ٩٠×٢٢٠", 900, 2200, false)]
    [InlineData("wc win 600*1600", 600, 1200, true)]
    [InlineData("باب حمام", 900, 2200, false)]
    public void A_name_lies_when_its_size_is_not_the_types(string name, double w, double h, bool lies) => Assert.Equal(lies, OpeningRules.Lies(Door("a", name, w, h)));

    [Fact]
    public void The_audit_offers_one_press_for_each()
    {
        var facts = new AuditFacts { RecordedColour = "#121212", Openings = [Door("a", "باب", 900, 2200, use: "باب غرفة"), Door("b", "D-01 باب غرفة 80×200", 900, 2200, "D-01", "باب غرفة")] };
        var found = Audit.Run(new ProjectState(), facts);
        Assert.Equal(["باب ← D-01 باب غرفة 80×200"], Assert.Single(found, f => f.Repair == Repair.OpeningTwins).Places);
        Assert.Equal(["D-01 باب غرفة 80×200 ← D-01 باب غرفة 90×220"], Assert.Single(found, f => f.Repair == Repair.OpeningNames).Places);
    }

    [Fact]
    public void A_different_description_is_a_different_door()
    {
        Assert.Empty(OpeningRules.Merges([Door("a", "D-01 باب غرفة خشب 90×220", 900, 2200, "D-01", "باب غرفة", 5), Door("b", "باب غرفة حديد مقاوم للحريق 90×220", 900, 2200, "D-01", "باب غرفة")]));
        Assert.Empty(OpeningRules.Merges([Door("a", "باب خشب", 900, 2200), Door("b", "باب حديد", 900, 2200)]));
        Assert.Single(OpeningRules.Merges([Door("a", "D-01 باب غرفة خشب 90×220", 900, 2200, "D-01", "باب غرفة", 5), Door("b", "D-01 باب غرفة خشب 90×220 2", 900, 2200, "D-01", "باب غرفة")]));
    }

    [Fact]
    public void Numbers_written_by_hand_stay_on_their_doors()
    {
        Opening Hand(string key, string name, string mark, int count) { var o = Door(key, name, 900, 2200, count: count); o.Mark = mark; return o; }
        var plan = OpeningRules.Plan([Hand("a", "باب المدخل", "D-07", 3), Hand("b", "باب الحمام", "D-01", 2), Hand("c", "باب المطبخ", "D-02", 1), Hand("d", "باب المخزن", "", 1)]);
        Assert.DoesNotContain(plan.Marks, m => m.Type.Mark.Length > 0);
        Assert.Equal(["D-07", "D-01", "D-02", "D-03"], plan.Codes.Select(c => c.Code));
    }

    [Theory]
    [InlineData("D-01 باب 0,90×2,20", "D-01 باب 0,90×2,20")]
    [InlineData("D-01 باب ٠٫٩٠×٢٫٢٠", "D-01 باب ٠٫٩٠×٢٫٢٠")]
    [InlineData("D-01 باب ۹۰×۲۲۰", "D-01 باب ۹۰×۲۲۰")]
    [InlineData("D-01 نافذة زجاج 6×12×6 90×220", "D-01 نافذة زجاج 6×12×6 90×220")]
    [InlineData("D-01 باب زجاج 10 مم 80×220", "D-01 باب زجاج 10 مم 90×220")]
    [InlineData("D-01 Fire Rated FR60 Steel 80×220", "D-01 Fire Rated FR60 Steel 90×220")]
    public void Names_are_corrected_without_losing_a_word(string was, string now) => Assert.Equal(now, OpeningRules.Name(Door("a", was, 900, 2200, "D-01", "باب غرفة"), "D-01"));
}

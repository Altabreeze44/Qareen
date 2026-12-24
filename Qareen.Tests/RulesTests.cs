using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class RulesTests
{
    private static PlanSheet Sheet(string number, string stage, string status) => new(number, number, "لوحة", stage, status, null);
    private static Element Coded(string code, string stage = "2 المساقط", string use = "") => new(code, code, use, stage, "نوع", false);

    [Theory]
    [InlineData("ارضيه", "أرضيّة بورسلان", true)]
    [InlineData("١٢", "W-12", true)]
    [InlineData("مءذنه", "مئذنة", false)]
    [InlineData("جدار سور", "جدار السور المصمت", true)]
    [InlineData("", "أي شيء", true)]
    public void Search_forgives_spelling(string query, string text, bool found) => Assert.Equal(found, ArabicSearch.Hit(query, text));

    [Fact]
    public void Stage_reads_number_and_title()
    {
        Assert.Equal(new Stage(3, "الواجهات"), Stage.Parse(" 3 الواجهات "));
        Assert.Equal(new Stage(4, "القطاعات"), Stage.Parse("٤ القطاعات"));
        Assert.True(Stage.Parse(null).IsNone);
        Assert.True(Stage.Parse("7 التسليم").CompareTo(Stage.Parse("غير مرقمة")) < 0);
    }

    [Fact]
    public void Codes_sort_by_number() =>
        Assert.Equal(["D-02", "D-10", "W-01"], ElementRules.Sort([Coded("W-01"), Coded("D-10"), Coded("D-02")]).Select(e => e.Code));

    [Fact]
    public void Offer_follows_the_view_and_never_goes_empty()
    {
        var all = ElementRules.Sort([Coded("W-01"), Coded("G-01", "3 الواجهات", "جدار زجاجي")]);
        Assert.Equal("G-01", Assert.Single(ElementRules.Offer(all, 3, false, null)).Code);
        Assert.Equal(2, ElementRules.Offer(all, 3, true, null).Count);
        Assert.Equal(2, ElementRules.Offer(all, 5, false, null).Count);
        Assert.Equal("G-01", Assert.Single(ElementRules.Offer(all, 2, false, "زجاجى")).Code);
    }

    [Fact]
    public void Repeated_codes_are_named_once() => Assert.Equal(["W-01"], ElementRules.RepeatedCodes([Coded("W-01"), Coded("w-01"), Coded("W-02")]));

    [Fact]
    public void Views_accept_the_right_elements()
    {
        Assert.True(ViewRules.Accepts(ViewRole.Model3D, false));
        Assert.False(ViewRules.Accepts(ViewRole.Model3D, true));
        Assert.False(ViewRules.Accepts(ViewRole.Schedule, true));
        Assert.True(ViewRules.Accepts(ViewRole.Drafting, true));
    }

    [Fact]
    public void Status_reads_hand_typed_words_and_keeps_unknown_ones()
    {
        Assert.Equal(SheetState.NotStarted, SheetStates.Read(""));
        Assert.Equal(SheetState.NotStarted, SheetStates.Read("لم تبدا"));
        Assert.Equal(SheetState.Done, SheetStates.Read(" مكتمله "));
        Assert.Null(SheetStates.Read("متوقفة"));
        Assert.Equal("متوقفة", Sheet("1", "2 س", "متوقفة").StatusText);
    }

    [Fact]
    public void Plan_counts_only_staged_sheets_and_never_rounds_up_to_100()
    {
        var sheets = Enumerable.Range(1, 200).Select(i => Sheet($"A{i:000}", "2 المساقط", i == 200 ? "" : "مكتملة")).Append(Sheet("00", "", "مكتملة"));
        var plan = new WorkPlan(sheets);
        Assert.Equal(200, plan.Total);
        Assert.Equal(99, plan.Percent);
        Assert.Equal("A200", plan.Next!.Number);
    }

    [Fact]
    public void Next_step_finishes_started_work_first()
    {
        Assert.Equal("09", new WorkPlan([Sheet("01", "1 الموقع", ""), Sheet("09", "3 الواجهات", "قيد العمل")]).Next!.Number);
        Assert.Equal("05", new WorkPlan([Sheet("01", "1 الموقع", "للمراجعة"), Sheet("05", "2 المساقط", "")]).Next!.Number);
        Assert.Equal("01", new WorkPlan([Sheet("01", "1 الموقع", "للمراجعة")]).Next!.Number);
        Assert.Null(new WorkPlan([Sheet("01", "1 الموقع", "مكتملة")]).Next);
        Assert.Equal(0, new WorkPlan([]).Percent);
    }

    [Fact]
    public void Fields_group_by_prefix_and_leave_the_colour_to_identity()
    {
        var groups = FieldRules.Arrange([new("1", "أرض_رقم_القطعة", " "), new("2", "هوية_لون_أساسي", "x"), new("3", "هوية_اسم_المكتب", "م"), new("4", "Client", "")]);
        Assert.Equal(["الأرض", "المكتب"], groups.Select(g => g.Title));
        Assert.Equal("رقم القطعة", groups[0].Fields[0].Label);
        Assert.True(groups[0].Fields[0].IsMissing);
    }

    [Theory]
    [InlineData("#B08D57", "#B08D57")]
    [InlineData("abc", "#AABBCC")]
    [InlineData("#12", null)]
    [InlineData("zzzzzz", null)]
    [InlineData("-12345", null)]
    public void Colours_parse(string text, string? expected) => Assert.Equal(expected, Ink.Parse(text)?.ToString());

    [Fact]
    public void Revit_integer_is_blue_high() => Assert.Equal(18 + 52 * 256 + 86 * 65536, new Ink(18, 52, 86).ToRevitInteger());

    [Fact]
    public void Unreadable_pairs_are_refused()
    {
        Assert.Null(IdentityRules.Problem(Ink.DefaultMain, Ink.DefaultAccent));
        Assert.NotNull(IdentityRules.Problem(new Ink(230, 230, 230), Ink.DefaultMain));
        Assert.NotNull(IdentityRules.Problem(Ink.DefaultMain, new Ink(40, 30, 30)));
    }

    [Theory]
    [InlineData("هوية - لون أساسي", InkRole.Main)]
    [InlineData("هوية - إطار", InkRole.Main)]
    [InlineData("هوية ink 2.6 عريض", InkRole.Main)]
    [InlineData("هوية نص gold 2", InkRole.Accent)]
    [InlineData("شعار - ذهبي عريض", InkRole.Accent)]
    [InlineData("هوية نص gray 2", InkRole.None)]
    [InlineData("هوية white 3", InkRole.None)]
    [InlineData("Text ink", InkRole.None)]
    public void Styles_take_their_role_from_the_template(string name, InkRole role) => Assert.Equal(role, IdentityRules.RoleOf(name));

    [Fact]
    public void Logo_keeps_its_proportions()
    {
        Assert.Equal((36, 9), IdentityRules.Fit(400, 100, 36, 20));
        Assert.Equal((10, 20), IdentityRules.Fit(50, 100, 36, 20));
    }

    [Fact]
    public void Logo_space_survives_a_second_upload()
    {
        Assert.Equal((34.92, 19.4), IdentityRules.ReadSlot(IdentityRules.SlotName(34.92, 19.4)));
        Assert.Equal((34.92, 19.4), IdentityRules.ReadSlot("qareen-logo 34.92x19.4.png"));
        Assert.Equal((36, 20), IdentityRules.ReadSlot("qareen-logo 36x20.jpeg"));
        Assert.Null(IdentityRules.ReadSlot("logo 3x4"));
        Assert.Null(IdentityRules.ReadSlot("qareen-logo 0x4"));
        Assert.Null(IdentityRules.ReadSlot(null));
    }

    [Theory]
    [InlineData("3.60", 3.6)]
    [InlineData("٣٫٦", 3.6)]
    [InlineData("+4,2", 4.2)]
    [InlineData("-0.45", -0.45)]
    [InlineData("−1.5", -1.5)]
    [InlineData("three", null)]
    [InlineData("", null)]
    [InlineData("NaN", null)]
    public void Metres_accept_arabic_input(string text, double? expected) => Assert.Equal(expected, LevelRules.ReadMetres(text));

    [Fact]
    public void Levels_sort_and_show_storey_heights()
    {
        var rows = LevelRules.Arrange([new("b", "الأول", 4.2), new("a", "الأرضي", 0), new("c", "السطح", 7.8)]);
        Assert.Equal(["c", "b", "a"], rows.Select(r => r.Level.Key));
        Assert.Null(rows[0].HeightAbove);
        Assert.Equal(3.6, rows[1].HeightAbove!.Value, 6);
    }

    [Fact]
    public void Bad_level_edits_are_explained()
    {
        LevelInfo[] ok = [new("a", "الأرضي", 0), new("b", "الأول", 4)];
        Assert.Null(LevelRules.Problem(ok));
        Assert.Contains("الأرضي", LevelRules.Problem([ok[0], new("b", "الأرضي ", 4)]));
        Assert.NotNull(LevelRules.Problem([ok[0], new("b", " ", 4)]));
        Assert.NotNull(LevelRules.Problem([ok[0], new("b", "الأول", 0)]));
        Assert.NotNull(LevelRules.Problem([ok[0], new("b", "دور {1}", 4)]));
    }

    [Fact]
    public void Package_readiness_names_what_is_missing()
    {
        PlanSheet[] sheets = [Sheet("01", "1 الموقع", "مكتملة"), Sheet("02", "2 المساقط", "للمراجعة")];
        var package = new Package("الأمانة", ["01", "02", "deleted"]);
        Assert.Equal(["02"], package.Unfinished(sheets).Select(s => s.Number));
        Assert.Equal("الأمانة 2026-12-24 143205", Package.FileName("الأمانة", new System.DateTime(2026, 12, 24, 14, 32, 5)));
        Assert.Equal("أ-ب 2026-01-02 030400", Package.FileName("أ/ب", new System.DateTime(2026, 1, 2, 3, 4, 0)));
    }
}

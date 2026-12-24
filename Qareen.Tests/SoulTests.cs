using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class SoulTests
{
    private static SoulFacts Healthy() => new()
    {
        LengthUnit = "متر", Place = "الرياض", Phases = ["قائم", "جديد"], StartingView = "البداية", Levels = [new("a", "الأرضي", 0), new("b", "الأول", 4)],
        ViewTemplates = ["مسقط"], SheetCount = 2, Frames = ["إطار A3"], PrintSets = ["العميل"], TextStyles = ["نص 2.5"], KeynoteFile = "notes.txt", Families = 20, Materials = ["خرسانة"], Megabytes = 30,
    };

    private static SoulLine Line(SoulFacts facts, string title) => SoulRules.Run(facts).Single(l => l.Title == title);

    [Fact]
    public void A_healthy_file_needs_nothing_and_still_shows_every_setting()
    {
        var lines = SoulRules.Run(Healthy());
        Assert.DoesNotContain(lines, l => l.NeedsWork);
        Assert.Null(SoulRules.First(lines));
        Assert.Equal(7, lines.Select(l => l.Area).Distinct().Count());
        Assert.True(lines.Count > 25);
        Assert.Equal(lines.Count, lines.Select(l => l.Title).Distinct().Count());
        Assert.All(lines, l => Assert.False(string.IsNullOrWhiteSpace(l.Title)));
    }

    [Fact]
    public void An_empty_file_does_not_fail_and_every_problem_is_explained()
    {
        var lines = SoulRules.Run(new SoulFacts());
        Assert.All(lines.Where(l => l.Verdict != Verdict.Good), l => Assert.NotEqual("", l.Advice));
        Assert.Contains(lines, l => l is { Title: "المناسيب", Verdict: Verdict.Missing });
    }

    [Fact]
    public void Imperial_and_foreign_files_are_offered_a_correction()
    {
        var facts = Healthy(); facts.IsMetric = false; facts.PlaceIsInside = false; facts.LevelsWithoutPlan = ["السطح"];
        Assert.Equal(SoulFix.Metric, Line(facts, "الوحدات").Fix);
        Assert.Equal(SoulFix.Place, Line(facts, "موقع المشروع").Fix);
        Assert.Equal(SoulFix.LevelPlans, Line(facts, "مسقط لكل منسوب").Fix);
        Assert.Equal("الوحدات", SoulRules.First(SoulRules.Run(facts))!.Title);
    }

    [Fact]
    public void The_first_step_is_what_breaks_drawings_not_what_is_only_untidy()
    {
        var facts = Healthy(); facts.StartingView = ""; facts.LostLinks = ["a.jpg"];
        Assert.Equal("الملفات المرتبطة", SoulRules.First(SoulRules.Run(facts))!.Title);
    }

    [Fact]
    public void A_template_is_not_blamed_for_empty_client_data()
    {
        var facts = Healthy(); facts.IsTemplateFile = true; facts.EmptyInfo = ["اسم العميل"];
        Assert.DoesNotContain(SoulRules.Run(facts), l => l.Title == "بيانات المشروع");
        facts.IsTemplateFile = false;
        Assert.True(Line(facts, "بيانات المشروع").NeedsWork);
    }

    [Fact]
    public void Things_that_can_be_selected_carry_their_keys()
    {
        var facts = Healthy(); facts.ImportedCad = [new("site.dwg", "k1")]; facts.EmptySheets = [new("05 السطح", "k2")];
        Assert.Equal(["k1"], Line(facts, "ملفات CAD مستوردة").Keys);
        Assert.Equal(["k2"], Line(facts, "لوحات فارغة").Keys);
    }

    [Theory]
    [InlineData("عبدالله سالم", true)]
    [InlineData("Designer", false)]
    [InlineData("اسم المعماري", false)]
    [InlineData("—", false)]
    [InlineData(null, false)]
    public void Only_people_are_found_in_the_signature_boxes(string? value, bool person) => Assert.Equal(person, PrivacyRules.IsPerson(value));

    [Fact]
    public void Long_lists_are_cut_and_counted() => Assert.Equal("a، b و2 غيرها", SoulRules.Names(["a", "b", "c", "d"], 2));

    [Theory]
    [InlineData("Default New Material(3)", true)]
    [InlineData("خرسانة", false)]
    [InlineData("Concrete", false)]
    public void Only_automatic_material_names_are_stray(string name, bool stray) => Assert.Equal(stray, SoulRules.IsStrayMaterial(name));

    [Fact]
    public void Every_offered_city_is_inside_the_kingdom()
    {
        Assert.All(City.All, c => Assert.True(City.IsInside(c.Latitude, c.Longitude), c.Name));
        Assert.False(City.IsInside(42.4, -71));
        Assert.Equal(City.All.Count, City.All.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void Only_what_the_file_lacks_is_given_once() => Assert.Equal(["قطاع"], GiftRules.Missing(["Plan", "قطاع", "قطاع"], ["plan"]));

    [Fact]
    public void Old_sheets_learn_their_stage_from_what_they_show()
    {
        var stages = GiftRules.StagesByRole([(ViewRole.Plan, "2 المساقط"), (ViewRole.Plan, "2 المساقط"), (ViewRole.Plan, "7 أخرى"), (ViewRole.Section, ""), (ViewRole.None, "1 البيانات")]);
        Assert.Equal("2 المساقط", stages[ViewRole.Plan]);
        Assert.Single(stages);
        Assert.Equal(ViewRole.Elevation, GiftRules.MainRole([ViewRole.None, ViewRole.Plan, ViewRole.Elevation, ViewRole.Elevation]));
        Assert.Equal(ViewRole.Plan, GiftRules.MainRole([ViewRole.Section, ViewRole.Plan]));
        Assert.Equal(ViewRole.None, GiftRules.MainRole([]));
    }
}

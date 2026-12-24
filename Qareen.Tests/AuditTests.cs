using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class AuditTests
{
    private static ProjectState Clean() => new()
    {
        Elements = [new("1", "W-01", "جدار", "2 المساقط", "W", false)],
        Sheets = [new("s0", "00", "خطة العمل", "", "", ""), new("s1", "01", "الموقع", "1 البيانات والموقع", "مكتملة", "")],
        Fields = [new("f", "أرض_الحي", "النسيم")],
        Levels = [new("a", "الأرضي", 0), new("b", "الأول", 4)],
        Packages = [new("الأمانة", ["s1"])],
    };

    private static AuditFacts Matching() => new() { RecordedColour = "#121212" };

    [Fact]
    public void A_project_in_agreement_has_no_findings() => Assert.Empty(Audit.Run(Clean(), Matching()));

    [Fact]
    public void Status_repair_covers_spelling_but_not_unknown_words()
    {
        var state = Clean();
        state.Sheets = [new("s1", "01", "أ", "1 الموقع", "", ""), new("s2", "02", "ب", "1 الموقع", "مكتمله", ""), new("s3", "03", "ج", "1 الموقع", "متوقفة", "")];
        state.Packages = [];
        var findings = Audit.Run(state, Matching());
        Assert.Equal(["01 أ", "02 ب"], Assert.Single(findings, f => f.Repair == Repair.SheetStatuses).Places);
        Assert.Equal("03 ج (متوقفة)", Assert.Single(findings, f => f.Title == "حالة لا تعرفها الخطة").Places.Single());
    }

    [Fact]
    public void Stage_wording_follows_the_majority()
    {
        var state = Clean();
        state.Elements = [new("1", "W-01", "أ", "2 المساقط", "W", false), new("2", "W-02", "ب", "2 المساقط", "W", false), new("3", "W-03", "ج", "2 مساقط", "W", false)];
        Assert.Equal("المساقط", Audit.StageWording(state)[2]);
        Assert.Equal("2 مساقط ← المساقط", Assert.Single(Audit.Run(state, Matching()), f => f.Repair == Repair.StageWording).Places.Single());
    }

    [Fact]
    public void Every_disagreement_is_reported_at_its_station()
    {
        var state = Clean();
        state.Fields = [new("f", "أرض_الحي", "")];
        state.Levels = [new("a", "الأرضي", 0), new("b", "الأرضي", 4)];
        state.Elements = [new("1", "W-01", "", "2 المساقط", "W", false), new("2", "W-01", "ب", "2 المساقط", "X", false)];
        state.Packages = [new("العميل", [])];
        var stations = Audit.Run(state, new AuditFacts { RecordedColour = "كحلي", LostParameters = ["عنصر_الكود"], EmptySheets = ["01"] }).Select(f => f.Station).ToHashSet();
        Assert.Equal(7, stations.Count);
    }

    [Fact]
    public void Container_codes_follow_the_project_number()
    {
        Assert.Equal("2027014-ABC-ZZ-00-DR-A-1004", ContainerRules.Corrected("AR2026001-ABC-ZZ-00-DR-A-1004", "2027-014"));
        Assert.Equal("2027014-ABC-1", ContainerRules.Corrected("AR2026001-ABC-1", "٢٠٢٧/٠١٤"));
        Assert.Null(ContainerRules.Corrected("AR2026001-ABC-1", "AR-2026-001"));
        Assert.Null(ContainerRules.Corrected("AR2026001-ABC-1", "رقم المشروع"));
        Assert.Null(ContainerRules.Corrected("", "2027-014"));
        Assert.Equal("X-1: 01، 02", Assert.Single(ContainerRules.Repeated([new("a", "01", "X-1"), new("b", "02", "x-1"), new("c", "03", ""), new("d", "04", "")])));
    }

    [Fact]
    public void Recorded_colours_keep_the_words_around_them()
    {
        Ink main = new(18, 18, 18), accent = new(176, 141, 87);
        Assert.False(RecordedColours.Agree("#1F2937 / ذهبي #B08D57", main, accent));
        Assert.Equal("#121212 / ذهبي #B08D57", RecordedColours.Write("#1F2937 / ذهبي #B08D57", main, accent));
        Assert.Equal("#121212 / #B08D57", RecordedColours.Write("كحلي", main, accent));
        Assert.True(RecordedColours.Agree("#121212", main, accent));
        Assert.False(RecordedColours.Agree("#121212 / #FFFFFF", main, accent));
    }

    [Fact]
    public void A_full_set_must_hold_every_planned_sheet()
    {
        var state = Clean();
        state.Packages = [new("الملف كامل", []), new("الأمانة", ["s1"])];
        Assert.Equal(["01 الموقع"], Assert.Single(Audit.Run(state, Matching()), f => f.Repair == Repair.FullPackage).Places);
    }

    [Fact]
    public void Empty_client_data_is_expected_in_the_template_file()
    {
        var state = Clean();
        state.Fields = [new("f", "أرض_الحي", "")];
        Assert.Single(Audit.Run(state, Matching()));
        state.IsTemplateFile = true;
        Assert.Empty(Audit.Run(state, Matching()));
    }

    [Fact]
    public void Rooms_that_do_not_show_offer_one_press_and_unnamed_ones_only_the_place()
    {
        var found = Audit.Run(new ProjectState(), new AuditFacts { HiddenRooms = ["مسقط الأرضي: المطبخ 4"], UnnamedRooms = ["الدور الأرضي: 1"], UnnamedRoomKeys = ["k"] });
        Assert.Single(found, f => f.Repair == Repair.RoomNames);
        Assert.Equal(["k"], Assert.Single(found, f => f.Title == "فراغات بلا اسم").Keys);
    }
}

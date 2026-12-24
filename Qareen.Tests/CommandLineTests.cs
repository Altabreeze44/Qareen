using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class CommandLineTests
{
    private const string Site = "1 البيانات والموقع", Plans = "2 المساقط", Elevations = "3 الواجهات", Sections = "4 القطاعات", Tables = "5 الجداول", Shots = "6 الإظهار";

    /// <summary>52 sheets in three sets, as the template holds them.</summary>
    private static ProjectState Project()
    {
        (string Number, string Name, string Stage, string Status)[] sheets =
        [
            ("00", "خطة العمل", "", ""), ("01", "الموقع العام", Site, "مكتملة"), ("02", "بيانات المشروع", Site, "مكتملة"),
            ("03", "مسقط الدور الأرضي", Plans, "مكتملة"), ("04", "مسقط الدور الأول", Plans, "قيد العمل"), ("05", "مسقط الملحق العلوي", Plans, ""), ("06", "مسقط السطح العلوي", Plans, ""), ("07", "مسقط الأثاث الدور الأرضي", Plans, ""), ("08", "مسقط الأثاث الدور الأول", Plans, "متوقفة"),
            ("09", "الواجهة الشمالية الرئيسية", Elevations, ""), ("10", "الواجهة الجنوبية", Elevations, ""), ("11", "الواجهة الشرقية", Elevations, ""), ("12", "الواجهة الغربية", Elevations, ""),
            ("13", "القطاع الطولي أ-أ", Sections, ""), ("14", "القطاع العرضي ب-ب", Sections, ""), ("15", "جدول الأبواب", Tables, ""), ("16", "جدول النوافذ", Tables, ""), ("17", "المنظور الخارجي", Shots, ""),
            ("A-001", "غلاف مخططات الأمانة", Site, ""), ("A-002", "الموقع العام", Site, ""), ("A-101", "مسقط الدور الأرضي", Plans, ""), ("A-102", "مسقط الدور الأول", Plans, ""), ("A-103", "مسقط الملحق العلوي", Plans, ""), ("A-104", "مسقط السطح العلوي", Plans, ""),
            ("A-201", "الواجهة الشمالية", Elevations, ""), ("A-202", "الواجهة الجنوبية", Elevations, ""), ("A-203", "الواجهة الشرقية", Elevations, ""), ("A-204", "الواجهة الغربية", Elevations, ""), ("A-301", "القطاع الطولي أ-أ", Sections, ""), ("A-302", "القطاع العرضي ب-ب", Sections, ""),
            ("WD-001", "غلاف المخططات التنفيذية", Site, ""), ("WD-101", "مسقط الدور الأرضي", Plans, ""), ("WD-102", "مسقط الدور الأول", Plans, ""), ("WD-103", "مسقط الملحق العلوي", Plans, ""), ("WD-104", "مسقط السطح العلوي", Plans, ""), ("WD-111", "أرضيات الدور الأرضي", Plans, ""), ("WD-112", "أرضيات الدور الأول", Plans, ""), ("WD-121", "أسقف الدور الأرضي", Plans, ""), ("WD-122", "أسقف الدور الأول", Plans, ""),
            ("WD-201", "الواجهة الشمالية", Elevations, ""), ("WD-202", "الواجهة الجنوبية", Elevations, ""), ("WD-203", "الواجهة الشرقية", Elevations, ""), ("WD-204", "الواجهة الغربية", Elevations, ""), ("WD-301", "القطاع الطولي أ-أ", Sections, ""), ("WD-302", "القطاع العرضي ب-ب", Sections, ""),
            ("WD-401", "تفاصيل الدرج", Sections, ""), ("WD-402", "تفاصيل الحمامات", Sections, ""), ("WD-403", "تفاصيل السور", Sections, ""), ("WD-501", "جدول الأبواب", Tables, ""), ("WD-502", "جدول النوافذ", Tables, ""), ("WD-503", "جدول التشطيبات", Tables, ""), ("WD-504", "جدول الأكواد", Tables, ""),
        ];
        (string Code, string Use, string Stage, bool Detail)[] elements =
        [
            ("W-01", "جدار خارجي بلوك معزول", Plans, false), ("W-02", "جدار داخلي بلوك 15 سم", Plans, false), ("W-03", "جدار داخلي بلوك 10 سم", Plans, false), ("W-04", "جدار السور", Plans, false), ("W-10", "جدار زجاجي", Elevations, false),
            ("D-01", "باب رئيسي خشب", Plans, false), ("D-02", "باب غرفة", Plans, false), ("D-03", "باب حمام", Plans, false), ("G-01", "نافذة ألمنيوم مزدوجة", Elevations, false), ("G-02", "نافذة حمام", Elevations, false),
            ("F-01", "أرضية بورسلان", Plans, false), ("F-02", "أرضية رخام", Plans, false), ("S-01", "مغسلة", Plans, false), ("S-02", "كرسي إفرنجي", Plans, false), ("P-01", "موقف سيارة", Plans, false), ("H-01", "تهشير خرسانة", Sections, true), ("H-02", "تهشير تربة", Sections, true),
        ];
        var padded = elements.Concat(Enumerable.Range(1, 32).Select(i => ($"X-{i:00}", $"قطعة إضافية {i}", Tables, false)));
        string[] Of(Func<string, bool> pick) => sheets.Select(s => s.Number).Where(pick).ToArray();
        return new ProjectState
        {
            ProjectKey = "p", IsFromTemplate = true, ViewRole = ViewRole.Plan, ViewName = "مسقط الدور الأول", OpenSheetKey = "05",
            Sheets = sheets.Select(s => new PlanSheet(s.Number, s.Number, s.Name, s.Stage, s.Status, "")).ToList(),
            Elements = ElementRules.Sort(padded.Select(e => new Element(e.Item1, e.Item1, e.Item2, e.Item3, "نوع", e.Item4))),
            Levels = [new("zero", "الصفر المعماري", 0), new("yard", "منسوب الحوش", 0.15), new("ground", "الدور الأرضي", 0.45), new("first", "الدور الأول", 4.45), new("annex", "الملحق العلوي", 8.45), new("roof", "السطح العلوي", 12.45)],
            Fields = [new("owner", "عميل_اسم العميل", ""), new("name", "مشروع_اسم المشروع", "فيلا سكنية"), new("no", "مشروع_رقم المشروع", "2026-001"), new("plot", "أرض_رقم_القطعة", ""), new("district", "أرض_الحي", "النسيم"), new("area", "أرض_المساحة", "600"), new("office", "هوية_اسم_المكتب", "عمارة")],
            ViewTemplates = [new("v1", "مسقط أفقي - تقديم"), new("v2", "مسقط أفقي - أمانة", true), new("v3", "مسقط أفقي - تنفيذي")],
            Packages = [new("01 - مخططات الأمانة", Of(n => n.StartsWith("A-", StringComparison.Ordinal))), new("02 - تسليم العميل", Of(n => char.IsDigit(n[0]) && n != "00")), new("03 - المخططات التنفيذية", Of(n => n.StartsWith("WD-", StringComparison.Ordinal)))],
        };
    }

    private static IReadOnlyList<Suggestion> Read(string? text) => CommandLine.Read(text, Project());
    private static Suggestion First(string text) => Read(text).FirstOrDefault() ?? throw new Xunit.Sdk.XunitException("No suggestion: " + text);

    [Theory]
    [InlineData("04", "04")]
    [InlineData("4", "04")]
    [InlineData("٠٤", "04")]
    [InlineData("افتح 04", "04")]
    [InlineData("افتح لوحة رقم 4", "04")]
    [InlineData("روح للوحة 12", "12")]
    [InlineData("A-101", "A-101")]
    [InlineData("a101", "A-101")]
    [InlineData("A ١٠١", "A-101")]
    [InlineData("وريني wd 201", "WD-201")]
    [InlineData("wd-201", "WD-201")]
    [InlineData("افتحلي الواجهة الجنوبية للعميل", "10")]
    [InlineData("لو سمحت افتح الواجهه الشماليه الرئيسيه", "09")]
    [InlineData("افتح الواجهة الشمالية", "09")]
    [InlineData("ابغى اشوف الواجهة الشمالية الأمانة", "A-201")]
    [InlineData("الواجهة الشمالية التنفيذية", "WD-201")]
    [InlineData("واجهة شمالية تنفيذي", "WD-201")]
    [InlineData("افتح الواجهة الشمالية حق الأمانة", "A-201")]
    [InlineData("تفاصيل السور", "WD-403")]
    [InlineData("جدول التشطيبات", "WD-503")]
    [InlineData("جدول التشطيبت", "WD-503")]
    [InlineData("افتح الواجهة الشماليية", "09")]
    [InlineData("افتح مسقط الدور الأول", "04")]
    [InlineData("مسقط الدور الاول", "04")]
    [InlineData("افتح مسقط الدور 1", "04")]
    [InlineData("المنظو", "17")]
    [InlineData("بالقطاع الطولي", "13")]
    [InlineData("راجع 04", "04")]
    [InlineData("وين تفاصيل الدرج", "WD-401")]
    [InlineData("افتح", "04")]
    [InlineData("اف", "04")]
    [InlineData("افتح اللوحة التالية", "04")]
    [InlineData("أفتح 04 للمراجعة", "04")]
    public void Sheets_open(string text, string key)
    {
        var first = First(text);
        Assert.Equal((CommandKind.OpenSheet, key), (first.Kind, first.Key));
        Assert.False(first.ChangesModel);
    }

    [Theory]
    [InlineData("الواجهة الشمالية", "09 A-201 WD-201")]
    [InlineData("افتح الواجهة الشمالية", "09 A-201 WD-201")]
    [InlineData("افتح مسقط الدور الأول", "04 A-102 WD-102")]
    [InlineData("04", "04")]
    [InlineData("a101", "A-101")]
    [InlineData("الواجهة الشمالية التنفيذية", "WD-201")]
    [InlineData("افتح تفاصيل الدرج", "WD-401")]
    public void Alternatives_come_only_with_real_ambiguity(string text, string keys) => Assert.Equal(keys.Split(' '), Read(text).Take(3).Select(s => s.Key));

    [Theory]
    [InlineData("ارفع الدور الأول 20 سم", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور الأول ٢٠ سم", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور الأول 20سم", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور الأول 20", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور الأول بـ 20 سم", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("الدور الأول ارفعه 20 سم", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور 1 عشرين سم", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع منسوب الدور الأول 0.2", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور الأول .2 متر", CommandKind.RaiseLevel, "first", 4.65)]
    [InlineData("ارفع الدور الأول نص متر", CommandKind.RaiseLevel, "first", 4.95)]
    [InlineData("ارفع الدور الأول متر", CommandKind.RaiseLevel, "first", 5.45)]
    [InlineData("ارفع الدور الأول متر ونص", CommandKind.RaiseLevel, "first", 5.95)]
    [InlineData("ارفع الأرضي 1 متر", CommandKind.RaiseLevel, "ground", 1.45)]
    [InlineData("نزّل الدور الأول 20 سم", CommandKind.RaiseLevel, "first", 4.25)]
    [InlineData("نزل السطح ٥ سم", CommandKind.RaiseLevel, "roof", 12.40)]
    [InlineData("زود الملحق 10 سم", CommandKind.RaiseLevel, "annex", 8.55)]
    [InlineData("ارفع الدور الأول إلى 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("ارفع الدور الأول الى ٤٫٢٠", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("ارفع الدور الأول إلى 4,20 م", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("ارفع الدور الأول إلى 420 سم", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("خل الدور الأول على 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("خلي الدور الأول 4 متر و 20 سم", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("حط الدور الأول على 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("اجعل منسوب الدور الأول 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("غيّر الدور الأول من 4.45 إلى 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("منسوب الدور الأول 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("الدور الأول 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("ارفع الدور الأول 4.60", CommandKind.SetLevelHeight, "first", 4.60)]
    [InlineData("اجعل الدور الأول منسوبه 4.20", CommandKind.SetLevelHeight, "first", 4.20)]
    [InlineData("اجعل الحوش 0.10", CommandKind.SetLevelHeight, "yard", 0.10)]
    [InlineData("اجعل الصفر المعماري إلى -0.45", CommandKind.SetLevelHeight, "zero", -0.45)]
    [InlineData("اجعل الصفر المعماري إلى 0.45-", CommandKind.SetLevelHeight, "zero", -0.45)]
    [InlineData("اجعل ارتفاع الدور الأول 3.60", CommandKind.SetLevelHeight, "annex", 8.05)]
    public void Level_edits_end_in_one_absolute_elevation(string text, CommandKind kind, string key, double metres)
    {
        var first = First(text);
        Assert.Equal((kind, key), (first.Kind, first.Key));
        Assert.Equal(metres, first.Metres!.Value, 6);
        Assert.True(first.ChangesModel);
    }

    [Fact]
    public void Level_edit_says_what_changes_and_what_stays()
    {
        var edit = Assert.Single(Read("ارفع الدور الأول إلى 4.20"));
        Assert.Equal("منسوب الدور الأول من 4.45 إلى 4.20 م", edit.Title);
        Assert.Equal("من الدور الأرضي إليه 3.75 م، ومنه إلى الملحق العلوي 4.25 م، وما فوقه لا يتحرك", edit.Detail);
        Assert.StartsWith("تنبيه: يتجاوز الملحق العلوي", First("ارفع الدور الأول إلى 9").Detail);
    }

    [Fact]
    public void A_bare_storey_sized_number_shows_both_readings() =>
        Assert.Equal([3.60, 8.05], Read("ارفع الدور الأول 3.60").Select(s => Math.Round(s.Metres!.Value, 6)));

    [Theory]
    [InlineData("ارفع العلوي 20 سم", "annex roof")]
    [InlineData("ارفع الدور 20 سم", "first ground")]
    public void Several_fitting_levels_are_offered_separately(string text, string keys) => Assert.Equal(keys.Split(' '), Read(text).Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal));

    [Theory]
    [InlineData("ارفع الدور الأول إلى 8.45")]
    [InlineData("ارفع الدور الأول إلى 4.45")]
    [InlineData("خل الدور الأول 20 سم")]
    [InlineData("ارفع 20 سم")]
    [InlineData("ارفع الدور الأول")]
    [InlineData("ارفع الدور الثالث 20 سم")]
    [InlineData("ارفع كل الأدوار 20 سم")]
    [InlineData("ارفع الدور الأول والملحق 20 سم")]
    [InlineData("غير الدور الأول من 5.00 إلى 4.20")]
    [InlineData("لا ترفع الدور الأول 20 سم")]
    [InlineData("احذف الدور الأول")]
    [InlineData("ارفع الدور الأول 99999999999999999999999 م")]
    [InlineData("04 غير مكتملة")]
    [InlineData("04 مو مكتملة")]
    [InlineData("04 مكتملة و05 للمراجعة")]
    [InlineData("مكتملة")]
    [InlineData("كل المساقط مكتملة إلا البدروم")]
    [InlineData("04 و99 مكتملة")]
    [InlineData("مسقط مكتملة")]
    [InlineData("افتح اللوحات المكتملة")]
    [InlineData("أضف الدور الأول بارتفاع 3.60")]
    [InlineData("أضف الدور الثاني")]
    [InlineData("أضف دور 3.60")]
    [InlineData("صباح الخير")]
    [InlineData("كم مساحة الأرض")]
    public void Unclear_or_impossible_changes_are_not_offered(string text) => Assert.DoesNotContain(Read(text), s => s.ChangesModel);

    [Fact]
    public void Impossible_edit_explains_itself()
    {
        var hint = Assert.Single(Read("ارفع الدور الأول إلى 8.45"));
        Assert.Equal((CommandKind.GoTo, Station.Levels), (hint.Kind, hint.Station));
        Assert.Contains("الملحق العلوي", hint.Detail);
    }

    [Theory]
    [InlineData("04 مكتملة", "04", SheetState.Done)]
    [InlineData("خلصت 04", "04", SheetState.Done)]
    [InlineData("خل 04 مكتمله", "04", SheetState.Done)]
    [InlineData("لوحة 4 خلصت", "04", SheetState.Done)]
    [InlineData("غير حالة 04 إلى للمراجعة", "04", SheetState.InReview)]
    [InlineData("a101 تحت المراجعة", "A-101", SheetState.InReview)]
    [InlineData("01 لم تبدأ", "01", SheetState.NotStarted)]
    [InlineData("01 ما بدأت", "01", SheetState.NotStarted)]
    [InlineData("05 قيد العمل", "05", SheetState.InProgress)]
    [InlineData("04 مكت", "04", SheetState.Done)]
    [InlineData("هذه اللوحة مكتملة", "05", SheetState.Done)]
    [InlineData("الواجهة الشمالية التنفيذية مكتملة", "WD-201", SheetState.Done)]
    [InlineData("تفاصيل السور جاهزة", "WD-403", SheetState.Done)]
    [InlineData("04 و05 مكتملة", "04 05", SheetState.Done)]
    [InlineData("من 04 إلى 07 للمراجعة", "04 05 06 07", SheetState.InReview)]
    [InlineData("04-06 للمراجعة", "04 05 06", SheetState.InReview)]
    [InlineData("كل القطاعات مكتملة", "13 14 A-301 A-302 WD-301 WD-302 WD-401 WD-402 WD-403", SheetState.Done)]
    [InlineData("الواجهات كلها للمراجعة", "09 10 11 12 A-201 A-202 A-203 A-204 WD-201 WD-202 WD-203 WD-204", SheetState.InReview)]
    [InlineData("كل واجهات الأمانة مكتملة", "A-201 A-202 A-203 A-204", SheetState.Done)]
    [InlineData("كل واجهات الأمانة مكتملة ما عدا A-202", "A-201 A-203 A-204", SheetState.Done)]
    public void Status_addresses_the_named_sheets(string text, string keys, SheetState state)
    {
        var first = First(text);
        Assert.Equal((CommandKind.SetStatus, state), (first.Kind, first.SheetState));
        Assert.Equal(keys.Split(' '), first.Keys);
        Assert.Equal(first.Keys.Count == 1 ? first.Keys[0] : "", first.Key);
    }

    [Fact]
    public void All_plans_done_skips_finished_ones_and_names_special_states()
    {
        var all = Assert.Single(Read("كل المساقط مكتملة"));
        Assert.Equal("كل المساقط: مكتملة", all.Title);
        Assert.DoesNotContain("03", all.Keys);
        Assert.Contains("WD-122", all.Keys);
        Assert.Contains("08", all.Detail);
        Assert.Equal(["09", "A-201", "WD-201"], Read("الواجهة الشمالية مكتملة").Select(s => s.Key));
    }

    [Theory]
    [InlineData("ارسم W-01", "W-01")]
    [InlineData("w1", "W-01")]
    [InlineData("W-01", "W-01")]
    [InlineData("ارسم جدار خارجي", "W-01")]
    [InlineData("ارسملي جدار السور", "W-04")]
    [InlineData("حط باب حمام", "D-03")]
    [InlineData("أضف باب رئيسي", "D-01")]
    [InlineData("ارسم جدار داخلي 10 سم", "W-03")]
    [InlineData("بورسلان", "F-01")]
    [InlineData("ارسم جدار زجاجى", "W-10")]
    [InlineData("حط جدار خارجي في الدور الأول", "W-01")]
    [InlineData("مغسله", "S-01")]
    [InlineData("اعرض w1", "W-01")]
    public void Elements_draw(string text, string key) => Assert.Equal((CommandKind.Draw, key), (First(text).Kind, First(text).Key));

    [Theory]
    [InlineData("صدّر الأمانة", "Export")]
    [InlineData("صدر مخططات الأمانة", "Export")]
    [InlineData("تصدير الأمانة", "Export")]
    [InlineData("اطبع الأمانة", "Export")]
    [InlineData("مخططات الأمانة", "Export")]
    [InlineData("أصدر الأمانة pdf", "Export")]
    [InlineData("أصدر مخططات الأمانة", "Issue")]
    [InlineData("أَصدِر الأمانة", "Issue")]
    [InlineData("إصدار الأمانة", "Issue")]
    [InlineData("صدر الأمانة رسميا", "Issue")]
    [InlineData("اصدر الأمانة", "Export Issue")]
    [InlineData("أصدّر الأمانة", "Export Issue")]
    [InlineData("سلم الأمانة", "Export Issue")]
    public void Export_and_issue_are_told_apart(string text, string kinds)
    {
        var read = Read(text);
        Assert.Equal(kinds.Split(' '), read.Select(s => s.Kind.ToString()));
        Assert.All(read, s => Assert.Equal("01 - مخططات الأمانة", s.Key));
    }

    [Fact]
    public void Export_without_a_set_offers_every_set()
    {
        Assert.Equal(3, Read("صدّر").Count(s => s.Kind == CommandKind.Export));
        Assert.Equal(3, Read("صدر اللوحات").Count(s => s.Kind == CommandKind.Export));
        Assert.Equal("03 - المخططات التنفيذية", Assert.Single(Read("صدر التنفيذي")).Key);
        Assert.Equal("02 - تسليم العميل", Assert.Single(Read("صدر للعميل")).Key);
        var state = Project();
        state.Packages = [new("03 - المخططات التنفيذية", [])];
        Assert.Equal(CommandKind.GoTo, Assert.Single(CommandLine.Read("صدر التنفيذي", state)).Kind);
    }

    [Theory]
    [InlineData("أضف الدور الثاني على 16.45", "الدور الثاني", 16.45)]
    [InlineData("أضف منسوب الخزان 15.20", "الخزان", 15.20)]
    [InlineData("ضيف دور ثاني بارتفاع 3.60", "الدور الثاني", 16.05)]
    [InlineData("أضف دور جديد اسمه الميزانين فوق الدور الأرضي ب 2.80", "الميزانين", 3.25)]
    [InlineData("أضف الدور الثاني 3.60", "الدور الثاني", 16.05)]
    [InlineData("أضف منسوب القبو على -3.00", "القبو", -3.00)]
    [InlineData("سوي ملحق خارجي على ٠٫٣٠", "ملحق خارجي", 0.30)]
    public void New_levels_take_a_name_and_an_elevation(string text, string name, double metres)
    {
        var first = First(text);
        Assert.Equal((CommandKind.AddLevel, name), (first.Kind, first.Text));
        Assert.Equal(metres, first.Metres!.Value, 6);
    }

    [Theory]
    [InlineData("روح للدور الأول", CommandKind.OpenPlan, "first")]
    [InlineData("الدور الأول", CommandKind.OpenPlan, "first")]
    [InlineData("افتح مسقط الحوش", CommandKind.OpenPlan, "yard")]
    [InlineData("طبق قالب التقديم", CommandKind.ApplyViewTemplate, "v1")]
    [InlineData("قالب تنفيذي", CommandKind.ApplyViewTemplate, "v3")]
    [InlineData("المناسيب", CommandKind.GoTo, "")]
    [InlineData("افتح الهوية", CommandKind.GoTo, "")]
    [InlineData("روح للإخراج", CommandKind.GoTo, "")]
    [InlineData("افحص المشروع", CommandKind.Audit, "")]
    [InlineData("المطابقة", CommandKind.Audit, "")]
    [InlineData("دقق", CommandKind.Audit, "")]
    public void Places_and_checks(string text, CommandKind kind, string key) => Assert.Equal((kind, key), (First(text).Kind, First(text).Key));

    [Theory]
    [InlineData("اسم العميل محمد بن علي", "owner", "محمد بن علي")]
    [InlineData("غيّر اسم المشروع إلى فيلا الندى 2", "name", "فيلا الندى 2")]
    [InlineData("رقم القطعة: ١٢٣/أ", "plot", "١٢٣/أ")]
    [InlineData("اكتب المساحة 750", "area", "750")]
    [InlineData("الحي: الأول", "district", "الأول")]
    [InlineData("رقم المشروع 2027-014", "no", "2027-014")]
    public void Fields_keep_the_value_as_typed(string text, string key, string value)
    {
        var first = First(text);
        Assert.Equal((CommandKind.SetField, key, value), (first.Kind, first.Key, first.Text));
    }

    [Fact]
    public void Field_without_a_value_opens_its_place()
    {
        var place = First("اسم العميل");
        Assert.Equal((CommandKind.GoTo, Station.Client, "owner"), (place.Kind, place.Station, place.Key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\n")]
    [InlineData("\u200F\u200E")]
    [InlineData("؟!،؛«»")]
    [InlineData("\uD83D")]
    [InlineData("\uFFFF\uFDD0\0")]
    [InlineData("asdkjh qwe zxc")]
    [InlineData("شسيبلا تنمك")]
    [InlineData("0000000000000000000000000000")]
    [InlineData("-")]
    [InlineData("ـــ")]
    public void Garbage_gives_nothing_to_change(string? text) => Assert.DoesNotContain(Read(text), s => s.ChangesModel);

    [Fact]
    public void Nothing_ever_throws()
    {
        var random = new Random(7);
        var pieces = "ارفع نزل الدور الأول إلى 4.20 سم م متر ونص و - — 04 A- wd ١٢ كل المساقط مكتملة إلا غير لا ما قيد اسم العميل : = أضف منسوب فوق ارتفاع من صدّر أصدر الأمانة قالب ال لل ب \uD800 \u0651 , . ٫ \u200F".Split(' ');
        ProjectState[] states = [Project(), new(), new() { Sheets = [new("", "", "", null, null, null)], Levels = [new("", "", 0), new("", "", 0)], Fields = [new("", "أرض_", null)], Elements = [new("", "", null, null, "", false)], Packages = [new("", ["x"]), new("\uD800", [])], ViewTemplates = [new("", "")] }];
        for (var i = 0; i < 6000; i++)
        {
            var text = string.Join(random.Next(3) == 0 ? "" : " ", Enumerable.Range(0, random.Next(1, 9)).Select(_ => pieces[random.Next(pieces.Length)]));
            foreach (var state in states)
                foreach (var s in CommandLine.Read(text, state))
                {
                    Assert.False(string.IsNullOrWhiteSpace(s.Title));
                    if (s.Kind is CommandKind.SetLevelHeight or CommandKind.RaiseLevel) Assert.Null(LevelRules.Problem(state.Levels.Select(l => l.Key == s.Key ? new LevelInfo(l.Key, l.Name, s.Metres!.Value) : l).ToList()));
                }
        }
        Assert.Empty(CommandLine.Read(new string('ا', 100000), states[0]));
        Assert.Empty(CommandLine.Read("04", states[0], 0));
        Assert.Empty(CommandLine.Read("04", null!));
    }

    [Fact]
    public void Every_prefix_of_a_sentence_is_safe_to_read()
    {
        foreach (var text in new[] { "ارفع الدور الأول إلى 4.20 م", "افتح الواجهة الشمالية التنفيذية", "كل المساقط مكتملة إلا 04" })
            for (var i = 1; i <= text.Length; i++) Assert.True(Read(text.Substring(0, i)).Count <= 6);
    }

    [Fact]
    public void Examples_are_real_and_understood()
    {
        var state = Project();
        var examples = CommandLine.Examples(state);
        Assert.Equal(["افتح مسقط الدور الأول", "04 للمراجعة", "ارفع الدور الأول 20 سم", "ارسم باب رئيسي خشب", "صدّر مخططات الأمانة"], examples);
        Assert.Equal([CommandKind.OpenSheet, CommandKind.SetStatus, CommandKind.RaiseLevel, CommandKind.Draw, CommandKind.Export], examples.Select(e => CommandLine.Read(e, state)[0].Kind));
        Assert.Equal(4, CommandLine.Examples(new ProjectState()).Count);
    }

    [Fact]
    public void Reading_is_fast_enough_for_every_keystroke()
    {
        var state = Project();
        string[] texts = ["ارفع الدور الأول إلى 4.20 م", "الواجهة الشمالية التنفيذية", "كل المساقط مكتملة", "جدول التشطيبت", "ا"];
        foreach (var text in texts) for (var i = 0; i < 50; i++) CommandLine.Read(text, state);
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 200; i++) CommandLine.Read(texts[i % texts.Length], state);
        Assert.True(watch.Elapsed.TotalMilliseconds / 200 < 5, $"{watch.Elapsed.TotalMilliseconds / 200:0.00} ms");
    }
}

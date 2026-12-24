using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

/// <summary>Order is the order in which a new file is set up.</summary>
public enum SoulArea { Basis, Levels, Views, Sheets, Drawing, Families, Health }

/// <summary>Good: nothing to do. Look: the user decides. Weak: costs time later. Missing: gives wrong or no drawings.</summary>
public enum Verdict { Good, Look, Weak, Missing }

/// <summary>Corrections that add or set; none of them deletes.</summary>
public enum SoulFix { None, Metric, Place, LevelPlans }

/// <summary>Settings of any Revit file, whether or not it came from the Arabic template. Lists hold names ready to be read.</summary>
public sealed class SoulFacts
{
    public bool IsTemplateFile { get; set; }
    public bool HasModel { get; set; }

    public bool IsMetric { get; set; } = true;
    public string LengthUnit { get; set; } = "";
    public string Place { get; set; } = "";
    public bool PlaceIsInside { get; set; } = true;
    public double NorthDegrees { get; set; }
    public IReadOnlyList<string> Phases { get; set; } = [];
    public string StartingView { get; set; } = "";

    /// <summary>Printed project values that are empty or still as Revit wrote them.</summary>
    public IReadOnlyList<string> EmptyInfo { get; set; } = [];

    public IReadOnlyList<LevelInfo> Levels { get; set; } = [];
    public IReadOnlyList<string> LevelsWithoutPlan { get; set; } = [];

    public IReadOnlyList<string> ViewTemplates { get; set; } = [];
    public IReadOnlyList<string> UnusedViewTemplates { get; set; } = [];

    /// <summary>Views on sheets that no template controls.</summary>
    public IReadOnlyList<Place> LooseViews { get; set; } = [];
    public int ViewsOffSheets { get; set; }
    public string ViewBrowser { get; set; } = "";

    public int SheetCount { get; set; }
    public IReadOnlyList<Place> SheetsWithoutFrame { get; set; } = [];
    public IReadOnlyList<Place> EmptySheets { get; set; } = [];
    public IReadOnlyList<string> Frames { get; set; } = [];
    public string SheetBrowser { get; set; } = "";
    public IReadOnlyList<string> PrintSets { get; set; } = [];
    public int Revisions { get; set; }

    public IReadOnlyList<string> TextStyles { get; set; } = [];

    /// <summary>"font: styles" for fonts this computer does not have; Revit replaces them silently.</summary>
    public IReadOnlyList<string> LostFonts { get; set; } = [];
    public int DimensionStyles { get; set; }
    public int LineStyles { get; set; }
    public int ImportedLineStyles { get; set; }
    public int Filters { get; set; }
    public string KeynoteFile { get; set; } = "";

    public int Families { get; set; }
    public int UnusedFamilies { get; set; }
    public IReadOnlyList<Place> InPlaceFamilies { get; set; } = [];
    public IReadOnlyList<string> Materials { get; set; } = [];

    public IReadOnlyList<string> Warnings { get; set; } = [];
    public IReadOnlyList<string> WarningKeys { get; set; } = [];
    public IReadOnlyList<string> LostLinks { get; set; } = [];
    public IReadOnlyList<Place> ImportedCad { get; set; } = [];
    public IReadOnlyList<Place> LooseRooms { get; set; } = [];
    public double Megabytes { get; set; }
}

/// <summary>A named thing in the file that can be selected.</summary>
public sealed class Place
{
    public Place(string name, string key) { Name = name; Key = key; }
    public string Name { get; }
    public string Key { get; }
}

public sealed class SoulLine
{
    public SoulLine(SoulArea area, Verdict verdict, string title, string now) { Area = area; Verdict = verdict; Title = title; Now = now; }
    public SoulArea Area { get; }
    public Verdict Verdict { get; }
    public string Title { get; }

    /// <summary>The setting as the file has it.</summary>
    public string Now { get; }

    /// <summary>What goes wrong and what to do; empty when nothing does.</summary>
    public string Advice { get; set; } = "";
    public SoulFix Fix { get; set; }

    /// <summary>Revit's own command that opens this setting (a PostableCommand name); empty when there is none.</summary>
    public string Dialog { get; set; } = "";
    public IReadOnlyList<string> Keys { get; set; } = [];
    public bool NeedsWork => Verdict is Verdict.Weak or Verdict.Missing;
}

/// <summary>The checklist behind "روح التمبلت": every setting an architect relies on, what it is now and whether it will hurt later.</summary>
public static class SoulRules
{
    public static string AreaTitle(SoulArea area) => area switch
    {
        SoulArea.Basis => "الأساس", SoulArea.Levels => "المناسيب", SoulArea.Views => "المناظر", SoulArea.Sheets => "اللوحات",
        SoulArea.Drawing => "الرسم والخطوط", SoulArea.Families => "العائلات والخامات", _ => "سلامة الملف",
    };

    public static IReadOnlyList<SoulLine> Run(SoulFacts f)
    {
        var lines = new List<SoulLine>();
        SoulLine Add(SoulArea area, Verdict verdict, string title, string now, string advice = "", string dialog = "", SoulFix fix = SoulFix.None, IEnumerable<string>? keys = null)
        {
            var line = new SoulLine(area, verdict, title, now) { Advice = advice, Dialog = dialog, Fix = fix, Keys = keys?.ToList() ?? [] };
            lines.Add(line);
            return line;
        }
        // Client models are worked in; a template is empty on purpose.
        void Listed(SoulArea area, Verdict bad, string title, IReadOnlyList<Place> places, string good, string advice, string dialog = "") =>
            Add(area, places.Count == 0 ? Verdict.Good : bad, title, places.Count == 0 ? good : Names(places.Select(p => p.Name)), places.Count == 0 ? "" : advice, dialog, SoulFix.None, places.Select(p => p.Key));

        Add(SoulArea.Basis, f.IsMetric ? Verdict.Good : Verdict.Missing, "الوحدات", f.LengthUnit, f.IsMetric ? "" : "الملف بالقدم والبوصة. يتغير العرض إلى المتر ولا يتغير حجم أي عنصر.", "ProjectUnits", f.IsMetric ? SoulFix.None : SoulFix.Metric);
        Add(SoulArea.Basis, f.PlaceIsInside ? Verdict.Good : Verdict.Missing, "موقع المشروع", f.Place, f.PlaceIsInside ? "" : "الموقع خارج المملكة، فالشمس والظلال غير صحيحة. اختر مدينتك.", "Location", SoulFix.Place);
        Add(SoulArea.Basis, Math.Abs(f.NorthDegrees) < 0.01 && f.HasModel ? Verdict.Look : Verdict.Good, "الشمال الحقيقي", $"{f.NorthDegrees:0.##}°",
            Math.Abs(f.NorthDegrees) < 0.01 && f.HasModel ? "الشمال الحقيقي منطبق على شمال الرسم. طابقه مع الرفع المساحي." : "", "RotateTrueNorth");
        Add(SoulArea.Basis, Verdict.Good, "المراحل الزمنية", Names(f.Phases), "", "Phases");
        Add(SoulArea.Basis, f.StartingView.Length > 0 ? Verdict.Good : Verdict.Weak, "منظر البداية", f.StartingView.Length > 0 ? f.StartingView : "آخر منظر محفوظ", f.StartingView.Length > 0 ? "" : "اختر منظرًا خفيفًا، فيفتح الملف أسرع وعلى الشاشة نفسها كل مرة.", "StartingView");
        if (!f.IsTemplateFile) Add(SoulArea.Basis, f.EmptyInfo.Count == 0 ? Verdict.Good : Verdict.Weak, "بيانات المشروع", f.EmptyInfo.Count == 0 ? "مكتملة" : "ناقص: " + Names(f.EmptyInfo), f.EmptyInfo.Count == 0 ? "" : "تُطبع على كل لوحة، واكتبها مرة واحدة هنا.", "ProjectInformation");

        var levels = f.Levels.Count == 0 ? null : LevelRules.Problem(f.Levels);
        Add(SoulArea.Levels, f.Levels.Count < 2 ? Verdict.Missing : levels != null ? Verdict.Weak : Verdict.Good, "المناسيب", f.Levels.Count == 0 ? "لا يوجد" : Names(f.Levels.OrderBy(l => l.Metres).Select(l => $"{l.Name} {LevelRules.WriteMetres(l.Metres)}")),
            f.Levels.Count < 2 ? "يحتاج المبنى منسوبين على الأقل قبل رسم الجدران." : levels ?? "");
        Add(SoulArea.Levels, f.LevelsWithoutPlan.Count == 0 ? Verdict.Good : Verdict.Weak, "مسقط لكل منسوب", f.LevelsWithoutPlan.Count == 0 ? "كلها لها مساقط" : "بلا مسقط: " + Names(f.LevelsWithoutPlan), f.LevelsWithoutPlan.Count == 0 ? "" : "تُنشأ المساقط على مثال أقرب منسوب.", "", f.LevelsWithoutPlan.Count == 0 ? SoulFix.None : SoulFix.LevelPlans);

        Add(SoulArea.Views, f.ViewTemplates.Count == 0 ? Verdict.Missing : Verdict.Good, "قوالب العرض", f.ViewTemplates.Count == 0 ? "لا يوجد" : $"{f.ViewTemplates.Count}: {Names(f.ViewTemplates)}", f.ViewTemplates.Count == 0 ? "بلا قوالب يُضبط كل منظر يدويًا، وتختلف اللوحات عن بعضها." : "", "ManageViewTemplates");
        if (f.UnusedViewTemplates.Count > 0) Add(SoulArea.Views, Verdict.Look, "قوالب عرض غير مستخدمة", $"{f.UnusedViewTemplates.Count}: {Names(f.UnusedViewTemplates)}", "احذف ما لا تعرفه منها، وأبقِ ما ستستخدمه.", "ManageViewTemplates");
        Listed(SoulArea.Views, Verdict.Weak, "مناظر على اللوحات بلا قالب", f.LooseViews, "كل منظر على لوحة له قالب", "خطوطها وألوانها يدوية، وأي تعديل عام لن يصل إليها.");
        Add(SoulArea.Views, f.ViewsOffSheets > 40 ? Verdict.Look : Verdict.Good, "مناظر خارج اللوحات", f.ViewsOffSheets.ToString(), f.ViewsOffSheets > 40 ? "كثرتها تُبطئ الملف وتُصعّب البحث." : "");
        Add(SoulArea.Views, Verdict.Good, "ترتيب المتصفح للمناظر", f.ViewBrowser, "", "BrowserOrganization");

        Add(SoulArea.Sheets, f.SheetCount == 0 ? Verdict.Missing : Verdict.Good, "اللوحات", f.SheetCount == 0 ? "لا يوجد" : f.SheetCount.ToString(), f.SheetCount == 0 ? "لا يوجد ما يُسلَّم. ابدأ مشروعك من التمبلت العربي لتأتي لوحاته جاهزة، أو أنشئ أول لوحة." : "", "NewSheet");
        Add(SoulArea.Sheets, f.Frames.Count == 0 ? Verdict.Missing : Verdict.Good, "إطارات اللوحات", f.Frames.Count == 0 ? "لا يوجد" : Names(f.Frames), f.Frames.Count == 0 ? "اللوحة بلا إطار لا تحمل اسم المشروع ولا رقمها." : "");
        if (f.SheetCount > 0)
        {
            Listed(SoulArea.Sheets, Verdict.Missing, "لوحات بلا إطار", f.SheetsWithoutFrame, "كلها لها إطار", "لن يظهر عليها اسم المشروع ولا رقم اللوحة.");
            Listed(SoulArea.Sheets, Verdict.Weak, "لوحات فارغة", f.EmptySheets, "لا يوجد", "ستُطبع بلا محتوى إن دخلت في التسليم.");
            Add(SoulArea.Sheets, f.PrintSets.Count == 0 ? Verdict.Weak : Verdict.Good, "مجموعات الطباعة", f.PrintSets.Count == 0 ? "لا يوجد" : Names(f.PrintSets), f.PrintSets.Count == 0 ? "تُختار اللوحات يدويًا عند كل تسليم، فقد تُنسى لوحة." : "", "Print");
        }
        Add(SoulArea.Sheets, Verdict.Good, "ترتيب المتصفح للوحات", f.SheetBrowser, "", "BrowserOrganization");
        Add(SoulArea.Sheets, Verdict.Good, "المراجعات", f.Revisions.ToString(), "", "SheetIssuesOrRevisions");

        Add(SoulArea.Drawing, f.LostFonts.Count == 0 ? Verdict.Good : Verdict.Missing, "الخطوط الطباعية", f.LostFonts.Count == 0 ? "كلها مثبتة على هذا الجهاز" : Names(f.LostFonts), f.LostFonts.Count == 0 ? "" : "غير مثبتة هنا، فيستبدلها Revit دون تنبيه وتتغير أماكن النصوص. ثبّت الخط أو غيّر النمط.");
        Add(SoulArea.Drawing, f.TextStyles.Count > 25 ? Verdict.Weak : Verdict.Good, "أنماط النص", $"{f.TextStyles.Count}: {Names(f.TextStyles)}", f.TextStyles.Count > 25 ? "كثرتها تعني نصوصًا بأحجام متقاربة على اللوحة نفسها. يكفي المشروع عادة خمسة أو ستة." : "");
        Add(SoulArea.Drawing, f.DimensionStyles > 25 ? Verdict.Look : Verdict.Good, "أنماط الأبعاد", f.DimensionStyles.ToString(), f.DimensionStyles > 25 ? "راجعها، فالكثير منها متشابه في الغالب." : "");
        Add(SoulArea.Drawing, f.ImportedLineStyles > 0 ? Verdict.Weak : Verdict.Good, "أنماط الخطوط", f.LineStyles.ToString(), f.ImportedLineStyles > 0 ? $"دخل مع ملفات CAD {f.ImportedLineStyles} نمط تقطيع، تزحم القائمة عند كل رسم." : "", "LineStyles");
        Add(SoulArea.Drawing, Verdict.Good, "سماكات الخطوط", "سماكة كل قلم عند كل مقياس", "", "LineWeights");
        Add(SoulArea.Drawing, Verdict.Good, "أنماط العناصر", "قلم ولون كل فئة في القطع والإسقاط", "", "ObjectStyles");
        Add(SoulArea.Drawing, Verdict.Good, "أنماط التهشير", "الأرضيات والقطاعات والواجهات", "", "FillPatterns");
        Add(SoulArea.Drawing, Verdict.Good, "الفلاتر", f.Filters.ToString(), "", "Filters");
        Add(SoulArea.Drawing, f.KeynoteFile.Length > 0 ? Verdict.Good : Verdict.Look, "ملف الملاحظات المرمّزة", f.KeynoteFile.Length > 0 ? f.KeynoteFile : "غير مربوط", f.KeynoteFile.Length > 0 ? "" : "بربطه تُكتب ملاحظة المادة مرة واحدة وتتكرر برمزها.", "KeynotingSettings");

        Add(SoulArea.Families, f.Families > 40 && f.UnusedFamilies * 2 > f.Families ? Verdict.Weak : Verdict.Good, "العائلات", $"{f.Families}، منها {f.UnusedFamilies} غير مستخدمة",
            f.Families > 40 && f.UnusedFamilies * 2 > f.Families ? "أكثر من نصفها غير مستخدم ويثقل الملف. راجع القائمة قبل الحذف، فبعضها تعتمد عليه المقاطع والوسوم." : "", "PurgeUnused");
        Listed(SoulArea.Families, Verdict.Look, "عناصر مرسومة في مكانها", f.InPlaceFamilies, "لا يوجد", "لا تتكرر ولا تُحصر بدقة. حوّل ما يتكرر منها إلى عائلة.");
        var stray = f.Materials.Where(IsStrayMaterial).ToList();
        Add(SoulArea.Families, stray.Count > 0 ? Verdict.Weak : Verdict.Good, "الخامات", f.Materials.Count.ToString(), stray.Count > 0 ? $"{stray.Count} منها بأسماء تلقائية: {Names(stray)}" : "", "Materials");

        Add(SoulArea.Health, f.Warnings.Count == 0 ? Verdict.Good : Verdict.Weak, "تنبيهات Revit", f.Warnings.Count == 0 ? "لا يوجد" : Names(f.Warnings), f.Warnings.Count == 0 ? "" : "تكبر معها أخطاء الحصر وبطء الملف.", "ReviewWarnings", SoulFix.None, f.WarningKeys);
        Add(SoulArea.Health, f.LostLinks.Count == 0 ? Verdict.Good : Verdict.Missing, "الملفات المرتبطة", f.LostLinks.Count == 0 ? "لا مفقود" : Names(f.LostLinks), f.LostLinks.Count == 0 ? "" : "يسأل عنها Revit عند كل فتح. صحّح المسار أو احذف الربط.", "ManageLinks");
        Listed(SoulArea.Health, Verdict.Weak, "ملفات CAD مستوردة", f.ImportedCad, "لا يوجد", "الاستيراد يُدخل خطوطها وأنماطها في ملفك. اربطها بدلًا من استيرادها.");
        if (f.HasModel) Listed(SoulArea.Health, Verdict.Missing, "فراغات بلا مساحة", f.LooseRooms, "لا يوجد", "غير محاطة بجدران أو غير موضوعة، فتنقص من جداول المساحات.", "AreaAndVolumeComputations");
        Add(SoulArea.Health, f.Megabytes > (f.IsTemplateFile ? 60 : 300) ? Verdict.Look : Verdict.Good, "حجم الملف", f.Megabytes <= 0 ? "لم يُحفظ بعد" : $"{f.Megabytes:0} م.ب", f.Megabytes > (f.IsTemplateFile ? 60 : 300) ? "كبير على ما فيه. ابدأ بالعائلات والصور غير المستخدمة." : "");
        return lines;
    }

    /// <summary>Where to begin: what breaks drawings first, in setup order; one press is better than a long job.</summary>
    public static SoulLine? First(IEnumerable<SoulLine> lines) => lines.Where(l => l.NeedsWork).OrderByDescending(l => l.Verdict).ThenBy(l => l.Fix == SoulFix.None).ThenBy(l => l.Area).FirstOrDefault();

    /// <summary>Names Revit or an import gives by itself.</summary>
    public static bool IsStrayMaterial(string name) =>
        name.StartsWith("Default New Material", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Render Material", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ACAD_", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first few names; the rest as a number.</summary>
    public static string Names(IEnumerable<string> names, int most = 4)
    {
        var all = names.ToList();
        return string.Join("، ", all.Take(most)) + (all.Count > most ? $" و{all.Count - most} غيرها" : "");
    }
}

/// <summary>City centres, close enough for sun and shadow studies.</summary>
public sealed class City
{
    private City(string name, double latitude, double longitude) { Name = name; Latitude = latitude; Longitude = longitude; }
    public string Name { get; }
    public double Latitude { get; }
    public double Longitude { get; }

    public static readonly IReadOnlyList<City> All =
    [
        new("الرياض", 24.71, 46.68), new("مكة المكرمة", 21.39, 39.86), new("المدينة المنورة", 24.52, 39.57), new("جدة", 21.49, 39.19), new("الدمام", 26.42, 50.09),
        new("الأحساء", 25.36, 49.59), new("الطائف", 21.27, 40.42), new("بريدة", 26.33, 43.98), new("تبوك", 28.38, 36.57), new("حائل", 27.51, 41.72), new("أبها", 18.22, 42.51),
        new("جازان", 16.89, 42.55), new("نجران", 17.57, 44.23), new("الباحة", 20.01, 41.47), new("سكاكا", 29.97, 40.21), new("عرعر", 30.98, 41.04),
    ];

    /// <summary>A box around the Kingdom; its neighbours' border cities may pass.</summary>
    public static bool IsInside(double latitude, double longitude) => latitude is > 16 and < 33 && longitude is > 34 and < 56;
}

/// <summary>What the Arabic template can give a file that was not made from it.</summary>
public enum GiftKind { Parameters, ViewTemplates, Frames, Elements, Styles }

public sealed class Gift
{
    public Gift(GiftKind kind, IReadOnlyList<string> names) { Kind = kind; Names = names; }
    public GiftKind Kind { get; }

    /// <summary>Only what the file does not have already.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>The parameters are the thread that ties everything else; without them the companion sees nothing.</summary>
    public bool IsRequired => Kind == GiftKind.Parameters;
    public string Title => Kind switch
    {
        GiftKind.Parameters => "بارامترات اللوحات والعناصر والهوية", GiftKind.ViewTemplates => "قوالب العرض", GiftKind.Frames => "إطارات اللوحات",
        GiftKind.Elements => "مكتبة العناصر المرمّزة", _ => "أنماط النصوص والأبعاد",
    };
}

public static class GiftRules
{
    /// <summary>Names the file lacks. Revit compares names without regard to case, so this does too.</summary>
    public static IReadOnlyList<string> Missing(IEnumerable<string> offered, IEnumerable<string> present)
    {
        var have = new HashSet<string>(present, StringComparer.OrdinalIgnoreCase);
        return offered.Where(n => have.Add(n)).ToList();
    }

    public static bool IsArabic(string text) => text.Any(c => c is >= '\u0621' and <= '\u064A');

    /// <summary>For each kind of view, the stage most of the template's own sheets of that kind carry.</summary>
    public static IReadOnlyDictionary<ViewRole, string> StagesByRole(IEnumerable<(ViewRole Role, string Stage)> sheets) =>
        sheets.Where(s => s.Role != ViewRole.None && s.Stage.Trim().Length > 0).GroupBy(s => s.Role).ToDictionary(g => g.Key, g => g.GroupBy(s => s.Stage.Trim()).OrderByDescending(s => s.Count()).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key);

    /// <summary>What a sheet mostly shows; a tie is decided by the order of the work plan.</summary>
    public static ViewRole MainRole(IEnumerable<ViewRole> views) => views.Where(v => v != ViewRole.None).GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).FirstOrDefault();
}

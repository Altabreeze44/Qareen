using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

[Flags]
internal enum Intent { None = 0, Open = 1, Draw = 2, Set = 4, Raise = 8, Lower = 16, Add = 32, Export = 64, Issue = 128, Apply = 256, Audit = 512 }

/// <summary>The words the command line knows, all as <see cref="CommandWords.Normalize"/> writes them.</summary>
internal static class CommandVocabulary
{
    /// <summary>Verbs understood wherever they stand: "الدور الأول ارفعه 20 سم".</summary>
    private static readonly Dictionary<string, Intent> Verbs = [];

    /// <summary>Verbs only at the start; elsewhere they are part of a name.</summary>
    private static readonly Dictionary<string, Intent> OpeningVerbs = [];

    static CommandVocabulary()
    {
        void Clear(Intent intent, string words) { foreach (var w in words.Split(' ')) Verbs.Add(w, intent); }
        void Opening(Intent intent, string words) { foreach (var w in words.Split(' ')) OpeningVerbs.Add(w, intent); }
        Clear(Intent.Open, "افتح نفتح تفتح افتحي اعرض وريني ورني اوريني اريني روح روحي اذهب انتقل شوف اشوف ودني وديني هات جيب");
        Opening(Intent.Open, "فتح عرض اظهر ابدا وين فين");
        Opening(Intent.Open | Intent.Raise, "طلع");
        Clear(Intent.Draw, "ارسم نرسم ترسم ارسمي");
        Opening(Intent.Draw, "رسم ركب");
        Clear(Intent.Set, "اجعل نجعل خل خلي خلو عدل عدلي اضبط");
        Opening(Intent.Set, "غير غيري تغيير تعديل ثبت اكتب سجل حدد بدل");
        Clear(Intent.Set | Intent.Draw, "حط حطي ضع");
        Opening(Intent.Set | Intent.Draw | Intent.Add, "سو سوي اعمل");
        Clear(Intent.Raise, "ارفع نرفع ترفع ارفعي");
        Opening(Intent.Raise, "رفع زود زيد");
        Opening(Intent.Raise | Intent.Add, "زد");
        Clear(Intent.Lower, "نزل انزل ننزل تنزل نزلي اخفض خفض");
        Opening(Intent.Lower, "وطي قلل انقص نقص تنزيل");
        Clear(Intent.Add | Intent.Draw, "اضف ضيف ضف اضيف نضيف");
        Opening(Intent.Add | Intent.Draw, "اضافه انشي انشاء");
        Clear(Intent.Export, "صدر نصدر اطبع نطبع");
        Opening(Intent.Export, "تصدير طباعه pdf");
        // Whether these mean a formal issue is decided from the letters as typed.
        Clear(Intent.Export | Intent.Issue, "اصدر");
        Opening(Intent.Export | Intent.Issue, "اصدار سلم نسلم");
        Clear(Intent.Apply, "طبق نطبق");
        Opening(Intent.Apply, "تطبيق");
        Clear(Intent.Audit, "افحص دقق تحقق");
        Opening(Intent.Audit, "فحص تدقيق راجع تاكد");
    }

    private static HashSet<string> Set(string words) => new(words.Split(' '), StringComparer.Ordinal);

    /// <summary>Verbs the panel has no action for; something merely similar would be the wrong answer.</summary>
    public static readonly HashSet<string> Refused = Set("احذف احذفها امسح شيل ازل الغ الغي انسخ كرر حذف مسح الغاء ازاله نسخ ارسل لاتفتح لاترفع");
    public static readonly HashSet<string> Fillers = Set("لو سمحت من فضلك ممكن ابغي ابغا ابي اريد نبغي نبي بدي رجاء يا قرين القرين طيب الحين الان");
    public static readonly HashSet<string> Connectors = Set("في من علي عن الي ل ب و لي لنا ثم مع بس اللي الحين الان عند هو هي = حتي لين يصير تصير يكون تكون صار صارت خلاص رقم");

    public static readonly HashSet<string> Toward = Set("الي ل علي = يصير تصير يكون تكون حتي لين عند منسوبه بمنسوب");
    public static readonly HashSet<string> By = Set("ب بمقدار مقدار");
    public static readonly HashSet<string> Until = Set("الي حتي لين");
    public static readonly HashSet<string> Negations = Set("لا مو مب مش ليس ليست ما بدون لم غير");
    public static readonly HashSet<string> Everything = Set("كل جميع كافه كلها الكل كلهم جميعها");
    public static readonly HashSet<string> Exceptions = Set("الا عدا ماعدا باستثناء");
    public static readonly HashSet<string> ThisOne = Set("هذه هذي هاذي الحاليه المفتوحه");
    public static readonly HashSet<string> NextOne = Set("التاليه التالي الجايه");

    // Words that describe the thing rather than name it: they help when they match and do no harm when they do not.
    public static readonly HashSet<string> SheetWords = Set("لوحه مخطط حاله ملف sheet");
    public static readonly HashSet<string> PackageWords = Set("لوحه مخطط حزمه مجموعه ملف ملفات تسليم pdf كل جميع كامل كامله رسمي رسميا");
    public static readonly HashSet<string> LevelWords = Set("منسوب منسوبه ارتفاع ارتفاعه level");
    public static readonly HashSet<string> PlanWords = Set("مسقط منسوب منظر level");
    public static readonly HashSet<string> TemplateWords = Set("قالب منظر");
    public static readonly HashSet<string> DrawWords = Set("عنصر نوع عائله");
    public static readonly HashSet<string> StationWords = Set("محطه صفحه قسم شاشه");

    public static readonly HashSet<string> Project = Set("مشروع ملف كل كامل");
    public static readonly HashSet<string> TemplateWord = Set("قالب");
    public static readonly HashSet<string> SheetWord = Set("لوحه");
    public static readonly HashSet<string> PlanWord = Set("مسقط");
    public static readonly HashSet<string> StoreyWord = Set("دور");
    public static readonly HashSet<string> LevelWord = Set("منسوب");

    /// <summary>Too common to point at one thing by themselves.</summary>
    public static readonly HashSet<string> Generic = Set("مسقط دور واجهه قطاع لوحه جدول تفصيل جدار باب نافذه مخطط منسوب عام");

    public static readonly HashSet<string> StoreyWords = Set("دور ملحق قبو ميزانين");
    public static readonly HashSet<string> NewLevelWords = Set("منسوب دور ملحق سطح قبو ميزانين خزان level");
    public static readonly HashSet<string> HeightWords = Set("ارتفاع ارتفاعه");
    public static readonly HashSet<string> Above = Set("فوق اعلي بعد");
    public static readonly HashSet<string> Below = Set("تحت اسفل");
    public static readonly HashSet<string> Called = Set("اسمه اسمها باسم");

    public static readonly HashSet<string> Done = Set("مكتمله مكتمل مكتملين مكتملات اكتملت اكتمل كملت خلصت خلص خلصنا جاهزه جاهز منتهيه انتهت انتهيت انهيت تمت تم تكتمل يكتمل تخلص");
    public static readonly HashSet<string> Started = Set("بدات بديت بدينا بدانا شغال شغالين");
    public static readonly HashSet<string> NotBegun = Set("تبدا يبدا بدات بدت بدا نبدا ابدا بديت بدينا");
    public static readonly HashSet<string> NotBegunYet = Set("لسه مابدت مابدات");
    public static readonly HashSet<string> Under = Set("قيد تحت جاري في الي");
    public static readonly HashSet<string> Work = Set("عمل تنفيذ شغل انجاز");
    public static readonly HashSet<string> Review = Set("مراجعه");

    public static readonly string[] Ordinals = ["الأول", "الثاني", "الثالث", "الرابع", "الخامس", "السادس", "السابع", "الثامن", "التاسع", "العاشر"];
    public static readonly string[] OrdinalWords = Ordinals.Select(o => CommandWords.Bare(CommandWords.Normalize(o))).ToArray();

    /// <summary>Metres in one unit.</summary>
    public static readonly Dictionary<string, double> Units = new[]
    {
        ("م", 1), ("متر", 1), ("مترا", 1), ("امتار", 1), ("m", 1), ("سم", 0.01), ("سنتي", 0.01), ("سنتيمتر", 0.01), ("سنتمتر", 0.01), ("cm", 0.01), ("مم", 0.001), ("ملم", 0.001), ("مليمتر", 0.001), ("mm", 0.001),
    }.ToDictionary(u => u.Item1, u => u.Item2, StringComparer.Ordinal);

    /// <summary>Numbers written as words, read only in front of a unit: "نص متر", "عشرين سم".</summary>
    public static readonly Dictionary<string, double> SpokenNumbers = new[]
    {
        ("نص", 0.5), ("نصف", 0.5), ("ربع", 0.25), ("ثلاثه", 3), ("ثلاث", 3), ("اربعه", 4), ("اربع", 4), ("خمسه", 5), ("خمس", 5), ("عشره", 10), ("عشر", 10),
        ("عشرين", 20), ("ثلاثين", 30), ("اربعين", 40), ("خمسين", 50), ("ستين", 60), ("سبعين", 70), ("ثمانين", 80), ("تسعين", 90),
    }.ToDictionary(n => n.Item1, n => n.Item2, StringComparer.Ordinal);

    public static readonly (Station Station, string Title, string[] Names)[] Stations =
    [
        (Station.Client, "بيانات العميل والمشروع", ["العميل", "بيانات العميل", "بيانات المشروع", "البيانات"]),
        (Station.Sheets, "اللوحات", ["اللوحات", "الخطة", "خطة العمل"]),
        (Station.Levels, "المناسيب", ["المناسيب", "الأدوار", "الارتفاعات", "المستويات"]),
        (Station.Elements, "العائلات", ["العائلات", "العناصر", "المكتبة"]),
        (Station.Output, "الإخراج", ["الإخراج", "التصدير", "التسليم", "القوالب", "الطباعة"]),
        (Station.Identity, "الهوية", ["الهوية", "هوية المكتب", "الشعار", "الألوان"]),
        (Station.Soul, "روح التمبلت", ["روح التمبلت", "الإعدادات", "إعدادات التمبلت", "إعدادات الملف"]),
        (Station.Audit, "المطابقة", ["المطابقة", "الفحص", "الملاحظات", "الأخطاء"]),
    ];

    /// <summary>The station names as comparable words, plurals kept: "اللوحات" is a station, "اللوحة" is not.</summary>
    public static readonly (Station Station, string[] Words)[] StationNames =
        Stations.SelectMany(s => s.Names, (s, name) => (s.Station, CommandWords.Normalize(name).Split(' ').Select(CommandWords.Bare).ToArray())).ToArray();

    public static Intent VerbOf(Token token, bool isFirst)
    {
        if (token.Kind != TokenKind.Word) return Intent.None;
        if (Find(token.Norm, isFirst) is var plain and not Intent.None) return plain;
        foreach (var suffix in new[] { "لي", "لنا", "ها", "ه" })
            if (token.Norm.Length > suffix.Length + 1 && token.Norm.EndsWith(suffix, StringComparison.Ordinal) && Find(token.Norm.Substring(0, token.Norm.Length - suffix.Length), isFirst) is var stem and not Intent.None) return stem;
        // A typing mistake is forgiven only in the opening word, where a verb is expected.
        if (isFirst && token.Norm.Length >= 5 && !token.IsLatin)
            foreach (var verb in Verbs) if (verb.Key.Length >= 4 && verb.Key[0] == token.Norm[0] && CommandWords.Distance(token.Norm, verb.Key, 1) == 1) return verb.Value;
        return Intent.None;
    }

    private static Intent Find(string word, bool isFirst) => Verbs.TryGetValue(word, out var intent) || isFirst && OpeningVerbs.TryGetValue(word, out intent) ? intent : Intent.None;

    /// <summary>The verb a half-typed opening word is becoming.</summary>
    public static Intent Begun(string word) => word.Length < 2 ? Intent.None
        : new[] { "افتح", "ارسم", "ارفع", "صدر", "اصدر", "نزل", "اضف", "افحص", "طبق", "وريني", "اعرض" }.Where(v => v.StartsWith(word, StringComparison.Ordinal)).Select(v => Verbs[v]).FirstOrDefault();
}

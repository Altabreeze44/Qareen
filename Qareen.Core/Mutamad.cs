using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Qareen.Core;

/// <summary>
/// Naming and residential rules of the "معتمد" design matching engine (Saudi Council of Engineers, guide 1.0, July 2026).
/// Page numbers in the comments refer to that guide.
/// </summary>
public enum PartKind { Room, Door, Window, Fixture, Floor, Wall, Stair, Ramp, Railing, Boundary }

/// <summary>One element the engine reads. Measures are in metres; null means Revit does not say.</summary>
public sealed class Part
{
    public Part(string key, PartKind kind, string name) { Key = key; Kind = kind; Name = name; }
    public string Key { get; }
    public PartKind Kind { get; }

    /// <summary>Room name, or the template's "use" of the type, or the type name.</summary>
    public string Name { get; }

    /// <summary>What the template calls the type (D-02), and an identity for types it does not know. For an outline: the code its area scheme implies.</summary>
    public string TypeCode { get; set; } = "";
    public string TypeKey { get; set; } = "";
    public string Id { get; set; } = "";
    public string RelatedTo { get; set; } = "";

    /// <summary>Reading order: level first, then position.</summary>
    public double Order { get; set; }
    public string Level { get; set; } = "";
    public IReadOnlyList<string> Rooms { get; set; } = [];

    /// <summary>The stair a railing stands on.</summary>
    public string? Host { get; set; }

    /// <summary>Opens to the outside: no room on one side.</summary>
    public bool Exterior { get; set; }
    public bool Emergency { get; set; }

    /// <summary>A glazed wall drawn where the engine expects a window.</summary>
    public bool IsCurtain { get; set; }
    public double? Area { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public double? Sill { get; set; }
    public double? Opened { get; set; }
    public double? Riser { get; set; }
    public double? Tread { get; set; }
    public double? Slope { get; set; }
}

public sealed class PartName
{
    public PartName(Part part, string id, string relatedTo) { Part = part; Id = id; RelatedTo = relatedTo; }
    public Part Part { get; }
    public string Id { get; }
    public string RelatedTo { get; }
    public string Prefix => MutamadCodes.PrefixOf(Id);
    public bool IsNew => Part.Id.Trim() != Id || Part.RelatedTo.Trim() != RelatedTo;
}

public sealed class MutamadPlan
{
    public MutamadPlan(IReadOnlyList<PartName> names, IReadOnlyList<Part> unknown) { Names = names; Unknown = unknown; }
    public IReadOnlyList<PartName> Names { get; }

    /// <summary>Rooms whose name the guide has no code for; the architect decides.</summary>
    public IReadOnlyList<Part> Unknown { get; }
}

public static class MutamadCodes
{
    public const string Unit = "A-RU", Land = "A-LA", Building = "A-BU", Level = "A-LE";

    // Order matters: the first match wins, so "حمام غرفة النوم" is a bathroom and "معيشة وطعام" is the open plan.
    private static readonly (string Prefix, string[] All, string[] Any)[] RoomWords =
    [
        ("", [], ["ملابس", "dressing", "closet"]),
        ("A-LR", [], ["غسيل", "كوي", "laundry"]),
        ("A-TR", [], ["حمام", "bath", "shower"]),
        ("A-WC", [], ["دورة مياه", "دورات مياه", "دورة المياه", "مرحاض", "wc", "toilet"]),
        ("A-KI", [], ["مطبخ", "kitchen"]),
        ("A-LD", ["معيشة", "طعام"], []),
        ("A-LD", ["living", "dining"], []),
        ("A-GR", [], ["حارس", "حراسة", "سائق", "guard", "driver"]),
        ("A-MR", [], ["خادمة", "عاملة", "maid"]),
        ("A-SG", [], ["مستودع", "مخزن", "تخزين", "storage", "store"]),
        ("A-DR", [], ["طعام", "dining"]),
        // Pages 12 and 27 check the majlis as A-LV; the list on page 44 alone calls it A-SR.
        ("A-LV", [], ["مجلس", "معيشة", "صالة", "صالون", "استقبال", "living", "majlis", "sitting"]),
        ("A-BR", [], ["نوم", "جناح", "ماستر", "bedroom", "master"]),
        ("A-CO", [], ["ممر", "موزع", "corridor", "hallway"]),
        ("A-SS", [], ["درج", "سلم", "stair"]),
        ("A-ES", [], ["مصعد", "elevator", "lift"]),
        ("A-BT", [], ["شرفة", "بلكون", "balcony"]),
        ("A-VS", [], ["منور", "فناء", "shaft"]),
        ("A-ME", [], ["ميزانين", "mezzanine"]),
        ("A-CE", [], ["قبو", "cellar", "basement"]),
    ];

    private static readonly HashSet<string> Known = new(("A-AA A-ST A-SS A-AS A-BT A-RL A-BF A-TR A-BW A-SI A-BH A-BR A-BU A-LE A-CE A-CU A-CO A-DR A-DO A-EW A-EE A-GA A-GC A-WR A-GR A-KI A-LA A-CA A-LR A-LV A-LD A-ME " +
        "A-ED A-PA A-PV A-RA A-SC A-RU A-SU A-SR A-SW A-TO A-UA A-WC A-WI A-YA A-RF A-VS A-MR A-ES A-SG A-IE").Split(' '));

    /// <summary>"A-DO" of "A-DO-02-01"; empty when the text is not one of the guide's codes.</summary>
    public static string PrefixOf(string? id)
    {
        var parts = (id ?? "").Trim().Split('-');
        var prefix = parts.Length < 3 ? "" : parts[0] + "-" + parts[1];
        var sized = parts.Length == (IsTyped(prefix) ? 4 : 3);
        return sized && Known.Contains(prefix) && parts.Skip(2).All(p => p.Length >= 2 && p.All(c => c is >= '0' and <= '9')) ? prefix : "";
    }

    /// <summary>Doors and windows carry their type number as well (pages 30 to 33).</summary>
    public static bool IsTyped(string prefix) => prefix is "A-DO" or "A-WI" or "A-BW" or "A-EW";

    /// <summary>Null when the guide has no code for such a room.</summary>
    public static string? Room(string name)
    {
        var words = ArabicSearch.Normalize(name);
        bool Has(string word) => words.Contains(ArabicSearch.Normalize(word));
        foreach (var (prefix, all, any) in RoomWords)
            if (all.Length > 0 ? all.All(Has) : any.Any(Has)) return prefix.Length == 0 ? null : prefix;
        return null;
    }

    /// <summary>
    /// Code of a type that is not a room. The guide names floors only where they are open ground, pavement or roof
    /// (page 39): an ordinary storey slab has no code and must stay without one.
    /// </summary>
    public static string? Type(PartKind kind, string name)
    {
        var words = ArabicSearch.Normalize(name);
        bool Has(params string[] any) => any.Any(w => words.Contains(ArabicSearch.Normalize(w)));
        return kind switch
        {
            PartKind.Door => Has("كراج", "مرآب", "سيارات", "garage") ? "A-ED" : "A-DO",
            PartKind.Window => Has("حمام", "bath") ? "A-BW" : "A-WI",
            PartKind.Fixture => Has("مرحاض", "toilet", "water closet") ? "A-TO" : Has("مغسلة", "حوض غسيل", "مجلى", "sink", "lavatory") ? "A-SI" : Has("دش", "استحمام", "shower", "bath", "tub") ? "A-BH" : null,
            PartKind.Floor => Has("رصيف", "ممر مشاة", "sidewalk", "pavement") ? "A-SW" : Has("حوش", "فناء", "yard") ? "A-YA" : Has("سطح", "roof") ? "A-RF" : null,
            PartKind.Wall => Has("سترة", "بارابيت", "دروة", "parapet") ? "A-PA" : null,
            PartKind.Stair => "A-ST",
            PartKind.Ramp => "A-RA",
            PartKind.Railing => "A-RL",
            _ => null,
        };
    }

    /// <summary>Type name carrying the official code; null when it needs no change.</summary>
    public static string? TypeName(PartKind kind, string use, string typeCode, string current)
    {
        if (Type(kind, use) is not { } prefix) return null;
        var number = new string(typeCode.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
        var code = IsTyped(prefix) && number.Length > 0 ? prefix + "-" + number.PadLeft(2, '0') : prefix;
        return current.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? null : $"{code} {current}";
    }
}

public static class Mutamad
{
    /// <summary>
    /// Gives every element its identifier and its owner. Valid identifiers already in the model are kept, so numbers
    /// quoted in a review never move; a repeated one stays with the first element only.
    /// </summary>
    public static MutamadPlan Name(IReadOnlyList<Part> parts)
    {
        var ordered = parts.OrderBy(p => p.Order).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();
        var rooms = ordered.Where(p => p.Kind == PartKind.Room).ToDictionary(p => p.Key);
        var washing = new HashSet<string>(ordered.Where(p => p.Kind == PartKind.Fixture && MutamadCodes.Type(p.Kind, p.Name) == "A-BH").SelectMany(p => p.Rooms));
        var toilets = new HashSet<string>(ordered.Where(p => p.Kind == PartKind.Fixture && MutamadCodes.Type(p.Kind, p.Name) == "A-TO").SelectMany(p => p.Rooms));
        var typed = Numbers(ordered);
        var exits = ordered.Where(p => p.Kind == PartKind.Door && p.Exterior && MutamadCodes.Type(p.Kind, p.Name) == "A-DO").ToList();
        var hasEntrance = ordered.Any(p => MutamadCodes.PrefixOf(p.Id) == "A-IE");

        string? Wanted(Part p)
        {
            if (p.Kind == PartKind.Boundary) return p.TypeCode.Length > 0 ? p.TypeCode : null;
            if (p.Kind == PartKind.Room)
            {
                var code = MutamadCodes.Room(p.Name);
                // Page 19: a bathroom has somewhere to wash the body, a water closet has none. The fixtures settle it.
                if (code is "A-TR" or "A-WC") return washing.Contains(p.Key) ? "A-TR" : toilets.Contains(p.Key) ? "A-WC" : code;
                return code;
            }
            // The only door to the outside is the entrance of the unit (page 32). With several the architect must say.
            if (p.Kind == PartKind.Door && !hasEntrance && exits.Count == 1 && exits[0] == p) return "A-IE";
            var type = MutamadCodes.Type(p.Kind, p.Name);
            if (p.Kind == PartKind.Window) return p.Emergency ? "A-EW" : p.Rooms.Any(r => rooms.TryGetValue(r, out var room) && Wanted(room) is "A-TR" or "A-WC") ? "A-BW" : type;
            return p.IsCurtain ? "A-WI" : type;
        }

        var wanted = ordered.ToDictionary(p => p, Wanted);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new Dictionary<string, string>();
        foreach (var p in ordered)
        {
            var prefix = MutamadCodes.PrefixOf(p.Id);
            // A valid code chosen by hand wins, except that a serial number copied with the element is given out again.
            if (prefix.Length > 0 && taken.Add(p.Id.Trim())) ids[p.Key] = p.Id.Trim();
        }
        foreach (var p in ordered)
        {
            if (ids.ContainsKey(p.Key)) continue;
            var copied = MutamadCodes.PrefixOf(p.Id);
            // A door's code typed on something that has no type number was a slip.
            if ((copied.Length > 0 && (!MutamadCodes.IsTyped(copied) || typed.ContainsKey(TypeOf(p))) ? copied : wanted[p]) is not { } prefix || MutamadCodes.IsTyped(prefix) && !typed.ContainsKey(TypeOf(p))) continue;
            var stem = MutamadCodes.IsTyped(prefix) ? $"{prefix}-{typed[TypeOf(p)]:00}" : prefix;
            var n = 1;
            while (!taken.Add($"{stem}-{n:00}")) n++;
            ids[p.Key] = $"{stem}-{n:00}";
        }

        string Owner(Part p)
        {
            var unit = Single(ordered, ids, MutamadCodes.Unit, p.Level);
            var land = Single(ordered, ids, MutamadCodes.Land, p.Level);
            var prefix = MutamadCodes.PrefixOf(ids[p.Key]);
            string? InRoom() => p.Rooms.Where(ids.ContainsKey).OrderBy(r => rooms.TryGetValue(r, out var room) && MutamadCodes.PrefixOf(ids[r]) == "A-CO" ? 1 : 0).Select(r => ids[r]).FirstOrDefault();
            return prefix switch
            {
                "A-LA" => ordered.Select(o => ids.TryGetValue(o.Key, out var id) ? id : "").FirstOrDefault(id => MutamadCodes.PrefixOf(id) == "A-CA") ?? "",
                "A-CA" => "",
                "A-BU" or "A-GR" or "A-ED" or "A-YA" or "A-SW" or "A-EE" => land,
                "A-LE" => Single(ordered, ids, MutamadCodes.Building, p.Level),
                "A-RL" => p.Host is { } stair && ids.TryGetValue(stair, out var on) ? on : InRoom() ?? unit,
                "A-ST" or "A-DO" or "A-WI" or "A-BW" or "A-EW" or "A-TO" or "A-SI" or "A-BH" => InRoom() ?? unit,
                "A-RU" => Single(ordered, ids, MutamadCodes.Level, p.Level),
                _ => unit,
            };
        }

        // With several units the owner cannot be guessed, so what the architect wrote stands.
        var names = ordered.Where(p => ids.ContainsKey(p.Key)).Select(p => { var owner = Owner(p); return new PartName(p, ids[p.Key], owner.Length > 0 ? owner : p.RelatedTo.Trim()); }).ToList();
        return new MutamadPlan(names, ordered.Where(p => p.Kind == PartKind.Room && !ids.ContainsKey(p.Key)).ToList());
    }

    /// <summary>The one outline of its kind in the project, or on the same level; "-01" when none is drawn yet, empty when several remain.</summary>
    private static string Single(IEnumerable<Part> parts, IReadOnlyDictionary<string, string> ids, string prefix, string level)
    {
        var all = parts.Where(p => ids.TryGetValue(p.Key, out var id) && MutamadCodes.PrefixOf(id) == prefix).ToList();
        var here = all.Where(p => p.Level == level).ToList();
        var found = (all.Count > 1 && here.Count > 0 ? here : all).Select(p => ids[p.Key]).Distinct().ToList();
        return found.Count switch { 0 => prefix + "-01", 1 => found[0], _ => "" };
    }

    private static string TypeOf(Part p) => p.Kind + "|" + (p.TypeCode.Length > 0 ? p.TypeCode : p.TypeKey);

    /// <summary>D-02 in the template is door type 02 for the engine too; other types take the free numbers.</summary>
    private static IReadOnlyDictionary<string, int> Numbers(IEnumerable<Part> ordered)
    {
        var result = new Dictionary<string, int>();
        foreach (var group in ordered.Where(p => p.Kind is PartKind.Door or PartKind.Window or PartKind.Wall).GroupBy(p => p.Kind == PartKind.Door))
        {
            var used = new HashSet<int>();
            var types = group.GroupBy(TypeOf).ToList();
            foreach (var type in types)
                if (int.TryParse(new string(type.First().TypeCode.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray()), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && used.Add(n)) result[type.Key] = n;
            foreach (var type in types.Where(t => !result.ContainsKey(t.Key))) { var n = 1; while (!used.Add(n)) n++; result[type.Key] = n; }
        }
        return result;
    }

    /// <summary>Least distance between parallel lines enclosing the outline. Never less than the true clear width, so a room failing on it surely fails.</summary>
    public static double WidthOf(IReadOnlyList<(double X, double Y)> outline)
    {
        var least = double.MaxValue;
        for (var i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1e-6) continue;
            var across = outline.Select(p => (p.X * dy - p.Y * dx) / length).ToList();
            least = Math.Min(least, across.Max() - across.Min());
        }
        return least == double.MaxValue ? 0 : least;
    }

    /// <summary>
    /// What the engine would refuse. Only certain failures are listed: a missing measure is never reported as a violation,
    /// and passing here is not an approval.
    /// </summary>
    public static IReadOnlyList<Finding> Check(MutamadPlan plan)
    {
        var found = new List<Finding>();
        void Add(string title, IEnumerable<(Part Part, string Text)> places)
        {
            var list = places.ToList();
            if (list.Count > 0) found.Add(new Finding(Station.Output, title, list.Select(p => p.Text).ToList(), Repair.None, list.Select(p => p.Part.Key).ToList()));
        }
        var by = plan.Names.ToLookup(n => n.Prefix);
        IEnumerable<PartName> Of(string prefixes) => prefixes.Split(' ').SelectMany(p => by[p]);
        static string M(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
        static string Label(PartName n) => n.Part.Kind == PartKind.Room ? $"{n.Part.Name} ({n.Id})" : n.Id;
        // Measures come from a drawing: a millimetre is not a violation.
        static bool Less(double? value, double limit) => value is { } v && v > 0 && v < limit - 0.001;

        void Least(string prefixes, string title, Func<Part, double?> measure, double limit, string unit) =>
            Add($"{title}، الأدنى {limit.ToString("0.##", CultureInfo.InvariantCulture)} {unit}", Of(prefixes).Where(n => Less(measure(n.Part), limit)).Select(n => (n.Part, $"{Label(n)}: {M(measure(n.Part)!.Value)} {unit}")));

        Add("غرف لا يعرف الدليل اسمها. غيّر اسمها أو اكتب رمزها في element_id", plan.Unknown.Select(p => (p, p.Name)));
        Add("نوافذ مرسومة كجدار زجاجي، وقد لا يعدّها المحرك نوافذ", plan.Names.Where(n => n.Part.IsCurtain).Select(n => (n.Part, $"{n.Id} {n.Part.Name}")));

        // Rules 1 to 9 and 13 to 16.
        Least("A-LV A-DR A-LD A-SR", "مساحة المجلس أو المعيشة أو الطعام", p => p.Area, 11.2, "م²");
        Least("A-LV A-DR A-LD A-SR", "عرض المجلس أو المعيشة أو الطعام", p => p.Width, 2.8, "م");
        Least("A-BR", "مساحة غرفة النوم", p => p.Area, 6.5, "م²");
        Least("A-BR", "عرض غرفة النوم", p => p.Width, 2.1, "م");
        Least("A-GR", "مساحة غرفة الحارس أو السائق", p => p.Area, 6.5, "م²");
        Least("A-GR", "عرض غرفة الحارس أو السائق", p => p.Width, 2.1, "م");
        Least("A-CO", "عرض الممر", p => p.Width, 0.9, "م");
        Least("A-KI", "مساحة المطبخ", p => p.Area, 5, "م²");
        Least("A-KI", "عرض المطبخ", p => p.Width, 1.8, "م");
        Least("A-TR", "مساحة الحمام", p => p.Area, 2.8, "م²");
        Least("A-TR", "عرض الحمام", p => p.Width, 1.4, "م");
        Least("A-WC", "مساحة دورة المياه", p => p.Area, 1.5, "م²");
        Least("A-WC", "عرض دورة المياه", p => p.Width, 1, "م");
        Least("A-LV A-DR A-LD A-SR A-BR A-GR A-KI A-TR A-WC A-LR A-CO A-ME A-MR", "ارتفاع الفراغ", p => p.Height, 2.1, "م");

        // Contents of the dwelling. An empty model is not yet wrong.
        var fixtures = plan.Names.Where(n => n.Part.Kind == PartKind.Fixture).ToList();
        bool Holds(PartName room, string prefix) => fixtures.Any(f => f.Prefix == prefix && f.Part.Rooms.Contains(room.Part.Key));
        var missing = new List<(Part, string)>();
        foreach (var kitchen in by["A-KI"]) if (!Holds(kitchen, "A-SI")) missing.Add((kitchen.Part, $"{Label(kitchen)}: حوض غسيل"));
        foreach (var bath in by["A-TR"])
        {
            var lacks = new[] { ("A-TO", "مرحاض"), ("A-BH", "دش أو حوض استحمام") }.Where(f => !Holds(bath, f.Item1)).Select(f => f.Item2).ToList();
            if (lacks.Count > 0) missing.Add((bath.Part, $"{Label(bath)}: {string.Join("، ", lacks)}"));
        }
        Add("قطع صحية ناقصة", missing);
        var anyRoom = plan.Names.FirstOrDefault(n => n.Part.Kind == PartKind.Room);
        if (anyRoom != null)
        {
            void Needs(string prefix, string text) { if (!by[prefix].Any()) found.Add(new Finding(Station.Output, text, [])); }
            Needs("A-KI", "لا يوجد مطبخ في الوحدة السكنية");
            Needs("A-TR", "لا يوجد حمام كامل في الوحدة السكنية");
            Needs("A-IE", "لم يُحدد باب مدخل الوحدة. اكتب A-IE-01 في element_id لهذا الباب");
        }

        // Rule 18. Frame area counts as glass here, so only a certain shortage is reported.
        var windows = Of("A-WI A-EW").ToList();
        var dark = new List<(Part, string)>();
        foreach (var room in Of("A-LV A-DR A-LD A-SR A-BR"))
        {
            var own = windows.Where(w => w.Part.Rooms.Contains(room.Part.Key)).ToList();
            if (room.Part.Area is not { } floor || floor <= 0 || own.Any(w => w.Part.Width is null || w.Part.Height is null)) continue;
            var glass = own.Sum(w => w.Part.Width!.Value * w.Part.Height!.Value);
            if (glass < 0.08 * floor - 0.001) dark.Add((room.Part, $"{Label(room)}: {M(glass)} من {M(0.08 * floor)} م²"));
        }
        Add("زجاج أقل من 8% من مساحة الغرفة", dark);
        Add("نوافذ بلا مساحة فتح. اكتبها في opened_area", windows.Where(w => w.Part.Opened is null or <= 0).Select(w => (w.Part, w.Id)));

        // Rules 19 to 28 and the entrance door. Page 32 prints its width as "8 متر"; 0.8 is the only possible reading.
        Least("A-IE", "عرض باب المدخل", p => p.Width, 0.8, "م");
        Least("A-IE", "ارتفاع باب المدخل", p => p.Height, 1.9, "م");
        Least("A-ED", "عرض مدخل السيارات", p => p.Width, 3, "م");
        Least("A-ST", "عرض الدرج", p => p.Width, 0.9, "م");
        Least("A-ST", "عمق الدرجة", p => p.Tread, 0.28, "م");
        Add("ارتفاع القائمة خارج 10 إلى 18 سم", by["A-ST"].Where(n => n.Part.Riser is { } r && r > 0 && (r < 0.099 || r > 0.181)).Select(n => (n.Part, $"{n.Id}: {(n.Part.Riser!.Value * 100).ToString("0.0", CultureInfo.InvariantCulture)} سم")));
        Add("ميل المنحدر أكبر من 1:8", by["A-RA"].Where(n => n.Part.Slope > 0.1251).Select(n => (n.Part, $"{n.Id}: {(n.Part.Slope!.Value * 100).ToString("0.0", CultureInfo.InvariantCulture)}%")));
        Least("A-PA A-PV", "ارتفاع سترة السطح", p => p.Height, 0.75, "م");
        Add("ارتفاع الدرابزين خارج 0.75 إلى 0.95 م", by["A-RL"].Where(n => n.Part.Height is { } h && h > 0 && (h < 0.749 || h > 0.951)).Select(n => (n.Part, $"{n.Id}: {M(n.Part.Height!.Value)} م")));
        Add("ميل الأرضية المكشوفة خارج 1% إلى 2%", Of("A-YA A-SW A-RF").Where(n => n.Part.Slope is { } s && (s < 0.0099 || s > 0.0201)).Select(n => (n.Part, $"{n.Id}: {(n.Part.Slope!.Value * 100).ToString("0.0", CultureInfo.InvariantCulture)}%")));
        Least("A-EW", "عرض نافذة الهروب", p => p.Width, 0.5, "م");
        Least("A-EW", "ارتفاع نافذة الهروب", p => p.Height, 0.6, "م");
        Least("A-EW", "مساحة فتح نافذة الهروب", p => p.Opened, 0.53, "م²");

        // Page 10: the outlines everything above hangs from.
        var outlines = new[] { (MutamadCodes.Land, "حدود الأرض A-LA بأداة Property Line"), (MutamadCodes.Building, "حدود المبنى A-BU بأداة Property Line"), (MutamadCodes.Level, "حدود كل دور A-LE في Area Plan من نوع Gross Building"), (MutamadCodes.Unit, "حدود الوحدة السكنية A-RU في Area Plan من نوع Rentable") }
            .Where(o => !by[o.Item1].Any()).Select(o => o.Item2).ToList();
        if (outlines.Count > 0) found.Add(new Finding(Station.Output, "حدود يطلبها الدليل ولم تُرسم أو لم تُرمّز بعد", outlines));
        return found;
    }
}

/// <summary>Reads the exported IFC back, because an export can succeed and still lose what the engine looks for.</summary>
public static class MutamadFile
{
    public static IReadOnlyList<string> Problems(IEnumerable<string> lines, IReadOnlyCollection<string> ids)
    {
        bool schema = false, metres = false;
        var seen = new HashSet<string>();
        foreach (var line in lines)
        {
            if (line.StartsWith("FILE_SCHEMA", StringComparison.Ordinal)) schema = line.Contains("IFC4") && !line.Contains("IFC4X3");
            else if (line.Contains(".LENGTHUNIT.") && line.Contains("IFCSIUNIT") && line.Contains("$,.METRE.")) metres = true;
            else if (line.Contains("'element_id'"))
            {
                var value = line.Substring(line.IndexOf("'element_id'", StringComparison.Ordinal) + 12);
                var from = value.IndexOf("('", StringComparison.Ordinal);
                var to = from < 0 ? -1 : value.IndexOf("')", from, StringComparison.Ordinal);
                if (to > 0) seen.Add(value.Substring(from + 2, to - from - 2));
            }
        }
        var problems = new List<string>();
        if (!schema) problems.Add("الصيغة ليست IFC4");
        if (!metres) problems.Add("وحدة الطول ليست المتر");
        var lost = ids.Where(id => !seen.Contains(id)).ToList();
        if (lost.Count > 0) problems.Add($"رموز لم تصل إلى الملف ({lost.Count}): {string.Join("، ", lost.Take(8))}");
        return problems;
    }
}

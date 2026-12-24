using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>One door or window type. Measures are in millimetres; null means the type does not say.</summary>
public sealed class Opening
{
    public Opening(string key, bool isDoor, string family, string name) { Key = key; IsDoor = isDoor; Family = family; Name = name; }
    public string Key { get; }
    public bool IsDoor { get; }
    public string Family { get; }
    public string Name { get; }
    public string Code { get; set; } = "";
    public string Use { get; set; } = "";

    /// <summary>The number schedules and tags print.</summary>
    public string Mark { get; set; } = "";
    public double? Width { get; set; }
    public double? Height { get; set; }

    /// <summary>How many are drawn, and which, for showing them.</summary>
    public int Count { get; set; }
    public IReadOnlyList<string> Drawn { get; set; } = [];

    /// <summary>Everything else that makes the type what it is (material, fire rating, frame). Types that differ here are never merged.</summary>
    public string Nature { get; set; } = "";
    /// <summary>Drawn inside a group, another family or a legend, where Revit does not let its type change safely.</summary>
    public bool IsHeld { get; set; }
    public bool HasSize => Width > 0 && Height > 0;
}

/// <summary>What one press writes: the same facts the panel showed, nothing more.</summary>
public sealed class OpeningPlan
{
    /// <summary>Repeated type, and the type its elements move to.</summary>
    public IReadOnlyList<(Opening From, Opening To)> Merges { get; set; } = [];
    public IReadOnlyList<(Opening Type, string Code)> Codes { get; set; } = [];
    public IReadOnlyList<(Opening Type, string Mark)> Marks { get; set; } = [];
    public IReadOnlyList<(Opening Type, string Name)> Names { get; set; } = [];
    public bool IsEmpty => Merges.Count + Codes.Count + Marks.Count + Names.Count == 0;
}

/// <summary>
/// Keeps the door and window schedules true: one type for one thing, a code of its own, and a name that says its real size.
/// The size is always read from the type and written to the name, never the other way round.
/// </summary>
public static class OpeningRules
{
    public static OpeningPlan Plan(IReadOnlyList<Opening> all, IEnumerable<string>? otherCodes = null)
    {
        var merges = Merges(all);
        var gone = new HashSet<string>(merges.Select(m => m.From.Key));
        // Types nobody drew are the library's; only coded ones are kept in order.
        var kept = all.Where(o => !gone.Contains(o.Key) && (o.Count > 0 || merges.Any(m => m.To.Key == o.Key) || o.Code.Length > 0)).ToList();
        var codes = Codes(kept, all, otherCodes?.ToList() ?? []);
        string CodeOf(Opening o) => codes.Where(c => c.Type.Key == o.Key).Select(c => c.Code).FirstOrDefault() ?? o.Code;
        var names = new List<(Opening, string)>();
        foreach (var family in kept.GroupBy(o => (o.IsDoor, o.Family)))
        {
            var there = all.Where(o => o.IsDoor == family.Key.IsDoor && o.Family == family.Key.Family).ToList();
            var taken = new HashSet<string>(there.Where(o => !gone.Contains(o.Key)).Select(o => o.Name), StringComparer.OrdinalIgnoreCase);
            // Names of repeated types come free only after the merge, which is a press of its own.
            var later = new HashSet<string>(there.Where(o => gone.Contains(o.Key)).Select(o => o.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var o in family)
            {
                if (Name(o, CodeOf(o)) is not { } name || name == o.Name || later.Contains(name)) continue;
                // A code that starts with X would read as a third measure after the size.
                if (taken.Contains(name)) name += CodeOf(o).StartsWith("x", StringComparison.OrdinalIgnoreCase) ? $" ({CodeOf(o)})" : " " + CodeOf(o);
                if (name == o.Name || later.Contains(name) || !taken.Add(name)) continue;
                taken.Remove(o.Name);
                names.Add((o, name));
            }
        }
        return new OpeningPlan { Merges = merges, Codes = codes, Marks = kept.Where(o => CodeOf(o).Length > 0 && o.Mark != CodeOf(o)).Select(o => (o, CodeOf(o))).ToList(), Names = names };
    }

    /// <summary>Same family, size, use and nature, and no two numbers that disagree. The coded one stays, then one that cannot move, then the most drawn.</summary>
    public static IReadOnlyList<(Opening From, Opening To)> Merges(IEnumerable<Opening> all) => all.Where(o => o.HasSize)
        .GroupBy(o => (o.IsDoor, o.Family, Math.Round(o.Width!.Value), Math.Round(o.Height!.Value), o.Nature))
        .SelectMany(same =>
        {
            var order = same.OrderByDescending(o => o.Code.Length > 0).ThenByDescending(o => o.IsHeld).ThenByDescending(o => o.Count).ThenBy(o => o.Name, StringComparer.Ordinal).ToList();
            var stay = new List<Opening>();
            var pairs = new List<(Opening, Opening)>();
            foreach (var o in order)
            {
                // Another use is another line in the schedule, and so is another number.
                var twin = o.IsHeld ? null : stay.FirstOrDefault(s => ArabicSearch.Normalize(s.Use) == ArabicSearch.Normalize(o.Use) && SameNumber(s, o) && SameWords(s, o));
                if (twin is null) stay.Add(o); else pairs.Add((o, twin));
            }
            return pairs;
        }).ToList();

    /// <summary>The code decides. Marks count only without one, because Revit numbers copies by itself.</summary>
    private static bool SameNumber(Opening a, Opening b) => a.Code.Length > 0 || b.Code.Length > 0
        ? a.Code.Length == 0 || b.Code.Length == 0 || string.Equals(a.Code, b.Code, StringComparison.OrdinalIgnoreCase)
        : a.Mark.Length == 0 || b.Mark.Length == 0 || a.Mark == b.Mark;

    /// <summary>Same size, but something else differs: shown for the architect to decide, never merged.</summary>
    public static IReadOnlyList<string> Lookalikes(IReadOnlyList<Opening> all)
    {
        var merged = new HashSet<string>(Merges(all).Select(m => m.From.Key));
        return all.Where(o => o.HasSize && o.Count > 0 && !merged.Contains(o.Key)).GroupBy(o => (o.IsDoor, Math.Round(o.Width!.Value), Math.Round(o.Height!.Value)))
            .Where(g => g.Count() > 1).Select(g => $"{Size(g.First())}: {string.Join("، ", g.Select(o => o.Code.Length > 0 ? o.Code : o.Name))}").ToList();
    }

    private static IReadOnlyList<(Opening Type, string Code)> Codes(IReadOnlyList<Opening> kept, IReadOnlyList<Opening> all, IReadOnlyList<string> others)
    {
        var taken = new HashSet<string>(all.Where(o => o.Code.Length > 0).Select(o => o.Code).Concat(others).Concat(all.Select(o => o.Mark).Where(m => m.Length > 0)), StringComparer.OrdinalIgnoreCase);
        var elsewhere = new HashSet<string>(others.Where(c => all.All(o => !string.Equals(o.Code, c, StringComparison.OrdinalIgnoreCase))), StringComparer.OrdinalIgnoreCase);
        var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var given = new List<(Opening, string)>();
        foreach (var o in kept.OrderByDescending(o => o.Count))
        {
            if (o.Code.Length > 0 && owners.Add(o.Code)) continue;
            // A number the architect wrote by hand is already on drawings and orders, so it becomes the code.
            if (o.Code.Length == 0 && Regex.IsMatch(o.Mark, @"^[A-Za-z]{1,3}-?\d+$") && all.Count(a => string.Equals(a.Mark, o.Mark, StringComparison.OrdinalIgnoreCase) || string.Equals(a.Code, o.Mark, StringComparison.OrdinalIgnoreCase)) == 1 && !elsewhere.Contains(o.Mark) && owners.Add(o.Mark)) { given.Add((o, o.Mark)); continue; }
            // The template numbers doors D- and glazing G-.
            var number = 1;
            string code;
            do code = (o.IsDoor ? "D-" : "G-") + number++.ToString("00", CultureInfo.InvariantCulture); while (!taken.Add(code));
            given.Add((o, code));
        }
        return given;
    }

    /// <summary>
    /// Prefix, description, then the real size. A name that already says its number and its real size is returned as it is, and what
    /// the architect wrote about the type (wood, glazed) stays when only the size is corrected. Null when there is no size to state.
    /// </summary>
    public static string? Name(Opening o, string code)
    {
        if (!o.HasSize || code.Length == 0) return null;
        var official = Regex.Match(o.Name, @"^A-[A-Z]{2}(?:-\d+)*(?=\s|$)").Value;
        var number = Digits(code);
        // A copy keeps the original's official number; when it gets a code of its own, the number follows.
        if (official.Length > 0 && o.Code.Length > 0 && o.Code != code && Digits(o.Code) is { Length: > 0 } was && official.EndsWith("-" + was, StringComparison.Ordinal)) official = official.Substring(0, official.Length - was.Length) + number;
        var prefix = official.Length > 0 ? official : code;
        var said = Said(o.Name);
        if (said.Success && !Lies(o) && (o.Name + " ").StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase)) return o.Name;

        var rest = Described(o.Name);
        var use = o.Use.Length > 0 ? o.Use : o.IsDoor ? "باب" : "نافذة";
        if (rest.Length == 0 || ArabicSearch.Normalize(use).Contains(ArabicSearch.Normalize(rest))) rest = use;
        return $"{prefix} {rest} {Size(o)}";
    }

    private static readonly HashSet<string> Generic = new(["single", "double", "flush", "door", "window", "type", "fixed", "sgl", "dbl", "wc", "win", "m", "standard", "copy"], StringComparer.OrdinalIgnoreCase);

    /// <summary>What the name says beside its number and size: wood, fire rated. Empty when it says nothing of its own.</summary>
    private static string Described(string name)
    {
        var said = Said(name);
        // What follows the size directly is Revit's own copy number.
        var rest = said.Success ? name.Remove(said.Index) + " " + Regex.Replace(name.Substring(said.Index + said.Length), @"^\s+\d+\s*$", "") : Regex.Replace(name, @"(?<!\d)\d{2,3}\s*(?:سم|cm)(?!\w)", "", RegexOptions.IgnoreCase);
        rest = Regex.Replace(rest, @"^\s*(?:A-[A-Z]{2}(?:-\d+)*|[A-Z]{1,3}-\d+)(?=\s|$)", "");
        rest = Regex.Replace(rest, @"\s+", " ").Trim(' ', '-', '_', '،');
        var words = Regex.Matches(rest, @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value).ToList();
        return words.All(w => Generic.Contains(w) || w.All(char.IsDigit)) ? "" : rest;
    }

    /// <summary>Two names that each say something, and not the same thing, are two doors.</summary>
    private static bool SameWords(Opening a, Opening b)
    {
        string Own(Opening o)
        {
            var words = ArabicSearch.Normalize(Regex.Replace(Described(o.Name), @"\s*(?:نسخة|- Copy)\s*\d*$", ""));
            return words.Length == 0 || ArabicSearch.Normalize(o.Use).Contains(words) || words is "باب" or "نافذه" or "شباك" ? "" : words;
        }
        string x = Own(a), y = Own(b);
        return x.Length == 0 || y.Length == 0 || x == y;
    }

    private static string Digits(string code) => Regex.Match(code, @"\d+$").Value;

    private const string Unit = @"(?:\s*(?:mm|cm|سم|مم|م)(?!\w))?";

    /// <summary>The last width × height in the name; three numbers in a row are a glass build-up or a pair of leaves, not a size.</summary>
    private static Match Said(string name) => Regex.Matches(Latin(name), @"(?<![\d.]|[x×*]\s*)(\d+(?:\.\d+)?)" + Unit + @"\s*[x×*]\s*(\d+(?:\.\d+)?)(?![\d.])" + Unit + @"(?!\s*[x×*])", RegexOptions.IgnoreCase).Cast<Match>().LastOrDefault() ?? Match.Empty;

    /// <summary>Every script's digits as 0 to 9 and its decimal mark as a point, letter for letter, so positions still fit the name.</summary>
    private static string Latin(string text)
    {
        var letters = text.Select(c => CharUnicodeInfo.GetDecimalDigitValue(c) is >= 0 and var digit ? (char)('0' + digit) : c == '٫' ? '.' : c).ToArray();
        for (var i = 1; i + 1 < letters.Length; i++) if (letters[i] == ',' && letters[i - 1] is >= '0' and <= '9' && letters[i + 1] is >= '0' and <= '9') letters[i] = '.';
        return new string(letters);
    }

    /// <summary>Width by height in centimetres, as doors are ordered in the Kingdom.</summary>
    public static string Size(Opening o) => string.Format(CultureInfo.InvariantCulture, "{0:0.#}×{1:0.#}", o.Width / 10, o.Height / 10);

    /// <summary>The name states a size and it is not the type's own: a schedule would order the wrong door.</summary>
    public static bool Lies(Opening o)
    {
        if (!o.HasSize) return false;
        var said = Said(o.Name);
        if (!said.Success) return false;
        double a = double.Parse(said.Groups[1].Value, CultureInfo.InvariantCulture), b = double.Parse(said.Groups[2].Value, CultureInfo.InvariantCulture);
        return !new[] { 1.0, 10.0, 1000.0 }.Any(unit => Math.Abs(a * unit - o.Width!.Value) <= 5 && Math.Abs(b * unit - o.Height!.Value) <= 5);
    }
}

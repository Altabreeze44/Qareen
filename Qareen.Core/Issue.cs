using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>A revision as sheets carry it: letters, then a number of fixed width. P is preliminary, C is contractual.</summary>
public sealed class RevisionCode
{
    private RevisionCode(string letters, int number, int width) { Letters = letters; Number = number; Width = width; }
    public string Letters { get; }
    public int Number { get; }
    public int Width { get; }

    /// <summary>Compared without case; the letters themselves stay as they were typed.</summary>
    public string Series => Letters.ToUpperInvariant();
    public bool IsContractual => Series == "C";

    /// <summary>
    /// Null for blank text and for wording that is not a revision, so the caller has to decide about it.
    /// A working version such as P02.05 is read as P02: the part after the point never leaves the office.
    /// </summary>
    public static RevisionCode? Read(string? text)
    {
        var match = Regex.Match(LatinDigits(text), "^([A-Za-z]{0,3})([0-9]{1,4})(?:\\.[0-9]{1,3})?$");
        return match.Success ? new RevisionCode(match.Groups[1].Value, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), match.Groups[2].Length) : null;
    }

    public static bool IsWorking(string? text) => Read(text) != null && LatinDigits(text).Contains(".");

    public RevisionCode After(int number) => new(Letters, number + 1, Width);
    public static RevisionCode First(string letters, int width = 2) => new(letters, 1, width);
    public override string ToString() => Letters + Number.ToString("D" + Width, CultureInfo.InvariantCulture);

    private static string LatinDigits(string? text) => string.Concat((text ?? "").Trim().Select(c => CharUnicodeInfo.GetDecimalDigitValue(c) is >= 0 and var digit ? (char)('0' + digit) : c));
}

/// <summary>Why the package leaves the office, in the architect's words; the code follows from it.</summary>
public sealed class IssuePurpose
{
    private IssuePurpose(string title, string code, bool isContractual = false) { Title = title; Code = code; IsContractual = isContractual; }
    public string Title { get; }
    public string Code { get; }
    public bool IsContractual { get; }

    public static readonly IReadOnlyList<IssuePurpose> All = [new("للتنسيق", "S1"), new("للاطلاع", "S2"), new("للمراجعة", "S3"), new("للاعتماد", "S4"), new("للتنفيذ", "A1", true)];
    public static IssuePurpose? Of(string? code) => All.FirstOrDefault(p => string.Equals(p.Code, (code ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>What issuing needs to know about one sheet of the package.</summary>
public sealed class IssueSheet
{
    public IssueSheet(string key, string number, string name) { Key = key; Number = number; Name = name; }
    public string Key { get; }
    public string Number { get; }
    public string Name { get; }
    public string Title => $"{Number} {Name}";
    public string Revision { get; set; } = "";

    /// <summary>Date of its last issue; blank when it was never issued.</summary>
    public string Date { get; set; } = "";
    public string Suitability { get; set; } = "";
    public string Container { get; set; } = "";

    /// <summary>False when its frame has no place for the revision or the date.</summary>
    public bool CanBeStamped { get; set; } = true;
    public bool IsFinished { get; set; } = true;
    public bool IsEmpty { get; set; }

    /// <summary>The colleague who has it checked out, as far as this computer knows.</summary>
    public string HeldBy { get; set; } = "";
}

public sealed class IssueFacts
{
    public string PackageName { get; set; } = "";
    public IReadOnlyList<IssueSheet> Sheets { get; set; } = [];

    /// <summary>Codes of the whole project, so a twin outside the package is seen too.</summary>
    public IReadOnlyList<ContainerCode> Containers { get; set; } = [];
    public IReadOnlyList<string> MissingClientData { get; set; } = [];
    public bool IsTemplateFile { get; set; }
    public bool IsReadOnly { get; set; }
}

/// <summary>What the architect chose. Everything has a default, so an untouched request is a complete one.</summary>
public sealed class IssueRequest
{
    public IssueRequest(string revision) => Revision = revision;
    public string Revision { get; set; }

    /// <summary>Null leaves the purpose already written on each sheet.</summary>
    public IssuePurpose? Purpose { get; set; }

    /// <summary>Null means the moment of issue; the panel may have been open since yesterday.</summary>
    public DateTime? At { get; set; }

    /// <summary>The architect saw the wording in <see cref="IssueCheck.Typed"/> and agreed to replace it.</summary>
    public bool ReplaceTyped { get; set; }
}

/// <summary>The answer shown before confirming. Only <see cref="Blockers"/> stop an issue.</summary>
public sealed class IssueCheck
{
    public string PackageName { get; set; } = "";
    public int SheetCount { get; set; }

    /// <summary>The proposal: next revision for the whole package.</summary>
    public string Revision { get; set; } = "";

    /// <summary>The proposal when this issue is for construction; equal to <see cref="Revision"/> once the package is contractual.</summary>
    public string ContractualRevision { get; set; } = "";

    /// <summary>The package was never issued, so its first revision goes out as it is.</summary>
    public bool IsFirst { get; set; }

    /// <summary>The purpose all its sheets already carry, or null.</summary>
    public IssuePurpose? Purpose { get; set; }
    public string Folder { get; set; } = "";
    public IReadOnlyList<Finding> Blockers { get; set; } = [];
    public IReadOnlyList<Finding> Warnings { get; set; } = [];

    /// <summary>Hand-written wording in the revision's place. Issuing replaces it, so it needs a yes first.</summary>
    public Finding? Typed { get; set; }
    public bool CanIssue => Blockers.Count == 0;
    public string Summary => $"{SheetCount} لوحة، المراجعة {Revision}" + (IsFirst ? "، أول إصدار" : "");

    /// <summary>Issuing for construction moves to the contractual series by itself.</summary>
    public IssueRequest Request(IssuePurpose? purpose = null) => new(purpose is { IsContractual: true } ? ContractualRevision : Revision) { Purpose = purpose };
}

public static class IssueRules
{
    /// <summary>The revision after this one: P01→P02, P09→P10. Blank starts at P01; null when the text is not a revision.</summary>
    public static string? Next(string? revision) => string.IsNullOrWhiteSpace(revision) ? RevisionCode.First("P").ToString() : RevisionCode.Read(revision) is { } now ? now.After(now.Number).ToString() : null;

    /// <summary>
    /// One revision above every sheet's own, so none goes back or stays. A package holding any contractual sheet
    /// stays contractual. Wording that is not a revision takes no part; <see cref="Check"/> reports it.
    /// </summary>
    public static string AgreedNext(IEnumerable<string?> revisions)
    {
        var known = Known(revisions);
        if (known.Any(r => r.IsContractual)) return Contractual(revisions);
        if (known.Count == 0) return RevisionCode.First("P").ToString();
        var highest = known.OrderByDescending(r => r.Series == "P").ThenByDescending(r => r.Number).ThenByDescending(r => r.Width).First();
        return highest.After(known.Max(r => r.Number)).ToString();
    }

    /// <summary>C01 when leaving the preliminary series, otherwise the next contractual one.</summary>
    public static string Contractual(IEnumerable<string?> revisions)
    {
        var known = Known(revisions);
        return known.Where(r => r.IsContractual).OrderByDescending(r => r.Number).FirstOrDefault() is { } last
            ? last.After(last.Number).ToString() : RevisionCode.First("C", known.Count == 0 ? 2 : known.Max(r => r.Width)).ToString();
    }

    private static List<RevisionCode> Known(IEnumerable<string?> revisions) => revisions.Select(RevisionCode.Read).OfType<RevisionCode>().ToList();

    /// <summary>
    /// The template gives every new sheet its first revision. Until a sheet of the package has an issue date, that
    /// revision has not gone out yet; proposing the second would leave the client asking for the first.
    /// </summary>
    public static bool IsFirstIssue(IReadOnlyCollection<IssueSheet> sheets) =>
        sheets.All(s => s.Date.Trim().Length == 0 && (s.Revision.Trim().Length == 0 || RevisionCode.Read(s.Revision) is { Number: 1 }))
        && sheets.Select(s => RevisionCode.Read(s.Revision)?.Series).Where(s => s != null).Distinct().Count() <= 1;

    /// <summary>Why this revision cannot be put on these sheets, or null.</summary>
    public static string? Problem(string? revision, IReadOnlyCollection<IssueSheet> sheets)
    {
        if (RevisionCode.Read(revision) is not { } wanted || RevisionCode.IsWorking(revision)) return "اكتب المراجعة بحرف ورقم، مثل P02 أو C01.";
        if (wanted.Number == 0) return "تبدأ المراجعات من 01.";
        var passed = sheets.FirstOrDefault(s => RevisionCode.Read(s.Revision) is { } now && now.Series == wanted.Series && (s.Date.Trim().Length > 0 ? now.Number >= wanted.Number : now.Number > wanted.Number));
        return passed is null ? null : $"اللوحة {passed.Title} على المراجعة {passed.Revision.Trim()}، فاختر مراجعة بعدها.";
    }

    public static IssueCheck Check(IssueFacts facts)
    {
        var sheets = facts.Sheets;
        var blockers = new List<Finding>();
        var warnings = new List<Finding>();
        static Finding? Find(string title, IEnumerable<IssueSheet> found, Func<IssueSheet, string>? text = null)
        {
            var list = found.ToList();
            return list.Count == 0 ? null : new Finding(Station.Output, title, list.Select(text ?? (s => s.Title)).ToList(), Repair.None, list.Select(s => s.Key).ToList());
        }
        static void Add(List<Finding> to, Finding? finding) { if (finding != null) to.Add(finding); }

        if (facts.IsReadOnly) blockers.Add(new Finding(Station.Output, "المشروع مفتوح للقراءة فقط", []));
        if (facts.IsTemplateFile) blockers.Add(new Finding(Station.Output, "هذا ملف التمبلت نفسه. ابدأ منه مشروعًا ثم أصدر لوحاته", []));
        if (sheets.Count == 0) blockers.Add(new Finding(Station.Output, "لا توجد لوحات في هذه الحزمة", []));
        Add(blockers, Find("لوحات لا مكان فيها للمراجعة وتاريخ الإصدار", sheets.Where(s => !s.CanBeStamped)));

        // Two sheets under one code cannot be told apart by whoever receives them. A twin that stays in the office only needs a look.
        var own = new HashSet<string>(sheets.Select(s => s.Key));
        foreach (var twins in facts.Containers.Where(c => c.Code.Trim().Length > 0).GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            var inside = twins.Count(c => own.Contains(c.SheetKey));
            if (inside > 0) (inside > 1 ? blockers : warnings).Add(new Finding(Station.Output, inside > 1 ? $"الرمز {twins.Key} مكرر في الحزمة" : $"الرمز {twins.Key} مستخدم أيضًا خارج الحزمة", twins.Select(c => c.Sheet).ToList(), Repair.None, twins.Select(c => c.SheetKey).ToList()));
        }

        Add(warnings, Find("لوحات لم تكتمل", sheets.Where(s => !s.IsFinished)));
        Add(warnings, Find("لوحات فارغة", sheets.Where(s => s.IsEmpty)));
        if (facts.MissingClientData.Count > 0) warnings.Add(new Finding(Station.Client, "بيانات تُطبع على اللوحات وهي فارغة", facts.MissingClientData));
        Add(warnings, Find("لوحات بلا رمز", sheets.Where(s => s.Container.Trim().Length == 0)));
        Add(warnings, Find("لوحات يعمل عليها زميل الآن، وقد يمنع ذلك الإصدار", sheets.Where(s => s.HeldBy.Length > 0), s => $"{s.Title} ({s.HeldBy})"));

        var revisions = sheets.Select(s => (string?)s.Revision).ToList();
        var known = Known(revisions);
        var first = sheets.Count > 0 && IsFirstIssue(sheets);
        var proposed = first ? (known.FirstOrDefault() ?? RevisionCode.First("P")).ToString() : AgreedNext(revisions);
        if (known.Any(r => r.IsContractual) && known.Any(r => !r.IsContractual))
            Add(warnings, Find($"لوحات أولية ستصبح تعاقدية بالمراجعة {proposed}", sheets.Where(s => RevisionCode.Read(s.Revision) is { IsContractual: false }), s => $"{s.Title} ({s.Revision.Trim()})"));
        else if (known.Select(r => r.Series + r.Number).Distinct().Count() > 1)
            Add(warnings, Find($"اللوحات على مراجعات مختلفة، وستصدر كلها {proposed}", sheets.Where(s => RevisionCode.Read(s.Revision) != null), s => $"{s.Title} ({s.Revision.Trim()})"));

        var codes = sheets.Select(s => s.Suitability.Trim().ToUpperInvariant()).Distinct().ToList();
        Add(warnings, Find("لوحات بلا غرض إصدار", sheets.Where(s => s.Suitability.Trim().Length == 0)));
        if (RevisionCode.Read(proposed) is { IsContractual: true })
            Add(warnings, Find("إصدار تعاقدي، وغرض هذه اللوحات ما زال أوليًا", sheets.Where(s => IssuePurpose.Of(s.Suitability) is { IsContractual: false }), s => $"{s.Title} ({IssuePurpose.Of(s.Suitability)!.Title})"));
        else
            Add(warnings, Find($"غرض هذه اللوحات التنفيذ، والمراجعة {proposed} أولية", sheets.Where(s => IssuePurpose.Of(s.Suitability) is { IsContractual: true })));

        return new IssueCheck
        {
            PackageName = facts.PackageName, SheetCount = sheets.Count, Revision = proposed, IsFirst = first,
            ContractualRevision = first && known.Any(r => r.IsContractual) ? proposed : Contractual(revisions),
            Purpose = codes.Count == 1 ? IssuePurpose.Of(codes[0]) : null, Blockers = blockers, Warnings = warnings,
            Typed = Find("مكان المراجعة مكتوب فيه نص آخر، وسيُستبدل", sheets.Where(s => s.Revision.Trim().Length > 0 && RevisionCode.Read(s.Revision) is null), s => $"{s.Title}: {s.Revision.Trim()}"),
        };
    }

    /// <summary>Western digits and the Gregorian calendar whatever the computer uses.</summary>
    public static string DateText(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string FolderName(string package, string revision, DateTime date) => $"{SafeName(package)} {SafeName(revision)} {DateText(date)}";

    /// <summary>Dated to the minute and numbered when that name is taken, so an issued file is never replaced.</summary>
    public static string FileName(string package, string revision, DateTime now, Func<string, bool> isTaken)
    {
        var name = Package.FileName($"{SafeName(package)} {SafeName(revision)}", now);
        if (!isTaken(name)) return name;
        for (var i = 2; ; i++) if (!isTaken($"{name} ({i})")) return $"{name} ({i})";
    }

    /// <summary>Accepted by Windows, and short enough to appear twice in one path.</summary>
    public static string SafeName(string name)
    {
        var safe = string.Concat(name.Select(c => char.IsControl(c) || "\\/:*?\"<>|".IndexOf(c) >= 0 ? '-' : c)).Trim(' ', '.');
        if (safe.Length > 50) safe = safe.Substring(0, char.IsHighSurrogate(safe[49]) ? 49 : 50).Trim(' ', '.');
        return safe.Length == 0 ? "-" : safe;
    }
}

/// <summary>One line of the transmittal register: one sheet in one issue.</summary>
public sealed class RegisterEntry
{
    public string Date { get; set; } = "";
    public string Package { get; set; } = "";
    public string SheetNumber { get; set; } = "";
    public string SheetName { get; set; } = "";
    public string Container { get; set; } = "";
    public string Revision { get; set; } = "";
    public string Suitability { get; set; } = "";

    /// <summary>Relative to the register, so the link survives moving the project folder.</summary>
    public string File { get; set; } = "";
    internal string[] Cells => [Date, Package, SheetNumber, SheetName, Container, Revision, Suitability, File];
}

public static class RegisterRules
{
    public const string FileName = "سجل الإصدارات";
    private static readonly string[] Titles = ["التاريخ", "الحزمة", "رقم اللوحة", "اسم اللوحة", "رمز اللوحة", "المراجعة", "الغرض", "الملف"];

    /// <summary>
    /// The register with these lines added at its end, or null when the existing text is not this register, for example
    /// after its columns were rearranged. <paramref name="separator"/> is for a new register; an existing one keeps its own,
    /// because Excel saves with the separator of the computer it runs on.
    /// </summary>
    public static string? Append(string? existing, IEnumerable<RegisterEntry> entries, char separator)
    {
        if (string.IsNullOrWhiteSpace(existing)) return Line(Titles, separator) + Lines(entries, separator);
        var end = existing!.IndexOfAny(['\r', '\n']);
        var header = end < 0 ? existing : existing.Substring(0, end);
        foreach (var used in new[] { ',', ';', '\t' })
            if (header == string.Join(used.ToString(), Titles)) return existing + (existing.EndsWith("\n", StringComparison.Ordinal) ? "" : "\r\n") + Lines(entries, used);
        return null;
    }

    private static string Lines(IEnumerable<RegisterEntry> entries, char separator) => string.Concat(entries.Select(e => Line(e.Cells, separator)));
    private static string Line(IEnumerable<string> cells, char separator) => string.Join(separator.ToString(), cells.Select(c => Cell(c, separator))) + "\r\n";

    /// <summary>A sheet name such as "=1+1" must open as text, not run as a formula (CWE-1236).</summary>
    private static string Cell(string text, char separator)
    {
        var start = text.TrimStart();
        if (start.Length > 0 && "=+-@＝＋－＠".IndexOf(start[0]) >= 0 || text.Length > 0 && text[0] is '\t' or '\r' or '\n') text = "'" + text;
        return text.IndexOfAny([separator, ',', ';', '\t', '"', '\r', '\n']) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}

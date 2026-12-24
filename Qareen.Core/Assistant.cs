using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>What an assistant's reply comes down to. Nothing here has happened yet: the user agrees to each step.</summary>
public sealed class Reply
{
    public Reply(IReadOnlyList<Suggestion> steps, IReadOnlyList<string> delete, IReadOnlyList<string> unclear) { Steps = steps; Delete = delete; Unclear = unclear; }
    public IReadOnlyList<Suggestion> Steps { get; }

    /// <summary>Keys of unused things it suggests deleting.</summary>
    public IReadOnlyList<string> Delete { get; }

    /// <summary>Lines written as commands that fit nothing in this project, or more than one thing.</summary>
    public IReadOnlyList<string> Unclear { get; }
    public bool IsEmpty => Steps.Count == 0 && Delete.Count == 0;
}

/// <summary>
/// Works with any chat, free ones included and nothing installed: the user copies this text to it and pastes its reply back.
/// The text leaves the computer, so it never holds the client's, project's or office's data.
/// </summary>
public static class Assistant
{
    private const string Fence = "```qareen";
    private const int MostLines = 60, LongestReply = 60_000;

    /// <summary>Short numbers for the unused things, because a chat will not repeat a long key faithfully.</summary>
    public static IReadOnlyDictionary<string, string> Number(IReadOnlyList<Advice> spares) => spares.Select((s, i) => (Id: "ح" + (i + 1), s.Spare.Key)).ToDictionary(s => s.Id, s => s.Key);

    public static string Brief(ProjectState state, IReadOnlyList<SoulLine> settings, IReadOnlyList<Finding> findings, IReadOnlyList<Advice> spares)
    {
        var text = new StringBuilder();
        void Say(string line = "") => text.Append(line).Append('\n');
        Say("أنت مساعد لمعماري يعمل على Revit. هذه حالة ملفه كما قرأتها أداة «القرين». ساعده على تجهيز الملف لبداية عمل معماري سليمة.");
        Say("اشرح رأيك باختصار، ثم اكتب الأوامر التي تقترحها، كل أمر في سطر، داخل كتلة تبدأ بـ ```qareen وتنتهي بـ ```.");
        Say("الأوامر المقبولة فقط، وبأسماء هذا الملف نفسها:");
        Say("- ارفع [منسوب] 20 سم، أو: اجعل [منسوب] على 4.20");
        Say("- أضف منسوب [اسم] على 7.80");
        Say("- [رقم لوحة] مكتملة، أو: قيد العمل، أو: للمراجعة");
        Say("- افتح [رقم لوحة]، أو: صدّر [اسم مجموعة]");
        Say("- احذف ح1 ح2 (أرقام من قائمة غير المستخدم أدناه فقط)");
        Say("لا تخترع أمرًا آخر. لن يُنفَّذ شيء قبل موافقة المعماري.");
        Say();
        Say("## الإعدادات التي تحتاج نظرًا");
        // Project data is spoken about, never quoted; its line may name the client.
        foreach (var line in settings.Where(l => l.Verdict != Verdict.Good && l.Dialog != "ProjectInformation")) Say($"- {line.Title}: {line.Now}. {line.Advice}".Replace("..", "."));
        if (settings.All(l => l.Verdict == Verdict.Good)) Say("- لا شيء");
        if (state.Levels.Count > 0) { Say(); Say("## المناسيب بالمتر"); foreach (var row in LevelRules.Arrange(state.Levels)) Say($"- {row.Level.Name}: {LevelRules.WriteMetres(row.Level.Metres)}"); }
        if (state.Sheets.Count > 0) { Say(); Say("## اللوحات"); foreach (var sheet in state.Sheets.Take(120)) Say($"- {sheet.Number} {sheet.Name}" + (state.IsFromTemplate ? $" ({sheet.StatusText})" : "")); }
        if (state.Packages.Count > 0) { Say(); Say("## مجموعات التسليم"); foreach (var package in state.Packages) Say($"- {package.Name}: {package.SheetKeys.Count} لوحة"); }
        if (findings.Count > 0) { Say(); Say("## ملاحظات المطابقة"); foreach (var finding in findings.Where(f => f.Station is not (Station.Client or Station.Identity) && f.Repair is not Repair.PrivateData)) Say($"- {finding.Title}: {finding.Places.Count}"); }
        if (spares.Count > 0) { Say(); Say("## غير المستخدم"); for (var i = 0; i < spares.Count && i < 250; i++) Say($"- ح{i + 1} {spares[i].Spare.Name} ({SortRules.KindTitle(spares[i].Spare.Kind)})، اقتراح القرين: {(spares[i].Delete ? "يُحذف" : "يبقى")}"); }
        return new Veil(state).Hide(text.ToString());
    }

    /// <summary>Takes the marked block when there is one; from plain prose it takes only lines that are clearly one command.</summary>
    public static Reply Read(string? text, ProjectState state, IReadOnlyDictionary<string, string> numbers)
    {
        if (string.IsNullOrWhiteSpace(text) || text!.Length > LongestReply) return new Reply([], [], []);
        var from = text.IndexOf(Fence, StringComparison.OrdinalIgnoreCase);
        var marked = from >= 0;
        if (marked)
        {
            from += Fence.Length;
            var to = text.IndexOf("```", from, StringComparison.Ordinal);
            text = to < 0 ? text.Substring(from) : text.Substring(from, to - from);
        }
        var steps = new List<Suggestion>();
        List<string> delete = [], unclear = [];
        foreach (var raw in text.Split('\n').Take(marked ? MostLines : 400))
        {
            // A list number has its dot or bracket; "04 مكتملة" does not.
            var line = Regex.Replace(raw.Trim().Trim('`', '*'), @"^\s*(\d+[.)]\s+|[-*•–]\s*)", "").Trim();
            if (line.Length == 0) continue;
            var named = Regex.Matches(ArabicSearch.Normalize(line), @"(?<!\w)ح\s?(\d+)(?!\w)").Cast<Match>().Select(m => "ح" + m.Groups[1].Value).ToList();
            if (named.Count > 0 && Regex.IsMatch(ArabicSearch.Normalize(line), "^(احذف|حذف)"))
            {
                delete.AddRange(named.Where(numbers.ContainsKey).Select(n => numbers[n]));
                if (named.Any(n => !numbers.ContainsKey(n))) unclear.Add(line);
                continue;
            }
            var readings = CommandLine.Read(line, state, 3);
            if (readings.Count == 1 && readings[0].Kind is not (CommandKind.GoTo or CommandKind.Audit) && (marked || readings[0].ChangesModel) && steps.Count < MostLines) steps.Add(readings[0]);
            else if (marked) unclear.Add(line);
        }
        return new Reply(steps.GroupBy(s => (s.Kind, s.Title)).Select(g => g.First()).ToList(), delete.Distinct().ToList(), unclear);
    }
}

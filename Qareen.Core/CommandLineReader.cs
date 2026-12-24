using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using static Qareen.Core.CommandVocabulary;

namespace Qareen.Core;

/// <summary>Reads one sentence against one project. Navigation forgives; anything that changes the model must name its target.</summary>
internal sealed partial class CommandReader
{
    /// <summary>The weakest word match accepted for a target that will be changed.</summary>
    private const double Sure = 0.72;

    /// <summary>A sheet score only a complete name or number reaches.</summary>
    private const double Exact = 0.985;

    /// <summary>Readings weaker than this share of the best one are noise, not alternatives.</summary>
    private const double Close = 0.8;

    private sealed class SheetEntry
    {
        public SheetEntry(PlanSheet sheet) { Sheet = sheet; Words = CommandWords.NameWords(sheet.Name); Stage = CommandWords.NameWords(sheet.Stage.Title); Compact = CompactOf(sheet.Number); Canon = CommandWords.Canon(Compact); Series = new(Canon.TakeWhile(char.IsLetter).ToArray()); }
        public PlanSheet Sheet { get; }
        public string[] Words { get; }
        public string[] Stage { get; }
        public string Compact { get; }
        public string Canon { get; }
        public string Title => $"{Sheet.Number} {Sheet.Name}";

        /// <summary>"wd" of WD-201, empty for the main set.</summary>
        public string Series { get; }
    }

    private sealed class PackageEntry
    {
        public PackageEntry(Package package) { Package = package; Words = CommandWords.NameWords(package.Name); Keys = new(package.SheetKeys); }
        public Package Package { get; }
        public HashSet<string> Keys { get; }
        public string[] Words { get; }
        public bool IsNamedBy(Token t) => !t.Is(PackageWords) && Words.Any(w => CommandWords.Match(t, w) >= 0.9);
    }

    private sealed class ElementEntry
    {
        public ElementEntry(Element element) { Element = element; Name = CommandWords.NameWords(element.Title); Type = CommandWords.NameWords(element.TypeName); Canon = CommandWords.Canon(CompactOf(element.Code)); }
        public Element Element { get; }
        public string[] Name { get; }
        public string[] Type { get; }
        public string Canon { get; }
    }

    private sealed class LevelEntry
    {
        public LevelEntry(LevelInfo level) { Level = level; Words = CommandWords.NameWords(level.Name); }
        public LevelInfo Level { get; }
        public string[] Words { get; }
        public void Deconstruct(out LevelInfo level, out string[] words) { level = Level; words = Words; }
    }

    /// <summary>Names split once per list: every refresh of the project brings new lists, every keystroke reads the same ones.</summary>
    private static class Prepared<TItem, TEntry>
    {
        private static readonly ConditionalWeakTable<object, IReadOnlyList<TEntry>> Known = new();
        public static IReadOnlyList<TEntry> Of(IReadOnlyList<TItem> items, Func<IReadOnlyList<TItem>, IEnumerable<TEntry>> prepare) => Known.GetValue(items, _ => prepare(items).ToList());
    }

    private readonly string _text;
    private readonly ProjectState _state;
    private readonly IReadOnlyList<SheetEntry> _sheets;
    private readonly IReadOnlyList<PackageEntry> _packages;
    private readonly IReadOnlyList<LevelEntry> _levels;
    private readonly IReadOnlyList<ElementEntry> _elements;
    private readonly List<(double Score, Suggestion Suggestion)> _found = [];

    /// <summary>Shown only when nothing else fits: why the sentence cannot be carried out, at the place to do it by hand.</summary>
    private Suggestion? _hint;

    /// <summary>The sentence denies something ("04 غير مكتملة"), so nothing in it may change the model.</summary>
    private bool _denied;

    public CommandReader(string text, ProjectState state)
    {
        _text = text;
        _state = state;
        _sheets = Prepared<PlanSheet, SheetEntry>.Of(state.Sheets, all => all.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).Select(s => new SheetEntry(s)));
        _packages = Prepared<Package, PackageEntry>.Of(state.Packages, all => all.Select(p => new PackageEntry(p)));
        _levels = Prepared<LevelInfo, LevelEntry>.Of(state.Levels, all => all.OrderBy(l => l.Metres).Select(l => new LevelEntry(l)));
        _elements = Prepared<Element, ElementEntry>.Of(state.Elements, all => ElementRules.Sort(all).Select(e => new ElementEntry(e)));
    }

    public IReadOnlyList<Suggestion> Read(int limit)
    {
        var body = CommandWords.Lex(_text).SkipWhile(t => t.Says(Fillers)).ToList();
        if (body.Count == 0 || body[0].Says(Refused)) return [];

        var verb = Intent.None;
        var at = -1;
        for (var i = 0; i < body.Count && at < 0; i++) if (VerbOf(body[i], i == 0) is var intent and not Intent.None) { verb = intent; at = i; }
        var rest = body.Where((_, i) => i != at).ToList();
        if (verb.HasFlag(Intent.Export)) verb = ExportOrIssue(body[at], rest);

        if (at <= 0 && (verb == Intent.None || (verb & (Intent.Set | Intent.Open)) != 0)) ReadFields(rest, verb);
        rest = OrdinalNumbers(rest);
        if (rest.Count == 0) { Alone(verb); return Finish(limit); }

        // "راجع 04" asks to see the sheet, "راجع المشروع" to audit the project.
        if (verb == Intent.Audit && !rest.All(t => t.Is(Project)) && StationsNamed(rest).All(s => s.Station != Station.Audit)) verb = Intent.Open;
        if (at < 0 && body.Count == 1) { Alone(Begun(body[0].Norm)); if (_found.Count > 0) return Finish(limit); }

        var words = rest;
        if (verb == Intent.None || (verb & (Intent.Set | Intent.Open)) != 0)
        {
            var status = FindStatus(rest, out words);
            if (status is { } state && !_denied && !verb.HasFlag(Intent.Open))
            {
                if (ReadStatus(words, state)) return Finish(limit);
                words = rest;
            }
        }
        _denied |= words.Any(t => t.Says(Negations));

        if (!_denied)
        {
            if (verb == Intent.None || (verb & (Intent.Set | Intent.Raise | Intent.Lower)) != 0) ReadLevelEdit(words, verb);
            if (verb.HasFlag(Intent.Add)) ReadNewLevel(words);
            if (verb == Intent.Apply || !verb.HasFlag(Intent.Open) && words.Any(t => t.Is(TemplateWord))) ReadViewTemplate(words);
        }
        if (verb == Intent.None || (verb & (Intent.Export | Intent.Issue)) != 0) ReadPackages(words, verb);
        if (verb == Intent.None || verb.HasFlag(Intent.Draw)) ReadElements(words);
        if (verb == Intent.None || verb.HasFlag(Intent.Open)) ReadPlaces(words);
        if (verb == Intent.Audit || verb == Intent.None && StationsNamed(rest).Any(s => s.Station == Station.Audit && s.Score > 0.9)) AddAudit(1);
        // "اعرض W-01": there is nothing to open, but the element can be drawn.
        if (_found.Count == 0 && verb == Intent.Open && words.Any(t => t.Kind == TokenKind.Code)) ReadElements(words);
        return Finish(limit);
    }

    /// <summary>The delivery name without its order number: "02 - تسليم العميل" is said "تسليم العميل".</summary>
    public static string ShortName(string name)
    {
        var words = name.TrimStart("0123456789٠١٢٣٤٥٦٧٨٩ -–—._".ToCharArray()).Trim();
        return words.Length == 0 ? name.Trim() : words;
    }

    private static string CompactOf(string code) => new(CommandWords.Normalize(code).Where(c => char.IsLetterOrDigit(c) || c == '.').ToArray());

    private static List<Token> Content(IEnumerable<Token> tokens) => tokens.Where(t => !t.Says(Connectors)).ToList();

    private static string Count(int sheets) => sheets switch { 1 => "لوحة واحدة", 2 => "لوحتان", >= 3 and <= 10 => $"{sheets} لوحات", _ => $"{sheets} لوحة" };

    private void Add(double score, Suggestion suggestion) => _found.Add((score, suggestion));

    private void AddAudit(double score) => Add(score, new(CommandKind.Audit, "افحص مطابقة المشروع", "الأكواد والحالات والمناسيب والهوية", station: Station.Audit));

    private static Suggestion GoTo(Station station, string detail = "", string key = "") =>
        new(CommandKind.GoTo, "افتح " + Stations.First(s => s.Station == station).Title, detail, key, station: station);

    private IReadOnlyList<Suggestion> Finish(int limit)
    {
        if (_found.Count == 0) return _hint is null ? [] : [_hint];
        var best = _found.Max(f => f.Score);
        return _found.Where(f => f.Score >= best * Close).OrderByDescending(f => f.Score).Select(f => f.Suggestion)
            .GroupBy(s => (s.Kind, s.Key, s.Metres, s.SheetState, s.Text, s.Station, s.Keys.Count)).Select(g => g.First()).Take(limit).ToList();
    }

    /// <summary>
    /// "أصدر" is a formal issue and "صدّر" only makes a PDF, one letter apart. The hamza decides; without it both are
    /// offered, the harmless one first.
    /// </summary>
    private Intent ExportOrIssue(Token verb, List<Token> rest)
    {
        if (rest.Any(t => t.Norm == "pdf")) return Intent.Export;
        var formal = rest.Any(t => t.Norm is "رسمي" or "رسميا");
        var typed = _text.Substring(verb.Start, verb.End - verb.Start);
        if (formal || verb.Norm == "اصدار") return Intent.Issue;
        if (verb.Norm is not ("اصدر" or "اصد" or "سلم" or "نسلم") && !verb.Norm.StartsWith("اصدر", StringComparison.Ordinal)) return Intent.Export;
        var hamza = typed[0] == 'أ' || typed.Length > 1 && typed[1] == '\u0654';
        return hamza && typed.IndexOf('\u0651') < 0 ? Intent.Issue : Intent.Export | Intent.Issue;
    }

    /// <summary>"الدور 1" is said for "الدور الأول", unless the project itself numbers its storeys.</summary>
    private List<Token> OrdinalNumbers(List<Token> tokens)
    {
        if (_levels.Any(l => l.Words.Any(w => w[0] is >= '0' and <= '9'))) return tokens;
        return tokens.Select((t, i) => i > 0 && t is { Kind: TokenKind.Number, IsWhole: true, Value: >= 1 and <= 10 } && tokens[i - 1].Is(StoreyWord) && !(i + 1 < tokens.Count && Units.ContainsKey(tokens[i + 1].Norm))
            ? new Token { Start = t.Start, End = t.End, Norm = OrdinalWords[(int)t.Value - 1], Forms = [OrdinalWords[(int)t.Value - 1]] } : t).ToList();
    }

    /// <summary>A verb with nothing after it: the likeliest things it is about.</summary>
    private void Alone(Intent verb)
    {
        if (verb.HasFlag(Intent.Export)) verb = ExportOrIssue(CommandWords.Lex(_text).First(t => !t.Says(Fillers)), []);
        if (verb.HasFlag(Intent.Open) && new WorkPlan(_state.Sheets).Next is { } next) AddSheet(1, _sheets.First(s => s.Sheet == next), "التالية في الخطة");
        if (verb.HasFlag(Intent.Draw))
            foreach (var element in ElementRules.Offer(ElementRules.Sort(_state.Elements), ViewRules.StageOf(_state.ViewRole), false, null).Where(e => ViewRules.Accepts(_state.ViewRole, e.IsDetail)).Take(6)) AddElement(1, element);
        if ((verb & (Intent.Export | Intent.Issue)) != 0) ReadPackages([], verb);
        if (verb == Intent.Apply) ReadViewTemplate([]);
        if (verb == Intent.Audit) AddAudit(1);
        if ((verb & (Intent.Raise | Intent.Lower | Intent.Add)) != 0) HintLevel("");
    }

    // ---- Places: sheets, plans, stations ----

    private void ReadPlaces(List<Token> tokens)
    {
        if (tokens.Any(t => t.Says(NextOne)) && new WorkPlan(_state.Sheets).Next is { } next) { AddSheet(1.1, _sheets.First(s => s.Sheet == next), "التالية في الخطة"); return; }
        var sheets = SheetsNamed(tokens, false);
        foreach (var (sheet, score) in sheets) AddSheet(score + Main(sheet), sheet);
        var best = sheets.Count == 0 ? 0 : sheets.Max(s => s.Score);

        var saysPlan = tokens.Any(t => t.Is(PlanWord));
        // When the plan of that storey is on a sheet, the sheet is what was asked for.
        if (!(saysPlan && best > 0.95))
            foreach (var (level, score) in LevelsNamed(tokens, PlanWords))
                Add(score + (saysPlan ? 0 : 0.06), new(CommandKind.OpenPlan, $"افتح مسقط {level.Name}", $"منسوبه {Metres(level.Metres)} م", level.Key));

        foreach (var (station, score) in StationsNamed(tokens)) if (station != Station.Audit || best > 0) Add(score, GoTo(station));
        if (_found.Count == 0 && StationsNamed(tokens).Any(s => s.Station == Station.Audit)) AddAudit(1);
        if (_found.Count == 0 && tokens.Any(t => t.Is(SheetWord)) && tokens.Any(t => t.Is(Done))) _hint = GoTo(Station.Sheets);
    }

    private void AddSheet(double score, SheetEntry sheet, string note = "")
    {
        var package = _packages.Where(p => p.Keys.Contains(sheet.Sheet.Key)).OrderBy(p => p.Package.SheetKeys.Count).FirstOrDefault();
        string[] parts = [note, package is null ? "" : ShortName(package.Package.Name), sheet.Sheet.StatusText];
        Add(score, new(CommandKind.OpenSheet, "افتح " + sheet.Title, string.Join(" · ", parts.Where(p => p.Length > 0)), sheet.Sheet.Key));
    }

    /// <summary>
    /// The sheets the words name. Within one set an exact name excludes the longer names around it: "مسقط الدور الأول" is
    /// not also "مسقط الأثاث الدور الأول", but the same drawing in another set stays a choice.
    /// </summary>
    private List<(SheetEntry Sheet, double Score)> SheetsNamed(List<Token> tokens, bool strict) =>
        _sheets.Select(s => (Sheet: s, Score: Score(tokens, s, strict))).Where(s => s.Score > 0).GroupBy(s => s.Sheet.Series)
            .SelectMany(set => set.Any(s => s.Score >= Exact) ? set.Where(s => s.Score >= Exact) : set).ToList();

    /// <summary>
    /// How well the words name the sheet, 0 when they do not. The name counts most; the stage and the delivery sets holding
    /// the sheet settle which of several equal names is meant ("الواجهة الشمالية التنفيذية").
    /// </summary>
    private double Score(List<Token> tokens, SheetEntry sheet, bool strict)
    {
        int asked = 0, unknown = 0;
        double sum = 0;
        bool named = false, pointed = false, byNumber = false;
        var used = new HashSet<int>();
        foreach (var t in Content(tokens))
        {
            var match = Reference(t, sheet);
            byNumber |= match >= 1;
            var word = -1;
            for (var i = 0; i < sheet.Words.Length; i++) if (CommandWords.Match(t, sheet.Words[i]) is var m && m > match) { match = m; word = i; }
            var least = strict ? Sure : 0.5;
            var own = match >= least;
            if (!own)
            {
                if (_packages.Any(p => p.IsNamedBy(t) && p.Keys.Contains(sheet.Sheet.Key))) match = 0.9;
                else if (sheet.Stage.Length > 0) match = 0.9 * sheet.Stage.Max(w => CommandWords.Match(t, w));
            }
            if (t.Is(SheetWords) && match < 0.9) continue;
            asked++;
            if (match < least)
            {
                if (strict || t.Kind != TokenKind.Word) return 0;
                if (_packages.Any(p => p.IsNamedBy(t))) sum += 0.1; else unknown++;
                continue;
            }
            sum += match;
            named |= own;
            pointed |= !t.Is(Generic);
            if (word >= 0) used.Add(word);
        }
        if (asked == 0 || sum == 0 || strict && !(named && pointed)) return 0;
        if (unknown > 0 && (unknown * 3 > asked || !pointed)) return 0;
        return (0.9 * sum / asked + (byNumber ? 0.1 : sheet.Words.Length == 0 ? 0 : 0.1 * used.Count / sheet.Words.Length)) * (named ? 1 : 0.6);
    }

    /// <summary>Between equal names the plain numbers are the main set, before the municipality and construction copies.</summary>
    private static double Main(SheetEntry sheet) => sheet.Series.Length == 0 ? 0.04 : 0;

    private static double Reference(Token t, SheetEntry sheet)
    {
        if (t.Kind == TokenKind.Word) return t.IsLatin && sheet.Compact.StartsWith(t.Norm, StringComparison.Ordinal) ? 0.6 : 0;
        if (t.Canon == sheet.Canon) return 1;
        if (t.Kind == TokenKind.Number && !t.IsWhole) return 0;
        var digits = sheet.Compact.TrimStart("abcdefghijklmnopqrstuvwxyz".ToCharArray());
        if (t.Kind == TokenKind.Number && digits.Length < sheet.Compact.Length && CommandWords.Canon(digits) == t.Canon) return 0.85;
        return sheet.Compact.StartsWith(t.Compact, StringComparison.Ordinal) ? 0.6 : t.Compact.Length >= 2 && digits.StartsWith(t.Compact, StringComparison.Ordinal) ? 0.55 : 0;
    }

    private static IEnumerable<(Station Station, double Score)> StationsNamed(List<Token> tokens)
    {
        var asked = Content(tokens).Where(t => !t.Is(StationWords)).ToList();
        if (asked.Count == 0 || asked.Any(t => t.Kind != TokenKind.Word)) return [];
        // Compared without the dictionary: "اللوحات" is the station, "اللوحة" is one sheet.
        static double Like(Token t, string word) => CommandWords.Bare(t.Norm) is var bare && bare == word ? 1 : bare.Length >= 3 && word.StartsWith(bare, StringComparison.Ordinal) ? 0.5 + 0.4 * bare.Length / word.Length : 0;
        return StationNames.Where(n => n.Words.Length >= asked.Count && asked.All(t => n.Words.Any(w => Like(t, w) > 0)))
            .Select(n => (n.Station, Score: 0.88 * asked.Average(t => n.Words.Max(w => Like(t, w))) + 0.1 * asked.Count / n.Words.Length))
            .GroupBy(n => n.Station).Select(g => (g.Key, g.Max(n => n.Score)));
    }

    // ---- Elements, packages, view templates ----

    private void ReadElements(List<Token> tokens)
    {
        var asked = Content(tokens);
        // "حط جدار خارجي في الدور الأول": where to draw is the open view, only the element is looked up.
        var place = tokens.FindIndex(t => t.Norm == "في");
        if (place > 0) asked = Content(tokens.Take(place));
        foreach (var entry in _elements)
        {
            string[] name = entry.Name, type = entry.Type;
            var canon = entry.Canon;
            int count = 0, unknown = 0, covered = 0;
            double sum = 0;
            bool pointed = false, named = false;
            foreach (var t in asked)
            {
                var own = name.Length == 0 ? 0 : name.Max(w => CommandWords.Match(t, w));
                var match = Math.Max(own, type.Length == 0 ? 0 : type.Max(w => CommandWords.Match(t, w)));
                if (t.Kind != TokenKind.Number && t.Canon == canon) match = 1;
                else if ((t.Kind == TokenKind.Code || t.IsLatin) && canon.StartsWith(t.Canon, StringComparison.Ordinal)) match = Math.Max(match, 0.6);
                if (t.Is(DrawWords) && match < 0.9) continue;
                count++;
                if (match < 0.5) { if (t.Kind != TokenKind.Word) { count = 0; break; } unknown++; continue; }
                sum += match;
                pointed |= !t.Is(Generic);
                named |= t.Kind != TokenKind.Number;
                if (own >= 0.5) covered++;
            }
            if (count == 0 || !named || unknown > 0 && (unknown * 3 > count || !pointed)) continue;
            AddElement(0.9 * sum / count + (name.Length == 0 ? 0 : 0.1 * Math.Min(1, (double)covered / name.Length)) + 0.06, entry.Element);
        }
    }

    private void AddElement(double score, Element element)
    {
        var fits = _state.ViewRole == ViewRole.None || ViewRules.Accepts(_state.ViewRole, element.IsDetail);
        Add(score, new(CommandKind.Draw, $"ارسم {element.Title}", fits ? element.Code : $"{element.Code} · لا يُرسم في المنظر المفتوح", element.Key));
    }

    private void ReadPackages(List<Token> tokens, Intent verb)
    {
        var asked = Content(tokens);
        // "صدّر" or "صدّر اللوحات" does not say which set, so every set is a choice.
        var any = verb != Intent.None && asked.All(t => t.Is(PackageWords) && !_packages.Any(p => p.Words.Any(w => !(t.Is(SheetWord) || t.Is(Generic)) && CommandWords.Match(t, w) >= 0.9)));
        foreach (var entry in _packages)
        {
            double sum = 0;
            var count = 0;
            var named = false;
            foreach (var t in asked)
            {
                var match = entry.Words.Length == 0 ? 0 : entry.Words.Max(w => CommandWords.Match(t, w));
                if (match < 0.5 && t.Is(PackageWords)) continue;
                count++;
                if (match < 0.5) { count = 0; break; }
                sum += match;
                named |= t.Kind == TokenKind.Word && !t.Is(Generic) || verb != Intent.None && t.Kind == TokenKind.Number;
            }
            if (!any && (count == 0 || !named)) continue;
            var cover = any ? 0 : Math.Min(1, (double)count / entry.Words.Count(w => !char.IsDigit(w[0])));
            var score = any ? 0.9 : 0.9 * sum / count + 0.1 * cover;
            // The complete name of a set outweighs a sheet that mentions it, such as its cover.
            if (verb == Intent.None) score += cover >= 1 && count > 1 ? 0.3 : 0;
            var package = entry.Package;
            if (package.SheetKeys.Count == 0) { _hint = GoTo(Station.Output, $"لا لوحات في «{ShortName(package.Name)}»"); continue; }
            var open = package.Unfinished(_state.Sheets).Count;
            var detail = Count(package.SheetKeys.Count) + (open == 0 ? " · كلها مكتملة" : $" · غير المكتمل: {open}");
            if (verb == Intent.None || verb.HasFlag(Intent.Export)) Add(score, new(CommandKind.Export, $"صدّر PDF: {ShortName(package.Name)}", detail, package.Name));
            if (verb.HasFlag(Intent.Issue) && !_denied) Add(score - (verb.HasFlag(Intent.Export) ? 0.05 : 0), new(CommandKind.Issue, $"أصدر رسميًا: {ShortName(package.Name)}", detail, package.Name));
        }
        if (verb != Intent.None && _hint is null) _hint = GoTo(Station.Output, "اختر مجموعة التسليم");
    }

    private void ReadViewTemplate(List<Token> tokens)
    {
        var asked = Content(tokens);
        foreach (var template in _state.ViewTemplates)
        {
            var words = CommandWords.NameWords(template.Name);
            double sum = 0;
            var count = 0;
            var fits = true;
            foreach (var t in asked)
            {
                var match = words.Length == 0 ? 0 : words.Max(w => CommandWords.Match(t, w));
                if (match < 0.5 && t.Is(TemplateWords)) continue;
                if (match < 0.5) { fits = false; break; }
                count++;
                sum += match;
            }
            if (!fits) continue;
            if (template.IsCurrent) { if (count > 0) _hint = GoTo(Station.Output, $"«{template.Name}» مطبّق على المنظر المفتوح"); continue; }
            Add(count == 0 ? 0.85 : 0.95 * sum / count + 0.1 * count / words.Length, new(CommandKind.ApplyViewTemplate, $"طبّق قالب «{template.Name}»", _state.ViewName.Length > 0 ? $"على {_state.ViewName}" : "على المنظر المفتوح", template.Key));
        }
    }

    // ---- Project data ----

    /// <summary>"رقم القطعة 123": the label must open the sentence, and what follows it is kept exactly as typed.</summary>
    private void ReadFields(List<Token> tokens, Intent verb)
    {
        if (tokens.Count == 0) return;
        foreach (var field in _state.Fields)
        {
            if (FieldRules.GroupOf(field.Name) is not { } group) continue;
            var label = CommandWords.NameWords(field.Label);
            var owner = CommandWords.NameWords(group)[0];
            if (label.Length == 0) continue;
            var used = new bool[label.Length];
            var ownerSaid = label.Contains(owner);
            double sum = 0;
            var next = 0;
            for (; next < tokens.Count; next++)
            {
                var word = -1;
                double match = 0;
                for (var i = 0; i < label.Length; i++) if (!used[i] && CommandWords.Match(tokens[next], label[i]) is var m && m >= Sure && m > match) { match = m; word = i; }
                if (word >= 0) { used[word] = true; sum += match; }
                else if (!ownerSaid && CommandWords.Match(tokens[next], owner) >= 0.9) ownerSaid = true;
                else break;
            }
            if (used.Contains(false)) continue;

            var score = 0.98 * sum / label.Length + (label.Contains(owner) || !ownerSaid ? 0 : 0.03);
            var place = new Suggestion(CommandKind.GoTo, $"افتح خانة «{field.Label}»", field.IsMissing ? "فارغة" : $"الآن: {field.Value.Trim()}", field.Key, station: Station.Client);
            var from = tokens[next - 1].End;
            var joined = next < tokens.Count && (tokens[next].Says(Toward) || tokens[next].Norm is "هو" or "هي");
            if (joined) from = tokens[next].End;
            var value = _text.Substring(from).Trim().TrimStart(':', '=', '«', '"').TrimEnd('»', '"').Trim();
            if (value.Length == 0 || value == field.Value.Trim()) { Add(score, place); continue; }
            if (verb.HasFlag(Intent.Open)) continue;
            // One common word such as "المساحة" is only probably a label; "اسم العميل" or a colon is certain.
            var certain = label.Length > 1 || joined || _text.IndexOfAny([':', '='], tokens[next - 1].End) == tokens[next - 1].End;
            Add(score + (certain ? 0.08 : -0.1), new(CommandKind.SetField, $"{field.Label}: {value}", field.IsMissing ? "الخانة فارغة الآن" : $"بدلًا من: {field.Value.Trim()}", field.Key, station: Station.Client, text: value));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using static Qareen.Core.CommandVocabulary;

namespace Qareen.Core;

/// <summary>Sentences about the state of sheets: "04 مكتملة", "كل المساقط للمراجعة إلا 05".</summary>
internal sealed partial class CommandReader
{
    /// <summary>The one status the sentence states, and the words left for the sheets.</summary>
    private SheetState? FindStatus(List<Token> tokens, out List<Token> left)
    {
        var states = new HashSet<SheetState>();
        left = [];
        for (var i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            var next = i + 1 < tokens.Count ? tokens[i + 1] : null;
            var defined = t.Norm.StartsWith("ال", StringComparison.Ordinal);
            if (next != null && t.Says(Under) && (next.Is(Review) || next.Is(Work) && t.Norm is not ("في" or "الي"))) { states.Add(next.Is(Review) ? SheetState.InReview : SheetState.InProgress); i++; }
            else if (next != null && t.Norm is "لم" or "ما" && next!.Says(NotBegun)) { states.Add(SheetState.NotStarted); i++; }
            else if (next != null && t.Says(Negations) && (next.Is(Done) || next.Is(Review))) { _denied = true; i++; }
            else if (t.Says(NotBegunYet)) states.Add(SheetState.NotStarted);
            // "المكتملة" describes sheets, "مكتملة" states something about them.
            else if (!defined && t.Is(Review)) states.Add(SheetState.InReview);
            else if (!defined && t.Is(Done)) states.Add(SheetState.Done);
            else if (t.Is(Started)) states.Add(SheetState.InProgress);
            else if (next is null && t.Norm is "قيد" or "جاري") states.Add(SheetState.InProgress);
            else if (next is null && t.Norm.Length >= 3 && "مكتمله".StartsWith(t.Norm, StringComparison.Ordinal)) states.Add(SheetState.Done);
            else if (next is null && t.Norm.Length >= 5 && "للمراجعه".StartsWith(t.Norm, StringComparison.Ordinal)) states.Add(SheetState.InReview);
            else left.Add(t);
        }
        // Two statuses are two sentences; guessing which belongs to which sheet would be wrong.
        if (states.Count > 1) _denied = true;
        return states.Count == 1 ? states.First() : null;
    }

    /// <summary>True when the sentence was about sheet status, even if only a hint came of it.</summary>
    private bool ReadStatus(List<Token> tokens, SheetState state)
    {
        var split = tokens.FindIndex(t => t.Says(Exceptions));
        IReadOnlyList<SheetEntry> spared = [];
        if (split >= 0)
        {
            var named = SheetsListed(tokens.Skip(split + 1).ToList());
            if (named is null) return NameTheSheet();
            spared = named;
            tokens = tokens.Take(split > 0 && tokens[split - 1].Norm == "ما" ? split - 1 : split).ToList();
        }
        if (tokens.Any(t => t.Says(Negations))) return NameTheSheet();

        var every = tokens.Any(t => t.Is(Everything));
        var words = Content(tokens).Where(t => !t.Is(Everything)).ToList();
        var names = words.Where(t => !t.Is(SheetWords)).ToList();
        var before = _found.Count;

        if (names.Count > 0 && names.All(t => t.Says(ThisOne)) || names.Count == 0 && !every && words.Any(t => t.Is(SheetWord)))
        {
            if (_sheets.FirstOrDefault(s => s.Sheet.Key == _state.OpenSheetKey) is { } open) AddStatus(1.1, [open], open.Title, state);
        }
        else if (names.Count > 0 && names.All(t => t.Kind != TokenKind.Word))
        {
            if (names.Count == 1 && !every) foreach (var sheet in Referred(names[0])) AddStatus(1.1, [sheet], sheet.Title, state);
            else if (SheetsListed(tokens.Where(t => !t.Is(SheetWords)).ToList()) is { } list) AddStatus(1.1, list.Except(spared).ToList(), string.Join("، ", list.Except(spared).Select(s => s.Sheet.Number)), state);
        }
        else
        {
            if (Group(names, every && (names.Count > 0 || words.Count > 0 || tokens.Any(t => t.Norm is "الكل"))) is { Count: > 0 } group)
                AddStatus(1.1, group.Except(spared).ToList(), "كل " + (names.Count == 0 ? "اللوحات" : _text.Substring(names[0].Start, names[names.Count - 1].End - names[0].Start)), state);
            if (!every && spared.Count == 0 && names.Count > 0) foreach (var (sheet, score) in SheetsNamed(names, true)) AddStatus(score + Main(sheet), [sheet], sheet.Title, state);
        }
        return _found.Count > before || _hint != null || names.Count == 0 && NameTheSheet();
    }

    private bool NameTheSheet()
    {
        _hint ??= GoTo(Station.Sheets, _sheets.Count == 0 ? "" : $"اذكر رقم اللوحة، مثل: {_sheets[_sheets.Count / 2].Sheet.Number} مكتملة");
        return true;
    }

    private void AddStatus(double score, IReadOnlyList<SheetEntry> sheets, string title, SheetState state)
    {
        var changing = sheets.Where(s => s.Sheet.State != state).ToList();
        var name = SheetStates.Name(state);
        if (sheets.Count == 0) return;
        if (changing.Count == 0) { _hint = GoTo(Station.Sheets, sheets.Count == 1 ? $"{title}: حالتها «{name}» من قبل" : $"حالتها كلها «{name}» من قبل"); return; }
        string detail;
        if (sheets.Count == 1) detail = $"الآن: {changing[0].Sheet.StatusText}";
        else
        {
            var unknown = changing.Where(s => s.Sheet.State is null).ToList();
            detail = Count(changing.Count) + (changing.Count < sheets.Count ? $"، والباقي «{name}» من قبل" : "") + (unknown.Count == 0 ? "" : $" · تُستبدل حالة خاصة في {string.Join("، ", unknown.Take(4).Select(s => s.Sheet.Number))}");
        }
        Add(score, new(CommandKind.SetStatus, $"{title}: {name}", detail, changing.Count == 1 ? changing[0].Sheet.Key : "", changing.Select(s => s.Sheet.Key).ToList(), state: state));
    }

    private List<SheetEntry> Referred(Token t)
    {
        var exact = _sheets.Where(s => Reference(t, s) >= 1).ToList();
        return exact.Count > 0 ? exact : _sheets.Where(s => Reference(t, s) >= 0.8).ToList();
    }

    /// <summary>"04 و05"، "من 04 إلى 08"، "04-08". Null unless every reference is one certain sheet.</summary>
    private List<SheetEntry>? SheetsListed(List<Token> tokens)
    {
        int Place(SheetEntry sheet) => _sheets.TakeWhile(s => s != sheet).Count();
        var list = new List<SheetEntry>();
        var range = false;
        foreach (var t in tokens)
        {
            if (t.Says(Until)) { range = list.Count > 0; continue; }
            if (t.Says(Connectors)) continue;
            if (t.Kind == TokenKind.Word || Referred(t) is not { Count: 1 } one) return null;
            if (!range && !(t.AfterDash && list.Count > 0)) { list.Add(one[0]); continue; }
            int from = Place(list[list.Count - 1]), to = Place(one[0]);
            if (to <= from || _sheets[from].Series != _sheets[to].Series) return null;
            list.AddRange(_sheets.Skip(from + 1).Take(to - from));
            range = false;
        }
        return list.Count == 0 ? null : list.Distinct().ToList();
    }

    /// <summary>The sheets of a stage or delivery set. Without "كل" only the full stage title is a group ("المساقط مكتملة").</summary>
    private List<SheetEntry>? Group(List<Token> names, bool every)
    {
        if (names.Count == 0) return every ? _sheets.Where(s => !s.Sheet.Stage.IsNone).ToList() : null;
        if (!every)
        {
            var typed = names.Select(t => CommandWords.Bare(t.Norm)).ToList();
            return _sheets.Where(s => !s.Sheet.Stage.IsNone && CommandWords.Normalize(s.Sheet.Stage.Title).Split([' '], StringSplitOptions.RemoveEmptyEntries).Select(CommandWords.Bare).SequenceEqual(typed)).ToList();
        }
        var left = _sheets.Where(s => !s.Sheet.Stage.IsNone).ToList();
        foreach (var t in names)
        {
            if (t.Kind != TokenKind.Word) return null;
            bool Says(string word) => CommandWords.Match(t, word) >= 0.9;
            var byStage = left.Where(s => s.Stage.Any(Says)).ToList();
            var keys = new HashSet<string>(_packages.Where(p => p.IsNamedBy(t)).SelectMany(p => p.Package.SheetKeys));
            left = byStage.Count > 0 ? byStage : keys.Count > 0 ? left.Where(s => keys.Contains(s.Sheet.Key)).ToList() : left.Where(s => s.Words.Any(Says)).ToList();
        }
        return left;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using static Qareen.Core.CommandVocabulary;

namespace Qareen.Core;

/// <summary>Sentences about levels. What cannot be saved is explained, never offered.</summary>
internal sealed partial class CommandReader
{
    private sealed class Quantity
    {
        public int From { get; set; }
        public int To { get; set; }
        public double Value { get; set; }
        public double? Unit { get; set; }
        public bool IsWhole { get; set; }

        /// <summary>As an elevation: 420 without a unit can only be centimetres.</summary>
        public double Elevation => Value * (Unit ?? (IsWhole && Math.Abs(Value) >= 100 ? 0.01 : 1));

        /// <summary>As a distance to move: 20 without a unit can only be centimetres.</summary>
        public double Distance => Value * (Unit ?? (IsWhole && Math.Abs(Value) >= 5 ? 0.01 : 1));
    }

    private static string Metres(double metres) => metres < 0 ? $"\u200E{LevelRules.WriteMetres(metres)}\u200E" : LevelRules.WriteMetres(metres);

    private void HintLevel(string problem)
    {
        var example = _levels.Count == 0 ? "" : $"مثل: ارفع {_levels[_levels.Count / 2].Level.Name} 20 سم";
        _hint ??= GoTo(Station.Levels, problem.Length > 0 ? problem : example);
    }

    private static List<Quantity> Quantities(List<Token> t)
    {
        var found = new List<Quantity>();
        Token? At(int i) => i < t.Count ? t[i] : null;
        for (var i = 0; i < t.Count; i++)
        {
            var q = new Quantity { From = i, To = i + 1 };
            if (t[i].Kind == TokenKind.Number) { q.Value = t[i].Value; q.IsWhole = t[i].IsWhole; }
            else if (t[i].Norm is "متر" or "مترين") { q.Value = t[i].Norm == "متر" ? 1 : 2; q.Unit = 1; }
            else if (t[i].Kind == TokenKind.Word && SpokenNumbers.TryGetValue(t[i].Norm, out var spoken))
            {
                q.Value = spoken;
                if (At(i + 1) is { } tens && tens.Norm[0] == 'و' && SpokenNumbers.TryGetValue(tens.Norm.Substring(1), out var more)) { q.Value += more; q.To++; }
                if (At(q.To) is not { } named || !Units.ContainsKey(named.Norm)) continue;
            }
            else continue;

            if (q.Unit is null && At(q.To) is { } unit && Units.TryGetValue(unit.Norm, out var metres)) { q.Unit = metres; q.To++; }
            if (At(q.To)?.Norm is "ونص" or "ونصف" or "وربع" && q.Unit is null or 1)
            {
                q.Value += t[q.To].Norm == "وربع" ? 0.25 : 0.5;
                q.IsWhole = false;
                q.To++;
                if (q.Unit is null && At(q.To) is { } late && Units.TryGetValue(late.Norm, out metres)) { q.Unit = metres; q.To++; }
            }
            // "4 متر و20 سم"
            else if (q.Unit == 1 && At(q.To)?.Norm == "و" && At(q.To + 1) is { Kind: TokenKind.Number } part && At(q.To + 2) is { } small && Units.TryGetValue(small.Norm, out metres) && metres < 1) { q.Value += part.Value * metres; q.To += 3; }
            if (i > 0 && t[i - 1].Norm is "سالب" or "ناقص") { q.Value = -Math.Abs(q.Value); q.From--; }
            found.Add(q);
            i = q.To - 1;
        }
        return found;
    }

    /// <summary>Levels every word points to; several only when the words fit several equally.</summary>
    private List<(LevelInfo Level, double Score)> LevelsNamed(IEnumerable<Token> tokens, HashSet<string> helping)
    {
        var asked = Content(tokens);
        var found = new List<(LevelInfo Level, double Score)>();
        foreach (var (level, words) in _levels)
        {
            double sum = 0;
            var count = 0;
            var fits = words.Length > 0;
            foreach (var t in asked)
            {
                var match = words.Length == 0 ? 0 : words.Max(w => CommandWords.Match(t, w));
                if (t.Is(helping) && match < 0.9) continue;
                if (match < Sure) { fits = false; break; }
                // A helping word that is also in the name supports the match but does not name the level alone.
                if (!t.Is(helping)) count++;
                sum += t.Is(helping) ? 0 : match;
            }
            if (fits && count > 0) found.Add((level, 0.9 * sum / count + 0.1 * Math.Min(1, (double)count / words.Length)));
        }
        var best = found.Count == 0 ? 0 : found.Max(f => f.Score);
        return found.Where(f => f.Score >= best * 0.9).ToList();
    }

    private void ReadLevelEdit(List<Token> tokens, Intent verb)
    {
        var moves = (verb & (Intent.Raise | Intent.Lower)) != 0;
        var quantities = Quantities(tokens);
        // A level whose own name holds a number is named, not measured.
        if (verb == Intent.None && _levels.Any(l => l.Words.Any(w => char.IsDigit(w[0])) && Content(tokens).All(t => l.Words.Any(w => CommandWords.Match(t, w) >= 0.9)))) return;
        if (quantities.Count == 0)
        {
            if (moves && !verb.HasFlag(Intent.Open) || verb == Intent.Set && LevelsNamed(tokens, LevelWords).Count > 0) HintLevel("");
            return;
        }

        var q = quantities[quantities.Count - 1];
        var target = tokens.Where((_, i) => i < q.From || i >= q.To).ToList();
        double? stated = null;
        if (quantities.Count > 1 && quantities[0] is { From: > 0 } was && tokens[was.From - 1].Norm == "من") { stated = was.Elevation; target = target.Except(tokens.Skip(was.From).Take(was.To - was.From)).ToList(); }
        var levels = LevelsNamed(target, LevelWords);
        if (levels.Count == 0) { if (moves && !verb.HasFlag(Intent.Open)) HintLevel("اذكر منسوبًا واحدًا باسمه"); return; }

        var link = q.From > 0 ? tokens[q.From - 1] : null;
        bool toward = link != null && link.Says(Toward), by = link != null && link.Says(By);
        var saysLevel = tokens.Any(t => t.Is(LevelWord));
        var saysHeight = !saysLevel && tokens.Any(t => t.Is(HeightWords));
        foreach (var (level, score) in levels)
        {
            var now = level.Metres;
            if (stated is { } expected && Math.Abs(expected - now) > 0.005) { HintLevel($"{level.Name} على {Metres(now)} م الآن"); continue; }
            var above = saysHeight && _levels.First(l => l.Level == level).Words.Any(StoreyWords.Contains) ? _levels.Where(l => l.Level.Metres > now).Select(l => l.Level).FirstOrDefault() : null;
            var storey = above is null ? "" : $"ارتفاع {level.Name}";

            if (moves)
            {
                var sign = verb.HasFlag(Intent.Raise) ? 1 : -1;
                if (toward) { Offer(CommandKind.SetLevelHeight, level, q.Elevation, score + 0.06, true); continue; }
                if (q.Value <= 0) { HintLevel(""); continue; }
                var distance = q.Distance;
                if (above != null) Offer(CommandKind.RaiseLevel, above, above.Metres + sign * distance, score + 0.08, true, storey, above.Metres + sign * distance - now);
                // "ارفع الدور الأول 4.60" names the elevation, "ارفع الدور الأول 0.60" the distance.
                // A bare storey-sized number can be either, so both are shown.
                var elevation = !by && (q.Unit is null or 1) && (sign * (q.Elevation - now) > 0 || q.Unit is null && distance > 1.5);
                if (elevation && Math.Abs(q.Elevation - now) < 0.3 * q.Elevation) Offer(CommandKind.SetLevelHeight, level, q.Elevation, score + 0.06, false);
                Offer(CommandKind.RaiseLevel, level, now + sign * distance, score + 0.05, q.Unit != null || by || distance < 1);
                continue;
            }
            if (by) { HintLevel(""); continue; }
            if (above != null && q.Elevation is > 1.5 and < 12) Offer(CommandKind.SetLevelHeight, above, now + q.Elevation, score + 0.08, false, storey, q.Elevation);
            Offer(CommandKind.SetLevelHeight, level, q.Elevation, score + 0.06, toward || saysLevel);
        }
    }

    /// <summary>Offers a level edit that can be saved. Passing another level is offered only when the sentence is explicit.</summary>
    private void Offer(CommandKind kind, LevelInfo level, double metres, double score, bool mayPass, string storey = "", double storeyHeight = 0)
    {
        metres = Math.Round(metres, 4);
        if (Math.Abs(metres) >= 1000) return;
        if (Math.Abs(metres - level.Metres) < 0.0005) { HintLevel($"{level.Name} على {Metres(metres)} م من قبل"); return; }
        var moved = _state.Levels.Select(l => l.Key == level.Key ? new LevelInfo(l.Key, l.Name, metres) : l).ToList();
        if (LevelRules.Problem(moved) is { } problem) { HintLevel(problem); return; }
        var passed = _state.Levels.Where(l => l.Key != level.Key && (l.Metres - level.Metres) * (l.Metres - metres) < 0).ToList();
        if (passed.Count > 0 && !mayPass) { HintLevel($"{Metres(metres)} م يتجاوز {passed[0].Name}. إن قصدته فاكتب: منسوب {level.Name} إلى {LevelRules.WriteMetres(metres)}"); return; }
        var detail = (passed.Count > 0 ? $"تنبيه: يتجاوز {string.Join(" و", passed.Take(2).Select(l => l.Name))}. " : "") + (storey.Length > 0 ? $"ليصبح {storey} {Metres(storeyHeight)} م. " : "") + Neighbours(level.Key, metres, true, storey.Length == 0);
        Add(score, new(kind, $"منسوب {Plain(level.Name)} من {Metres(level.Metres)} إلى {Metres(metres)} م", detail, level.Key, metres: metres));
    }

    /// <summary>"منسوب الحوش" already says it is a level.</summary>
    private static string Plain(string name) => name.StartsWith("منسوب ", StringComparison.Ordinal) ? name.Substring(6) : name;

    /// <summary>The storey heights this elevation leaves below and above it.</summary>
    private string Neighbours(string key, double metres, bool moving, bool fromBelow = true)
    {
        var others = _levels.Select(l => l.Level).Where(l => l.Key != key).ToList();
        var below = others.LastOrDefault(l => l.Metres < metres);
        var above = others.FirstOrDefault(l => l.Metres > metres);
        var parts = new List<string>();
        if (below != null && fromBelow) parts.Add($"من {below.Name} إليه {Metres(metres - below.Metres)} م");
        if (above != null) parts.Add($"ومنه إلى {above.Name} {Metres(above.Metres - metres)} م");
        if (above != null && moving) parts.Add("وما فوقه لا يتحرك");
        return parts.Count == 0 ? "" : string.Join("، ", parts).TrimStart('و');
    }

    private void ReadNewLevel(List<Token> tokens)
    {
        if (Content(tokens).FirstOrDefault() is not { } first || !(first.Is(NewLevelWords) || first.Says(CommandVocabulary.Called))) return;
        var quantities = Quantities(tokens);
        var q = quantities.LastOrDefault();
        var from = tokens.FindIndex(t => t.Says(CommandVocabulary.Called)) + 1;
        while (from < tokens.Count && (tokens[from].Says(Connectors) || tokens[from].Norm is "جديد" || tokens[from].Is(LevelWord))) from++;
        var to = from;
        bool Ends(int i) => i == q?.From || tokens[i].Says(Connectors) || tokens[i].Is(HeightWords) || tokens[i].Is(LevelWord) || tokens[i].Says(Above) || tokens[i].Says(Below) || tokens[i].Says(CommandVocabulary.Called) || tokens[i].Norm is "جديد" or "منسوبه";
        while (to < tokens.Count && !Ends(to)) to++;
        var name = NewName(tokens.Skip(from).Take(to - from).ToList());
        if (name.Length == 0) { HintLevel("اكتب اسم المنسوب الجديد وارتفاعه"); return; }
        if (q is null || quantities.Count > 1) { HintLevel($"اكتب الارتفاع أيضًا، مثل: أضف {name} بارتفاع 3.60"); return; }

        var after = tokens.Take(q.From).Skip(to).ToList();
        var link = q.From > 0 ? tokens[q.From - 1] : null;
        var height = tokens.Any(t => t.Is(HeightWords)) || after.Any(t => t.Says(By));
        var side = after.FindIndex(t => t.Says(Above) || t.Says(Below));
        var top = _levels.Count == 0 ? 0 : _levels[_levels.Count - 1].Level.Metres;
        if (side >= 0)
        {
            var named = LevelsNamed(after.Skip(side + 1).Where(t => !t.Is(HeightWords) && !t.Says(By)), LevelWords);
            if (named.Count != 1) { HintLevel("اذكر المنسوب الذي تقيس منه باسمه"); return; }
            OfferNew(name, named[0].Level.Metres + (after[side].Says(Below) ? -q.Distance : q.Distance), 1.1);
            return;
        }
        if (after.Any(t => !t.Says(Connectors) && !t.Says(By) && !t.Is(HeightWords) && !t.Is(LevelWord) && t.Norm is not "جديد")) { HintLevel(""); return; }
        if (height && !tokens.Any(t => t.Norm is "منسوبه" or "بمنسوب")) { if (q.Elevation > 0) OfferNew(name, top + q.Elevation, 1.1); else HintLevel(""); return; }
        if (link != null && link.Says(Toward) || q.Unit < 1 || q.Elevation <= 1.5 || q.Elevation > 7) { OfferNew(name, q.Elevation, 1.1); return; }
        // "أضف الدور الثاني 3.60" is a storey height; "أضف منسوب الجلسة 3.60" an elevation. Both are shown.
        var level = tokens.Any(t => t.Is(LevelWord));
        OfferNew(name, top + q.Elevation, level ? 1 : 1.1);
        OfferNew(name, q.Elevation, level ? 1.1 : 1);
    }

    /// <summary>The name as typed; "دور ثالث" and "الدور 3" become "الدور الثالث". A lone "دور" is not a name.</summary>
    private string NewName(List<Token> words)
    {
        if (words.Count == 0 || words.Count == 1 && words[0].Is(StoreyWord)) return "";
        var ordinal = words.Count == 2 && words[0].Is(StoreyWord) ? Array.IndexOf(OrdinalWords, words[1].Forms.FirstOrDefault() ?? "") : -1;
        return ordinal >= 0 ? "الدور " + Ordinals[ordinal] : _text.Substring(words[0].Start, words[words.Count - 1].End - words[0].Start).Trim();
    }

    private void OfferNew(string name, double metres, double score)
    {
        metres = Math.Round(metres, 4);
        if (Math.Abs(metres) >= 1000) return;
        if (LevelRules.Problem([.. _state.Levels, new LevelInfo("", name, metres)]) is { } problem) { HintLevel(problem); return; }
        Add(score, new(CommandKind.AddLevel, $"أضف {name} على منسوب {Metres(metres)} م", Neighbours("", metres, false), metres: metres, text: name));
    }
}

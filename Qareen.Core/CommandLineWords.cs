using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Qareen.Core;

internal enum TokenKind { Word, Number, Code }

/// <summary>One word, number or code of a sentence, with its place in the typed text.</summary>
internal sealed class Token
{
    public int Start { get; set; }
    public int End { get; set; }
    public TokenKind Kind { get; set; }

    /// <summary>The word as <see cref="CommandWords.Normalize"/> writes it.</summary>
    public string Norm { get; set; } = "";
    public bool IsLatin { get; set; }

    /// <summary>"a101", "04": what was typed, without separators.</summary>
    public string Compact { get; set; } = "";

    /// <summary>"a101", "4": without leading zeros, so 4 finds 04 and w1 finds W-01.</summary>
    public string Canon { get; set; } = "";
    public double Value { get; set; }
    public bool IsWhole { get; set; }
    public bool AfterDash { get; set; }

    /// <summary>The word in dictionary form, then readings without an attached preposition.</summary>
    public IReadOnlyList<string> Forms { get; set; } = [];

    /// <summary>Scores already worked out: the names of a project repeat the same few words.</summary>
    public Dictionary<string, double> Scores { get; } = new(StringComparer.Ordinal);

    /// <summary>One of these words, article and attached prepositions aside.</summary>
    public bool Is(HashSet<string> words) => Kind == TokenKind.Word && (words.Contains(Norm) || Forms.Any(words.Contains));

    /// <summary>One of these words exactly as typed.</summary>
    public bool Says(HashSet<string> words) => Kind == TokenKind.Word && words.Contains(Norm);
}

/// <summary>Reading and comparing Arabic words, independent of what the sentence asks for.</summary>
internal static class CommandWords
{
    /// <summary>Plurals and everyday synonyms brought to one word.</summary>
    private static readonly Dictionary<string, string> Lemmas = new[]
    {
        "مسقط مساقط بلان", "واجهه واجهات", "قطاع قطاعات مقطع مقاطع سكشن", "جدار جدران حيطان", "باب ابواب", "نافذه نوافذ شباك شبابيك", "تفصيل تفاصيل تفصيله تفصيلات",
        "جدول جداول", "لوحه لوحات لوح شيت شيتات", "مخطط مخططات", "منسوب مناسيب مستوي مستويات ليفل", "دور ادوار طابق طوابق", "سطح اسطح روف", "قبو بدروم", "بلاطه بلاطات", "ارضيه ارضيات",
        "عمود اعمده", "سقف اسقف", "قالب قوالب تمبلت تمبليت", "امانه بلديه",
    }.Select(line => line.Split(' ')).SelectMany(words => words.Skip(1), (words, word) => (word, words[0])).ToDictionary(p => p.word, p => p.Item2, StringComparer.Ordinal);

    private static readonly string[] Articles = ["وبال", "ولل", "وال", "بال", "فال", "كال", "لل", "ال"];

    /// <summary>One character for one character, so places in the result are places in the typed text.</summary>
    public static string Clean(string text)
    {
        var clean = new StringBuilder(text.Length);
        // Half a surrogate pair makes string.Normalize throw, and so do the non-characters.
        foreach (var c in text) clean.Append(char.IsSurrogate(c) || char.IsControl(c) || c >= '\uFFFE' || c is >= '\uFDD0' and <= '\uFDEF' ? ' ' : c);
        return clean.ToString();
    }

    public static List<Token> Lex(string text)
    {
        var tokens = new List<Token>();
        var dash = false;
        for (var i = 0; i < text.Length;)
        {
            if (IsDigit(text, i) || IsPoint(text[i]) && IsDigit(text, i + 1)) { i = ReadNumber(text, i, tokens, dash); dash = false; }
            else if (char.IsLetter(text[i])) { i = ReadWord(text, i, tokens, dash); dash = false; }
            else
            {
                if (text[i] == '=') tokens.Add(new Token { Start = i, End = i + 1, Norm = "=", Forms = ["="] });
                dash |= IsDash(text[i]);
                i++;
            }
        }
        return tokens;
    }

    private static bool IsDigit(string text, int i) => i < text.Length && CharUnicodeInfo.GetDecimalDigitValue(text[i]) >= 0;
    private static bool IsPoint(char c) => c is '.' or '٫';
    private static bool IsMinus(char c) => c is '-' or '\u2212';
    private static bool IsDash(char c) => IsMinus(c) || c is '–' or '—';
    private static bool IsInvisible(char c) => CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format;
    private static bool IsLatin(char c) => c < '\u0250';

    private static int ReadWord(string text, int start, List<Token> tokens, bool dash)
    {
        var end = start + 1;
        while (end < text.Length && (char.IsLetter(text[end]) && IsLatin(text[end]) == IsLatin(text[start]) || text[end] == '\u0640' || IsInvisible(text[end])
            || CharUnicodeInfo.GetUnicodeCategory(text[end]) == UnicodeCategory.NonSpacingMark)) end++;
        var norm = Normalize(text.Substring(start, end - start));
        if (norm.Length > 0) tokens.Add(new Token { Start = start, End = end, Norm = norm, IsLatin = IsLatin(text[start]), Compact = norm, Canon = norm, AfterDash = dash, Forms = FormsOf(norm) });
        return end;
    }

    private static int ReadNumber(string text, int start, List<Token> tokens, bool dash)
    {
        var digits = new StringBuilder();
        var end = start;
        while (IsDigit(text, end)) digits.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(text[end++])));
        var whole = true;
        if (end < text.Length && (IsPoint(text[end]) || text[end] is ',' or '،') && IsDigit(text, end + 1))
        {
            whole = false;
            if (digits.Length == 0) digits.Append('0');
            digits.Append('.');
            end++;
            while (IsDigit(text, end)) digits.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(text[end++])));
        }
        var typed = digits.ToString();
        var last = tokens.Count > 0 ? tokens[tokens.Count - 1] : null;

        // "A-101", "a101" and "wd 201" are one code.
        if (whole && last is { IsLatin: true, Kind: TokenKind.Word } && last.Norm.Length <= 3 && last.Norm != "pdf"
            && !(CommandVocabulary.Units.ContainsKey(last.Norm) && tokens.Count > 1 && tokens[tokens.Count - 2].Kind == TokenKind.Number)
            && text.Substring(last.End, start - last.End).All(c => c is ' ' or '_' or '.' || IsDash(c) || IsInvisible(c)))
        {
            last.Kind = TokenKind.Code; last.End = end; last.Compact = last.Norm + typed; last.Canon = Canon(last.Compact); last.Norm = last.Compact; last.Forms = [];
            return end;
        }

        var value = double.Parse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        var sign = start - 1;
        while (sign >= 0 && IsInvisible(text[sign])) sign--;
        var negative = sign >= 0 && IsMinus(text[sign]) && last is not ({ Kind: not TokenKind.Word } or { IsLatin: true });
        // Right-to-left typing often leaves the sign after the number: "0.45-".
        if (!negative && !whole && end < text.Length && IsMinus(text[end]) && (end + 1 == text.Length || char.IsWhiteSpace(text[end + 1]))) { negative = true; end++; }
        tokens.Add(new Token { Start = start, End = end, Kind = TokenKind.Number, Norm = typed, Compact = typed, Canon = Canon(typed), Value = negative ? -value : value, IsWhole = whole, AfterDash = dash && !negative });
        return end;
    }

    /// <summary>Letters and digits only, each run of digits without its leading zeros.</summary>
    public static string Canon(string code)
    {
        var result = new StringBuilder();
        var inNumber = false;
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            var digit = c is >= '0' and <= '9';
            if (digit && !inNumber && c == '0' && i + 1 < code.Length && code[i + 1] is >= '0' and <= '9') continue;
            inNumber = digit || inNumber && c == '.';
            if (digit || char.IsLetter(c) || c == '.') result.Append(c);
        }
        return result.ToString();
    }

    public static string Normalize(string? text)
    {
        var plain = ArabicSearch.Normalize(Clean(text ?? ""));
        // Persian keyboards write another yaa and kaf.
        return new string(plain.Where(c => !IsInvisible(c)).Select(c => c switch { 'ی' => 'ي', 'ک' => 'ك', _ => c }).ToArray());
    }

    /// <summary>The comparable words of a name written in the project.</summary>
    public static string[] NameWords(string? name) => Lex(Clean(name ?? "")).Select(t => t.Kind == TokenKind.Word ? t.Forms[0] : t.Canon).ToArray();

    public static string Bare(string word)
    {
        foreach (var article in Articles)
            if (word.Length >= article.Length + 2 && word.StartsWith(article, StringComparison.Ordinal)) return word.Substring(article.Length);
        return word;
    }

    private static IReadOnlyList<string> FormsOf(string norm)
    {
        var forms = new List<string>();
        void Read(string form) { if (Lemmas.TryGetValue(form, out var lemma)) form = lemma; if (!forms.Contains(form)) forms.Add(form); }
        Read(Bare(norm));
        // "للوحة" is ل + اللوحة: one of its two lams belongs to the word.
        if (norm.Length >= 5 && norm.StartsWith("لل", StringComparison.Ordinal)) Read(norm.Substring(1));
        if (norm.Length >= 4 && norm[0] is 'و' or 'ب' or 'ل' or 'ف') Read(Bare(norm.Substring(1)));
        return forms;
    }

    /// <summary>0 to 1: the same word, a half-typed word, or a small typing mistake in a long one.</summary>
    public static double Match(Token typed, string word)
    {
        if (typed.Kind != TokenKind.Word) return typed.Canon == word ? 1 : 0;
        if (word.Length == 0 || word[0] is >= '0' and <= '9') return 0;
        if (typed.Scores.TryGetValue(word, out var best)) return best;
        for (var i = 0; i < typed.Forms.Count; i++)
        {
            var form = typed.Forms[i];
            double score = 0;
            var shorter = Math.Min(form.Length, word.Length);
            if (form == word) score = i == 0 ? 1 : 0.97;
            else if (shorter >= 3 && (form + "ه" == word || word + "ه" == form)) score = 0.92;
            else if (form.Length >= 2 && word.StartsWith(form, StringComparison.Ordinal)) score = 0.5 + 0.4 * form.Length / word.Length;
            else if (i == 0 && shorter >= 5)
            {
                var allowed = shorter >= 8 ? 2 : 1;
                var distance = Distance(form, word, allowed);
                if (distance <= allowed) score = distance == 1 ? 0.75 : 0.62;
            }
            if (score > best) best = score;
        }
        return typed.Scores[word] = best;
    }

    /// <summary>Edits between two words, a swap of neighbours counting as one; anything over the limit is limit + 1.</summary>
    public static int Distance(string a, string b, int limit)
    {
        if (Math.Abs(a.Length - b.Length) > limit) return limit + 1;
        int[] before = new int[b.Length + 1], above = new int[b.Length + 1], row = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) above[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            row[0] = i;
            var least = i;
            for (var j = 1; j <= b.Length; j++)
            {
                row[j] = Math.Min(Math.Min(row[j - 1], above[j]) + 1, above[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) row[j] = Math.Min(row[j], before[j - 2] + 1);
                least = Math.Min(least, row[j]);
            }
            if (least > limit) return limit + 1;
            (before, above, row) = (above, row, before);
        }
        return above[b.Length];
    }
}

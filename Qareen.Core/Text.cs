using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Qareen.Core;

/// <summary>Forgiving Arabic matching: hamza forms, taa marbuta, alif maqsura, diacritics and Arabic digits are equal.</summary>
public static class ArabicSearch
{
    public static string Normalize(string? text)
    {
        var result = new StringBuilder();
        foreach (var c in Whole(text ?? "").Normalize(NormalizationForm.FormD))
        {
            // Decomposing turns أ إ آ ؤ ئ into the bare letter plus a mark, and marks are dropped here.
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\u0640') continue;
            var digit = CharUnicodeInfo.GetDecimalDigitValue(c);
            result.Append(digit >= 0 ? (char)('0' + digit) : c switch { 'ة' => 'ه', 'ى' => 'ي', 'ٱ' => 'ا', _ => char.ToLowerInvariant(c) });
        }
        return result.ToString();
    }

    /// <summary>One character for one character. Half a surrogate pair and the non-characters make <see cref="string.Normalize()"/> throw; a damaged name can hold them.</summary>
    public static string Whole(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (var c in text) clean.Append(char.IsSurrogate(c) || c >= '\uFFFE' || c is >= '\uFDD0' and <= '\uFDEF' ? ' ' : c);
        return clean.ToString();
    }

    public static bool Hit(string? query, params string?[] fields)
    {
        var text = Normalize(string.Join(" ", fields));
        return Normalize(query).Split([' '], StringSplitOptions.RemoveEmptyEntries).All(word => text.Contains(word));
    }
}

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
        foreach (var c in (text ?? "").Normalize(NormalizationForm.FormD))
        {
            // Decomposing turns أ إ آ ؤ ئ into the bare letter plus a mark, and marks are dropped here.
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\u0640') continue;
            var digit = CharUnicodeInfo.GetDecimalDigitValue(c);
            result.Append(digit >= 0 ? (char)('0' + digit) : c switch { 'ة' => 'ه', 'ى' => 'ي', 'ٱ' => 'ا', _ => char.ToLowerInvariant(c) });
        }
        return result.ToString();
    }

    public static bool Hit(string? query, params string?[] fields)
    {
        var text = Normalize(string.Join(" ", fields));
        return Normalize(query).Split([' '], StringSplitOptions.RemoveEmptyEntries).All(word => text.Contains(word));
    }
}

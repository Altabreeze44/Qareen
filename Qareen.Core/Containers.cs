using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>A sheet's ISO 19650 container code, for example AR2026001-ABC-ZZ-00-DR-A-2101.</summary>
public sealed class ContainerCode
{
    public ContainerCode(string sheetKey, string sheet, string code) { SheetKey = sheetKey; Sheet = sheet; Code = code; }
    public string SheetKey { get; }
    public string Sheet { get; }
    public string Code { get; }
}

public static class ContainerRules
{
    /// <summary>The first part of every container code: the project number in Latin letters and digits. Empty when the number has none.</summary>
    public static string ProjectPart(string? projectNumber) => Regex.Replace(ArabicSearch.Normalize(projectNumber), "[^A-Za-z0-9]", "").ToUpperInvariant();

    /// <summary>The code carrying this project's number, or null when it already does or cannot.</summary>
    public static string? Corrected(string code, string? projectNumber)
    {
        var part = ProjectPart(projectNumber);
        var cut = code.IndexOf('-');
        return part.Length == 0 || cut <= 0 || code.Substring(0, cut) == part ? null : part + code.Substring(cut);
    }

    public static IReadOnlyList<string> Repeated(IEnumerable<ContainerCode> codes) => codes.Where(c => c.Code.Trim().Length > 0).GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase)
        .Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join("، ", g.Select(c => c.Sheet))}").ToList();
}

/// <summary>The template records its colours as text such as "#121212 / #B08D57": main first, then accent when written.</summary>
public static class RecordedColours
{
    private const string Hex = "#[0-9A-Fa-f]{6}(?![0-9A-Fa-f])";

    public static bool Agree(string? recorded, Ink main, Ink accent)
    {
        var found = Regex.Matches(recorded ?? "", Hex).Cast<Match>().Select(m => Ink.Parse(m.Value)!.Value).ToList();
        return found.Count > 0 && found[0].Equals(main) && (found.Count == 1 || found[1].Equals(accent));
    }

    /// <summary>Replaces the colours and keeps any words written around them.</summary>
    public static string Write(string? recorded, Ink main, Ink accent)
    {
        var n = 0;
        var text = Regex.Replace(recorded ?? "", Hex, m => ++n switch { 1 => main.ToString(), 2 => accent.ToString(), _ => m.Value });
        return n == 0 ? main + " / " + accent : text;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Qareen.Core;

/// <summary>One coded type of the template.</summary>
public sealed class Element
{
    public Element(string key, string code, string? use, string? stage, string typeName, bool isDetail)
    {
        Key = key; Code = code.Trim(); Use = (use ?? "").Trim(); Stage = Stage.Parse(stage); TypeName = typeName; IsDetail = isDetail;
    }

    public string Key { get; }
    public string Code { get; }
    public string Use { get; }
    public Stage Stage { get; }
    public string TypeName { get; }
    public bool IsDetail { get; }
    public string Title => Use.Length > 0 ? Use : TypeName;
}

public static class ElementRules
{
    /// <summary>Codes in reading order: D-02, D-10, W-01.</summary>
    public static IReadOnlyList<Element> Sort(IEnumerable<Element> elements) => elements
        .OrderBy(e => Split(e.Code).Letters, StringComparer.OrdinalIgnoreCase).ThenBy(e => Split(e.Code).Number)
        .ThenBy(e => e.Code, StringComparer.Ordinal).ThenBy(e => e.TypeName, StringComparer.Ordinal).ToList();

    /// <summary>
    /// What to offer now. A search looks everywhere. Otherwise the stage of the open view decides, and when that stage
    /// has no elements everything is offered rather than an empty list.
    /// </summary>
    public static IReadOnlyList<Element> Offer(IReadOnlyList<Element> sorted, int stage, bool everything, string? search)
    {
        if (!string.IsNullOrWhiteSpace(search)) return sorted.Where(e => ArabicSearch.Hit(search, e.Code, e.Use, e.TypeName)).ToList();
        var fitting = everything || stage == 0 ? sorted : sorted.Where(e => e.Stage.Number == stage).ToList();
        return fitting.Count > 0 ? fitting : sorted;
    }

    public static IReadOnlyList<string> RepeatedCodes(IEnumerable<Element> elements) =>
        elements.GroupBy(e => e.Code, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();

    private static (string Letters, int Number) Split(string code)
    {
        var letters = code.TrimEnd("0123456789".ToCharArray());
        return (letters, int.TryParse(code.Substring(letters.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0);
    }
}

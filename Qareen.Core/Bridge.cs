using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Qareen.Core;

/// <summary>What an outside assistant may ask. Reading is answered at once; <see cref="Do"/> and <see cref="Sort"/> only put a request before the user.</summary>
public enum BridgeAsk { Project, Settings, Spares, Understand, Do, Sort, Status }

/// <summary>The one-line messages between Revit and the small program that speaks MCP. Local pipe, same user only.</summary>
public static class Bridge
{
    /// <summary>Followed by Revit's process id.</summary>
    public const string PipePrefix = "Qareen-";
    public const int Longest = 200_000;

    public static string Write(BridgeAsk ask, string text) => ask + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    /// <summary>Null for anything this version does not know.</summary>
    public static (BridgeAsk Ask, string Text)? Read(string? line)
    {
        if (line is null || line.Length > Longest) return null;
        var parts = line.Split('\t');
        // Enum.TryParse also takes bare numbers, which are not names of anything.
        if (parts.Length != 2 || !Enum.TryParse<BridgeAsk>(parts[0], out var ask) || ask.ToString() != parts[0]) return null;
        try { return (ask, Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]))); }
        catch (FormatException) { return null; }
    }

    /// <summary>Answers go to an outside assistant, so names and values of the client, the project and the office are left out.</summary>
    public static object Describe(ProjectState s, IReadOnlyList<Finding> findings) => new Dictionary<string, object?>
    {
        ["isTemplateFile"] = s.IsTemplateFile, ["madeFromArabicTemplate"] = s.IsFromTemplate, ["openView"] = s.ViewName,
        ["fields"] = s.Fields.Select(f => new Dictionary<string, object?> { ["name"] = f.Label, ["missing"] = f.IsMissing }),
        ["levels"] = LevelRules.Arrange(s.Levels).Select(r => new Dictionary<string, object?> { ["name"] = r.Level.Name, ["metres"] = Math.Round(r.Level.Metres, 3) }),
        ["sheets"] = s.Sheets.Select(p => new Dictionary<string, object?> { ["number"] = p.Number, ["name"] = p.Name, ["stage"] = p.Stage.Title, ["status"] = p.StatusText }),
        ["packages"] = s.Packages.Select(p => new Dictionary<string, object?> { ["name"] = p.Name, ["sheets"] = p.SheetKeys.Count }),
        ["library"] = s.Elements.Select(e => new Dictionary<string, object?> { ["code"] = e.Code, ["use"] = e.Use, ["type"] = e.TypeName }),
        ["findings"] = findings.Where(f => f.Station is not (Station.Client or Station.Identity) && f.Repair is not Repair.PrivateData).Select(f => new Dictionary<string, object?> { ["title"] = f.Title, ["count"] = f.Places.Count, ["places"] = f.Places.Take(20) }),
    };

    public static object Describe(IReadOnlyList<SoulLine> lines) => new Dictionary<string, object?>
    {
        ["needWork"] = lines.Count(l => l.NeedsWork), ["startWith"] = SoulRules.First(lines)?.Title,
        ["settings"] = lines.Select(l => new Dictionary<string, object?> { ["area"] = SoulRules.AreaTitle(l.Area), ["title"] = l.Title, ["now"] = l.Now, ["verdict"] = l.Verdict.ToString().ToLowerInvariant(), ["advice"] = l.Advice }),
    };

    public static object Describe(IReadOnlyList<Advice> advice) => new Dictionary<string, object?>
    {
        ["note"] = "suggestion only; send the ids to delete with qareen_sort and the user decides in Revit",
        ["items"] = advice.Select(a => new Dictionary<string, object?> { ["id"] = a.Spare.Key, ["name"] = a.Spare.Name, ["kind"] = a.Spare.Kind.ToString(), ["category"] = a.Spare.Category, ["suggest"] = a.Delete ? "delete" : "keep", ["reason"] = a.Reason }),
    };

    public static object Describe(IReadOnlyList<Suggestion> readings) => new Dictionary<string, object?>
    {
        ["readings"] = readings.Select(r => new Dictionary<string, object?> { ["does"] = r.Title, ["detail"] = r.Detail, ["changesModel"] = r.ChangesModel }),
    };
}

/// <summary>Writes plain values as JSON. Revit 2023 and 2024 bring no JSON library that is safe to share with other add-ins.</summary>
public static class Json
{
    public static string Write(object? value) { var text = new StringBuilder(); Put(text, value); return text.ToString(); }

    private static void Put(StringBuilder to, object? value)
    {
        switch (value)
        {
            case null: to.Append("null"); break;
            case string s: Quote(to, s); break;
            case bool b: to.Append(b ? "true" : "false"); break;
            case double d when double.IsNaN(d) || double.IsInfinity(d): to.Append("null"); break;
            case IDictionary<string, object?> map: List(to, '{', '}', map, p => { Quote(to, p.Key); to.Append(':'); Put(to, p.Value); }); break;
            case System.Collections.IEnumerable list: List(to, '[', ']', list.Cast<object?>(), v => Put(to, v)); break;
            case IFormattable number: to.Append(number.ToString(null, CultureInfo.InvariantCulture)); break;
            default: Quote(to, value.ToString() ?? ""); break;
        }
    }

    private static void List<T>(StringBuilder to, char open, char close, IEnumerable<T> items, Action<T> put)
    {
        to.Append(open);
        var first = true;
        foreach (var item in items) { if (!first) to.Append(','); first = false; put(item); }
        to.Append(close);
    }

    private static void Quote(StringBuilder to, string text)
    {
        to.Append('"');
        foreach (var c in text)
        {
            if (c is '"' or '\\') to.Append('\\').Append(c);
            else if (c < ' ' || c is '\u2028' or '\u2029' || char.IsSurrogate(c)) to.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else to.Append(c);
        }
        to.Append('"');
    }
}

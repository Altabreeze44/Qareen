using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

/// <summary>A project value the template prints on its sheets, discovered by the prefix of its name.</summary>
public sealed class Field
{
    public Field(string key, string name, string? value) { Key = key; Name = name; Value = value ?? ""; }
    public string Key { get; }
    public string Name { get; }
    public string Value { get; }
    public string Label => FieldRules.Label(Name);
    public bool IsMissing => string.IsNullOrWhiteSpace(Value) || Value.Trim() is "-" or "—" or "..." || PrivacyRules.IsPlaceholder(Value.Trim());
}

public static class FieldRules
{
    /// <summary>Groups in the order an architect fills them. A new parameter with a known prefix appears by itself.</summary>
    private static readonly (string Prefix, string Title)[] Groups = [("عميل_", "العميل"), ("مشروع_", "المشروع"), ("أرض_", "الأرض"), ("مكتب_", "المكتب"), ("هوية_", "المكتب")];

    /// <summary>Edited in the identity section as a colour, not as text.</summary>
    private const string ColourField = "هوية_لون_أساسي";

    public static string? GroupOf(string name) => name == ColourField ? null : Groups.FirstOrDefault(g => name.StartsWith(g.Prefix, StringComparison.Ordinal)).Title;

    public static string Label(string name)
    {
        var cut = name.IndexOf('_');
        return (cut < 0 ? name : name.Substring(cut + 1)).Replace('_', ' ');
    }

    public static IReadOnlyList<(string Title, IReadOnlyList<Field> Fields)> Arrange(IEnumerable<Field> fields)
    {
        var known = fields.Where(f => GroupOf(f.Name) != null).ToList();
        return Groups.Select(g => g.Title).Distinct()
            .Select(title => (title, (IReadOnlyList<Field>)known.Where(f => GroupOf(f.Name) == title).OrderBy(f => f.Name, StringComparer.Ordinal).ToList()))
            .Where(g => g.Item2.Count > 0).ToList();
    }
}

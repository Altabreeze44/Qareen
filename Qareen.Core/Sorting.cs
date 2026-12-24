using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

public enum SpareKind { Family, Frame, ViewTemplate, Material, Style }

/// <summary>Something Revit says nothing uses. Whether it is worth keeping is the user's choice.</summary>
public sealed class Spare
{
    public Spare(string key, string name, SpareKind kind, string category = "") { Key = key; Name = name; Kind = kind; Category = category; }
    public string Key { get; }
    public string Name { get; }
    public SpareKind Kind { get; }
    public string Category { get; }

    /// <summary>It carries a code of the template's library.</summary>
    public bool IsCoded { get; set; }

    /// <summary>A tag, head, mark or profile: Revit reaches for these by itself while drawing.</summary>
    public bool IsSymbol { get; set; }
}

public sealed class Advice
{
    public Advice(Spare spare, bool delete, string reason) { Spare = spare; Delete = delete; Reason = reason; }
    public Spare Spare { get; }

    /// <summary>The suggestion only; the user may turn it round.</summary>
    public bool Delete { get; }
    public string Reason { get; }
}

/// <summary>Suggests what to keep. In doubt it keeps: a spare family costs a little space, a missing one costs a drawing.</summary>
public static class SortRules
{
    public static IReadOnlyList<Advice> Suggest(IEnumerable<Spare> spares) =>
        spares.Select(Judge).OrderBy(a => a.Spare.Kind).ThenByDescending(a => a.Delete).ThenBy(a => a.Spare.Category, StringComparer.CurrentCulture).ThenBy(a => a.Spare.Name, StringComparer.CurrentCulture).ToList();

    public static string KindTitle(SpareKind kind) => kind switch
    {
        SpareKind.Family => "العائلات", SpareKind.Frame => "إطارات اللوحات", SpareKind.ViewTemplate => "قوالب العرض", SpareKind.Material => "الخامات", _ => "أنماط النصوص والأبعاد",
    };

    private static Advice Judge(Spare s)
    {
        Advice Keep(string reason) => new(s, false, reason);
        Advice Delete(string reason) => new(s, true, reason);
        if (s.IsCoded) return Keep("من مكتبة العناصر المرمّزة");
        if (IsRetired(s.Name)) return Delete("اسمه يقول إنه قديم");
        if (IsNonsense(s.Name)) return Delete("اسم بلا معنى");
        if (s.Kind == SpareKind.Material) return SoulRules.IsStrayMaterial(s.Name) ? Delete("اسم تلقائي") : Keep("قد تحتاجها في الإظهار");
        if (GiftRules.IsArabic(s.Name)) return Keep("اسم عربي، فالأرجح أنه من عملك");
        return s.Kind switch
        {
            SpareKind.ViewTemplate => Keep("لا يستخدمه منظر الآن، راجعه"),
            SpareKind.Style => Keep("خفيف، راجعه"),
            SpareKind.Frame => Delete("إطار لا تستخدمه لوحة"),
            _ when s.IsSymbol => Keep("رمز قد يحتاجه Revit أثناء الرسم"),
            _ when s.Name.StartsWith("M_", StringComparison.OrdinalIgnoreCase) => Keep("من عائلات Revit الأساسية"),
            _ => Delete("لا يستخدمها شيء، وبلا كود"),
        };
    }

    private static bool IsRetired(string name) => new[] { "قديم", "old ", "old_", "old-", "copy of ", "backup" }.Any(w => name.StartsWith(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>One letter held down: "rrrrrrr".</summary>
    private static bool IsNonsense(string name) { var letters = name.Trim().ToLowerInvariant(); return letters.Length >= 4 && char.IsLetter(letters[0]) && letters.Distinct().Count() == 1; }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Qareen.Core;

public sealed class LevelInfo
{
    public LevelInfo(string key, string name, double metres) { Key = key; Name = name; Metres = metres; }
    public string Key { get; }
    public string Name { get; }
    public double Metres { get; }
}

public sealed class LevelRow
{
    public LevelRow(LevelInfo level, double? heightAbove) { Level = level; HeightAbove = heightAbove; }
    public LevelInfo Level { get; }

    /// <summary>Metres to the next level up; null for the highest.</summary>
    public double? HeightAbove { get; }
}

public static class LevelRules
{
    /// <summary>Highest first, as levels read on an elevation.</summary>
    public static IReadOnlyList<LevelRow> Arrange(IEnumerable<LevelInfo> levels)
    {
        var up = levels.OrderBy(l => l.Metres).ThenBy(l => l.Name, StringComparer.Ordinal).ToList();
        return up.Select((l, i) => new LevelRow(l, i + 1 < up.Count ? up[i + 1].Metres - l.Metres : null)).Reverse().ToList();
    }

    public static double? ReadMetres(string? text)
    {
        var plain = ArabicSearch.Normalize(text).Trim().Replace('٫', '.').Replace(',', '.').Replace('\u2212', '-');
        return double.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var metres) && Math.Abs(metres) < 1000 ? metres : null;
    }

    public static string WriteMetres(double metres) => metres.ToString("0.00#", CultureInfo.InvariantCulture);

    /// <summary>Why these levels cannot be saved, or null.</summary>
    public static string? Problem(IReadOnlyCollection<LevelInfo> levels)
    {
        if (levels.Any(l => string.IsNullOrWhiteSpace(l.Name))) return "يوجد منسوب بلا اسم.";
        if (levels.FirstOrDefault(l => l.Name.IndexOfAny("\\:{}[]|;<>?`~".ToCharArray()) >= 0) is { } bad) return $"لا يقبل Revit هذا الرمز في الاسم: {bad.Name}";
        if (levels.GroupBy(l => l.Name.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } same) return $"الاسم مكرر: {same.Key}";
        var up = levels.OrderBy(l => l.Metres).ToList();
        for (var i = 1; i < up.Count; i++) if (up[i].Metres - up[i - 1].Metres < 0.001) return $"منسوبان على الارتفاع نفسه: {up[i - 1].Name} و{up[i].Name}";
        return null;
    }
}

using System;
using System.Globalization;
using System.Linq;

namespace Qareen.Core;

/// <summary>A work-plan stage as the template writes it: "3 الواجهات".</summary>
public readonly struct Stage : IEquatable<Stage>, IComparable<Stage>
{
    public Stage(int number, string title) { Number = number; Title = title; }

    /// <summary>0 when the template gave no number.</summary>
    public int Number { get; }
    public string Title { get; }
    public bool IsNone => Number == 0 && string.IsNullOrEmpty(Title);

    public static Stage Parse(string? text)
    {
        var trimmed = (text ?? "").Trim();
        var digits = new string(trimmed.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(ArabicSearch.Normalize(digits), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? new Stage(number, trimmed.Substring(digits.Length).Trim())
            : new Stage(0, trimmed);
    }

    public int CompareTo(Stage other)
    {
        // Unnumbered stages go last.
        var order = (Number == 0 ? int.MaxValue : Number).CompareTo(other.Number == 0 ? int.MaxValue : other.Number);
        return order != 0 ? order : string.CompareOrdinal(Title, other.Title);
    }

    public bool Equals(Stage other) => Number == other.Number && (Title ?? "") == (other.Title ?? "");
    public override bool Equals(object? obj) => obj is Stage other && Equals(other);
    public override int GetHashCode() => Number * 397 ^ (Title ?? "").GetHashCode();
}

/// <summary>What the open view is, in the only terms the companion needs.</summary>
public enum ViewRole { None, Plan, Elevation, Section, Model3D, Sheet, Drafting, Schedule }

public static class ViewRules
{
    /// <summary>Stage number the open view belongs to; 0 when the view does not say.</summary>
    public static int StageOf(ViewRole role) => role switch
    {
        ViewRole.Plan => 2, ViewRole.Elevation => 3, ViewRole.Section => 4, ViewRole.Schedule => 5, ViewRole.Model3D => 6, _ => 0,
    };

    /// <summary>Whether a model element, or a detail element such as a hatch, can be drawn there.</summary>
    public static bool Accepts(ViewRole role, bool isDetail) => role switch
    {
        ViewRole.Plan or ViewRole.Elevation or ViewRole.Section => true,
        ViewRole.Model3D => !isDetail,
        ViewRole.Drafting or ViewRole.Sheet => isDetail,
        _ => false,
    };
}

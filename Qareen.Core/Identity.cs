using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>An opaque colour that knows how readable it is.</summary>
public readonly struct Ink : IEquatable<Ink>
{
    public Ink(byte r, byte g, byte b) { R = r; G = g; B = b; }
    public byte R { get; }
    public byte G { get; }
    public byte B { get; }

    public static readonly Ink White = new(255, 255, 255);
    public static readonly Ink DefaultMain = new(18, 18, 18);
    public static readonly Ink DefaultAccent = new(176, 141, 87);

    public static Ink? Parse(string? hex)
    {
        var text = (hex ?? "").Trim().TrimStart('#');
        if (text.Length == 3) text = string.Concat(text[0], text[0], text[1]) + string.Concat(text[1], text[2], text[2]);
        return text.Length == 6 && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var n)
            ? new Ink((byte)(n >> 16), (byte)(n >> 8), (byte)n) : null;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Revit stores text colours as red + green*256 + blue*65536.</summary>
    public int ToRevitInteger() => R | G << 8 | B << 16;

    /// <summary>WCAG contrast ratio, 1 to 21.</summary>
    public double Contrast(Ink other)
    {
        double a = Luminance, b = other.Luminance;
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
    private static double Linear(byte channel) { var c = channel / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }

    public bool Equals(Ink other) => R == other.R && G == other.G && B == other.B;
    public override bool Equals(object? obj) => obj is Ink other && Equals(other);
    public override int GetHashCode() => ToRevitInteger();
}

public enum InkRole { None, Main, Accent }

public static class IdentityRules
{
    /// <summary>Which of the two identity colours a style inside a title block takes, from the names the template gave them.</summary>
    public static InkRole RoleOf(string styleName)
    {
        if (styleName is Template.FillType or Template.FrameStyle) return InkRole.Main;
        if (styleName == Template.AccentStyle || styleName.StartsWith("شعار - ذهبي", StringComparison.Ordinal)) return InkRole.Accent;
        // Text styles: "هوية ink 2.6", "هوية نص gold 2".
        if (!styleName.StartsWith("هوية ", StringComparison.Ordinal)) return InkRole.None;
        var words = styleName.Split(' ');
        return Array.IndexOf(words, "ink") >= 0 ? InkRole.Main : Array.IndexOf(words, "gold") >= 0 ? InkRole.Accent : InkRole.None;
    }

    /// <summary>Why this pair cannot be used, or null. The sheets print white and accent text on the main colour, and accent lines on white paper.</summary>
    public static string? Problem(Ink main, Ink accent)
    {
        if (main.Contrast(Ink.White) < 4.5) return "اللون الأساسي فاتح، فلن يُقرأ النص الأبيض فوقه. اختر لونًا أغمق.";
        if (accent.Contrast(main) < 3) return "لون الإبراز قريب من الأساسي، فلن يظهر رقم اللوحة. اختر لونًا أبعد عنه.";
        return null;
    }

    /// <summary>Largest size that keeps the logo's proportions inside the space the title block leaves for it.</summary>
    public static (double Width, double Height) Fit(double imageWidth, double imageHeight, double boxWidth, double boxHeight)
    {
        if (imageWidth <= 0 || imageHeight <= 0) throw new ArgumentOutOfRangeException(nameof(imageWidth));
        var scale = Math.Min(boxWidth / imageWidth, boxHeight / imageHeight);
        return (imageWidth * scale, imageHeight * scale);
    }

    /// <summary>
    /// The first upload replaces the template's own mark. The space it had is kept in the picture's name, so a later logo
    /// with other proportions fills the same space instead of the previous logo's outline.
    /// </summary>
    public static string SlotName(double widthMm, double heightMm) =>
        string.Format(CultureInfo.InvariantCulture, "{0} {1:0.##}x{2:0.##}", LogoPicture, widthMm, heightMm);

    public const string LogoPicture = "qareen-logo";

    /// <summary>Revit names a picture after its file, so the name may end with the file's extension.</summary>
    public static (double Width, double Height)? ReadSlot(string? pictureName)
    {
        var match = Regex.Match(pictureName ?? "", "^" + LogoPicture + @" (\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)(?:\.[A-Za-z]+)?$");
        if (!match.Success) return null;
        var width = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var height = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        return width > 0 && height > 0 ? (width, height) : null;
    }
}

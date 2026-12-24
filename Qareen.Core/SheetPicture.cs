using System.Collections.Generic;

namespace Qareen.Core;

public enum SheetBoxKind { View, Schedule, Picture }

/// <summary>A placed view or schedule on a sheet, in millimetres from the sheet's top-left corner.</summary>
public readonly struct SheetBox
{
    public SheetBox(double x, double y, double width, double height, SheetBoxKind kind) { X = x; Y = y; Width = width; Height = height; Kind = kind; }
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }
    public SheetBoxKind Kind { get; }
}

/// <summary>The real layout of one sheet, enough to draw it in miniature.</summary>
public sealed class SheetPicture
{
    public SheetPicture(string sheetKey, double width, double height, IReadOnlyList<SheetBox> boxes) { SheetKey = sheetKey; Width = width; Height = height; Boxes = boxes; }
    public string SheetKey { get; }

    /// <summary>Paper size in millimetres.</summary>
    public double Width { get; }
    public double Height { get; }
    public IReadOnlyList<SheetBox> Boxes { get; }
}

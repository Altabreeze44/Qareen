namespace Qareen.Core;

/// <summary>Numbers agree with their noun: لوحة واحدة، لوحتان، ٣ لوحات، ١١ لوحة.</summary>
public static class Counted
{
    public static string Sheets(int n) => Say(n, "لوحة", "لوحة واحدة", "لوحتان", "لوحات");
    public static string Shots(int n) => Say(n, "لقطة", "لقطة واحدة", "لقطتان", "لقطات");
    private static string Say(int n, string many, string one, string two, string few) => n == 1 ? one : n == 2 ? two : $"{n} {(n % 100 is >= 3 and <= 10 ? few : many)}";
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>What is remembered between sessions about new versions. <see cref="Wanted"/> is null until the user has answered.</summary>
public sealed class NewsNote
{
    public bool? Wanted { get; set; }
    public DateTime? Checked { get; set; }
    public string Latest { get; set; } = "";
    public string Skipped { get; set; } = "";
}

/// <summary>Which version is newer and when it is time to look. Only a number is ever taken from the reply; the page that opens is fixed in <see cref="Credits"/>.</summary>
public static class NewsRules
{
    private static readonly Regex Tag = new("\"tag_name\"\\s*:\\s*\"v?(\\d{1,4}\\.\\d{1,4}\\.\\d{1,4})\"", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Plain = new("^\\d{1,4}\\.\\d{1,4}\\.\\d{1,4}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>The highest version in GitHub's list of releases; empty when there is none.</summary>
    public static string Highest(string reply) => Tag.Matches(reply).Cast<Match>().Select(m => new Version(m.Groups[1].Value)).OrderByDescending(v => v).FirstOrDefault()?.ToString(3) ?? "";

    public static bool IsNewer(string found, string mine) => Number(found) is { } a && Number(mine) is { } b && a > b;

    /// <summary>Once a day at most. A clock that was set back does not silence it for good.</summary>
    public static bool IsDue(DateTime? last, DateTime now) => last is not { } then || then > now || now - then >= TimeSpan.FromDays(1);

    /// <summary>The version worth telling about, or empty.</summary>
    public static string Offer(NewsNote note, string mine) => note.Wanted == true && note.Latest != note.Skipped && IsNewer(note.Latest, mine) ? note.Latest : "";

    public static string Write(NewsNote note) => string.Join("\n", new[]
    {
        "wanted=" + (note.Wanted switch { true => "yes", false => "no", null => "" }),
        "checked=" + note.Checked?.ToString("o", CultureInfo.InvariantCulture),
        "latest=" + note.Latest,
        "skipped=" + note.Skipped,
    });

    /// <summary>A damaged file reads as "not answered yet"; it never turns the check on.</summary>
    public static NewsNote Read(string text)
    {
        var said = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n')) { var cut = line.IndexOf('='); if (cut > 0) said[line.Substring(0, cut).Trim()] = line.Substring(cut + 1).Trim(); }
        string Of(string key) => said.TryGetValue(key, out var value) ? value : "";
        return new NewsNote
        {
            Wanted = Of("wanted") switch { "yes" => true, "no" => false, _ => null },
            Checked = DateTime.TryParse(Of("checked"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var then) ? then.ToUniversalTime() : null,
            Latest = Number(Of("latest"))?.ToString(3) ?? "",
            Skipped = Number(Of("skipped"))?.ToString(3) ?? "",
        };
    }

    private static Version? Number(string text) => Plain.IsMatch(text) ? new Version(text) : null;
}

using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>
/// A problem in the user's own words. Nothing is ever sent: the whole text is shown, copied, and the user decides where to paste it.
/// </summary>
public static class Report
{
    /// <summary>Paths, addresses and mail say who the user or the client is, so they never enter a report.</summary>
    public static string Scrub(string text)
    {
        text = Regex.Replace(text, @"[A-Za-z][A-Za-z0-9+.\- ]*://[^\r\n]*", "[عنوان محذوف]");
        text = Regex.Replace(text, @"(?:[A-Za-z]:[\\/]|\\\\)[^\r\n]*", "[مسار محذوف]");
        return Regex.Replace(text, @"[\w.+\-]+@[\w\-]+\.[\w.\-]+", "[بريد محذوف]");
    }

    public static string Write(string words, string lastMessage, string version, string revit) =>
        $"بلاغ عن القرين {version}\nRevit {revit}\n\n{Scrub(words.Trim())}" + (lastMessage.Length > 0 ? $"\n\nآخر رسالة ظهرت:\n{Scrub(lastMessage)}" : "");
}

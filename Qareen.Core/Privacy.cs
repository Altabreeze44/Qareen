using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>
/// The template is shared freely, so the file itself must carry nobody's name, logo, plot or computer path. Checked only
/// while the template file is open: in a project these values are the user's own work.
/// </summary>
public static class PrivacyRules
{
    /// <summary>What a value reads in the clean template; null when the parameter is not personal.</summary>
    public static string? Neutral(string parameter) => parameter switch
    {
        "عميل_اسم العميل" => "اسم العميل",
        "هوية_الاسم تحت الشعار" or "هوية_اسم_المكتب" => "اسم المكتب",
        "عميل_العنوان" or "هوية_شعار_نصي" or "هوية_تواصل" => "",
        "مشروع_اسم المشروع" => "اسم المشروع",
        _ => parameter.StartsWith("أرض_", StringComparison.Ordinal) || parameter.StartsWith("مكتب_", StringComparison.Ordinal) ? "—" : null,
    };

    public static bool IsPlaceholder(string value) => value is "اسم العميل" or "اسم المكتب" or "اسم المشروع";

    /// <summary>Dashes and zeros say nothing about anyone.</summary>
    public static bool IsPersonal(Field field) => Neutral(field.Name) is { } clean && field.Value.Trim() != clean && field.Value.Any(c => char.IsLetter(c) || c is >= '1' and <= '9' or >= '١' and <= '٩');

    /// <summary>A person written in a sheet's own "designed by" boxes; role names say nothing about anyone.</summary>
    public static bool IsPerson(string? value) => (value ?? "").Trim() is { Length: > 0 } name && name.Any(char.IsLetter)
        && !new[] { "Designer", "Author", "Checker", "Approver", "المصمم", "المعماري", "المهندس", "الرسام", "المراجع", "المعتمد", "اسم المعماري", "اسم المهندس" }.Contains(name, StringComparer.OrdinalIgnoreCase);

    public const string Originator = "OFF";

    /// <summary>The office part of a container code (ISO 19650 originator) in neutral form, or null when it already is.</summary>
    public static string? CleanContainer(string code)
    {
        var parts = code.Split('-');
        if (parts.Length < 7 || parts[1] == Originator) return null;
        parts[1] = Originator;
        return string.Join("-", parts);
    }

    /// <summary>Any full path says something about its owner: a user name, an office folder or a client's project.</summary>
    public static bool NamesOwner(string? path) => Regex.IsMatch(path ?? "", @"^\s*(?:[A-Za-z]:[\\/]|[A-Za-z][A-Za-z0-9 ]+://|\\\\|/)");
}

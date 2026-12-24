using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Qareen.Core;

/// <summary>Takes the client, the project, the office and this computer's folders out of anything meant for an outside assistant.</summary>
public sealed class Veil
{
    private const string Cover = "[خاص]";
    private readonly IReadOnlyList<string> _secrets;

    public Veil(ProjectState state)
    {
        var values = state.Fields.Where(PrivacyRules.IsPersonal).Select(f => f.Value).Concat([state.OfficeName, state.ProjectName, Regex.Replace(state.FileName, @"\.r(vt|te|fa)$", "", RegexOptions.IgnoreCase)]);
        _secrets = values.Select(v => v.Trim()).Where(v => v.Length > 1 && v.Any(char.IsLetter) && !PrivacyRules.IsPlaceholder(v)).Distinct().OrderByDescending(v => v.Length).ToList();
    }

    public string Hide(string text)
    {
        // A folder path names its owner; the file name after it is enough.
        text = Regex.Replace(text, @"(?:[A-Za-z]:[\\/]|\\\\|[A-Za-z][A-Za-z ]+://)(?:[^\\/\r\n""<>|]+[\\/])*", "");
        // Short names such as سعد are hidden only as whole words, or they would blot out unrelated text.
        foreach (var secret in _secrets) text = secret.Length > 3 ? text.Replace(secret, Cover) : Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(secret) + @"(?![\p{L}\p{N}])", Cover);
        return text;
    }

    /// <summary>The same for every text inside an answer; names of its parts stay as they are.</summary>
    public object? Hide(object? value) => value switch
    {
        string text => Hide(text),
        IDictionary<string, object?> map => map.ToDictionary(p => p.Key, p => Hide(p.Value)),
        System.Collections.IEnumerable list => list.Cast<object?>().Select(Hide).ToList(),
        _ => value,
    };
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

public enum CommandKind { OpenSheet, SetStatus, Draw, SetLevelHeight, RaiseLevel, AddLevel, OpenPlan, Export, Issue, ApplyViewTemplate, GoTo, Audit, SetField }

/// <summary>One thing the panel offers to do for the typed sentence.</summary>
public sealed class Suggestion
{
    public Suggestion(CommandKind kind, string title, string detail = "", string key = "", IReadOnlyList<string>? keys = null, Station? station = null, SheetState? state = null, double? metres = null, string text = "")
    {
        Kind = kind; Title = title; Detail = detail; Key = key; Keys = keys ?? (key.Length == 0 ? [] : [key]); Station = station; SheetState = state; Metres = metres; Text = text;
    }

    public CommandKind Kind { get; }

    /// <summary>What will happen, in the architect's words.</summary>
    public string Title { get; }
    public string Detail { get; }

    /// <summary>Sheet, element, level, template or field key, or package name. Empty when several sheets are addressed: use <see cref="Keys"/>.</summary>
    public string Key { get; }
    public IReadOnlyList<string> Keys { get; }
    public Station? Station { get; }
    public SheetState? SheetState { get; }

    /// <summary>The final absolute elevation, also for a relative sentence.</summary>
    public double? Metres { get; }

    /// <summary>Name of the new level, or the new value of the field.</summary>
    public string Text { get; }
    public bool ChangesModel => Kind is CommandKind.SetStatus or CommandKind.SetLevelHeight or CommandKind.RaiseLevel or CommandKind.AddLevel or CommandKind.ApplyViewTemplate or CommandKind.Issue or CommandKind.SetField;
}

/// <summary>Turns one Arabic sentence into the actions it can mean in the open project. Deterministic and local.</summary>
public static class CommandLine
{
    /// <summary>Longer text is a paste, not a command.</summary>
    private const int LongestSentence = 300;

    /// <summary>Best first. One clear reading comes back alone; several come back only when the sentence fits several.</summary>
    public static IReadOnlyList<Suggestion> Read(string? text, ProjectState state, int limit = 6) =>
        state is null || limit <= 0 || string.IsNullOrWhiteSpace(text) || text!.Length > LongestSentence ? [] : new CommandReader(CommandWords.Clean(text), state).Read(limit);

    /// <summary>Sentences for this project's own sheets, levels and packages. Each is kept only if it is understood as intended.</summary>
    public static IReadOnlyList<string> Examples(ProjectState state)
    {
        if (state is null) return [];
        var plan = new WorkPlan(state.Sheets);
        var sheets = plan.Stages.SelectMany(s => s.Sheets).ToList();
        var next = plan.Next ?? sheets.FirstOrDefault();
        var level = LevelRules.Arrange(state.Levels).Select(r => r.Level).Reverse().Where(l => l.Metres > 1).Concat(state.Levels).FirstOrDefault();
        var package = state.Packages.FirstOrDefault(p => p.SheetKeys.Count > 0);
        var element = ElementRules.Offer(ElementRules.Sort(state.Elements), ViewRules.StageOf(state.ViewRole), false, null).FirstOrDefault(e => ViewRules.Accepts(state.ViewRole, e.IsDetail)) ?? state.Elements.FirstOrDefault();

        var examples = new List<string>();
        bool Try(string sentence, CommandKind kind, string key)
        {
            if (examples.Count >= 6 || Read(sentence, state, 1).FirstOrDefault() is not { } first || first.Kind != kind || first.Key != key) return false;
            examples.Add(sentence);
            return true;
        }

        if (next != null)
        {
            _ = Try($"افتح {next.Name}", CommandKind.OpenSheet, next.Key) || Try($"افتح {next.Number}", CommandKind.OpenSheet, next.Key);
            _ = Try($"{next.Number} للمراجعة", CommandKind.SetStatus, next.Key) || Try($"{next.Number} مكتملة", CommandKind.SetStatus, next.Key);
        }
        if (level != null) _ = Try($"ارفع {level.Name} 20 سم", CommandKind.RaiseLevel, level.Key) || Try($"افتح مسقط {level.Name}", CommandKind.OpenPlan, level.Key);
        if (element != null) _ = Try($"ارسم {element.Title}", CommandKind.Draw, element.Key) || Try($"ارسم {element.Code}", CommandKind.Draw, element.Key);
        if (package != null) Try($"صدّر {CommandReader.ShortName(package.Name)}", CommandKind.Export, package.Name);
        foreach (var (sentence, kind) in new[] { ("افحص المطابقة", CommandKind.Audit), ("افتح المناسيب", CommandKind.GoTo), ("افتح الهوية", CommandKind.GoTo), ("افتح اللوحات", CommandKind.GoTo) })
            if (examples.Count < 5) Try(sentence, kind, "");
        return examples;
    }
}

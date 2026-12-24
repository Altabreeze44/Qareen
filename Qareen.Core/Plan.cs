using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

public enum SheetState { NotStarted, InProgress, InReview, Done }

public static class SheetStates
{
    /// <summary>The words the template's plan schedule uses.</summary>
    public static readonly IReadOnlyList<string> Names = ["لم تبدأ", "قيد العمل", "للمراجعة", "مكتملة"];

    public static string Name(SheetState state) => Names[(int)state];

    /// <summary>Reads what people typed by hand; null for a wording the plan does not know, so it is never overwritten silently.</summary>
    public static SheetState? Read(string? text)
    {
        var typed = ArabicSearch.Normalize(text).Trim();
        if (typed.Length == 0) return SheetState.NotStarted;
        for (var i = 0; i < Names.Count; i++) if (ArabicSearch.Normalize(Names[i]) == typed) return (SheetState)i;
        return null;
    }
}

public sealed class PlanSheet
{
    public PlanSheet(string key, string number, string name, string? stage, string? status, string? owner)
    {
        Key = key; Number = number; Name = name; Stage = Stage.Parse(stage); Status = (status ?? "").Trim(); Owner = (owner ?? "").Trim();
    }

    public string Key { get; }
    public string Number { get; }
    public string Name { get; }
    public Stage Stage { get; }
    public string Status { get; }
    public string Owner { get; }
    public SheetState? State => SheetStates.Read(Status);
    public string StatusText => State is { } state ? SheetStates.Name(state) : Status;
}

public sealed class StageProgress
{
    public StageProgress(Stage stage, IReadOnlyList<PlanSheet> sheets) { Stage = stage; Sheets = sheets; Done = sheets.Count(s => s.State == SheetState.Done); }
    public Stage Stage { get; }
    public IReadOnlyList<PlanSheet> Sheets { get; }
    public int Done { get; }
    public double Share => Sheets.Count == 0 ? 0 : (double)Done / Sheets.Count;
}

/// <summary>The work plan. Sheets without a stage (the plan sheet itself) are not part of the count.</summary>
public sealed class WorkPlan
{
    public WorkPlan(IEnumerable<PlanSheet> sheets)
    {
        Stages = sheets.Where(s => !s.Stage.IsNone).GroupBy(s => s.Stage).OrderBy(g => g.Key)
            .Select(g => new StageProgress(g.Key, g.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).ToList())).ToList();
        Total = Stages.Sum(s => s.Sheets.Count);
        Done = Stages.Sum(s => s.Done);
    }

    public IReadOnlyList<StageProgress> Stages { get; }
    public int Total { get; }
    public int Done { get; }

    /// <summary>Rounded down, so 100 appears only when every sheet is done.</summary>
    public int Percent => Total == 0 ? 0 : 100 * Done / Total;

    /// <summary>What to do next: a sheet already started comes first, then the earliest untouched one, then reviews.</summary>
    public PlanSheet? Next
    {
        get
        {
            var open = Stages.SelectMany(s => s.Sheets).Where(s => s.State != SheetState.Done).ToList();
            return open.FirstOrDefault(s => s.State == SheetState.InProgress) ?? open.FirstOrDefault(s => s.State != SheetState.InReview) ?? open.FirstOrDefault();
        }
    }
}

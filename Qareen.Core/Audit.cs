using System;
using System.Collections.Generic;
using System.Linq;

namespace Qareen.Core;

public enum Station { Client, Sheets, Levels, Elements, Output, Identity, Audit, Soul }

/// <summary>Corrections that bring existing values into agreement. PrivateData and Leftovers delete only what their finding lists, and only in the template file; OpeningTwins deletes a repeated type after its elements moved.</summary>
public enum Repair { None, SheetStatuses, StageWording, IdentityColour, ContainerCodes, FullPackage, LevelPlans, PrivateData, Leftovers, OpeningTwins, OpeningNames, RoomNames }

public sealed class Finding
{
    public Finding(Station station, string title, IReadOnlyList<string> places, Repair repair = Repair.None, IReadOnlyList<string>? keys = null) { Station = station; Title = title; Places = places; Repair = repair; Keys = keys ?? []; }
    public Station Station { get; }
    public string Title { get; }
    public IReadOnlyList<string> Places { get; }
    public Repair Repair { get; }

    /// <summary>Elements to select in Revit so the user sees the place itself.</summary>
    public IReadOnlyList<string> Keys { get; }
}

/// <summary>Facts only the audit needs, beyond <see cref="ProjectState"/>.</summary>
public sealed class AuditFacts
{
    /// <summary>Template parameters that are not in the project at all.</summary>
    public IReadOnlyList<string> LostParameters { get; set; } = [];

    /// <summary>Types drawn in the project that carry no code.</summary>
    public IReadOnlyList<string> UncodedUsedTypes { get; set; } = [];
    public IReadOnlyList<string> SheetsWithoutTitleBlock { get; set; } = [];
    public IReadOnlyList<string> EmptySheets { get; set; } = [];
    public IReadOnlyList<string> LevelsWithoutPlan { get; set; } = [];

    /// <summary>The colours written in the project data, as text.</summary>
    public string? RecordedColour { get; set; }

    /// <summary>Elements of the uncoded types, for showing them.</summary>
    public IReadOnlyList<string> UncodedKeys { get; set; } = [];
    public string ProjectNumber { get; set; } = "";
    public IReadOnlyList<ContainerCode> Containers { get; set; } = [];

    /// <summary>Linked files Revit cannot find; it asks about them every time the project opens.</summary>
    public IReadOnlyList<string> MissingLinks { get; set; } = [];
    public IReadOnlyList<string> Warnings { get; set; } = [];
    public IReadOnlyList<string> WarningKeys { get; set; } = [];

    /// <summary>View templates and title blocks marked old or never used; reported only inside the template file.</summary>
    public IReadOnlyList<string> Leftovers { get; set; } = [];
    public IReadOnlyList<string> LeftoverKeys { get; set; } = [];

    /// <summary>Names, logos and computer paths inside the template file.</summary>
    public IReadOnlyList<string> PrivateData { get; set; } = [];

    /// <summary>Every door and window type.</summary>
    public IReadOnlyList<Opening> Openings { get; set; } = [];

    /// <summary>Rooms whose name does not show in a printed plan, and rooms nobody has named.</summary>
    public IReadOnlyList<string> HiddenRooms { get; set; } = [];
    public IReadOnlyList<string> UnnamedRooms { get; set; } = [];
    public IReadOnlyList<string> UnnamedRoomKeys { get; set; } = [];

    /// <summary>The project's place when it is outside Saudi Arabia, where its sun and shadows would be wrong.</summary>
    public string ForeignPlace { get; set; } = "";
}

public static class Audit
{
    public static IReadOnlyList<Finding> Run(ProjectState state, AuditFacts facts)
    {
        var found = new List<Finding>();
        void Add(Station station, string title, IEnumerable<string> places, Repair repair = Repair.None, IReadOnlyList<string>? keys = null)
        {
            var list = places.ToList();
            if (list.Count > 0) found.Add(new Finding(station, title, list, repair, keys));
        }

        Add(Station.Audit, "بارامترات التمبلت مفقودة من المشروع", facts.LostParameters);
        Add(Station.Audit, "ملفات مرتبطة مفقودة، يسأل عنها Revit عند كل فتح. احذفها أو صحّح مسارها من Manage › Manage Links", facts.MissingLinks);
        Add(Station.Audit, "تنبيهات Revit", facts.Warnings, Repair.None, facts.WarningKeys);
        if (state.IsTemplateFile) Add(Station.Audit, "بقايا غير مستخدمة في التمبلت", facts.Leftovers, Repair.Leftovers);
        if (state.IsTemplateFile) Add(Station.Audit, "بيانات خاصة داخل التمبلت، لا تنشره وهي فيه", facts.PrivateData, Repair.PrivateData);
        if (facts.ForeignPlace.Length > 0) Add(Station.Soul, "موقع المشروع خارج المملكة، فالشمس والظلال غير صحيحة", [facts.ForeignPlace]);

        if (!state.IsTemplateFile) Add(Station.Client, "بيانات تُطبع على اللوحات وهي فارغة", FieldRules.Arrange(state.Fields).SelectMany(g => g.Fields.Where(f => f.IsMissing).Select(f => $"{g.Title}: {f.Label}")));

        Add(Station.Sheets, "حالة اللوحة فارغة أو بإملاء مختلف", state.Sheets.Where(NeedsStatusRepair).Select(Name), Repair.SheetStatuses);
        Add(Station.Sheets, "حالة لا تعرفها الخطة", state.Sheets.Where(s => s.State is null).Select(s => $"{Name(s)} ({s.Status})"));
        Add(Station.Sheets, "لوحات بلا مرحلة", state.Sheets.Where(s => s.Stage.IsNone && !IsPlanSheet(s)).Select(Name));
        Add(Station.Sheets, "لوحات بلا إطار", facts.SheetsWithoutTitleBlock);
        Add(Station.Sheets, "لوحات فارغة", facts.EmptySheets);

        Add(Station.Sheets, "رمز الحاوية لا يحمل رقم المشروع", facts.Containers.Where(c => ContainerRules.Corrected(c.Code, facts.ProjectNumber) != null).Select(c => $"{c.Sheet}: {c.Code}"), Repair.ContainerCodes);
        Add(Station.Sheets, "رمز حاوية مكرر", ContainerRules.Repeated(facts.Containers));

        var wording = StageWording(state);
        Add(Station.Sheets, "المرحلة نفسها مكتوبة بأكثر من صيغة", StageUses(state).Where(s => wording.TryGetValue(s.Number, out var agreed) && agreed != s.Title).Select(s => $"{s.Number} {s.Title} ← {wording[s.Number]}").Distinct(), Repair.StageWording);

        if (LevelRules.Problem(state.Levels) is { } levels) Add(Station.Levels, "تعارض في المناسيب", [levels]);
        Add(Station.Levels, "مناسيب بلا مسقط", facts.LevelsWithoutPlan, Repair.LevelPlans);

        Add(Station.Elements, "كود واحد على أكثر من نوع", ElementRules.RepeatedCodes(state.Elements));
        Add(Station.Elements, "عناصر مرمّزة ينقصها الاستخدام أو المرحلة", state.Elements.Where(e => e.Use.Length == 0 || e.Stage.IsNone).Select(e => $"{e.Code} {e.TypeName}"));
        Add(Station.Elements, "أنواع مرسومة بلا كود", facts.UncodedUsedTypes, Repair.None, facts.UncodedKeys);

        var openings = OpeningRules.Plan(facts.Openings, state.Elements.Select(e => e.Code));
        static string Called(Opening o) => o.Code.Length > 0 && !o.Name.Contains(o.Code) ? $"{o.Code} {o.Name}" : o.Name;
        Add(Station.Elements, "أبواب أو نوافذ مكررة: العائلة والمقاس والاستخدام والخصائص نفسها", openings.Merges.Select(m => $"{Called(m.From)} ← {Called(m.To)}"), Repair.OpeningTwins, openings.Merges.SelectMany(m => m.From.Drawn).ToList());
        var named = new HashSet<string>(openings.Names.Select(n => n.Type.Key));
        Add(Station.Elements, "أبواب أو نوافذ لا يطابق اسمها مقاسها، أو بلا رمز في الجدول", openings.Names.Select(n => $"{n.Type.Name} ← {n.Name}")
            .Concat(openings.Marks.Where(m => !named.Contains(m.Type.Key) || m.Type.Mark.Length > 0).Select(m => $"{m.Type.Name}: الرمز {(m.Type.Mark.Length > 0 ? m.Type.Mark : "فارغ")} ← {m.Mark}")), Repair.OpeningNames, openings.Names.SelectMany(n => n.Type.Drawn).ToList());
        Add(Station.Elements, "أبواب أو نوافذ بالمقاس نفسه لا تُدمج تلقائيًا: تختلف في شيء، أو مستعملة داخل مجموعة أو عائلة أو Legend", OpeningRules.Lookalikes(facts.Openings));

        Add(Station.Elements, "فراغات لا يظهر اسمها في مسقط يُطبع", facts.HiddenRooms, Repair.RoomNames);
        Add(Station.Elements, "فراغات بلا اسم", facts.UnnamedRooms, Repair.None, facts.UnnamedRoomKeys);

        var packed = new HashSet<string>(state.Packages.SelectMany(p => p.SheetKeys));
        if (state.Packages.Count > 0) Add(Station.Output, "لوحات خارج مجموعات التسليم", state.Sheets.Where(s => !s.Stage.IsNone && !packed.Contains(s.Key)).Select(Name));

        foreach (var package in state.Packages.Where(IsFull))
            Add(Station.Output, $"«{package.Name}» تنقصها لوحات", MissingFrom(package, state).Select(Name), Repair.FullPackage);

        if (IdentityRules.Problem(state.Main, state.Accent) is { } colours) Add(Station.Identity, "ألوان الهوية", [colours]);
        if (!RecordedColours.Agree(facts.RecordedColour, state.Main, state.Accent))
            Add(Station.Identity, "اللون المسجّل لا يطابق لون الشيتات", [$"المسجّل: {(string.IsNullOrWhiteSpace(facts.RecordedColour) ? "فارغ" : facts.RecordedColour)}، الشيتات: {state.Main} / {state.Accent}"], Repair.IdentityColour);
        return found;
    }

    /// <summary>Sheet 00 holds the plan itself and is deliberately outside it.</summary>
    public static bool IsPlanSheet(PlanSheet sheet) => sheet.Number.Trim('0', ' ').Length == 0;

    /// <summary>A set that says it is complete must hold every planned sheet.</summary>
    public static bool IsFull(Package package) => package.Name.Contains("كامل");
    public static IReadOnlyList<PlanSheet> MissingFrom(Package package, ProjectState state) => state.Sheets.Where(s => !s.Stage.IsNone && !package.SheetKeys.Contains(s.Key)).ToList();

    /// <summary>Known state whose text is empty or spelled differently from the plan's word.</summary>
    public static bool NeedsStatusRepair(PlanSheet sheet) => !sheet.Stage.IsNone && sheet.State is { } state && sheet.Status != SheetStates.Name(state);

    /// <summary>For each stage number, the wording most of the project already uses.</summary>
    public static IReadOnlyDictionary<int, string> StageWording(ProjectState state) => StageUses(state).GroupBy(s => s.Number)
        .ToDictionary(g => g.Key, g => g.GroupBy(s => s.Title).OrderByDescending(t => t.Count()).ThenBy(t => t.Key, StringComparer.Ordinal).First().Key);

    private static IEnumerable<Stage> StageUses(ProjectState state) => state.Sheets.Select(s => s.Stage).Concat(state.Elements.Select(e => e.Stage)).Where(s => s.Number > 0);
    private static string Name(PlanSheet sheet) => $"{sheet.Number} {sheet.Name}";
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Qareen.Core;

namespace Qareen.Pane;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (!EqualityComparer<T>.Default.Equals(field, value)) { field = value; Changed(name); } }
}

public sealed class FieldEdit : Observable
{
    private string _text;
    public FieldEdit(Field field) { Field = field; _text = field.Value; }
    public Field Field { get; private set; }
    public string Label => Field.Label;

    /// <summary>A newer value from the project; text the user has not saved stays.</summary>
    public void Take(Field field) { var edited = IsEdited; Field = field; if (!edited) Text = field.Value; }
    public string Text { get => _text; set { Set(ref _text, value ?? ""); Changed(nameof(IsMissing)); } }
    public bool IsMissing => new Field("", Field.Name, Text).IsMissing;
    public bool IsEdited => Text != Field.Value;
}

public sealed class FieldGroup
{
    public FieldGroup(string title, IReadOnlyList<FieldEdit> fields) { Title = title; Fields = fields; }
    public string Title { get; }
    public IReadOnlyList<FieldEdit> Fields { get; }
}

public sealed class LevelEdit : Observable
{
    private string _name, _metres;
    public LevelEdit(LevelRow row)
    {
        Row = row; _name = row.Level.Name; _metres = LevelRules.WriteMetres(row.Level.Metres);
    }
    public LevelRow Row { get; private set; }
    public string Height => Row.HeightAbove is { } h ? $"بينهما {LevelRules.WriteMetres(h)} م" : "";

    /// <summary>Newer values from the project; text the user has not saved stays.</summary>
    public void Take(LevelRow row)
    {
        bool named = Name != Row.Level.Name, moved = Metres != LevelRules.WriteMetres(Row.Level.Metres);
        Row = row;
        if (!named) Name = row.Level.Name;
        if (!moved) Metres = LevelRules.WriteMetres(row.Level.Metres);
        Changed(nameof(Height));
    }
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
    public string Metres { get => _metres; set => Set(ref _metres, value ?? ""); }
    public bool IsEdited => Name != Row.Level.Name || Metres != LevelRules.WriteMetres(Row.Level.Metres);
}

public sealed class ElementTile
{
    public ElementTile(Element element, ImageSource? picture, bool canDraw) { Element = element; Picture = picture; CanDraw = canDraw; }
    public Element Element { get; }
    public ImageSource? Picture { get; }
    public bool CanDraw { get; }
}

public sealed class PackageRow
{
    public PackageRow(Package package, IReadOnlyList<PlanSheet> all, bool isPlanned)
    {
        CanIssue = isPlanned && package.SheetKeys.Count > 0;
        Name = package.Name; Count = $"{package.SheetKeys.Count} لوحة";
        var open = package.Unfinished(all);
        Note = package.SheetKeys.Count == 0 ? "لا لوحات في هذه المجموعة" : !isPlanned ? "" : open.Count == 0 ? "كل لوحاتها مكتملة" : $"غير مكتملة: {string.Join("، ", open.Take(6).Select(s => s.Number))}{(open.Count > 6 ? " وغيرها" : "")}";
        CanExport = package.SheetKeys.Count > 0;
    }
    public string Name { get; }
    public string Count { get; }
    public string Note { get; }
    public bool CanExport { get; }

    /// <summary>A formal issue writes into the template's own sheet parameters.</summary>
    public bool CanIssue { get; }
}

public sealed class FindingRow
{
    public FindingRow(Finding finding) => Finding = finding;
    public Finding Finding { get; }
    public string Title => Finding.Title;
    public int Count => Finding.Places.Count;
    public string Places => string.Join("\n", Finding.Places.Take(8)) + (Count > 8 ? $"\nو{Count - 8} غيرها" : "");
    public bool CanRepair => Finding.Repair != Repair.None;
    public string RepairLabel => Finding.Repair switch { Repair.LevelPlans => "أنشئ المساقط", Repair.FullPackage => "أكملها", Repair.PrivateData => "انزعها كلها", Repair.Leftovers => "احذفها", Repair.OpeningTwins => "ادمجها", Repair.OpeningNames => "اضبطها", Repair.RoomNames => "أظهرها", _ => "وحّدها" };
    public bool CanShow => Finding.Keys.Count > 0;
    public bool CanGo => Finding.Station != Station.Audit && !CanShow;
}

public sealed class SoulRow
{
    public SoulRow(SoulLine line, string heading) { Line = line; Heading = heading; }
    public SoulLine Line { get; }

    /// <summary>The area's name above its first line; empty on the others.</summary>
    public string Heading { get; }
    public string Mark => Line.Verdict switch { Verdict.Good => "سليم", Verdict.Look => "راجعه", Verdict.Weak => "حسّنه", _ => "ناقص" };
    public bool CanFix => Line.Fix != SoulFix.None && Line.NeedsWork;
    public string FixLabel => Line.Fix switch { SoulFix.Metric => "حوّله إلى متري", SoulFix.Place => "اختر المدينة", _ => "أنشئ المساقط" };
    public bool CanSet => Line.Dialog.Length > 0;
    public bool CanShow => Line.Keys.Count > 0;
    public bool HasActions => CanFix || CanSet || CanShow;
}

/// <summary>A row the user turns on or off before agreeing.</summary>
public abstract class ChoiceRow : Observable
{
    private bool _isOn;
    protected ChoiceRow(bool isOn) => _isOn = isOn;
    public bool IsOn { get => _isOn; set => Set(ref _isOn, value); }
}

public sealed class GiftRow : ChoiceRow
{
    public GiftRow(Gift gift) : base(true) => Gift = gift;
    public Gift Gift { get; }
    public string Title => Gift.Title;
    public string Names => Gift.Names.Count == 0 ? "موجودة كلها في ملفك" : $"{Gift.Names.Count}: {SoulRules.Names(Gift.Names, 5)}";
    public bool CanSkip => !Gift.IsRequired;
}

/// <summary>On means it goes.</summary>
public sealed class SpareRow : ChoiceRow
{
    public SpareRow(Advice advice, bool delete, string heading) : base(delete) { Advice = advice; Heading = heading; }
    public Advice Advice { get; }
    public string Heading { get; }
    public string Name => Advice.Spare.Name;
    public string Note => (Advice.Spare.Category.Length > 0 ? Advice.Spare.Category + "، " : "") + Advice.Reason;
}

public sealed class StepRow : ChoiceRow
{
    public StepRow(Suggestion step) : base(true) => Step = step;
    public Suggestion Step { get; }
}

/// <summary>State of the panel. Text the user has not saved survives refreshes coming from Revit.</summary>
public sealed class PanelModel : Observable
{
    private ProjectState _state = new();
    private IReadOnlyDictionary<string, ImageSource> _pictures = new Dictionary<string, ImageSource>();
    private Station _station = Station.Client;
    private string _search = "", _message = "", _mainText = "", _accentText = "", _newLevelName = "", _newLevelHeight = "3.60";
    private bool _allElements, _isError, _identityEdited;
    private string? _logoFile;
    private IssuePurpose? _purpose;
    private ImageSource? _logo, _savedLogo;

    public ProjectState State => _state;
    public bool IsFromTemplate => _state.IsFromTemplate;
    /// <summary>A project or template the companion can read; not a family, and not an empty screen.</summary>
    public bool HasFile => _state.ProjectKey.Length > 0 && !_state.IsFamily;
    public string StrangerTitle => _state.IsFamily ? "المفتوح عائلة وليس مشروعًا" : "لا يوجد مشروع مفتوح";

    /// <summary>The template chosen for new projects, remembered between sessions.</summary>
    public string? TemplateFile { get; set; }
    public string HeadTitle => IsFromTemplate ? OfficeName : ProjectName;
    public string HeadLine => IsFromTemplate ? ProjectName : _state.FileName;
    public string OfficeName => _state.OfficeName.Length > 0 ? _state.OfficeName : "اسم المكتب";
    public string ProjectName => _state.ProjectName.Length > 0 ? _state.ProjectName : "مشروع بلا اسم";
    public string ViewName => _state.ViewName.Length > 0 ? _state.ViewName : "لا يوجد منظر مفتوح";

    public Station Station { get => _station; set { Set(ref _station, value); Changed(nameof(Page)); } }
    public int Page => NeedsTemplate ? NeedsTemplatePage : (int)(IsSoulOpen ? Station.Soul : _station);

    /// <summary>Follows the last station in the panel.</summary>
    private const int NeedsTemplatePage = (int)Station.Soul + 1;

    /// <summary>Two stations live on what only the template has; every other one serves any file.</summary>
    public bool NeedsTemplate => !IsFromTemplate && _station is Station.Elements or Station.Identity;

    /// <summary>The agreement check compares with the template, so a file from elsewhere gets its settings checked instead.</summary>
    public bool IsSoulOpen => HasFile && (_station == Station.Soul || _station == Station.Audit && !IsFromTemplate);

    private string _sentence = "";
    public string Sentence { get => _sentence; set { Set(ref _sentence, value ?? ""); Understand(); } }
    public IReadOnlyList<Suggestion> Suggestions { get; private set; } = [];
    public string SentenceHint { get; private set; } = "اكتب ما تريد";
    public bool NotUnderstood => _sentence.Trim().Length > 1 && Suggestions.Count == 0;
    private void Understand() { Suggestions = CommandLine.Read(_sentence, _state, 4); Changed(nameof(Suggestions)); Changed(nameof(NotUnderstood)); }

    public WorkPlan Plan { get; private set; } = new([]);
    public PlanSheet? OpenSheet { get; private set; }
    public PlanSheet? Next => Plan.Next;
    public string FootCaption => OpenSheet != null ? "رقم اللوحة" : IsFromTemplate ? "إنجاز الخطة" : "عدد اللوحات";
    public string FootNumber => OpenSheet?.Number ?? (IsFromTemplate ? $"{Plan.Percent}%" : _state.Sheets.Count.ToString());
    public string FootLine => !IsFromTemplate ? $"عدد المناسيب: {_state.Levels.Count}" : $"{Plan.Done} من {Plan.Total} لوحة مكتملة";

    public IReadOnlyList<FieldGroup> FieldGroups { get; private set; } = [];
    public IReadOnlyList<LevelEdit> Levels { get; private set; } = [];
    private string? _levelKey;
    public string? SelectedLevelKey { get => _levelKey; set { Set(ref _levelKey, value); Changed(nameof(SelectedLevel)); } }
    public LevelEdit? SelectedLevel => Levels.FirstOrDefault(l => l.Row.Level.Key == _levelKey);

    /// <summary>The levels under the names being typed, at the heights the project has.</summary>
    public IReadOnlyList<LevelInfo> SectionLevels => Levels.Select(l => new LevelInfo(l.Row.Level.Key, l.Name, l.Row.Level.Metres)).ToList();
    public IReadOnlyDictionary<string, double> EditedLevels => Levels.Where(l => l.IsEdited).Select(l => (l.Row.Level.Key, Metres: LevelRules.ReadMetres(l.Metres))).Where(l => l.Metres != null).ToDictionary(l => l.Key, l => l.Metres!.Value);
    public bool HasLevelEdits => Levels.Any(l => l.IsEdited);
    public void MoveLevel(string key, double metres) { SelectedLevelKey = key; if (SelectedLevel is { } level) level.Metres = LevelRules.WriteMetres(metres); }
    public void ResetLevels() { foreach (var l in Levels) { l.Name = l.Row.Level.Name; l.Metres = LevelRules.WriteMetres(l.Row.Level.Metres); } }
    private void OnLevelEdit(object? sender, PropertyChangedEventArgs e) { Changed(nameof(SectionLevels)); Changed(nameof(EditedLevels)); Changed(nameof(HasLevelEdits)); }

    private bool _names;
    public bool ShowNames { get => _names; set { Set(ref _names, value); Changed(nameof(SheetsSwitch)); } }
    public string SheetsSwitch => _names ? "اعرضها مصغّرة" : "اعرضها بالأسماء";

    public IReadOnlyList<ElementTile> Elements { get; private set; } = [];
    public IReadOnlyList<PackageRow> Packages { get; private set; } = [];
    public IReadOnlyList<FindingRow> Findings { get; private set; } = [];
    public AuditFacts Facts { get; private set; } = new();
    public IReadOnlyDictionary<string, SheetPicture> Layouts { get; private set; } = new Dictionary<string, SheetPicture>();
    public string AuditLine => Findings.Count == 0 ? "كل شيء متطابق" : $"ملاحظات المطابقة: {Findings.Count}";
    public bool AllMatch => Findings.Count == 0;

    public IReadOnlyList<SoulLine> Soul { get; private set; } = [];
    public IReadOnlyList<SoulRow> SoulRows { get; private set; } = [];
    public SoulRow? SoulFirst { get; private set; }
    public bool HasSoulFirst => SoulFirst != null;
    private bool _allSettings;
    public bool AllSettings { get => _allSettings; set { _allSettings = value; ArrangeSoul(); } }
    public string SoulCaption => AllSettings ? $"كل الإعدادات ({Soul.Count})" : Soul.Count == 0 ? "يُفحص الملف…" : $"ما يحتاج نظرًا ({SoulRows.Count})";
    public string SoulSwitch => AllSettings ? "اعرض ما يحتاج نظرًا فقط" : "اعرض كل الإعدادات";
    public void ShowSoul(IReadOnlyList<SoulLine> lines) { Soul = lines; ArrangeSoul(); }

    private void ArrangeSoul()
    {
        SoulFirst = SoulRules.First(Soul) is { } first ? new SoulRow(first, "") : null;
        SoulRows = Soul.Where(l => AllSettings || l.Verdict != Verdict.Good).GroupBy(l => l.Area).SelectMany(g => g.Select((l, i) => new SoulRow(l, i == 0 ? SoulRules.AreaTitle(g.Key) : ""))).ToList();
        Changed("");
    }

    /// <summary>Each of these lists waits for the user's yes and covers the settings meanwhile.</summary>
    public IReadOnlyList<GiftRow> Gifts { get; private set; } = [];
    public IReadOnlyList<SpareRow> Spares { get; private set; } = [];
    public IReadOnlyList<StepRow> Steps { get; private set; } = [];
    public bool HasGifts => Gifts.Count > 0;
    public bool HasSpares => Spares.Count > 0;
    public bool HasSteps => Steps.Count > 0;
    public bool CanTakeGifts => !(_state.IsFromTemplate && _state.IsTemplateFile);
    public string GiftAction => _state.IsFromTemplate ? "حدّثه من التمبلت" : "ألبسه روح التمبلت";

    public void ShowGifts(IReadOnlyList<Gift>? gifts) { Gifts = gifts?.Select(g => new GiftRow(g)).ToList() ?? []; if (HasGifts) Station = Station.Soul; Changed(""); }
    public IReadOnlyList<GiftKind> ChosenGifts => Gifts.Where(g => g.IsOn || !g.CanSkip).Select(g => g.Gift.Kind).ToList();

    public void ShowSpares(IReadOnlyList<Advice>? advice, IReadOnlyList<string>? marked = null)
    {
        SpareKind? last = null;
        var rows = new List<SpareRow>();
        foreach (var a in advice ?? [])
        {
            rows.Add(new SpareRow(a, marked is null ? a.Delete : marked.Contains(a.Spare.Key), a.Spare.Kind == last ? "" : SortRules.KindTitle(a.Spare.Kind)));
            last = a.Spare.Kind;
        }
        Spares = rows;
        foreach (var row in rows) row.PropertyChanged += (_, _) => { Changed(nameof(SpareAction)); Changed(nameof(CanDelete)); Changed(nameof(SpareLine)); };
        if (rows.Count > 0) Station = Station.Soul;
        if (advice is { Count: 0 }) Say("لا يوجد في الملف ما هو غير مستخدم.");
        Changed("");
    }
    public IReadOnlyList<string> Leaving => Spares.Where(s => s.IsOn).Select(s => s.Advice.Spare.Key).ToList();
    public bool CanDelete => Spares.Any(s => s.IsOn);
    public string SpareLine => $"يبقى {Spares.Count(s => !s.IsOn)}، ويُحذف {Leaving.Count}";
    public string SpareAction => $"احذف المحدد ({Leaving.Count})";
    public void MarkSpares(bool suggested) { foreach (var row in Spares) row.IsOn = suggested && row.Advice.Delete; }

    private bool _assistant;
    public bool IsAssistantOpen { get => _assistant; set => Set(ref _assistant, value); }

    public string StepsFrom { get; private set; } = "";
    public string StepsUnclear { get; private set; } = "";
    public IReadOnlyList<string> StepsDelete { get; private set; } = [];
    public string StepsDeleteLine => StepsDelete.Count == 0 ? "" : $"ويقترح حذف {StepsDelete.Count} من غير المستخدم. تراجعها بعد تنفيذ هذه الخطوات.";
    public void ShowSteps(IReadOnlyList<Suggestion>? steps, string from = "", IReadOnlyList<string>? unclear = null, IReadOnlyList<string>? delete = null)
    {
        Steps = steps?.Select(s => new StepRow(s)).ToList() ?? [];
        if (Steps.Count > 0) Station = Station.Soul;
        StepsFrom = from; StepsDelete = delete ?? [];
        StepsUnclear = unclear is { Count: > 0 } ? "لم أفهم من رده: " + SoulRules.Names(unclear, 5) : "";
        Changed("");
    }

    private IReadOnlyDictionary<string, string> _numbers = new Dictionary<string, string>();

    /// <summary>Set by the panel: puts the text on the clipboard and answers what to tell the user.</summary>
    public Func<string, string>? TakeBrief { get; set; }
    public string OfferBrief(IReadOnlyList<SoulLine> settings, IReadOnlyList<Advice> spares)
    {
        _numbers = Assistant.Number(spares);
        return TakeBrief?.Invoke(Assistant.Brief(_state, settings, Findings.Select(f => f.Finding).ToList(), spares)) ?? "";
    }
    public Reply ReadReply(string text) => Assistant.Read(text, _state, _numbers);

    public string Search { get => _search; set { Set(ref _search, value ?? ""); ShowElements(); } }
    public bool AllElements { get => _allElements; set { Set(ref _allElements, value); ShowElements(); } }
    public string ElementsCaption { get; private set; } = "";

    public string NewLevelName { get => _newLevelName; set => Set(ref _newLevelName, value ?? ""); }
    public string NewLevelHeight { get => _newLevelHeight; set => Set(ref _newLevelHeight, value ?? ""); }

    public string Message { get => _message; private set => Set(ref _message, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }

    public string MainText { get => _mainText; set { Set(ref _mainText, value ?? ""); _identityEdited = true; Repaint(); } }
    public string AccentText { get => _accentText; set { Set(ref _accentText, value ?? ""); _identityEdited = true; Repaint(); } }
    public string? LogoFile => _logoFile;
    public ImageSource? Logo { get => _logo; private set => Set(ref _logo, value); }

    /// <summary>The colours on show: what is being typed when it is valid, otherwise what the template has.</summary>
    public Ink Main => Ink.Parse(MainText) ?? _state.Main;
    public Ink Accent => Ink.Parse(AccentText) ?? _state.Accent;
    public string IdentityProblem => Ink.Parse(MainText) is null || Ink.Parse(AccentText) is null ? "اكتب اللون بصيغة مثل ‎#1F3A34‎" : IdentityRules.Problem(Main, Accent) ?? "";
    public bool CanApplyIdentity => IdentityProblem.Length == 0;

    /// <summary>The panel wears the new pair only when it is readable.</summary>
    public (Ink Main, Ink Accent) Worn => CanApplyIdentity ? (Main, Accent) : (_state.Main, _state.Accent);

    /// <summary>Raised when the panel must repaint itself in new identity colours.</summary>
    public event Action? Repainted;

    /// <summary>The issue waiting for the user's yes, or null.</summary>
    public IssueCheck? Issue { get; private set; }
    public IReadOnlyList<FindingRow> IssueNotes { get; private set; } = [];
    public bool HasIssue => Issue != null;
    public string IssueTitle => Issue is null ? "" : $"إصدار «{Issue.PackageName}»";
    public IssuePurpose? Purpose { get => _purpose; set { Set(ref _purpose, value); Changed(nameof(IssueLine)); Changed(nameof(PurposeText)); } }
    public string PurposeText => _purpose?.Title ?? "كما هو على كل لوحة";
    public string IssueLine => Issue is null ? "" : $"{Issue.SheetCount} لوحة بالمراجعة {Issue.Request(Purpose).Revision}{(Issue.IsFirst ? "، أول إصدار" : "")}";
    public string IssueAction => Issue?.Typed is null ? "أصدر الآن" : "استبدل النص وأصدر";

    public void ShowIssue(IssueCheck? check)
    {
        Issue = check;
        _purpose = check?.Purpose is { } now ? IssuePurpose.All.FirstOrDefault(p => p.Code == now.Code) : null;
        IssueNotes = check is null ? [] : check.Blockers.Concat(check.Typed is { } typed ? [typed] : []).Concat(check.Warnings).Select(f => new FindingRow(f)).ToList();
        Changed("");
    }

    public IReadOnlyList<FindingRow> MutamadNotes { get; private set; } = [];
    public string MutamadLine { get; private set; } = MutamadIntro;
    private const string MutamadIntro = "رموز المنصة الرسمية للغرف والأبواب والنوافذ والأدوار والدرج والسور، مع فحص الأبعاد.";

    public void MutamadChecked(IReadOnlyList<Finding> findings)
    {
        MutamadNotes = findings.Select(f => new FindingRow(f)).ToList();
        MutamadLine = findings.Count == 0 ? "لا مخالفة فيما فحصه القرين." : $"ملاحظات قبل الرفع: {findings.Count}";
        Changed(nameof(MutamadNotes)); Changed(nameof(MutamadLine));
    }

    /// <summary>Null facts or layouts mean they were not read this time; the last ones stay for the same project.</summary>
    public void Load(ProjectState state, AuditFacts? facts, IReadOnlyDictionary<string, ImageSource> pictures, ImageSource? logo, IReadOnlyDictionary<string, SheetPicture>? layouts = null)
    {
        var sameProject = state.ProjectKey == _state.ProjectKey;
        // Rows are kept, not rebuilt, so a refresh never takes the cursor from the box being typed in.
        var fields = sameProject ? FieldGroups.SelectMany(g => g.Fields).ToDictionary(f => f.Field.Key) : [];
        var rows = sameProject ? Levels.ToDictionary(l => l.Row.Level.Key) : [];
        if (!sameProject)
        {
            _identityEdited = false; _logoFile = null; _search = ""; _sentence = ""; Message = ""; IsError = false;
            Facts = new AuditFacts(); Layouts = new Dictionary<string, SheetPicture>();
            _levelKey = null; Issue = null; IssueNotes = []; MutamadNotes = []; MutamadLine = MutamadIntro;
            _assistant = false; Soul = []; SoulRows = []; SoulFirst = null; Gifts = []; Spares = []; Steps = []; StepsDelete = []; _numbers = new Dictionary<string, string>();
        }
        Facts = facts ?? Facts;
        Layouts = layouts ?? Layouts;
        _state = state;
        _pictures = pictures;
        _savedLogo = logo;

        Plan = new WorkPlan(state.Sheets);
        OpenSheet = state.Sheets.FirstOrDefault(s => s.Key == state.OpenSheetKey);
        FieldEdit FieldFor(Field f) { if (!fields.TryGetValue(f.Key, out var row)) return new FieldEdit(f); row.Take(f); return row; }
        LevelEdit LevelFor(LevelRow r) { if (!rows.TryGetValue(r.Level.Key, out var row)) { row = new LevelEdit(r); row.PropertyChanged += OnLevelEdit; } else row.Take(r); return row; }
        var groups = FieldRules.Arrange(state.Fields).Select(g => new FieldGroup(g.Title, g.Fields.Select(FieldFor).ToList())).ToList();
        if (!groups.SelectMany(g => g.Fields).SequenceEqual(FieldGroups.SelectMany(g => g.Fields))) FieldGroups = groups;
        var levels = LevelRules.Arrange(state.Levels).Select(LevelFor).ToList();
        if (!levels.SequenceEqual(Levels)) Levels = levels;
        Packages = state.Packages.Select(p => new PackageRow(p, state.Sheets, state.IsFromTemplate)).ToList();
        Findings = state.IsFromTemplate ? Audit.Run(state, Facts).Select(f => new FindingRow(f)).ToList() : [];
        if (!_identityEdited) { _mainText = state.Main.ToString(); _accentText = state.Accent.ToString(); }
        if (_logoFile is null) _logo = logo;
        SentenceHint = CommandLine.Examples(state) is { Count: > 0 } examples ? "مثل: " + InArabicOrder(examples.FirstOrDefault(e => e.StartsWith("ارفع", StringComparison.Ordinal)) ?? examples[0]) : "اكتب ما تريد";
        Suggestions = CommandLine.Read(_sentence, state, 4);
        ShowElements();
        Changed("");
        Repaint();
    }

    /// <summary>After a Latin name such as "Level 2" the next number would join it and change places.</summary>
    private string InArabicOrder(string text) => _state.Levels.Where(l => l.Name.Length > 0 && !GiftRules.IsArabic(l.Name)).Aggregate(text, (t, l) => t.Replace(l.Name + " ", l.Name + "\u200F "));

    /// <summary>The last thing that failed, for a report the user may write.</summary>
    public string LastProblem { get; private set; } = "";
    public void Say(string text, bool isError = false) { if (isError) LastProblem = new Veil(_state).Hide(text); IsError = isError; Message = text; }

    public void ChooseLogo(string file, ImageSource picture) { _logoFile = file; Logo = picture; }

    /// <summary>Called when the identity reached the sheets: from now on the template's values are the truth again.</summary>
    public void IdentityApplied() { _identityEdited = false; _logoFile = null; }

    public void ResetIdentity()
    {
        IdentityApplied();
        _mainText = _state.Main.ToString(); _accentText = _state.Accent.ToString();
        Logo = _savedLogo;
        Changed(nameof(MainText)); Changed(nameof(AccentText));
        Repaint();
    }

    public IReadOnlyDictionary<string, string> EditedFields() => FieldGroups.SelectMany(g => g.Fields).Where(f => f.IsEdited).ToDictionary(f => f.Field.Key, f => f.Text.Trim());

    /// <summary>The levels as typed, or null after explaining what is wrong.</summary>
    public IReadOnlyList<LevelInfo>? ReadLevels()
    {
        var levels = new List<LevelInfo>();
        foreach (var level in Levels)
        {
            // An untouched level keeps its exact value: the text shows millimetres, the model may hold more.
            var metres = level.Metres == LevelRules.WriteMetres(level.Row.Level.Metres) ? level.Row.Level.Metres : LevelRules.ReadMetres(level.Metres);
            if (metres is not { } value) { Say($"ارتفاع غير مفهوم: {level.Name}", true); return null; }
            levels.Add(new LevelInfo(level.Row.Level.Key, level.Name.Trim(), value));
        }
        if (LevelRules.Problem(levels) is not { } problem) return levels;
        Say(problem, true);
        return null;
    }

    /// <summary>The level to add above the highest one, or null after explaining what is wrong.</summary>
    public LevelInfo? ReadNewLevel()
    {
        if (LevelRules.ReadMetres(NewLevelHeight) is not { } height || height <= 0) { Say("اكتب ارتفاع الدور بالمتر، مثل 3.60", true); return null; }
        var top = _state.Levels.Count == 0 ? 0 : _state.Levels.Max(l => l.Metres);
        var added = new LevelInfo("", NewLevelName.Trim(), top + height);
        if (LevelRules.Problem([.. _state.Levels, added]) is not { } problem) return added;
        Say(added.Name.Length == 0 ? "اكتب اسم المنسوب الجديد." : problem, true);
        return null;
    }

    private void ShowElements()
    {
        var stage = ViewRules.StageOf(_state.ViewRole);
        var offered = ElementRules.Offer(_state.Elements, stage, AllElements, Search);
        Elements = offered.Select(e => new ElementTile(e, _pictures.TryGetValue(e.Key, out var p) ? p : null, ViewRules.Accepts(_state.ViewRole, e.IsDetail))).ToList();
        ElementsCaption = $"{offered.Count} من {_state.Elements.Count}";
        Changed(nameof(Elements)); Changed(nameof(ElementsCaption));
    }

    private void Repaint() { Changed(nameof(IdentityProblem)); Changed(nameof(CanApplyIdentity)); Repainted?.Invoke(); }
}

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Qareen.Core;
using Qareen.Pane;

namespace Qareen.Revit;

/// <summary>A refusal the user can act on; its text is shown as it is.</summary>
internal sealed class Refused : Exception { public Refused(string message) : base(message) { } }

/// <summary>
/// Carries the panel's requests into Revit. The panel is always open, so every request waits for Revit's permission
/// (<see cref="ExternalEvent"/>); each one is a single undo step, and a failure leaves the project as it was.
/// </summary>
internal sealed class Companion : ICompanion, IExternalEventHandler
{
    private readonly PanelModel _model;
    private readonly Reader _reader = new();
    private readonly ExternalEvent _event;
    private readonly ConcurrentQueue<Request> _requests = new();
    private readonly DispatcherTimer _waiting = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly List<(Document Document, string Key)> _open = [];
    private Document? _shown;
    private readonly Dispatcher _panel = Dispatcher.CurrentDispatcher;
    private BridgeServer? _bridge;

    public Companion(PanelModel model)
    {
        _model = model;
        _event = ExternalEvent.Create(this);
        // Revit holds requests back while a command or a sketch is open; say so instead of looking dead.
        _waiting.Tick += (_, _) => { _waiting.Stop(); if (!_requests.IsEmpty) _model.Say("Revit مشغول بأمر مفتوح. أنهِه أو اضغط Esc، وسيُنفَّذ طلبك وحده."); };
        try
        {
            if (File.Exists(Memory) && File.ReadAllText(Memory).Trim() is { } known && File.Exists(known)) _model.TemplateFile = known;
            // The installer brings the template; it is a 2026 file, which earlier years cannot open.
            else if (typeof(Document).Assembly.GetName().Version is { Major: >= 26 } && File.Exists(Installed)) _model.TemplateFile = Installed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The template is simply asked for again. */ }
        IdentityWriter.Tidy();
        if (File.Exists(LinkMark)) _bridge = new BridgeServer(Answer);
    }

    private sealed class Request
    {
        public Request(string id, string? project, Func<UIApplication, string?> run) { Id = id; Project = project; Run = run; }
        public string Id { get; }

        /// <summary>The project the user was looking at; null when the request suits any.</summary>
        public string? Project { get; }
        public Func<UIApplication, string?> Run { get; }
    }

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Qareen");

    private static string Installed => Path.Combine(Folder, "Template", "Template ARCH-AR-2026.rte");

    /// <summary>Where the template chosen for new projects is remembered.</summary>
    private static string Memory => Path.Combine(Folder, "template.txt");

    /// <summary>The user's answer about new versions and the last one seen.</summary>
    internal static string NewsFile => Path.Combine(Folder, "news.txt");

    /// <summary>Kept while the user prefers the panel closed.</summary>
    private static string ClosedMark => Path.Combine(Folder, "closed.txt");
    public static bool StaysClosed
    {
        get => File.Exists(ClosedMark);
        set
        {
            try { if (value) { Directory.CreateDirectory(Folder); File.WriteAllText(ClosedMark, ""); } else File.Delete(ClosedMark); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Only the preference is lost. */ }
        }
    }

    /// <summary>Kept while the user allows assistants on this computer to connect.</summary>
    private static string LinkMark => Path.Combine(Folder, "linked.txt");
    public bool IsLinked
    {
        get => _bridge != null;
        set
        {
            if (value == IsLinked) return;
            if (value) _bridge = new BridgeServer(Answer); else { _bridge!.Dispose(); _bridge = null; }
            try { if (value) { Directory.CreateDirectory(Folder); File.WriteAllText(LinkMark, ""); } else File.Delete(LinkMark); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The choice holds until Revit closes. */ }
        }
    }

    public bool IsStale { get; private set; } = true;
    public void MarkStale() => IsStale = true;
    public bool Knows(Document doc) => _open.Any(o => o.Document.IsValidObject && o.Document.Equals(doc));
    public string GetName() => "Qareen";

    /// <summary>One key per open document for the whole session, so saving under a new name does not look like another project.</summary>
    private string KeyOf(Document doc)
    {
        _open.RemoveAll(o => !o.Document.IsValidObject);
        if (_open.FirstOrDefault(o => o.Document.Equals(doc)).Key is { } known) return known;
        var key = Guid.NewGuid().ToString("N");
        _open.Add((doc, key));
        return key;
    }

    /// <summary>Only changes the panel shows make it read again; drawing walls does not.</summary>
    public void Watch(DocumentChangedEventArgs e)
    {
        if (IsStale) return;
        var doc = e.GetDocument();
        if (_shown is not { IsValidObject: true } shown || !shown.Equals(doc)) return;
        var touched = e.GetAddedElementIds().Concat(e.GetModifiedElementIds()).ToList();
        IsStale = e.GetDeletedElementIds().Count > 0 || touched.Count > 300
            || touched.Any(id => doc.GetElement(id) is ElementType or View or Level or ProjectInfo or ViewSheetSet or Viewport or ScheduleSheetInstance);
    }

    /// <summary><paramref name="audit"/> also runs the slower checks; without it the last results stay.</summary>
    public void Load(UIApplication app, bool audit)
    {
        IsStale = false;
        try
        {
            if (app.ActiveUIDocument is not { } ui) { _shown = null; _model.Load(new ProjectState(), null, _reader.Pictures, null, null); return; }
            _shown = ui.Document;
            var key = KeyOf(ui.Document);
            var read = _reader.Read(ui, key, audit || key != _model.State.ProjectKey);
            _model.Load(read.State, read.Facts, _reader.Pictures, read.Logo, read.Layouts);
            // The full checklist costs more, so it is read where it is shown.
            if (_model.IsSoulOpen && (audit || _model.Soul.Count == 0)) _model.ShowSoul(SoulRules.Run(SoulReader.Read(ui.Document)));
        }
        catch (Exception error) { _model.Say("تعذّرت قراءة المشروع: " + error.Message, true); }
    }

    /// <summary>One request each time, so a long one never holds the others and Revit together.</summary>
    public void Execute(UIApplication app)
    {
        if (!_requests.TryDequeue(out var request)) return;
        string? done = null;
        var failed = false;
        try
        {
            if (request.Project != null && (app.ActiveUIDocument is not { } ui || KeyOf(ui.Document) != request.Project)) throw new Refused("صار أمامك مشروع آخر، فلم يُنفَّذ الطلب. أعد الضغط إن أردته هنا.");
            done = request.Run(app);
        }
        catch (Refused refusal) { (done, failed) = (refusal.Message, true); }
        catch (Exception error) { (done, failed) = ("لم يقبل Revit العملية ولم يتغير شيء: " + error.Message, true); }
        // Steps after a failed one may rely on it. Questions from an assistant change nothing, so they stay.
        if (failed)
        {
            var waiting = new List<Request>();
            while (_requests.TryDequeue(out var next)) waiting.Add(next);
            foreach (var next in waiting.Where(r => r.Id.StartsWith(BridgeId, StringComparison.Ordinal))) _requests.Enqueue(next);
            var dropped = waiting.Count - _requests.Count;
            if (dropped > 0) done += $"\nولم تُنفَّذ الخطوات التالية وعددها {dropped}.";
        }
        // Read first: opening another project clears the message line.
        Load(app, true);
        if (done != null) _model.Say(done, failed);
        if (!_requests.IsEmpty) _event.Raise();
    }

    /// <summary>A second press on a waiting button changes nothing.</summary>
    private void Ask(string id, Func<UIApplication, string?> run, bool anyProject = false)
    {
        if (_requests.Any(r => r.Id == id)) return;
        _requests.Enqueue(new Request(id, anyProject ? null : _model.State.ProjectKey, run));
        if (_event.Raise() is ExternalEventRequest.Denied) { while (_requests.TryDequeue(out _)) { } _model.Say("Revit لا يستقبل الطلبات الآن. أعد المحاولة بعد لحظات.", true); return; }
        _waiting.Stop(); _waiting.Start();
    }

    private static UIDocument Active(UIApplication app) => app.ActiveUIDocument ?? throw new Refused("افتح مشروعًا أولًا.");

    private void Edit(string id, string name, Func<Document, string> change) => Ask(id, app =>
    {
        var doc = Active(app).Document;
        return Change(doc, name, () => change(doc));
    });

    public void Refresh() => Ask("refresh", app => { Load(app, true); return _model.AllMatch && !_model.IsSoulOpen ? "كل شيء متطابق." : "اكتمل الفحص."; }, anyProject: true);

    public void Draw(string elementKey) => Ask("draw " + elementKey, app =>
    {
        var ui = Active(app);
        var type = Find<ElementType>(ui.Document, elementKey);
        if (!ui.CanPlaceElementType(type)) throw new Refused($"لا يسمح Revit ببدء رسم «{type.Name}» من هنا. اختره من قائمة الأنواع في أمره.");
        // Clicking the panel does not always hand the active view back to the drawing.
        if (ui.ActiveGraphicalView is { } view && ui.ActiveView?.Id != view.Id) ui.ActiveView = view;
        ui.PostRequestForElementTypePlacement(type);
        return "";
    });

    public void InsertNote() => Ask("note", app =>
    {
        if (Reader.RoleOf(Active(app).ActiveGraphicalView) is ViewRole.None or ViewRole.Sheet or ViewRole.Schedule) throw new Refused("افتح مسقطًا أو واجهة أو قطاعًا لإدراج ملاحظة.");
        var command = RevitCommandId.LookupPostableCommandId(PostableCommand.UserKeynote);
        if (command is null || !app.CanPostCommand(command)) throw new Refused("افتح مسقطًا أو واجهة أو قطاعًا لإدراج ملاحظة.");
        app.PostCommand(command);
        return "";
    });

    public void Open(string sheetKey) => Ask("open " + sheetKey, app => { var ui = Active(app); ui.RequestViewChange(Find<ViewSheet>(ui.Document, sheetKey)); return ""; });

    public void OpenPlanOf(string levelKey) => Ask("plan " + levelKey, app =>
    {
        var ui = Active(app);
        var doc = ui.Document;
        var level = Find<Level>(doc, levelKey);
        ui.RequestViewChange(PlanOf(doc, level) ?? throw new Refused($"لا يوجد مسقط للمنسوب «{level.Name}»."));
        return "";
    });

    public void Show(IReadOnlyList<string> elementKeys) => Ask("show " + string.Join(",", elementKeys.Take(3)), app =>
    {
        var ui = Active(app);
        var ids = elementKeys.Select(k => ui.Document.GetElement(k)).Where(e => e != null).Select(e => e.Id).ToList();
        if (ids.Count == 0) throw new Refused("العناصر لم تعد موجودة في المشروع.");
        ui.Selection.SetElementIds(ids);
        ui.ShowElements(ids);
        return $"حُدّد {ids.Count} عنصر.";
    });

    public void NewProject(string templateFile, string projectFile) => Ask("new", app =>
    {
        var doc = app.Application.NewProjectDocument(templateFile);
        try { doc.SaveAs(projectFile, new SaveAsOptions { OverwriteExistingFile = true }); }
        finally { doc.Close(false); }
        app.OpenAndActivateDocument(projectFile);
        Remember(templateFile);
        return "بدأ المشروع. اكتب بيانات العميل أولًا.";
    }, anyProject: true);

    public void SetStatus(IReadOnlyList<string> sheetKeys, SheetState state) => Edit("status " + state + string.Join(",", sheetKeys), "حالة اللوحة", doc =>
    {
        var sheets = sheetKeys.Select(k => Find<ViewSheet>(doc, k)).ToList();
        foreach (var sheet in sheets) Write(sheet.get_Parameter(Template.SheetStatus), SheetStates.Name(state), "خطة_الحالة");
        return $"{(sheets.Count == 1 ? sheets[0].SheetNumber : $"{sheets.Count} لوحة")}: {SheetStates.Name(state)}";
    });

    public void SaveFields(IReadOnlyDictionary<string, string> values) => Edit("fields " + string.Join("|", values.Select(v => v.Key + v.Value)), "بيانات المشروع", doc =>
    {
        var info = doc.ProjectInformation;
        var before = info.Number;
        foreach (var pair in values)
        {
            var builtIn = Reader.BuiltIn.FirstOrDefault(b => "built:" + b.Name == pair.Key);
            Write(builtIn.Name != null ? info.get_Parameter(builtIn.Id) : info.get_Parameter(new Guid(pair.Key)), pair.Value, pair.Key);
        }
        // The project number is also the first part of every sheet's container code.
        var codes = info.Number == before ? 0 : CorrectContainers(doc);
        return $"حُفظت البيانات ({values.Count})، وظهرت على اللوحات." + (codes == 0 ? "" : $"\nوانتقل رقم المشروع إلى رمز {codes} لوحة.");
    });

    public void SaveLevels(IReadOnlyList<LevelInfo> levels) => Edit("levels " + string.Join("|", levels.Select(l => l.Key + l.Name + l.Metres)), "المناسيب", doc =>
    {
        var changes = levels.Select(l => (Level: Find<Level>(doc, l.Key), New: l)).ToList();
        var renamed = changes.Where(c => c.Level.Name != c.New.Name).ToList();
        // Two passes let two levels swap their names.
        foreach (var c in renamed) c.Level.Name = "qareen " + c.Level.UniqueId;
        foreach (var c in renamed) c.Level.Name = c.New.Name;
        var moved = changes.Where(c => Math.Abs(c.Level.Elevation * Reader.MetresPerFoot - c.New.Metres) > 1e-6).ToList();
        foreach (var c in moved) c.Level.Elevation = c.New.Metres / Reader.MetresPerFoot;
        return renamed.Count + moved.Count == 0 ? "لا يوجد تعديل للحفظ." : $"حُفظت المناسيب: {renamed.Count} اسم و{moved.Count} ارتفاع. ما هو مربوط بها تحرك معها.";
    });

    public void AddLevel(string name, double metres) => Edit("level " + name + metres, "منسوب جديد", doc =>
    {
        var top = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderByDescending(l => l.Elevation).ToList();
        // Create() counts from the internal origin while Elevation counts from the level type's own base, so the height is set after the type.
        var level = Level.Create(doc, (top.FirstOrDefault()?.ProjectElevation ?? 0) + 1);
        level.Name = name;
        if (top.FirstOrDefault() is { } below) level.ChangeTypeId(below.GetTypeId());
        level.Elevation = metres / Reader.MetresPerFoot;
        return AddPlan(doc, level) ? $"أُضيف «{name}» ومسقطه." : $"أُضيف «{name}» بلا مسقط، لعدم وجود مسقط يُقتدى به.";
    });

    /// <summary>The new plan copies its kind and output template from the nearest level that has one.</summary>
    private static bool AddPlan(Document doc, Level level)
    {
        var pattern = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().Where(l => l.Id != level.Id)
            .OrderBy(l => Math.Abs(l.Elevation - level.Elevation)).Select(l => PlanOf(doc, l)).FirstOrDefault(p => p != null);
        if (pattern is null) return false;
        var plan = ViewPlan.Create(doc, pattern.GetTypeId(), level.Id);
        if (pattern.ViewTemplateId != ElementId.InvalidElementId) plan.ViewTemplateId = pattern.ViewTemplateId;
        return true;
    }

    private static int CorrectContainers(Document doc)
    {
        var count = 0;
        foreach (var sheet in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().ToList())
        {
            if (sheet.get_Parameter(Template.SheetContainer) is not { } code || ContainerRules.Corrected(code.AsString() ?? "", doc.ProjectInformation.Number) is not { } corrected) continue;
            Write(code, corrected, "رمز_الحاوية_ISO19650");
            count++;
        }
        return count;
    }

    public void ApplyViewTemplate(string templateKey) => Ask("template " + templateKey, app =>
    {
        var ui = Active(app);
        var view = ui.ActiveGraphicalView;
        var template = Find<View>(ui.Document, templateKey);
        if (view is null || !view.IsValidViewTemplate(template.Id)) throw new Refused("هذا القالب لا يناسب المنظر المفتوح.");
        return Change(ui.Document, "إخراج المنظر", () => { view.ViewTemplateId = template.Id; return $"إخراج المنظر الآن: {template.Name}"; });
    });

    public void ExportPdf(string packageName) => Ask("pdf " + packageName, app =>
    {
        var doc = Active(app).Document;
        var set = new FilteredElementCollector(doc).OfClass(typeof(ViewSheetSet)).Cast<ViewSheetSet>().FirstOrDefault(s => s.Name == packageName) ?? throw new Refused("لم تعد هذه المجموعة موجودة.");
        var sheets = Reader.SheetsOf(set).Select(s => s.Id).ToList();
        var folder = Directory.CreateDirectory(Path.Combine(Home(doc), "PDF")).FullName;
        var name = Package.FileName(packageName, DateTime.Now);
        using var options = new PDFExportOptions { Combine = true, FileName = name };
        if (!doc.Export(folder, sheets, options)) throw new Refused("لم يكتمل تصدير PDF.");
        var file = Path.Combine(folder, name + ".pdf");
        Reveal(file);
        return $"صُدّرت {sheets.Count} لوحة إلى:\n{file}";
    });

    public void ExportCad(CadRequest request) => Ask("dwg", app =>
    {
        var doc = Active(app).Document;
        var (message, file) = new CadWriter(doc).Export(request, Directory.CreateDirectory(Path.Combine(Home(doc), "DWG")).FullName);
        Reveal(file);
        return message;
    });

    public void TakeShots(ShotRequest request) => Ask("shots", app =>
    {
        var doc = Active(app).Document;
        var folder = Directory.CreateDirectory(Path.Combine(Home(doc), "لقطات", DateTime.Now.ToString("yyyy-MM-dd HHmmss", System.Globalization.CultureInfo.InvariantCulture))).FullName;
        var files = new ShotWriter(doc).Take(request, folder);
        Reveal(files[0]);
        var list = new System.Collections.Specialized.StringCollection();
        list.AddRange(files.ToArray());
        var copied = true;
        try { System.Windows.Clipboard.SetFileDropList(list); } catch (System.Runtime.InteropServices.ExternalException) { copied = false; }
        return $"حُفظت {Counted.Shots(files.Count)} في:\n{folder}" + (copied ? "\nونُسخت. افتح برنامج الرندر واضغط Ctrl+V." : "");
    });

    public void ApplyIdentity(string? logoFile, Ink main, Ink accent) => Ask("identity", app =>
    {
        var doc = Active(app).Document;
        if (IdentityRules.Problem(main, accent) is { } problem) throw new Refused(problem);
        var result = new IdentityWriter(doc).Apply(logoFile, main, accent);
        _model.IdentityApplied();
        return result;
    });

    public void InspectIssue(string packageName) => Ask("inspect " + packageName, app =>
    {
        var doc = Active(app).Document;
        Load(app, true);
        _model.ShowIssue(IssueWriter.Inspect(doc, PackageOf(packageName), _model.State, _model.Facts));
        return "";
    });

    public void Issue(string packageName, IssueRequest request) => Ask("issue", app =>
    {
        var result = new IssueWriter().Issue(Active(app).Document, PackageOf(packageName), request);
        _model.ShowIssue(null);
        return result;
    });

    public void Improve(SoulFix fix, Core.City? city) => Edit("improve " + fix, "إعدادات الملف", doc => fix switch
    {
        SoulFix.Metric => SoulWriter.MakeMetric(doc),
        SoulFix.Place when city != null => SoulWriter.MoveTo(doc, city),
        SoulFix.LevelPlans => AddPlans(doc),
        _ => throw new Refused("لا يوجد إصلاح تلقائي لهذا البند."),
    });

    public void OpenSetting(string command) => Ask("setting " + command, app =>
    {
        Active(app);
        var id = Enum.TryParse<PostableCommand>(command, out var known) ? RevitCommandId.LookupPostableCommandId(known) : null;
        if (id is null || !app.CanPostCommand(id)) throw new Refused("لا يفتح Revit هذا الإعداد من المنظر الحالي. افتح مسقطًا ثم أعد الضغط.");
        app.PostCommand(id);
        return "";
    });

    public void InspectGifts(string templateFile) => Ask("gifts", app =>
    {
        var gifts = SoulWriter.Inspect(app, Active(app).Document, templateFile);
        Remember(templateFile);
        _model.ShowGifts(gifts);
        return "";
    });

    public void GiveGifts(string templateFile, IReadOnlyList<GiftKind> kinds) => Ask("give", app =>
    {
        var result = SoulWriter.Give(app, Active(app).Document, templateFile, kinds);
        _model.ShowGifts(null);
        return result;
    });

    public void InspectSpares(IReadOnlyList<string>? marked = null) => Ask("spares", app => { _model.ShowSpares(SortRules.Suggest(SoulReader.Spares(Active(app).Document)), marked); return ""; });

    public void DeleteSpares(IReadOnlyList<string> keys) => Ask("delete", app =>
    {
        var result = SoulWriter.Delete(Active(app).Document, keys);
        _model.ShowSpares(null);
        return result;
    });

    public void WriteBrief() => Ask("brief", app =>
    {
        var doc = Active(app).Document;
        Load(app, true);
        return _model.OfferBrief(SoulRules.Run(SoulReader.Read(doc)), SortRules.Suggest(SoulReader.Spares(doc)));
    });

    private const string BridgeId = "bridge ";

    /// <summary>Called from the pipe. Everything is read in Revit's own time, and nothing is changed from here: requests wait in the panel for the user.</summary>
    private Task<string> Answer(BridgeAsk ask, string text)
    {
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _panel.BeginInvoke(new Action(() =>
        {
            if (ask == BridgeAsk.Status) { answer.TrySetResult(Json.Write(new Dictionary<string, object?> { ["waitingForUser"] = _model.HasSteps || _model.HasSpares, ["lastMessage"] = new Veil(_model.State).Hide(_model.Message), ["isError"] = _model.IsError })); return; }
            Ask(BridgeId + Guid.NewGuid(), app =>
            {
                try { var reply = Reply(app, ask, text); answer.TrySetResult(Json.Write(new Veil(_model.State).Hide(reply))); }
                catch (Refused refusal) { answer.TrySetResult(BridgeServer.Problem(new Veil(_model.State).Hide(refusal.Message))); }
                catch (Exception error) { answer.TrySetException(error); }
                return null;
            }, anyProject: true);
        }));
        return answer.Task;
    }

    private object Reply(UIApplication app, BridgeAsk ask, string text)
    {
        var doc = Active(app).Document;
        if (ask == BridgeAsk.Understand) return Bridge.Describe(CommandLine.Read(text, _model.State));
        if (ask == BridgeAsk.Settings) return Bridge.Describe(SoulRules.Run(SoulReader.Read(doc)));
        if (ask == BridgeAsk.Spares) return Bridge.Describe(SortRules.Suggest(SoulReader.Spares(doc)));
        if (ask == BridgeAsk.Project) { Load(app, true); return Bridge.Describe(_model.State, Audit.Run(_model.State, _model.Facts)); }
        if (_model.HasSteps || _model.HasSpares) throw new Refused("طلب سابق ينتظر المعماري في لوحة القرين. انتظر قراره أولًا.");
        IReadOnlyList<string> unclear = [];
        if (ask == BridgeAsk.Sort)
        {
            var advice = SortRules.Suggest(SoulReader.Spares(doc));
            var keys = text.Split(['\n', ',', ' '], StringSplitOptions.RemoveEmptyEntries).Where(k => advice.Any(a => a.Spare.Key == k)).ToList();
            if (keys.Count == 0) throw new Refused("none of these ids is unused in the open file; read them again with qareen_spares");
            _model.ShowSpares(advice, keys);
        }
        else
        {
            var reply = Assistant.Read("```qareen\n" + text.Replace("```", "") + "\n```", _model.State, new Dictionary<string, string>());
            if (reply.Steps.Count == 0) throw new Refused("no sentence was understood as exactly one action; check it with qareen_understand");
            _model.ShowSteps(reply.Steps, "طلب من المساعد المتصل");
            unclear = reply.Unclear;
        }
        app.GetDockablePane(App.PaneId).Show();
        return new Dictionary<string, object?> { ["status"] = "waiting for the user's approval in the Qareen panel; nothing has changed yet", ["notUnderstood"] = unclear };
    }

    private void Remember(string templateFile)
    {
        _model.TemplateFile = templateFile;
        try { Directory.CreateDirectory(Folder); File.WriteAllText(Memory, templateFile); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Only the shortcut is lost. */ }
    }

    private static string AddPlans(Document doc)
    {
        var planned = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(p => !p.IsTemplate && p.GenLevel != null).Select(p => p.GenLevel.Id));
        var added = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().Where(l => !planned.Contains(l.Id)).ToList().Count(l => AddPlan(doc, l));
        return added == 0 ? throw new Refused("لا يوجد مسقط يُقتدى به. أنشئ مسقطًا واحدًا من View › Plan Views، ثم أعد الضغط.") : $"أُنشئ {added} مسقط.";
    }

    private Package PackageOf(string name) => _model.State.Packages.FirstOrDefault(p => p.Name == name) ?? throw new Refused("لم تعد هذه المجموعة موجودة.");

    public void PrepareMutamad() => Ask("mutamad", app =>
    {
        var doc = Active(app).Document;
        var (message, findings) = new MutamadWriter(doc).Prepare();
        _model.MutamadChecked(findings);
        return message;
    });

    public void ExportMutamad() => Ask("ifc", app =>
    {
        var doc = Active(app).Document;
        var (message, findings, file) = new MutamadWriter(doc).Export(Home(doc));
        _model.MutamadChecked(findings);
        Reveal(file);
        return message;
    });

    /// <summary>Beside the project when it is saved on a local or network disk; cloud and unsaved projects use Documents.</summary>
    private static string Home(Document doc) => Path.IsPathRooted(doc.PathName) && Directory.Exists(Path.GetDirectoryName(doc.PathName))
        ? Path.GetDirectoryName(doc.PathName)! : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private static void Reveal(string file)
    {
        if (File.Exists(file)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false })?.Dispose();
    }

    public void Repair(Repair repair)
    {
        if (repair != Core.Repair.PrivateData) { Agree(repair); return; }
        // Title blocks are changed in their own editors, which cannot happen inside one ordinary change.
        Ask("privacy", app =>
        {
            var doc = Active(app).Document;
            if (!_model.State.IsTemplateFile) throw new Refused("هذا للتمبلت نفسه. بيانات المشروع تخصك.");
            return new PrivacyWriter(doc).Clean(_model.State);
        });
    }

    private void Agree(Repair repair) => Edit("repair " + repair, "مطابقة", doc =>
    {
        var state = _model.State;
        switch (repair)
        {
            case Core.Repair.SheetStatuses:
                var wrong = state.Sheets.Where(Audit.NeedsStatusRepair).ToList();
                foreach (var s in wrong) Write(Find<ViewSheet>(doc, s.Key).get_Parameter(Template.SheetStatus), SheetStates.Name(s.State!.Value), "خطة_الحالة");
                return $"وُحّدت حالة {wrong.Count} لوحة.";
            case Core.Repair.StageWording:
                var wording = Audit.StageWording(state);
                bool Differs(Stage stage) => stage.Number > 0 && wording[stage.Number] != stage.Title;
                string Agreed(Stage stage) => $"{stage.Number} {wording[stage.Number]}";
                var sheets = state.Sheets.Where(s => Differs(s.Stage)).ToList();
                var types = state.Elements.Where(e => Differs(e.Stage)).ToList();
                foreach (var s in sheets) Write(Find<ViewSheet>(doc, s.Key).get_Parameter(Template.SheetStage), Agreed(s.Stage), "خطة_المرحلة");
                foreach (var t in types) Write(Find<ElementType>(doc, t.Key).get_Parameter(Template.ElementStage), Agreed(t.Stage), "عنصر_المرحلة");
                return $"وُحّدت صيغة المرحلة في {sheets.Count} لوحة و{types.Count} عنصر.";
            case Core.Repair.IdentityColour:
                var recorded = doc.ProjectInformation.get_Parameter(Template.MainColour);
                Write(recorded, RecordedColours.Write(recorded?.AsString(), state.Main, state.Accent), "هوية_لون_أساسي");
                return "سُجّل لون الشيتات في بيانات المشروع.";
            case Core.Repair.ContainerCodes:
                return $"وصل رقم المشروع إلى رمز {CorrectContainers(doc)} لوحة.";
            case Core.Repair.LevelPlans:
                return AddPlans(doc);
            // Read again now: something may have been drawn since the list was shown.
            case Core.Repair.OpeningTwins:
                return OpeningWriter.Write(doc, new OpeningPlan { Merges = OpeningRules.Merges(OpeningWriter.Read(doc)) });
            case Core.Repair.OpeningNames:
                var plan = OpeningRules.Plan(OpeningWriter.Read(doc), state.Elements.Select(e => e.Code));
                return OpeningWriter.Write(doc, new OpeningPlan { Codes = plan.Codes, Marks = plan.Marks, Names = plan.Names });
            case Core.Repair.RoomNames:
                return RoomTagger.Write(doc);
            case Core.Repair.FullPackage:
                return $"أُضيفت {FillPackages(doc, state)} لوحة إلى المجموعة الكاملة.";
            case Core.Repair.Leftovers:
                if (!state.IsTemplateFile) throw new Refused("تُحذف البقايا من ملف التمبلت فقط.");
                var ids = _model.Facts.LeftoverKeys.Select(doc.GetElement).Where(e => e != null).Select(e => e.Id).ToList();
                doc.Delete(ids);
                // A title block left without types is an empty shell.
                doc.Delete(new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().Where(f => f.FamilyCategory?.Id == new ElementId(BuiltInCategory.OST_TitleBlocks) && f.GetFamilySymbolIds().Count == 0).Select(f => f.Id).ToList());
                return $"حُذف {ids.Count} من البقايا.";
            default: throw new Refused("لا يوجد إصلاح تلقائي لهذا البند.");
        }
    });

    /// <summary>A saved set changes only through Revit's print settings; writing to the set itself is silently lost.</summary>
    private static int FillPackages(Document doc, ProjectState state)
    {
        var filled = 0;
        var print = doc.PrintManager;
        print.PrintRange = PrintRange.Select;
        foreach (var set in new FilteredElementCollector(doc).OfClass(typeof(ViewSheetSet)).Cast<ViewSheetSet>().ToList())
        {
            if (state.Packages.FirstOrDefault(p => p.Name == set.Name) is not { } package || !Audit.IsFull(package)) continue;
            var missing = Audit.MissingFrom(package, state);
            if (missing.Count == 0) continue;
            var all = new ViewSet();
            foreach (View view in set.Views) all.Insert(view);
            foreach (var s in missing) all.Insert(Find<ViewSheet>(doc, s.Key));
            var setting = print.ViewSheetSetting;
            setting.CurrentViewSheetSet = set;
            setting.CurrentViewSheetSet.Views = all;
            if (!setting.Save()) throw new Refused($"لم يقبل Revit تعديل المجموعة «{set.Name}».");
            filled += missing.Count;
        }
        return filled;
    }

    private static ViewPlan? PlanOf(Document doc, Level level) => new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
        .Where(p => !p.IsTemplate && p.ViewType == ViewType.FloorPlan && p.GenLevel?.Id == level.Id).OrderBy(p => p.GetPrimaryViewId() != ElementId.InvalidElementId).FirstOrDefault();

    private static T Find<T>(Document doc, string key) where T : Autodesk.Revit.DB.Element => doc.GetElement(key) as T ?? throw new Refused("العنصر لم يعد موجودًا في المشروع.");

    private static void Write(Parameter? parameter, string value, string name)
    {
        if (parameter is null) throw new Refused($"البارامتر {name} غير موجود في هذا المشروع.");
        if (parameter.IsReadOnly || !parameter.Set(value)) throw new Refused($"لا يمكن الكتابة في {name}.");
    }

    internal static string Change(Document doc, string name, Func<string> change)
    {
        if (doc.IsReadOnly) throw new Refused("المشروع مفتوح للقراءة فقط.");
        var failures = new Failures();
        using var transaction = new Transaction(doc, "القرين: " + name);
        transaction.Start();
        transaction.SetFailureHandlingOptions(transaction.GetFailureHandlingOptions().SetFailuresPreprocessor(failures).SetClearAfterRollback(true));
        // Leaving without a commit rolls back when the transaction is disposed.
        var result = change();
        if (transaction.Commit() != TransactionStatus.Committed) throw new Refused("لم يقبل Revit التغيير ولم يتغير شيء: " + string.Join(" ", failures.Errors));
        return failures.Warnings == 0 ? result : result + $"\nتنبيهات من Revit: {failures.Warnings}، راجعها من Manage › Warnings.";
    }

    /// <summary>Warnings stay recorded in the project; errors undo the change instead of opening a dialog.</summary>
    private sealed class Failures : IFailuresPreprocessor
    {
        public int Warnings { get; private set; }
        public List<string> Errors { get; } = [];

        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            foreach (var failure in accessor.GetFailureMessages())
            {
                if (failure.GetSeverity() == FailureSeverity.Warning) { Warnings++; accessor.DeleteWarning(failure); }
                else Errors.Add(failure.GetDescriptionText());
            }
            return Errors.Count > 0 ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }
}

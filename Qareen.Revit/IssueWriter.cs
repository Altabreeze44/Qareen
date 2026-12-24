using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Autodesk.Revit.DB;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>
/// Issues a delivery package: writes the revision and date on its sheets, exports one PDF and records it in the project's
/// register. The sheets keep the new revision only when the PDF carrying it exists.
/// </summary>
internal sealed class IssueWriter
{
    private static readonly Guid RevisionId = new("cc447446-db6a-42a2-b619-a2c478e8f2d5");
    private static readonly Guid DateId = new("18f1e741-86c7-4d8d-87f8-6d5512e630a8");
    private static readonly Guid StatusId = new("b0190791-03a2-490c-8d01-cef53ac61806");
    private static readonly Guid SuitabilityId = new("25213ab9-beaa-4a52-ab59-501b3a68b788");
    private const string Unchanged = "لم يكتمل ملف PDF، ولم يتغير شيء في المشروع.";

    /// <summary>What the panel shows before confirming. Reads only.</summary>
    internal static IssueCheck Inspect(Document doc, Package package, ProjectState state, AuditFacts audit)
    {
        var sheets = SheetsOf(doc, package.Name);
        var facts = Facts(doc, package.Name, sheets);
        var plan = state.Sheets.ToDictionary(s => s.Key);
        var empty = new HashSet<string>(audit.EmptySheets);
        foreach (var sheet in facts.Sheets)
        {
            // Sheets outside the work plan, such as the plan itself, have no progress to wait for.
            sheet.IsFinished = !plan.TryGetValue(sheet.Key, out var planned) || planned.Stage.IsNone || planned.State == SheetState.Done;
            sheet.IsEmpty = empty.Contains(sheet.Title);
        }
        facts.MissingClientData = FieldRules.Arrange(state.Fields).SelectMany(g => g.Fields.Where(f => f.IsMissing).Select(f => $"{g.Title}: {f.Label}")).ToList();

        var check = IssueRules.Check(facts);
        var root = Root(doc);
        check.Folder = Path.Combine(root, IssueRules.FolderName(package.Name, check.Revision, DateTime.Now));
        // Undo takes the revision back from the sheets but cannot take back a file that was already sent.
        if (Earlier(root, package.Name, check.Revision) is { } earlier)
            check.Warnings = [.. check.Warnings, new Finding(Station.Output, $"للمراجعة {check.Revision} إصدار محفوظ من قبل. إن كان قد أُرسل فاختر مراجعة بعدها", [earlier])];
        return check;
    }

    public string Issue(Document doc, Package package, IssueRequest request)
    {
        var sheets = SheetsOf(doc, package.Name);
        if (!new HashSet<string>(package.SheetKeys).SetEquals(sheets.Select(s => s.UniqueId))) throw new Refused("تغيّرت لوحات الحزمة. راجعها ثم أصدرها.");
        var facts = Facts(doc, package.Name, sheets);
        var check = IssueRules.Check(facts);
        if (check.Blockers.FirstOrDefault() is { } blocker) throw new Refused(blocker.Title + (blocker.Places.Count == 0 ? "." : ":\n" + string.Join("\n", blocker.Places)));
        if (IssueRules.Problem(request.Revision, facts.Sheets) is { } problem) throw new Refused(problem);
        if (check.Typed is { } typed && !request.ReplaceTyped) throw new Refused($"{typed.Title}:\n{string.Join("\n", typed.Places)}");

        var now = request.At ?? DateTime.Now;
        var revision = RevisionCode.Read(request.Revision)!.ToString();
        var stamps = Stamps(doc, sheets, revision, IssueRules.DateText(now), request.Purpose);
        var root = Root(doc);
        var target = new Target(root, IssueRules.FolderName(package.Name, revision, now), folder => IssueRules.FileName(package.Name, revision, now, name => File.Exists(Path.Combine(folder, name + ".pdf"))));
        var ids = sheets.Select(s => s.Id).ToList();
        string notes;
        try
        {
            target.Prepare();
            // The API documentation neither allows nor forbids exporting inside an open group. If Revit refuses, nothing was
            // exported yet, the group is undone, and the same work is done without one.
            notes = InsideGroup(doc, stamps, ids, target, revision) ?? WithoutGroup(doc, stamps, ids, target, revision);
        }
        catch (Exception error)
        {
            target.Discard();
            if (error is IOException or UnauthorizedAccessException) throw new Refused($"{Unchanged}\nتعذّر الحفظ في:\n{target.Folder}\n{error.Message}");
            throw;
        }

        // From here on the issue is valid; nothing below may undo it.
        var register = Record(root, target.Name, Entries(sheets, package.Name, revision, IssueRules.DateText(now), target));
        Reveal(target.File);
        return $"صدرت {sheets.Count} لوحة بالمراجعة {revision}:\n{target.File}{register}{notes}";
    }

    /// <summary>Stamp, export, then merge into one undo step. Null when Revit does not export inside a group; the project is then as it was.</summary>
    private static string? InsideGroup(Document doc, IReadOnlyList<Stamp> stamps, IList<ElementId> sheets, Target target, string revision)
    {
        using var group = new TransactionGroup(doc, "القرين: إصدار " + revision);
        group.Start();
        try
        {
            var notes = Write(doc, stamps, revision);
            Export(doc, sheets, target);
            // The file takes its name while the group can still be undone; Discard removes it if the group does not close.
            target.Publish();
            if (group.Assimilate() != TransactionStatus.Committed) throw new Refused(Unchanged);
            return notes;
        }
        catch (Exception error)
        {
            if (group.GetStatus() == TransactionStatus.Started) group.RollBack();
            if (error is NotNow) return null;
            throw;
        }
    }

    /// <summary>The stamps are one transaction, so one undo step as well. A failed export writes the earlier values back.</summary>
    private static string WithoutGroup(Document doc, IReadOnlyList<Stamp> stamps, IList<ElementId> sheets, Target target, string revision)
    {
        var before = stamps.Select(s => new Stamp(s.Element, s.Id, s.Parameter.AsString() ?? "")).ToList();
        var notes = Write(doc, stamps, revision);
        try { Export(doc, sheets, target); target.Publish(); return notes; }
        catch (Exception error)
        {
            try { Write(doc, before, "تراجع عن " + revision); }
            catch (Exception) { throw new Refused("لم يكتمل ملف PDF، وبقيت المراجعة الجديدة على اللوحات. تراجع عنها بـ Ctrl+Z."); }
            throw error is NotNow ? new Refused($"{Unchanged}\nلا يسمح Revit بالتصدير الآن: {error.Message}") : error is Refused ? error : new Refused($"{Unchanged}\n{error.Message}");
        }
    }

    /// <summary>Revit refused to start the export, as opposed to failing in it.</summary>
    private sealed class NotNow : Exception { public NotNow(string message) : base(message) { } }

    private static void Export(Document doc, IList<ElementId> sheets, Target target)
    {
        using var options = new PDFExportOptions { Combine = true, FileName = target.Draft, StopOnError = true };
#if NET8_0_OR_GREATER
        // Revit 2025 can export in the background and return before the file exists.
        options.SetExportInBackground(false);
#endif
        bool done;
        try { done = doc.Export(target.Folder, sheets, options); }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException error) { throw new NotNow(error.Message); }
        catch (Autodesk.Revit.Exceptions.ApplicationException error) { throw new Refused($"{Unchanged}\n{error.Message}"); }
        if (!done || !target.HasDraft) throw new Refused(Unchanged);
    }

    private sealed class Stamp
    {
        public Stamp(Autodesk.Revit.DB.Element element, Guid id, string value) { Element = element; Id = id; Value = value; }
        public Autodesk.Revit.DB.Element Element { get; }
        public Guid Id { get; }
        public string Value { get; }
        public Parameter Parameter => Element.get_Parameter(Id);
    }

    private static IReadOnlyList<Stamp> Stamps(Document doc, IReadOnlyList<ViewSheet> sheets, string revision, string date, IssuePurpose? purpose)
    {
        var stamps = new List<Stamp>();
        void Add(Autodesk.Revit.DB.Element element, Guid id, string value) { if (CanWrite(element, id)) stamps.Add(new Stamp(element, id, value)); }
        foreach (var sheet in sheets)
        {
            // Check() already blocked sheets that lack these two.
            Add(sheet, RevisionId, revision);
            Add(sheet, DateId, date);
            if (purpose is null) continue;
            if (!CanWrite(sheet, SuitabilityId)) throw new Refused($"لا مكان لغرض الإصدار في اللوحة {sheet.SheetNumber}.");
            Add(sheet, SuitabilityId, purpose.Code);
            Add(sheet, StatusId, purpose.Title);
        }
        // A title block may print the project's copy of these two instead of the sheet's.
        Add(doc.ProjectInformation, DateId, date);
        if (purpose != null) Add(doc.ProjectInformation, StatusId, purpose.Title);
        return stamps;
    }

    private static string Write(Document doc, IReadOnlyList<Stamp> stamps, string name) => Companion.Change(doc, "إصدار " + name, () =>
    {
        // Untouched values stay untouched, so a colleague's sheet is not borrowed for nothing.
        foreach (var stamp in stamps.Where(s => (s.Parameter.AsString() ?? "") != s.Value))
            if (!stamp.Parameter.Set(stamp.Value)) throw new Refused($"لا يقبل Revit الكتابة في «{stamp.Element.Name}»، ولم يتغير شيء.");
        doc.Regenerate();
        return "";
    });

    private static bool CanWrite(Autodesk.Revit.DB.Element element, Guid id) => element.get_Parameter(id) is { IsReadOnly: false, StorageType: StorageType.String };

    private static IReadOnlyList<ViewSheet> SheetsOf(Document doc, string packageName)
    {
        var set = new FilteredElementCollector(doc).OfClass(typeof(ViewSheetSet)).Cast<ViewSheetSet>().FirstOrDefault(s => s.Name == packageName) ?? throw new Refused("لم تعد هذه الحزمة موجودة.");
        return Reader.SheetsOf(set);
    }

    private static IssueFacts Facts(Document doc, string packageName, IReadOnlyList<ViewSheet> sheets) => new()
    {
        PackageName = packageName,
        IsReadOnly = doc.IsReadOnly,
        IsTemplateFile = doc.PathName.EndsWith(".rte", StringComparison.OrdinalIgnoreCase),
        Containers = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => !s.IsPlaceholder)
            .Select(s => new ContainerCode(s.UniqueId, $"{s.SheetNumber} {s.Name}", Reader.Text(s, Template.SheetContainer))).ToList(),
        Sheets = sheets.Select(s => new IssueSheet(s.UniqueId, s.SheetNumber, s.Name)
        {
            Revision = Reader.Text(s, RevisionId), Date = Reader.Text(s, DateId), Suitability = Reader.Text(s, SuitabilityId), Container = Reader.Text(s, Template.SheetContainer),
            CanBeStamped = CanWrite(s, RevisionId) && CanWrite(s, DateId), HeldBy = HolderOf(doc, s.Id),
        }).ToList(),
    };

    /// <summary>Only a hint: Revit answers from this computer's last synchronisation, so it warns and never blocks.</summary>
    private static string HolderOf(Document doc, ElementId id) =>
        doc.IsWorkshared && WorksharingUtils.GetCheckoutStatus(doc, id, out var owner) == CheckoutStatus.OwnedByOtherUser ? owner : "";

    private static string Root(Document doc) => Path.Combine(Home(doc), "الإصدارات");

    /// <summary>Beside the project; for a shared project beside its central file, where the team looks. Cloud and unsaved projects get a folder of their own in Documents.</summary>
    private static string Home(Document doc)
    {
        if (!doc.IsModelInCloud)
        {
            var central = doc.IsWorkshared && !doc.IsDetached && doc.GetWorksharingCentralModelPath() is { } path ? ModelPathUtils.ConvertModelPathToUserVisiblePath(path) : "";
            foreach (var file in new[] { central, doc.PathName })
                if (Path.IsPathRooted(file) && Path.GetDirectoryName(file) is { Length: > 0 } folder && Directory.Exists(folder)) return folder;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), IssueRules.SafeName(doc.Title));
    }

    private static string? Earlier(string root, string package, string revision)
    {
        try { return Directory.Exists(root) ? Directory.EnumerateDirectories(root, $"{IssueRules.SafeName(package)} {revision} *").Select(Path.GetFileName).FirstOrDefault() : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The issue's folder and file. The PDF is written under a passing name and gets its own only when complete.</summary>
    private sealed class Target
    {
        private readonly List<string> _newFolders = [];
        private bool _published;

        public Target(string root, string folder, Func<string, string> name)
        {
            Folder = Path.Combine(root, folder); Name = name(Folder);
            for (var made = Folder; !string.IsNullOrEmpty(made) && !Directory.Exists(made); made = Path.GetDirectoryName(made)) _newFolders.Add(made!);
            // Older Windows programs, Revit among them, stop at 260 characters.
            if (File.Length > 250) throw new Refused($"مسار مجلد المشروع طويل، فلن يُحفظ الإصدار فيه. انقل المشروع إلى مسار أقصر:\n{root}");
        }

        public string Folder { get; }
        public string Name { get; }
        public string Draft { get; } = "qareen-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        public string File => Path.Combine(Folder, Name + ".pdf");
        public string InRegister => Path.GetFileName(Folder) + "/" + Name + ".pdf";
        private string DraftFile => Path.Combine(Folder, Draft + ".pdf");
        public bool HasDraft => new FileInfo(DraftFile) is { Exists: true, Length: > 0 };

        public void Prepare() => Directory.CreateDirectory(Folder);

        public void Publish()
        {
            // Antivirus and cloud folders hold a new file for a moment. Move never replaces an existing file.
            for (var tries = 1; ; tries++)
                try { System.IO.File.Move(DraftFile, File); _published = true; return; }
                catch (IOException) when (tries < 6) { Thread.Sleep(250); }
        }

        /// <summary>Leaves the disk as it was. Only this issue's own file and the empty folders it made are removed.</summary>
        public void Discard()
        {
            try
            {
                if (Directory.Exists(Folder)) System.IO.File.Delete(DraftFile);
                if (_published) System.IO.File.Delete(File);
                // Innermost first; a folder that is not empty refuses, and the rest stay with it.
                foreach (var made in _newFolders) if (Directory.Exists(made)) Directory.Delete(made);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* A leftover draft harms nothing and must not hide the real reason. */ }
        }
    }

    private static IReadOnlyList<RegisterEntry> Entries(IReadOnlyList<ViewSheet> sheets, string package, string revision, string date, Target target) => sheets.Select(s => new RegisterEntry
    {
        Date = date, Package = package, SheetNumber = s.SheetNumber, SheetName = s.Name, Container = Reader.Text(s, Template.SheetContainer),
        Revision = revision, Suitability = Reader.Text(s, SuitabilityId), File = target.InRegister,
    }).ToList();

    /// <summary>Adds the issue to the project's register. Empty when all went well, otherwise what the user should know.</summary>
    private static string Record(string root, string issue, IReadOnlyList<RegisterEntry> entries)
    {
        // Excel splits columns by the computer's own separator, which is often a semicolon on Arabic Windows.
        var separator = CultureInfo.CurrentCulture.TextInfo.ListSeparator.Trim() == ";" ? ';' : ',';
        try
        {
            if (AddTo(Path.Combine(root, RegisterRules.FileName + ".csv"), entries, separator)) return "";
            var aside = Path.Combine(root, $"{RegisterRules.FileName} - {issue}.csv");
            return AddTo(aside, entries, separator) ? $"\nسجل الإصدارات مفتوح في برنامج آخر أو تغيّرت أعمدته، فحُفظت سطور هذا الإصدار في:\n{Path.GetFileName(aside)}" : "\nلم يُكتب هذا الإصدار في سجل الإصدارات.";
        }
        catch (Exception error) { return "\nلم يُكتب هذا الإصدار في سجل الإصدارات: " + error.Message; }
    }

    /// <summary>All or nothing: the new text is complete in a file of its own before it takes the register's place.</summary>
    private static bool AddTo(string file, IReadOnlyList<RegisterEntry> entries, char separator)
    {
        var encoding = new UTF8Encoding(true, true);
        var draft = file + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        try
        {
            // Two people issuing at once from the same shared folder must not lose each other's lines.
            using var turn = new FileStream(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            var exists = File.Exists(file);
            string? existing = null;
            if (exists)
            {
                var bytes = File.ReadAllBytes(file);
                var mark = encoding.GetPreamble();
                // Without the mark Excel saved it in an old encoding; adding to it would spoil the Arabic.
                if (bytes.Length > 0 && !bytes.Take(mark.Length).SequenceEqual(mark)) return false;
                existing = bytes.Length == 0 ? null : encoding.GetString(bytes, mark.Length, bytes.Length - mark.Length);
            }
            if (RegisterRules.Append(existing, entries, separator) is not { } text) return false;
            File.WriteAllText(draft, text, encoding);
            if (exists) File.Replace(draft, file, null); else File.Move(draft, file);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException) { return false; }
        finally
        {
            try { File.Delete(draft); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* A leftover draft is not the register. */ }
        }
    }

    private static void Reveal(string file)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { /* The message carries the path. */ }
    }
}

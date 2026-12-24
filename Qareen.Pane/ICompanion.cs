using System.Collections.Generic;
using Qareen.Core;

namespace Qareen.Pane;

/// <summary>What the panel can ask of the open project. Calls return at once; results come back through <see cref="PanelModel"/>.</summary>
public interface ICompanion
{
    void Refresh();
    void Draw(string elementKey);
    void InsertNote();
    void Open(string sheetKey);
    void OpenPlanOf(string levelKey);
    void SetStatus(IReadOnlyList<string> sheetKeys, SheetState state);
    void SaveFields(IReadOnlyDictionary<string, string> values);
    void SaveLevels(IReadOnlyList<LevelInfo> levels);
    void AddLevel(string name, double metres);
    void ApplyViewTemplate(string templateKey);
    void ExportPdf(string packageName);

    /// <summary>All chosen sheets inside one DWG.</summary>
    void ExportCad(CadRequest request);

    /// <summary>Pictures of the model for a renderer.</summary>
    void TakeShots(ShotRequest request);

    /// <summary>Shows what a formal issue of this package would write and what is still missing.</summary>
    void InspectIssue(string packageName);
    void Issue(string packageName, IssueRequest request);
    void ApplyIdentity(string? logoFile, Ink main, Ink accent);
    void Repair(Repair repair);
    void Show(IReadOnlyList<string> elementKeys);

    /// <summary>Names every element for the "معتمد" matching engine and lists what it would refuse.</summary>
    void PrepareMutamad();
    void ExportMutamad();

    /// <summary>One correction from the settings checklist; the city is needed only for the place.</summary>
    void Improve(SoulFix fix, City? city);

    /// <summary>Opens Revit's own window for a setting.</summary>
    void OpenSetting(string command);
    void InspectGifts(string templateFile);
    void GiveGifts(string templateFile, IReadOnlyList<GiftKind> kinds);

    /// <summary>Lists what nothing uses. <paramref name="marked"/>, when given, replaces the companion's own suggestions.</summary>
    void InspectSpares(IReadOnlyList<string>? marked = null);
    void DeleteSpares(IReadOnlyList<string> keys);

    /// <summary>Collects the text for a chat; it arrives through <see cref="PanelModel.TakeBrief"/>.</summary>
    void WriteBrief();
    bool IsLinked { get; set; }
    void NewProject(string templateFile, string projectFile);
}

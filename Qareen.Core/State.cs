using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Qareen.Core;

/// <summary>A delivery set saved in the template (municipality, client, construction).</summary>
public sealed class Package
{
    public Package(string name, IReadOnlyList<string> sheetKeys) { Name = name; SheetKeys = sheetKeys; }
    public string Name { get; }
    public IReadOnlyList<string> SheetKeys { get; }

    public IReadOnlyList<PlanSheet> Unfinished(IEnumerable<PlanSheet> sheets) =>
        sheets.Where(s => SheetKeys.Contains(s.Key) && s.State != SheetState.Done).ToList();

    /// <summary>Dated to the second, so a new export never replaces an issued file.</summary>
    public static string FileName(string name, DateTime now)
    {
        foreach (var c in Path.GetInvalidFileNameChars().Concat("\\/:*?\"<>|")) name = name.Replace(c, '-');
        return name + now.ToString(" yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture);
    }
}

public sealed class NamedItem
{
    public NamedItem(string key, string name, bool isCurrent = false) { Key = key; Name = name; IsCurrent = isCurrent; }
    public string Key { get; }
    public string Name { get; }
    public bool IsCurrent { get; }
}

/// <summary>Everything the companion knows about the open project at one moment.</summary>
public sealed class ProjectState
{
    /// <summary>Changes when another project becomes active; unsaved text then belongs to the old one.</summary>
    public string ProjectKey { get; set; } = "";
    public bool IsFromTemplate { get; set; }

    /// <summary>A family is open, not a project.</summary>
    public bool IsFamily { get; set; }

    /// <summary>The name on the open file.</summary>
    public string FileName { get; set; } = "";

    /// <summary>The template file itself is open: client data is empty there on purpose.</summary>
    public bool IsTemplateFile { get; set; }
    public string OfficeName { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string ViewName { get; set; } = "";
    public ViewRole ViewRole { get; set; }

    /// <summary>The open sheet, when a sheet is open.</summary>
    public string? OpenSheetKey { get; set; }
    public IReadOnlyList<Element> Elements { get; set; } = [];
    public IReadOnlyList<PlanSheet> Sheets { get; set; } = [];
    public IReadOnlyList<Field> Fields { get; set; } = [];
    public IReadOnlyList<LevelInfo> Levels { get; set; } = [];

    /// <summary>The project's own DWG export setups, its length unit, and its saved 3D views.</summary>
    public IReadOnlyList<string> CadSetups { get; set; } = [];
    public CadUnit Unit { get; set; }
    public IReadOnlyList<Camera> Cameras { get; set; } = [];

    /// <summary>View templates the open view accepts.</summary>
    public IReadOnlyList<NamedItem> ViewTemplates { get; set; } = [];
    public IReadOnlyList<Package> Packages { get; set; } = [];
    public Ink Main { get; set; } = Ink.DefaultMain;
    public Ink Accent { get; set; } = Ink.DefaultAccent;
}

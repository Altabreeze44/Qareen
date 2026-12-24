using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Qareen.Setup;

/// <summary>Puts one Revit year's files where Revit looks for this user's add-ins, or takes them away. No other account on the computer can change them, and no administrator is needed. Touches nothing else.</summary>
internal sealed class Installer
{
    private const string Manifest = """
        <?xml version="1.0" encoding="utf-8"?>
        <RevitAddIns>
          <AddIn Type="Application">
            <Name>Qareen</Name>
            <Assembly>Qareen\Qareen.Revit.dll</Assembly>
            <AddInId>A2F4C0D7-3B1E-4C55-8E0B-6D9A51C7E204</AddInId>
            <FullClassName>Qareen.Revit.App</FullClassName>
            <VendorId>QRIN</VendorId>
            <AllowLoadingIntoExistingSession>No</AllowLoadingIntoExistingSession>
            <VendorDescription>Qareen, companion of the Arabic template</VendorDescription>
          </AddIn>
        </RevitAddIns>
        """;

    private static readonly Assembly Own = typeof(Installer).Assembly;
    private readonly string _root;
    public Installer(string root) => _root = root;

    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Autodesk", "Revit", "Addins");

    /// <summary>Earlier versions installed for everybody, in a folder other accounts may write to.</summary>
    private static string Shared(int year) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "Revit", "Addins", year.ToString());

    /// <summary>The years this file carries.</summary>
    public static IReadOnlyList<int> Years { get; } = Own.GetManifestResourceNames().Select(n => n.Split('/')[0]).Distinct().Select(n => int.TryParse(n, out var y) ? y : 0).Where(y => y > 0).OrderBy(y => y).ToList();

    private string FolderOf(int year) => Path.Combine(_root, year.ToString(), "Qareen");
    private string ManifestOf(int year) => Path.Combine(_root, year.ToString(), "Qareen.addin");
    public bool Has(int year) => File.Exists(ManifestOf(year)) || Directory.Exists(FolderOf(year)) || _root == DefaultRoot && File.Exists(Path.Combine(Shared(year), "Qareen.addin"));

    /// <summary>The template travels inside this file and is put where Qareen looks for it.</summary>
    public static bool HasTemplate { get; } = Own.GetManifestResourceNames().Any(n => n.StartsWith("template/", StringComparison.Ordinal) && n.EndsWith(".rte", StringComparison.Ordinal));
    private static string Memory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Qareen");
    public static string TemplateFolder => Path.Combine(Memory, "Template");

    /// <summary>With the last year goes everything Qareen keeps: its settings and the template it brought. Projects are not touched.</summary>
    public void Forget()
    {
        if (_root == DefaultRoot && !Years.Any(Has) && Directory.Exists(Memory)) Directory.Delete(Memory, true);
    }
    public static void InstallTemplate()
    {
        Directory.CreateDirectory(TemplateFolder);
        foreach (var name in Own.GetManifestResourceNames().Where(n => n.StartsWith("template/", StringComparison.Ordinal))) Write(name, Path.Combine(TemplateFolder, name.Substring("template/".Length)));
    }

    private static void Write(string name, string file)
    {
        using var from = Own.GetManifestResourceStream(name)!;
        using var to = File.Create(file);
        from.CopyTo(to);
    }

    public void Install(int year)
    {
        var prefix = year + "/";
        var names = Own.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        if (names.Count == 0) throw new IOException($"لا توجد نسخة لعام {year}.");
        // Nothing of an older version stays beside the new one.
        Remove(year);
        Directory.CreateDirectory(FolderOf(year));
        foreach (var name in names) Write(name, Path.Combine(FolderOf(year), name.Substring(prefix.Length)));
        // Last, so Revit never finds a manifest without its files.
        File.WriteAllText(ManifestOf(year), Manifest, new UTF8Encoding(true));
    }

    public void Remove(int year)
    {
        // The manifest first: whatever happens next, Revit no longer looks for the files.
        if (File.Exists(ManifestOf(year))) File.Delete(ManifestOf(year));
        if (Directory.Exists(FolderOf(year))) Directory.Delete(FolderOf(year), true);
        if (_root != DefaultRoot) return;
        // Two copies would be loaded twice.
        var shared = Shared(year);
        if (File.Exists(Path.Combine(shared, "Qareen.addin"))) File.Delete(Path.Combine(shared, "Qareen.addin"));
        if (Directory.Exists(Path.Combine(shared, "Qareen"))) Directory.Delete(Path.Combine(shared, "Qareen"), true);
    }
}

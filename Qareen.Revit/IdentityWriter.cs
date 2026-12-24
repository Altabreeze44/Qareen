using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>
/// Puts the office's logo and colours into the template's title blocks. Colours and logo live inside the title block
/// families, so each family is opened, changed and loaded back; the project's sheets keep their contents.
/// </summary>
internal sealed class IdentityWriter
{
    private const double MmPerFoot = 304.8;
    private readonly Document _doc;

    public IdentityWriter(Document doc) => _doc = doc;

    /// <summary>Revit remembers where a picture came from, so imports pass through a folder that names nobody.</summary>
    public static readonly string Neutral = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Qareen");

    /// <summary>Copies of logos a crash may have left in the neutral folder.</summary>
    public static void Tidy()
    {
        try { foreach (var old in Directory.Exists(Neutral) ? Directory.GetDirectories(Neutral, "qareen-*") : []) if (Directory.GetCreationTimeUtc(old) < DateTime.UtcNow.AddHours(-2)) Directory.Delete(old, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Another user's, or in use. */ }
    }

    public string Apply(string? logoFile, Ink main, Ink accent)
    {
        if (_doc.IsReadOnly) throw new Refused("المشروع مفتوح للقراءة فقط.");
        if (logoFile != null && !File.Exists(logoFile)) throw new Refused("ملف الشعار لم يعد في مكانه.");
        // Frames no sheet wears are left alone: Revit may refuse to open an old one, and that would stop the rest.
        var worn = new HashSet<ElementId>(new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Select(t => t.Symbol.Family.Id));
        var families = new FilteredElementCollector(_doc).OfClass(typeof(Family)).Cast<Family>()
            .Where(f => f.FamilyCategory?.Id == new ElementId(BuiltInCategory.OST_TitleBlocks) && f.IsEditable && worn.Contains(f.Id)).ToList();
        if (_doc.IsWorkshared && families.Select(f => (Family: f, Held: WorksharingUtils.GetCheckoutStatus(_doc, f.Id, out var owner) == CheckoutStatus.OwnedByOtherUser, Owner: owner)).FirstOrDefault(f => f.Held) is { Family: not null } held)
            throw new Refused($"الإطار «{held.Family.Name}» عند زميلك {held.Owner}. اطلب منه المزامنة ثم أعد المحاولة.");
        // The logo is laid on the main colour, so a new colour needs it again; the project keeps the original.
        var kept = logoFile is null ? KeptLogo() : null;
        var picture = logoFile ?? kept;
        var withoutLogo = new List<string>();
        var ready = new List<Document>();
        try
        {
            // Families are changed in their own editors first: until all are ready the project is not touched.
            foreach (var family in families)
            {
                var editor = OpenEditor(family);
                ready.Add(editor);
                if (!IsOurs(editor)) { ready.Remove(editor); Close(editor); continue; }
                var placed = true;
                Companion.Change(editor, "الهوية", () => { Recolour(editor, main, accent); placed = picture is null || PlaceLogo(editor, picture, main); return ""; });
                if (!placed) withoutLogo.Add(family.Name);
            }
            if (ready.Count == 0) throw new Refused("لم أجد إطارات التمبلت في هذا المشروع.");
            return Bring(ready, logoFile, main, accent) + (withoutLogo.Count == 0 ? "" : $"\nلم أجد مكان الشعار في: {string.Join("، ", withoutLogo)}")
                + (picture is null && HasLogo() ? "\nالشعار ما زال على اللون السابق. اختر ملفه مرة أخرى ليوضع على اللون الجديد." : "");
        }
        finally
        {
            foreach (var editor in ready) Close(editor);
            if (kept != null) Discard(kept);
        }
    }

    private Document OpenEditor(Family family)
    {
        try { return _doc.EditFamily(family); }
        catch (Autodesk.Revit.Exceptions.ApplicationException error) { throw new Refused($"تعذّر فتح الإطار «{family.Name}». إن كان مفتوحًا للتحرير فأغلقه ثم أعد المحاولة.\n{error.Message}"); }
    }

    private static void Close(Document editor)
    {
        try { if (editor.IsValidObject) editor.Close(false); }
        catch (Autodesk.Revit.Exceptions.ApplicationException) { /* It stays open in Revit; the project itself is right. */ }
    }

    private string Bring(IReadOnlyList<Document> editors, string? logoFile, Ink main, Ink accent)
    {
        // One undo step for everything; anything thrown below undoes all of it.
        using var group = new TransactionGroup(_doc, "القرين: الهوية");
        group.Start();
        foreach (var editor in editors) editor.LoadFamily(_doc, new Overwrite());
        Companion.Change(_doc, "ألوان الهوية", () =>
        {
            // Styles that already exist in the project keep their project colour when a family is loaded, so set them here too.
            RecolourStyles(_doc, main, accent);
            if (_doc.ProjectInformation.get_Parameter(Template.MainColour) is { IsReadOnly: false } recorded) recorded.Set(RecordedColours.Write(recorded.AsString(), main, accent));
            if (logoFile != null) KeepLogoInProject(logoFile);
            return "";
        });
        group.Assimilate();
        return $"وصلت الهوية إلى {editors.Count} من إطارات اللوحات.";
    }

    private static bool IsOurs(Document family) => new FilteredElementCollector(family).WhereElementIsElementType().Any(t => IdentityRules.RoleOf(t.Name) != InkRole.None);

    private static void Recolour(Document family, Ink main, Ink accent)
    {
        foreach (var type in new FilteredElementCollector(family).WhereElementIsElementType().OfType<ElementType>().ToList())
        {
            var role = IdentityRules.RoleOf(type.Name);
            if (role == InkRole.None) continue;
            var ink = role == InkRole.Main ? main : accent;
            if (type is FilledRegionType fill) fill.ForegroundPatternColor = Reader.ToRevit(ink);
            else if (type.get_Parameter(BuiltInParameter.LINE_COLOR) is { IsReadOnly: false } colour) colour.Set(ink.ToRevitInteger());
        }
        RecolourStyles(family, main, accent);
    }

    private static void RecolourStyles(Document doc, Ink main, Ink accent)
    {
        foreach (var id in new[] { BuiltInCategory.OST_TitleBlocks, BuiltInCategory.OST_GenericAnnotation })
        {
            if (doc.Settings.Categories.get_Item(id) is not { } category) continue;
            foreach (Category style in category.SubCategories)
            {
                var role = IdentityRules.RoleOf(style.Name);
                if (role != InkRole.None) style.LineColor = Reader.ToRevit(role == InkRole.Main ? main : accent);
            }
        }
    }

    /// <summary>False when the title block has neither the template's mark nor an earlier logo to replace.</summary>
    private static bool PlaceLogo(Document family, string file, Ink main)
    {
        var sheet = new FilteredElementCollector(family).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().FirstOrDefault();
        if (sheet is null || !ImageInstance.IsValidView(sheet)) return false;

        XYZ centre; double width, height;
        var old = new FilteredElementCollector(family).OfClass(typeof(ImageInstance)).Cast<ImageInstance>()
            .Select(i => (Image: i, Slot: IdentityRules.ReadSlot(family.GetElement(i.GetTypeId())?.Name))).FirstOrDefault(i => i.Slot != null);
        if (old.Slot is { } slot)
        {
            centre = old.Image.GetLocation(BoxPlacement.Center);
            (width, height) = slot;
            family.Delete(old.Image.GetTypeId());
        }
        else
        {
            var mark = new FilteredElementCollector(family).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().FirstOrDefault(i => i.Symbol.FamilyName == Template.LogoFamily);
            if (mark?.get_BoundingBox(sheet) is not { } box) return false;
            centre = Middle(box);
            height = (box.Max.Y - box.Min.Y) * MmPerFoot;
            width = height * 1.8; // wide logos may use the empty panel beside the square mark
            // With its family, or the replaced mark would still travel inside the file.
            family.Delete(mark.Symbol.Family.Id);
        }

        var flat = Flatten(file, main, width, height);
        try
        {
            MakeRoom(family, sheet, centre, width / MmPerFoot, height / MmPerFoot);
            var type = Import(family, flat, IdentityRules.SlotName(width, height));
            var image = ImageInstance.Create(family, sheet, type.Id, new ImagePlacementOptions(centre, BoxPlacement.Center));
            image.LockProportions = true;
            image.Width = width / MmPerFoot;
            // Resizing keeps a corner fixed, so bring the middle back.
            image.SetLocation(centre, BoxPlacement.Center);
        }
        finally { Discard(flat); }
        return true;
    }

    /// <summary>
    /// On a sheet Revit draws every filled area over every picture, whatever the draw layer says. The dark area is therefore
    /// opened where the logo sits. An area that is already open there is left as it is.
    /// </summary>
    private static void MakeRoom(Document family, ViewSheet sheet, XYZ centre, double width, double height)
    {
        double left = centre.X - width / 2, right = centre.X + width / 2, bottom = centre.Y - height / 2, top = centre.Y + height / 2;
        const double hair = 0.001;
        XYZ[] corners = [new(left, bottom, 0), new(left, top, 0), new(right, top, 0), new(right, bottom, 0)];
        foreach (var region in new FilteredElementCollector(family).OfClass(typeof(FilledRegion)).Cast<FilledRegion>().ToList())
        {
            if (region.get_BoundingBox(sheet) is not { } box || left < box.Min.X || right > box.Max.X || bottom < box.Min.Y || top > box.Max.Y) continue;
            var loops = region.GetBoundaries().ToList();
            // Only an area that is filled under the whole logo is opened; beside it, the new loop would be a patch.
            var outlines = loops.Select(loop => loop.SelectMany(c => c.Tessellate().Skip(1)).ToList()).ToList();
            if (!corners.All(corner => outlines.Count(line => Surrounds(line, corner)) % 2 == 1)) continue;
            if (loops.Any(loop => loop.SelectMany(c => c.Tessellate()).All(p => p.X > left - hair && p.X < right + hair && p.Y > bottom - hair && p.Y < top + hair))) continue;
            loops.Add(CurveLoop.Create(corners.Select((from, i) => (Curve)Autodesk.Revit.DB.Line.CreateBound(from, corners[(i + 1) % 4])).ToList()));
            var open = FilledRegion.Create(family, region.GetTypeId(), sheet.Id, loops);
            if (new FilteredElementCollector(family).OfClass(typeof(GraphicsStyle)).Cast<GraphicsStyle>().FirstOrDefault(g => g.GraphicsStyleCategory?.Id == new ElementId(BuiltInCategory.OST_InvisibleLines)) is { } invisible) open.SetLineStyleId(invisible.Id);
            family.Delete(region.Id);
        }
    }

    private static bool Surrounds(IReadOnlyList<XYZ> line, XYZ p)
    {
        var inside = false;
        for (int i = 0, j = line.Count - 1; i < line.Count; j = i++)
            if (line[i].Y > p.Y != line[j].Y > p.Y && p.X < (line[j].X - line[i].X) * (p.Y - line[i].Y) / (line[j].Y - line[i].Y) + line[i].X) inside = !inside;
        return inside;
    }

    /// <summary>The whole picture inside the space, on the main colour, so a transparent logo never shows white paper behind it.</summary>
    private static string Flatten(string file, Ink main, double width, double height)
    {
        var logo = Load(file);
        // 800 dots per inch at the printed size.
        int across = (int)Math.Round(width / 25.4 * 800), down = (int)Math.Round(height / 25.4 * 800);
        var (w, h) = IdentityRules.Fit(logo.PixelWidth, logo.PixelHeight, across, down);
        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(main.R, main.G, main.B)), null, new Rect(0, 0, across, down));
            context.DrawImage(logo, new Rect((across - w) / 2, (down - h) / 2, w, h));
        }
        var bitmap = new RenderTargetBitmap(across, down, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        return Save(bitmap);
    }

    private bool HasLogo() => new FilteredElementCollector(_doc).OfClass(typeof(ImageType)).Any(i => i.Name.StartsWith(IdentityRules.LogoPicture, StringComparison.Ordinal));

    private const string OnWhiteName = IdentityRules.LogoPicture + "-white";

    private static void Discard(string file) { try { File.Delete(file); } catch (IOException) { /* Windows clears its temporary folder. */ } }

    private static BitmapImage Load(string file)
    {
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.UriSource = new Uri(file);
        picture.EndInit();
        return picture;
    }

    private static string Save(BitmapSource bitmap)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        var file = Path.Combine(Path.GetTempPath(), $"qareen-{Guid.NewGuid():N}.png");
        using var stream = File.Create(file);
        png.Save(stream);
        return file;
    }

    private static string OnWhite(string file)
    {
        var logo = Load(file);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            var all = new Rect(0, 0, logo.PixelWidth, logo.PixelHeight);
            context.DrawRectangle(Brushes.White, null, all);
            context.DrawImage(logo, all);
        }
        var bitmap = new RenderTargetBitmap(logo.PixelWidth, logo.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        return Save(bitmap);
    }

    /// <summary>
    /// The logo the project carries, with its transparency, as a temporary file. Null when the project has none, or has one
    /// kept by an earlier version without its white copy; the caller then asks for the file again.
    /// </summary>
    private string? KeptLogo()
    {
        var kept = new FilteredElementCollector(_doc).OfClass(typeof(ImageType)).Cast<ImageType>().ToList();
        using var white = kept.FirstOrDefault(i => i.Name.StartsWith(OnWhiteName, StringComparison.Ordinal))?.GetImage();
        using var black = kept.FirstOrDefault(i => i.Name.StartsWith(IdentityRules.LogoPicture, StringComparison.Ordinal) && !i.Name.StartsWith(OnWhiteName, StringComparison.Ordinal))?.GetImage();
        if (white is null || black is null || white.Size != black.Size) return null;
        int width = white.Width, height = white.Height;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                System.Drawing.Color w = white.GetPixel(x, y), b = black.GetPixel(x, y);
                var at = (y * width + x) * 4;
                // What shows of the white paper is exactly what the logo lets through. Colours stay premultiplied, as on black.
                pixels[at + 3] = (byte)Math.Max(0, Math.Min(255, 255 - (w.G - b.G)));
                pixels[at] = Math.Min(b.B, pixels[at + 3]); pixels[at + 1] = Math.Min(b.G, pixels[at + 3]); pixels[at + 2] = Math.Min(b.R, pixels[at + 3]);
            }
        return Save(BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4));
    }

    /// <summary>An unplaced copy travels with the project, so the panel can show the logo on any computer.</summary>
    private void KeepLogoInProject(string file)
    {
        var old = new FilteredElementCollector(_doc).OfClass(typeof(ImageType)).Cast<ImageType>().Where(i => i.Name.StartsWith(IdentityRules.LogoPicture, StringComparison.Ordinal)).Select(i => i.Id).ToList();
        if (old.Count > 0) _doc.Delete(old);
        Import(_doc, file, IdentityRules.LogoPicture);
        // Revit gives pictures back without their transparency. A second copy on white is enough to work it out again.
        var white = OnWhite(file);
        try { Import(_doc, white, OnWhiteName); }
        finally { Discard(white); }
    }

    /// <summary>Revit takes a picture's name from its file, so the import reads a temporary copy that carries the wanted name.</summary>
    private static ImageType Import(Document doc, string file, string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Neutral, "qareen-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var copy = Path.Combine(folder, name + Path.GetExtension(file));
            File.Copy(file, copy);
            return ImageType.Create(doc, new ImageTypeOptions(copy, false, ImageTypeSource.Import));
        }
        finally
        {
            try { Directory.Delete(folder, true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Windows clears its temporary folder. */ }
        }
    }

    private static XYZ Middle(BoundingBoxXYZ box) { var middle = (box.Min + box.Max) / 2; return new XYZ(middle.X, middle.Y, 0); }

    private sealed class Overwrite : IFamilyLoadOptions
    {
        // Colours sit in shared text and fill types, not in family parameters, so the project's parameter values stay.
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) { overwriteParameterValues = false; return true; }
        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues) { source = FamilySource.Project; overwriteParameterValues = false; return true; }
    }
}

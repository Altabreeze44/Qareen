using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Qareen.Core;
using Qareen.Pane;

namespace Qareen.Preview;

/// <summary>Usage: Qareen.Preview (library.json) (output folder). Sheet, level and client data here are invented samples.</summary>
internal static class Program
{
    private sealed class Quiet : ICompanion
    {
        public void Refresh() { } public void Draw(string k) { } public void InsertNote() { } public void Open(string k) { } public void OpenPlanOf(string k) { }
        public void SetStatus(IReadOnlyList<string> k, SheetState s) { } public void SaveFields(IReadOnlyDictionary<string, string> v) { } public void SaveLevels(IReadOnlyList<LevelInfo> l) { }
        public void AddLevel(string n, double m) { } public void ApplyViewTemplate(string k) { } public void ExportPdf(string p) { } public void ExportCad(CadRequest r) { } public void TakeShots(ShotRequest r) { } public void ApplyIdentity(string? f, Ink m, Ink a) { } public void Repair(Repair r) { } public void Show(IReadOnlyList<string> k) { } public void NewProject(string t, string p) { }
        public void InspectIssue(string p) { } public void Issue(string p, IssueRequest r) { } public void PrepareMutamad() { } public void ExportMutamad() { }
        public void Improve(SoulFix f, City? c) { } public void OpenSetting(string c) { } public void InspectGifts(string t) { } public void GiveGifts(string t, IReadOnlyList<GiftKind> k) { } public void InspectSpares(IReadOnlyList<string>? m = null) { } public void DeleteSpares(IReadOnlyList<string> k) { } public void WriteBrief() { } public bool IsLinked { get; set; }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var errors = new StringWriter();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors));
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        Directory.CreateDirectory(args[1]);

        var state = Sample(args[0]);
        var facts = new AuditFacts { RecordedColour = "", UncodedUsedTypes = ["Generic - 200mm"], LevelsWithoutPlan = ["السطح"], UncodedKeys = ["x"], ProjectNumber = "2027-014", Containers = [new("01", "01 الموقع العام", "AR2026001-ABC-ZZ-00-DR-A-1001")], MissingLinks = [@"C:\Users\Old\site.jpg"] };
        var pictures = state.Elements.ToDictionary(e => e.Key, Placeholder);
        var layouts = state.Sheets.ToDictionary(x => x.Key, x => new SheetPicture(x.Key, 420, 297, [new SheetBox(20, 25, 230, 200, SheetBoxKind.View), new SheetBox(265, 150, 85, 90, SheetBoxKind.Schedule)]));
        PanelModel Fresh() { var m = new PanelModel(); m.Load(state, facts, pictures, null, layouts); return m; }

        foreach (Station station in Enum.GetValues(typeof(Station))) { var m = Fresh(); m.Station = station; Draw(m, false, $"{(int)station}-{station}", args[1]); }
        SoulPictures(pictures, args[1]);
        var night = Fresh(); night.Station = Station.Sheets; Draw(night, true, "7-night", args[1]);
        var green = Fresh(); green.Station = Station.Identity; green.MainText = "#1F3A34"; green.AccentText = "#C96F4A"; Draw(green, false, "8-identity-green", args[1]);
        var bad = Fresh(); bad.Station = Station.Identity; bad.MainText = "#DDDDDD"; bad.Say("اكتب ارتفاع الدور بالمتر، مثل 3.60", true); Draw(bad, false, "9-identity-refused", args[1]);
        Draw(new PanelModel(), false, "10-not-from-template", args[1]);
        var family = new PanelModel(); family.Load(new ProjectState { ProjectKey = "family", IsFamily = true }, new AuditFacts(), pictures, null); Draw(family, false, "12-family", args[1]);
        // Narrowest docked width.
        var narrow = Fresh(); narrow.Station = Station.Levels; Draw(narrow, false, "11-narrow", args[1], 300);

        var said = Fresh(); said.Station = Station.Levels; said.Sentence = "ارفع الدور الأول 20 سم"; Draw(said, false, "13-sentence", args[1]);
        var moved = Fresh(); moved.Station = Station.Levels; moved.MoveLevel("l2", 4.5); Draw(moved, false, "14-level-moved", args[1]);
        var names = Fresh(); names.Station = Station.Sheets; names.ShowNames = true; Draw(names, false, "15-sheet-names", args[1]);
        var issue = Fresh(); issue.Station = Station.Output;
        issue.ShowIssue(IssueRules.Check(new IssueFacts { PackageName = "العميل", Sheets = [new("01", "01", "الموقع العام") { Container = "a", Suitability = "S3" }, new("02", "02", "بيانات المشروع") { Container = "b", Suitability = "S3", IsFinished = false }] }));
        Draw(issue, false, "16-issue", args[1]);
        var named = Fresh(); named.Station = Station.Output; named.MutamadChecked([new Finding(Station.Output, "عرض الباب أقل من المطلوب", ["A-DO-02-03: 0.70 م"], Repair.None, ["x"])]); Draw(named, false, "17-mutamad", args[1]);
        var file = Sample(args[0]); file.IsTemplateFile = true; var clean = new PanelModel(); clean.Load(file, new AuditFacts { PrivateData = ["اسم العميل: سالم", "الشعار المرسوم في إطارات اللوحات"], Leftovers = ["إطار: Solid Wall A3"], ForeignPlace = "Boston, MA (42.4, -71.0)" }, pictures, null); clean.Station = Station.Audit; Draw(clean, false, "18-template-privacy", args[1]);

        NewsPictures(Fresh, args[1]);

        Console.WriteLine(errors.ToString().Length == 0 ? "No binding errors." : errors.ToString());
        return errors.ToString().Length == 0 ? 0 : 1;
    }

    /// <summary>The question, the offer, and the choice inside "عن القرين". The replies are made up, except the last, which asks GitHub once.</summary>
    private static void NewsPictures(Func<PanelModel> fresh, string folder)
    {
        News Told(string name, string text) { var file = Path.Combine(folder, name); File.WriteAllText(file, text); return new News(file, "1.0.1", () => System.Threading.Tasks.Task.FromResult("")); }
        var asked = Told("news-a.txt", "");
        Draw(fresh(), false, "28-news-question", folder, news: asked);
        var offered = Told("news-b.txt", NewsRules.Write(new NewsNote { Wanted = true, Checked = DateTime.UtcNow, Latest = "1.0.2" }));
        Draw(fresh(), false, "29-news-offer", folder, news: offered);
        Draw(fresh(), true, "30-news-offer-night", folder, 300, news: offered);
        offered.PutOff(); Draw(fresh(), false, "31-news-put-off", folder, news: offered);

        var page = (Window)Activator.CreateInstance(typeof(AboutWindow).GetNestedType("Page", System.Reflection.BindingFlags.NonPublic)!, "1.0.1", offered)!;
        page.WindowStartupLocation = WindowStartupLocation.Manual; page.Left = -9000; page.Top = 0; page.ShowActivated = false; page.Show();
        var until = DateTime.UtcNow.AddSeconds(3); while (DateTime.UtcNow < until) page.Dispatcher.Invoke(() => System.Threading.Thread.Sleep(15), DispatcherPriority.ApplicationIdle);
        var bitmap = new RenderTargetBitmap((int)(page.ActualWidth * 1.5), (int)(page.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32); bitmap.Render(page);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (var file = File.Create(Path.Combine(folder, "32-about.png"))) png.Save(file);
        page.Close();

        var live = Path.Combine(folder, "news-live.txt"); File.Delete(live);
        var real = new News(live, "0.9.0"); real.Start(); Console.WriteLine($"Before the answer: file {File.Exists(live)}, offer '{real.Offer}'.");
        real.Want(true); for (var i = 0; i < 100 && real.Offer.Length == 0; i++) System.Threading.Thread.Sleep(200);
        Console.WriteLine($"Live: offer '{real.Offer}'."); Console.WriteLine(File.ReadAllText(live));
    }

    /// <summary>An old file that did not come from the template, and what the panel offers for it.</summary>
    private static void SoulPictures(IReadOnlyDictionary<string, ImageSource> pictures, string folder)
    {
        var old = new SoulFacts
        {
            HasModel = true, IsMetric = false, LengthUnit = "Feet and fractional inches", Place = "Boston, MA", PlaceIsInside = false, Phases = ["Existing", "New Construction"], EmptyInfo = ["رقم المشروع", "العميل"],
            Levels = [new("a", "Level 1", 0), new("b", "Level 2", 4), new("c", "Roof", 8)], LevelsWithoutPlan = ["Roof"], ViewTemplates = ["Architectural Plan", "Site Plan"], ViewBrowser = "all", SheetCount = 6,
            LooseViews = [new("Level 1", "v1"), new("South", "v2")], Frames = ["A1 metric"], SheetBrowser = "all", TextStyles = ["2.5mm Arial"], LostFonts = ["GE SS Two (3 نمط)"], DimensionStyles = 12, LineStyles = 34, ImportedLineStyles = 9,
            Families = 96, UnusedFamilies = 61, Materials = ["Concrete", "Default New Material"], Warnings = ["عناصر متكررة في المكان نفسه (4)"], WarningKeys = ["w"], ImportedCad = [new("site.dwg", "d")], Megabytes = 84,
        };
        var walls = new[] { "A101", "A102", "A201" }.ToDictionary(k => k, k => new SheetPicture(k, 420, 297, [new SheetBox(20, 25, 280, 200, SheetBoxKind.View)]));
        PanelModel Old() { var m = new PanelModel(); m.Load(Foreign(), null, pictures, null, walls); m.ShowSoul(SoulRules.Run(old)); m.Station = Station.Soul; return m; }
        ProjectState Foreign() => new()
        {
            ProjectKey = "old", FileName = "Villa 2019.rvt", ProjectName = "Private Villa", ViewName = "Level 1", ViewRole = ViewRole.Plan, Levels = old.Levels,
            Sheets = [new("A101", "A101", "Ground Floor Plan", "", "", ""), new("A102", "A102", "First Floor Plan", "", "", ""), new("A201", "A201", "Elevations", "", "", "")],
            Fields = [new("built:n", "مشروع_اسم المشروع", "Private Villa")], Packages = [new("Client Set", ["A101", "A102"])], ViewTemplates = [new("v", "Architectural Plan", true)],
        };
        foreach (var station in new[] { Station.Client, Station.Sheets, Station.Elements, Station.Output }) { var m = Old(); m.Station = station; Draw(m, false, $"27-old-{station}", folder); }
        Draw(Old(), false, "19-soul", folder);
        var all = Old(); all.AllSettings = true; Draw(all, false, "20-soul-all", folder, scroll: 420);
        var chat = Old(); chat.IsAssistantOpen = true; Draw(chat, false, "25-soul-assistant-page", folder);
        var gifts = Old(); gifts.ShowGifts([new Gift(GiftKind.Parameters, ["كود_العنصر", "لوحة_المرحلة", "لوحة_الحالة"]), new Gift(GiftKind.ViewTemplates, ["مسقط أفقي - تقديم", "واجهة - تقديم"]), new Gift(GiftKind.Frames, ["إطار التسليم: A3"]), new Gift(GiftKind.Elements, ["Basic Wall: جدار خارجي 20 سم"])]); Draw(gifts, false, "21-soul-gifts", folder);
        var spares = Old(); spares.ShowSpares(SortRules.Suggest([new("1", "Solid Wall - Lifter", SpareKind.Family, "أثاث"), new("2", "M_Desk", SpareKind.Family, "أثاث"), new("3", "خزان مياه", SpareKind.Family, "تجهيزات"), new("4", "A1 metric", SpareKind.Frame), new("5", "قديم - Site Plan", SpareKind.ViewTemplate), new("6", "Default New Material", SpareKind.Material), new("7", "Oak", SpareKind.Material)])); Draw(spares, false, "22-soul-keep-or-delete", folder);
        Draw(spares, true, "23-soul-night", folder);
        var steps = Old(); var levels = new ProjectState { ProjectKey = "old", Levels = [new("a", "Level 1", 0), new("b", "Level 2", 4)] };
        steps.ShowSteps(Assistant.Read("```qareen\nارفع Level 2 20 سم\nأضف منسوب السطح على 8\n```", levels, new Dictionary<string, string>()).Steps, "ما يقترحه مساعدك", ["غيّر لون الواجهة"], ["1", "2"]); Draw(steps, false, "24-soul-assistant", folder);
    }

    private static ProjectState Sample(string library)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(library));
        var types = json.RootElement.GetProperty("types").EnumerateArray().Where(t => t.GetProperty("kind").GetString() != "dimension")
            .Select(t => new Element(t.GetProperty("code").GetString()!, t.GetProperty("code").GetString()!, t.GetProperty("usage").GetString(), t.GetProperty("stage").GetString(), "نوع", t.GetProperty("kind").GetString() == "hatch"));
        (string, string, string, string)[] sheets =
        [
            ("00", "خطة العمل", "", ""), ("01", "الموقع العام", "1 البيانات والموقع", "مكتملة"), ("02", "بيانات المشروع", "1 البيانات والموقع", "مكتملة"),
            ("03", "مسقط الدور الأرضي", "2 المساقط", "مكتملة"), ("04", "مسقط الدور الأول", "2 المساقط", "قيد العمل"), ("05", "مسقط الملحق والسطح", "2 المساقط", ""),
            ("06", "الواجهات الأمامية والجانبية", "3 الواجهات", "للمراجعة"), ("07", "القطاعات", "4 القطاعات", "لم تبدأ"), ("WD-302", "تفاصيل", "4 القطاعات", "متوقفة"),
        ];
        return new ProjectState
        {
            ProjectKey = "sample", IsFromTemplate = true, OfficeName = "مكتب عمارة الهندسي", ProjectName = "فيلا سكنية", ViewName = "04 - مسقط الدور الأول", ViewRole = ViewRole.Plan, OpenSheetKey = "04",
            Elements = ElementRules.Sort(types), Sheets = sheets.Select(s => new PlanSheet(s.Item1, s.Item1, s.Item2, s.Item3, s.Item4, "")).ToList(),
            Fields = [new("a", "عميل_اسم العميل", ""), new("b", "مشروع_اسم المشروع", "فيلا سكنية"), new("c", "أرض_الحي", "النسيم"), new("d", "أرض_رقم_القطعة", ""), new("e", "أرض_المساحة", "600"), new("f", "هوية_اسم_المكتب", "مكتب عمارة الهندسي")],
            Levels = [new("l0", "منسوب الشارع", -0.45), new("l1", "الدور الأرضي", 0), new("l2", "الدور الأول", 4.2), new("l3", "السطح", 7.8)],
            ViewTemplates = [new("v1", "مسقط أفقي - تقديم"), new("v2", "مسقط أفقي - أمانة", true), new("v3", "مسقط أفقي - تنفيذي")],
            Packages = [new("الأمانة", ["01", "02", "03", "04", "05"]), new("العميل", ["01", "02", "03"]), new("التنفيذي", [])],
        };
    }

    private static ImageSource Placeholder(Element e)
    {
        var tone = new SolidColorBrush(Color.FromRgb(0xC9, 0xC9, 0xC9));
        var image = new DrawingImage(new GeometryDrawing(e.IsDetail ? tone : null, new Pen(tone, 3), new RectangleGeometry(new Rect(0, 0, 40, 40))));
        image.Freeze();
        return image;
    }

    private static void Draw(PanelModel model, bool night, string name, string folder, double width = 344, double scroll = 0, News? news = null)
    {
        var window = new Window { Content = new Panel(model, new Quiet(), news) { Night = night }, Width = width, Height = 780, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Left = -9000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        if (scroll > 0) { ((System.Windows.Controls.ScrollViewer)((Panel)window.Content).FindName("SoulMain")).ScrollToVerticalOffset(scroll); window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); }
        var bitmap = new RenderTargetBitmap((int)(width * 1.5), 1170, 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(System.IO.Path.Combine(folder, name + ".png"))) png.Save(file);
        window.Close();
    }
}

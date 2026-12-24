using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Qareen.Core;

namespace Qareen.Pane;

public partial class Panel : UserControl
{
    private static readonly (Station Station, string Title)[] Path =
        [(Station.Client, "العميل"), (Station.Sheets, "اللوحات"), (Station.Levels, "المناسيب"), (Station.Elements, "العائلات"), (Station.Output, "الإخراج"), (Station.Identity, "الهوية")];

    private static readonly string[] MainColours = ["#121212", "#1F3A34", "#23324A", "#4A2A24", "#3B3A36", "#2E2440"];
    private static readonly string[] AccentColours = ["#B08D57", "#C96F4A", "#7FA99B", "#D9B44A", "#9DB2C9", "#C9C3B8"];

    private readonly PanelModel _model;
    private readonly ICompanion _companion;
    private bool _night;

    public Panel(PanelModel model, ICompanion companion, News? news = null)
    {
        _model = model;
        _companion = companion;
        InitializeComponent();
        foreach (var (station, title) in Path)
        {
            var tab = new Button { Name = "Station" + station, Content = title, Tag = station, Padding = new Thickness(0, 9, 0, 8), HorizontalContentAlignment = HorizontalAlignment.Center, Style = (Style)Resources["Plain"], FontSize = 12.5 };
            tab.Click += (_, _) => _model.Station = station;
            Stations.Children.Add(tab);
        }
        FillSwatches(MainChoices, MainColours, hex => _model.MainText = hex);
        FillSwatches(AccentChoices, AccentColours, hex => _model.AccentText = hex);
        PackageList.Children.Insert(2, Tools());
        // Under the ink head and its gold rule.
        if (news != null) { var strip = new NewsStrip(news, this, text => _model.Say(text)); DockPanel.SetDock(strip, Dock.Top); Block.Children.Insert(2, strip); }
        DataContext = model;
        model.PropertyChanged += OnModel;
        model.Repainted += Paint;
        model.TakeBrief = CopyBrief;
        Linked.IsChecked = companion.IsLinked;
        Paint();
        Arrange();
    }

    /// <summary>The two tools that serve any project, each in a window of its own.</summary>
    private Border Tools()
    {
        var column = new StackPanel();
        void Tool(string title, string line, string action, Action open)
        {
            column.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Medium, Margin = new Thickness(0, column.Children.Count > 0 ? 14 : 4, 0, 0) });
            column.Children.Add(new TextBlock { Text = line, Style = (Style)Resources["Caption"], TextWrapping = TextWrapping.Wrap });
            var button = new Button { Content = action, Style = (Style)Resources["Act"], Margin = new Thickness(0, 8, 0, 2) };
            // Buttons act on press, so a window waits until the press is over.
            button.Click += (_, _) => Dispatcher.BeginInvoke(open, DispatcherPriority.ApplicationIdle);
            column.Children.Add(button);
        }
        Tool("أوتوكاد في ملف واحد", "كل اللوحات التي تختارها داخل DWG واحد.", "اختر وصدّر", OpenCad);
        Tool("لقطات للرندر", "صور كاملة من أماكن محددة، جاهزة لبرامج الذكاء الاصطناعي.", "اختر والتقط", OpenShots);
        return new Border { Style = (Style)Resources["Cell"], Child = column };
    }

    public void OpenCad()
    {
        if (_model.State.Sheets.Count == 0) { _model.Say("لا توجد لوحات في هذا المشروع. أنشئ لوحة أولًا ثم أعد الضغط.", true); return; }
        new CadWindow(_model.State, request => { _model.Say($"تُجمع {Counted.Sheets(request.SheetKeys.Count)} في ملف واحد، قد يستغرق ذلك دقائق…"); _companion.ExportCad(request); }).Present();
    }

    public void OpenShots() => new ShotWindow(_model.State, request => { _model.Say("تُلتقط الصور، قد يستغرق ذلك لحظات…"); _companion.TakeShots(request); }).Present();

    public void OpenReport(string version, string revit) => new ReportWindow(_model.LastProblem, version, revit).Present();

    /// <summary>Follows Revit's dark theme.</summary>
    public bool Night { get => _night; set { _night = value; Paint(); } }

    private void Paint()
    {
        var main = ToColor(_model.Worn.Main);
        Put("MainTyped", ToColor(_model.Main));
        Put("AccentTyped", ToColor(_model.Accent));
        Put("Main", main);
        Put("Accent", ToColor(_model.Worn.Accent));
        Put("Paper", _night ? Rgb(0x23, 0x24, 0x26) : Colors.White);
        Put("Text", _night ? Rgb(0xEC, 0xEC, 0xEA) : Rgb(0x16, 0x16, 0x16));
        Put("Quiet", _night ? Rgb(0xA9, 0xAA, 0xAC) : Rgb(0x66, 0x66, 0x66));
        Put("Rule", _night ? Rgb(0x3A, 0x3B, 0x3E) : Rgb(0xDD, 0xDD, 0xDD));
        Put("RuleStrong", _night ? Rgb(0x6A, 0x6B, 0x6F) : Rgb(0x9A, 0x9A, 0x9A));
        Put("Wash", _night ? Rgb(0x2D, 0x2E, 0x31) : Rgb(0xF3, 0xF4, 0xF4));
        Put("Good", _night ? Rgb(0x86, 0xC9, 0x9B) : Rgb(0x1E, 0x6B, 0x3A));
        Put("Warn", _night ? Rgb(0xF0, 0x9A, 0x82) : Rgb(0xA8, 0x36, 0x1C));
        // White text stands on it, by day and by night.
        Put("Danger", Rgb(0xA8, 0x36, 0x1C));
        // A dark main colour would disappear into the dark paper without an edge.
        Put("MainEdge", _night ? Rgb(0x6A, 0x6B, 0x6F) : main);
    }

    private void OnModel(object? sender, PropertyChangedEventArgs e) => Arrange();

    private void Arrange()
    {
        Block.Visibility = Visible(_model.HasFile);
        Stranger.Visibility = Visible(!_model.HasFile);
        AuditLink.Visibility = Visible(_model.IsFromTemplate);
        // Names are listed by the stages of the template's work plan.
        DoNames.Visibility = Visible(_model.IsFromTemplate);
        StepPage.Visibility = Visible(_model.HasSteps);
        SparePage.Visibility = Visible(_model.HasSpares && !_model.HasSteps);
        GiftPage.Visibility = Visible(_model.HasGifts && !_model.HasSpares && !_model.HasSteps);
        var waiting = _model.HasSteps || _model.HasSpares || _model.HasGifts;
        AssistantPage.Visibility = Visible(_model.IsAssistantOpen && !waiting);
        SoulMain.Visibility = Visible(!_model.IsAssistantOpen && !waiting);
        for (var i = 0; i < Pages.Children.Count; i++) Pages.Children[i].Visibility = Visible(i == _model.Page);
        foreach (Button tab in Stations.Children)
        {
            var on = (Station)tab.Tag == _model.Station;
            tab.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            tab.SetResourceReference(BackgroundProperty, on ? "Wash" : "Paper");
            AutomationProperties.SetItemStatus(tab, on ? "المحطة الحالية" : "");
        }
        OpenStatus.Visibility = Visible(_model.OpenSheet is { Stage.IsNone: false });
        NextCell.Visibility = Visible(_model.Next != null);
        NoElements.Visibility = Visible(_model.Elements.Count == 0);
        NoTemplates.Visibility = Visible(_model.State.ViewTemplates.Count == 0);
        HeadLogo.Visibility = Visible(_model.Logo != null);
        Refusal.Visibility = Visible(!_model.CanApplyIdentity);
        NoLogo.Visibility = Visible(_model.Logo == null);
        Wall.Visibility = Visible(!_model.ShowNames || !_model.IsFromTemplate);
        SheetNames.Visibility = Visible(_model.ShowNames && _model.IsFromTemplate);
        LevelHint.Visibility = Visible(_model.SelectedLevel is null);
        LevelRowCell.Visibility = Visible(_model.SelectedLevel != null);
        LevelActions.Visibility = Visible(_model.HasLevelEdits);
        IssueCell.Visibility = Visible(_model.HasIssue);
        PackageList.Visibility = Visible(!_model.HasIssue);
        DoIssue.IsEnabled = _model.Issue is { CanIssue: true };
        MessageBar.Visibility = Visible(_model.Message.Length > 0);
        MessageText.SetResourceReference(ForegroundProperty, _model.IsError ? "Warn" : "Text");
    }

    private void OnStatus(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).Tag is PlanSheet sheet) AskStatus(sheet, (Button)sender, Rect.Empty);
    }

    private void OnWallSheet(object? sender, SheetEventArgs e) => _companion.Open(e.Key);
    private void OnWallStatus(object? sender, SheetEventArgs e) { if (_model.State.Sheets.FirstOrDefault(s => s.Key == e.Key) is { } sheet) AskStatus(sheet, Wall, e.Area); }
    private void OnSuggestion(object sender, RoutedEventArgs e) => Do((Suggestion)((Button)sender).Tag);
    private void OnSentenceKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { _model.Sentence = ""; e.Handled = true; }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        // Enter acts only when there is one reading; between several, the user presses the one meant.
        if (_model.Suggestions.Count == 1) Do(_model.Suggestions[0]);
        else if (_model.Suggestions.Count > 1) _model.Say("أكثر من معنى. اضغط الذي تقصده.");
    }

    private void Do(Suggestion s)
    {
        switch (s.Kind)
        {
            case CommandKind.OpenSheet: _companion.Open(s.Key); break;
            case CommandKind.SetStatus: _companion.SetStatus(s.Keys, s.SheetState!.Value); break;
            case CommandKind.Draw: _companion.Draw(s.Key); break;
            case CommandKind.SetLevelHeight or CommandKind.RaiseLevel:
                if (_model.State.Levels.FirstOrDefault(l => l.Key == s.Key) is not { } level) return;
                _companion.SaveLevels([new LevelInfo(level.Key, level.Name, s.Metres!.Value)]);
                break;
            case CommandKind.AddLevel: _companion.AddLevel(s.Text, s.Metres!.Value); break;
            case CommandKind.OpenPlan: _companion.OpenPlanOf(s.Key); break;
            case CommandKind.Export: _model.Say("يُصدَّر الملف…"); _companion.ExportPdf(s.Key); break;
            // A formal issue always shows what it will write first.
            case CommandKind.Issue: _model.Station = Station.Output; _companion.InspectIssue(s.Key); break;
            case CommandKind.ApplyViewTemplate: _companion.ApplyViewTemplate(s.Key); break;
            case CommandKind.SetField: _companion.SaveFields(new System.Collections.Generic.Dictionary<string, string> { [s.Key] = s.Text }); break;
            case CommandKind.Audit: _model.Station = Station.Audit; _companion.Refresh(); break;
            case CommandKind.GoTo: if (s.Station is { } station) GoTo(station); break;
        }
        _model.Sentence = "";
    }

    private void OnNames(object sender, RoutedEventArgs e) => _model.ShowNames = !_model.ShowNames;
    private void OnLevelMoved(object? sender, LevelMovedEventArgs e) => _model.MoveLevel(e.Key, e.Metres);
    private void OnResetLevels(object sender, RoutedEventArgs e) => _model.ResetLevels();

    private void AskStatus(PlanSheet sheet, UIElement at, Rect area)
    {
        Choose(at, area, Enum.GetValues(typeof(SheetState)).Cast<SheetState>().Select(state => (SheetStates.Name(state), sheet.State == state, new Action(() => _companion.SetStatus([sheet.Key], state)))));
    }

    private void OnPurpose(object sender, RoutedEventArgs e) => Choose((Button)sender, Rect.Empty, IssuePurpose.All.Select(p => (p.Title, _model.Purpose == p, new Action(() => _model.Purpose = p))));

    private void Choose(UIElement at, Rect area, System.Collections.Generic.IEnumerable<(string Title, bool IsNow, Action Do)> choices)
    {
        var menu = new ContextMenu { FlowDirection = FlowDirection.RightToLeft, FontFamily = FontFamily, FontSize = 13, PlacementTarget = at, PlacementRectangle = area, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (title, isNow, act) in choices)
        {
            var item = new MenuItem { Header = title, IsChecked = isNow };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    // Buttons act on press, so a window waits until the press is over.
    private void OnPickLogo(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(new Action(PickLogo), DispatcherPriority.ApplicationIdle);
    private void OnNewProject(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(new Action(NewProject), DispatcherPriority.ApplicationIdle);

    private void NewProject()
    {
        if (PickTemplate() is not { } template) return;
        var save = new SaveFileDialog { Title = "احفظ المشروع الجديد", Filter = "Revit Project|*.rvt", FileName = "مشروع جديد" };
        if (save.ShowDialog() == true) _companion.NewProject(template, save.FileName);
    }

    /// <summary>The remembered template, or the one the user picks now.</summary>
    private string? PickTemplate()
    {
        if (_model.TemplateFile is { } known && File.Exists(known)) return known;
        var pick = new OpenFileDialog { Title = "اختر ملف التمبلت العربي", Filter = "Revit Template|*.rte" };
        return pick.ShowDialog() == true ? pick.FileName : null;
    }

    private void PickLogo()
    {
        var dialog = new OpenFileDialog { Title = "شعار المكتب", Filter = "صور|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog() != true) return;
        try { _model.ChooseLogo(dialog.FileName, LoadPicture(File.ReadAllBytes(dialog.FileName))); _model.Say("هذه معاينة. اضغط «طبّق على كل اللوحات» ليصل الشعار إلى الشيتات."); }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException) { _model.Say("تعذّر فتح الصورة: " + error.Message, true); }
    }

    public static ImageSource LoadPicture(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var picture = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        picture.Freeze();
        return picture;
    }

    private void OnApplyIdentity(object sender, RoutedEventArgs e) { _model.Say("يُطبَّق على إطارات اللوحات، قد يستغرق ذلك لحظات…"); _companion.ApplyIdentity(_model.LogoFile, _model.Main, _model.Accent); }
    private void OnResetIdentity(object sender, RoutedEventArgs e) => _model.ResetIdentity();
    private void OnSaveFields(object sender, RoutedEventArgs e)
    {
        var edited = _model.EditedFields();
        if (edited.Count == 0) _model.Say("لا يوجد تعديل للحفظ."); else _companion.SaveFields(edited);
    }
    private void OnSaveLevels(object sender, RoutedEventArgs e) { if (_model.ReadLevels() is { } levels) _companion.SaveLevels(levels); }
    private void OnAddLevel(object sender, RoutedEventArgs e) { if (_model.ReadNewLevel() is { } level) { _companion.AddLevel(level.Name, level.Metres); _model.NewLevelName = ""; } }
    private void OnOpenPlan(object sender, RoutedEventArgs e) => _companion.OpenPlanOf((string)((Button)sender).Tag);
    private void OnOpenSheet(object sender, RoutedEventArgs e) => _companion.Open((string)((Button)sender).Tag);
    private void OnOpenNext(object sender, RoutedEventArgs e) { if (_model.Next is { } next) _companion.Open(next.Key); }
    private void OnDraw(object sender, RoutedEventArgs e) => _companion.Draw((string)((Button)sender).Tag);
    private void OnNote(object sender, RoutedEventArgs e) => _companion.InsertNote();
    private void OnTemplate(object sender, RoutedEventArgs e) => _companion.ApplyViewTemplate((string)((Button)sender).Tag);
    private void OnExport(object sender, RoutedEventArgs e) { _model.Say("يُصدَّر الملف…"); _companion.ExportPdf((string)((Button)sender).Tag); }
    private void OnInspect(object sender, RoutedEventArgs e) => _companion.InspectIssue((string)((Button)sender).Tag);
    private void OnIssue(object sender, RoutedEventArgs e)
    {
        if (_model.Issue is not { CanIssue: true } issue) return;
        var request = issue.Request(_model.Purpose);
        // The button said that the typed text would be replaced.
        request.ReplaceTyped = issue.Typed != null;
        _model.Say("يُصدر الملف، قد يستغرق ذلك لحظات…");
        _companion.Issue(issue.PackageName, request);
    }
    private void OnCancelIssue(object sender, RoutedEventArgs e) => _model.ShowIssue(null);
    private void OnMutamad(object sender, RoutedEventArgs e) => _companion.PrepareMutamad();
    private void OnMutamadExport(object sender, RoutedEventArgs e) { _model.Say("يُصدَّر ملف IFC…"); _companion.ExportMutamad(); }
    private void OnAudit(object sender, RoutedEventArgs e) { _model.Station = Station.Audit; _companion.Refresh(); }
    private void OnRefresh(object sender, RoutedEventArgs e) => _companion.Refresh();
    private void OnRepair(object sender, RoutedEventArgs e) => _companion.Repair((Repair)((Button)sender).Tag);
    private void OnShow(object sender, RoutedEventArgs e) => _companion.Show((System.Collections.Generic.IReadOnlyList<string>)((Button)sender).Tag);
    private void OnGo(object sender, RoutedEventArgs e) => GoTo((Station)((Button)sender).Tag);
    private void GoTo(Station station) { _model.Station = station; if (station == Station.Soul) _companion.Refresh(); }

    private void OnSoul(object sender, RoutedEventArgs e) => GoTo(Station.Soul);
    private void OnAllSettings(object sender, RoutedEventArgs e) => _model.AllSettings = !_model.AllSettings;
    private void OnSetting(object sender, RoutedEventArgs e) => _companion.OpenSetting((string)((Button)sender).Tag);
    private void OnFix(object sender, RoutedEventArgs e)
    {
        var fix = (SoulFix)((Button)sender).Tag;
        if (fix == SoulFix.Place) Choose((Button)sender, Rect.Empty, City.All.Select(c => (c.Name, false, new Action(() => _companion.Improve(fix, c)))));
        else _companion.Improve(fix, null);
    }

    private void OnGifts(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(new Action(() => { if (PickTemplate() is { } file) { _model.Say("يُفتح التمبلت للمقارنة، قد يستغرق ذلك لحظات…"); _companion.InspectGifts(file); } }), DispatcherPriority.ApplicationIdle);
    private void OnGive(object sender, RoutedEventArgs e) { if (_model.TemplateFile is { } file) { _model.Say("تُضاف إلى ملفك، قد يستغرق ذلك لحظات…"); _companion.GiveGifts(file, _model.ChosenGifts); } }
    private void OnSpares(object sender, RoutedEventArgs e) => _companion.InspectSpares();
    private void OnSuggested(object sender, RoutedEventArgs e) => _model.MarkSpares(true);
    private void OnKeepAll(object sender, RoutedEventArgs e) => _model.MarkSpares(false);
    private void OnDelete(object sender, RoutedEventArgs e) => _companion.DeleteSpares(_model.Leaving);
    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_model.HasSteps) _model.ShowSteps(null); else if (_model.HasSpares) _model.ShowSpares(null); else if (_model.HasGifts) _model.ShowGifts(null); else _model.IsAssistantOpen = false;
        _model.Say("");
    }

    private void OnAssistant(object sender, RoutedEventArgs e) => _model.IsAssistantOpen = true;
    private void OnSkill(object sender, RoutedEventArgs e)
    {
        var file = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(Panel).Assembly.Location) ?? "", "SKILL.md");
        try { _model.Say(Copy(File.ReadAllText(file).Replace("{LINK}", System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file)!, "QareenLink.exe"))) ? "نُسخت التعليمات. ألصقها لمساعدك مرة واحدة." : Busy); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _model.Say("ملف التعليمات غير موجود بجانب القرين. أعد التثبيت.", true); }
    }

    private const string Busy = "الحافظة مشغولة ببرنامج آخر. أعد الضغط.";

    /// <summary>False while another program holds the clipboard.</summary>
    private static bool Copy(string text)
    {
        try { Clipboard.SetDataObject(text, true); return true; }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    }

    private void OnBrief(object sender, RoutedEventArgs e) => _companion.WriteBrief();
    private static string CopyBrief(string text) => Copy(text) ? "نُسخت حالة الملف. ألصقها في أي محادثة، ثم انسخ الرد واضغط «الصق رده»." : Busy;

    private void OnReply(object sender, RoutedEventArgs e)
    {
        string text;
        try { text = Clipboard.GetText(); }
        catch (System.Runtime.InteropServices.ExternalException) { _model.Say(Busy, true); return; }
        var reply = _model.ReadReply(text);
        if (reply.IsEmpty) _model.Say("لا يوجد في الحافظة أوامر أفهمها. انسخ رد المساعد كاملًا ثم أعد الضغط.", true);
        else if (reply.Steps.Count == 0) _companion.InspectSpares(reply.Delete);
        else { _model.Say(""); _model.ShowSteps(reply.Steps, "ما يقترحه مساعدك", reply.Unclear, reply.Delete); }
    }

    private void OnSteps(object sender, RoutedEventArgs e)
    {
        var agreed = _model.Steps.Where(s => s.IsOn).Select(s => s.Step).ToList();
        var delete = _model.StepsDelete;
        _model.ShowSteps(null);
        foreach (var step in agreed) Do(step);
        if (delete.Count > 0) _companion.InspectSpares(delete);
    }

    private void OnLinked(object sender, RoutedEventArgs e)
    {
        _companion.IsLinked = Linked.IsChecked == true;
        _model.Say(_companion.IsLinked ? "يستطيع المساعد الآن قراءة الملف واقتراح خطوات، ولا ينفّذ شيئًا قبل موافقتك." : "أُغلق الاتصال المباشر.");
    }

    private void FillSwatches(WrapPanel host, string[] colours, Action<string> pick)
    {
        foreach (var hex in colours)
        {
            var swatch = new Button { Name = "Ink" + hex.TrimStart('#'), Style = (Style)Resources["Line"], Width = 30, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 0), ToolTip = hex, Background = new SolidColorBrush(ToColor(Ink.Parse(hex)!.Value)) };
            AutomationProperties.SetName(swatch, hex);
            swatch.Click += (_, _) => pick(hex);
            host.Children.Add(swatch);
        }
    }

    private void Put(string key, Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); Resources[key] = brush; }
    private static Color ToColor(Ink ink) => Rgb(ink.R, ink.G, ink.B);
    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
    private static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
}

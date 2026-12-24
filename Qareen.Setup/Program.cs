using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using Qareen.Core;
using Qareen.Pane;

namespace Qareen.Setup;

internal static class Program
{
    /// <summary>Without arguments: the window. For unattended use: /install or /remove, then years, then optionally the add-ins folder.</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0) { new Application().Run(new SetupWindow()); return 0; }
        var years = args.Skip(1).Select(a => int.TryParse(a, out var y) ? y : 0).Where(Installer.Years.Contains).ToList();
        if (args[0] is not ("/install" or "/remove") || years.Count == 0) return 2;
        var installer = new Installer(args.Skip(1).FirstOrDefault(Path.IsPathRooted) ?? Installer.DefaultRoot);
        try { foreach (var year in years) if (args[0] == "/install") installer.Install(year); else { installer.Remove(year); installer.Forget(); } return 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 1; }
    }
}

/// <summary>Three pages: why it was made, what to install, and what to do next.</summary>
internal sealed class SetupWindow : BrandWindow
{
    private readonly Installer _installer = new(Installer.DefaultRoot);
    private readonly List<(int Year, CheckBox Box)> _years = [];
    private CheckBox? _template, _link;

    public SetupWindow() : base("القرين", "رفيق التمبلت العربي داخل Revit", 640, 660)
    {
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowWelcome();
    }

    internal void ShowWelcome()
    {
        Clear();
        var lines = new (string Text, double Size, System.Windows.Media.Brush Brush, bool Strong, double Gap)[]
        {
            ("بسم الله الرحمن الرحيم", 19, Brand.GoldText, false, 22),
            (Credits.Dedication, 20, Brand.Ink, true, 10),
            (Credits.Prayer, 17, Brand.Quiet, false, 26),
        };
        var delay = 0.25;
        foreach (var (text, size, brush, strong, gap) in lines)
        {
            var t = Brand.Text(text, size, brush, strong); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 0, 0, gap); t.LineHeight = size * 1.7;
            Body.Children.Add(t); Brand.Enter(t, delay, 16, 0.7); delay += 0.35;
        }
        var rule = new Border { Height = 1.5, Background = Brand.Gold, Width = 220, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 22) };
        Body.Children.Add(rule);
        if (SystemParameters.ClientAreaAnimation) rule.BeginAnimation(WidthProperty, new DoubleAnimation(0, 220, TimeSpan.FromSeconds(0.9)) { BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        var maker = Brand.Text(Credits.MadeBy, 18, Brand.Ink, true); maker.TextAlignment = TextAlignment.Center; maker.Margin = new Thickness(0, 0, 0, 20);
        Body.Children.Add(maker); Brand.Enter(maker, delay + 0.2, 16, 0.7);
        var privacy = Brand.Text(Credits.Privacy, 14, Brand.Quiet); privacy.TextAlignment = TextAlignment.Center;
        Body.Children.Add(privacy); Brand.Enter(privacy, delay + 0.45, 10, 0.7);
        Actions("مجاني للجميع.", ("ابدأ التثبيت", ShowChoices));
    }

    internal void ShowChoices()
    {
        Clear();
        var years = new WrapPanel();
        foreach (var year in Installer.Years)
        {
            var found = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Autodesk", "Revit " + year, "Revit.exe"));
            var has = _installer.Has(year);
            var box = new CheckBox { Content = $"Revit {year}" + (has ? " (القرين مثبّت، وسيُحدَّث)" : found ? "" : " (لم أجده)"), IsChecked = found || has, Style = (Style)Resources["Tick"], Width = 270 };
            _years.Add((year, box)); years.Children.Add(box);
        }
        Step(1, "ثبّته على", "علّمنا لك ما وجدناه على جهازك. إن كان Revit في مكان آخر فعلّمه بنفسك.", years);
        if (Installer.HasTemplate)
        {
            _template = new CheckBox { Content = "التمبلت العربي", IsChecked = true, Style = (Style)Resources["Tick"] };
            void Fits() { _template.IsEnabled = _years.Any(y => y.Year >= 2026 && y.Box.IsChecked == true); if (!_template.IsEnabled) _template.IsChecked = false; else _template.IsChecked = true; }
            foreach (var (_, box) in _years) { box.Checked += (_, _) => Fits(); box.Unchecked += (_, _) => Fits(); }
            Fits();
            Step(2, "معه التمبلت", "يعمل في Revit 2026 وما بعده، ويجده القرين وحده عند إنشاء مشروع جديد.", _template);
        }
        _link = new CheckBox { Content = "افتح لي صفحة تنزيل rvt-mcp بعد التثبيت", Style = (Style)Resources["Tick"] };
        Step(Installer.HasTemplate ? 3 : 2, "الربط بالذكاء الاصطناعي (اختياري)", "أداة مجانية مفتوحة المصدر من جهة مستقلة عنّا، تتيح لمساعدك العمل داخل Revit. القرين يعمل بدونها.", _link);
        var remove = Installer.Years.Any(_installer.Has);
        if (remove) Actions("", ("ثبّت", Install), ("أزِل القرين", Remove)); else Actions("", ("ثبّت", Install));
        if (_years.All(y => y.Box.IsChecked != true)) Say($"لم أجد Revit {string.Join(" أو ", Installer.Years)} على هذا الجهاز.", true);
        for (var i = 0; i < Body.Children.Count; i++) Brand.Enter(Body.Children[i], 0.08 * i, 12, 0.4);
    }

    internal void ShowDone()
    {
        Clear();
        var title = Brand.Text("تم التثبيت", 25, Brand.Good, true); title.TextAlignment = TextAlignment.Center; title.Margin = new Thickness(0, 14, 0, 20);
        Body.Children.Add(title);
        Step(1, "أغلق Revit إن كان مفتوحًا، ثم افتحه", null, Brand.Text("إن سألك عن القرين أول مرة، اختر Always Load.", 14, Brand.Quiet));
        Step(2, "اضغط زر «القرين» في شريط Add-Ins", null, Brand.Text("تفتح اللوحة بجانب مشروعك، ومعها أدوات أوتوكاد واللقطات.", 14, Brand.Quiet));
        var links = new WrapPanel();
        foreach (var (name, address) in new[] { ("صفحتي على فيسبوك", Credits.Facebook), ("قناتي على تيليجرام", Credits.Telegram) })
            if (address.Length > 0) { var b = Brand.Button(this, "Line", name, () => Brand.Browse(address)); b.Margin = new Thickness(0, 0, 10, 0); links.Children.Add(b); }
        Step(3, "تابعني", "للشروحات والإصدارات الجديدة.", links);
        Actions("ادعُ لوالديّ بالصحة وطول العمر.", ("إنهاء", Close));
        for (var i = 0; i < Body.Children.Count; i++) Brand.Enter(Body.Children[i], 0.12 * i, 14, 0.5);
        if (_link?.IsChecked == true) Brand.Browse(Credits.RevitMcp);
    }

    private void Clear() { Body.Children.Clear(); Foot.Children.Clear(); _years.Clear(); }

    private void Actions(string words, params (string Title, Action Do)[] actions)
    {
        for (var i = 0; i < actions.Length; i++) { var b = Brand.Button(this, i == 0 ? "Act" : "Line", actions[i].Title, actions[i].Do); if (i > 0) b.Margin = new Thickness(10, 0, 10, 0); else b.IsDefault = true; DockPanel.SetDock(b, Dock.Right); Foot.Children.Add(b); }
        Foot.Children.Add(Live(words));
        if (IsLoaded) First();
    }

    private void Say(string text, bool isProblem) { var line = Foot.Children.OfType<TextBlock>().First(); Tell(line, text); line.Foreground = isProblem ? Brand.Bad : Brand.Good; }

    private async void Install()
    {
        var template = _template?.IsChecked == true;
        if (await Act(year => _installer.Install(year), template ? Installer.InstallTemplate : null, "يُثبَّت الآن… لا تغلق النافذة.")) ShowDone();
    }

    private async void Remove()
    {
        var years = _years.Where(y => y.Box.IsChecked == true && _installer.Has(y.Year)).Select(y => y.Year).ToList();
        if (years.Count == 0) { Say("القرين غير مثبّت على ما علّمته.", true); return; }
        var last = Installer.Years.Where(_installer.Has).All(years.Contains);
        var ask = $"سيُزال القرين من Revit {string.Join(" و", years)}." + (last ? " ويُزال معه التمبلت الذي جاء به وإعداداته." : "") + "\nمشاريعك تبقى كما هي. أتريد المتابعة؟";
        if (MessageBox.Show(this, ask, "القرين", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) != MessageBoxResult.Yes) return;
        if (await Act(year => { if (years.Contains(year)) _installer.Remove(year); }, _installer.Forget, "يُزال الآن…")) { ShowChoices(); Say("أُزيل القرين. لم تتغير مشاريعك.", false); }
    }

    private async System.Threading.Tasks.Task<bool> Act(Action<int> act, Action? after, string meanwhile)
    {
        var chosen = _years.Where(y => y.Box.IsChecked == true).Select(y => y.Year).ToList();
        if (chosen.Count == 0) { Say("اختر إصدارًا واحدًا على الأقل.", true); return false; }
        // Revit keeps the files of a running add-in to itself, and so does an assistant that is connected to it.
        if (chosen.Any(_installer.Has) && Process.GetProcessesByName("Revit").Length > 0) { Say("Revit مفتوح. احفظ عملك وأغلقه، ثم اضغط مرة أخرى.", true); return false; }
        if (Process.GetProcessesByName("QareenLink").Length > 0) { Say("مساعد الذكاء الاصطناعي متصل بالقرين. أغلق برنامجه، ثم اضغط مرة أخرى.", true); return false; }
        Say(meanwhile, false);
        Body.IsEnabled = Foot.IsEnabled = false;
        try { await System.Threading.Tasks.Task.Run(() => { foreach (var year in chosen) act(year); after?.Invoke(); }); return true; }
        catch (UnauthorizedAccessException) { Say("توجد نسخة قديمة ثُبّتت لكل مستخدمي الجهاز، ولا يسمح Windows بإزالتها من هنا. أغلق هذه النافذة، وافتح الملف مرة واحدة بالزر الأيمن ثم «تشغيل كمسؤول» واختر «أزِل القرين». بعدها ثبّته بالطريقة العادية.", true); }
        catch (IOException error) { Say("لم يكتمل: " + error.Message, true); }
        finally { Body.IsEnabled = Foot.IsEnabled = true; }
        return false;
    }
}

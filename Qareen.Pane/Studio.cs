using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Qareen.Core;

namespace Qareen.Pane;

/// <summary>Sheets, then the AutoCAD version, then the unit, then the output: one drawing file.</summary>
internal sealed class CadWindow : BrandWindow
{
    public CadWindow(ProjectState state, Action<CadRequest> export) : base("أوتوكاد في ملف واحد", "كل اللوحات التي تختارها داخل ملف DWG واحد، بمقاساتها الحقيقية.", 680, 860)
    {
        var first = state.Packages.FirstOrDefault(Audit.IsFull) ?? state.Packages.FirstOrDefault();
        var start = new HashSet<string>(first?.SheetKeys ?? state.Sheets.Select(s => s.Key).ToList());
        var sheets = new TickList(this, state.Sheets.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).Select(s => (s.Key, $"{s.Number}   {s.Name}", start.Contains(s.Key))), ListHeight(190));
        var sets = new WrapPanel();
        void Offer(string title, IReadOnlyList<string> keys) { var b = Brand.Button(this, "Line", keys.Count == 0 ? title : $"{title} ({keys.Count})", () => sheets.Choose(new HashSet<string>(keys))); b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(11, 5, 11, 5); sets.Children.Add(b); }
        foreach (var package in state.Packages.Where(p => p.SheetKeys.Count > 0)) Offer(package.Name, package.SheetKeys);
        Offer("كل اللوحات", state.Sheets.Select(s => s.Key).ToList());
        Offer("إلغاء التحديد", []);
        var pick = new StackPanel(); pick.Children.Add(sets); pick.Children.Add(sheets);
        Step(1, "اللوحات", "اختر مجموعة جاهزة أو علّم اللوحات بنفسك.", pick);

        var version = new Choice<CadVersion>(this, "إصدار أوتوكاد", [("2018 وما بعده", CadVersion.R2018), ("2013", CadVersion.R2013), ("2010", CadVersion.R2010), ("2007", CadVersion.R2007)], CadVersion.R2018);
        Step(2, "إصدار أوتوكاد", "إن كان المستلم يستعمل إصدارًا قديمًا، فاختر إصداره أو أقدم منه.", version);

        var unit = new Choice<CadUnit>(this, "الوحدات", [("مليمتر", CadUnit.Millimeter), ("سنتيمتر", CadUnit.Centimeter), ("متر", CadUnit.Meter), ("بوصة", CadUnit.Inch), ("قدم", CadUnit.Foot)], state.Unit);
        Step(3, "الوحدات", "المختارة الآن هي وحدة مشروعك.", unit);

        var setup = new Choice<string>(this, "الإخراج", new[] { ("كما في Revit", "") }.Concat(state.CadSetups.Select(s => (s, s))), "");
        Step(4, "الإخراج", state.CadSetups.Count > 0 ? "الألوان والطبقات كما تظهر في Revit، أو من إعدادات التصدير المحفوظة في مشروعك." : "الألوان والخطوط والطبقات كما تظهر في Revit. إن حفظت إعداد تصدير في مشروعك ظهر هنا.", setup);

        // A set lends its name only to exactly its own sheets, so half a set is never filed as the whole.
        string Name() => state.Packages.FirstOrDefault(p => new HashSet<string>(p.SheetKeys).SetEquals(sheets.Chosen))?.Name ?? (sheets.Chosen.Count == state.Sheets.Count ? "كل اللوحات" : "لوحات مختارة");
        var line = Live();
        var go = Brand.Button(this, "Act", "صدّر الملف", () => { Close(); export(new CadRequest(Name(), sheets.Chosen, version.Value, unit.Value, setup.Value)); });
        go.IsDefault = true;
        void Count()
        {
            var n = sheets.Chosen.Count;
            go.IsEnabled = n > 0;
            Tell(line, n == 0 ? "اختر لوحة واحدة على الأقل." : $"{Counted.Sheets(n)} · أوتوكاد {version.Title} · {unit.Title} · {setup.Title}\nيُحفظ في مجلد DWG بجانب المشروع. ينشغل Revit حتى ينتهي.");
        }
        sheets.Changed += Count; version.Changed += Count; unit.Changed += Count; setup.Changed += Count; Count();
        DockPanel.SetDock(go, Dock.Right); Foot.Children.Add(go); Foot.Children.Add(line);
    }
}

/// <summary>Pictures of chosen places, ready to be pasted into any AI renderer.</summary>
internal sealed class ShotWindow : BrandWindow
{
    public ShotWindow(ProjectState state, Action<ShotRequest> take) : base("لقطات للرندر", "صور كاملة عالية الدقة من أماكن محددة، جاهزة للصق في برنامج الرندر الذي تفضله.", 640, 760)
    {
        var cameras = new TickList(this, state.Cameras.OrderByDescending(c => c.IsPerspective).ThenBy(c => c.Name, StringComparer.CurrentCulture).Select(c => (c.Key, c.Name + (c.IsPerspective ? "" : "   (ثلاثي الأبعاد متوازٍ)"), c.IsPerspective)), ListHeight(170));
        var around = new CheckBox { Content = "ضع خمس كاميرات حول المبنى: أربع زوايا بمستوى النظر، وواحدة من الأعلى. تبقى في مشروعك", IsChecked = state.Cameras.Count == 0, Style = (Style)Resources["Tick"], Margin = new Thickness(0, 0, 0, 8) };
        var places = new StackPanel(); places.Children.Add(around); if (state.Cameras.Count > 0) places.Children.Add(cameras);
        Step(1, "الأماكن", "كاميرات مشروعك تظهر هنا. ضع كاميرا في أي مكان من View › 3D View › Camera.", places);
        var look = new Choice<ShotLook>(this, "شكل الصورة", [("مظللة بحدود", ShotLook.Shaded), ("خطوط فقط", ShotLook.Lines), ("كما في المنظر", ShotLook.AsShown)], ShotLook.Shaded);
        Step(2, "شكل الصورة", "المظللة بحدود أوضح لبرامج الذكاء الاصطناعي.", look);
        var size = new Choice<int>(this, "الدقة", [("1920", 1920), ("3840 (4K)", 3840), ("6000", 6000)], 3840);
        Step(3, "العرض بالبكسل", null, size);
        Body.Children.Add(Brand.Text("مع الصور وصف جاهز للرندر. وتُنسخ الصور أيضًا: افتح برنامجك واضغط Ctrl+V. القرين لا يرسلها إلى أي جهة.", 13, Brand.Quiet));

        var line = Live();
        var go = Brand.Button(this, "Act", "التقط", () => { Close(); take(new ShotRequest(state.Cameras.Count > 0 ? cameras.Chosen : [], around.IsChecked == true, size.Value, look.Value)); });
        go.IsDefault = true;
        void Count() { var n = (state.Cameras.Count > 0 ? cameras.Chosen.Count : 0) + (around.IsChecked == true ? 5 : 0); go.IsEnabled = n > 0; Tell(line, n == 0 ? "اختر مكانًا واحدًا على الأقل." : $"{Counted.Shots(n)} · {look.Title} · {size.Title}\nتُحفظ في مجلد «لقطات» بجانب المشروع."); }
        cameras.Changed += Count; look.Changed += Count; size.Changed += Count; around.Checked += (_, _) => Count(); around.Unchecked += (_, _) => Count(); Count();
        DockPanel.SetDock(go, Dock.Right); Foot.Children.Add(go); Foot.Children.Add(line);
    }
}

public sealed class AboutWindow
{
    public static void Present(string version, News? news = null) => new Page(version, news).Present();

    internal sealed class Page : BrandWindow
    {
        public Page(string version, News? news = null) : base("القرين", $"الإصدار {version} · رفيق التمبلت العربي داخل Revit", 560, 640)
        {
            var maker = Brand.Text(Credits.MadeBy, 20, Brand.Ink, true); maker.TextAlignment = TextAlignment.Center; maker.Margin = new Thickness(0, 6, 0, 16);
            Body.Children.Add(maker);
            var gift = new StackPanel { Margin = new Thickness(22, 16, 22, 16) };
            foreach (var (text, size, brush) in new[] { (Credits.Dedication, 16.0, Brand.Ink), (Credits.Prayer, 14.5, Brand.GoldText) }) { var t = Brand.Text(text, size, brush); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 3, 0, 3); gift.Children.Add(t); }
            Body.Children.Add(new Border { Background = Brand.Wash, BorderBrush = Brand.Gold, BorderThickness = new Thickness(0, 1, 0, 1), Child = gift });
            var links = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 12) };
            foreach (var (title, address) in new[] { ("صفحتي على فيسبوك", Credits.Facebook), ("قناتي على تيليجرام", Credits.Telegram), ("التحديثات", Credits.Updates) })
                if (address.Length > 0) { var b = Brand.Button(this, "Line", title, () => Brand.Browse(address)); b.Margin = new Thickness(5); links.Children.Add(b); }
            Body.Children.Add(links);
            if (news != null)
            {
                var tell = new CheckBox { Content = Brand.Text("نبّهني عند نزول إصدار جديد", 14, Brand.Ink), IsChecked = news.Wanted == true, Style = (Style)Resources["Tick"], HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
                tell.Checked += (_, _) => news.Want(true); tell.Unchecked += (_, _) => news.Want(false);
                Body.Children.Add(tell);
            }
            var privacy = Brand.Text(Credits.Privacy, 13, Brand.Quiet); privacy.TextAlignment = TextAlignment.Center;
            Body.Children.Add(privacy);
            var free = Brand.Text("مجاني للجميع.", 13.5, Brand.Quiet); free.VerticalAlignment = VerticalAlignment.Center;
            var go = Brand.Button(this, "Act", "إغلاق", Close); go.IsDefault = true; DockPanel.SetDock(go, Dock.Right); Foot.Children.Add(go); Foot.Children.Add(free);
        }
    }
}

/// <summary>The user writes what went wrong and sees every word that would leave. Copying is the only thing it does.</summary>
internal sealed class ReportWindow : BrandWindow
{
    private readonly TextBox _words;
    private bool _copied;
    protected override void First() => _words.Focus();

    /// <summary>Esc must not throw away what was written.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_copied && _words.Text.Trim().Length > 0 && MessageBox.Show(this, "لم تنسخ البلاغ بعد. أتغلق النافذة ويضيع ما كتبته؟", "القرين", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == MessageBoxResult.No) e.Cancel = true;
    }

    public ReportWindow(string lastMessage, string version, string revit) : base("أبلغ عن خطأ", "اكتبه بكلماتك. لا يُرسل شيء تلقائيًا.", 600, 720)
    {
        _words = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 120, Padding = new Thickness(10), BorderBrush = Brand.Rule, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 14.5 };
        System.Windows.Automation.AutomationProperties.SetName(_words, "وصف الخطأ");
        Step(1, "ماذا حدث؟", "ماذا ضغطت، وماذا توقعت أن يحدث؟", _words);
        var last = new CheckBox { Content = "أضف آخر رسالة خطأ ظهرت في القرين", IsEnabled = lastMessage.Length > 0, Style = (Style)Resources["Tick"] };
        Body.Children.Add(last);
        var shown = Brand.Text("", 13, Brand.Quiet);
        Step(2, "هذا كل ما في البلاغ", "تُحذف المسارات والروابط وعناوين البريد. صفحة البلاغات عامة يراها الجميع، فراجع النص قبل نسخه.", new Border { Background = Brand.Wash, Padding = new Thickness(12), Child = shown });
        var done = Live();
        string Text() => Report.Write(_words.Text, last.IsChecked == true ? lastMessage : "", version, revit);
        var copy = Brand.Button(this, "Act", "انسخ البلاغ", () =>
        {
            try { Clipboard.SetDataObject(Text(), true); _copied = true; Tell(done, "نُسخ. ألصقه في صفحة البلاغات."); done.Foreground = Brand.Good; }
            catch (System.Runtime.InteropServices.ExternalException) { Tell(done, "الحافظة مشغولة ببرنامج آخر. أعد الضغط."); done.Foreground = Brand.Bad; }
        });
        void Show() { shown.Text = Text(); copy.IsEnabled = _words.Text.Trim().Length > 0; }
        _words.TextChanged += (_, _) => Show(); last.Checked += (_, _) => Show(); last.Unchecked += (_, _) => Show(); Show();
        var page = Brand.Button(this, "Line", "افتح صفحة البلاغات", () => Brand.Browse(Credits.Reports)); page.Margin = new Thickness(10, 0, 10, 0);
        DockPanel.SetDock(copy, Dock.Right); DockPanel.SetDock(page, Dock.Right); Foot.Children.Add(copy); Foot.Children.Add(page); Foot.Children.Add(done);
    }
}

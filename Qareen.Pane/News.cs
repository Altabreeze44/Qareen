using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Qareen.Core;

namespace Qareen.Pane;

/// <summary>Tells about a new version, only for a user who said yes. It reads GitHub's public list of releases and sends nothing of its own: no name, no file, no version, no identifier.</summary>
public sealed class News
{
    private readonly string _file;
    private readonly Func<Task<string>> _ask;
    private readonly object _gate = new();
    private NewsNote _note;

    public News(string file, string version, Func<Task<string>>? ask = null)
    {
        _file = file;
        Version = version;
        _ask = ask ?? Ask;
        _note = Load();
    }

    /// <summary>Raised on whichever thread learned something.</summary>
    public event Action? Changed;
    public string Version { get; }
    public bool? Wanted => _note.Wanted;
    public string Offer => NewsRules.Offer(_note, Version);

    public void Want(bool yes)
    {
        Keep(n => n.Wanted = yes);
        Start();
    }

    /// <summary>Quiet about this version; a later one is told again.</summary>
    public void PutOff() => Keep(n => n.Skipped = n.Latest);

    /// <summary>Looks in the background when it is allowed and a day has passed. Without a connection nothing is said.</summary>
    public void Start()
    {
        var go = false;
        // The file is read again because another Revit may have looked already.
        Keep(n => { go = n.Wanted == true && NewsRules.IsDue(n.Checked, DateTime.UtcNow); if (go) n.Checked = DateTime.UtcNow; });
        if (go) _ = Task.Run(LookAsync);
    }

    private async Task LookAsync()
    {
        try
        {
            var latest = NewsRules.Highest(await _ask().ConfigureAwait(false));
            if (latest.Length > 0) Keep(n => n.Latest = latest);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException or System.Text.RegularExpressions.RegexMatchTimeoutException) { /* Tomorrow is soon enough. */ }
    }

    private static async Task<string> Ask()
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1_000_000 };
        // GitHub refuses a request without a name; this one is the same for everybody.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Qareen");
        return await client.GetStringAsync(Credits.Versions).ConfigureAwait(false);
    }

    private NewsNote Load()
    {
        try { return File.Exists(_file) ? NewsRules.Read(File.ReadAllText(_file)) : new NewsNote(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new NewsNote(); }
    }

    private void Keep(Action<NewsNote> change)
    {
        lock (_gate)
        {
            var saved = Load();
            // An answer that could not be saved still holds until Revit closes.
            if (saved.Wanted is null && _note.Wanted is not null) saved = _note;
            var before = NewsRules.Write(saved);
            change(saved);
            _note = saved;
            if (NewsRules.Write(saved) != before)
                try { Directory.CreateDirectory(Path.GetDirectoryName(_file)!); File.WriteAllText(_file, NewsRules.Write(saved)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The answer holds until Revit closes. */ }
        }
        Changed?.Invoke();
    }
}

/// <summary>One quiet strip under the panel's head: the question once, and later the new version. Otherwise it takes no room.</summary>
internal sealed class NewsStrip : Border
{
    private readonly News _news;
    private readonly FrameworkElement _panel;
    private readonly Action<string> _say;

    public NewsStrip(News news, FrameworkElement panel, Action<string> say)
    {
        _news = news; _panel = panel; _say = say;
        Style = (Style)panel.FindResource("Cell");
        SetResourceReference(BackgroundProperty, "Wash");
        news.Changed += () => Dispatcher.BeginInvoke(new Action(Fill), DispatcherPriority.Background);
        Fill();
    }

    private void Fill()
    {
        var offer = _news.Offer;
        Visibility = _news.Wanted is null || offer.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_news.Wanted is null)
            Show("أنبّهك عند نزول إصدار جديد؟", "يقرأ القرين رقم آخر إصدار من صفحته على GitHub، مرة في اليوم على الأكثر. لا يرسل اسمك ولا شيئًا من مشروعك.",
                "نعم، نبّهني", () => { _news.Want(true); _say("سينبّهك القرين عند نزول إصدار جديد. توقفه متى شئت من «عن القرين»."); },
                "لا", () => { _news.Want(false); _say("لن يتصل القرين بالإنترنت. إن غيّرت رأيك فالخيار في «عن القرين»."); });
        else if (offer.Length > 0)
            Show($"نزل إصدار جديد: {offer}", $"إصدارك الآن {_news.Version}. نزّل الملف، ثم أغلق Revit وشغّله فوق القديم.", "افتح صفحة التحميل", () => Brand.Browse(Credits.Updates), "لاحقًا", _news.PutOff);
    }

    private void Show(string title, string line, string yes, Action accept, string no, Action refuse)
    {
        var column = new StackPanel();
        column.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap });
        column.Children.Add(new TextBlock { Text = line, Style = (Style)_panel.FindResource("Caption"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
        var row = new WrapPanel();
        foreach (var (text, style, act) in new[] { (yes, "Act", accept), (no, "Line", refuse) })
        {
            var button = new Button { Content = text, Style = (Style)_panel.FindResource(style), Margin = new Thickness(0, 0, 8, 2) };
            // Buttons act on press; the strip may go away, so it waits until the press is over.
            button.Click += (_, _) => Dispatcher.BeginInvoke(act, DispatcherPriority.ApplicationIdle);
            row.Children.Add(button);
        }
        column.Children.Add(row);
        Child = column;
    }
}

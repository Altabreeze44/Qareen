using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class ReportTests
{
    [Fact]
    public void A_report_carries_the_words_and_no_trace_of_who_wrote_them()
    {
        var text = Report.Write(" الزر لا يعمل ", "لم يكتمل: C:\\Users\\Sami\\فيلا العميل\\a.rvt\nالسبب", "1.0.0", "2026");
        Assert.Contains("الزر لا يعمل", text); Assert.Contains("السبب", text); Assert.Contains("1.0.0", text);
        Assert.DoesNotContain("Sami", text); Assert.DoesNotContain("العميل", text);
        Assert.DoesNotContain("office", Report.Scrub(@"\\office\share\x"));
        Assert.DoesNotContain("me@", Report.Scrub("راسلني me@mail.com"));
        foreach (var leak in new[] { "Autodesk Docs://Villa Ahmed Salem/Project One.rvt", "C:/Users/Ahmed/a.rvt", "C:\\Users\\Sami\\فيلا «Ahmed»\\a.rvt", "file:///C:/Users/Sami Ahmed/a.rvt" }) Assert.DoesNotContain("Ahmed", Report.Scrub("قبل " + leak));
        Assert.Equal(("لوحة واحدة", "لوحتان", "5 لوحات", "52 لوحة", "103 لوحات"), (Counted.Sheets(1), Counted.Sheets(2), Counted.Sheets(5), Counted.Sheets(52), Counted.Sheets(103)));
        Assert.DoesNotContain("Client", Report.Scrub("Autodesk Docs://Client/a.rvt"));
    }
}

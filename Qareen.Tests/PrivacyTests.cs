using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class PrivacyTests
{
    [Theory]
    [InlineData("عميل_اسم العميل", "سالم", true)]
    [InlineData("عميل_اسم العميل", "اسم العميل", false)]
    [InlineData("أرض_رقم_الصك", "000000000000", false)]
    [InlineData("أرض_رقم_الصك", "310245", true)]
    [InlineData("أرض_الحي", "—", false)]
    [InlineData("هوية_تواصل", "٠٥٥", true)]
    [InlineData("مشروع_رقم المشروع", "AR-2026-001", false)]
    public void Personal_values_are_told_from_placeholders(string name, string value, bool personal) => Assert.Equal(personal, PrivacyRules.IsPersonal(new Field("k", name, value)));

    [Fact]
    public void Every_neutral_value_is_clean_and_asked_for_in_a_project()
    {
        foreach (var name in new[] { "عميل_اسم العميل", "عميل_العنوان", "هوية_اسم_المكتب", "هوية_الاسم تحت الشعار", "أرض_الحي", "مكتب_رقم_الترخيص" })
        {
            var clean = new Field("k", name, PrivacyRules.Neutral(name));
            Assert.False(PrivacyRules.IsPersonal(clean));
            Assert.True(clean.IsMissing);
        }
    }

    [Theory]
    [InlineData("AR2026001-ABC-ZZ-00-DR-A-1001", "AR2026001-OFF-ZZ-00-DR-A-1001")]
    [InlineData("AR2026001-OFF-ZZ-00-DR-A-1001", null)]
    [InlineData("A-101", null)]
    public void Container_codes_lose_the_office(string code, string? clean) => Assert.Equal(clean, PrivacyRules.CleanContainer(code));

    [Theory]
    [InlineData(@"C:\Users\Someone\Downloads\a.pdf", true)]
    [InlineData("Autodesk Docs://Client/a.png", true)]
    [InlineData("file:///C:/a.png", true)]
    [InlineData(@"D:\10 Office\Client\a.pdf", true)]
    [InlineData("revitlogo.bmp", false)]
    [InlineData(null, false)]
    public void Full_paths_name_their_owner(string? path, bool names) => Assert.Equal(names, PrivacyRules.NamesOwner(path));

    [Fact]
    public void Only_the_template_file_reports_private_data()
    {
        var facts = new AuditFacts { PrivateData = ["اسم"], Leftovers = ["قديم"] };
        Assert.Contains(Audit.Run(new ProjectState { IsFromTemplate = true, IsTemplateFile = true }, facts), f => f.Repair == Repair.PrivateData);
        Assert.DoesNotContain(Audit.Run(new ProjectState { IsFromTemplate = true }, facts), f => f.Repair is Repair.PrivateData or Repair.Leftovers);
    }
}

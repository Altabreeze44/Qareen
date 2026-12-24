using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class IssueTests
{
    private static IssueSheet Sheet(string number, string revision = "P01", string date = "2026-01-05") => new(number, number, "لوحة") { Revision = revision, Date = date, Suitability = "S3", Container = "X-" + number };
    private static IssueCheck Check(params IssueSheet[] sheets) => IssueRules.Check(Facts(sheets));
    private static IssueFacts Facts(params IssueSheet[] sheets) => new() { PackageName = "البلدية", Sheets = sheets, Containers = sheets.Select(s => new ContainerCode(s.Key, s.Title, s.Container)).ToList() };
    private static RegisterEntry Entry(string name = "مسقط") => new() { Date = "2026-01-05", Package = "البلدية", SheetNumber = "2101", SheetName = name, Container = "X", Revision = "P02", Suitability = "S3", File = "a/b.pdf" };

    [Theory]
    [InlineData("P01", "P02")]
    [InlineData("P09", "P10")]
    [InlineData("P99", "P100")]
    [InlineData("C01", "C02")]
    [InlineData("P001", "P002")]
    [InlineData("p1", "p2")]
    [InlineData(" P٠٩ ", "P10")]
    [InlineData("03", "04")]
    [InlineData("P02.05", "P03")]
    [InlineData("", "P01")]
    [InlineData(null, "P01")]
    [InlineData("نهائي", null)]
    [InlineData("P-02", null)]
    [InlineData("P02 معدلة", null)]
    public void Next_revision(string? now, string? next) => Assert.Equal(next, IssueRules.Next(now));

    [Theory]
    [InlineData("P04", "P01", "P03", "P02")]
    [InlineData("P02", "P01", "", "نهائي")]
    [InlineData("C03", "P07", "C02")]
    [InlineData("P06", "P02", "5")]
    [InlineData("P01", "")]
    public void Package_agrees_on_one_revision_above_all(string next, params string[] now) => Assert.Equal(next, IssueRules.AgreedNext(now));

    [Theory]
    [InlineData("C01", "P07", "P05")]
    [InlineData("C001", "P007")]
    [InlineData("C04", "C03", "P09")]
    [InlineData("C01")]
    public void Contractual_series_starts_its_own_count(string next, params string[] now) => Assert.Equal(next, IssueRules.Contractual(now));

    [Fact]
    public void First_issue_keeps_the_revision_the_template_gave()
    {
        var check = Check(Sheet("1", date: ""), Sheet("2", date: ""));
        Assert.True(check.IsFirst);
        Assert.Equal("P01", check.Revision);
        Assert.Null(IssueRules.Problem("P01", [Sheet("1", date: "")]));
        Assert.Equal("P02", Check(Sheet("1"), Sheet("2", date: "")).Revision);
        Assert.Equal("P03", Check(Sheet("1", "P02", "")).Revision);
        Assert.False(Check(Sheet("1", "نهائي", "")).IsFirst);
    }

    [Theory]
    [InlineData("P02", false)]
    [InlineData("P01", false)]
    [InlineData("P03", true)]
    [InlineData("C01", true)]
    [InlineData("P03.01", false)]
    [InlineData("P00", false)]
    [InlineData("نهائي", false)]
    [InlineData("", false)]
    public void An_issued_revision_is_not_used_again(string wanted, bool accepted) => Assert.Equal(accepted, IssueRules.Problem(wanted, [Sheet("1", "P02"), Sheet("2")]) is null);

    [Fact]
    public void Every_proposal_is_accepted()
    {
        IssueSheet[][] packages = [[Sheet("1")], [Sheet("1", "P03"), Sheet("2", "C01")], [Sheet("1", ""), Sheet("2", "7")], [Sheet("1", "C01", "")], [Sheet("1", "نهائي", "")], [Sheet("1", "P01", ""), Sheet("2", "C01", "")]];
        foreach (var package in packages)
        {
            var check = Check(package);
            Assert.Null(IssueRules.Problem(check.Revision, package));
            Assert.Null(IssueRules.Problem(check.ContractualRevision, package));
        }
    }

    [Fact]
    public void A_ready_package_has_nothing_to_say()
    {
        var check = Check(Sheet("1"), Sheet("2"));
        Assert.True(check.CanIssue);
        Assert.Empty(check.Warnings);
        Assert.Null(check.Typed);
        Assert.Equal("للمراجعة", check.Purpose!.Title);
        Assert.Equal("P02", check.Request().Revision);
        Assert.Equal("P02", check.Request(IssuePurpose.Of("s4")).Revision);
        Assert.Equal("C01", check.Request(IssuePurpose.Of("A1")).Revision);
    }

    [Fact]
    public void Unfinished_work_warns_but_does_not_block()
    {
        var sheet = Sheet("1"); sheet.IsFinished = false; sheet.IsEmpty = true; sheet.Container = ""; sheet.Suitability = ""; sheet.HeldBy = "زميل";
        var facts = Facts(sheet); facts.MissingClientData = ["العميل: اسم العميل"];
        var check = IssueRules.Check(facts);
        Assert.True(check.CanIssue);
        Assert.Equal(6, check.Warnings.Count);
    }

    [Fact]
    public void Only_a_wrong_issue_blocks()
    {
        Assert.False(Check().CanIssue);
        var twin = Sheet("2"); twin.Container = "x-1";
        Assert.False(Check(Sheet("1"), twin).CanIssue);
        var unstamped = Sheet("1"); unstamped.CanBeStamped = false;
        Assert.Equal("1", Assert.Single(Assert.Single(Check(unstamped).Blockers).Keys));
        var facts = Facts(Sheet("1")); facts.IsTemplateFile = true;
        Assert.False(IssueRules.Check(facts).CanIssue);
    }

    [Fact]
    public void A_twin_outside_the_package_only_warns()
    {
        var facts = Facts(Sheet("1"));
        facts.Containers = [.. facts.Containers, new("9", "9 أخرى", "X-1"), new("7", "7", "Y"), new("8", "8", "Y")];
        var check = IssueRules.Check(facts);
        Assert.True(check.CanIssue);
        Assert.Single(check.Warnings);
    }

    [Fact]
    public void Typed_wording_is_shown_before_it_is_replaced()
    {
        var check = Check(Sheet("1"), Sheet("2", "نهائي"));
        Assert.Contains("نهائي", Assert.Single(check.Typed!.Places));
        Assert.Equal("P02", check.Revision);
    }

    [Fact]
    public void Preliminary_sheets_do_not_turn_contractual_silently()
    {
        var check = Check(Sheet("1", "P03"), Sheet("2", "C01"));
        Assert.Equal("C02", check.Revision);
        Assert.Contains(check.Warnings, w => w.Title.Contains("تعاقدية") && w.Keys.Single() == "1");
    }

    [Fact]
    public void Purpose_and_series_must_agree()
    {
        var built = Sheet("1"); built.Suitability = "A1";
        Assert.Single(Check(built).Warnings);
        built.Revision = "C01";
        Assert.Empty(Check(built).Warnings);
        built.Suitability = "S4";
        Assert.Single(Check(built).Warnings);
    }

    [Fact]
    public void Dates_are_gregorian_with_western_digits()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            Assert.Equal("2026-01-05", IssueRules.DateText(new DateTime(2026, 1, 5)));
            Assert.Equal("البلدية P02 2026-01-05", IssueRules.FolderName("البلدية", "P02", new DateTime(2026, 1, 5)));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Names_are_safe_and_never_taken()
    {
        var now = new DateTime(2026, 1, 5, 14, 7, 0);
        Assert.Equal("أ-ب P02 2026-01-05 140700", IssueRules.FileName("أ/ب", "P02", now, _ => false));
        var taken = new HashSet<string> { "أ P02 2026-01-05 140700", "أ P02 2026-01-05 140700 (2)" };
        Assert.Equal("أ P02 2026-01-05 140700 (3)", IssueRules.FileName("أ", "P02", now, taken.Contains));
        Assert.Equal("-", IssueRules.SafeName(" .. "));
        Assert.Equal(50, IssueRules.SafeName(new string('ب', 200)).Length);
    }

    [Fact]
    public void Register_grows_and_keeps_what_it_had()
    {
        var one = RegisterRules.Append(null, [Entry()], ',')!;
        Assert.Equal("التاريخ,الحزمة,رقم اللوحة,اسم اللوحة,رمز اللوحة,المراجعة,الغرض,الملف\r\n2026-01-05,البلدية,2101,مسقط,X,P02,S3,a/b.pdf\r\n", one);
        var two = RegisterRules.Append(one.TrimEnd(), [Entry()], ';')!;
        Assert.StartsWith(one, two);
        Assert.Equal(3, two.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.EndsWith("2026-01-05;البلدية;2101;مسقط;X;P02;S3;a/b.pdf\r\n", RegisterRules.Append(one.Replace(',', ';'), [Entry()], ','));
        Assert.Null(RegisterRules.Append("ملف آخر\r\n", [Entry()], ','));
    }

    [Theory]
    [InlineData("=1+1", ",'=1+1,")]
    [InlineData(" @SUM(A1)", ",' @SUM(A1),")]
    [InlineData("\tx", ",\"'\tx\",")]
    [InlineData("-2 قبو", ",'-2 قبو,")]
    [InlineData("أ, \"ب\"", ",\"أ, \"\"ب\"\"\",")]
    [InlineData("=A1;B1", ",\"'=A1;B1\",")]
    public void Register_never_carries_a_formula(string name, string cell) => Assert.Contains(cell, RegisterRules.Append(null, [Entry(name)], ','));
}

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class SortingAndBridgeTests
{
    private static Advice Judge(string name, SpareKind kind = SpareKind.Family, bool coded = false, bool symbol = false) => SortRules.Suggest([new Spare("k", name, kind) { IsCoded = coded, IsSymbol = symbol }]).Single();

    [Theory]
    [InlineData("Solid Wall - Lifter", SpareKind.Family, true)]
    [InlineData("M_Desk", SpareKind.Family, false)]
    [InlineData("خزان مياه", SpareKind.Family, false)]
    [InlineData("قديم - Site Plan", SpareKind.ViewTemplate, true)]
    [InlineData("Site Plan", SpareKind.ViewTemplate, false)]
    [InlineData("A1 metric", SpareKind.Frame, true)]
    [InlineData("شيت العميل", SpareKind.Frame, false)]
    [InlineData("Default New Material(2)", SpareKind.Material, true)]
    [InlineData("Oak", SpareKind.Material, false)]
    [InlineData("RRRRRRRR", SpareKind.Style, true)]
    [InlineData("Arial 3mm", SpareKind.Style, false)]
    public void Suggests_with_a_reason(string name, SpareKind kind, bool delete)
    {
        var advice = Judge(name, kind);
        Assert.Equal(delete, advice.Delete);
        Assert.NotEqual("", advice.Reason);
    }

    [Fact]
    public void The_library_and_the_symbols_revit_needs_are_never_suggested()
    {
        Assert.False(Judge("Single-Glass 1", coded: true).Delete);
        Assert.False(Judge("rrrrrr", coded: true).Delete);
        Assert.False(Judge("Section Head - Filled", symbol: true).Delete);
    }

    [Fact]
    public void Messages_survive_the_pipe_and_strange_ones_are_refused()
    {
        const string text = "ارفع الدور\tالأول\n20 سم \"الآن\"";
        Assert.Equal((BridgeAsk.Do, text), Bridge.Read(Bridge.Write(BridgeAsk.Do, text)));
        foreach (var bad in new[] { null, "", "Do", "4\tQQ==", "Delete\tQQ==", "Do\t***", "Do\tQQ==\tQQ==" }) Assert.Null(Bridge.Read(bad));
    }

    [Fact]
    public void Json_is_read_back_by_a_real_reader()
    {
        const string hard = "سطر\n\"اقتباس\" \\ \t \u2028 😀 \u0001";
        using var read = JsonDocument.Parse(Json.Write(new Dictionary<string, object?> { ["a"] = hard, ["b"] = new object?[] { 1, 2.5, true, null, double.NaN }, ["c"] = Enumerable.Empty<string>() }));
        Assert.Equal(hard, read.RootElement.GetProperty("a").GetString());
        Assert.Equal(2.5, read.RootElement.GetProperty("b")[1].GetDouble());
        Assert.Equal(JsonValueKind.Null, read.RootElement.GetProperty("b")[4].ValueKind);
        Assert.Equal(0, read.RootElement.GetProperty("c").GetArrayLength());
    }

    [Fact]
    public void Every_answer_is_valid_json()
    {
        var state = new ProjectState { FileName = "ق.rte", IsFromTemplate = true, Levels = [new("a", "الأرضي", 0)], Sheets = [new("s", "01", "الموقع", "1 البيانات", "", "")], Packages = [new("العميل", ["s"])] };
        foreach (var answer in new[] { Bridge.Describe(state, Audit.Run(state, new AuditFacts())), Bridge.Describe(SoulRules.Run(new SoulFacts())), Bridge.Describe(SortRules.Suggest([new Spare("k", "x", SpareKind.Family)])), Bridge.Describe(CommandLine.Read("افتح 01", state)) })
            JsonDocument.Parse(Json.Write(answer)).Dispose();
    }
}

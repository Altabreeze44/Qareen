using System.Collections.Generic;
using System.Linq;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class AssistantTests
{
    private static readonly ProjectState State = new()
    {
        FileName = "فيلا سالم.rvt", ProjectName = "فيلا سالم", OfficeName = "مكتب النخلة", IsFromTemplate = true,
        Fields = [new("a", "عميل_اسم العميل", "سالم الحربي")],
        Levels = [new("l0", "الدور الأرضي", 0), new("l1", "الدور الأول", 4), new("l2", "السطح", 8)],
        Sheets = [new("s1", "04", "مسقط الدور الأرضي", "2 المساقط", "قيد العمل", "")],
    };
    private static readonly IReadOnlyList<Advice> Spares = SortRules.Suggest([new Spare("k1", "Solid Wall", SpareKind.Family), new Spare("k2", "Lifter", SpareKind.Family)]);
    private static readonly IReadOnlyDictionary<string, string> Numbers = Assistant.Number(Spares);

    [Fact]
    public void Nothing_private_leaves_the_computer()
    {
        var findings = Audit.Run(State, new AuditFacts { PrivateData = ["اسم العميل: سالم الحربي"] });
        var settings = SoulRules.Run(new SoulFacts { EmptyInfo = ["العميل"] });
        var brief = Assistant.Brief(State, settings, findings, Spares);
        foreach (var secret in new[] { "سالم", "النخلة" }) Assert.DoesNotContain(secret, brief);
        Assert.DoesNotContain("سالم", Json.Write(Bridge.Describe(State, findings)));
        Assert.Contains("ح1", brief);
        Assert.Contains("الدور الأول", brief);
    }

    [Fact]
    public void A_name_hidden_in_a_sheet_a_path_or_a_message_is_covered()
    {
        var veil = new Veil(State);
        Assert.Equal("[خاص] - قبل القرين.rvt", veil.Hide("C:\\Users\\someone\\عملي\\فيلا سالم - قبل القرين.rvt"));
        Assert.Equal("موقع [خاص]", veil.Hide("موقع سالم الحربي"));
        Assert.Equal("a.jpg", veil.Hide("\\\\server\\share\\a.jpg"));
        Assert.Equal("الدور الأول", veil.Hide("الدور الأول"));
        Assert.Equal("{\"a\":[\"[خاص]\",1]}", Json.Write(veil.Hide(new Dictionary<string, object?> { ["a"] = new object[] { "مكتب النخلة", 1 } })));
    }

    [Fact]
    public void A_marked_block_becomes_steps_the_user_can_agree_to()
    {
        var reply = Assistant.Read("رأيي أن ترفع الدور.\n```qareen\n1. ارفع الدور الأول 20 سم\n- 04 مكتملة\nاحذف ح١ ح2\nاهدم المبنى كله\n```\nوبالتوفيق", State, Numbers);
        Assert.Equal([CommandKind.RaiseLevel, CommandKind.SetStatus], reply.Steps.Select(s => s.Kind));
        Assert.Equal(4.2, reply.Steps[0].Metres!.Value, 6);
        Assert.Equal(["k1", "k2"], reply.Delete.OrderBy(k => k));
        Assert.Equal(["اهدم المبنى كله"], reply.Unclear);
    }

    [Fact]
    public void Unknown_numbers_delete_nothing()
    {
        var reply = Assistant.Read("```qareen\nاحذف ح99\nاحذف كل شيء\n```", State, Numbers);
        Assert.Empty(reply.Delete);
        Assert.Empty(reply.Steps);
        Assert.Equal(2, reply.Unclear.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("شكرًا، ملفك جيد ولا يحتاج شيئًا.")]
    [InlineData("```qareen")]
    public void Talk_is_not_a_command(string? text) => Assert.True(Assistant.Read(text, State, Numbers).IsEmpty);

    [Fact]
    public void The_same_step_twice_is_one_step() => Assert.Single(Assistant.Read("```qareen\n04 مكتملة\n04 مكتملة\n```", State, Numbers).Steps);
}

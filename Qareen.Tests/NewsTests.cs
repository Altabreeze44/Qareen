using System;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

public class NewsTests
{
    private static readonly DateTime Noon = new(2027, 1, 5, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("1.0.10", "1.0.9", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "1.0.1", false)]
    [InlineData("", "1.0.0", false)]
    [InlineData("1.0.1", "", false)]
    [InlineData("2.0.0-beta", "1.0.0", false)]
    public void Only_a_higher_number_is_news(string found, string mine, bool expected) => Assert.Equal(expected, NewsRules.IsNewer(found, mine));

    [Fact]
    public void Highest_is_taken_whatever_the_order_and_notes_cannot_pose_as_a_version()
    {
        Assert.Equal("1.0.10", NewsRules.Highest("""[{"tag_name":"v1.0.9","body":"x"},{"tag_name": "v1.0.10","body":"say \"tag_name\":\"v9.9.9\""},{"tag_name":"trial"}]"""));
        Assert.Equal("", NewsRules.Highest("<html>blocked</html>"));
        Assert.Equal("", NewsRules.Highest(""));
    }

    [Fact]
    public void It_looks_once_a_day_and_a_clock_set_back_does_not_stop_it()
    {
        Assert.True(NewsRules.IsDue(null, Noon));
        Assert.False(NewsRules.IsDue(Noon.AddHours(-23), Noon));
        Assert.True(NewsRules.IsDue(Noon.AddHours(-24), Noon));
        Assert.True(NewsRules.IsDue(Noon.AddYears(1), Noon));
    }

    [Fact]
    public void Nothing_is_offered_without_consent_or_after_it_was_put_off()
    {
        Assert.Equal("", NewsRules.Offer(new NewsNote { Latest = "1.0.2" }, "1.0.1"));
        Assert.Equal("", NewsRules.Offer(new NewsNote { Wanted = false, Latest = "1.0.2" }, "1.0.1"));
        Assert.Equal("1.0.2", NewsRules.Offer(new NewsNote { Wanted = true, Latest = "1.0.2" }, "1.0.1"));
        Assert.Equal("", NewsRules.Offer(new NewsNote { Wanted = true, Latest = "1.0.2", Skipped = "1.0.2" }, "1.0.1"));
        Assert.Equal("1.0.3", NewsRules.Offer(new NewsNote { Wanted = true, Latest = "1.0.3", Skipped = "1.0.2" }, "1.0.1"));
        Assert.Equal("", NewsRules.Offer(new NewsNote { Wanted = true, Latest = "1.0.2" }, "1.0.2"));
    }

    [Fact]
    public void The_note_survives_the_file_and_damage_never_turns_it_on()
    {
        var back = NewsRules.Read(NewsRules.Write(new NewsNote { Wanted = true, Checked = Noon, Latest = "1.0.2", Skipped = "1.0.1" }).Replace("\n", "\r\n"));
        Assert.True(back.Wanted); Assert.Equal(Noon, back.Checked); Assert.Equal("1.0.2", back.Latest); Assert.Equal("1.0.1", back.Skipped);
        Assert.False(NewsRules.Read(NewsRules.Write(new NewsNote { Wanted = false })).Wanted);
        var bad = NewsRules.Read("\0\0wanted\nchecked=soon\nlatest=http://x");
        Assert.Null(bad.Wanted); Assert.Null(bad.Checked); Assert.Equal("", bad.Latest);
    }
}

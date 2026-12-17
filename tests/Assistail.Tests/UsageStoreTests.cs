using System.Text.Json;
using Assistail.Usage;
using Xunit;

namespace Assistail.Tests;

public class UsageStoreTests
{
    private static readonly DateTime Now = DateTime.Now;
    private static long Unix(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

    /// <summary>What one session's status line would have saved.</summary>
    private static void Session(string id, double five, DateTime fiveResets, double seven, DateTime sevenResets, DateTime written, double ctx = 10)
    {
        string json = """
            {"session_id":"@0@","cwd":"C:\\p\\@1@","model":{"display_name":"Opus"},
             "context_window":{"context_window_size":200000,"used_percentage":@2@,"total_input_tokens":20000},
             "rate_limits":{"five_hour":{"used_percentage":@3@,"resets_at":@4@},
                            "seven_day":{"used_percentage":@5@,"resets_at":@6@}}}
            """.Replace("@0@", (id).ToString()).Replace("@1@", (id).ToString()).Replace("@2@", (ctx).ToString()).Replace("@3@", (five).ToString()).Replace("@4@", (Unix(fiveResets)).ToString()).Replace("@5@", (seven).ToString()).Replace("@6@", (Unix(sevenResets)).ToString());
        StatusLineBridge.Save(json, written.ToUniversalTime());
    }

    [Theory]
    [InlineData(0, BowlStep.Plenty)]
    [InlineData(49.9, BowlStep.Plenty)]
    [InlineData(50, BowlStep.Half)]
    [InlineData(69.9, BowlStep.Half)]
    [InlineData(70, BowlStep.Low)]
    [InlineData(89.9, BowlStep.Low)]
    [InlineData(90, BowlStep.Almost)]
    [InlineData(99.9, BowlStep.Almost)]
    [InlineData(100, BowlStep.Empty)]
    public void Steps_follow_the_agreed_thresholds(double pct, BowlStep step) => Assert.Equal(step, UsageSnapshot.StepOf(pct));

    [Fact]
    public void No_files_means_no_data()
    {
        TestEnv.CleanUsageFolder();
        var s = UsageStore.Read(Now);
        Assert.False(s.HasData);
        Assert.Equal(BowlStep.NoData, s.Step);
    }

    [Fact]
    public void Merges_sessions_by_taking_the_latest_window_and_the_highest_percent()
    {
        TestEnv.CleanUsageFolder();
        var resets = Now.AddHours(2);
        // An idle session still reports its old, lower number for the same window; a busy one has the real one.
        Session("idle", 20, resets, 5, Now.AddDays(3), Now.AddMinutes(-50));
        Session("busy", 61, resets.AddSeconds(30), 7, Now.AddDays(3), Now.AddMinutes(-1));
        // A session from the previous window (already reset) must not count.
        Session("old", 97, Now.AddHours(-1), 4, Now.AddDays(3), Now.AddHours(-4));

        var s = UsageStore.Read(Now);
        Assert.Equal(61, s.FivePct);
        Assert.Equal(7, s.SevenDay!.Pct);
        Assert.Equal(BowlStep.Half, s.Step);
        Assert.False(s.Stale);
        Assert.False(s.FiveHour!.FromChat);
        Assert.Equal("busy", s.Current!.Id);                          // the most recently updated session
    }

    [Fact]
    public void A_window_that_has_reset_with_no_news_is_a_fresh_window()
    {
        TestEnv.CleanUsageFolder();
        Session("a", 88, Now.AddMinutes(-10), 30, Now.AddDays(2), Now.AddHours(-3));
        var s = UsageStore.Read(Now);
        Assert.Null(s.FiveHour);
        Assert.True(s.FreshWindow);
        Assert.True(s.HasData);
        Assert.Equal(BowlStep.Plenty, s.Step);
    }

    [Fact]
    public void Old_numbers_are_stale()
    {
        TestEnv.CleanUsageFolder();
        Session("a", 40, Now.AddHours(3), 10, Now.AddDays(2), Now.AddMinutes(-90));
        Assert.True(UsageStore.Read(Now).Stale);
    }

    [Fact]
    public void Numbers_from_the_buddy_chat_count_and_are_marked()
    {
        TestEnv.CleanUsageFolder();
        // claude -p reports utilization as a 0–1 fraction.
        using var doc = JsonDocument.Parse("""
            {"unifiedWindows":{"five_hour":{"utilization":0.42,"resetsAt":@0@},
                               "seven_day":{"utilization":0.08,"resetsAt":@1@}}}
            """.Replace("@0@", (Unix(Now.AddHours(1))).ToString()).Replace("@1@", (Unix(Now.AddDays(5))).ToString()));
        UsageStore.SaveFromChat(doc.RootElement);
        var s = UsageStore.Read(DateTime.Now);
        Assert.Equal(42, s.FivePct);
        Assert.True(s.FiveHour!.FromChat);
        Assert.Empty(s.Sessions);                                      // the chat isn't a Claude Code session
    }

    [Fact]
    public void Ignores_its_own_cache_and_broken_files()
    {
        // Regression (2.6.0): the session cache in the same folder is a JSON array and crashed the reader.
        string folder = TestEnv.CleanUsageFolder();
        File.WriteAllText(Path.Combine(folder, "transcripts.json"), "[{\"File\":\"x\"}]");
        File.WriteAllText(Path.Combine(folder, "tips.json"), "{\"Made\":\"2026-01-01\",\"Tips\":[]}");
        File.WriteAllText(Path.Combine(folder, "sl-broken.json"), "{ half");
        File.WriteAllText(Path.Combine(folder, "sl-array.json"), "[1,2]");
        Session("ok", 12, Now.AddHours(1), 3, Now.AddDays(1), Now);
        var s = UsageStore.Read(Now);
        Assert.Equal(12, s.FivePct);
        Assert.Single(s.Sessions);
    }

    [Fact]
    public void Sessions_older_than_two_days_are_not_listed()
    {
        TestEnv.CleanUsageFolder();
        Session("recent", 10, Now.AddHours(1), 3, Now.AddDays(1), Now.AddHours(-5));
        Session("ancient", 10, Now.AddHours(-70), 3, Now.AddDays(1), Now.AddDays(-3));
        Assert.Equal(new[] { "recent" }, UsageStore.Read(Now).Sessions.Select(x => x.Id));
    }
}

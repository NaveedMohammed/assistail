using System.Text.Json.Nodes;
using Assistail.Usage;
using Xunit;

namespace Assistail.Tests;

public class AdviceTests
{
    private static LiveSession S(double pct, double size = 1_000_000) =>
        new("id", "C:\\code\\shop", "Opus", null, pct, size, pct / 100 * size, DateTime.Now);

    [Theory]
    [InlineData(10, 0)]
    [InlineData(59, 0)]
    [InlineData(60, 1)]
    [InlineData(84, 1)]
    [InlineData(85, 2)]
    [InlineData(100, 2)]
    public void New_session_verdict_levels(double pct, int level) => Assert.Equal(level, Advice.NewSession(S(pct)).Level);

    [Fact]
    public void The_verdict_uses_the_sessions_own_window_size()
    {
        var v = Advice.NewSession(S(65));
        Assert.Contains("The shop session", v.Why);
        Assert.Contains("650k of 1.0M", v.Why);
    }

    [Theory]
    [InlineData(950, "950")]
    [InlineData(1500, "2k")]
    [InlineData(148_000, "148k")]
    [InlineData(1_000_000, "1.0M")]
    [InlineData(402_000_000, "402M")]
    public void Token_counts(double n, string text) => Assert.Equal(text, Ui.Tokens(n));

    [Theory]
    [InlineData(0, 30, "30 min")]
    [InlineData(2, 9, "2h 09m")]
    [InlineData(107, 0, "4d 11h")]
    public void Time_spans(int hours, int minutes, string text) => Assert.Equal(text, Ui.Span(new TimeSpan(hours, minutes, 0)));
}

public class HookTests
{
    [Fact]
    public void Hooks_install_and_restore_the_file_exactly()
    {
        using var cfg = new ClaudeConfig();
        string original = "{\n  \"model\": \"sonnet\",\n  \"hooks\": {\n    \"Stop\": [ { \"hooks\": [ { \"type\": \"command\", \"command\": \"echo mine\" } ] } ]\n  }\n}\n";
        File.WriteAllText(cfg.Settings, original);

        Assert.Null(ClaudeHooks.Install());
        Assert.NotEqual(ClaudeHooks.HookState.NotInstalled, ClaudeHooks.State());
        string text = File.ReadAllText(cfg.Settings);
        Assert.Contains("--notify stop", text);
        Assert.Contains("echo mine", text);                             // the user's own hook stays
        Assert.Equal("sonnet", (string?)JsonNode.Parse(text)!["model"]);

        Assert.Null(ClaudeHooks.Remove());
        Assert.Equal(original, File.ReadAllText(cfg.Settings));
        Assert.Equal(ClaudeHooks.HookState.NotInstalled, ClaudeHooks.State());
    }
}

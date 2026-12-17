using Assistail.Usage;
using Xunit;

namespace Assistail.Tests;

public class TranscriptReaderTests
{
    private static string Reply(string id, string ts, int input, int output, int cacheWrite, int cacheRead, string tool = "Read", string model = "claude-opus-5-5") =>
        """{"type":"assistant","sessionId":"sess-1","cwd":"C:\\code\\shop","timestamp":"@0@","message":{"id":"@1@","model":"@2@","content":[{"type":"tool_use","name":"@3@","input":{}}],"usage":{"input_tokens":@4@,"output_tokens":@5@,"cache_creation_input_tokens":@6@,"cache_read_input_tokens":@7@}}}""".Replace("@0@", (ts).ToString()).Replace("@1@", (id).ToString()).Replace("@2@", (model).ToString()).Replace("@3@", (tool).ToString()).Replace("@4@", (input).ToString()).Replace("@5@", (output).ToString()).Replace("@6@", (cacheWrite).ToString()).Replace("@7@", (cacheRead).ToString());

    private static string Today(int hour) => DateTime.Today.AddHours(hour).ToUniversalTime().ToString("o");

    private static (ClaudeConfig cfg, string file) NewTranscript(params string[] lines)
    {
        var cfg = new ClaudeConfig();
        string dir = Path.Combine(cfg.Dir, "projects", "C--code-shop");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "sess-1.jsonl");
        File.WriteAllText(file, string.Join("\n", lines) + "\n");
        return (cfg, file);
    }

    private static SessionStats Only(string file) =>
        Assert.Single(TranscriptReader.Scan(), s => s.File.Equals(file, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Adds_up_a_session()
    {
        var (cfg, file) = NewTranscript(
            """{"type":"user","sessionId":"sess-1","cwd":"C:\\code\\shop","timestamp":"2026-12-01T10:00:00Z","message":{"role":"user","content":"Fix the   checkout\nbutton"}}""",
            Reply("m1", Today(9), 10, 100, 1000, 5000),
            Reply("m1", Today(9), 10, 100, 1000, 5000, tool: "Grep"),   // the same reply written twice (one line per block)
            Reply("m2", Today(10), 20, 200, 0, 9000, tool: "mcp__github__search"),
            """{"type":"ai-title","sessionId":"sess-1","aiTitle":"Fix checkout button"}""",
            """{"type":"system","subtype":"compact_boundary","sessionId":"sess-1"}""");
        using (cfg)
        {
            var s = Only(file);
            Assert.Equal("sess-1", s.SessionId);
            Assert.Equal("C:\\code\\shop", s.Cwd);
            Assert.Equal("Fix checkout button", s.Title);
            Assert.Equal("Fix the checkout button", s.FirstPrompt);    // whitespace collapsed
            Assert.Equal(2, s.Replies);                                  // m1 counted once
            Assert.Equal(30, s.Input);
            Assert.Equal(300, s.Output);
            Assert.Equal(1000, s.CacheWrite);
            Assert.Equal(14000, s.CacheRead);
            Assert.Equal(9020, s.LastContext);                           // input + cache write + cache read of the last reply
            Assert.Equal(6010, s.Context[0]);
            Assert.Equal(1, s.Compactions);
            Assert.Contains("mcp", s.Features);
            Assert.Equal(15330, s.PerDay[DateTime.Today.ToString("yyyy-MM-dd")]);
            Assert.Equal(14000, s.PerDayCache[DateTime.Today.ToString("yyyy-MM-dd")]);
        }
    }

    [Fact]
    public void Reads_only_whole_lines_and_continues_where_it_left_off()
    {
        var (cfg, file) = NewTranscript(Reply("m1", Today(9), 1, 1, 1, 1));
        using (cfg)
        {
            Assert.Equal(1, Only(file).Replies);
            File.AppendAllText(file, Reply("m2", Today(10), 1, 1, 1, 1));   // still being written: no newline yet
            Assert.Equal(1, Only(file).Replies);
            File.AppendAllText(file, "\n" + Reply("m3", Today(11), 1, 1, 1, 1) + "\n");
            Assert.Equal(3, Only(file).Replies);
        }
    }

    [Fact]
    public void Notes_slash_commands_and_modes_for_the_tips()
    {
        var (cfg, file) = NewTranscript(
            """{"type":"user","sessionId":"sess-1","permissionMode":"plan","message":{"role":"user","content":"<command-name>/compact</command-name>"}}""",
            Reply("m1", Today(9), 1, 1, 1, 1, tool: "Agent"));
        using (cfg)
        {
            var s = Only(file);
            Assert.Contains("/compact", s.Features);
            Assert.Contains("mode:plan", s.Features);
            Assert.Contains("subagent", s.Features);
            Assert.Equal("", s.FirstPrompt);                              // a slash command isn't the first prompt
        }
    }

    [Theory]
    [InlineData("claude-opus-5-5", "Opus 5.5")]
    [InlineData("claude-haiku-5-5", "Haiku 5.5")]
    [InlineData("claude-sonnet-4-20250514", "Sonnet 4")]
    [InlineData("something-else", "something-else")]
    public void Pretty_model_names(string model, string pretty) => Assert.Equal(pretty, UsageTotals.Pretty(model));
}

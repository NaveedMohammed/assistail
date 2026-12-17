using Xunit;

namespace Assistail.Tests;

public class StreamParserTests
{
    private readonly List<string> _text = new(), _tools = new();
    private StreamParser New() => new(t => _text.Add(t), t => _tools.Add(t));

    private static string Delta(string text) =>
        "{\"type\":\"stream_event\",\"event\":{\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":" + Json(text) + "}}}";

    private static string Json(string s) => System.Text.Json.JsonSerializer.Serialize(s);

    [Fact]
    public void Streams_text_and_keeps_the_session_id()
    {
        var p = New();
        p.Feed("{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"abc-123\"}");
        p.Feed(Delta("Hello"));
        p.Feed(Delta(" there"));
        p.Feed("{\"type\":\"result\",\"is_error\":false,\"result\":\"Hello there\",\"session_id\":\"abc-123\"}");
        Assert.Equal(new[] { "Hello", " there" }, _text);   // the result isn't repeated once text streamed
        Assert.True(p.GotText);
        Assert.Null(p.Error);
        Assert.Equal("abc-123", p.SessionId);
    }

    [Fact]
    public void A_later_message_starts_a_new_paragraph()
    {
        var p = New();
        p.Feed(Delta("Let me look."));
        p.Feed("{\"type\":\"stream_event\",\"event\":{\"type\":\"message_start\"}}");
        p.Feed(Delta("  Found it."));
        Assert.Equal("Let me look.\n\nFound it.", string.Concat(_text));
    }

    [Fact]
    public void Tool_calls_become_short_status_lines()
    {
        var p = New();
        p.Feed("{\"type\":\"assistant\",\"message\":{\"content\":[" +
               "{\"type\":\"tool_use\",\"name\":\"Read\",\"input\":{\"file_path\":\"C:\\\\code\\\\App.xaml.cs\"}}," +
               "{\"type\":\"tool_use\",\"name\":\"Grep\",\"input\":{\"pattern\":\"Login\"}}," +
               "{\"type\":\"tool_use\",\"name\":\"Glob\",\"input\":{\"pattern\":\"**/*.cs\"}}," +
               "{\"type\":\"tool_use\",\"name\":\"WebSearch\",\"input\":{}}]}}");
        Assert.Equal(new[] { "Reading App.xaml.cs…", "Searching for “Login”…", "Looking for **/*.cs…", "Looking around…" }, _tools);
        Assert.Empty(_text);
    }

    [Fact]
    public void Falls_back_to_whole_messages_when_nothing_streamed()
    {
        var p = New();
        p.Feed("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"Whole answer\"}]}}");
        p.Feed("{\"type\":\"result\",\"is_error\":false,\"result\":\"Whole answer\"}");
        Assert.Equal(new[] { "Whole answer" }, _text);
    }

    [Fact]
    public void Uses_the_result_when_there_was_no_other_text()
    {
        var p = New();
        p.Feed("{\"type\":\"result\",\"is_error\":false,\"result\":\"Only here\"}");
        Assert.Equal(new[] { "Only here" }, _text);
    }

    [Fact]
    public void Reports_errors()
    {
        var p = New();
        p.Feed("{\"type\":\"result\",\"is_error\":true,\"result\":\"Usage limit reached\"}");
        Assert.Equal("Usage limit reached", p.Error);
        Assert.Empty(_text);

        var q = New();
        q.Feed("{\"type\":\"result\",\"is_error\":true}");
        Assert.Equal("Claude returned an error.", q.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{broken")]
    [InlineData("{\"type\":\"stream_event\"}")]          // missing "event": logged and skipped
    [InlineData("{\"type\":\"something_new\"}")]
    public void Ignores_odd_lines(string line)
    {
        var p = New();
        p.Feed(line);
        Assert.False(p.GotText);
        Assert.Null(p.Error);
        Assert.Empty(_text);
    }
}

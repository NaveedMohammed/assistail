using System.Text.Json.Nodes;
using Assistail.Usage;
using Xunit;

namespace Assistail.Tests;

public class StatusLineTests
{
    private const string Input = """
        {"session_id":"s-1","cwd":"C:\\work","workspace":{"project_dir":"C:\\work\\app"},"model":{"display_name":"Opus"},
         "session_name":"fix login","transcript_path":"C:\\secret\\t.jsonl",
         "context_window":{"context_window_size":1000000,"used_percentage":41.5,"total_input_tokens":415000},
         "rate_limits":{"five_hour":{"used_percentage":38,"resets_at":1999999999},"seven_day":{"used_percentage":9,"resets_at":1999999000}}}
        """;

    [Fact]
    public void Save_keeps_only_what_the_bowl_needs()
    {
        string folder = TestEnv.CleanUsageFolder();
        StatusLineBridge.Save(Input, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc));
        var o = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "sl-s-1.json")))!;
        Assert.Equal("C:\\work\\app", (string?)o["cwd"]);          // the project folder wins over the cwd
        Assert.Equal("Opus", (string?)o["model"]);
        Assert.Equal(41.5, (double?)o["context"]!["used_pct"]);
        Assert.Equal(1000000, (double?)o["context"]!["size"]);
        Assert.Equal(38, (double?)o["five_hour"]!["pct"]);
        Assert.Equal(1999999999L, (long?)o["five_hour"]!["resets_at"]);
        Assert.DoesNotContain("transcript", o.ToJsonString());      // nothing else from the input is stored
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"rate_limits\":{}}")]       // no session id
    public void Save_ignores_unusable_input(string input)
    {
        string folder = TestEnv.CleanUsageFolder();
        try { StatusLineBridge.Save(input); } catch (System.Text.Json.JsonException) { }   // Run() catches this
        Assert.Empty(Directory.GetFiles(folder, "sl-*.json"));
    }

    [Fact]
    public void Install_then_remove_without_a_settings_file()
    {
        using var cfg = new ClaudeConfig();
        Assert.Equal(StatusLineBridge.LineState.NotInstalled, StatusLineBridge.State());
        Assert.Null(StatusLineBridge.Install());
        Assert.Equal(StatusLineBridge.LineState.Installed, StatusLineBridge.State());
        var line = JsonNode.Parse(File.ReadAllText(cfg.Settings))!["statusLine"]!;
        Assert.Equal("command", (string?)line["type"]);
        Assert.EndsWith("--statusline", (string?)line["command"]);

        Assert.Null(StatusLineBridge.Remove());
        Assert.False(File.Exists(cfg.Settings));                   // it didn't exist before
        Assert.Equal(StatusLineBridge.LineState.NotInstalled, StatusLineBridge.State());
    }

    [Fact]
    public void Keeps_the_users_own_status_line_and_restores_the_file_exactly()
    {
        using var cfg = new ClaudeConfig();
        string original = "{\n  \"model\": \"opus\",\n  \"statusLine\": {\n    \"type\": \"command\",\n    \"command\": \"echo mine\",\n    \"padding\": 2\n  }\n}\n";
        File.WriteAllText(cfg.Settings, original);
        Assert.Equal("echo mine", StatusLineBridge.ExistingCommand());

        Assert.Null(StatusLineBridge.Install());
        var o = JsonNode.Parse(File.ReadAllText(cfg.Settings))!;
        Assert.Equal("opus", (string?)o["model"]);
        Assert.Equal(2, (int?)o["statusLine"]!["padding"]);          // their options stay
        Assert.Contains("--statusline", (string?)o["statusLine"]!["command"]);

        Assert.Null(StatusLineBridge.Remove());
        Assert.Equal(original, File.ReadAllText(cfg.Settings));       // byte for byte
    }

    [Fact]
    public void Remove_after_other_changes_only_puts_the_status_line_back()
    {
        using var cfg = new ClaudeConfig();
        File.WriteAllText(cfg.Settings, "{\"statusLine\":{\"type\":\"command\",\"command\":\"echo mine\"}}");
        Assert.Null(StatusLineBridge.Install());

        // The user changes something else meanwhile: that change must survive.
        var o = JsonNode.Parse(File.ReadAllText(cfg.Settings))!.AsObject();
        o["theme"] = "dark";
        File.WriteAllText(cfg.Settings, o.ToJsonString());

        Assert.Null(StatusLineBridge.Remove());
        var after = JsonNode.Parse(File.ReadAllText(cfg.Settings))!;
        Assert.Equal("dark", (string?)after["theme"]);
        Assert.Equal("echo mine", (string?)after["statusLine"]!["command"]);
    }
}

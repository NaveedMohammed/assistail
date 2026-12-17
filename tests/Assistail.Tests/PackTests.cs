using Assistail.Extras;
using Xunit;

namespace Assistail.Tests;

public class PackTests
{
    private static Pack Load(string json)
    {
        // Packs live in a folder named after their id.
        string root = Path.Combine(Path.GetTempPath(), "assistail-pack-" + Guid.NewGuid().ToString("N")[..8]);
        string dir = Path.Combine(root, "test-pack");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "extra.json"), json);
            return Pack.Load(dir);
        }
        finally { Directory.Delete(root, true); }
    }

    private const string Head = "\"format\":1,\"id\":\"test-pack\",\"name\":\"Test\",\"version\":\"1.0.0\",\"author\":\"A\",\"description\":\"D\"";

    [Fact]
    public void A_feature_pack_needs_no_reminders()
    {
        var p = Load("{" + Head + ",\"feature\":\"usage\",\"settings\":{\"alerts\":{\"type\":\"bool\",\"label\":\"Alerts\",\"default\":true}}}");
        Assert.Null(p.Error);
        Assert.Equal("usage", p.Feature);
        Assert.Equal("true", p.Setting("alerts")!.Default);
    }

    [Fact]
    public void An_unknown_feature_needs_a_newer_app()
    {
        var p = Load("{" + Head + ",\"feature\":\"teleport\"}");
        Assert.NotNull(p.Error);
        Assert.True(p.NeedsNewer);
    }

    [Fact]
    public void A_pack_with_nothing_to_do_is_refused()
    {
        var p = Load("{" + Head + "}");
        Assert.Contains("no reminders, routine or feature", p.Error);
        Assert.False(p.NeedsNewer);
    }

    [Fact]
    public void Unknown_fields_and_newer_apps_are_flagged()
    {
        Assert.True(Load("{" + Head + ",\"feature\":\"usage\",\"sparkles\":true}").NeedsNewer);
        Assert.True(Load("{" + Head + ",\"feature\":\"usage\",\"minApp\":\"99.0.0\"}").NeedsNewer);
    }

    [Fact]
    public void Long_descriptions_are_refused()
    {
        var p = Load("{" + Head.Replace("\"D\"", "\"" + new string('x', 301) + "\"") + ",\"feature\":\"usage\"}");
        Assert.Contains("300", p.Error);
    }

    [Fact]
    public void The_official_usage_pack_is_valid_if_present()
    {
        // When the extras repo sits next to this one (as on the maintainer's PC), check the real pack too.
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "assistail-extras", "packs", "usage"));
        if (!File.Exists(Path.Combine(dir, "extra.json"))) return;
        var p = Pack.Load(dir);
        Assert.Null(p.Error);
        Assert.Equal("🥣", p.Icon);                                     // the 2.6.0 encoding slip stays fixed
    }
}

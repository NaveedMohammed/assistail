using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Assistail.Tests;

public class ShowcaseTests
{
    [Fact]
    public void Tour_steps_exist_in_the_catalog()
    {
        foreach (var id in ShowcaseCatalog.Tour)
        {
            if (id.StartsWith("trick:") || id == "buddy:*") continue;   // filled in from the buddy at run time
            Assert.NotNull(ShowcaseCatalog.Find(id));
        }
    }

    [Fact]
    public void Items_have_unique_ids_and_known_groups()
    {
        var ids = ShowcaseCatalog.Items.Select(i => i.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ShowcaseCatalog.Items, i => Assert.Contains(i.Group, ShowcaseCatalog.Groups));
        Assert.All(ShowcaseCatalog.Items, i => Assert.InRange(i.Seconds, 3, 15));
    }

    [Fact]
    public void Captions_use_only_known_placeholders()
    {
        var known = new[] { "name", "chat", "trick", "clip", "snip", "showcase" };
        var captions = ShowcaseCatalog.Items.Select(i => i.Caption).Concat(ShowcaseCatalog.TrickCaptions.Values);
        foreach (var c in captions)
            foreach (Match m in Regex.Matches(c, @"\{(\w+)\}"))
                Assert.Contains(m.Groups[1].Value, known);
    }

    [Fact]
    public void Tour_is_about_two_minutes()
    {
        double secs = ShowcaseCatalog.Tour.Sum(id => ShowcaseCatalog.Find(id)?.Seconds ?? 7);
        Assert.InRange(secs, 90, 180);
    }

    [Fact]
    public void Showcase_hotkey_defaults_parse_and_do_not_clash()
    {
        var others = Settings.ChatHotkeyDefaults.Concat(Settings.TrickHotkeyDefaults)
            .Concat(Settings.ClipboardHotkeyDefaults).Concat(Settings.SnipHotkeyDefaults)
            .Select(t => { Assert.True(Hotkey.TryParse(t, out var h)); return h.Text; }).ToList();
        foreach (var t in Settings.ShowcaseHotkeyDefaults)
        {
            Assert.True(Hotkey.TryParse(t, out var hk));
            Assert.DoesNotContain(hk.Text, others);
        }
    }
}

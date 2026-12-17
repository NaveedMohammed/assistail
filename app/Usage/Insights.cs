using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Assistail.Usage
{
    public sealed record Insight(string Title, string Why, string? How = null, string? Id = null);

    /// <summary>B6: totals over the last 30 days, from the transcripts.</summary>
    public sealed class UsageTotals
    {
        public long Tokens, CacheRead;
        public int Sessions;
        public Dictionary<DateTime, long> PerDay = new();
        public string TopModel = "";
        public HashSet<string> Features = new();

        public static UsageTotals From(List<SessionStats> all)
        {
            var t = new UsageTotals();
            var since = DateTime.Today.AddDays(-29);
            var models = new Dictionary<string, long>();
            foreach (var s in all)
            {
                foreach (var (day, n) in s.PerDay)
                    if (DateTime.TryParse(day, out var d) && d >= since)
                    {
                        t.PerDay[d] = t.PerDay.GetValueOrDefault(d) + n;
                        t.Tokens += n;
                        t.CacheRead += s.PerDayCache.GetValueOrDefault(day);
                    }
                if (!s.Subagent && s.Replies > 0 && s.Last >= since && !TranscriptReader.IsAssistailChat(s)) t.Sessions++;
                if (s.Model.Length > 0) models[s.Model] = models.GetValueOrDefault(s.Model) + s.Total;
                t.Features.UnionWith(s.Features);
            }
            t.TopModel = models.OrderByDescending(m => m.Value).Select(m => Pretty(m.Key)).FirstOrDefault() ?? "";
            return t;
        }

        /// <summary>"claude-opus-5-5" → "Opus 5.5".</summary>
        public static string Pretty(string model)
        {
            var m = Regex.Match(model, @"claude-([a-z]+)-(\d+)(?:-(\d+))?");
            if (!m.Success) return model;
            string name = char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..];
            return m.Groups[3].Success && m.Groups[3].Value.Length <= 2 ? $"{name} {m.Groups[2].Value}.{m.Groups[3].Value}" : $"{name} {m.Groups[2].Value}";
        }
    }

    /// <summary>B6: personal suggestions (rules over the user's own numbers) and tips for features not tried yet.</summary>
    public static class Insights
    {
        public static List<Insight> Suggestions(List<SessionStats> all)
        {
            var list = new List<Insight>();
            var main = all.Where(s => !s.Subagent && s.Replies > 0).ToList();
            int big = main.Count(s => s.MaxContext > 150_000);
            if (big > 0)
                list.Add(new Insight("Start new sessions earlier.",
                    $"{big} of your sessions grew past 150k tokens of context. Every reply re-sends all of it, which uses your limit fastest."));
            int compacted = main.Count(s => s.Compactions > 0);
            if (compacted > 0)
                list.Add(new Insight("Compact on your own terms.",
                    $"{compacted} session{(compacted == 1 ? "" : "s")} auto-compacted. /compact with a short focus (\"/compact keep the API decisions\") keeps what matters."));
            int shortOpus = main.Count(s => s.Replies < 5 && s.Model.Contains("opus", StringComparison.OrdinalIgnoreCase));
            if (shortOpus >= 3)
                list.Add(new Insight("Use a lighter model for quick questions.",
                    $"{shortOpus} short sessions (under 5 replies) ran on Opus. /model sonnet or haiku answers small questions using less of your limit."));
            long total = main.Sum(s => s.Input + s.CacheWrite + s.CacheRead);
            long read = main.Sum(s => s.CacheRead);
            if (total > 2_000_000 && read < total * 0.7)
                list.Add(new Insight("Keep sessions warm.",
                    $"Only {100.0 * read / total:0}% of your context came from the cache. Long pauses let the cache expire, so the next reply re-reads everything at full cost."));
            var byDay = new Dictionary<DayOfWeek, long>();
            foreach (var s in all) foreach (var (day, n) in s.PerDay) if (DateTime.TryParse(day, out var d)) byDay[d.DayOfWeek] = byDay.GetValueOrDefault(d.DayOfWeek) + n;
            if (byDay.Count >= 3)
            {
                var top = byDay.OrderByDescending(x => x.Value).First();
                list.Add(new Insight($"{top.Key}s are your busiest day.", "Plan the big refactors early in the day so the 5-hour limit doesn't stop you in the afternoon."));
            }
            if (list.Count == 0) list.Add(new Insight("Nothing to improve right now.", "Your sessions stay small and use the cache well. 👍"));
            return list.Take(3).ToList();
        }

        /// <summary>Built-in tips: a feature, how to try it, and how to tell from the transcripts that it's been used.</summary>
        private static readonly (string Id, string Title, string How)[] Builtin =
        {
            ("mode:plan", "Plan mode", "Press Shift+Tab until it says \"plan mode\": Claude plans first and changes nothing until you agree. Good before big changes."),
            ("/compact", "/compact with a focus", "Type /compact followed by what to keep (\"/compact keep the test results\") to shrink a long session yourself."),
            ("/clear", "/clear between tasks", "Starts a clean context in the same terminal, so the next task doesn't carry the old one's tokens."),
            ("/context", "/context", "Shows what fills your context right now (files, tools, messages), so you know what to trim."),
            ("subagent", "Subagents", "Ask \"use a subagent to find where X is handled\": the search runs in its own context and only the answer comes back."),
            ("/model", "/model", "Switch model mid-session: /model haiku for quick questions, back to a bigger one for hard work."),
            ("/resume", "/resume", "Pick an earlier session from a list and carry on where you left off (also: claude --resume)."),
            ("/usage", "/usage", "Shows your plan's limits right inside Claude Code."),
            ("/init", "/init and CLAUDE.md", "Writes a CLAUDE.md that tells Claude about your project, so you repeat yourself less."),
            ("mcp", "MCP servers", "Connect tools like GitHub or a database so Claude can use them directly (claude mcp add …)."),
            ("skill", "Skills", "Reusable instructions Claude loads when a task needs them, e.g. your team's review checklist."),
        };

        public static List<Insight> BuiltinTips(HashSet<string> used, HashSet<string> hidden) =>
            Builtin.Where(b => !used.Contains(b.Id) && !hidden.Contains(b.Id))
                   .Select(b => new Insight(b.Title, "You haven't used this in the last 30 days.", b.How, b.Id)).ToList();

        // ------------------------------------------------------------------ tips from the changelog (weekly, optional)

        private static string TipsPath => Path.Combine(StatusLineBridge.Folder, "tips.json");
        private const string ChangelogUrl = "https://raw.githubusercontent.com/anthropics/claude-code/main/CHANGELOG.md";

        private sealed class TipsCache { public DateTime Made { get; set; } public List<Insight> Tips { get; set; } = new(); }

        public static List<Insight> CachedChangelogTips()
        {
            try { return JsonSerializer.Deserialize<TipsCache>(File.ReadAllText(TipsPath))?.Tips ?? new(); }
            catch { return new(); }
        }

        public static bool ChangelogTipsDue()
        {
            try { return !File.Exists(TipsPath) || DateTime.Now - (JsonSerializer.Deserialize<TipsCache>(File.ReadAllText(TipsPath))?.Made ?? default) > TimeSpan.FromDays(7); }
            catch { return true; }
        }

        /// <summary>
        /// Downloads Claude Code's public changelog (nothing about the user is sent) and asks Claude, through the user's own
        /// Claude Code, to pick 2–3 new features this user hasn't used. Uses a little of their quota, at most once a week.
        /// </summary>
        public static async Task<List<Insight>?> RefreshChangelogTipsAsync(HashSet<string> used, string model, CancellationToken ct)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Assistail/" + UpdateService.Current.ToString(3));
                string log = await http.GetStringAsync(ChangelogUrl, ct);
                if (log.Length > 14000) log = log[..14000];
                string prompt =
                    "Here is the start of Claude Code's changelog (newest first):\n\n" + log + "\n\n" +
                    "The user already uses these features: " + (used.Count == 0 ? "(none recorded)" : string.Join(", ", used.OrderBy(x => x))) + ".\n" +
                    "Pick 3 recent features from the changelog that this user probably hasn't tried and that help everyday coding. " +
                    "Reply with ONLY a JSON array, no prose: [{\"title\": \"short name\", \"how\": \"one or two sentences: what it does and how to try it\"}]";
                var sb = new StringBuilder();
                var cli = new ClaudeCli();
                string? error = await cli.SendAsync(prompt, model, null, t => sb.Append(t), null, ct);
                if (error != null) { App.Log("Usage tips: " + error); return null; }
                string text = sb.ToString();
                int a = text.IndexOf('['), b = text.LastIndexOf(']');
                if (a < 0 || b <= a) return null;
                using var doc = JsonDocument.Parse(text[a..(b + 1)]);
                var tips = new List<Insight>();
                foreach (var e in doc.RootElement.EnumerateArray())
                {
                    string title = e.TryGetProperty("title", out var tt) ? tt.GetString() ?? "" : "";
                    string how = e.TryGetProperty("how", out var hh) ? hh.GetString() ?? "" : "";
                    if (title.Length == 0 || how.Length == 0) continue;
                    tips.Add(new Insight("New: " + Trim(title, 60), "From the Claude Code changelog.", Trim(how, 300), "cl:" + title.ToLowerInvariant()));
                }
                if (tips.Count == 0) return null;
                Directory.CreateDirectory(StatusLineBridge.Folder);
                File.WriteAllText(TipsPath, JsonSerializer.Serialize(new TipsCache { Made = DateTime.Now, Tips = tips.Take(3).ToList() }));
                App.Log($"Usage tips: {tips.Count} picked from the changelog.");
                return tips.Take(3).ToList();
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception ex) { App.Log("Usage tips failed: " + ex.Message); return null; }
        }

        private static string Trim(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
    }
}

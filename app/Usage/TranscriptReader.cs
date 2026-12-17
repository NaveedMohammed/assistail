using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Assistail.Usage
{
    /// <summary>What one transcript file (a session, or one of its subagents) adds up to.</summary>
    public sealed class SessionStats
    {
        public string File { get; set; } = "";
        public long Read { get; set; }
        public string SessionId { get; set; } = "";
        public bool Subagent { get; set; }
        public string Cwd { get; set; } = "";
        public string Title { get; set; } = "";
        public string FirstPrompt { get; set; } = "";
        public DateTime First { get; set; }
        public DateTime Last { get; set; }
        public string Model { get; set; } = "";
        public long Input { get; set; }
        public long Output { get; set; }
        public long CacheWrite { get; set; }
        public long CacheRead { get; set; }
        public int Replies { get; set; }
        public long LastContext { get; set; }
        public long MaxContext { get; set; }
        public int Compactions { get; set; }
        public Dictionary<string, int> Tools { get; set; } = new();
        public Dictionary<string, long> PerDay { get; set; } = new();
        /// <summary>The part of <see cref="PerDay"/> read from the prompt cache.</summary>
        public Dictionary<string, long> PerDayCache { get; set; } = new();
        public int Ver { get; set; }
        /// <summary>Context size per reply (thinned to at most ~120 points).</summary>
        public List<long> Context { get; set; } = new();
        public int ContextStride { get; set; } = 1;
        public int ContextSkip { get; set; }
        /// <summary>Things this session used, for the tips ("/compact", "plan-mode", "subagent", "mcp", "skill", "hooks", …).</summary>
        public HashSet<string> Features { get; set; } = new();
        public List<string> RecentIds { get; set; } = new();
        public HashSet<string> Models { get; set; } = new();

        public long Total => Input + Output + CacheWrite + CacheRead;
    }

    /// <summary>
    /// B6: reads Claude Code's transcripts (<c>~/.claude/projects/**/*.jsonl</c>) incrementally: each file is read once,
    /// then only the lines added since. Results are cached in <c>usage\transcripts.json</c>. Runs only while the Usage
    /// window is open (never in the background), so it costs nothing otherwise. Only token counts, models, tool names,
    /// titles and the first prompt (shortened) are kept; never file contents or replies.
    /// </summary>
    public static class TranscriptReader
    {
        public static string ProjectsDir
        {
            get
            {
                string? dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
                return Path.Combine(dir, "projects");
            }
        }

        private static string CachePath => Path.Combine(StatusLineBridge.Folder, "transcripts.json");
        private static readonly object Gate = new();
        private static Dictionary<string, SessionStats>? _cache;

        /// <summary>Reads what's new and returns every session file touched in the last 30 days. Call off the UI thread.</summary>
        public static List<SessionStats> Scan()
        {
            lock (Gate)
            {
                _cache ??= LoadCache();
                var cutoff = DateTime.Now.AddDays(-30);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (Directory.Exists(ProjectsDir))
                {
                    foreach (var file in Directory.EnumerateFiles(ProjectsDir, "*.jsonl", SearchOption.AllDirectories))
                    {
                        try
                        {
                            var info = new FileInfo(file);
                            if (info.LastWriteTime < cutoff) continue;
                            seen.Add(file);
                            if (!_cache.TryGetValue(file, out var st) || info.Length < st.Read)
                                _cache[file] = st = new SessionStats { Ver = CacheVersion, File = file, Subagent = file.Contains(Path.DirectorySeparatorChar + "subagents" + Path.DirectorySeparatorChar) };
                            if (info.Length > st.Read) ReadNew(st);
                        }
                        catch (Exception ex) { App.Log($"Usage: couldn't read a transcript: {ex.Message}"); }
                    }
                }
                foreach (var k in _cache.Keys.Where(k => !seen.Contains(k)).ToList()) _cache.Remove(k);
                SaveCache(_cache);
                return _cache.Values.Where(s => s.Replies > 0 || s.FirstPrompt.Length > 0).ToList();
            }
        }

        private static void ReadNew(SessionStats st)
        {
            using var fs = new FileStream(st.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            fs.Seek(st.Read, SeekOrigin.Begin);
            using var reader = new StreamReader(fs, new UTF8Encoding(false), false, 1 << 16);
            long pos = st.Read;
            string? line;
            var recent = new HashSet<string>(st.RecentIds);
            while ((line = reader.ReadLine()) != null)
            {
                // Only whole lines: a line still being written is read next time.
                long next = pos + Encoding.UTF8.GetByteCount(line) + 1;
                if (next > fs.Length) break;
                if (reader.EndOfStream && !EndsWithNewline(fs)) break;
                pos = next;
                if (line.Length == 0 || line[0] != '{') continue;
                if (line.Contains("\"type\":\"api-request") || line.Contains("\"type\":\"data-flow") || line.Contains("\"type\":\"file-history")) continue;
                try { Apply(st, line, recent); } catch { /* one odd line never stops the scan */ }
            }
            // CRLF files would count one byte short per line; re-sync to what was really consumed.
            st.Read = Math.Min(pos, fs.Length);
            st.RecentIds = recent.TakeLast(60).ToList();
        }

        private static bool EndsWithNewline(FileStream fs)
        {
            if (fs.Length == 0) return false;
            long keep = fs.Position;
            fs.Seek(-1, SeekOrigin.End);
            int b = fs.ReadByte();
            fs.Position = keep;
            return b == '\n';
        }

        private static void Apply(SessionStats st, string line, HashSet<string> recent)
        {
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            string type = Str(o, "type");
            if (st.SessionId.Length == 0) st.SessionId = Str(o, "sessionId");
            if (st.Cwd.Length == 0) st.Cwd = Str(o, "cwd");
            if (o.TryGetProperty("isSidechain", out var sc) && sc.ValueKind == JsonValueKind.True) st.Subagent = true;
            if (Str(o, "permissionMode") is { Length: > 0 } mode && mode != "default") st.Features.Add("mode:" + mode);
            DateTime ts = DateTime.TryParse(Str(o, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime() : default;
            if (ts != default) { if (st.First == default || ts < st.First) st.First = ts; if (ts > st.Last) st.Last = ts; }

            switch (type)
            {
                case "ai-title":
                    if (Str(o, "aiTitle") is { Length: > 0 } title) st.Title = Shorten(title, 80);
                    break;
                case "system":
                    string sub = Str(o, "subtype");
                    if (sub == "compact_boundary") st.Compactions++;
                    if (sub == "stop_hook_summary" && o.TryGetProperty("hookCount", out var hc) && hc.ValueKind == JsonValueKind.Number && hc.GetInt32() > 0) st.Features.Add("hooks");
                    break;
                case "user":
                    if (!o.TryGetProperty("message", out var um) || !um.TryGetProperty("content", out var content)) break;
                    if (o.TryGetProperty("isCompactSummary", out var cs) && cs.ValueKind == JsonValueKind.True) { st.Compactions++; break; }
                    string text = content.ValueKind == JsonValueKind.String ? content.GetString() ?? ""
                        : content.ValueKind == JsonValueKind.Array ? string.Join(" ", content.EnumerateArray().Where(b => Str(b, "type") == "text").Select(b => Str(b, "text"))) : "";
                    int ci = text.IndexOf("<command-name>", StringComparison.Ordinal);
                    if (ci >= 0)
                    {
                        int ce = text.IndexOf("</command-name>", ci, StringComparison.Ordinal);
                        if (ce > ci) st.Features.Add(text[(ci + 14)..ce].Trim());
                        break;
                    }
                    if (st.FirstPrompt.Length == 0 && text.Length > 0 && !(o.TryGetProperty("isMeta", out var im) && im.ValueKind == JsonValueKind.True)
                        && !text.StartsWith("<", StringComparison.Ordinal))
                        st.FirstPrompt = Shorten(text, 80);
                    break;
                case "assistant":
                    if (!o.TryGetProperty("message", out var m)) break;
                    if (m.TryGetProperty("content", out var blocks) && blocks.ValueKind == JsonValueKind.Array)
                        foreach (var b in blocks.EnumerateArray())
                        {
                            if (Str(b, "type") != "tool_use") continue;
                            string name = Str(b, "name");
                            if (name.StartsWith("mcp__", StringComparison.Ordinal)) { st.Features.Add("mcp"); name = "MCP"; }
                            if (name is "Task" or "Agent") st.Features.Add("subagent");
                            if (name == "Skill") st.Features.Add("skill");
                            if (name.Length > 0) st.Tools[name] = st.Tools.GetValueOrDefault(name) + 1;
                        }
                    // One reply can be written as several lines (one per block) with the same id and usage: count it once.
                    string id = Str(m, "id");
                    if (id.Length > 0 && !recent.Add(id)) break;
                    if (!m.TryGetProperty("usage", out var u) || u.ValueKind != JsonValueKind.Object) break;
                    long inp = Long(u, "input_tokens"), outp = Long(u, "output_tokens"), cw = Long(u, "cache_creation_input_tokens"), cr = Long(u, "cache_read_input_tokens");
                    if (inp + outp + cw + cr == 0) break;
                    string model = Str(m, "model");
                    if (model.Length > 0 && !model.StartsWith("<", StringComparison.Ordinal)) { st.Model = model; st.Models.Add(model); }
                    st.Input += inp; st.Output += outp; st.CacheWrite += cw; st.CacheRead += cr;
                    st.Replies++;
                    long ctx = inp + cw + cr;
                    st.LastContext = ctx;
                    if (ctx > st.MaxContext) st.MaxContext = ctx;
                    if (ts != default)
                    {
                        string day = ts.ToString("yyyy-MM-dd");
                        st.PerDay[day] = st.PerDay.GetValueOrDefault(day) + inp + outp + cw + cr;
                        st.PerDayCache[day] = st.PerDayCache.GetValueOrDefault(day) + cr;
                    }
                    AddContextPoint(st, ctx);
                    break;
            }
        }

        private static void AddContextPoint(SessionStats st, long ctx)
        {
            if (++st.ContextSkip < st.ContextStride) return;
            st.ContextSkip = 0;
            st.Context.Add(ctx);
            if (st.Context.Count > 120)
            {
                st.Context = st.Context.Where((_, i) => i % 2 == 0).ToList();
                st.ContextStride *= 2;
            }
        }

        /// <summary>A chat with the buddy (its own folder): listed apart from Claude Code sessions.</summary>
        public static bool IsAssistailChat(SessionStats s) =>
            s.Cwd.StartsWith(App.DataDir, StringComparison.OrdinalIgnoreCase) || s.Cwd.EndsWith(Path.Combine("Assistail", "chat"), StringComparison.OrdinalIgnoreCase);

        private static string Str(JsonElement e, string key) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        private static long Long(JsonElement e, string key) =>
            e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : 0;

        private static string Shorten(string s, int max)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
        }

        /// <summary>Bump when SessionStats gains something: older cache entries are read again from the start.</summary>
        private const int CacheVersion = 2;

        private static Dictionary<string, SessionStats> LoadCache()
        {
            try
            {
                if (File.Exists(CachePath))
                {
                    var list = JsonSerializer.Deserialize<List<SessionStats>>(File.ReadAllText(CachePath));
                    if (list != null) return list.Where(s => s.File.Length > 0 && s.Ver == CacheVersion).ToDictionary(s => s.File, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex) { App.Log("Usage: transcript cache unreadable, rebuilding: " + ex.Message); }
            return new Dictionary<string, SessionStats>(StringComparer.OrdinalIgnoreCase);
        }

        private static void SaveCache(Dictionary<string, SessionStats> cache)
        {
            try
            {
                Directory.CreateDirectory(StatusLineBridge.Folder);
                File.WriteAllText(CachePath + ".tmp", JsonSerializer.Serialize(cache.Values.ToList()));
                File.Move(CachePath + ".tmp", CachePath, overwrite: true);
            }
            catch (Exception ex) { App.Log("Usage: couldn't save the transcript cache: " + ex.Message); }
        }
    }
}

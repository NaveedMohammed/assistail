using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Threading;

namespace Assistail.Usage
{
    /// <summary>One usage limit window (the 5-hour or the 7-day limit).</summary>
    /// <param name="FromChat">The newest number came from a chat with the buddy, not from Claude Code's status line.</param>
    public sealed record LimitWindow(double Pct, DateTime ResetsAt, DateTime UpdatedAt, bool FromChat = false);

    /// <summary>What the status line last said about one Claude Code session.</summary>
    public sealed record LiveSession(string Id, string? Folder, string? Model, string? Name, double? ContextPct,
                                     double? ContextSize, double? ContextTokens, DateTime UpdatedAt);

    /// <summary>The bowl's steps (B6).</summary>
    public enum BowlStep { NoData, Plenty, Half, Low, Almost, Empty }

    public sealed class UsageSnapshot
    {
        public LimitWindow? FiveHour, SevenDay;
        /// <summary>The 5-hour window reset since the last numbers came in: a fresh, empty window.</summary>
        public bool FreshWindow;
        public DateTime? LastReset;
        public List<LiveSession> Sessions = new();

        public bool HasData => FiveHour != null || FreshWindow;
        public double FivePct => FiveHour?.Pct ?? 0;
        /// <summary>The numbers are more than an hour old (no Claude Code session has reported since).</summary>
        public bool Stale => FiveHour != null && DateTime.Now - FiveHour.UpdatedAt > TimeSpan.FromHours(1);

        public BowlStep Step => !HasData ? BowlStep.NoData : StepOf(FivePct);

        public static BowlStep StepOf(double pct) =>
            pct >= 100 ? BowlStep.Empty : pct >= 90 ? BowlStep.Almost : pct >= 70 ? BowlStep.Low : pct >= 50 ? BowlStep.Half : BowlStep.Plenty;

        /// <summary>The session the user is most likely working in (the one that reported last).</summary>
        public LiveSession? Current => Sessions.OrderByDescending(s => s.UpdatedAt).FirstOrDefault();
    }

    /// <summary>
    /// B6: reads the status-line files (<see cref="StatusLineBridge"/>) and the chat's own rate-limit events, and merges
    /// them into one <see cref="UsageSnapshot"/>. Every open Claude Code session writes its own last-known numbers, and
    /// idle sessions keep reporting old ones, so for each window: keep the latest reset time still in the future, then
    /// the highest % for it (usage only grows within a window). Watches the folder while on; no polling.
    /// </summary>
    public sealed class UsageStore : IDisposable
    {
        private FileSystemWatcher? _watcher;
        private readonly DispatcherTimer _debounce, _wake;
        private LimitWindow? _lastFive;
        private bool _testRefilled;

        public UsageSnapshot Current { get; private set; } = new();
        /// <summary>New numbers (or a reset, or the data went stale).</summary>
        public event Action? Changed;
        /// <summary>The 5-hour window just reset: the bowl refills.</summary>
        public event Action? Refilled;

        /// <summary>Testing aid: ASSISTAIL_USAGE=&lt;pct&gt;[,stale|none|refill].</summary>
        private static readonly string? TestValue = Environment.GetEnvironmentVariable("ASSISTAIL_USAGE");

        public UsageStore()
        {
            _debounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _debounce.Tick += (_, _) => { _debounce.Stop(); Refresh(); };
            _wake = new DispatcherTimer();
            _wake.Tick += (_, _) => { _wake.Stop(); Refresh(); };
        }

        public void Start()
        {
            Directory.CreateDirectory(StatusLineBridge.Folder);
            Cleanup();
            if (_watcher == null)
            {
                _watcher = new FileSystemWatcher(StatusLineBridge.Folder, "*.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
                    IncludeSubdirectories = false,
                };
                FileSystemEventHandler h = (_, e) => { if (IsLimitFile(e.Name)) Poke(); };
                _watcher.Changed += h; _watcher.Created += h;
                _watcher.Renamed += (_, e) => { if (IsLimitFile(e.Name)) Poke(); };
                _watcher.EnableRaisingEvents = true;
            }
            Refresh();
        }

        public void Stop()
        {
            if (_watcher != null) { _watcher.EnableRaisingEvents = false; _watcher.Dispose(); _watcher = null; }
            _debounce.Stop();
            _wake.Stop();
        }

        /// <summary>From the watcher's thread: refresh on the UI thread after things settle.</summary>
        private void Poke() => _debounce.Dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });

        public void Refresh()
        {
            var snap = TestValue != null ? TestSnapshot(TestValue) : Read(DateTime.Now);
            // A reset: the window we knew has ended, and either nothing came in since (fresh window) or a later one started.
            bool refill = _lastFive != null && _lastFive.ResetsAt <= DateTime.Now &&
                          (snap.FreshWindow || snap.FiveHour != null && snap.FiveHour.ResetsAt > _lastFive.ResetsAt.AddMinutes(1));
            if (TestValue?.Contains("refill") == true && !_testRefilled) refill = _testRefilled = true;
            _lastFive = snap.FiveHour ?? (refill ? null : _lastFive);
            Current = snap;
            ScheduleWake(snap);
            if (refill) { App.Log("Usage: the 5-hour window reset (bowl refilled)."); Refilled?.Invoke(); }
            Changed?.Invoke();
        }

        /// <summary>Wake up at the next reset (bowl refills) or when the numbers turn stale.</summary>
        private void ScheduleWake(UsageSnapshot s)
        {
            _wake.Stop();
            if (TestValue != null) return;
            var times = new List<DateTime>();
            if (s.FiveHour is { } f) { times.Add(f.ResetsAt.AddSeconds(2)); times.Add(f.UpdatedAt.AddHours(1).AddSeconds(5)); }
            if (s.SevenDay is { } w) times.Add(w.ResetsAt.AddSeconds(2));
            var next = times.Where(t => t > DateTime.Now).DefaultIfEmpty(DateTime.MaxValue).Min();
            if (next == DateTime.MaxValue) return;
            var wait = next - DateTime.Now;
            _wake.Interval = wait < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : wait > TimeSpan.FromHours(6) ? TimeSpan.FromHours(6) : wait;
            _wake.Start();
        }

        // ------------------------------------------------------------------ reading and merging

        public static UsageSnapshot Read(DateTime now)
        {
            var snap = new UsageSnapshot();
            var five = new List<(double Pct, DateTime Resets, DateTime Written, bool Chat)>();
            var seven = new List<(double Pct, DateTime Resets, DateTime Written, bool Chat)>();
            DateTime? expiredFive = null;
            if (!Directory.Exists(StatusLineBridge.Folder)) return snap;
            foreach (var file in Directory.GetFiles(StatusLineBridge.Folder, "*.json"))
            {
                if (!IsLimitFile(Path.GetFileName(file))) continue;    // the folder also holds the session cache and tips
                JsonObject o;
                try { if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject jo) o = jo; else continue; } catch { continue; }   // being written: the watcher fires again
                try
                {
                DateTime written = DateTime.TryParse(o["written"]?.GetValue<string>(), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var w) ? w.ToLocalTime() : File.GetLastWriteTime(file);
                foreach (var (key, list) in new[] { ("five_hour", five), ("seven_day", seven) })
                {
                    if (o[key] is not JsonObject win) continue;
                    double pct = win["pct"]?.GetValue<double>() ?? 0;
                    var resets = DateTimeOffset.FromUnixTimeSeconds(win["resets_at"]?.GetValue<long>() ?? 0).LocalDateTime;
                    if (resets > now) list.Add((Math.Clamp(pct, 0, 100), resets, written, Path.GetFileName(file).Equals("chat.json", StringComparison.OrdinalIgnoreCase)));
                    else if (key == "five_hour" && (expiredFive == null || resets > expiredFive)) expiredFive = resets;
                }
                string id = o["session_id"]?.GetValue<string>() ?? "";
                if (id.Length > 0 && id != "assistail-chat" && now - written < TimeSpan.FromDays(2))
                {
                    var c = o["context"];
                    snap.Sessions.Add(new LiveSession(id, o["cwd"]?.GetValue<string>(), o["model"]?.GetValue<string>(), o["name"]?.GetValue<string>(),
                        c?["used_pct"]?.GetValue<double?>(), c?["size"]?.GetValue<double?>(), c?["tokens"]?.GetValue<double?>(), written));
                }
                }
                catch (Exception ex) { App.Log($"Usage: skipped {Path.GetFileName(file)}: {ex.Message}"); }
            }
            snap.FiveHour = Merge(five);
            snap.SevenDay = Merge(seven);
            if (snap.FiveHour == null && expiredFive != null) { snap.FreshWindow = true; snap.LastReset = expiredFive; }
            return snap;
        }

        /// <summary>Files with limit numbers: one per Claude Code session (status line) and the buddy's chat.</summary>
        private static bool IsLimitFile(string? name) =>
            name != null && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
            (name.StartsWith("sl-", StringComparison.OrdinalIgnoreCase) || name.Equals("chat.json", StringComparison.OrdinalIgnoreCase));

        /// <summary>The latest window still running; within it the highest %, and when that was last reported.</summary>
        private static LimitWindow? Merge(List<(double Pct, DateTime Resets, DateTime Written, bool Chat)> list)
        {
            if (list.Count == 0) return null;
            var latest = list.Max(x => x.Resets);
            var same = list.Where(x => (latest - x.Resets).TotalSeconds < 120).ToList();   // same window (reset times can differ by seconds)
            double pct = same.Max(x => x.Pct);
            var newest = same.Where(x => x.Pct >= pct - 0.01).MaxBy(x => x.Written);
            return new LimitWindow(pct, latest, newest.Written, newest.Chat);
        }

        /// <summary>Old session files (a week without news) are deleted.</summary>
        private static void Cleanup()
        {
            try
            {
                foreach (var f in Directory.GetFiles(StatusLineBridge.Folder, "sl-*.json"))
                    if (DateTime.Now - File.GetLastWriteTime(f) > TimeSpan.FromDays(8)) File.Delete(f);
                foreach (var f in Directory.GetFiles(StatusLineBridge.Folder, "*.tmp"))
                    if (DateTime.Now - File.GetLastWriteTime(f) > TimeSpan.FromHours(1)) File.Delete(f);
            }
            catch { }
        }

        /// <summary>B6 backup source: the chat's own <c>rate_limit_event</c> (utilization is a 0–1 fraction).</summary>
        public static void SaveFromChat(System.Text.Json.JsonElement info)
        {
            try
            {
                if (!info.TryGetProperty("unifiedWindows", out var wins) || wins.ValueKind != System.Text.Json.JsonValueKind.Object) return;
                var o = new JsonObject { ["v"] = 1, ["session_id"] = "assistail-chat", ["written"] = DateTime.UtcNow.ToString("o") };
                foreach (var key in new[] { "five_hour", "seven_day" })
                {
                    if (!wins.TryGetProperty(key, out var w) || !w.TryGetProperty("utilization", out var u) || !w.TryGetProperty("resetsAt", out var r)) continue;
                    o[key] = new JsonObject { ["pct"] = Math.Round(u.GetDouble() * 100, 1), ["resets_at"] = r.GetInt64() };
                }
                if (o.Count <= 3) return;
                Directory.CreateDirectory(StatusLineBridge.Folder);
                string file = Path.Combine(StatusLineBridge.Folder, "chat.json");
                File.WriteAllText(file + ".tmp", o.ToJsonString());
                File.Move(file + ".tmp", file, overwrite: true);
            }
            catch (Exception ex) { App.Log("Usage: couldn't save the chat's rate limits: " + ex.Message); }
        }

        private static UsageSnapshot TestSnapshot(string spec)
        {
            var parts = spec.Split(',');
            var s = new UsageSnapshot();
            if (parts.Contains("none")) return s;
            double pct = double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ? p : 38;
            var updated = parts.Contains("stale") ? DateTime.Now.AddHours(-2) : DateTime.Now.AddMinutes(-2);
            if (parts.Contains("refill")) { s.FreshWindow = true; s.LastReset = DateTime.Now.AddSeconds(-5); }
            else s.FiveHour = new LimitWindow(pct, DateTime.Now.AddMinutes(130), updated);
            s.SevenDay = new LimitWindow(21, DateTime.Now.AddDays(4), updated);
            s.Sessions.Add(new LiveSession("test", @"C:\Projects\demo", "Opus", "demo session", 74, 200000, 148000, updated));
            return s;
        }

        public void Dispose() => Stop();
    }
}

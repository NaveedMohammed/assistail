using System.Collections.Generic;
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Assistail.Usage
{
    /// <summary>
    /// B6: Claude Code's status line is how Assistail learns the real usage limits. Claude Code runs
    /// <c>Assistail.exe --statusline</c> after each reply and passes a JSON object on stdin with
    /// <c>rate_limits.five_hour/seven_day</c> (% used, reset time) and the session's context window. That short-lived
    /// process saves the numbers to <c>%LOCALAPPDATA%\Assistail\usage\sl-&lt;session&gt;.json</c> (one file per session,
    /// so sessions never write the same file) and exits. If the user had a status line of their own, it is kept: we run
    /// it with the same input and print its output, so the terminal shows exactly what it showed before. Without one we
    /// print nothing (the status line must never show Assistail text). No tokens are used.
    /// This class also adds and removes the status line in Claude Code's settings.json (backup + exact restore, like the
    /// A1 hooks).
    /// </summary>
    public static class StatusLineBridge
    {
        public static string Folder { get; } = Path.Combine(App.DataDir, "usage");

        private static string BackupPath => Path.Combine(App.DataDir, $"claude-settings.{ClaudeHooks.PathKey}.statusline.backup.json");
        private static string MarkerPath => Path.Combine(App.DataDir, $"claude-settings.{ClaudeHooks.PathKey}.statusline.json");

        public static string Command => $"{ClaudeHooks.ExeForShell} --statusline";

        private static bool IsOurs(JsonNode? statusLine) =>
            statusLine?["command"]?.GetValue<string>() is string cmd &&
            cmd.Contains("--statusline", StringComparison.OrdinalIgnoreCase) && cmd.Contains("assistail", StringComparison.OrdinalIgnoreCase);

        // ================================================================== the status line process

        /// <summary>Entry point for <c>--statusline</c>. Never throws, always returns 0.</summary>
        public static int Run()
        {
            string input = "";
            try
            {
                var read = Task.Run(() => { using var r = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8); return r.ReadToEnd(); });
                if (read.Wait(1500)) input = read.Result;
            }
            catch { }
            try { Save(input); } catch { /* never fail the status line */ }
            try { RunWrapped(input); } catch (Exception ex) { App.Log("Status line: your own status line failed: " + ex.Message); }
            return 0;
        }

        /// <summary>Keeps only what the usage pack needs (no prompts, no file contents).</summary>
        internal static void Save(string input, DateTime? now = null)
        {
            if (JsonNode.Parse(input) is not JsonObject root) return;
            string session = root["session_id"]?.GetValue<string>() ?? "";
            if (session.Length == 0) return;
            var o = new JsonObject
            {
                ["v"] = 1,
                ["session_id"] = session,
                ["written"] = (now ?? DateTime.UtcNow).ToString("o"),
                ["cwd"] = Str(root["workspace"]?["project_dir"]) ?? Str(root["cwd"]),
                ["model"] = Str(root["model"]?["display_name"]),
                ["name"] = Str(root["session_name"]),
            };
            if (root["context_window"] is JsonObject cw)
            {
                o["context"] = new JsonObject
                {
                    ["size"] = Num(cw["context_window_size"]),
                    ["used_pct"] = Num(cw["used_percentage"]),
                    ["tokens"] = Num(cw["total_input_tokens"]),
                };
            }
            foreach (var w in new[] { "five_hour", "seven_day" })
            {
                if (root["rate_limits"]?[w] is not JsonObject win) continue;
                double? pct = Num(win["used_percentage"]);
                double? resets = Num(win["resets_at"]);
                if (pct == null || resets == null) continue;
                o[w] = new JsonObject { ["pct"] = pct, ["resets_at"] = (long)resets.Value };
            }
            Directory.CreateDirectory(Folder);
            string file = Path.Combine(Folder, "sl-" + SafeName(session) + ".json");
            string tmp = file + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(tmp, o.ToJsonString());
            File.Move(tmp, file, overwrite: true);
        }

        private static string? Str(JsonNode? n) { try { return n?.GetValue<string>(); } catch { return null; } }
        private static double? Num(JsonNode? n) { try { return n?.GetValue<double>(); } catch { return null; } }

        internal static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s) if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            return sb.Length == 0 ? "unknown" : sb.ToString()[..Math.Min(80, sb.Length)];
        }

        /// <summary>The user's own status line (if there was one): run it with the same input and pass its output on.</summary>
        private static void RunWrapped(string input)
        {
            if (!File.Exists(MarkerPath)) return;
            string? cmd = JsonNode.Parse(File.ReadAllText(MarkerPath))?["wrapped"]?["command"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(cmd)) return;
            var psi = new ProcessStartInfo
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            };
            // Claude Code runs status lines through Git Bash on Windows when it has it; do the same.
            string? bash = FindBash();
            if (bash != null) { psi.FileName = bash; psi.ArgumentList.Add("-c"); psi.ArgumentList.Add(cmd); }
            else { psi.FileName = "cmd.exe"; psi.ArgumentList.Add("/c"); psi.ArgumentList.Add(cmd); }
            using var p = Process.Start(psi);
            if (p == null) return;
            p.StandardInput.Write(input);
            p.StandardInput.Close();
            var output = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(5000)) { try { p.Kill(true); } catch { } return; }
            using var stdout = Console.OpenStandardOutput();
            byte[] bytes = new UTF8Encoding(false).GetBytes(output.Result);
            stdout.Write(bytes, 0, bytes.Length);
        }

        private static string? FindBash()
        {
            string? env = Environment.GetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
            var roots = new List<string>();
            // Git for Windows wherever it is installed: git.exe on PATH is in <Git>\cmd or <Git>\mingw64\bin.
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    if (!File.Exists(Path.Combine(dir, "git.exe"))) continue;
                    var d = new DirectoryInfo(dir.TrimEnd('\\', '/'));
                    if (d.Name.Equals("cmd", StringComparison.OrdinalIgnoreCase) && d.Parent != null) roots.Add(d.Parent.FullName);
                    if (d.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) && d.Parent?.Parent != null) roots.Add(d.Parent.Parent.FullName);
                }
                catch { }
            }
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git"));
            foreach (var root in roots)
                foreach (var b in new[] { Path.Combine(root, "bin", "bash.exe"), Path.Combine(root, "usr", "bin", "bash.exe") })
                    if (File.Exists(b)) return b;
            return null;
        }

        // ================================================================== install / remove

        public enum LineState { NotInstalled, Installed, InstalledElsewhere }

        public static LineState State()
        {
            try
            {
                if (!File.Exists(ClaudeHooks.SettingsPath)) return LineState.NotInstalled;
                var line = ClaudeHooks.Parse(File.ReadAllText(ClaudeHooks.SettingsPath))?["statusLine"];
                if (!IsOurs(line)) return LineState.NotInstalled;
                return line?["command"]?.GetValue<string>() == Command ? LineState.Installed : LineState.InstalledElsewhere;
            }
            catch (Exception ex) { App.Log("Status line state check failed: " + ex.Message); return LineState.NotInstalled; }
        }

        /// <summary>The user's own status line command, if they have one (it will be kept and wrapped).</summary>
        public static string? ExistingCommand()
        {
            try
            {
                if (!File.Exists(ClaudeHooks.SettingsPath)) return null;
                var line = ClaudeHooks.Parse(File.ReadAllText(ClaudeHooks.SettingsPath))?["statusLine"];
                return line != null && !IsOurs(line) ? line["command"]?.GetValue<string>() : null;
            }
            catch { return null; }
        }

        /// <summary>Adds (or refreshes) the status line. Returns an error message, or null on success.</summary>
        public static string? Install()
        {
            try
            {
                string path = ClaudeHooks.SettingsPath;
                bool existed = File.Exists(path);
                byte[] original = existed ? File.ReadAllBytes(path) : Array.Empty<byte>();
                if (ClaudeHooks.Parse(Encoding.UTF8.GetString(original)) is not JsonObject root)
                    return "Claude Code's settings.json isn't a JSON object, so it was left alone.";

                var marker = File.Exists(MarkerPath) ? JsonNode.Parse(File.ReadAllText(MarkerPath)) as JsonObject : null;
                var current = root["statusLine"];
                JsonObject line;
                if (current is JsonObject cur && !IsOurs(cur))
                {
                    // The user's own status line: remember it (we run it for them) and keep its other options (padding…).
                    marker ??= new JsonObject { ["existed"] = existed };
                    marker["wrapped"] = cur.DeepClone();
                    line = (JsonObject)cur.DeepClone();
                }
                else line = current is JsonObject ours ? (JsonObject)ours.DeepClone() : new JsonObject();
                line["type"] = "command";
                line["command"] = Command;
                root["statusLine"] = line;

                // Keep the untouched original only on the first install, so "Remove" can put it back exactly.
                if (marker == null || !File.Exists(BackupPath))
                {
                    Directory.CreateDirectory(App.DataDir);
                    File.WriteAllBytes(BackupPath, original);
                    marker ??= new JsonObject { ["existed"] = existed };
                }
                byte[] updated = new UTF8Encoding(false).GetBytes(root.ToJsonString(ClaudeHooks.Indented) + "\n");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                ClaudeHooks.WriteSafely(path, updated);
                marker["path"] = path;
                marker["sha256"] = Convert.ToHexString(SHA256.HashData(updated));
                File.WriteAllText(MarkerPath, marker.ToJsonString());
                App.Log("Claude Code status line installed in " + path + (marker["wrapped"] != null ? " (the user's own one is kept)" : ""));
                return null;
            }
            catch (Exception ex) { App.Log("Status line install failed: " + ex); return ex.Message; }
        }

        /// <summary>
        /// Removes the status line. If settings.json hasn't changed since we wrote it, the original file is restored byte for
        /// byte; otherwise only the status line is put back as it was (the user's own, or none). Null on success.
        /// </summary>
        public static string? Remove()
        {
            try
            {
                string path = ClaudeHooks.SettingsPath;
                var marker = File.Exists(MarkerPath) ? JsonNode.Parse(File.ReadAllText(MarkerPath)) : null;
                if (marker != null && File.Exists(path) && File.Exists(BackupPath) &&
                    string.Equals(marker["path"]?.GetValue<string>(), path, StringComparison.OrdinalIgnoreCase) &&
                    marker["sha256"]?.GetValue<string>() == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))
                {
                    if (marker["existed"]?.GetValue<bool>() == false) File.Delete(path);
                    else ClaudeHooks.WriteSafely(path, File.ReadAllBytes(BackupPath));
                    App.Log("Claude Code status line removed (original settings restored).");
                }
                else if (File.Exists(path) && ClaudeHooks.Parse(File.ReadAllText(path)) is JsonObject root && IsOurs(root["statusLine"]))
                {
                    if (marker?["wrapped"] is JsonObject wrapped) root["statusLine"] = wrapped.DeepClone();
                    else root.Remove("statusLine");
                    ClaudeHooks.WriteSafely(path, new UTF8Encoding(false).GetBytes(root.ToJsonString(ClaudeHooks.Indented) + "\n"));
                    App.Log("Claude Code status line removed (settings had changed, so only the status line was put back).");
                }
                try { File.Delete(MarkerPath); File.Delete(BackupPath); } catch { }
                return null;
            }
            catch (Exception ex) { App.Log("Status line removal failed: " + ex); return ex.Message; }
        }
    }
}

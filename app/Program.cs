using System;

namespace Assistail
{
    /// <summary>
    /// Entry point. The command-line helper modes run without starting WPF, so they stay fast:
    ///   --notify stop|notification   called by Claude Code hooks (A1), forwards the event to the running app
    ///   --statusline                 called by Claude Code's status line (B6), saves the usage limits
    ///   --remove-hooks               used by the uninstaller to take the hooks (and the B6 status line) out of Claude Code's settings
    /// </summary>
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--notify") return ClaudeHooks.RunNotifier(args);
            if (args.Length > 0 && args[0] == "--statusline") return Usage.StatusLineBridge.Run();
            if (args.Length > 0 && args[0] == "--remove-hooks")
            {
                if (ClaudeHooks.State() != ClaudeHooks.HookState.NotInstalled) ClaudeHooks.Remove();
                if (Usage.StatusLineBridge.State() != Usage.StatusLineBridge.LineState.NotInstalled) Usage.StatusLineBridge.Remove();
                return 0;
            }
            // Testing aid: --test-statusline install|remove|state|save (with CLAUDE_CONFIG_DIR pointing at a scratch folder).
            if (args.Length > 1 && args[0] == "--test-statusline")
            {
                string? err = args[1] switch
                {
                    "install" => Usage.StatusLineBridge.Install(),
                    "remove" => Usage.StatusLineBridge.Remove(),
                    "save" => Usage.StatusLineBridge.Run() == 0 ? null : "failed",
                    _ => null,
                };
                App.Log($"TEST status line {args[1]}: error={err ?? "none"} state={Usage.StatusLineBridge.State()} file={ClaudeHooks.SettingsPath}");
                return 0;
            }
            // Testing aid: --test-hooks install|remove|state (use with CLAUDE_CONFIG_DIR pointing at a scratch folder).
            if (args.Length > 1 && args[0] == "--test-hooks")
            {
                string? err = args[1] switch { "install" => ClaudeHooks.Install(), "remove" => ClaudeHooks.Remove(), _ => null };
                App.Log($"TEST hooks {args[1]}: error={err ?? "none"} state={ClaudeHooks.State()} file={ClaudeHooks.SettingsPath}");
                return 0;
            }

            var app = new App();
            app.InitializeComponent();
            return app.Run();
        }
    }
}

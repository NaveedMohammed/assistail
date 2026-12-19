using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Assistail
{
    /// <summary>Actions the menu can trigger (wired up in App).</summary>
    public sealed class MenuActions
    {
        public Action ShowChat = () => { };
        public Action OpenClaudeCode = () => { };
        public Func<string?> LastFolder = () => null;
        public Func<bool> LionIsAway = () => false;
        public Action SendLionAway = () => { };
        public Action CallLionBack = () => { };
        public Action Rename = () => { };
        public Action<string> SetLionSize = _ => { };
        public Action<string> DoTrick = _ => { };
        /// <summary>B1: the current buddy's tricks (id, label), read each time the menu opens.</summary>
        public Func<System.Collections.Generic.IReadOnlyList<(string Id, string Label)>> Tricks = () => LionWindow.Tricks;
        /// <summary>B1: fills the Buddy submenu (Lion, installed buddies, get more) each time the menu opens.</summary>
        public Action<ToolStripMenuItem> FillBuddyMenu = _ => { };
        public Action NextTrick = () => { };
        public Action SaySomething = () => { };
        public Action OpenSettings = () => { };
        public Func<string> ChatHotkeyText = () => "";
        public Func<string> TrickHotkeyText = () => "";
        public Func<string> ClipboardHotkeyText = () => "";
        public Func<string> SnipHotkeyText = () => "";
        public Func<string> ShowcaseHotkeyText = () => "";
        /// <summary>C10: opens the showcase.</summary>
        public Action OpenShowcase = () => { };
        public Action AskClipboard = () => { };
        public Action AskSnip = () => { };
        public Action InstallHooks = () => { };
        public Action RemoveHooks = () => { };
        public Func<string?> PendingUpdate = () => null;
        public Action InstallUpdate = () => { };
        public Action CheckForUpdates = () => { };
        /// <summary>B5: fills the Extras submenu each time the menu opens.</summary>
        public Action<ToolStripMenuItem> FillExtrasMenu = _ => { };
        /// <summary>B6: the usage pack is on (shows "Claude usage…").</summary>
        public Func<bool> UsageOn = () => false;
        public Action OpenUsage = () => { };
        /// <summary>B7: the weather pack is on (shows the Weather submenu).</summary>
        public Func<bool> WeatherOn = () => false;
        public Func<string> WeatherText = () => "";
        public Func<bool> WeatherNeedsSetup = () => false;
        public Action WeatherSetup = () => { };
        public Action WeatherRefresh = () => { };
        public Action Quit = () => { };
    }

    /// <summary>System tray icon. Its menu is also shown when you right-click the lion.</summary>
    public sealed class TrayIcon : IDisposable
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "Assistail";

        private readonly NotifyIcon _icon;
        private readonly Settings _settings;
        private readonly ContextMenuStrip _menu;

        public TrayIcon(Settings settings, MenuActions a)
        {
            _settings = settings;
            _menu = new ContextMenuStrip();

            var chatItem = new ToolStripMenuItem("Chat", null, (_, _) => a.ShowChat())
            {
                Font = new Font(_menu.Font, System.Drawing.FontStyle.Bold),
            };
            var openItem = new ToolStripMenuItem("Open Claude Code here", null, (_, _) => a.OpenClaudeCode());
            var browseItem = new ToolStripMenuItem("Open Claude Code in folder…", null, (_, _) => BrowseAndOpen());

            var awayItem = new ToolStripMenuItem("Send away");
            awayItem.Click += (_, _) => { if (a.LionIsAway()) a.CallLionBack(); else a.SendLionAway(); };
            var renameItem = new ToolStripMenuItem("Rename…", null, (_, _) => a.Rename());
            var sizeMenu = new ToolStripMenuItem("Size");
            foreach (var (label, code) in new[] { ("Small", "S"), ("Medium", "M"), ("Large", "L") })
            {
                var item = new ToolStripMenuItem(label) { Tag = code };
                item.Click += (_, _) => { a.SetLionSize(code); };
                sizeMenu.DropDownItems.Add(item);
            }

            var tricksMenu = new ToolStripMenuItem("Tricks");
            var nextTrickItem = new ToolStripMenuItem("Next trick", null, (_, _) => a.NextTrick()) { Font = new Font(_menu.Font, System.Drawing.FontStyle.Bold) };
            tricksMenu.DropDownItems.Add(nextTrickItem);
            tricksMenu.DropDownItems.Add(new ToolStripSeparator());
            // The trick items are added when the menu opens (they depend on the buddy).
            var sayItem = new ToolStripMenuItem("Say something…", null, (_, _) => a.SaySomething());

            var buddyMenu = new ToolStripMenuItem("Buddy");
            buddyMenu.DropDownItems.Add(new ToolStripMenuItem("(loading)"));   // filled when the menu opens

            var quirksMenu = new ToolStripMenuItem("Quirks when idle");
            foreach (var (label, value) in new[] { ("Often", "Often"), ("Sometimes", "Sometimes"), ("Rarely", "Rarely"), ("Off", "Off") })
            {
                var item = new ToolStripMenuItem(label) { Tag = value };
                item.Click += (_, _) => { _settings.QuirkFrequency = value; _settings.Save(); };
                quirksMenu.DropDownItems.Add(item);
            }
            var selfTalkItem = new ToolStripMenuItem("Talks on his own");
            selfTalkItem.Click += (_, _) => { _settings.SelfTalk = !_settings.SelfTalk; _settings.Save(); };
            quirksMenu.DropDownItems.Add(new ToolStripSeparator());
            quirksMenu.DropDownItems.Add(selfTalkItem);

            var modelMenu = new ToolStripMenuItem("Chat model");
            foreach (var (label, alias) in new[] { ("Default", ""), ("Haiku (fastest)", "haiku"), ("Sonnet", "sonnet"), ("Opus (smartest)", "opus") })
            {
                var item = new ToolStripMenuItem(label) { Tag = alias };
                item.Click += (_, _) => { _settings.Model = alias; _settings.Save(); };
                modelMenu.DropDownItems.Add(item);
            }
            var readsFolderItem = new ToolStripMenuItem("Can read files in the chat's folder")
            { ToolTipText = "Lets the chat look at (never change) files in the 📁 folder to answer questions about them." };
            readsFolderItem.Click += (_, _) => { _settings.ChatReadsFolder = !_settings.ChatReadsFolder; _settings.Save(); };
            modelMenu.DropDownItems.Add(new ToolStripSeparator());
            modelMenu.DropDownItems.Add(readsFolderItem);

            var startupItem = new ToolStripMenuItem("Start with Windows");
            startupItem.Click += (_, _) => SetStartup(!IsStartupEnabled());

            var clipItem = new ToolStripMenuItem("Ask about the clipboard", null, (_, _) => a.AskClipboard());
            var snipItem = new ToolStripMenuItem("Ask about a screen area…", null, (_, _) => a.AskSnip());

            var alertsMenu = new ToolStripMenuItem("Claude Code alerts");
            var alertsOnItem = new ToolStripMenuItem("Show alerts")
            { ToolTipText = "Your buddy tells you when Claude Code finishes or needs you." };
            alertsOnItem.Click += (_, _) => { _settings.ClaudeAlerts = !_settings.ClaudeAlerts; _settings.Save(); };
            var hooksItem = new ToolStripMenuItem("Set up…");
            var removeHooksItem = new ToolStripMenuItem("Remove from Claude Code", null, (_, _) => a.RemoveHooks());
            alertsMenu.DropDownItems.AddRange(new ToolStripItem[] { alertsOnItem, new ToolStripSeparator(), hooksItem, removeHooksItem });
            hooksItem.Click += (_, _) => a.InstallHooks();

            var usageItem = new ToolStripMenuItem("Claude usage…", null, (_, _) => a.OpenUsage());
            var weatherMenu = new ToolStripMenuItem("Weather");
            var weatherNow = new ToolStripMenuItem("") { Enabled = false };
            var weatherPlace = new ToolStripMenuItem("Change place…", null, (_, _) => a.WeatherSetup());
            var weatherUpdate = new ToolStripMenuItem("Update now", null, (_, _) => a.WeatherRefresh());
            var weatherCredit = new ToolStripMenuItem("Weather data by Open-Meteo.com", null, (_, _) =>
            { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://open-meteo.com/") { UseShellExecute = true }); } catch { } });
            weatherMenu.DropDownItems.AddRange(new ToolStripItem[] { weatherNow, new ToolStripSeparator(), weatherPlace, weatherUpdate, new ToolStripSeparator(), weatherCredit });
            var showcaseItem = new ToolStripMenuItem("✨ Showcase…", null, (_, _) => a.OpenShowcase())
            { ToolTipText = "Show someone everything Assistail can do. Nothing is saved or sent." };
            var extrasMenu = new ToolStripMenuItem("Extras");
            extrasMenu.DropDownItems.Add(new ToolStripMenuItem("(loading)"));   // filled when the menu opens

            var updateItem = new ToolStripMenuItem("Install update", null, (_, _) => a.InstallUpdate())
            { Font = new Font(_menu.Font, System.Drawing.FontStyle.Bold) };
            var checkItem = new ToolStripMenuItem("Check for updates", null, (_, _) => a.CheckForUpdates());

            _menu.Items.AddRange(new ToolStripItem[]
            {
                chatItem, openItem, browseItem, clipItem, snipItem, new ToolStripSeparator(),
                tricksMenu, sayItem, usageItem, weatherMenu, extrasMenu, showcaseItem, new ToolStripSeparator(),
                awayItem, renameItem, sizeMenu, buddyMenu, quirksMenu, new ToolStripSeparator(),
                modelMenu, alertsMenu, startupItem, new ToolStripMenuItem("Settings…", null, (_, _) => a.OpenSettings()), new ToolStripSeparator(),
                updateItem, checkItem,
                new ToolStripMenuItem("Help && user guide", null, (_, _) => OpenGuide()),
                new ToolStripMenuItem("Quit", null, (_, _) => a.Quit()),
            });

            // Refresh labels/checks every time the menu opens (name, folder, away state, size, model, startup).
            _menu.Opening += (_, _) =>
            {
                string name = _settings.NameOrDefault;
                chatItem.Text = $"Chat with {name}";
                chatItem.ShortcutKeyDisplayString = a.ChatHotkeyText();
                nextTrickItem.ShortcutKeyDisplayString = a.TrickHotkeyText();
                string? folder = a.LastFolder();
                openItem.Text = folder != null ? $"Open Claude Code in \"{DisplayName(folder)}\"" : "Open Claude Code (home folder)";
                openItem.ToolTipText = folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                awayItem.Text = a.LionIsAway() ? $"Call {name} back" : $"Send {name} away";
                renameItem.Text = $"Rename {name}…";
                sizeMenu.Text = $"{name}'s size";
                foreach (ToolStripMenuItem m in sizeMenu.DropDownItems) m.Checked = (string)m.Tag! == _settings.LionSize;
                foreach (ToolStripItem m in quirksMenu.DropDownItems)
                    if (m is ToolStripMenuItem mi && mi.Tag is string v) mi.Checked = v == _settings.QuirkFrequency;
                selfTalkItem.Checked = _settings.SelfTalk;
                tricksMenu.Enabled = sayItem.Enabled = !a.LionIsAway();
                while (tricksMenu.DropDownItems.Count > 2) tricksMenu.DropDownItems.RemoveAt(2);
                foreach (var (id, label) in a.Tricks())
                    tricksMenu.DropDownItems.Add(new ToolStripMenuItem(label, null, (_, _) => a.DoTrick(id)));
                a.FillBuddyMenu(buddyMenu);
                sayItem.Text = $"Make {name} say something…";
                foreach (ToolStripItem m in modelMenu.DropDownItems)
                    if (m is ToolStripMenuItem mi && mi.Tag is string alias) mi.Checked = alias == _settings.Model;
                readsFolderItem.Checked = _settings.ChatReadsFolder;
                startupItem.Checked = IsStartupEnabled();
                clipItem.ShortcutKeyDisplayString = a.ClipboardHotkeyText();
                snipItem.ShortcutKeyDisplayString = a.SnipHotkeyText();
                showcaseItem.ShortcutKeyDisplayString = a.ShowcaseHotkeyText();
                var hooks = ClaudeHooks.State();
                alertsOnItem.Checked = _settings.ClaudeAlerts;
                usageItem.Visible = a.UsageOn();
                weatherMenu.Visible = a.WeatherOn();
                if (weatherMenu.Visible)
                {
                    bool setup = a.WeatherNeedsSetup();
                    weatherNow.Text = a.WeatherText();
                    weatherPlace.Text = setup ? "Set up the weather…" : "Change place…";
                    weatherUpdate.Enabled = !setup;
                }
                alertsOnItem.Enabled = hooks != ClaudeHooks.HookState.NotInstalled;
                hooksItem.Text = hooks switch
                {
                    ClaudeHooks.HookState.Installed => "Set up ✓ (reinstall…)",
                    ClaudeHooks.HookState.InstalledElsewhere => "Update the hooks…",
                    _ => "Set up (add hooks to Claude Code)…",
                };
                removeHooksItem.Enabled = hooks != ClaudeHooks.HookState.NotInstalled;
                string? pending = a.PendingUpdate();
                updateItem.Visible = pending != null;
                updateItem.Text = $"Install update v{pending}";
                _menu.Items[_menu.Items.Count - 1].Text = "Quit Assistail";
                a.FillExtrasMenu(extrasMenu);
            };

            _icon = new NotifyIcon { Icon = LoadIcon(), ContextMenuStrip = _menu, Visible = true };
            _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) a.ShowChat(); };
            _icon.BalloonTipClicked += (_, _) => { var act = _balloonAction; _balloonAction = null; act?.Invoke(); };
            _icon.BalloonTipClosed += (_, _) => _balloonAction = null;
            UpdateName();
        }

        private Action? _balloonAction;

        private string? _status;

        public void UpdateName()
        {
            string tip = _status != null ? $"{_settings.NameOrDefault} · {_status}" : $"{_settings.NameOrDefault} (Assistail)";
            tip = tip.Length > 63 ? tip[..63] : tip;
            if (_icon.Text != tip) _icon.Text = tip;
        }

        /// <summary>B5: a running routine's status in the tooltip ("🍅 Focus · 12 min left"); null = just the name.</summary>
        public void SetStatus(string? status)
        {
            if (status == _status) return;
            _status = status;
            UpdateName();
        }

        /// <summary>Shows the same menu at the mouse pointer (used when right-clicking the lion).</summary>
        public void ShowMenuAtCursor() => _menu.Show(Cursor.Position);

        public void Notify(string title, string text, Action? onClick = null)
        {
            _balloonAction = onClick;
            _icon.ShowBalloonTip(4000, title, text, ToolTipIcon.None);
        }

        public static string DisplayName(string folder)
        {
            string name = Path.GetFileName(folder.TrimEnd('\\'));
            return string.IsNullOrEmpty(name) ? folder : name;
        }

        private static void OpenGuide()
        {
            string guide = Path.Combine(AppContext.BaseDirectory, "Assistail Guide.html");
            if (File.Exists(guide))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(guide) { UseShellExecute = true });
            else
                MessageBox.Show("The user guide wasn't found next to Assistail.exe.\nReinstall Assistail to restore it.",
                                "Assistail", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void BrowseAndOpen()
        {
            using var dlg = new FolderBrowserDialog { Description = "Open Claude Code in…", UseDescriptionForTitle = true };
            if (dlg.ShowDialog() == DialogResult.OK) Launcher.OpenClaudeCode(dlg.SelectedPath);
        }

        private static Icon LoadIcon()
        {
            try
            {
                var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/assistail.ico"));
                if (res != null) using (res.Stream) return new Icon(res.Stream, SystemInformation.SmallIconSize);
            }
            catch (Exception ex) { App.Log("Tray icon load failed: " + ex.Message); }
            return Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application;
        }

        public static bool IsStartupEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }

        public static void SetStartup(bool enable)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enable) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(RunValue, throwOnMissingValue: false);
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}

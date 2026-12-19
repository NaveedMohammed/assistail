using System;
using System.Linq;
using System.Windows;
using Assistail.Extras;

namespace Assistail.Usage
{
    /// <summary>
    /// B6: the Claude Code usage pack, switched on by an extras pack with <c>"feature": "usage"</c>. Owns the bowl, the hover
    /// card, the Usage window, the status line in Claude Code's settings, and the limit alerts (80% and 95% of the 5-hour
    /// window, once each per window; the 7-day window only when it is the one running out).
    /// </summary>
    public sealed class UsageFeature : IDisposable
    {
        private readonly Settings _settings;
        private readonly LionWindow _lion;
        private readonly ExtrasEngine _extras;
        private readonly TrayIcon _tray;
        private UsageStore? _store;
        private UsageBowl? _bowl;
        private UsageCard? _card;
        private UsageWindow? _window;
        private Pack? _pack;
        private bool _asked;

        public UsageFeature(Settings settings, LionWindow lion, ExtrasEngine extras, TrayIcon tray)
        {
            _settings = settings;
            _lion = lion;
            _extras = extras;
            _tray = tray;
            _extras.Changed += Apply;
            _extras.OtherTagClicked += tag => { if (tag == Tag) Open(); };
            Apply();
        }

        public const string Tag = "usage-open";
        /// <summary>The usage pack is on (read from the chat's thread: a plain flag).</summary>
        public static volatile bool Active;
        public bool IsOn => _store != null;

        /// <summary>The pack is installed and switched on (or the ASSISTAIL_USAGE testing aid is set).</summary>
        private Pack? FindPack() => _extras.Packs.FirstOrDefault(p => p.IsUsable && p.Feature == "usage" && _extras.IsEnabled(p));

        private bool TestMode => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASSISTAIL_USAGE"));

        private void Apply()
        {
            var pack = FindPack();
            bool on = pack != null || TestMode;
            _pack = pack;
            if (on && _store == null) Start();
            else if (!on && _store != null) Stop();
            else if (on) Refresh();
        }

        private void Start()
        {
            App.Log("Usage: on");
            Active = true;
            _store = new UsageStore();
            _store.Changed += Refresh;
            _store.Refilled += OnRefill;
            _bowl = new UsageBowl(_lion);
            _bowl.Clicked += Open;
            _bowl.MenuRequested += () => _tray.ShowMenuAtCursor();
            _bowl.Hover += OnHover;
            _store.Start();
            _bowl.SetEnabled(true);
            Refresh();
            if (!TestMode) OfferStatusLine();
        }

        private void Stop()
        {
            App.Log("Usage: off");
            Active = false;
            _window?.Close();
            _card?.Close(); _card = null;
            _bowl?.Dispose(); _bowl = null;
            _store?.Dispose(); _store = null;
            // The pack was turned off or removed: take our status line out of Claude Code (theirs is put back).
            if (StatusLineBridge.State() == StatusLineBridge.LineState.Installed)
            {
                string? err = StatusLineBridge.Remove();
                App.Log("Usage: status line removed" + (err != null ? ": " + err : ""));
            }
            if (_settings.UsageStatusLine == "yes") { _settings.UsageStatusLine = ""; _settings.Save(); }
        }

        private void Refresh()
        {
            if (_store == null || _demo) return;   // C10: the showcase's made-up numbers stay until it's done
            var s = _store.Current;
            _bowl?.SetData(s);
            if (_card?.IsVisible == true && _bowl != null) _card.ShowFor(s, _bowl.BoundsPx, _lion.MonitorWorkAreaPx, BuddyOnRight);
            CheckAlerts(s);
        }

        // ------------------------------------------------------------------ status line

        /// <summary>Once per install: ask to add the status line (the live source of the limits).</summary>
        private void OfferStatusLine()
        {
            if (_asked || _settings.UsageStatusLine == "no") return;
            // Installed by this copy or another one (a dev build, an older install path): every copy writes to the same
            // data folder, so it already works. Never offer to re-point it.
            if (StatusLineBridge.State() != StatusLineBridge.LineState.NotInstalled) { if (_settings.UsageStatusLine != "yes") { _settings.UsageStatusLine = "yes"; _settings.Save(); } return; }
            _asked = true;
            // Let the app settle first: a dialog during start-up would sit behind the buddy.
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (_, _) => { t.Stop(); ConnectStatusLine(null); };
            t.Start();
        }

        /// <summary>Asks, then adds Assistail's status line to Claude Code's settings. True if it's in.</summary>
        public bool ConnectStatusLine(Window? owner)
        {
            string? theirs = StatusLineBridge.ExistingCommand();
            string message =
                "To show your Claude Code limits, Assistail reads them from Claude Code's status line (a small command Claude Code " +
                "runs after each reply; it uses no tokens). That means one setting in:\n\n" + ClaudeHooks.SettingsPath + "\n\n" +
                "\"statusLine\": \"" + StatusLineBridge.Command + "\"\n\n" +
                (theirs != null
                    ? "You already have a status line. Assistail keeps it: it runs yours and shows its output as before.\n\n"
                    : "Your terminal's bottom line stays as it is now (Assistail prints nothing).\n\n") +
                "A backup is kept, and turning the usage pack off puts the file back. Nothing leaves this PC.\n\nAdd it?";
            var res = owner != null
                ? MessageBox.Show(owner, message, "Claude Code usage", MessageBoxButton.YesNo, MessageBoxImage.Question)
                : MessageBox.Show(message, "Claude Code usage", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes)
            {
                _settings.UsageStatusLine = "no";
                _settings.Save();
                return false;
            }
            string? err = StatusLineBridge.Install();
            if (err != null)
            {
                MessageBox.Show("The status line couldn't be added:\n" + err, "Claude Code usage", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            _settings.UsageStatusLine = "yes";
            _settings.Save();
            if (!_lion.IsAway) _lion.Say("All set! 🥣 My bowl fills up with your Claude Code limit. It updates after your next reply.", 9);
            _window?.Close();
            return true;
        }

        // ------------------------------------------------------------------ hover card, window

        private void OnHover(bool on)
        {
            if (_store == null || _bowl == null) return;
            if (!on) { _card?.Hide(); return; }
            _card ??= new UsageCard();
            _card.ShowFor(_store.Current, _bowl.BoundsPx, _lion.MonitorWorkAreaPx, BuddyOnRight);
        }

        private bool BuddyOnRight => _bowl != null && _lion.Spot.CenterPx > _bowl.BoundsPx.Left + _bowl.BoundsPx.Width / 2.0;

        public void Open()
        {
            if (_store == null) return;
            _card?.Hide();
            if (_window != null) { if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal; _window.Activate(); return; }
            _window = new UsageWindow(_store, _settings, () => _pack == null || _extras.Value(_pack, "tips") != "false", () => ConnectStatusLine(_window));
            _window.Closed += (_, _) => _window = null;
            _window.ShowBeside(_lion.IsAway ? null : _lion.BodyBoundsPx, _lion.MonitorWorkAreaPx);
        }

        // ------------------------------------------------------------------ alerts

        private void OnRefill()
        {
            _bowl?.Refill();
            if (!_lion.IsAway) _lion.ShowExtra("happy", null, 0, "usage-refill");
        }

        private bool AlertsOn => _pack == null ? TestMode : _extras.Value(_pack, "alerts") != "false";

        private void CheckAlerts(UsageSnapshot s)
        {
            if (!AlertsOn || s.FiveHour == null) return;
            var f = s.FiveHour;
            var w = s.SevenDay;
            // The 7-day window speaks only when it's the one that will stop them (it's further along than the 5-hour one).
            bool weekly = w != null && w.Pct >= 80 && w.Pct > f.Pct;
            var lim = weekly ? w! : f;
            string which = weekly ? "seven" : "five";
            string what = weekly ? "weekly Claude limit" : "Claude limit";
            int level = lim.Pct >= 100 ? 100 : lim.Pct >= 95 ? 95 : lim.Pct >= 80 ? 80 : 0;
            if (level == 0) return;
            string key = $"{which}:{new DateTimeOffset(lim.ResetsAt).ToUnixTimeSeconds() / 600}:{level}";
            if (_settings.UsageAlerted.Split(';').Contains(key)) return;
            // Numbers older than the alert level's own update can't trigger again after a restart: we remember the key.
            string when = weekly ? Ui.Day(lim.ResetsAt) : Ui.Time(lim.ResetsAt);
            string text = level switch
            {
                100 => $"Your {what} is used up 🥣\nBack at {when}.",
                95 => $"Almost out: {lim.Pct:0}% of your {what} used.\nWrap up; it resets at {when}.",
                _ => $"Heads up: {lim.Pct:0}% of your {what} used.\nIt resets at {when}.",
            };
            int attention = level >= 95 ? 4 : 2;
            bool shown = _pack != null
                ? _extras.ShowMessage(_pack, text, attention, null, Tag, level >= 95 ? 30 : 15, "Click for details")
                : _lion.ShowExtra(null, text, 15, Tag, "Click for details", Math.Min(attention, 3));
            App.Log($"Usage: alert {key} ({(shown ? "shown" : "not on screen")})");
            // Keep only the recent keys (a window's three levels, both windows).
            var keys = _settings.UsageAlerted.Split(';', StringSplitOptions.RemoveEmptyEntries).Append(key).TakeLast(8);
            _settings.UsageAlerted = string.Join(";", keys);
            _settings.Save();
        }

        // ------------------------------------------------------------------ testing aid

        // ------------------------------------------------------------------ C10: showcase (made-up numbers, nothing saved)

        private bool _demo;
        private UsageBowl? _demoBowl;

        /// <summary>A snapshot with <paramref name="pct"/> of the 5-hour limit used, resetting in 2½ hours.</summary>
        public static UsageSnapshot DemoSnapshot(double pct) => new()
        {
            FiveHour = new LimitWindow(pct, DateTime.Now.AddHours(2.5), DateTime.Now),
            SevenDay = new LimitWindow(Math.Min(pct, 41), DateTime.Now.AddDays(3).Date.AddHours(9), DateTime.Now),
        };

        /// <summary>The bowl to demo with: the real one if the pack is on, otherwise a temporary one.</summary>
        private UsageBowl DemoBowl()
        {
            if (_bowl != null) return _bowl;
            if (_demoBowl == null) { _demoBowl = new UsageBowl(_lion); _demoBowl.SetEnabled(true); }
            return _demoBowl;
        }

        /// <summary>Shows the bowl at <paramref name="pct"/> used (made-up; the real numbers come back with <see cref="DemoEnd"/>).</summary>
        public void DemoShow(double pct)
        {
            _demo = true;
            DemoBowl().SetData(DemoSnapshot(pct));
        }

        public void DemoCard(double pct)
        {
            DemoShow(pct);
            var b = DemoBowl();
            _card ??= new UsageCard();
            _card.ShowFor(DemoSnapshot(pct), b.BoundsPx, _lion.MonitorWorkAreaPx, _lion.Spot.CenterPx > b.BoundsPx.Left + b.BoundsPx.Width / 2.0);
        }

        public void DemoHideCard() => _card?.Hide();

        public void DemoRefill()
        {
            DemoShow(2);
            DemoBowl().Refill();
            if (!_lion.IsAway) _lion.ShowExtra("happy", null, 0, "showcase");
        }

        /// <summary>Back to the real bowl (or none, if the pack isn't on).</summary>
        public void DemoEnd()
        {
            if (!_demo) return;
            _demo = false;
            _card?.Hide();
            _demoBowl?.Dispose();
            _demoBowl = null;
            Refresh();
        }

        /// <summary>ASSISTAIL_TRICK=usage (open the window) or usage-card (show the hover card).</summary>
        public void Test(string what)
        {
            if (what == "usage") Open();
            else if (what == "usage-card") OnHover(true);
            else if (what == "usage-refill") OnRefill();
            else if (what == "usage-alert") { _settings.UsageAlerted = ""; Refresh(); }
        }

        public void Dispose()
        {
            _extras.Changed -= Apply;
            _window?.Close();
            _card?.Close();
            _bowl?.Dispose();
            _store?.Dispose();
        }
    }
}

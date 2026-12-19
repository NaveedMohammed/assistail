using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Assistail.Extras;
using Microsoft.Win32;

namespace Assistail.Weather
{
    /// <summary>
    /// B7: the weather pack, switched on by an extras pack with <c>"feature": "weather"</c> (its code and art ship in the
    /// app, off). Owns the consent screen and place, the forecast service, the icon beside the buddy, what falls around him,
    /// his weather poses (cosy ones stay, the umbrella and the squint are moments), the hover card, the tips and the morning
    /// one-liner. Testing aids: <c>ASSISTAIL_WEATHER=&lt;condition&gt;[,&lt;°C&gt;]</c> (canned weather, no network) and the
    /// tricks <c>weather:&lt;condition&gt;</c>.
    /// </summary>
    public sealed class WeatherFeature : IDisposable
    {
        public const string Tag = "weather";
        private const double MomentSeconds = 15;

        private readonly Settings _settings;
        private readonly LionWindow _lion;
        private readonly ExtrasEngine _extras;
        private readonly TrayIcon _tray;
        private readonly DispatcherTimer _retry;
        private WeatherService? _service;
        private WeatherIconWindow? _icon;
        private WeatherFxWindow? _fx;
        private WeatherCard? _card;
        private Pack? _pack;
        private bool _on, _asking, _locked;
        private WeatherReport? _canned;           // testing aid / weather: trick
        private Scene _scene = Scene.Nothing;
        private DateTime _lastMoment = DateTime.MinValue, _wetUntil = DateTime.MinValue, _lastTip = DateTime.MinValue;
        private bool _momentPending, _wasWet, _loggedWait;

        public WeatherFeature(Settings settings, LionWindow lion, ExtrasEngine extras, TrayIcon tray)
        {
            _settings = settings;
            _lion = lion;
            _extras = extras;
            _tray = tray;
            // While a weather moment waits for him to be free, look every 2 s; otherwise once a minute (the hourly repeat).
            _retry = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _retry.Tick += (_, _) => Tick();
            _extras.Changed += Apply;
            _extras.OtherTagClicked += t => { if (t == Tag) { _lion.DismissBubble(); } };
            _lion.BuddyChanged += _ => { if (_on && _demoReport == null) { _scene = Scene.Nothing; Evaluate(changed: false); } };   // the new buddy may have other poses
            SystemEvents.SessionSwitch += OnSessionSwitch;
            string? env = Environment.GetEnvironmentVariable("ASSISTAIL_WEATHER");
            if (!string.IsNullOrEmpty(env)) _canned = CannedFrom(env);
            Apply();
        }

        public bool IsOn => _on;
        /// <summary>The pack is installed and switched on.</summary>
        private Pack? FindPack() => _extras.Packs.FirstOrDefault(p => p.IsUsable && p.Feature == "weather" && _extras.IsEnabled(p));
        private bool PackInstalled => _extras.Packs.Any(p => p.Feature == "weather");
        /// <summary>Canned weather (testing aid or a weather: trick): no consent screen, no network.</summary>
        private bool TestMode => _canned != null;

        // ------------------------------------------------------------------ pack settings

        private string Value(string key, string fallback) => _pack == null ? fallback : (_extras.Value(_pack, key) is { Length: > 0 } v ? v : fallback);
        private bool Fahrenheit => Value("units", "auto") switch { "f" => true, "c" => false, _ => !IsMetric() };
        private double ColdC => double.TryParse(Value("cold", "5"), NumberStyles.Float, CultureInfo.InvariantCulture, out var c) ? c : 5;
        private string PoseMode => Value("pose", "cosy");
        private bool TipsOn => Value("tips", "true") != "false";
        private bool MorningOn => Value("morning", "true") != "false";
        private static bool IsMetric() { try { return RegionInfo.CurrentRegion.IsMetric; } catch { return true; } }

        // ------------------------------------------------------------------ on / off

        private void Apply()
        {
            _pack = FindPack();
            bool want = _pack != null || TestMode;
            if (want && !_on) Start();
            else if (!want && _on) Stop();
            else if (want) Evaluate(changed: false);
            // Removing the pack (not just switching it off) forgets the place and the forecast.
            if (!want && !PackInstalled && !TestMode && (_settings.WeatherConsent || _settings.WeatherPlace.Length > 0))
            {
                App.Log("Weather: pack removed; forgetting the place and forecast");
                _settings.WeatherConsent = false; _settings.WeatherPlace = ""; _settings.WeatherLat = _settings.WeatherLon = 0;
                _settings.WeatherShown.Clear();
                _settings.Save();
                try { System.IO.File.Delete(WeatherService.CachePath); } catch { }
            }
        }

        private void Start()
        {
            App.Log("Weather: on" + (TestMode ? " (testing aid, canned weather)" : ""));
            _on = true;
            _icon ??= NewIcon();
            _fx ??= new WeatherFxWindow(_lion);
            _service = new WeatherService(() => _settings.WeatherConsent && _settings.WeatherPlace.Length > 0 ? (_settings.WeatherLat, _settings.WeatherLon) : null);
            _service.Updated += () => Evaluate(changed: true);
            _retry.Start();
            if (TestMode) { Evaluate(changed: true); return; }
            if (_settings.WeatherConsent && _settings.WeatherPlace.Length > 0) { _service.Start(); Evaluate(changed: true); }
            else
            {
                // Let the app settle first: a dialog during start-up would sit behind the buddy.
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                t.Tick += (_, _) => { t.Stop(); if (_on) Setup(); };
                t.Start();
            }
        }

        private WeatherIconWindow NewIcon()
        {
            var i = new WeatherIconWindow(_lion);
            i.Hover += OnHover;
            i.Clicked += SayForecast;
            i.MenuRequested += () => _tray.ShowMenuAtCursor();
            return i;
        }

        private void Stop()
        {
            App.Log("Weather: off");
            _on = false;
            _retry.Stop();
            _service?.Dispose(); _service = null;
            _card?.Hide();
            _icon?.Set(WeatherIcon.None);
            _fx?.StopNow();
            _lion.WeatherPose = null;
            _scene = Scene.Nothing;
        }

        /// <summary>The consent screen and place picker (first time), or "change place" later. True if a place was chosen.</summary>
        public bool Setup()
        {
            if (_asking) return false;
            _asking = true;
            try
            {
                var w = new WeatherSetupWindow(_settings.WeatherConsent, _settings.WeatherPlace);
                if (w.ShowDialog() != true || w.Chosen == null) { App.Log("Weather: setup closed without a place"); return false; }
                var p = w.Chosen;
                _settings.WeatherConsent = true;
                _settings.WeatherPlace = p.Short;
                _settings.WeatherLat = WeatherRules.Round(p.Lat);
                _settings.WeatherLon = WeatherRules.Round(p.Lon);
                _settings.Save();
                App.Log("Weather: place set");
                if (_service != null) { _service.Forget(); _service.Start(); _ = _service.Refresh(); }
                if (!_lion.IsAway) _lion.Say($"Got it: weather for {p.Name} 🌦 I'll dress for it.", 7);
                return true;
            }
            finally { _asking = false; }
        }

        public void Refresh() { if (_service != null && _settings.WeatherConsent) _ = _service.Refresh(); }

        /// <summary>For the menu: "🌧 11° Light rain · London", or how to finish setting it up.</summary>
        public string MenuText
        {
            get
            {
                var w = Report;
                if (w == null) return _settings.WeatherConsent ? "Weather: waiting for the forecast…" : "Weather: not set up yet";
                return $"{WeatherRules.Emoji(w.Sky, w.IsDay)} {WeatherRules.Temp(w.TempC, Fahrenheit)} {WeatherRules.Describe(w.Code)}" +
                       (_settings.WeatherPlace.Length > 0 && _canned == null ? " · " + _settings.WeatherPlace.Split(',')[0] : "");
            }
        }

        public bool NeedsSetup => !TestMode && !_settings.WeatherConsent;

        private WeatherReport? Report => _demoReport ?? _canned ?? _service?.Current;

        // ------------------------------------------------------------------ what he does

        private void Evaluate(bool changed)
        {
            if (!_on || _demoReport != null) return;
            var w = Report;
            if (w == null) { Apply(Scene.Nothing, newWeather: false); return; }
            if (w.Sky is Sky.Rain or Sky.Thunder) { _wasWet = true; _wetUntil = DateTime.Now; }   // a rainbow follows rain, not snow
            else if (w.Sky == Sky.Snow) _wasWet = false;
            bool rainbow = _wasWet && !w.Wet && DateTime.Now - _wetUntil < TimeSpan.FromMinutes(30);
            var scene = WeatherRules.SceneOf(w.Sky, w.TempC, w.IsDay, ColdC, PoseMode, rainbow);
            bool newWeather = scene.Label != _scene.Label;
            if (newWeather) App.Log($"Weather: {scene.Label} ({WeatherRules.Describe(w.Code)}, {w.TempC:0.#}°C)");
            Apply(scene, newWeather);
            if (changed) MaybeTip(w);
        }

        private void Apply(Scene scene, bool newWeather)
        {
            var old = _scene;
            _scene = scene;
            _icon?.Set(scene.Icon);
            bool hasArt = scene.Pose != null && _lion.AnimOf(scene.Pose) != null;
            _lion.WeatherPose = scene.PoseStays && hasArt ? scene.Pose : null;
            if (old.Fx != scene.Fx) _fx?.EndSoon();
            _fx?.SetMist(scene.Fx == WeatherFx.Mist);
            if (newWeather)
            {
                _momentPending = scene.Fx is WeatherFx.Rain or WeatherFx.Thunder or WeatherFx.Snow || (scene.Pose != null && !scene.PoseStays);
                if (scene.Icon == WeatherIcon.Rainbow && old.Icon != WeatherIcon.Rainbow && !_lion.IsAway) _lion.ShowExtra("happy", null, 0, Tag);
                Tick();
            }
        }

        /// <summary>Plays the weather moment (umbrella, snow falling, squint) when it's due and he's free.</summary>
        private void Tick()
        {
            if (!_on || _locked || _demoReport != null) return;
            // Again about once an hour while the weather lasts.
            if (!_momentPending && _scene.Fx is WeatherFx.Rain or WeatherFx.Thunder or WeatherFx.Snow && DateTime.Now - _lastMoment > TimeSpan.FromHours(1))
                _momentPending = true;
            if (_momentPending && TryMoment(_scene)) { _momentPending = false; _lastMoment = DateTime.Now; }
            var want = _momentPending ? TimeSpan.FromSeconds(2) : TimeSpan.FromMinutes(1);
            if (_retry.Interval != want) _retry.Interval = want;
        }

        private bool TryMoment(Scene s)
        {
            if (_lion.IsAway || !_lion.CanShowMessages) return false;
            bool posed = true;
            if (s.Pose != null && !s.PoseStays && _lion.AnimOf(s.Pose) != null)
            {
                string? after = s.Pose == "umbrella" && _lion.AnimOf("shake_head") != null ? "shake_head" : null;   // shakes off the drops
                posed = _lion.WeatherMoment(s.Pose, s.Pose == "squint" ? 8 : MomentSeconds, after == null ? null : () => _lion.PlayThenIdle(after));
                if (!posed) { if (!_loggedWait) App.Log("Weather: moment waits (he's busy)"); _loggedWait = true; return false; }   // try again in a bit
                _loggedWait = false;
            }
            if (s.Fx is WeatherFx.Rain or WeatherFx.Thunder or WeatherFx.Snow) _fx?.Play(s.Fx, MomentSeconds + 1.5);
            return true;
        }

        private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) { _locked = true; _icon?.SetPaused(true); _fx?.SetPaused(true); }
            else if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                _locked = false; _icon?.SetPaused(false); _fx?.SetPaused(false);
                if (!_on) return;
                // Back at the PC: the weather moment again, and the morning line once a day.
                if (_scene.Fx is WeatherFx.Rain or WeatherFx.Thunder or WeatherFx.Snow || (_scene.Pose != null && !_scene.PoseStays)) _momentPending = true;
                MaybeMorning();
                Tick();
            }
        });

        // ------------------------------------------------------------------ tips, morning, forecast

        private bool CanSpeak => !_lion.IsAway && !_lion.FocusMode && !_lion.Presenting && !TaskbarInfo.IsFullscreenAppActive();

        private bool Shown(string key) => _settings.WeatherShown.Contains(DateTime.Now.ToString("yyyy-MM-dd") + ":" + key);

        private void MarkShown(string key)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            _settings.WeatherShown.RemoveAll(k => !k.StartsWith(today));
            _settings.WeatherShown.Add(today + ":" + key);
            _settings.Save();
        }

        private void MaybeTip(WeatherReport w)
        {
            if (!TipsOn || _pack == null || !CanSpeak) return;
            double active = (DateTime.Now - _activeSince).TotalMinutes;
            var tip = WeatherTips.Pick(w, DateTime.Now, active, Fahrenheit);
            if (tip == null || Shown(tip.Key)) return;
            // One "nice out" tip at a time; a "window closing" one may follow.
            if (!tip.WindowClosing && DateTime.Now - _lastTip < TimeSpan.FromHours(3)) return;
            if (_extras.ShowMessage(_pack, tip.Text, 2, null, Tag, 20))
            {
                MarkShown(tip.Key);
                if (!tip.WindowClosing) _lastTip = DateTime.Now;
            }
        }

        private DateTime _activeSince = DateTime.Now;

        private void MaybeMorning()
        {
            _activeSince = DateTime.Now;
            var w = Report;
            if (!MorningOn || _pack == null || w == null || DateTime.Now.Hour is < 5 or >= 12 || Shown("morning") || !CanSpeak) return;
            if (_extras.ShowMessage(_pack, WeatherTips.Morning(w, DateTime.Now, Fahrenheit), 1, null, Tag, 12)) MarkShown("morning");
        }

        /// <summary>A click on the icon: he says the forecast in one line.</summary>
        private void SayForecast()
        {
            var w = Report;
            if (w == null) { if (NeedsSetup) Setup(); return; }
            _card?.Hide();
            string line = WeatherTips.Morning(w, DateTime.Now, Fahrenheit).Replace("Morning! ", "");
            line = char.ToUpper(line[0]) + line[1..];
            string where = _demoReport == null && _canned == null && _settings.WeatherPlace.Length > 0 ? $" in {_settings.WeatherPlace.Split(',')[0]}" : "";
            if (!_lion.IsAway) _lion.Say(line.TrimEnd('.') + where + ".", 8, Tag);
        }

        private void OnHover(bool on)
        {
            var w = Report;
            if (!on || w == null || _icon == null) { _card?.Hide(); return; }
            _card ??= new WeatherCard();
            _card.ShowFor(w, _demoReport != null || _canned != null ? "" : _settings.WeatherPlace, Fahrenheit, _demoReport != null || _canned != null,
                          _icon.BoundsPx, _lion.MonitorWorkAreaPx);
        }

        // ------------------------------------------------------------------ C10 showcase (canned weather, nothing saved)

        private WeatherReport? _demoReport;

        /// <summary>Plays a condition: icon, pose (as a moment, or settling in) and what falls, with made-up numbers.</summary>
        public void DemoShow(string condition)
        {
            var c = WeatherRules.Canned(condition);
            if (c == null) return;
            _demoReport = WeatherRules.CannedReport(condition);
            _icon ??= NewIcon();
            _fx ??= new WeatherFxWindow(_lion);
            _fx.StopNow();
            var scene = WeatherRules.SceneOf(c.Value.Sky, c.Value.TempC, c.Value.IsDay, 5, "cosy", c.Value.Rainbow);
            _icon.Set(scene.Icon);
            _lion.WeatherPose = null;
            _fx.SetMist(scene.Fx == WeatherFx.Mist);
            if (scene.Icon == WeatherIcon.Rainbow) _lion.ShowExtra("happy", null, 0, "showcase");
            bool hasArt = scene.Pose != null && _lion.AnimOf(scene.Pose) != null;
            if (scene.PoseStays && hasArt) _lion.WeatherPose = scene.Pose;
            else if (scene.Pose != null && hasArt)
            {
                string? after = scene.Pose == "umbrella" ? "shake_head" : null;
                _lion.WeatherMoment(scene.Pose, scene.Pose == "squint" ? 6 : 8, after == null ? null : () => _lion.PlayThenIdle(after));
            }
            if (scene.Fx is WeatherFx.Rain or WeatherFx.Thunder or WeatherFx.Snow) _fx.Play(scene.Fx, 9);
        }

        public void DemoCard(string condition)
        {
            DemoShow(condition);
            OnHover(true);
        }

        public void DemoHideCard() => _card?.Hide();

        public void DemoTip()
        {
            DemoShow("sun");
            _lion.Say("Lovely out: 21° and sunny. Good time for a short walk? 🚶", 8, "showcase");
        }

        /// <summary>Back to the real weather (or none, if the pack isn't on).</summary>
        public void DemoEnd()
        {
            if (_demoReport == null) return;
            _demoReport = null;
            _card?.Hide();
            _fx?.StopNow();
            _lion.WeatherPose = null;
            if (_on) { _scene = Scene.Nothing; Evaluate(changed: false); }
            else _icon?.Set(WeatherIcon.None);
        }

        // ------------------------------------------------------------------ testing aid

        private static WeatherReport? CannedFrom(string spec)
        {
            var parts = spec.Split(',', StringSplitOptions.TrimEntries);
            if (WeatherRules.Canned(parts[0]) == null) return null;
            double? t = parts.Length > 1 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
            return WeatherRules.CannedReport(parts[0], t);
        }

        /// <summary>ASSISTAIL_TRICK=weather:&lt;condition&gt;[,°C]: canned weather from now on (no network), as if it just changed.</summary>
        public void Test(string spec)
        {
            var r = CannedFrom(spec);
            if (r == null) { App.Log("Weather: unknown test condition " + spec); return; }
            _canned = r;
            if (spec.StartsWith("rainbow")) { _wasWet = true; _wetUntil = DateTime.Now; }   // as if the rain just stopped
            if (!_on) Start(); else Evaluate(changed: true);
        }

        public void Dispose()
        {
            _extras.Changed -= Apply;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _retry.Stop();
            _service?.Dispose();
            _card?.Close();
            _icon?.Dispose();
            _fx?.Dispose();
        }
    }
}

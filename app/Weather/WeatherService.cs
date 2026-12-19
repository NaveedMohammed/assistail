using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Assistail.Weather
{
    /// <summary>
    /// B7: fetches the forecast for the chosen place from Open-Meteo (free, no account, no key; data CC BY 4.0) every
    /// 30 minutes while the PC is unlocked, keeps the last reply in <c>weather.json</c>, and raises <see cref="Updated"/>.
    /// It sends only the rounded coordinates. Nothing runs until <see cref="Start"/> (after the consent screen).
    /// </summary>
    public sealed class WeatherService : IDisposable
    {
        public static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);
        public static string CachePath => Path.Combine(App.DataDir, "weather.json");

        private static readonly Lazy<HttpClient> Http = new(() =>
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Assistail-weather");   // nothing personal
            return c;
        });

        private readonly Func<(double Lat, double Lon)?> _where;
        private readonly DispatcherTimer _timer;
        private bool _running, _locked, _busy;
        private DateTime _lastTry = DateTime.MinValue;

        public WeatherReport? Current { get; private set; }
        public event Action? Updated;

        public WeatherService(Func<(double Lat, double Lon)?> where)
        {
            _where = where;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _timer.Tick += (_, _) => _ = MaybeFetch();
            Current = LoadCache();
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPower;
            _timer.Start();
            _ = MaybeFetch();
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _timer.Stop();
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPower;
        }

        /// <summary>Fetch now (place changed, "Update now").</summary>
        public Task Refresh() { _lastTry = DateTime.MinValue; if (Current != null) Current = Current with { Fetched = DateTime.MinValue }; return MaybeFetch(); }

        /// <summary>Forgets the cached forecast (the pack was removed or the place changed).</summary>
        public void Forget()
        {
            Current = null;
            try { File.Delete(CachePath); } catch { }
        }

        private void OnSessionSwitch(object? s, SessionSwitchEventArgs e)
        {
            if (e.Reason is SessionSwitchReason.SessionLock) _locked = true;
            else if (e.Reason is SessionSwitchReason.SessionUnlock) { _locked = false; _ = MaybeFetch(); }
        }

        private void OnPower(object? s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) _ = MaybeFetch();
        }

        private async Task MaybeFetch()
        {
            if (!_running || _locked || _busy) return;
            var now = DateTime.Now;
            bool fresh = Current != null && now - Current.Fetched < Interval;
            // After a failure, wait 5 minutes before the next try (no hammering while offline).
            if (fresh || now - _lastTry < TimeSpan.FromMinutes(5)) return;
            var where = _where();
            if (where == null) return;
            _busy = true;
            _lastTry = now;
            try
            {
                string json = await Http.Value.GetStringAsync(WeatherRules.ForecastUrl(where.Value.Lat, where.Value.Lon));
                var report = WeatherRules.Parse(json, DateTime.Now);
                Current = report;
                try { File.WriteAllText(CachePath, DateTime.Now.ToString("o") + "\n" + json); } catch { }
                App.Log($"Weather: {WeatherRules.Describe(report.Code)}, {report.TempC:0.#}°C");
                Updated?.Invoke();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException or IOException)
            {
                App.Log("Weather: couldn't fetch (" + ex.Message + "); keeping the last forecast");
            }
            finally { _busy = false; }
        }

        private static WeatherReport? LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath)) return null;
                string text = File.ReadAllText(CachePath);
                int nl = text.IndexOf('\n');
                if (nl < 0 || !DateTime.TryParse(text[..nl], null, System.Globalization.DateTimeStyles.RoundtripKind, out var when)) return null;
                if (DateTime.Now - when > TimeSpan.FromHours(6)) return null;   // too old to show as "now"
                return WeatherRules.Parse(text[(nl + 1)..], when);
            }
            catch { return null; }
        }

        /// <summary>Looks a town up by name (only when the user asks, on the setup screen). Null on failure.</summary>
        public static async Task<System.Collections.Generic.List<WeatherRules.Place>?> Search(string name, string? countryCode)
        {
            try
            {
                string json = await Http.Value.GetStringAsync(WeatherRules.GeocodeUrl(name, countryCode));
                return WeatherRules.ParsePlaces(json);
            }
            catch (Exception ex)
            {
                App.Log("Weather: place search failed: " + ex.Message);
                return null;
            }
        }

        public void Dispose() => Stop();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Assistail.Weather
{
    /// <summary>B7: what the sky is doing, as far as the buddy cares (from a WMO weather code).</summary>
    public enum Sky { Clear, Partly, Cloudy, Fog, Rain, Snow, Thunder }

    /// <summary>One hour of the forecast (local time at the place).</summary>
    public sealed record HourForecast(DateTime Time, double TempC, Sky Sky, int RainPct, double Uv);

    /// <summary>The weather now and the next hours, as read from Open-Meteo (temperatures always in °C).</summary>
    public sealed record WeatherReport(DateTime Fetched, double TempC, double FeelsC, Sky Sky, int Code, bool IsDay, IReadOnlyList<HourForecast> Hours)
    {
        public bool Wet => Sky is Sky.Rain or Sky.Thunder;
        /// <summary>The next <paramref name="n"/> whole hours after now.</summary>
        public IEnumerable<HourForecast> Next(DateTime now, int n) => Hours.Where(h => h.Time > now.AddMinutes(-30)).Take(n);
    }

    /// <summary>What the icon beside him shows.</summary>
    public enum WeatherIcon { None, Sun, Partly, Clouds, RainCloud, SnowCloud, Moon, Rainbow }

    /// <summary>What's drawn around him while the weather plays (only during moments, except the fog's mist).</summary>
    public enum WeatherFx { None, Rain, Thunder, Snow, Mist }

    /// <summary>
    /// What the buddy does in some weather: the pose (and whether he stays in it or plays it as a moment), the icon beside
    /// him, and what falls around him.
    /// </summary>
    public sealed record Scene(string? Pose, bool PoseStays, WeatherIcon Icon, WeatherFx Fx, string Label)
    {
        public static readonly Scene Nothing = new(null, false, WeatherIcon.None, WeatherFx.None, "");
    }

    public static class WeatherRules
    {
        /// <summary>WMO weather interpretation codes (as Open-Meteo returns them) → <see cref="Sky"/>.</summary>
        public static Sky SkyOf(int code) => code switch
        {
            0 or 1 => Sky.Clear,                         // clear, mainly clear
            2 => Sky.Partly,
            3 => Sky.Cloudy,                             // overcast
            45 or 48 => Sky.Fog,                         // fog, rime fog
            >= 51 and <= 67 => Sky.Rain,                 // drizzle, freezing drizzle, rain, freezing rain
            >= 71 and <= 77 => Sky.Snow,                 // snow fall, snow grains
            >= 80 and <= 82 => Sky.Rain,                 // rain showers
            85 or 86 => Sky.Snow,                        // snow showers
            >= 95 => Sky.Thunder,                        // thunderstorm (with hail)
            _ => Sky.Cloudy,
        };

        /// <summary>A short label for a code ("Light rain", "Overcast").</summary>
        public static string Describe(int code) => code switch
        {
            0 => "Clear", 1 => "Mostly clear", 2 => "Partly cloudy", 3 => "Overcast",
            45 or 48 => "Fog",
            51 or 53 or 55 => "Drizzle", 56 or 57 => "Freezing drizzle",
            61 => "Light rain", 63 => "Rain", 65 => "Heavy rain", 66 or 67 => "Freezing rain",
            71 => "Light snow", 73 => "Snow", 75 => "Heavy snow", 77 => "Snow grains",
            80 => "Light showers", 81 => "Showers", 82 => "Heavy showers",
            85 or 86 => "Snow showers",
            95 => "Thunderstorm", 96 or 99 => "Thunderstorm with hail",
            _ => "Cloudy",
        };

        public static string Emoji(Sky sky, bool isDay) => sky switch
        {
            Sky.Clear => isDay ? "☀" : "🌙",
            Sky.Partly => isDay ? "⛅" : "☁",
            Sky.Cloudy => "☁",
            Sky.Fog => "🌫",
            Sky.Rain => "🌧",
            Sky.Snow => "❄",
            Sky.Thunder => "⛈",
            _ => "☁",
        };

        /// <summary>
        /// The scene for this weather. <paramref name="poseMode"/>: "cosy" (blanket and basking stay, the umbrella and the
        /// squint are moments), "always" (every pose stays), "never" (icons only). <paramref name="rainStoppedRecently"/>:
        /// it rained in the last half hour and now it doesn't (a rainbow, in daylight).
        /// </summary>
        public static Scene SceneOf(Sky sky, double tempC, bool isDay, double coldC, string poseMode, bool rainStoppedRecently = false)
        {
            bool cold = tempC <= coldC;
            bool always = poseMode == "always", never = poseMode == "never";
            string? P(string pose) => never ? null : pose;
            Scene S(string? pose, bool cosy, WeatherIcon icon, WeatherFx fx, string label) =>
                new(pose == null ? null : P(pose), pose != null && (cosy || always), icon, fx, label);

            switch (sky)
            {
                case Sky.Thunder: return S("umbrella", false, WeatherIcon.RainCloud, WeatherFx.Thunder, "thunder");
                case Sky.Rain: return S("umbrella", false, WeatherIcon.RainCloud, WeatherFx.Rain, "rain");
                case Sky.Snow: return S("blanket", true, WeatherIcon.SnowCloud, WeatherFx.Snow, "snow");
                case Sky.Fog: return S("squint", false, WeatherIcon.None, WeatherFx.Mist, "fog");
            }
            // Dry skies: the cold blanket first, then a rainbow just after rain, then the sky itself.
            var icon = sky switch
            {
                Sky.Clear => isDay ? WeatherIcon.Sun : WeatherIcon.Moon,
                Sky.Partly => isDay ? WeatherIcon.Partly : WeatherIcon.Clouds,
                _ => WeatherIcon.Clouds,
            };
            if (rainStoppedRecently && isDay && !cold) icon = WeatherIcon.Rainbow;
            if (cold) return S("blanket", true, icon, WeatherFx.None, "cold");
            if (sky == Sky.Clear && isDay) return S("bask", true, icon, WeatherFx.None, "sunny");
            return S(null, false, icon, WeatherFx.None, icon == WeatherIcon.Rainbow ? "rainbow" : sky == Sky.Clear ? "night" : sky == Sky.Partly ? "partly" : "cloudy");
        }

        /// <summary>The scene for a canned condition (testing aid and showcase): sun, partly, cloudy, rain, thunder, snow,
        /// cold, fog, night, rainbow.</summary>
        public static (Sky Sky, double TempC, bool IsDay, bool Rainbow)? Canned(string name) => name.ToLowerInvariant() switch
        {
            "sun" or "sunny" or "clear" => (Sky.Clear, 21, true, false),
            "partly" => (Sky.Partly, 17, true, false),
            "cloudy" or "clouds" => (Sky.Cloudy, 14, true, false),
            "rain" => (Sky.Rain, 11, true, false),
            "thunder" => (Sky.Thunder, 18, true, false),
            "snow" => (Sky.Snow, -2, true, false),
            "cold" => (Sky.Cloudy, 1, true, false),
            "fog" => (Sky.Fog, 7, true, false),
            "night" or "moon" => (Sky.Clear, 12, false, false),
            "rainbow" => (Sky.Partly, 15, true, true),
            _ => null,
        };

        public static readonly string[] CannedNames = { "sun", "partly", "cloudy", "rain", "thunder", "snow", "cold", "fog", "night", "rainbow" };

        /// <summary>A canned report for a condition (no network): now plus six hours.</summary>
        public static WeatherReport CannedReport(string name, double? tempC = null, DateTime? now = null)
        {
            var c = Canned(name) ?? Canned("cloudy")!.Value;
            var t = now ?? DateTime.Now;
            double temp = tempC ?? c.TempC;
            int code = c.Sky switch { Sky.Clear => 0, Sky.Partly => 2, Sky.Cloudy => 3, Sky.Fog => 45, Sky.Rain => 63, Sky.Snow => 73, Sky.Thunder => 95, _ => 3 };
            var hours = Enumerable.Range(1, 6).Select(i => new HourForecast(
                new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0).AddHours(i), temp + (i % 3) - 1, c.Sky,
                c.Sky is Sky.Rain or Sky.Thunder ? 80 - i * 8 : 5, c.Sky == Sky.Clear && c.IsDay ? 6 : 1)).ToList();
            return new WeatherReport(t, temp, temp - 2, c.Sky, code, c.IsDay, hours);
        }

        // ------------------------------------------------------------------ units, rounding

        public static double ToUnit(double c, bool fahrenheit) => fahrenheit ? c * 9 / 5 + 32 : c;
        public static string Temp(double c, bool fahrenheit) => $"{Math.Round(ToUnit(c, fahrenheit)):0}°";

        /// <summary>Coordinates are rounded to 0.1° (about 10 km) before they're stored or sent.</summary>
        public static double Round(double coord) => Math.Round(coord, 1, MidpointRounding.AwayFromZero);

        // ------------------------------------------------------------------ Open-Meteo

        public const string Fields = "current=temperature_2m,apparent_temperature,weather_code,is_day" +
                                     "&hourly=temperature_2m,weather_code,precipitation_probability,uv_index&forecast_hours=8&timezone=auto";

        public static string ForecastUrl(double lat, double lon) =>
            "https://api.open-meteo.com/v1/forecast?latitude=" + Round(lat).ToString(CultureInfo.InvariantCulture) +
            "&longitude=" + Round(lon).ToString(CultureInfo.InvariantCulture) + "&" + Fields;

        /// <summary>Reads Open-Meteo's forecast reply. Throws <see cref="FormatException"/> if it isn't one.</summary>
        public static WeatherReport Parse(string json, DateTime fetched)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var cur = root.GetProperty("current");
                int code = cur.GetProperty("weather_code").GetInt32();
                double temp = cur.GetProperty("temperature_2m").GetDouble();
                double feels = cur.TryGetProperty("apparent_temperature", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetDouble() : temp;
                bool day = !cur.TryGetProperty("is_day", out var d) || d.ValueKind != JsonValueKind.Number || d.GetInt32() == 1;
                var hours = new List<HourForecast>();
                if (root.TryGetProperty("hourly", out var h))
                {
                    var times = h.GetProperty("time").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
                    double[] Num(string key) => h.TryGetProperty(key, out var arr)
                        ? arr.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number ? x.GetDouble() : 0).ToArray()
                        : new double[times.Length];
                    var t = Num("temperature_2m"); var c = Num("weather_code"); var p = Num("precipitation_probability"); var u = Num("uv_index");
                    for (int i = 0; i < times.Length; i++)
                    {
                        if (!DateTime.TryParseExact(times[i], "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)) continue;
                        hours.Add(new HourForecast(when, i < t.Length ? t[i] : temp, SkyOf(i < c.Length ? (int)c[i] : code),
                            i < p.Length ? (int)Math.Round(p[i]) : 0, i < u.Length ? u[i] : 0));
                    }
                }
                return new WeatherReport(fetched, temp, feels, SkyOf(code), code, day, hours);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw new FormatException("Not a forecast: " + ex.Message, ex);
            }
        }

        /// <summary>A place found by name (Open-Meteo's geocoding search).</summary>
        public sealed record Place(string Name, string Region, string Country, double Lat, double Lon)
        {
            public string Display => string.Join(", ", new[] { Name, Region, Country }.Where(s => s.Length > 0).Distinct());
            /// <summary>Short form for the menu and card: "London, United Kingdom".</summary>
            public string Short => Country.Length > 0 && Country != Name ? $"{Name}, {Country}" : Name;
        }

        public static string GeocodeUrl(string name, string? countryCode) =>
            "https://geocoding-api.open-meteo.com/v1/search?count=8&language=en&format=json&name=" + Uri.EscapeDataString(name.Trim()) +
            (string.IsNullOrEmpty(countryCode) ? "" : "&countryCode=" + countryCode);

        public static List<Place> ParsePlaces(string json)
        {
            var list = new List<Place>();
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var res) || res.ValueKind != JsonValueKind.Array) return list;
            foreach (var r in res.EnumerateArray())
            {
                string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                if (!r.TryGetProperty("latitude", out var la) || !r.TryGetProperty("longitude", out var lo)) continue;
                list.Add(new Place(S("name"), S("admin1"), S("country"), Round(la.GetDouble()), Round(lo.GetDouble())));
            }
            return list;
        }

        // ------------------------------------------------------------------ location guess (offline)

        /// <summary>
        /// L1: a first guess of the town from the Windows time zone and region, with no network: the time zone's main city
        /// ("GMT Standard Time" + GB → Europe/London → "London"). Null for zones with no city (UTC, Etc/…).
        /// </summary>
        public static (string City, string CountryCode)? GuessFromTimeZone(string windowsZoneId, string? regionCode)
        {
            string? iana = null;
            if (regionCode != null && TimeZoneInfo.TryConvertWindowsIdToIanaId(windowsZoneId, regionCode, out var r)) iana = r;
            else if (TimeZoneInfo.TryConvertWindowsIdToIanaId(windowsZoneId, out var g)) iana = g;
            string? city = CityOf(iana);
            return city == null ? null : (city, regionCode ?? "");
        }

        /// <summary>"America/Argentina/Buenos_Aires" → "Buenos Aires"; null for UTC and Etc/* zones.</summary>
        public static string? CityOf(string? iana)
        {
            if (string.IsNullOrEmpty(iana) || iana.StartsWith("Etc/") || !iana.Contains('/')) return null;
            string last = iana[(iana.LastIndexOf('/') + 1)..].Replace('_', ' ');
            return last.Length == 0 ? null : last;
        }

        public static (string City, string CountryCode)? GuessHere()
        {
            string? region = null;
            try { region = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch { }
            if (region is { Length: not 2 }) region = null;
            return GuessFromTimeZone(TimeZoneInfo.Local.Id, region);
        }
    }

    /// <summary>
    /// B7 tips: built-in rules (no AI). Each has a key; the caller shows a tip only if its key hasn't been shown today and
    /// at most one "nice out" tip per sunny spell plus one "window closing" tip.
    /// </summary>
    public static class WeatherTips
    {
        public sealed record Tip(string Key, string Text, bool WindowClosing = false);

        /// <param name="activeMinutes">How long the user has been at the PC without a long break.</param>
        public static Tip? Pick(WeatherReport w, DateTime now, double activeMinutes, bool fahrenheit)
        {
            string T(double c) => WeatherRules.Temp(c, fahrenheit);
            var next2 = w.Next(now, 2).ToList();
            var next6 = w.Next(now, 6).ToList();
            bool dryNext2 = next2.All(h => h.RainPct < 40 && h.Sky is not (Sky.Rain or Sky.Thunder or Sky.Snow));

            if (w.TempC >= 30 && w.IsDay) return new Tip("hot", $"It's {T(w.TempC)} out. Keep some water nearby 💧");
            // Rain coming in the next two hours (and dry now): go now.
            if (!w.Wet && w.Sky != Sky.Snow && w.IsDay)
            {
                var wet = next2.FirstOrDefault(h => h.RainPct >= 60 || h.Sky is Sky.Rain or Sky.Thunder);
                if (wet != null) return new Tip("rain-soon", $"Rain on the way around {wet.Time:HH:mm}. If you want to get out, now's a good time ☔", WindowClosing: true);
            }
            // Before the usual end of the day: rain expected 17:00–19:00 → take an umbrella.
            if (now.Hour == 16 && next6.Any(h => h.Time.Hour is >= 17 and <= 19 && (h.RainPct >= 60 || h.Sky is Sky.Rain or Sky.Thunder)))
                return new Tip("umbrella-later", "Rain is likely later this evening. Take an umbrella when you head out ☂", WindowClosing: true);
            if (w.Sky == Sky.Clear && w.IsDay && w.Uv(now) >= 6) return new Tip("uv", $"The UV is high today ({w.Uv(now):0}). Sunscreen if you head out 🧴");
            if (w.Sky is Sky.Clear or Sky.Partly && w.IsDay && w.TempC is >= 12 and <= 26 && dryNext2 && activeMinutes >= 60)
                return new Tip("walk", $"Lovely out: {T(w.TempC)} and {(w.Sky == Sky.Clear ? "sunny" : "bright")}. Good time for a short walk? 🚶");
            return null;
        }

        private static double Uv(this WeatherReport w, DateTime now) =>
            w.Next(now, 1).Select(h => h.Uv).DefaultIfEmpty(0).Max();

        /// <summary>The morning one-liner (first unlock of the day): "Morning! 14° and rain this morning, dry from 13:00."</summary>
        public static string Morning(WeatherReport w, DateTime now, bool fahrenheit)
        {
            string now1 = $"{WeatherRules.Temp(w.TempC, fahrenheit)} and {WeatherRules.Describe(w.Code).ToLowerInvariant()}";
            var hours = w.Next(now, 6).ToList();
            string later = "";
            if (w.Wet)
            {
                var dry = hours.FirstOrDefault(h => h.Sky is not (Sky.Rain or Sky.Thunder) && h.RainPct < 40);
                later = dry != null ? $", dry from {dry.Time:HH:mm}" : ", wet all morning";
            }
            else
            {
                var wet = hours.FirstOrDefault(h => h.Sky is Sky.Rain or Sky.Thunder || h.RainPct >= 60);
                if (wet != null) later = $", rain from about {wet.Time:HH:mm}";
                else if (hours.Count > 0)
                {
                    double hi = hours.Max(h => h.TempC);
                    if (hi >= w.TempC + 3) later = $", up to {WeatherRules.Temp(hi, fahrenheit)} later";
                }
            }
            return $"Morning! {now1}{later}.";
        }
    }
}

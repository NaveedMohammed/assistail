using System;
using System.Linq;
using Assistail.Weather;
using Xunit;

namespace Assistail.Tests;

public class WeatherTests
{
    private const string Sample = """
    {"latitude":51.5,"longitude":-0.1,"timezone":"Europe/London",
     "current":{"time":"2026-12-18T09:00","temperature_2m":7.4,"apparent_temperature":4.1,"weather_code":61,"is_day":1},
     "hourly":{"time":["2026-12-18T09:00","2026-12-18T10:00","2026-12-18T11:00","2026-12-18T12:00","2026-12-18T13:00","2026-12-18T14:00"],
       "temperature_2m":[7.4,7.9,8.5,9.0,9.2,9.0],
       "weather_code":[61,61,3,2,1,0],
       "precipitation_probability":[90,70,30,10,5,0],
       "uv_index":[0.2,0.5,0.9,1.1,1.0,0.6]}}
    """;

    [Theory]
    [InlineData(0, Sky.Clear)] [InlineData(1, Sky.Clear)] [InlineData(2, Sky.Partly)] [InlineData(3, Sky.Cloudy)]
    [InlineData(45, Sky.Fog)] [InlineData(48, Sky.Fog)] [InlineData(51, Sky.Rain)] [InlineData(57, Sky.Rain)]
    [InlineData(61, Sky.Rain)] [InlineData(67, Sky.Rain)] [InlineData(71, Sky.Snow)] [InlineData(77, Sky.Snow)]
    [InlineData(80, Sky.Rain)] [InlineData(82, Sky.Rain)] [InlineData(85, Sky.Snow)] [InlineData(86, Sky.Snow)]
    [InlineData(95, Sky.Thunder)] [InlineData(99, Sky.Thunder)]
    public void Wmo_codes_map_to_skies(int code, Sky sky) => Assert.Equal(sky, WeatherRules.SkyOf(code));

    [Fact]
    public void Parses_an_open_meteo_reply()
    {
        var w = WeatherRules.Parse(Sample, new DateTime(2026, 12, 18, 9, 5, 0));
        Assert.Equal(Sky.Rain, w.Sky);
        Assert.Equal(61, w.Code);
        Assert.Equal(7.4, w.TempC);
        Assert.Equal(4.1, w.FeelsC);
        Assert.True(w.IsDay);
        Assert.Equal(6, w.Hours.Count);
        Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0), w.Hours[3].Time);
        Assert.Equal(Sky.Partly, w.Hours[3].Sky);
        Assert.Equal(90, w.Hours[0].RainPct);
        // Next hours start with the current hour (within 30 minutes) and keep their order.
        Assert.Equal(new[] { 9, 10, 11 }, w.Next(new DateTime(2026, 12, 18, 9, 5, 0), 3).Select(h => h.Time.Hour));
    }

    [Fact]
    public void A_reply_that_isnt_a_forecast_is_refused()
    {
        Assert.Throws<FormatException>(() => WeatherRules.Parse("{\"error\":true,\"reason\":\"bad\"}", DateTime.Now));
        Assert.ThrowsAny<Exception>(() => WeatherRules.Parse("not json", DateTime.Now));
    }

    [Fact]
    public void Requests_send_only_rounded_coordinates()
    {
        string url = WeatherRules.ForecastUrl(51.50735, -0.12776);
        Assert.StartsWith("https://api.open-meteo.com/v1/forecast?latitude=51.5&longitude=-0.1&", url);
        Assert.Equal(0.1, WeatherRules.Round(0.05));
        Assert.Equal(-0.1, WeatherRules.Round(-0.05));
        // A comma decimal separator must never leak into the URL.
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Contains("latitude=48.1&longitude=11.6", WeatherRules.ForecastUrl(48.137, 11.575));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Parses_place_search_results_and_rounds_them()
    {
        const string json = """
            {"results":[{"name":"London","latitude":51.50853,"longitude":-0.12574,"country":"United Kingdom","admin1":"England"},
                        {"name":"London","latitude":42.98339,"longitude":-81.23304,"country":"Canada","admin1":"Ontario"}]}
            """;
        var places = WeatherRules.ParsePlaces(json);
        Assert.Equal(2, places.Count);
        Assert.Equal("London, England, United Kingdom", places[0].Display);
        Assert.Equal("London, United Kingdom", places[0].Short);
        Assert.Equal(51.5, places[0].Lat);
        Assert.Equal(-81.2, places[1].Lon);
        Assert.Empty(WeatherRules.ParsePlaces("{\"generationtime_ms\":0.5}"));   // no matches: no "results" at all
        Assert.Contains("name=New%20York", WeatherRules.GeocodeUrl(" New York ", "US"));
        Assert.Contains("countryCode=US", WeatherRules.GeocodeUrl("New York", "US"));
    }

    [Theory]
    [InlineData("Europe/London", "London")]
    [InlineData("America/Argentina/Buenos_Aires", "Buenos Aires")]
    [InlineData("America/New_York", "New York")]
    [InlineData("Etc/GMT+5", null)]
    [InlineData("UTC", null)]
    [InlineData(null, null)]
    public void City_from_a_time_zone(string? iana, string? city) => Assert.Equal(city, WeatherRules.CityOf(iana));

    [Fact]
    public void Guesses_the_town_from_the_windows_time_zone()
    {
        Assert.Equal("London", WeatherRules.GuessFromTimeZone("GMT Standard Time", "GB")?.City);
        Assert.Equal("Toronto", WeatherRules.GuessFromTimeZone("Eastern Standard Time", "CA")?.City);
        Assert.Equal("New York", WeatherRules.GuessFromTimeZone("Eastern Standard Time", "US")?.City);
        Assert.Null(WeatherRules.GuessFromTimeZone("UTC", null));
    }

    [Fact]
    public void Scenes_follow_the_decided_mix()
    {
        // Cosy poses stay, the umbrella and the squint are moments, plain skies are icons only.
        var rain = WeatherRules.SceneOf(Sky.Rain, 11, true, 5, "cosy");
        Assert.Equal(("umbrella", false, WeatherIcon.RainCloud, WeatherFx.Rain), (rain.Pose, rain.PoseStays, rain.Icon, rain.Fx));
        var snow = WeatherRules.SceneOf(Sky.Snow, -2, true, 5, "cosy");
        Assert.Equal(("blanket", true, WeatherIcon.SnowCloud, WeatherFx.Snow), (snow.Pose, snow.PoseStays, snow.Icon, snow.Fx));
        var sun = WeatherRules.SceneOf(Sky.Clear, 21, true, 5, "cosy");
        Assert.Equal(("bask", true, WeatherIcon.Sun), (sun.Pose, sun.PoseStays, sun.Icon));
        var cold = WeatherRules.SceneOf(Sky.Clear, 2, true, 5, "cosy");
        Assert.Equal(("blanket", true, WeatherIcon.Sun), (cold.Pose, cold.PoseStays, cold.Icon));
        var night = WeatherRules.SceneOf(Sky.Clear, 12, false, 5, "cosy");
        Assert.Equal((null, WeatherIcon.Moon), (night.Pose, night.Icon));
        var fog = WeatherRules.SceneOf(Sky.Fog, 7, true, 5, "cosy");
        Assert.Equal(("squint", false, WeatherFx.Mist), (fog.Pose, fog.PoseStays, fog.Fx));
        Assert.Equal(WeatherIcon.Clouds, WeatherRules.SceneOf(Sky.Cloudy, 14, true, 5, "cosy").Icon);
        Assert.Equal(WeatherIcon.Partly, WeatherRules.SceneOf(Sky.Partly, 14, true, 5, "cosy").Icon);
        Assert.Equal(WeatherFx.Thunder, WeatherRules.SceneOf(Sky.Thunder, 18, true, 5, "cosy").Fx);
        // A rainbow just after rain, in daylight only.
        Assert.Equal(WeatherIcon.Rainbow, WeatherRules.SceneOf(Sky.Partly, 15, true, 5, "cosy", rainStoppedRecently: true).Icon);
        Assert.Equal(WeatherIcon.Clouds, WeatherRules.SceneOf(Sky.Partly, 15, false, 5, "cosy", rainStoppedRecently: true).Icon);
    }

    [Fact]
    public void Pose_setting_always_and_never()
    {
        var always = WeatherRules.SceneOf(Sky.Rain, 11, true, 5, "always");
        Assert.True(always.PoseStays);
        var never = WeatherRules.SceneOf(Sky.Snow, -2, true, 5, "never");
        Assert.Null(never.Pose);
        Assert.Equal(WeatherIcon.SnowCloud, never.Icon);   // icons and falling snow stay
        Assert.Equal(WeatherFx.Snow, never.Fx);
    }

    [Fact]
    public void Every_canned_condition_exists()
    {
        foreach (var n in WeatherRules.CannedNames)
        {
            Assert.NotNull(WeatherRules.Canned(n));
            var r = WeatherRules.CannedReport(n, now: new DateTime(2026, 12, 18, 10, 0, 0));
            Assert.Equal(6, r.Hours.Count);
        }
        Assert.Null(WeatherRules.Canned("hail"));
    }

    [Fact]
    public void Temperatures_in_both_units()
    {
        Assert.Equal("21°", WeatherRules.Temp(21.4, false));
        Assert.Equal("71°", WeatherRules.Temp(21.4, true));   // 70.5 °F
        Assert.Equal("-2°", WeatherRules.Temp(-2.4, false));
    }

    private static WeatherReport Report(Sky sky, double temp, bool day = true, int code = 0, Func<int, (Sky, int, double)>? hour = null)
    {
        var now = new DateTime(2026, 6, 18, 11, 10, 0);
        var hours = Enumerable.Range(0, 6).Select(i =>
        {
            var (s, rain, uv) = hour?.Invoke(i) ?? (sky, 0, 3.0);
            return new HourForecast(new DateTime(2026, 6, 18, 11 + i, 0, 0), temp, s, rain, uv);
        }).ToList();
        return new WeatherReport(now, temp, temp, sky, code, day, hours);
    }

    private static readonly DateTime Now = new(2026, 6, 18, 11, 10, 0);

    [Fact]
    public void Walk_tip_on_a_nice_day_after_an_hour_at_the_pc()
    {
        var w = Report(Sky.Clear, 19);
        Assert.Equal("walk", WeatherTips.Pick(w, Now, 75, false)?.Key);
        Assert.Null(WeatherTips.Pick(w, Now, 20, false));                       // not yet: only 20 minutes in
        Assert.Null(WeatherTips.Pick(Report(Sky.Clear, 30.5), Now, 75, false) is { Key: "walk" } ? "walk" : null);   // too hot for the walk tip
    }

    [Fact]
    public void Other_tips()
    {
        Assert.Equal("hot", WeatherTips.Pick(Report(Sky.Clear, 31), Now, 0, false)?.Key);
        Assert.Equal("uv", WeatherTips.Pick(Report(Sky.Clear, 24, hour: _ => (Sky.Clear, 0, 7.5)), Now, 0, false)?.Key);
        var soon = WeatherTips.Pick(Report(Sky.Cloudy, 15, hour: i => i == 1 ? (Sky.Rain, 80, 1) : (Sky.Cloudy, 10, 1)), Now, 0, false);
        Assert.Equal("rain-soon", soon?.Key);
        Assert.True(soon!.WindowClosing);
        Assert.Contains("12:00", soon.Text);
        Assert.Null(WeatherTips.Pick(Report(Sky.Clear, 19, day: false), Now, 90, false));   // nothing at night
        Assert.Null(WeatherTips.Pick(Report(Sky.Cloudy, 9), Now, 90, false));               // a dull, cool day: nothing
    }

    [Fact]
    public void Morning_line()
    {
        var wet = Report(Sky.Rain, 8, code: 61, hour: i => i < 2 ? (Sky.Rain, 80, 0) : (Sky.Cloudy, 10, 0));
        Assert.Equal("Morning! 8° and light rain, dry from 13:00.", WeatherTips.Morning(wet, Now, false));
        var dry = Report(Sky.Clear, 14, code: 0, hour: i => (Sky.Clear, 0, 2));
        Assert.Equal("Morning! 14° and clear.", WeatherTips.Morning(dry, Now, false));
    }
}

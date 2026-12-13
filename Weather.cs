using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;

// Game list from ESPN's public scoreboard, forecasts from Open-Meteo. Fetch methods return empty/null on any failure.
static class WeatherService
{
    public static List<Game> ParseScoreboard(string json)
    {
        List<Game> games = new List<Game>();
        foreach (object ev in Json.List(Json.Get(Json.Parse(json), "events")))
        {
            Game g = new Game(); bool ok = false;
            foreach (object c in Json.List(Json.Get(ev, "competitions", 0, "competitors")))
            {
                string side = Json.Str(Json.Get(c, "homeAway")), team = Json.Str(Json.Get(c, "team", "abbreviation"));
                if (side == "home") g.Home = team; else if (side == "away") g.Away = team;
            }
            DateTime k;
            ok = g.Home != "" && g.Away != "" && DateTime.TryParse(Json.Str(Json.Get(ev, "date")), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out k);
            if (!ok) continue;
            g.KickoffUtc = DateTime.Parse(Json.Str(Json.Get(ev, "date")), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            games.Add(g);
        }
        return games;
    }

    public static WeatherInfo ParseForecast(string json, DateTime kickoffUtc)
    {
        object h = Json.Get(Json.Parse(json), "hourly");
        string want = kickoffUtc.ToString("yyyy-MM-dd'T'HH':00'", CultureInfo.InvariantCulture);
        List<object> times = Json.List(Json.Get(h, "time"));
        for (int i = 0; i < times.Count; i++)
        {
            if (Json.Str(times[i]) != want) continue;
            return new WeatherInfo
            {
                TempF = Json.Num(Json.Get(h, "temperature_2m", i)),
                WindMph = Json.Num(Json.Get(h, "windspeed_10m", i)),
                PrecipPct = Json.Num(Json.Get(h, "precipitation_probability", i))
            };
        }
        return null;
    }

    static string Download(string url)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
        r.Timeout = 15000; r.UserAgent = "Mozilla/5.0";
        using (WebResponse resp = r.GetResponse())
        using (StreamReader rd = new StreamReader(resp.GetResponseStream()))
            return rd.ReadToEnd();
    }

    public static List<Game> FetchGames(int year, int week)
    {
        try { return ParseScoreboard(Download("https://site.api.espn.com/apis/site/v2/sports/football/nfl/scoreboard?seasontype=2&week=" + week + "&year=" + year)); }
        catch { return new List<Game>(); }
    }

    // Dome: no request. Outdoor: forecast near kickoff at the home stadium. null if unknown team or any failure.
    public static WeatherInfo FetchFor(Game g)
    {
        Stadium s;
        if (!Stadiums.All.TryGetValue(g.Home, out s)) return null;
        if (s.Dome) return new WeatherInfo { Dome = true };
        try
        {
            string url = "https://api.open-meteo.com/v1/forecast?latitude=" + s.Lat.ToString(CultureInfo.InvariantCulture) + "&longitude=" + s.Lon.ToString(CultureInfo.InvariantCulture)
                + "&hourly=temperature_2m,windspeed_10m,precipitation_probability&temperature_unit=fahrenheit&windspeed_unit=mph&timezone=UTC&forecast_days=16";
            return ParseForecast(Download(url), g.KickoffUtc);
        }
        catch { return null; }
    }
}

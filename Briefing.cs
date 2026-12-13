using System;
using System.Collections.Generic;
using System.IO;

// Collects everything and builds the text the user pastes into Claude. An ESPN failure stops it with a readable message;
// weather and news failures only get listed as unavailable. The Get* fields are test seams and default to the real services.
static class Briefing
{
    public static Func<AppSettings, LeagueData> GetLeague = EspnClient.Fetch;
    public static Func<int, int, List<Game>> GetGames = WeatherService.FetchGames;
    public static Func<Game, WeatherInfo> GetWeather = WeatherService.FetchFor;
    public static Func<IList<string>, Dictionary<string, List<string>>> GetNews = NewsService.Fetch;

    public static string DefaultDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FantasyAssistant", "briefs"); }
    }

    public static string Run(AppSettings s, Action<string> progress, string briefsDir) { return Run(s, progress, briefsDir, ""); }

    // extras: more sections (from the page's snapshot) added after the standard packet.
    public static string Run(AppSettings s, Action<string> progress, string briefsDir, string extras)
    {
        string missing = s.MissingMessage();
        if (missing != null) throw new BriefException(missing);

        progress("Reading your ESPN league...");
        LeagueData league;
        try { league = GetLeague(s); }
        catch (BriefException) { throw; }
        catch (Exception ex) { throw new BriefException("Could not read ESPN data (" + ex.GetType().Name + ")."); }

        List<string> failed = new List<string>();
        progress("Checking game-day weather...");
        Dictionary<string, WeatherInfo> weather = new Dictionary<string, WeatherInfo>();
        try
        {
            List<Game> games = GetGames(s.Year, league.Week);
            if (games.Count == 0) throw new InvalidOperationException("no games");
            foreach (Game g in games) { WeatherInfo w = GetWeather(g); weather[g.Home] = w; weather[g.Away] = w; }
        }
        catch { weather.Clear(); failed.Add("weather"); }

        progress("Reading the news...");
        Dictionary<string, List<string>> news = new Dictionary<string, List<string>>();
        try
        {
            List<string> names = new List<string>();
            foreach (Player p in league.Roster) names.Add(p.Name);
            foreach (Player p in league.FreeAgents) names.Add(p.Name);
            news = GetNews(names);
        }
        catch { news = new Dictionary<string, List<string>>(); failed.Add("news"); }

        progress("Building your data pack...");
        string text = Instructions.Wrap(Packet.Build(league, weather, news, failed) + (extras ?? ""));

        Directory.CreateDirectory(briefsDir);
        File.WriteAllText(Path.Combine(briefsDir, DateTime.Now.ToString("yyyy-MM-dd") + ".txt"), text);
        return text;
    }
}

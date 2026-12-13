using System;
using System.Collections.Generic;
using System.IO;
using System.Net;

// Reads the user's league from ESPN's unofficial API. Reads only, except SetLineup (moves your own players between lineup slots). Error messages never contain cookies.
static class EspnClient
{
    const string Base = "https://lm-api-reads.fantasy.espn.com/apis/v3/games/ffl/seasons/";
    const string FreeAgentFilter = "{\"players\":{\"filterStatus\":{\"value\":[\"FREEAGENT\",\"WAIVERS\"]},\"limit\":25,\"sortPercOwned\":{\"sortPriority\":1,\"sortAsc\":false}}}";

    static string Get(AppSettings s, string query, string filter)
    {
        return GetUrl(s, Base + s.Year + "/segments/0/leagues/" + s.LeagueId + query, filter);
    }

    // Raw JSON for the page. Four views are enough for everything shown (the full set is 6.7 MB, this is about 4 MB).
    public static string GetLeagueRaw(AppSettings s) { return Get(s, "?view=mTeam&view=mRoster&view=mSettings&view=mMatchupScore", null); }
    // One player is requested only because the response also carries the league-wide matchup ratings.
    public static string GetMatchupRaw(AppSettings s, int week) { return GetPlayersRaw(s, week, null, "", 1); }
    public static string GetProRaw(AppSettings s) { return GetUrl(s, Base + s.Year + "?view=proTeamSchedules_wl", null); }

    static readonly Dictionary<string, int> SlotIds = new Dictionary<string, int> { { "QB", 0 }, { "RB", 2 }, { "WR", 4 }, { "TE", 6 }, { "D/ST", 16 }, { "K", 17 } };

    // x-fantasy-filter for player lists: a name search, or top free agents (optionally one position), most-rostered first.
    public static string PlayerFilter(string name, string pos, int limit)
    {
        string sort = "\"sortPercOwned\":{\"sortPriority\":1,\"sortAsc\":false}";
        if (!string.IsNullOrEmpty(name))
            return "{\"players\":{\"filterName\":{\"value\":" + Json.Serialize(name) + "},\"limit\":" + limit + "," + sort + "}}";
        string slot; int id;
        slot = !string.IsNullOrEmpty(pos) && SlotIds.TryGetValue(pos, out id) ? ",\"filterSlotIds\":{\"value\":[" + id + "]}" : "";
        return "{\"players\":{\"filterStatus\":{\"value\":[\"FREEAGENT\",\"WAIVERS\"]}" + slot + ",\"limit\":" + limit + "," + sort + "}}";
    }

    public static string GetPlayersRaw(AppSettings s, int week, string name, string pos, int limit)
    {
        return Get(s, "?view=kona_player_info&scoringPeriodId=" + week, PlayerFilter(name, pos, limit));
    }

    // Weekly history for one player: actual and projected stats for this and last season.
    public static string PlayerCardFilter(long id, int year)
    {
        return "{\"players\":{\"filterIds\":{\"value\":[" + id + "]},\"filterStatsForTopScoringPeriodIds\":{\"value\":18,\"additionalValue\":[\"00" + year + "\",\"10" + year + "\",\"00" + (year - 1) + "\",\"10" + (year - 1) + "\"]}}}";
    }

    public static string GetPlayerCardRaw(AppSettings s, long id) { return Get(s, "?view=kona_playercard", PlayerCardFilter(id, s.Year)); }

    static string GetUrl(AppSettings s, string url, string filter)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url); r.AllowAutoRedirect = false;   // the Cookie header must never follow a redirect
        r.Timeout = 30000; r.UserAgent = "Mozilla/5.0"; r.Accept = "application/json";
        r.Headers["Cookie"] = "espn_s2=" + s.EspnS2 + "; SWID=" + s.Swid;
        if (filter != null) r.Headers["x-fantasy-filter"] = filter;
        try
        {
            using (WebResponse resp = r.GetResponse())
            using (StreamReader rd = new StreamReader(resp.GetResponseStream()))
                return rd.ReadToEnd();
        }
        catch (WebException ex)
        {
            HttpWebResponse hr = ex.Response as HttpWebResponse;
            int code = hr == null ? 0 : (int)hr.StatusCode;
            if (code == 401 || code == 403) throw new BriefException("ESPN rejected your sign-in. Sign in to ESPN again in Settings.", "auth");
            if (code == 404) throw new BriefException("ESPN says that league was not found. Check the league URL and year in Settings.", "setup");
            throw new BriefException("Could not reach ESPN (" + (code != 0 ? "HTTP " + code : ex.Status.ToString()) + "). Check your internet and try again.", "network");
        }
    }

    // ---------------------------------------------------------------- the one write: moving players between lineup slots
    const string WriteBase = "https://lm-api-writes.fantasy.espn.com/apis/v3/games/ffl/seasons/";

    // Plain text for the user when ESPN refuses or fails the write. Never contains cookie values.
    public static string DescribeFailure(int code, string body)
    {
        if (code == 0) return "Could not reach ESPN. Your lineup was not changed. Check your internet and try again.";
        if (code == 401 || code == 403) return "ESPN rejected the change (HTTP " + code + "). Your lineup was not changed. Sign in to ESPN again in Settings.";
        string b = body ?? "";
        b = System.Text.RegularExpressions.Regex.Replace(b, "(espn_s2|SWID)=[^;\\s\"]*", "$1=[hidden]", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        if (b.Length > 300) b = b.Substring(0, 300) + "...";
        return "ESPN rejected the change (HTTP " + code + "). Your lineup was not changed." + (b == "" ? "" : " ESPN said: " + b);
    }

    // Sends a lineup change body (made by Lineup.Body). Returns ESPN's reply text; the caller must still re-read the roster to confirm.
    public static string SetLineup(AppSettings s, string body)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(WriteBase + s.Year + "/segments/0/leagues/" + s.LeagueId + "/transactions/"); r.AllowAutoRedirect = false;
        r.Method = "POST"; r.Timeout = 30000; r.UserAgent = "Mozilla/5.0"; r.Accept = "application/json"; r.ContentType = "application/json";
        r.Headers["Cookie"] = "espn_s2=" + s.EspnS2 + "; SWID=" + s.Swid;
        byte[] data = System.Text.Encoding.UTF8.GetBytes(body);
        try
        {
            using (Stream rs = r.GetRequestStream()) rs.Write(data, 0, data.Length);
            using (WebResponse resp = r.GetResponse())
            using (StreamReader rd = new StreamReader(resp.GetResponseStream()))
                return rd.ReadToEnd();
        }
        catch (WebException ex)
        {
            HttpWebResponse hr = ex.Response as HttpWebResponse; int code = hr == null ? 0 : (int)hr.StatusCode; string text = null;
            try { if (hr != null) using (StreamReader rd = new StreamReader(hr.GetResponseStream())) text = rd.ReadToEnd(); } catch { }
            throw new BriefException(DescribeFailure(code, text), code == 401 || code == 403 ? "auth" : "network");
        }
    }

    public static LeagueData Fetch(AppSettings s)
    {
        try
        {
            string league = Get(s, "?view=mTeam&view=mRoster&view=mSettings&view=mMatchup", null);
            int week = EspnParse.CurrentWeek(league);
            if (week <= 0) throw new BriefException("ESPN did not say which week it is. Check the year in Settings.");
            string fa = Get(s, "?view=kona_player_info&scoringPeriodId=" + week, FreeAgentFilter);
            LeagueData d = EspnParse.League(league, fa, s.TeamId, week);
            if (d.Roster.Count == 0) throw new BriefException("Could not find your team in that league. Check the league URL in Settings.");
            return d;
        }
        catch (BriefException) { throw; }
        catch (Exception ex) { throw new BriefException("Could not read ESPN data (" + ex.GetType().Name + "). ESPN may have changed its format."); }
    }
}

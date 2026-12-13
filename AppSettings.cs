using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Settings file. The two ESPN cookies are encrypted for this Windows account (DPAPI).
class AppSettings
{
    public long LeagueId;
    public int TeamId, Year = DateTime.Now.Year;
    public string EspnS2 = "", Swid = "";
    // Explicit per-game pop-up choices only ("1:yyyy-MM-dd" on, "0:..." off). A game never touched has no entry; the page computes its default.
    Dictionary<string, string> gamePopups = new Dictionary<string, string>();
    public bool? GetGamePopup(string gameId)
    {
        string v; if (!gamePopups.TryGetValue(gameId ?? "", out v)) return null;
        return v.StartsWith("1:");
    }
    public void SetGamePopup(string gameId, bool on, DateTime today) { gamePopups[gameId] = (on ? "1:" : "0:") + today.ToString("yyyy-MM-dd"); }
    // Drops choices not changed for over 30 days so the file does not grow forever.
    public void PruneGamePopups(DateTime today)
    {
        List<string> drop = new List<string>();
        foreach (KeyValuePair<string, string> kv in gamePopups)
        {
            DateTime d; if (kv.Value.Length < 12 || !DateTime.TryParse(kv.Value.Substring(2), out d) || (today - d).TotalDays > 30) drop.Add(kv.Key);
        }
        foreach (string k in drop) gamePopups.Remove(k);
    }
    public Dictionary<string, object> GamePopupsForPage()
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        foreach (KeyValuePair<string, string> kv in gamePopups) r[kv.Key] = kv.Value.StartsWith("1:");
        return r;
    }

    public static string DefaultPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FantasyAssistant", "settings.json"); }
    }

    static string Lock(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));
    }

    static string Unlock(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser)); }
        catch { return ""; } // file from another account or damaged: treat as not set
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["leagueId"] = LeagueId; d["teamId"] = TeamId; d["year"] = Year;
        d["espnS2"] = Lock(EspnS2); d["swid"] = Lock(Swid);
        d["gamePopups"] = gamePopups;
        File.WriteAllText(path, Json.Serialize(d));
    }

    public static AppSettings Load(string path)
    {
        AppSettings s = new AppSettings();
        if (!File.Exists(path)) return s;
        try
        {
            object d = Json.Parse(File.ReadAllText(path));
            s.LeagueId = (long)Json.Num(Json.Get(d, "leagueId"));
            s.TeamId = (int)Json.Num(Json.Get(d, "teamId"));
            int y = (int)Json.Num(Json.Get(d, "year")); if (y > 0) s.Year = y;
            s.EspnS2 = Unlock(Json.Str(Json.Get(d, "espnS2")));
            s.Swid = Unlock(Json.Str(Json.Get(d, "swid")));
            Dictionary<string, object> gp = Json.Get(d, "gamePopups") as Dictionary<string, object>;
            if (gp != null) foreach (KeyValuePair<string, object> kv in gp) { string v = kv.Value as string; if (v != null) s.gamePopups[kv.Key] = v; }
            s.PruneGamePopups(DateTime.Now);
        }
        catch { } // unreadable file: start empty, the user sets it again
        return s;
    }

    public static bool ParseLeagueUrl(string url, out long leagueId, out int teamId)
    {
        leagueId = 0; teamId = 0;
        if (string.IsNullOrEmpty(url)) return false;
        Match l = Regex.Match(url, @"leagueId=(\d+)", RegexOptions.IgnoreCase), t = Regex.Match(url, @"teamId=(\d+)", RegexOptions.IgnoreCase);
        if (!l.Success || !t.Success) return false;
        return long.TryParse(l.Groups[1].Value, out leagueId) & int.TryParse(t.Groups[1].Value, out teamId);
    }

    // null when ready to run, else what the user still has to do.
    public string MissingMessage()
    {
        if (EspnS2 == "" || Swid == "") return "Sign in to ESPN in Settings first.";
        if (LeagueId == 0 || TeamId == 0) return "Paste your league URL in Settings (the page that shows your team).";
        return null;
    }
}

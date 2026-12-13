using System;
using System.Collections.Generic;

// A message from the page, checked before the app acts on it. The page is not trusted: anything unknown or oddly shaped is dropped.
class Command
{
    public string Name = "", Text = "", ReqId = "";
    public int Year;
    public long Id;
    public string Mode = "weekly", Q = "", Pos = "All", Roster = "all", Sort = "rank"; public bool Manual; // tiers tab
    public Dictionary<long, string> Want = new Dictionary<long, string>(); // setLineup: player id -> slot name
}

static class Commands
{
    static readonly HashSet<string> Plain = new HashSet<string> { "ready", "refresh", "signin", "signout", "copyPack", "markRead", "weather", "checkUpdate", "installUpdate" };

    static bool IsNumber(object o) { return o is int || o is long || o is double || o is decimal; }

    public static Command Parse(string json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 24000) return null; // only a pasted reply may be long
        object d;
        try { d = Json.Parse(json); } catch { return null; }
        object nameObj = Json.Get(d, "cmd");
        string name = nameObj as string;
        if (name == null) return null;
        if (name != "previewLineup" && name != "getPack" && json.Length > 4000) return null;

        Command c = new Command { Name = name };
        object req = Json.Get(d, "reqId");
        if (req != null)
        {
            string r = req as string;
            if (r == null || r.Length > 40) return null;
            c.ReqId = r;
        }

        if (Plain.Contains(name)) return c;
        switch (name)
        {
            case "saveSettings":
                {
                    string url = Json.Get(d, "leagueUrl") as string; object y = Json.Get(d, "year");
                    if (url == null || url.Length > 500 || !IsNumber(y)) return null;
                    int year = (int)Json.Num(y); if (year < 2019 || year > 2100) return null;
                    c.Text = url; c.Year = year; return c;
                }
            case "gameExtra":
                {
                    string gid = Json.Get(d, "gameId") as string;
                    if (gid == null || !System.Text.RegularExpressions.Regex.IsMatch(gid, @"^\d{1,12}$")) return null;
                    c.Text = gid; return c;
                }
            case "setGamePopup":
                {
                    string gid = Json.Get(d, "gameId") as string; object on = Json.Get(d, "on");
                    if (gid == null || gid.Length < 1 || gid.Length > 40 || !(on is bool)) return null;
                    c.Text = gid; c.Manual = (bool)on; return c;
                }
            case "search":
                {
                    string q = Json.Get(d, "q") as string;
                    if (q == null) return null; q = q.Trim();
                    if (q.Length < 1 || q.Length > 80) return null;
                    c.Text = q; return c;
                }
            case "freeAgents":
                {
                    string pos = Json.Get(d, "pos") as string ?? "";
                    if (pos != "" && Array.IndexOf(new[] { "QB", "RB", "WR", "TE", "K", "D/ST" }, pos) < 0) return null;
                    c.Text = pos; return c;
                }
            case "playerCard":
                {
                    object id = Json.Get(d, "id"); if (!IsNumber(id)) return null;
                    c.Id = (long)Json.Num(id); return c;
                }
            case "getPack":
                {
                    string extra = Json.Get(d, "extra") as string;   // optional: the page's own analysis, appended to the pack
                    if (extra != null && extra.Length > 8000) return null;
                    c.Text = extra ?? ""; return c;
                }
            case "previewLineup":
                {
                    string text = Json.Get(d, "text") as string;
                    if (text == null || text.Trim().Length == 0 || text.Length > 20000) return null;
                    c.Text = text; return c;
                }
            case "setLineup":
                {
                    List<object> items = Json.List(Json.Get(d, "want"));
                    if (items.Count < 1 || items.Count > 20) return null;
                    foreach (object it in items)
                    {
                        object id = Json.Get(it, "id"); string slot = Json.Get(it, "slot") as string;
                        if (!IsNumber(id) || slot == null || Array.IndexOf(new[] { "QB", "RB", "WR", "TE", "FLEX", "D/ST", "K", "BENCH" }, slot) < 0) return null;
                        long pid = (long)Json.Num(id);
                        if (c.Want.ContainsKey(pid)) return null;
                        c.Want[pid] = slot;
                    }
                    return c;
                }
            case "tiersView":
            case "tiersRefresh":
            case "tiersSeen":
                {
                    string mode = Json.Get(d, "mode") as string ?? "weekly"; if (mode != "weekly" && mode != "ros") return null; c.Mode = mode;
                    if (name == "tiersRefresh") { object m = Json.Get(d, "manual"); c.Manual = m is bool && (bool)m; return c; }
                    if (name == "tiersSeen") return c;
                    string q = Json.Get(d, "q") as string ?? ""; if (q.Length > 80) return null; c.Q = q;
                    string pos = Json.Get(d, "pos") as string ?? "All"; if (Array.IndexOf(new[] { "All", "QB", "RB", "WR", "TE", "K", "DST" }, pos) < 0) return null; c.Pos = pos;
                    string roster = Json.Get(d, "roster") as string ?? "all"; if (Array.IndexOf(new[] { "all", "rostered", "free" }, roster) < 0) return null; c.Roster = roster;
                    string sort = Json.Get(d, "sort") as string ?? "rank"; if (sort != "rank" && sort != "name") return null; c.Sort = sort;
                    return c;
                }
            case "notify":
                {
                    string t = Json.Get(d, "text") as string;
                    if (string.IsNullOrEmpty(t) || t.Length > 200) return null;
                    c.Text = t; return c;
                }
            case "fxLog":
                {
                    string t = Json.Get(d, "text") as string;
                    if (string.IsNullOrEmpty(t) || t.Length > 600) return null;
                    c.Text = t; return c;
                }
            case "openLink":
                {
                    string url = Json.Get(d, "url") as string;
                    if (url == null || url.Length > 2000) return null;
                    if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return null;
                    c.Text = url; return c;
                }
        }
        return null;
    }
}

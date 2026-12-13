using System;
using System.Collections.Generic;

// NFL teams from ESPN's proTeamSchedules view: abbreviations, bye weeks, and every game by week.
class ProInfo
{
    public Dictionary<int, string> Abbr = new Dictionary<int, string>();
    public Dictionary<string, Dictionary<int, Dictionary<string, object>>> Games = new Dictionary<string, Dictionary<int, Dictionary<string, object>>>();
    public Dictionary<string, object> Out = new Dictionary<string, object>();
    public Dictionary<string, int> Bye = new Dictionary<string, int>();
    public int Season; // when set, stats from other seasons (the player card includes last year's) are ignored

    public ProInfo WithSeason(int year) { Season = year; return this; }

    public static ProInfo Parse(string json)
    {
        ProInfo p = new ProInfo();
        List<object> teams = Json.List(Json.Get(Json.Parse(json), "settings", "proTeams"));
        foreach (object t in teams)
        {
            int id = (int)Json.Num(Json.Get(t, "id")); string ab = Json.Str(Json.Get(t, "abbrev"));
            if (id != 0 && ab != "" && ab != "FA") p.Abbr[id] = ab;
        }
        foreach (object t in teams)
        {
            int id = (int)Json.Num(Json.Get(t, "id")); string ab;
            if (!p.Abbr.TryGetValue(id, out ab)) continue;
            Dictionary<int, Dictionary<string, object>> byWeek = new Dictionary<int, Dictionary<string, object>>();
            IDictionary<string, object> weeks = Json.Get(t, "proGamesByScoringPeriod") as IDictionary<string, object>;
            if (weeks != null)
                foreach (KeyValuePair<string, object> w in weeks)
                {
                    int wk; if (!int.TryParse(w.Key, out wk)) continue;
                    foreach (object g in Json.List(w.Value))
                    {
                        int home = (int)Json.Num(Json.Get(g, "homeProTeamId")), away = (int)Json.Num(Json.Get(g, "awayProTeamId")), other;
                        bool isHome = home == id;
                        if (!isHome && away != id) continue;
                        other = isHome ? away : home; string oa;
                        if (!p.Abbr.TryGetValue(other, out oa)) continue;
                        Dictionary<string, object> game = new Dictionary<string, object> { { "week", wk }, { "opp", oa }, { "home", isHome }, { "date", Json.Num(Json.Get(g, "date")) } };
                        byWeek[wk] = game;
                    }
                }
            p.Games[ab] = byWeek; p.Bye[ab] = (int)Json.Num(Json.Get(t, "byeWeek"));
            List<int> order = new List<int>(byWeek.Keys); order.Sort();
            List<object> list = new List<object>(); foreach (int k in order) list.Add(byWeek[k]);
            p.Out[ab] = new Dictionary<string, object> { { "name", Json.Str(Json.Get(t, "name")) }, { "location", Json.Str(Json.Get(t, "location")) }, { "bye", (int)Json.Num(Json.Get(t, "byeWeek")) }, { "games", list } };
        }
        return p;
    }
}

// Turns ESPN's raw JSON into the one normalized object the page shows. Pure: no network, no UI.
// Anything ESPN did not send is null (or empty), never made up.
static class Snapshot
{
    static readonly Dictionary<int, string> Pos = new Dictionary<int, string> { { 1, "QB" }, { 2, "RB" }, { 3, "WR" }, { 4, "TE" }, { 5, "K" }, { 16, "D/ST" } };
    static readonly Dictionary<int, string> Slot = new Dictionary<int, string>
    {
        { 0, "QB" }, { 2, "RB" }, { 3, "RB/WR" }, { 4, "WR" }, { 5, "WR/TE" }, { 6, "TE" }, { 7, "OP" }, { 16, "D/ST" }, { 17, "K" }, { 20, "BENCH" }, { 21, "IR" }, { 23, "FLEX" }
    };

    static object N(object o) { return o == null ? null : (object)Json.Num(o); }

    public static Dictionary<string, object> PlayerFrom(object pool, int slotId, int week, ProInfo pro)
    {
        object p = Json.Get(pool, "player");
        Dictionary<string, object> d = new Dictionary<string, object>();
        long id = (long)Json.Num(Json.Get(p, "id"));
        string pos; if (!Pos.TryGetValue((int)Json.Num(Json.Get(p, "defaultPositionId")), out pos)) pos = "";
        int proId = (int)Json.Num(Json.Get(p, "proTeamId")); string team; if (!pro.Abbr.TryGetValue(proId, out team)) team = "";
        string injury = Json.Str(Json.Get(p, "injuryStatus")); // the roster row's own injuryStatus only says NORMAL, so it is not used
        string slot; if (slotId < 0 || !Slot.TryGetValue(slotId, out slot)) slot = "";

        object projected = null, actual = null;
        foreach (object st in Json.List(Json.Get(p, "stats")))
        {
            if ((int)Json.Num(Json.Get(st, "scoringPeriodId")) != week || (int)Json.Num(Json.Get(st, "statSplitTypeId")) != 1) continue;
            int sid = (int)Json.Num(Json.Get(st, "seasonId")); if (pro.Season > 0 && sid > 0 && sid != pro.Season) continue;
            int src = (int)Json.Num(Json.Get(st, "statSourceId"));
            if (src == 1 && projected == null) projected = N(Json.Get(st, "appliedTotal"));
            if (src == 0 && actual == null) actual = N(Json.Get(st, "appliedTotal"));
        }

        Dictionary<int, Dictionary<string, object>> games;
        Dictionary<string, object> game = null; bool bye = false;
        if (team != "" && pro.Games.TryGetValue(team, out games))
        {
            games.TryGetValue(week, out game);
            int byeWeek; pro.Bye.TryGetValue(team, out byeWeek);
            bye = game == null && (byeWeek == week || games.Count > 0);
        }
        object adp = N(Json.Get(p, "ownership", "averageDraftPosition"));
        if (adp != null && (double)adp <= 0) adp = null;

        d["id"] = id; d["name"] = Json.Str(Json.Get(p, "fullName")); d["pos"] = pos; d["team"] = team; d["proTeamId"] = proId;
        d["jersey"] = Json.Str(Json.Get(p, "jersey")); d["injury"] = injury; d["slot"] = slot;
        d["projected"] = projected; d["actual"] = actual;
        d["owned"] = N(Json.Get(p, "ownership", "percentOwned")); d["started"] = N(Json.Get(p, "ownership", "percentStarted"));
        d["ownedChange"] = N(Json.Get(p, "ownership", "percentChange")); d["adp"] = adp;
        d["posRank"] = N(Json.Get(pool, "ratings", "0", "positionalRanking")); d["overallRank"] = N(Json.Get(pool, "ratings", "0", "totalRanking"));
        d["opp"] = game == null ? null : new Dictionary<string, object> { { "abbr", game["opp"] }, { "home", game["home"] }, { "date", game["date"] } };
        d["bye"] = bye;
        d["onTeamId"] = (int)Json.Num(Json.Get(pool, "onTeamId"));
        d["headshot"] = pos == "D/ST" ? (team == "" ? "" : "https://a.espncdn.com/i/teamlogos/nfl/500/" + team.ToLowerInvariant() + ".png")
                                      : "https://a.espncdn.com/i/headshots/nfl/players/full/" + id + ".png";
        d["outlook"] = Json.Str(Json.Get(p, "seasonOutlook"));
        return d;
    }

    // Players from a kona_player_info response (free agents or a name search), most useful fields only.
    public static List<Dictionary<string, object>> PlayerList(string json, int week, ProInfo pro, int max)
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        try
        {
            foreach (object item in Json.List(Json.Get(Json.Parse(json), "players")))
            {
                if (list.Count >= max) break;
                Dictionary<string, object> d = PlayerFrom(item, -1, week, pro);
                d["status"] = Json.Str(Json.Get(item, "status"));
                list.Add(d);
            }
        }
        catch { }
        return list;
    }

    // ESPN stat ids shown in the game log. Anything else is dropped rather than guessed.
    static readonly Dictionary<int, string> StatKeys = new Dictionary<int, string>
    {
        { 0, "passAtt" }, { 1, "passCmp" }, { 3, "passYds" }, { 4, "passTd" }, { 20, "int" },
        { 23, "rushAtt" }, { 24, "rushYds" }, { 25, "rushTd" }, { 53, "rec" }, { 42, "recYds" }, { 43, "recTd" }, { 58, "tgt" }
    };

    // One player's page: the player plus weekly actual points (newest first, this and last season).
    public static Dictionary<string, object> PlayerCard(string json, int week, ProInfo pro)
    {
        Dictionary<string, object> card = new Dictionary<string, object>();
        card["player"] = null; card["log"] = new List<Dictionary<string, object>>();
        try
        {
            object item = Json.Get(Json.Parse(json), "players", 0);
            if (item == null) return card;
            Dictionary<string, object> player = PlayerFrom(item, -1, week, pro);
            player["status"] = Json.Str(Json.Get(item, "status"));
            card["player"] = player;
            List<Dictionary<string, object>> log = new List<Dictionary<string, object>>();
            foreach (object s in Json.List(Json.Get(item, "player", "stats")))
            {
                if ((int)Json.Num(Json.Get(s, "statSourceId")) != 0 || (int)Json.Num(Json.Get(s, "statSplitTypeId")) != 1) continue;
                Dictionary<string, object> e = new Dictionary<string, object>(), stats = new Dictionary<string, object>();
                int count = 0;
                IDictionary<string, object> raw = Json.Get(s, "stats") as IDictionary<string, object>;
                if (raw != null) foreach (KeyValuePair<string, object> kv in raw)
                {
                    count++; int id; string key;
                    if (int.TryParse(kv.Key, out id) && StatKeys.TryGetValue(id, out key) && Json.Num(kv.Value) != 0) stats[key] = Json.Num(kv.Value);
                }
                e["season"] = (int)Json.Num(Json.Get(s, "seasonId")); e["week"] = (int)Json.Num(Json.Get(s, "scoringPeriodId"));
                e["points"] = Json.Num(Json.Get(s, "appliedTotal")); e["played"] = count > 0; e["stats"] = stats;
                log.Add(e);
            }
            log.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int c = ((int)b["season"]).CompareTo((int)a["season"]);
                return c != 0 ? c : ((int)b["week"]).CompareTo((int)a["week"]);
            });
            card["log"] = log;
        }
        catch { }
        return card;
    }

    // How many fantasy points each NFL defense allows to each position (ESPN's positionAgainstOpponent).
    // Result: position -> opponent abbr -> { average points allowed per game, rank 1..32 (32 = most points allowed = easiest) }.
    public static Dictionary<string, object> MatchupRatings(string json, ProInfo pro)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        try
        {
            IDictionary<string, object> pr = Json.Get(Json.Parse(json), "positionAgainstOpponent", "positionalRatings") as IDictionary<string, object>;
            if (pr == null) return res;
            foreach (KeyValuePair<string, object> kv in pr)
            {
                int pid; string pos;
                if (!int.TryParse(kv.Key, out pid) || !Pos.TryGetValue(pid, out pos)) continue;
                Dictionary<string, object> byTeam = new Dictionary<string, object>();
                IDictionary<string, object> opp = Json.Get(kv.Value, "ratingsByOpponent") as IDictionary<string, object>;
                if (opp == null) continue;
                foreach (KeyValuePair<string, object> o in opp)
                {
                    int tid; string abbr;
                    if (!int.TryParse(o.Key, out tid) || !pro.Abbr.TryGetValue(tid, out abbr) || abbr == "FA") continue;
                    byTeam[abbr] = new Dictionary<string, object> { { "average", Json.Num(Json.Get(o.Value, "average")) }, { "rank", (int)Json.Num(Json.Get(o.Value, "rank")) } };
                }
                res[pos] = byTeam;
            }
        }
        catch { }
        return res;
    }

    static string Owner(object team, Dictionary<string, string> members)
    {
        string name; return members.TryGetValue(Json.Str(Json.Get(team, "primaryOwner")), out name) ? name : "";
    }

    static string Streak(object rec)
    {
        string t = Json.Str(Json.Get(rec, "streakType")); int n = (int)Json.Num(Json.Get(rec, "streakLength"));
        if (t == "" || n <= 0) return "";
        return t.Substring(0, 1).ToUpperInvariant() + n;
    }

    public static Dictionary<string, object> Build(string leagueJson, string proJson, int myTeamId)
    {
        object L = Json.Parse(leagueJson);
        ProInfo pro = ProInfo.Parse(proJson); pro.Season = (int)Json.Num(Json.Get(L, "seasonId"));
        int week = (int)Json.Num(Json.Get(L, "status", "currentMatchupPeriod"));

        Dictionary<string, string> members = new Dictionary<string, string>();
        foreach (object m in Json.List(Json.Get(L, "members")))
        {
            string full = (Json.Str(Json.Get(m, "firstName")) + " " + Json.Str(Json.Get(m, "lastName"))).Trim();
            members[Json.Str(Json.Get(m, "id"))] = full != "" ? full : Json.Str(Json.Get(m, "displayName"));
        }

        List<object> teams = new List<object>(); object mine = null;
        List<Dictionary<string, object>> teamRows = new List<Dictionary<string, object>>();
        foreach (object t in Json.List(Json.Get(L, "teams")))
        {
            object rec = Json.Get(t, "record", "overall");
            Dictionary<string, object> row = new Dictionary<string, object>();
            int id = (int)Json.Num(Json.Get(t, "id"));
            row["id"] = id; row["name"] = Json.Str(Json.Get(t, "name")); row["abbrev"] = Json.Str(Json.Get(t, "abbrev")); row["logo"] = Json.Str(Json.Get(t, "logo"));
            row["owner"] = Owner(t, members);
            row["wins"] = (int)Json.Num(Json.Get(rec, "wins")); row["losses"] = (int)Json.Num(Json.Get(rec, "losses")); row["ties"] = (int)Json.Num(Json.Get(rec, "ties"));
            row["pf"] = Json.Num(Json.Get(rec, "pointsFor")); row["pa"] = Json.Num(Json.Get(rec, "pointsAgainst")); row["pct"] = Json.Num(Json.Get(rec, "percentage"));
            row["streak"] = Streak(rec); row["rank"] = (int)Json.Num(Json.Get(t, "playoffSeed"));
            teamRows.Add(row); teams.Add(row);
            if (id == myTeamId) mine = t;
        }
        // rank: ESPN's own seed when it sent one, otherwise record then points for
        bool needRank = false; foreach (Dictionary<string, object> r in teamRows) if ((int)r["rank"] <= 0) needRank = true;
        if (needRank)
        {
            List<Dictionary<string, object>> sorted = new List<Dictionary<string, object>>(teamRows);
            sorted.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int c = ((double)b["pct"]).CompareTo((double)a["pct"]); return c != 0 ? c : ((double)b["pf"]).CompareTo((double)a["pf"]);
            });
            for (int i = 0; i < sorted.Count; i++) sorted[i]["rank"] = i + 1;
        }

        List<object> schedule = new List<object>(); int oppId = 0;
        foreach (object g in Json.List(Json.Get(L, "schedule")))
        {
            int wk = (int)Json.Num(Json.Get(g, "matchupPeriodId"));
            int home = (int)Json.Num(Json.Get(g, "home", "teamId")), away = (int)Json.Num(Json.Get(g, "away", "teamId"));
            schedule.Add(new Dictionary<string, object>
            {
                { "week", wk }, { "winner", Json.Str(Json.Get(g, "winner")) },
                { "home", new Dictionary<string, object> { { "teamId", home }, { "points", Json.Num(Json.Get(g, "home", "totalPoints")) } } },
                { "away", new Dictionary<string, object> { { "teamId", away }, { "points", Json.Num(Json.Get(g, "away", "totalPoints")) } } }
            });
            if (wk == week) { if (home == myTeamId) oppId = away; else if (away == myTeamId) oppId = home; }
        }

        object opp = null;
        foreach (object t in Json.List(Json.Get(L, "teams"))) if (oppId != 0 && (int)Json.Num(Json.Get(t, "id")) == oppId) opp = t;

        Dictionary<string, object> o = new Dictionary<string, object>();
        o["league"] = new Dictionary<string, object>
        {
            { "id", Json.Str(Json.Get(L, "id")) }, { "name", Json.Str(Json.Get(L, "settings", "name")) }, { "season", (int)Json.Num(Json.Get(L, "seasonId")) }, { "week", week },
            { "finalWeek", (int)Json.Num(Json.Get(L, "status", "finalScoringPeriod")) }, { "size", (int)Json.Num(Json.Get(L, "settings", "size")) }, { "rec", Rec(L) }
        };
        o["myTeamId"] = myTeamId; o["opponentTeamId"] = oppId;
        o["teams"] = teams; o["schedule"] = schedule;
        o["roster"] = Roster(mine, week, pro); o["opponentRoster"] = Roster(opp, week, pro);
        Dictionary<string, object> rosters = new Dictionary<string, object>(); // every team's players, keyed by team id, for the Rosters page
        foreach (object t in Json.List(Json.Get(L, "teams"))) rosters[Json.Str(Json.Get(t, "id"))] = Roster(t, week, pro);
        o["rosters"] = rosters;
        o["proTeams"] = pro.Out;
        return o;
    }

    // points per reception (1, 0.5, 0) when ESPN sends the scoring rules, else null. Used to pick the matching FantasyPros scoring page.
    public static object Rec(object league)
    {
        foreach (object it in Json.List(Json.Get(league, "settings", "scoringSettings", "scoringItems")))
            if ((int)Json.Num(Json.Get(it, "statId")) == 53) { object pts = Json.Get(it, "points"); return pts == null ? null : (object)Json.Num(pts); }
        return null;
    }

    static List<object> Roster(object team, int week, ProInfo pro)
    {
        List<object> r = new List<object>();
        foreach (object e in Json.List(Json.Get(team, "roster", "entries")))
            r.Add(PlayerFrom(Json.Get(e, "playerPoolEntry"), (int)Json.Num(Json.Get(e, "lineupSlotId")), week, pro));
        return r;
    }
}

using System;
using System.Collections.Generic;

// Turns ESPN's JSON into LeagueData. Pure: no network. Shape taken from the espn-api package source;
// confirmed against the real league on the first live run.
static class EspnParse
{
    static readonly Dictionary<int, string> Pos = new Dictionary<int, string> { { 1, "QB" }, { 2, "RB" }, { 3, "WR" }, { 4, "TE" }, { 5, "K" }, { 16, "D/ST" } };
    static readonly Dictionary<int, string> Slot = new Dictionary<int, string> { { 0, "QB" }, { 2, "RB" }, { 3, "RB/WR" }, { 4, "WR" }, { 5, "WR/TE" }, { 6, "TE" }, { 7, "OP" }, { 16, "D/ST" }, { 17, "K" }, { 23, "FLEX" } };
    static readonly Dictionary<int, string> Team = new Dictionary<int, string>
    {
        { 1, "ATL" }, { 2, "BUF" }, { 3, "CHI" }, { 4, "CIN" }, { 5, "CLE" }, { 6, "DAL" }, { 7, "DEN" }, { 8, "DET" }, { 9, "GB" }, { 10, "TEN" },
        { 11, "IND" }, { 12, "KC" }, { 13, "LV" }, { 14, "LAR" }, { 15, "MIA" }, { 16, "MIN" }, { 17, "NE" }, { 18, "NO" }, { 19, "NYG" }, { 20, "NYJ" },
        { 21, "PHI" }, { 22, "ARI" }, { 23, "PIT" }, { 24, "LAC" }, { 25, "SF" }, { 26, "SEA" }, { 27, "TB" }, { 28, "WSH" }, { 29, "CAR" }, { 30, "JAX" },
        { 33, "BAL" }, { 34, "HOU" }
    };

    public static int CurrentWeek(string leagueJson)
    {
        return (int)Json.Num(Json.Get(Json.Parse(leagueJson), "status", "currentMatchupPeriod"));
    }

    public static LeagueData League(string leagueJson, string freeAgentsJson, int teamId, int week)
    {
        object league = Json.Parse(leagueJson), fa = Json.Parse(freeAgentsJson);
        LeagueData d = new LeagueData { Week = week };

        IDictionary<string, object> counts = Json.Get(league, "settings", "rosterSettings", "lineupSlotCounts") as IDictionary<string, object>;
        if (counts != null)
            foreach (KeyValuePair<string, object> kv in counts)
            {
                int id; string name;
                int n = (int)Json.Num(kv.Value);
                if (n > 0 && int.TryParse(kv.Key, out id) && Slot.TryGetValue(id, out name)) d.LineupSlots.Add(new KeyValuePair<string, int>(name, n));
            }

        int oppId = 0;
        foreach (object g in Json.List(Json.Get(league, "schedule")))
        {
            if ((int)Json.Num(Json.Get(g, "matchupPeriodId")) != week) continue;
            int home = (int)Json.Num(Json.Get(g, "home", "teamId")), away = (int)Json.Num(Json.Get(g, "away", "teamId"));
            if (home == teamId) oppId = away; else if (away == teamId) oppId = home;
        }

        foreach (object t in Json.List(Json.Get(league, "teams")))
        {
            int id = (int)Json.Num(Json.Get(t, "id"));
            List<Player> target = id == teamId ? d.Roster : (oppId != 0 && id == oppId ? d.OpponentRoster : null);
            if (target == null) continue;
            foreach (object e in Json.List(Json.Get(t, "roster", "entries")))
                target.Add(ReadPlayer(Json.Get(e, "playerPoolEntry", "player"), week));
        }

        foreach (object p in Json.List(Json.Get(fa, "players")))
            d.FreeAgents.Add(ReadPlayer(Json.Get(p, "player"), week));
        return d;
    }

    static Player ReadPlayer(object p, int week)
    {
        Player r = new Player();
        r.Name = Json.Str(Json.Get(p, "fullName"));
        string s;
        r.Position = Pos.TryGetValue((int)Json.Num(Json.Get(p, "defaultPositionId")), out s) ? s : "";
        r.ProTeam = Team.TryGetValue((int)Json.Num(Json.Get(p, "proTeamId")), out s) ? s : "";
        r.InjuryStatus = Json.Str(Json.Get(p, "injuryStatus"));
        r.PercentOwned = Json.Num(Json.Get(p, "ownership", "percentOwned"));
        r.PercentStarted = Json.Num(Json.Get(p, "ownership", "percentStarted"));
        r.OnBye = true; // no weekly projection means no game that week
        foreach (object st in Json.List(Json.Get(p, "stats")))
        {
            if ((int)Json.Num(Json.Get(st, "scoringPeriodId")) == week && (int)Json.Num(Json.Get(st, "statSourceId")) == 1 && (int)Json.Num(Json.Get(st, "statSplitTypeId")) == 1)
            {
                r.Projected = Json.Num(Json.Get(st, "appliedTotal")); r.OnBye = false; break;
            }
        }
        return r;
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

// Games tab engine. Pure logic: no network, no UI. Real ESPN JSON in, plain data out.
// Field names were checked against real finished-game responses (docs/espn-live.md); decisions are in LIVE_DECISIONS.md.

// One of my starting players (from the roster snapshot).
class LiveStarter
{
    public long Id;
    public string Name = "", Pos = "", Team = "", Headshot = "";
    public int ProTeamId;
    public double Actual;
    public bool HasActual;   // false until ESPN has sent a real number; the page then shows a dash, never 0
}

// A thing that happened on one play and is worth showing.
class LiveEvent
{
    public string Id = "", GameId = "", Type = "", Kind = "", Player = "", Player2 = "", TeamId = "", TeamAbbr = "", Text = "", Clock = "";
    public long PlayerId, Player2Id;
    public bool Mine, Dst;
    public int Yards, Period, AwayScore, HomeScore;

    public int Priority { get { return Type == "touchdown" ? 3 : Type == "turnover" ? 2 : Type == "bigplay" ? 1 : 0; } }

    public Dictionary<string, object> ToDict()
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["id"] = Id; d["gameId"] = GameId; d["type"] = Type; d["kind"] = Kind; d["mine"] = Mine; d["dst"] = Dst; d["priority"] = Priority;
        d["player"] = Player; d["player2"] = Player2; d["playerId"] = PlayerId; d["player2Id"] = Player2Id;
        d["team"] = TeamAbbr; d["teamId"] = TeamId; d["text"] = Text; d["yards"] = Yards; d["period"] = Period; d["clock"] = Clock;
        d["awayScore"] = AwayScore; d["homeScore"] = HomeScore;
        return d;
    }
}

// What we already know about one game. First sight of a game is silent: everything on the feed is marked seen.
class LiveGameState
{
    public HashSet<string> Seen = new HashSet<string>();
    public bool Primed;
    public Dictionary<string, LiveEvent> Emitted = new Dictionary<string, LiveEvent>();   // celebrated plays (for reversal)
    public HashSet<string> Reversed = new HashSet<string>();
    public Dictionary<string, LiveEvent> Marks = new Dictionary<string, LiveEvent>();     // TD/FG field marks sent (for reversal)
    public List<LiveEvent> NewMarks = new List<LiveEvent>();                              // field marks (and their reversals) found by the last NewEvents call; kept apart from the fantasy events
}

// Ball and first-down positions as 0..100 along the field. x=0 is the AWAY team's goal line (left), x=100 is the HOME team's (right).
class Field
{
    public bool Known, RedZone, GoalToGo;
    public double Ball = -1, FirstDown = -1;
    public int Dir, YardsToEndzone = -1;

    public Dictionary<string, object> ToDict()
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["known"] = Known; d["ball"] = Ball; d["firstDown"] = FirstDown; d["dir"] = Dir; d["redZone"] = RedZone; d["goalToGo"] = GoalToGo; d["yardsToEndzone"] = YardsToEndzone;
        return d;
    }
}

// Follows starters whose touchdown just happened: ESPN's totals arrive later, so report the real difference when it shows up.
class PointsWatch
{
    class W { public double Base; public DateTime At; }
    readonly Dictionary<long, W> w = new Dictionary<long, W>();
    public const int GiveUpSeconds = 90;

    public void Add(long id, double baseline, DateTime now)
    {
        if (!w.ContainsKey(id)) w[id] = new W { Base = baseline, At = now };
    }
    public bool Watching(long id) { return w.ContainsKey(id); }

    public List<KeyValuePair<long, double>> Update(Dictionary<long, double> actuals, DateTime now)
    {
        List<KeyValuePair<long, double>> res = new List<KeyValuePair<long, double>>();
        foreach (long id in new List<long>(w.Keys))
        {
            W x = w[id]; double v = 0;
            bool have = actuals != null && actuals.TryGetValue(id, out v);
            if ((now - x.At).TotalSeconds > GiveUpSeconds) { w.Remove(id); continue; }
            if (have && v > x.Base + 0.0001)
            {
                res.Add(new KeyValuePair<long, double>(id, Math.Round(v - x.Base, 2)));
                w.Remove(id);
            }
        }
        return res;
    }
}

static class Live
{
    public const int LiveSeconds = 5, IdleSeconds = 60, TroubleSeconds = 15, DelayedAfterSeconds = 30, SlowMs = 4000, EarlyRefreshGapSeconds = 15;

    // ---------- small helpers ----------
    static string S(object o) { return Json.Str(o); }
    static bool Eqi(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    static readonly HashSet<string> Suffix = new HashSet<string> { "jr", "sr", "ii", "iii", "iv", "v" };

    static string[] NameWords(string name)
    {
        string n = (name ?? "").ToLowerInvariant().Replace(".", " ").Replace(",", " ").Replace("'", "");
        List<string> r = new List<string>();
        foreach (string p in n.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) r.Add(p);
        while (r.Count > 1 && Suffix.Contains(r[r.Count - 1])) r.RemoveAt(r.Count - 1);
        return r.ToArray();
    }
    static string Norm(string name) { return string.Join(" ", NameWords(name)); }

    // "K.Walker" style token for a full name (ESPN abbreviates names in play text).
    static Regex TokenRegex(string fullName)
    {
        string[] w = NameWords(fullName);
        if (w.Length < 2) return null;
        return new Regex("(?<![A-Za-z])" + Regex.Escape(w[0].Substring(0, 1)) + "\\.\\s?" + Regex.Escape(w[w.Length - 1]) + "(?![A-Za-z])", RegexOptions.IgnoreCase);
    }

    static bool IsDst(LiveStarter s) { return s.Pos == "D/ST" || s.Id <= -16000; }
    static int TeamOf(LiveStarter s)
    {
        if (s.ProTeamId > 0) return s.ProTeamId;
        if (s.Id <= -16000) return (int)(-s.Id - 16000);
        return 0;
    }

    public static bool AnyLive(List<Dictionary<string, object>> games)
    {
        if (games == null) return false;
        foreach (Dictionary<string, object> g in games) if (S(g["state"]) == "live") return true;
        return false;
    }

    // My starting lineup from the snapshot's roster rows (bench, IR and rows without an id are not followed).
    public static List<LiveStarter> StartersFrom(object roster)
    {
        List<LiveStarter> res = new List<LiveStarter>();
        foreach (object r in Json.List(roster))
        {
            string slot = S(Json.Get(r, "slot")).ToUpperInvariant();
            if (slot == "" || slot == "BENCH" || slot == "IR") continue;
            object id = Json.Get(r, "id"); if (id == null) continue;
            object act = Json.Get(r, "actual");
            res.Add(new LiveStarter
            {
                Id = (long)Json.Num(id), Name = S(Json.Get(r, "name")), Pos = S(Json.Get(r, "pos")), Team = S(Json.Get(r, "team")),
                ProTeamId = (int)Json.Num(Json.Get(r, "proTeamId")), Headshot = S(Json.Get(r, "headshot")),
                HasActual = act != null, Actual = Json.Num(act)
            });
        }
        return res;
    }

    // ---------- polling rules ----------
    public static int NextInterval(List<Dictionary<string, object>> games, bool lastFailed, bool lastSlow)
    {
        if (lastFailed || lastSlow) return TroubleSeconds;
        return AnyLive(games) ? LiveSeconds : IdleSeconds;
    }
    public static bool IsSlow(double ms) { return ms > SlowMs; }
    public static bool IsDelayed(DateTime lastOkUtc, DateTime nowUtc) { return (nowUtc - lastOkUtc).TotalSeconds > DelayedAfterSeconds; }
    public static bool MayRefreshEarly(DateTime lastUtc, DateTime nowUtc) { return (nowUtc - lastUtc).TotalSeconds >= EarlyRefreshGapSeconds; }
    public static bool ShowBang(List<Dictionary<string, object>> games, bool delayed) { return !delayed && AnyLive(games); }

    // ---------- field position ----------
    // sit: ESPN 'situation' (scoreboard) or a play's start/end block. possession = team id with the ball.
    public static Field FieldPos(object sit, string awayId, string homeId, string awayAbbr, string homeAbbr)
    {
        Field f = new Field();
        if (sit == null) return f;
        string poss = S(Json.Get(sit, "possession"));
        if (poss == "") poss = S(Json.Get(sit, "team", "id"));
        f.Dir = poss != "" && poss == awayId ? 1 : (poss != "" && poss == homeId ? -1 : 0);

        double x = -1; bool have = false;
        Match m = Regex.Match(S(Json.Get(sit, "possessionText")), @"^\s*([A-Za-z]{2,4})?\s*(\d{1,2})\s*$");
        if (m.Success)
        {
            int n = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            string side = m.Groups[1].Value;
            if (side == "") { if (n == 50) { x = 50; have = true; } }
            else if (Eqi(side, awayAbbr)) { x = n; have = true; }
            else if (Eqi(side, homeAbbr)) { x = 100 - n; have = true; }
            else if (n == 50) { x = 50; have = true; }
        }
        object yo = Json.Get(sit, "yardsToEndzone");
        if (!have && yo != null && f.Dir != 0)
        {
            double yte0 = Json.Num(yo);
            if (yte0 >= 0 && yte0 <= 100) { x = f.Dir == 1 ? 100 - yte0 : yte0; have = true; }
        }
        if (!have) return f;

        f.Known = true; f.Ball = x;
        int down = (int)Json.Num(Json.Get(sit, "down")); double dist = Json.Num(Json.Get(sit, "distance"));
        if (f.Dir != 0)
        {
            double yte = f.Dir == 1 ? 100 - x : x;
            f.YardsToEndzone = (int)Math.Round(yte);
            f.RedZone = yte <= 20;
            if (down >= 1 && down <= 4 && dist > 0)
            {
                if (dist >= yte) { f.GoalToGo = true; f.FirstDown = f.Dir == 1 ? 100 : 0; }
                else f.FirstDown = x + f.Dir * dist;
            }
            else if (dist > 0 && dist < yte) f.FirstDown = x + f.Dir * dist;
        }
        object rz = Json.Get(sit, "isRedZone");
        if (rz is bool && (bool)rz) f.RedZone = true;
        return f;
    }

    // ---------- scoreboard -> game cards ----------
    static Dictionary<string, object> TeamCard(object comp)
    {
        Dictionary<string, object> t = new Dictionary<string, object>();
        t["id"] = S(Json.Get(comp, "team", "id"));
        t["abbr"] = S(Json.Get(comp, "team", "abbreviation"));
        t["name"] = S(Json.Get(comp, "team", "displayName"));
        t["color"] = S(Json.Get(comp, "team", "color"));
        t["altColor"] = S(Json.Get(comp, "team", "alternateColor"));
        t["logo"] = S(Json.Get(comp, "team", "logo"));
        string sc = S(Json.Get(comp, "score"));
        int n; t["score"] = int.TryParse(sc, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (object)n : null;
        List<object> lines = new List<object>();
        foreach (object l in Json.List(Json.Get(comp, "linescores"))) lines.Add((int)Json.Num(Json.Get(l, "value")));
        t["lines"] = lines;
        t["winner"] = Json.Get(comp, "winner") is bool && (bool)Json.Get(comp, "winner");
        return t;
    }

    static Dictionary<string, object> StarterCard(LiveStarter s)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["id"] = s.Id; d["name"] = s.Name; d["pos"] = s.Pos; d["team"] = s.Team; d["actual"] = s.HasActual ? (object)s.Actual : null; d["headshot"] = s.Headshot;
        return d;
    }

    // Returns the cards (live first, then upcoming by kickoff, then final), or null when the response is not a scoreboard.
    public static List<Dictionary<string, object>> Games(string scoreboardJson, List<LiveStarter> starters) { return Build(scoreboardJson, starters, true); }
    // Every other game on the scoreboard (no starter of mine): scoreboard facts only, shown by the "All games" view.
    public static List<Dictionary<string, object>> Others(string scoreboardJson, List<LiveStarter> starters) { return Build(scoreboardJson, starters, false); }
    static List<Dictionary<string, object>> Build(string scoreboardJson, List<LiveStarter> starters, bool wantMine)
    {
        object root;
        try { root = Json.Parse(scoreboardJson); } catch { return null; }
        object events = Json.Get(root, "events");
        if (!(events is IList)) return null;
        List<Dictionary<string, object>> res = new List<Dictionary<string, object>>();
        if (starters == null) starters = new List<LiveStarter>();

        foreach (object ev in Json.List(events))
        {
            object comp = Json.Get(ev, "competitions", 0);
            object home = null, away = null;
            foreach (object c in Json.List(Json.Get(comp, "competitors")))
            {
                string ha = S(Json.Get(c, "homeAway"));
                if (ha == "home") home = c; else if (ha == "away") away = c;
            }
            if (home == null || away == null) continue;
            int homeId, awayId;
            if (!int.TryParse(S(Json.Get(home, "team", "id")), out homeId) || !int.TryParse(S(Json.Get(away, "team", "id")), out awayId)) continue;

            List<Dictionary<string, object>> mine = new List<Dictionary<string, object>>();
            foreach (LiveStarter s in starters)
            {
                int t = TeamOf(s);
                if (t != 0 && (t == homeId || t == awayId)) mine.Add(StarterCard(s));
            }
            if ((mine.Count > 0) != wantMine) continue;

            string st = S(Json.Get(ev, "status", "type", "state"));
            Dictionary<string, object> g = new Dictionary<string, object>();
            g["id"] = S(Json.Get(ev, "id"));
            g["state"] = st == "in" ? "live" : (st == "post" ? "final" : "upcoming");
            g["statusName"] = S(Json.Get(ev, "status", "type", "name"));
            g["detail"] = S(Json.Get(ev, "status", "type", "shortDetail"));
            g["period"] = (int)Json.Num(Json.Get(ev, "status", "period"));
            g["clock"] = S(Json.Get(ev, "status", "displayClock"));
            g["kickoff"] = S(Json.Get(ev, "date"));
            Dictionary<string, object> hc = TeamCard(home), ac = TeamCard(away);
            g["home"] = hc; g["away"] = ac;

            object sit = Json.Get(comp, "situation");
            string poss = S(Json.Get(sit, "possession"));
            g["possession"] = poss == S(hc["id"]) ? hc["abbr"] : (poss == S(ac["id"]) ? ac["abbr"] : "");
            g["down"] = (int)Json.Num(Json.Get(sit, "down"));
            g["distance"] = (int)Json.Num(Json.Get(sit, "distance"));
            g["downDistanceText"] = S(Json.Get(sit, "downDistanceText"));
            g["possessionText"] = S(Json.Get(sit, "possessionText"));
            g["lastPlay"] = S(Json.Get(sit, "lastPlay", "text"));
            g["field"] = g["state"] as string == "live" ? FieldPos(sit, S(ac["id"]), S(hc["id"]), S(ac["abbr"]), S(hc["abbr"])).ToDict() : new Field().ToDict();
            g["starters"] = mine;
            res.Add(g);
        }
        res.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b)
        {
            int ra = Rank(S(a["state"])), rb = Rank(S(b["state"]));
            if (ra != rb) return ra.CompareTo(rb);
            return string.CompareOrdinal(S(a["kickoff"]), S(b["kickoff"]));
        });
        return res;
    }
    static int Rank(string state) { return state == "live" ? 0 : (state == "upcoming" ? 1 : 2); }

    // ---------- summary -> events ----------
    static readonly Regex Reversal = new Regex(@"\b(reversed|nullified|no play)\b", RegexOptions.IgnoreCase);
    static readonly Regex AnyToken = new Regex(@"(?<![A-Za-z])[A-Z]\.\s?[A-Z][A-Za-z'\-]+");
    static readonly Regex ToToken = new Regex(@"\bto ([A-Z]\.\s?[A-Z][A-Za-z'\-]+)");
    static readonly Regex ReturnToken = new Regex(@"([A-Z]\.\s?[A-Z][A-Za-z'\-]+) to [A-Z]{2,3} \d+ for");
    static readonly HashSet<string> BigTypes = new HashSet<string> { "rush", "pass reception", "kickoff", "kickoff return", "punt return" };

    public static List<object> AllPlays(object root)
    {
        List<object> plays = new List<object>();
        foreach (object d in Json.List(Json.Get(root, "drives", "previous"))) plays.AddRange(Json.List(Json.Get(d, "plays")));
        object cur = Json.Get(root, "drives", "current");
        if (cur != null) plays.AddRange(Json.List(Json.Get(cur, "plays")));
        return plays;
    }

    static Dictionary<string, string[]> TeamsOf(object root)
    {
        Dictionary<string, string[]> t = new Dictionary<string, string[]>();
        foreach (object c in Json.List(Json.Get(root, "header", "competitions", 0, "competitors")))
            t[S(Json.Get(c, "team", "id"))] = new[] { S(Json.Get(c, "team", "abbreviation")), S(Json.Get(c, "team", "displayName")) };
        foreach (object sp in Json.List(Json.Get(root, "scoringPlays")))
        {
            string id = S(Json.Get(sp, "team", "id"));
            if (id != "" && !t.ContainsKey(id)) t[id] = new[] { S(Json.Get(sp, "team", "abbreviation")), S(Json.Get(sp, "team", "displayName")) };
        }
        return t;
    }

    static string PartTeam(object play, string kind)
    {
        foreach (object p in Json.List(Json.Get(play, "teamParticipants")))
            if (S(Json.Get(p, "type")) == kind) return S(Json.Get(p, "id"));
        return "";
    }

    static LiveStarter ByName(List<LiveStarter> starters, string name, string teamId)
    {
        if (string.IsNullOrEmpty(name)) return null;
        string n = Norm(name);
        foreach (LiveStarter s in starters)
            if (Norm(s.Name) == n && (teamId == "" || TeamOf(s).ToString(CultureInfo.InvariantCulture) == teamId)) return s;
        return null;
    }

    // Starter named by an abbreviated token in play text. Several starters matching the same token = ambiguous = nobody.
    static LiveStarter ByToken(List<LiveStarter> starters, string text, string[] teamIds, string token)
    {
        LiveStarter found = null; int count = 0;
        foreach (LiveStarter s in starters)
        {
            if (IsDst(s)) continue;
            Regex rx = TokenRegex(s.Name);
            if (rx == null) continue;
            string t = TeamOf(s).ToString(CultureInfo.InvariantCulture);
            if (teamIds != null && teamIds.Length > 0 && Array.IndexOf(teamIds, t) < 0) continue;
            bool hit = token != null ? rx.IsMatch(token) : rx.IsMatch(text);
            if (hit) { found = s; count++; }
        }
        return count == 1 ? found : null;
    }

    static LiveStarter DstOf(List<LiveStarter> starters, string teamId)
    {
        if (teamId == "") return null;
        foreach (LiveStarter s in starters) if (IsDst(s) && TeamOf(s).ToString(CultureInfo.InvariantCulture) == teamId) return s;
        return null;
    }

    static bool IsDefensiveScore(string typeLower)
    {
        if (typeLower.Contains("(own)")) return false;
        return typeLower.Contains("interception") || typeLower.Contains("fumble") || typeLower.Contains("return") || typeLower.Contains("blocked");
    }

    static LiveEvent NewEvent(string type, string id, object play, Dictionary<string, string[]> teams, string teamId)
    {
        LiveEvent e = new LiveEvent { Type = type, Id = id, TeamId = teamId };
        string[] t; if (teamId != "" && teams.TryGetValue(teamId, out t)) e.TeamAbbr = t[0];
        e.Text = S(Json.Get(play, "text"));
        e.Period = (int)Json.Num(Json.Get(play, "period", "number"));
        e.Clock = S(Json.Get(play, "clock", "displayValue"));
        e.AwayScore = (int)Json.Num(Json.Get(play, "awayScore"));
        e.HomeScore = (int)Json.Num(Json.Get(play, "homeScore"));
        e.Yards = (int)Json.Num(Json.Get(play, "statYardage"));
        return e;
    }

    // New things since last time, in play order. Returns null if the response is not a game summary (error state).
    public static List<LiveEvent> NewEvents(LiveGameState st, string summaryJson, List<LiveStarter> starters)
    {
        object root;
        st.NewMarks = new List<LiveEvent>();
        try { root = Json.Parse(summaryJson); } catch { return null; }
        if (!(root is IDictionary<string, object>)) return null;
        if (starters == null) starters = new List<LiveStarter>();
        List<object> plays = AllPlays(root);
        List<LiveEvent> res = new List<LiveEvent>();

        // first look at this game: remember everything, celebrate nothing
        if (!st.Primed)
        {
            foreach (object p in plays) st.Seen.Add(S(Json.Get(p, "id")));
            st.Primed = true;
            return res;
        }

        Dictionary<string, string[]> teams = TeamsOf(root);
        Dictionary<string, object> scoring = new Dictionary<string, object>();
        foreach (object sp in Json.List(Json.Get(root, "scoringPlays"))) scoring[S(Json.Get(sp, "id"))] = sp;

        HashSet<string> present = new HashSet<string>();
        foreach (object p in plays)
        {
            string id = S(Json.Get(p, "id"));
            if (id == "") continue;
            present.Add(id);
            string text = S(Json.Get(p, "text"));
            bool nullified = Reversal.IsMatch(text);

            if (nullified && st.Marks.ContainsKey(id) && !st.Emitted.ContainsKey(id)) { st.NewMarks.Add(MarkReversal(st, id)); continue; }
            if (nullified && st.Emitted.ContainsKey(id)) { st.Marks.Remove(id); res.Add(MakeReversal(st, id)); continue; }
            if (st.Seen.Contains(id)) continue;
            st.Seen.Add(id);
            if (nullified) continue;
            LiveEvent fm = FieldMark(p, id, scoring, teams);
            if (fm != null) { st.Marks[id] = fm; st.NewMarks.Add(fm); }
            LiveEvent e = Classify(p, id, scoring, teams, starters);
            if (e != null) { st.Emitted[id] = e; res.Add(e); }
        }

        // a celebrated play that vanished from the feed was taken off the board
        if (plays.Count > 0)
            foreach (string id in new List<string>(st.Emitted.Keys))
                if (!present.Contains(id)) { st.Marks.Remove(id); res.Add(MakeReversal(st, id)); }
        if (plays.Count > 0)
            foreach (string id in new List<string>(st.Marks.Keys))
                if (!present.Contains(id)) st.NewMarks.Add(MarkReversal(st, id));
        return res;
    }

    // A confirmed touchdown or field goal (ESPN's scoringPlay flag and scoringType) for the field graphic. Any team, not only my starters.
    // Extra points and 2-point tries are not their own plays in ESPN's feed (they ride on the TD play), so they never make a mark.
    static LiveEvent FieldMark(object p, string id, Dictionary<string, object> scoring, Dictionary<string, string[]> teams)
    {
        if (!(Json.Get(p, "scoringPlay") is bool && (bool)Json.Get(p, "scoringPlay"))) return null;
        object sp; scoring.TryGetValue(id, out sp);
        string ab = S(Json.Get(p, "scoringType", "abbreviation")); if (ab == "") ab = S(Json.Get(sp, "scoringType", "abbreviation"));
        if (ab != "TD" && ab != "FG") return null;
        string team = S(Json.Get(sp, "team", "id")); if (team == "") team = PartTeam(p, "offense");
        if (team == "") return null;
        LiveEvent e = NewEvent("fieldmark", id, p, teams, team);
        e.Kind = ab == "TD" ? "td" : "fg";
        if (e.Yards < 0) e.Yards = 0;
        return e;
    }
    static LiveEvent MarkReversal(LiveGameState st, string id)
    {
        LiveEvent orig = st.Marks[id];
        st.Marks.Remove(id); st.Reversed.Add(id);
        return new LiveEvent { Type = "reversed", Id = id, Kind = "fieldmark", TeamAbbr = orig.TeamAbbr, TeamId = orig.TeamId, Text = orig.Text, Period = orig.Period, Clock = orig.Clock };
    }
    static LiveEvent MakeReversal(LiveGameState st, string id)
    {
        LiveEvent orig = st.Emitted[id];
        st.Emitted.Remove(id); st.Reversed.Add(id);
        LiveEvent r = new LiveEvent { Type = "reversed", Id = id, Mine = orig.Mine, Kind = orig.Type, Player = orig.Player, TeamAbbr = orig.TeamAbbr, TeamId = orig.TeamId, Text = orig.Text, Period = orig.Period, Clock = orig.Clock, PlayerId = orig.PlayerId };
        return r;
    }

    static LiveEvent Classify(object p, string id, Dictionary<string, object> scoring, Dictionary<string, string[]> teams, List<LiveStarter> starters)
    {
        string typeText = S(Json.Get(p, "type", "text")), typeLower = typeText.ToLowerInvariant();
        bool isScore = Json.Get(p, "scoringPlay") is bool && (bool)Json.Get(p, "scoringPlay");
        bool isTurnover = Json.Get(p, "isTurnover") is bool && (bool)Json.Get(p, "isTurnover");
        bool isPenalty = Json.Get(p, "isPenalty") is bool && (bool)Json.Get(p, "isPenalty");
        string scoringType = S(Json.Get(p, "scoringType", "name")).ToLowerInvariant();
        string off = PartTeam(p, "offense"), def = PartTeam(p, "defense");
        string[] both = new[] { off, def };
        string text = S(Json.Get(p, "text"));
        object sp; scoring.TryGetValue(id, out sp);

        // 1. touchdown
        if (isScore && (scoringType == "touchdown" || typeLower.Contains("touchdown")))
        {
            string scoreTeam = S(Json.Get(sp, "team", "id")); if (scoreTeam == "") scoreTeam = off;
            string full = S(Json.Get(sp, "text"));
            string scorer = "", passer = "";
            Match m = Regex.Match(full, @"^\s*(.+?)\s+\d+\s+Yd\b", RegexOptions.IgnoreCase);
            if (m.Success) scorer = m.Groups[1].Value.Trim();
            Match pm = Regex.Match(full, @"\bfrom\s+([^()]+?)\s*(?:\(|$)", RegexOptions.IgnoreCase);
            if (pm.Success) passer = pm.Groups[1].Value.Trim();
            LiveEvent e = NewEvent("touchdown", id, p, teams, scoreTeam);
            int yd; if (m.Success && int.TryParse(Regex.Match(full, @"\s(\d+)\s+Yd\b", RegexOptions.IgnoreCase).Groups[1].Value, out yd)) e.Yards = yd;
            e.Player = scorer; e.Player2 = passer;
            LiveStarter a = ByName(starters, scorer, scoreTeam);
            LiveStarter b = ByName(starters, passer, scoreTeam);
            LiveStarter dst = IsDefensiveScore(typeLower) ? DstOf(starters, scoreTeam) : null;
            if (a != null) { e.Mine = true; e.PlayerId = a.Id; if (b != null) e.Player2Id = b.Id; }
            else if (b != null) { e.Mine = true; e.Player2Id = b.Id; e.PlayerId = 0; }
            else if (dst != null) { e.Mine = true; e.Dst = true; e.PlayerId = dst.Id; }
            if (scorer == "") e.Player = AnyTokenIn(text, 0);
            if (e.Mine && a == null && b != null) { e.Kind = "passer"; }
            else e.Kind = typeLower.Contains("pass") ? "pass" : (typeLower.Contains("rush") ? "rush" : (IsDefensiveScore(typeLower) ? "defense" : "touchdown"));
            return e;
        }

        // 2. turnover
        if (isTurnover && !isPenalty)
        {
            LiveEvent e = NewEvent("turnover", id, p, teams, off);
            e.Kind = typeLower.Contains("interception") || text.IndexOf("INTERCEPTED", StringComparison.Ordinal) >= 0 ? "interception" : (text.IndexOf("FUMBLE", StringComparison.OrdinalIgnoreCase) >= 0 ? "fumble" : "turnover");
            LiveStarter involved = ByToken(starters, text, both, null);
            LiveStarter dst = DstOf(starters, def);
            if (involved != null) { e.Mine = true; e.PlayerId = involved.Id; e.Player = involved.Name; }
            else if (dst != null) { e.Mine = true; e.Dst = true; e.PlayerId = dst.Id; e.Player = dst.Name; }
            else e.Player = AnyTokenIn(text, 0);
            return e;
        }

        // 3. big play: a starter kicker's field goal, or a 20+ yard gain by a runner, receiver or returner
        if (isScore && (scoringType == "field-goal" || typeLower.Contains("field goal")) && !typeLower.Contains("missed"))
        {
            string scoreTeam = S(Json.Get(sp, "team", "id")); if (scoreTeam == "") scoreTeam = off;
            string full = S(Json.Get(sp, "text"));
            Match m = Regex.Match(full, @"^\s*(.+?)\s+\d+\s+Yd\b", RegexOptions.IgnoreCase);
            LiveStarter k = m.Success ? ByName(starters, m.Groups[1].Value.Trim(), scoreTeam) : null;
            if (k == null) { LiveStarter t = ByToken(starters, text, new[] { scoreTeam }, null); if (t != null && t.Pos == "K") k = t; }
            if (k == null) return null;
            LiveEvent e = NewEvent("bigplay", id, p, teams, scoreTeam);
            e.Kind = "fieldgoal"; e.Mine = true; e.PlayerId = k.Id; e.Player = k.Name;
            return e;
        }
        if (!isPenalty && Json.Num(Json.Get(p, "statYardage")) >= 20 && BigTypes.Contains(typeLower))
        {
            LiveEvent e = NewEvent("bigplay", id, p, teams, off);
            string carrier = Carrier(typeLower, text);
            e.Kind = typeLower.Contains("return") || typeLower == "kickoff" ? "return" : (typeLower == "rush" ? "rush" : "reception");
            LiveStarter who = ByToken(starters, text, new[] { off }, carrier);
            if (who != null) { e.Mine = true; e.PlayerId = who.Id; e.Player = who.Name; }
            else e.Player = carrier ?? "";
            return e;
        }
        return null;
    }

    static string AnyTokenIn(string text, int index)
    {
        MatchCollection mc = AnyToken.Matches(text ?? "");
        return mc.Count > index ? mc[index].Value : "";
    }

    // Who has the ball on a long gain, from ESPN's abbreviated text. null when it cannot be told.
    static string Carrier(string typeLower, string text)
    {
        if (typeLower == "rush") { string t = AnyTokenIn(text, 0); return t == "" ? null : t; }
        if (typeLower == "pass reception") { Match m = ToToken.Match(text); return m.Success ? m.Groups[1].Value : null; }
        Match r = ReturnToken.Match(text);
        return r.Success ? r.Groups[1].Value : null;
    }

    // Fallback for a live card whose scoreboard has no field data: use where ESPN says the last play ended (real data, not a guess).
    public static void FillField(Dictionary<string, object> card, string summaryJson)
    {
        if (card == null || S(card["state"]) != "live") return;
        Dictionary<string, object> cur = card["field"] as Dictionary<string, object>;
        if (cur != null && cur.ContainsKey("known") && cur["known"] is bool && (bool)cur["known"]) return;
        object root;
        try { root = Json.Parse(summaryJson); } catch { return; }
        List<object> plays = AllPlays(root);
        Dictionary<string, object> away = card["away"] as Dictionary<string, object>, home = card["home"] as Dictionary<string, object>;
        if (away == null || home == null) return;
        for (int i = plays.Count - 1; i >= 0; i--)
        {
            object end = Json.Get(plays[i], "end");
            if (S(Json.Get(end, "possessionText")) == "") continue;
            if (Json.Get(plays[i], "scoringPlay") is bool && (bool)Json.Get(plays[i], "scoringPlay")) return;
            Field f = FieldPos(end, S(away["id"]), S(home["id"]), S(away["abbr"]), S(home["abbr"]));
            if (!f.Known) return;
            card["field"] = f.ToDict();
            if (S(card["downDistanceText"]) == "") card["downDistanceText"] = S(Json.Get(end, "downDistanceText"));
            if (S(card["possession"]) == "")
            {
                string tid = S(Json.Get(end, "team", "id"));
                card["possession"] = tid == S(away["id"]) ? away["abbr"] : (tid == S(home["id"]) ? home["abbr"] : "");
            }
            return;
        }
    }

    // A completed pass as an arc from the line of scrimmage to where the play ended. Both spots are ESPN's own start/end positions;
    // ESPN gives no catch spot, so none is drawn or guessed. null for anything else, or when either spot is missing or unusable.
    public static Dictionary<string, object> PassArc(object play, string awayId, string homeId, string awayAbbr, string homeAbbr)
    {
        if (play == null) return null;
        string type = S(Json.Get(play, "type", "text"));
        bool td = type == "Passing Touchdown";
        if (type != "Pass Reception" && !td) return null;
        if (Json.Get(play, "isPenalty") is bool && (bool)Json.Get(play, "isPenalty")) return null;
        Field s = FieldPos(Json.Get(play, "start"), awayId, homeId, awayAbbr, homeAbbr);
        if (!s.Known || s.Dir == 0) return null;
        Field e = FieldPos(Json.Get(play, "end"), awayId, homeId, awayAbbr, homeAbbr);
        double endX;
        if (e.Known) endX = e.Ball;
        else if (td && Json.Get(play, "end", "yardsToEndzone") != null && Json.Num(Json.Get(play, "end", "yardsToEndzone")) == 0) endX = s.Dir == 1 ? 100 : 0;   // scored: the goal line it attacks
        else return null;
        if (endX < 0 || endX > 100 || Math.Abs(endX - s.Ball) < 1) return null;
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["id"] = S(Json.Get(play, "id")); d["startX"] = s.Ball; d["endX"] = endX; d["dir"] = s.Dir;
        return d;
    }
    // Newest play of a live game: lastPlayId always (so the page stays silent about old plays), lastPass only if that play is a completion.
    public static void FillLastPass(Dictionary<string, object> card, string summaryJson)
    {
        if (card == null || S(card["state"]) != "live") return;
        object root;
        try { root = Json.Parse(summaryJson); } catch { return; }
        List<object> plays = AllPlays(root);
        Dictionary<string, object> away = card["away"] as Dictionary<string, object>, home = card["home"] as Dictionary<string, object>;
        if (plays.Count == 0 || away == null || home == null) return;
        object last = plays[plays.Count - 1];
        card["lastPlayId"] = S(Json.Get(last, "id"));
        Dictionary<string, object> arc = PassArc(last, S(away["id"]), S(home["id"]), S(away["abbr"]), S(home["abbr"]));
        if (arc != null) card["lastPass"] = arc;
    }

    // Team stats and injury updates for the open Details panel, straight from ESPN's summary. Away/home come from the header.
    // Injuries: only updates ESPN stamped after kickoff, newest first (pre-game inactives, injured reserve and "Coach's Decision" are not news).
    // null when the summary has no teams.
    static readonly string[][] ExtraStats = new string[][] {
        new[] { "totalYards", "Total Yards" }, new[] { "netPassingYards", "Passing" }, new[] { "rushingYards", "Rushing" }, new[] { "firstDowns", "1st Downs" },
        new[] { "turnovers", "Turnovers" }, new[] { "totalPenaltiesYards", "Penalties" }, new[] { "thirdDownEff", "3rd Down" }, new[] { "fourthDownEff", "4th Down" },
        new[] { "redZoneAttempts", "Red Zone" }, new[] { "possessionTime", "Possession" } };
    public static Dictionary<string, object> GameExtra(string summaryJson)
    {
        object root;
        try { root = Json.Parse(summaryJson); } catch { return null; }
        if (!(root is IDictionary<string, object>)) return null;
        string awayId = "", homeId = "", awayAbbr = "", homeAbbr = "";
        string kickoff = S(Json.Get(root, "header", "competitions", 0, "date"));   // ESPN's "yyyy-MM-ddTHH:mmZ", same format as the injury times
        foreach (object c in Json.List(Json.Get(root, "header", "competitions", 0, "competitors")))
        {
            string ha = S(Json.Get(c, "homeAway")), id = S(Json.Get(c, "team", "id")), ab = S(Json.Get(c, "team", "abbreviation"));
            if (ha == "away") { awayId = id; awayAbbr = ab; } else if (ha == "home") { homeId = id; homeAbbr = ab; }
        }
        if (awayId == "" || homeId == "") return null;
        Dictionary<string, Dictionary<string, string>> vals = new Dictionary<string, Dictionary<string, string>>();
        foreach (object t in Json.List(Json.Get(root, "boxscore", "teams")))
        {
            Dictionary<string, string> m = new Dictionary<string, string>();
            foreach (object st in Json.List(Json.Get(t, "statistics"))) { string n = S(Json.Get(st, "name")); if (n != "" && !m.ContainsKey(n)) m[n] = S(Json.Get(st, "displayValue")); }
            vals[S(Json.Get(t, "team", "id"))] = m;
        }
        Dictionary<string, string> av, hv;
        if (!vals.TryGetValue(awayId, out av) || !vals.TryGetValue(homeId, out hv)) return null;
        List<object> rows = new List<object>();
        foreach (string[] k in ExtraStats)
        {
            string a, h;
            if (!av.TryGetValue(k[0], out a) || !hv.TryGetValue(k[0], out h)) continue;
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["key"] = k[0]; r["label"] = k[1]; r["away"] = a; r["home"] = h; rows.Add(r);
        }
        List<Dictionary<string, object>> inj = new List<Dictionary<string, object>>();
        foreach (object t in Json.List(Json.Get(root, "injuries")))
        {
            string tid = S(Json.Get(t, "team", "id")), side = tid == awayId ? "away" : (tid == homeId ? "home" : "");
            if (side == "") continue;
            foreach (object i in Json.List(Json.Get(t, "injuries")))
            {
                string fs = S(Json.Get(i, "details", "fantasyStatus", "abbreviation")), body = S(Json.Get(i, "details", "type"));
                string at = S(Json.Get(i, "date"));
                if (fs == "IR" || S(Json.Get(i, "type", "abbreviation")) == "IR" || body == "Coach's Decision" || body == "") continue;
                if (kickoff == "" || at == "" || string.CompareOrdinal(at, kickoff) < 0) continue;   // only updates stamped after kickoff: what happened during the game
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["team"] = side; d["abbr"] = side == "away" ? awayAbbr : homeAbbr; d["name"] = S(Json.Get(i, "athlete", "displayName")); d["pos"] = S(Json.Get(i, "athlete", "position", "abbreviation"));
                d["status"] = S(Json.Get(i, "status")); d["detail"] = body; d["at"] = at;
                inj.Add(d);
            }
        }
        inj.Sort(delegate (Dictionary<string, object> x, Dictionary<string, object> y)
        {
            return string.CompareOrdinal((string)y["at"], (string)x["at"]);
        });
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["away"] = new Dictionary<string, object> { { "id", awayId }, { "abbr", awayAbbr } };
        res["home"] = new Dictionary<string, object> { { "id", homeId }, { "abbr", homeAbbr } };
        res["stats"] = rows; res["injuries"] = new List<object>(inj.ConvertAll<object>(delegate (Dictionary<string, object> d) { return d; }).GetRange(0, Math.Min(10, inj.Count)));
        return res;
    }

    // ---------- summary -> detail for the expanded card ----------
    public static Dictionary<string, object> Detail(string summaryJson, List<LiveStarter> starters)
    {
        object root;
        try { root = Json.Parse(summaryJson); } catch { return null; }
        if (!(root is IDictionary<string, object>)) return null;
        if (starters == null) starters = new List<LiveStarter>();
        Dictionary<string, object> d = new Dictionary<string, object>();

        List<object> sc = new List<object>();
        List<object> raw = Json.List(Json.Get(root, "scoringPlays"));
        for (int i = 0; i < raw.Count; i++)
        {
            object x = raw[i];
            Dictionary<string, object> r = new Dictionary<string, object>();
            string full = S(Json.Get(x, "text"));
            r["id"] = S(Json.Get(x, "id")); r["period"] = (int)Json.Num(Json.Get(x, "period", "number")); r["clock"] = S(Json.Get(x, "clock", "displayValue"));
            r["team"] = S(Json.Get(x, "team", "abbreviation")); r["text"] = full; r["type"] = S(Json.Get(x, "type", "text"));
            r["scoringType"] = S(Json.Get(x, "scoringType", "displayName"));
            r["awayScore"] = (int)Json.Num(Json.Get(x, "awayScore")); r["homeScore"] = (int)Json.Num(Json.Get(x, "homeScore"));
            Match ym = Regex.Match(full, @"\s(\d+)\s+Yd\b", RegexOptions.IgnoreCase);
            r["yards"] = ym.Success ? int.Parse(ym.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            r["newest"] = i == raw.Count - 1;
            sc.Add(r);
        }
        d["scoring"] = sc;

        List<object> plays = AllPlays(root);
        List<object> shown = new List<object>();
        for (int i = Math.Max(0, plays.Count - 40); i < plays.Count; i++)
        {
            object p = plays[i];
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["id"] = S(Json.Get(p, "id")); r["period"] = (int)Json.Num(Json.Get(p, "period", "number")); r["clock"] = S(Json.Get(p, "clock", "displayValue"));
            r["type"] = S(Json.Get(p, "type", "text")); r["text"] = S(Json.Get(p, "text")); r["yards"] = (int)Json.Num(Json.Get(p, "statYardage"));
            r["scoring"] = Json.Get(p, "scoringPlay") is bool && (bool)Json.Get(p, "scoringPlay");
            r["turnover"] = Json.Get(p, "isTurnover") is bool && (bool)Json.Get(p, "isTurnover");
            shown.Add(r);
        }
        d["plays"] = shown;
        if (shown.Count > 0) d["lastPlay"] = shown[shown.Count - 1];

        Dictionary<string, object> stats = new Dictionary<string, object>();
        foreach (object team in Json.List(Json.Get(root, "boxscore", "players")))
            foreach (object group in Json.List(Json.Get(team, "statistics")))
                foreach (object a in Json.List(Json.Get(group, "athletes")))
                {
                    string aid = S(Json.Get(a, "athlete", "id"));
                    bool wanted = false;
                    foreach (LiveStarter s in starters) if (s.Id.ToString(CultureInfo.InvariantCulture) == aid) wanted = true;
                    if (!wanted) continue;
                    if (!stats.ContainsKey(aid)) stats[aid] = new List<object>();
                    Dictionary<string, object> line = new Dictionary<string, object>();
                    line["group"] = S(Json.Get(group, "name")); line["labels"] = Json.List(Json.Get(group, "labels")); line["stats"] = Json.List(Json.Get(a, "stats"));
                    ((List<object>)stats[aid]).Add(line);
                }
        d["stats"] = stats;
        return d;
    }
}

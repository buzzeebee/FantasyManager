using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Tests for Live.cs (Games tab engine). Real finished-game fixtures plus small synthetic games for cases real data cannot show.
static class LiveTests
{
    static int fails;
    static void Eq(object want, object got, string name)
    {
        if (!object.Equals(want, got)) { fails++; Console.WriteLine("FAIL " + name + ": want <" + want + "> got <" + got + ">"); }
    }
    static void Near(double want, double got, string name)
    {
        if (Math.Abs(want - got) > 0.001) { fails++; Console.WriteLine("FAIL " + name + ": want <" + want + "> got <" + got + ">"); }
    }

    static string Dir()
    {
        string d = AppDomain.CurrentDomain.BaseDirectory;
        string env = Environment.GetEnvironmentVariable("FF_FIXTURES");
        if (!string.IsNullOrEmpty(env)) return env;
        return d;
    }
    static string Fix(string name) { return File.ReadAllText(Path.Combine(Dir(), name), Encoding.UTF8); }

    static LiveStarter S(long id, string name, string pos, int team)
    {
        return new LiveStarter { Id = id, Name = name, Pos = pos, ProTeamId = team, Team = "T" + team, Actual = 5.5 };
    }

    static Dictionary<string, object> Obj(string json) { return (Dictionary<string, object>)Json.Parse(json.Replace("'", "\"")); }

    // ---- synthetic summary: KC (away, 12) @ LAR (home, 14) ----
    static string P(string id, string type, string text, int yards, bool scoring, bool turnover, bool penalty, string off, string def, string scoringType)
    {
        return "{'id':'" + id + "','type':{'id':'1','text':'" + type + "'},'text':'" + text.Replace("'", "") + "','awayScore':0,'homeScore':0,'period':{'number':2},'clock':{'displayValue':'8:36'},"
            + "'scoringPlay':" + (scoring ? "true" : "false") + ",'isTurnover':" + (turnover ? "true" : "false") + ",'isPenalty':" + (penalty ? "true" : "false") + ",'statYardage':" + yards
            + (scoringType != null ? ",'scoringType':{'name':'" + scoringType + "'}" : "")
            + ",'teamParticipants':[{'id':'" + off + "','type':'offense'},{'id':'" + def + "','type':'defense'}]}";
    }
    static string Sum(string plays, string scoring)
    {
        return ("{'header':{'competitions':[{'competitors':[{'homeAway':'home','team':{'id':'14','abbreviation':'LAR','displayName':'Los Angeles Rams','color':'003594'}},{'homeAway':'away','team':{'id':'12','abbreviation':'KC','displayName':'Kansas City Chiefs','color':'e31837'}}]}]},"
            + "'drives':{'previous':[{'plays':[" + plays + "]}]},'scoringPlays':[" + scoring + "]}").Replace("'", "\"");
    }
    static string Sc(string id, string text, string teamId, string stype)
    {
        return "{'id':'" + id + "','text':'" + text.Replace("'", "") + "','team':{'id':'" + teamId + "','abbreviation':'" + (teamId == "12" ? "KC" : "LAR") + "'},'scoringType':{'name':'" + stype + "'},'awayScore':7,'homeScore':0,'period':{'number':2},'clock':{'displayValue':'8:36'}}";
    }
    static LiveGameState Primed() { LiveGameState s = new LiveGameState(); s.Primed = true; return s; }
    static LiveEvent Ev(List<LiveEvent> l, string playId)
    {
        foreach (LiveEvent e in l) if (e.Id == playId) return e;
        return null;
    }

    public static int Run()
    {
        FieldTests();
        GamesTests();
        FixtureEventTests();
        FieldMarkTests();
        PassArcTests();
        GameExtraTests();
        SyntheticEventTests();
        PollingTests();
        PointsTests();
        DetailTests();
        StarterTests();
        SessionTests();
        return fails;
    }

    // ---------------- field position ----------------
    static Field F(string json) { return Live.FieldPos(Obj(json), "12", "14", "KC", "LAR"); }

    static void FieldTests()
    {
        Field f = F("{'possession':'12','possessionText':'KC 20','down':1,'distance':10}");
        Eq(true, f.Known, "field known"); Near(20, f.Ball, "away own 20"); Eq(1, f.Dir, "away drives right"); Near(30, f.FirstDown, "away first down line"); Eq(false, f.RedZone, "own 20 not red");

        f = F("{'possession':'14','possessionText':'LAR 20','down':2,'distance':6}");
        Near(80, f.Ball, "home own 20"); Eq(-1, f.Dir, "home drives left"); Near(74, f.FirstDown, "home first down line"); Eq(false, f.RedZone, "home own 20 not red");

        f = F("{'possession':'12','possessionText':'LAR 12','down':1,'distance':10}");
        Near(88, f.Ball, "away at opp 12"); Eq(true, f.RedZone, "opp 12 is red zone"); Near(98, f.FirstDown, "fd near goal"); Eq(false, f.GoalToGo, "12 yds with 10 to go is not goal-to-go");

        f = F("{'possession':'12','possessionText':'LAR 3','down':3,'distance':3}");
        Eq(true, f.GoalToGo, "goal to go"); Near(100, f.FirstDown, "goal-to-go line is the goal line"); Eq(3, f.YardsToEndzone, "yards to endzone 3");

        f = F("{'possession':'14','possessionText':'KC 4','down':1,'distance':4}");
        Near(4, f.Ball, "home at opp 4"); Eq(true, f.GoalToGo, "home goal to go"); Near(0, f.FirstDown, "home goal line is x=0"); Eq(true, f.RedZone, "home red zone");

        f = F("{'possession':'12','possessionText':'KC 1','down':1,'distance':10}");
        Near(1, f.Ball, "own goal line"); Near(11, f.FirstDown, "fd from own 1");

        f = F("{'possession':'12','possessionText':'50','down':1,'distance':10}");
        Near(50, f.Ball, "midfield"); Near(60, f.FirstDown, "midfield fd");

        f = F("{'possession':'12','possessionText':'KC 50','down':1,'distance':10}");
        Near(50, f.Ball, "KC 50 is midfield");

        f = F("{'possession':'14','yardsToEndzone':35,'down':1,'distance':10}");
        Eq(true, f.Known, "fallback yards-to-endzone"); Near(35, f.Ball, "home with 35 to go sits at x=35"); Eq(-1, f.Dir, "fallback dir");
        f = F("{'possession':'12','yardsToEndzone':35,'down':1,'distance':10}");
        Near(65, f.Ball, "away with 35 to go sits at x=65");

        f = F("{'possession':'12','yardsToEndzone':20,'distance':10}"); Eq(true, f.RedZone, "red zone starts at 20 yards");
        f = F("{'possession':'12','yardsToEndzone':21,'distance':10}"); Eq(false, f.RedZone, "21 yards is not red zone");

        f = F("{'possession':'12','down':1,'distance':10}");
        Eq(false, f.Known, "missing yard line is unknown, no guess");
        f = Live.FieldPos(null, "12", "14", "KC", "LAR"); Eq(false, f.Known, "null situation");
        f = F("{'possession':'99','possessionText':'KC 20'}"); Eq(true, f.Known, "unknown possession still gives ball"); Eq(0, f.Dir, "no direction when possession unknown"); Near(-1, f.FirstDown, "no first-down line without direction");

        // real play 'end' shape (verified in real JSON): possessionText + team.id, no 'possession'
        f = F("{'down':1,'distance':10,'yardLine':24,'yardsToEndzone':24,'possessionText':'LAR 24','team':{'id':'12'}}");
        Near(76, f.Ball, "play-end shape: KC at LAR 24"); Eq(1, f.Dir, "play-end shape dir");
    }

    // ---------------- game cards ----------------
    static string Board(string state, string name, int period, string clock, string situation)
    {
        return ("{'week':{'number':14},'events':[{'id':'9001','shortName':'KC @ LAR','date':'2026-12-13T18:00Z','status':{'period':" + period + ",'displayClock':'" + clock + "','type':{'name':'" + name + "','state':'" + state + "','detail':'x','shortDetail':'Q3 4:21'}},"
            + "'competitions':[{'id':'9001','status':{'period':" + period + "},'competitors':["
            + "{'homeAway':'home','score':'14','team':{'id':'14','abbreviation':'LAR','displayName':'Los Angeles Rams','color':'003594','alternateColor':'ffa300','logo':'l.png'},'linescores':[{'value':7,'period':1},{'value':7,'period':2}]},"
            + "{'homeAway':'away','score':'17','team':{'id':'12','abbreviation':'KC','displayName':'Kansas City Chiefs','color':'e31837','alternateColor':'ffb612','logo':'k.png'}}]"
            + (situation != null ? ",'situation':" + situation : "") + "}]}]}").Replace("'", "\"");
    }

    static void GamesTests()
    {
        List<LiveStarter> kc = new List<LiveStarter> { S(1, "Kenneth Walker III", "RB", 12) };
        string sit = "{'down':2,'distance':6,'possession':'14','possessionText':'KC 38','isRedZone':false,'downDistanceText':'2nd & 6 at KC 38','lastPlay':{'text':'P.Mahomes sacked'}}";
        List<Dictionary<string, object>> g = Live.Games(Board("in", "STATUS_IN_PROGRESS", 3, "4:21", sit), kc);
        Eq(1, g.Count, "one game with a starter");
        Dictionary<string, object> c = g[0];
        Eq("live", c["state"], "live state"); Eq("9001", c["id"], "game id");
        Eq("KC", Json.Get(c, "away", "abbr"), "away abbr"); Eq("LAR", Json.Get(c, "home", "abbr"), "home abbr");
        Eq(17, Convert.ToInt32(Json.Get(c, "away", "score")), "away score"); Eq(14, Convert.ToInt32(Json.Get(c, "home", "score")), "home score");
        Eq("4:21", c["clock"], "clock"); Eq(3, Convert.ToInt32(c["period"]), "period");
        Eq("LAR", c["possession"], "possession abbr"); Eq("2nd & 6 at KC 38", c["downDistanceText"], "down text");
        Eq("P.Mahomes sacked", c["lastPlay"], "scoreboard last play");
        Eq(true, Convert.ToBoolean(Json.Get(c, "field", "known")), "field is known");
        Near(38, Json.Num(Json.Get(c, "field", "ball")), "ball at KC 38 -> x=38");
        Eq(1, ((List<Dictionary<string, object>>)c["starters"]).Count, "starter on card");
        Eq(2, ((List<object>)Json.Get(c, "home", "lines")).Count, "linescores");

        // halftime / delay is still live
        Eq("live", Live.Games(Board("in", "STATUS_HALFTIME", 2, "0:00", null), kc)[0]["state"], "halftime counts as live");
        // upcoming and final
        Eq("upcoming", Live.Games(Board("pre", "STATUS_SCHEDULED", 0, "0:00", null), kc)[0]["state"], "upcoming");
        Eq("final", Live.Games(Board("post", "STATUS_FINAL", 4, "0:00", null), kc)[0]["state"], "final");
        Eq(false, Json.Get(Live.Games(Board("pre", "STATUS_SCHEDULED", 0, "0:00", null), kc)[0], "field") != null && Convert.ToBoolean(Json.Get(Live.Games(Board("pre", "STATUS_SCHEDULED", 0, "0:00", null), kc)[0], "field", "known")), "no field before kickoff");

        // no starters / bye / unmapped / missing info = no card, no crash
        Eq(0, Live.Games(Board("in", "x", 3, "1:00", null), new List<LiveStarter>()).Count, "no starters -> no cards");
        Eq(0, Live.Games(Board("in", "x", 3, "1:00", null), new List<LiveStarter> { S(2, "Bye Guy", "WR", 6) }).Count, "starter whose team has no game (bye) -> no card");
        Eq(0, Live.Games(Board("in", "x", 3, "1:00", null), new List<LiveStarter> { S(3, "No Team", "WR", 0) }).Count, "starter without team -> no card");
        Eq(0, Live.Games(Board("in", "x", 3, "1:00", null), null).Count, "null starters");
        // games without my starters are "others" (the All games view): never both lists, scoreboard facts only
        Eq(1, Live.Others(Board("in", "x", 3, "1:00", null), new List<LiveStarter>()).Count, "no starters -> the game is an other");
        Eq(1, Live.Others(Board("in", "x", 3, "1:00", null), null).Count, "null starters -> other");
        Eq(0, Live.Others(Board("in", "x", 3, "1:00", null), kc).Count, "my game is not an other");
        Eq(0, ((System.Collections.IList)Live.Others(Board("in", "x", 3, "1:00", null), new List<LiveStarter>())[0]["starters"]).Count, "other has no starters");
        Eq(null, Live.Games("not json", kc), "garbage scoreboard = null (error state)");
        Eq(null, Live.Games("{\"nothing\":1}", kc), "scoreboard without events = null (error state)");

        // several starters, DST and K in one game; two games
        List<LiveStarter> many = new List<LiveStarter> { S(1, "Kenneth Walker III", "RB", 12), S(4, "Harrison Butker", "K", 12), S(-16014, "Rams D/ST", "D/ST", 0), S(5, "Other", "WR", 14) };
        Dictionary<string, object> m = Live.Games(Board("in", "x", 3, "4:21", null), many)[0];
        Eq(4, ((List<Dictionary<string, object>>)m["starters"]).Count, "all four starters (DST mapped by id) on one card");
        Eq("D/ST", ((List<Dictionary<string, object>>)m["starters"])[2]["pos"], "pos kept");

        // real finished scoreboard
        string real = Fix("live-scoreboard-final.json");
        List<Dictionary<string, object>> rg = Live.Games(real, new List<LiveStarter> { S(4567048, "Kenneth Walker III", "RB", 12), S(9, "Det guy", "WR", 8) });
        Eq(2, rg.Count, "real scoreboard: KC and DET games");
        Eq("final", rg[0]["state"], "real final");
        Eq("KC", Json.Get(rg.First(x => (string)x["id"] == "401873096"), "away", "abbr"), "real away abbr");
        Eq(17, Convert.ToInt32(Json.Get(rg.First(x => (string)x["id"] == "401873096"), "away", "score")), "real score");
        Eq(4, ((List<object>)Json.Get(rg.First(x => (string)x["id"] == "401873096"), "home", "lines")).Count, "real linescores x4");

        // ordering: live, then upcoming, then final
        string two = ("{'events':[" + EventJson("a", "post", 12) + "," + EventJson("b", "pre", 14) + "," + EventJson("c", "in", 12) + "]}").Replace("'", "\"");
        List<Dictionary<string, object>> o = Live.Games(two, new List<LiveStarter> { S(1, "A", "RB", 12), S(2, "B", "RB", 14) });
        Eq("c", o[0]["id"], "live first"); Eq("b", o[1]["id"], "upcoming second"); Eq("a", o[2]["id"], "final last");
        Eq(true, Live.AnyLive(o), "AnyLive");
        Eq(false, Live.AnyLive(Live.Games(Board("post", "x", 4, "0:00", null), kc)), "final is not live");
        Eq(false, Live.AnyLive(null), "AnyLive null");
    }
    static string EventJson(string id, string state, int home)
    {
        int away = home == 12 ? 14 : 12;
        return "{'id':'" + id + "','date':'2026-12-13T18:00Z','status':{'period':1,'displayClock':'1:00','type':{'name':'x','state':'" + state + "'}},'competitions':[{'competitors':["
            + "{'homeAway':'home','score':'0','team':{'id':'" + home + "','abbreviation':'H" + home + "'}},{'homeAway':'away','score':'0','team':{'id':'" + away + "','abbreviation':'A" + away + "'}}]}]}";
    }

    // ---------------- events from real finished game ----------------
    // Field marks: every confirmed TD or FG from ESPN's own marker (any team), never extra points or 2-point tries.
    static void FieldMarkTests()
    {
        string sum = Fix("live-summary-final.json");
        List<LiveStarter> none = new List<LiveStarter>();
        LiveGameState first = Primed();
        Eq(0, Live.NewEvents(first, sum, none).FindAll(delegate (LiveEvent e) { return e.Type == "fieldmark"; }).Count, "fieldmark: kept out of the fantasy event list");
        List<LiveEvent> marks = first.NewMarks;
        Eq(6, marks.Count, "fieldmark: 4 field goals + 2 touchdowns, nothing else");
        Eq(4, marks.FindAll(delegate (LiveEvent e) { return e.Kind == "fg"; }).Count, "fieldmark: four FG");
        Eq(2, marks.FindAll(delegate (LiveEvent e) { return e.Kind == "td"; }).Count, "fieldmark: two TD");
        LiveEvent fg = marks.Find(delegate (LiveEvent e) { return e.Id == "4018730961124"; });
        Eq("fg", fg == null ? null : fg.Kind, "fieldmark: Tucker FG kind"); Eq(49, fg == null ? 0 : fg.Yards, "fieldmark: FG yardage is ESPN's 49"); Eq("12", fg == null ? null : fg.TeamId, "fieldmark: FG team id (scoring team from scoringPlays)");
        LiveEvent td = marks.Find(delegate (LiveEvent e) { return e.Kind == "td" && e.Yards == 16; });
        Eq(true, td != null, "fieldmark: 16-yard pass TD found (extra point on the same play adds no second mark)");
        // same play never marks twice
        LiveGameState st = Primed(); Live.NewEvents(st, sum, none);
        Live.NewEvents(st, sum, none); Eq(0, st.NewMarks.Count, "fieldmark: no replay");
        // a scoring play that vanishes from the feed clears its mark
        string gone = sum.Replace("4018730961124", "9999999999999");
        Live.NewEvents(st, gone, none);
        LiveEvent rev = st.NewMarks.Find(delegate (LiveEvent e) { return e.Type == "reversed" && e.Id == "4018730961124"; });
        Eq(true, rev != null, "fieldmark: vanished FG gives a reversed event for that play id");
        // first look at a game is silent
        Eq(0, Live.NewEvents(new LiveGameState(), sum, none).Count, "fieldmark: first poll silent");
    }

    // Pass arc: a completed pass drawn from where the ball was snapped to where the play ended. Both spots are ESPN's own; no catch spot is invented.
    static void PassArcTests()
    {
        object root = Json.Parse(Fix("live-summary-final.json"));
        Func<string, object> play = delegate (string id) { foreach (object pl in Live.AllPlays(root)) if (Json.Str(Json.Get(pl, "id")) == id) return pl; return null; };
        Func<string, Dictionary<string, object>> arc = delegate (string id) { return Live.PassArc(play(id), "12", "14", "KC", "LAR"); };
        Dictionary<string, object> a = arc("40187309664");   // KC (away) 29 -> KC 47
        Eq(true, a != null, "arc: completion gives an arc");
        Near(29, a == null ? -1 : (double)a["startX"], "arc: away start"); Near(47, a == null ? -1 : (double)a["endX"], "arc: away end"); Eq(1, a == null ? 0 : (int)a["dir"], "arc: away drives right");
        a = arc("401873096345");   // LAR (home) at KC 48 -> KC 37
        Near(48, a == null ? -1 : (double)a["startX"], "arc: home start"); Near(37, a == null ? -1 : (double)a["endX"], "arc: home end"); Eq(-1, a == null ? 0 : (int)a["dir"], "arc: home drives left");
        a = arc("4018730961346");  // passing TD: ends in the end zone
        Near(16, a == null ? -1 : (double)a["startX"], "arc: TD start"); Near(0, a == null ? -1 : (double)a["endX"], "arc: TD ends at the goal line the home team attacks");
        foreach (object pl in Live.AllPlays(root))
        {
            string t = Json.Str(Json.Get(pl, "type", "text"));
            if (t == "Pass Incompletion" || t == "Pass Interception Return" || t == "Rush" || t == "Sack" || t == "Punt")
                if (Live.PassArc(pl, "12", "14", "KC", "LAR") != null) { Eq("no arc", t, "arc: only completions get one (" + Json.Str(Json.Get(pl, "id")) + ")"); break; }
        }
        object pen = Json.Parse("{\"id\":\"1\",\"type\":{\"text\":\"Pass Reception\"},\"isPenalty\":true,\"start\":{\"possessionText\":\"KC 29\",\"team\":{\"id\":\"12\"}},\"end\":{\"possessionText\":\"KC 47\",\"team\":{\"id\":\"12\"}}}");
        Eq(true, Live.PassArc(pen, "12", "14", "KC", "LAR") == null, "arc: penalty play gets none");
        object noEnd = Json.Parse("{\"id\":\"2\",\"type\":{\"text\":\"Pass Reception\"},\"start\":{\"possessionText\":\"KC 29\",\"team\":{\"id\":\"12\"}},\"end\":{\"team\":{\"id\":\"12\"}}}");
        Eq(true, Live.PassArc(noEnd, "12", "14", "KC", "LAR") == null, "arc: missing end spot gets none (never guessed)");
        // card: newest play only; id reported even when it is not a pass so the page can stay silent on old plays
        Dictionary<string, object> card = new Dictionary<string, object> { { "state", "live" }, { "away", new Dictionary<string, object> { { "id", "12" }, { "abbr", "KC" } } }, { "home", new Dictionary<string, object> { { "id", "14" }, { "abbr", "LAR" } } } };
        Live.FillLastPass(card, Fix("live-summary-final.json"));
        Eq(true, card.ContainsKey("lastPlayId"), "arc: card carries lastPlayId");
    }

    // Team stats and injuries for the Details panel (real ESPN summary, trimmed). Away/home order comes from the header, not from list order.
    static void GameExtraTests()
    {
        Dictionary<string, object> x = Live.GameExtra(Fix("live-extra-sample.json"));
        Eq(true, x != null, "extra: parses");
        List<object> rows = x == null ? new List<object>() : (List<object>)x["stats"];
        Eq("totalYards", rows.Count > 0 ? (string)((Dictionary<string, object>)rows[0])["key"] : null, "extra: Total Yards leads");
        Dictionary<string, object> ty = (Dictionary<string, object>)rows[0];
        Eq("324", (string)ty["away"], "extra: MIN (away) total yards"); Eq("178", (string)ty["home"], "extra: NE (home) total yards"); Eq("Total Yards", (string)ty["label"], "extra: label");
        List<string> keys = new List<string>(); foreach (object r in rows) keys.Add((string)((Dictionary<string, object>)r)["key"]);
        foreach (string k in new[] { "turnovers", "firstDowns", "totalPenaltiesYards", "thirdDownEff", "fourthDownEff", "redZoneAttempts", "possessionTime" }) Eq(true, keys.Contains(k), "extra: has " + k);
        Dictionary<string, object> away = (Dictionary<string, object>)x["away"], home = (Dictionary<string, object>)x["home"];
        Eq("MIN", (string)away["abbr"], "extra: away abbr"); Eq("NE", (string)home["abbr"], "extra: home abbr");
        List<object> inj = (List<object>)x["injuries"];
        Eq(3, inj.Count, "extra: only updates stamped after kickoff (01:15Z); pre-game inactives, IR and coach's decisions are left out");
        Dictionary<string, object> first = (Dictionary<string, object>)inj[0];
        Eq("Marcus Jones", (string)first["name"], "extra: newest in-game update first"); Eq("home", (string)first["team"], "extra: injury team side"); Eq("NE", (string)first["abbr"], "extra: injury team abbr");
        Eq("Questionable", (string)first["status"], "extra: status"); Eq("Chest", (string)first["detail"], "extra: body part"); Eq("CB", (string)first["pos"], "extra: position");
        Dictionary<string, object> second = (Dictionary<string, object>)inj[1];
        Eq("Gavin Bartholomew", (string)second["name"], "extra: second"); Eq("away", (string)second["team"], "extra: away side"); Eq("Out", (string)second["status"], "extra: out");
        Eq("Caleb Lomu", (string)((Dictionary<string, object>)inj[2])["name"], "extra: third");
        foreach (object o in inj) Eq(false, ((string)((Dictionary<string, object>)o)["name"]).StartsWith("Drake"), "extra: pre-game inactive Drake Maye is not shown");
        Dictionary<string, object> noKick = Live.GameExtra(Fix("live-extra-sample.json").Replace("2026-12-11T01:15Z", ""));
        Eq(0, noKick == null ? -1 : ((List<object>)noKick["injuries"]).Count, "extra: without a kickoff time nothing can be called 'during the game'");
        Eq(true, Live.GameExtra("{not json") == null, "extra: bad json gives null");
        Eq(true, Live.GameExtra("{}") == null, "extra: empty summary gives null");
    }

    static void FixtureEventTests()
    {
        string sum = Fix("live-summary-final.json");
        List<LiveStarter> mine = new List<LiveStarter>
        {
            S(4567048, "Kenneth Walker III", "RB", 12), S(3139477, "Patrick Mahomes", "QB", 12), S(9001, "Justin Tucker", "K", 12), S(-16014, "Rams D/ST", "D/ST", 14), S(9002, "Matthew Stafford", "QB", 14)
        };
        // first poll is silent, but everything is marked seen
        LiveGameState st = new LiveGameState();
        List<LiveEvent> silent = Live.NewEvents(st, sum, mine);
        Eq(0, silent.Count, "first poll is silent");
        Eq(true, st.Primed, "state primed");
        Eq(true, st.Seen.Count > 150, "all plays marked seen");
        Eq(0, Live.NewEvents(st, sum, mine).Count, "second poll with nothing new fires nothing");

        // as if the game just happened: primed, nothing seen
        LiveGameState p = Primed();
        List<LiveEvent> ev = Live.NewEvents(p, sum, mine);
        Eq(true, ev != null && ev.Count > 5, "real game produces events");

        LiveEvent walker = Ev(ev, "4018730963451");
        Eq("touchdown", walker == null ? null : walker.Type, "walker rush TD is a touchdown");
        Eq(true, walker != null && walker.Mine, "walker TD is mine");
        Eq("Kenneth Walker III", walker == null ? null : walker.Player, "scorer full name from scoring list");
        Eq(4567048L, walker == null ? -1L : walker.PlayerId, "scorer id");
        Eq("KC", walker == null ? null : walker.TeamAbbr, "TD team");
        Has(walker == null ? "" : walker.Text, "TOUCHDOWN", "actual ESPN play text kept");

        LiveEvent klare = Ev(ev, "4018730961346");
        Eq("touchdown", klare == null ? null : klare.Type, "Klare TD");
        Eq("Max Klare", klare == null ? null : klare.Player, "scorer");
        Eq("Matthew Stafford", klare == null ? null : klare.Player2, "passer");
        Eq(true, klare != null && klare.Mine, "starter passer makes it mine");
        Eq(9002L, klare == null ? -1L : klare.Player2Id, "passer id");
        Eq(16, klare == null ? -1 : klare.Yards, "TD yards parsed from the real scoring text");

        // same game, I have no Rams QB: not mine, but still reported as an 'other' touchdown
        LiveGameState p2 = Primed();
        List<LiveEvent> ev2 = Live.NewEvents(p2, sum, new List<LiveStarter> { S(4567048, "Kenneth Walker III", "RB", 12) });
        LiveEvent klare2 = Ev(ev2, "4018730961346");
        Eq(true, klare2 != null && !klare2.Mine, "other team's TD is not mine");
        Eq("touchdown", klare2 == null ? null : klare2.Type, "but still a touchdown event");

        // interception: Mahomes (mine) threw it, Rams DST (mine) took it away
        LiveEvent pick = Ev(ev, "401873096689");
        Eq("turnover", pick == null ? null : pick.Type, "interception is a turnover");
        Eq("interception", pick == null ? null : pick.Kind, "interception kind");
        Eq(true, pick != null && pick.Mine, "involves my QB / DST");
        List<LiveEvent> evKc = Live.NewEvents(Primed(), sum, new List<LiveStarter> { S(-16012, "Chiefs D/ST", "D/ST", 12) });
        Eq(false, Ev(evKc, "401873096689").Mine, "KC D/ST threw the pick: not a takeaway for them");

        // starter kicker field goal -> big-play treatment; no kicker starter -> no event
        LiveEvent fg = Ev(ev, "4018730961124");
        Eq("bigplay", fg == null ? null : fg.Type, "starter kicker FG is a big play"); Eq("fieldgoal", fg == null ? null : fg.Kind, "fg kind"); Eq(true, fg != null && fg.Mine, "fg mine");
        Eq(null, Ev(ev2, "4018730961124"), "field goal by a non-starter is not an event");

        // 20+ yard reception by J.Downs
        LiveEvent big = Ev(Live.NewEvents(Primed(), sum, new List<LiveStarter> { S(77, "Josh Downs", "WR", 12) }), "");
        List<LiveEvent> evD = Live.NewEvents(Primed(), sum, new List<LiveStarter> { S(77, "Josh Downs", "WR", 12) });
        LiveEvent dl = evD.FirstOrDefault(e => e.Type == "bigplay" && e.Text.Contains("J.Downs") && e.Yards == 27);
        Eq(true, dl != null && dl.Mine, "27-yard catch by my WR is my big play");
        Eq(27, dl == null ? 0 : dl.Yards, "yards");
        LiveEvent dl2 = ev2.FirstOrDefault(e => e.Type == "bigplay" && e.Text.Contains("J.Downs") && e.Yards == 27);
        Eq(true, dl2 != null && !dl2.Mine, "same catch without him as a starter is an other-big-play");

        // penalties never count; every big play has 20+ yards
        Eq(true, ev.All(e => e.Type != "bigplay" || e.Kind == "fieldgoal" || e.Yards >= 20), "big plays are 20+ yards");
        Eq(0, ev.Count(e => e.Text != null && e.Text.StartsWith("PENALTY")), "no penalty events");
        // one event per play
        Eq(ev.Count, ev.Select(e => e.Id).Distinct().Count(), "one event per play");
    }
    static void Has(string s, string part, string name) { if (s == null || s.IndexOf(part, StringComparison.Ordinal) < 0) { fails++; Console.WriteLine("FAIL " + name + ": <" + s + "> lacks <" + part + ">"); } }

    // ---------------- synthetic events ----------------
    static void SyntheticEventTests()
    {
        List<LiveStarter> ws = new List<LiveStarter> { S(1, "Kenneth Walker III", "RB", 12) };
        // TD that is also 40 yards: touchdown only
        string td40 = Sum(P("1", "Rushing Touchdown", "K.Walker left end for 40 yards, TOUCHDOWN.", 40, true, false, false, "12", "14", "touchdown"), Sc("1", "Kenneth Walker III 40 Yd Rush (Kick)", "12", "touchdown"));
        List<LiveEvent> e = Live.NewEvents(Primed(), td40, ws);
        Eq(1, e.Count, "40-yard TD yields one event"); Eq("touchdown", e[0].Type, "touchdown beats big play"); Eq(true, e[0].Mine, "mine");

        // penalty with big yardage is not a big play
        string pen = Sum(P("2", "Penalty", "PENALTY on LAR, Defensive Pass Interference, 25 yards", 25, false, false, true, "12", "14", null), "");
        Eq(0, Live.NewEvents(Primed(), pen, ws).Count, "penalty yardage never counts");

        // turnover vs big play priority: a fumble on a long rush counts as a turnover
        string fum = Sum(P("3", "Rush", "K.Walker up the middle for 22 yards. FUMBLES, RECOVERED by LAR-A.Donald", 22, false, true, false, "12", "14", null), "");
        List<LiveEvent> ef = Live.NewEvents(Primed(), fum, ws);
        Eq(1, ef.Count, "one event"); Eq("turnover", ef[0].Type, "turnover beats big play"); Eq("fumble", ef[0].Kind, "fumble kind"); Eq(true, ef[0].Mine, "my RB fumbled");

        // TD by a starter's passer only
        List<LiveStarter> qb = new List<LiveStarter> { S(2, "Patrick Mahomes", "QB", 12) };
        string pass = Sum(P("4", "Passing Touchdown", "P.Mahomes pass short right to R.Rice for 9 yards, TOUCHDOWN.", 9, true, false, false, "12", "14", "touchdown"), Sc("4", "Rashee Rice 9 Yd pass from Patrick Mahomes (Kick)", "12", "touchdown"));
        List<LiveEvent> ep = Live.NewEvents(Primed(), pass, qb);
        Eq(true, ep[0].Mine, "my QB threw the TD"); Eq("Rashee Rice", ep[0].Player, "scorer named"); Eq("Patrick Mahomes", ep[0].Player2, "passer named");
        // both mine -> one event naming both
        List<LiveEvent> eb = Live.NewEvents(Primed(), pass, new List<LiveStarter> { S(2, "Patrick Mahomes", "QB", 12), S(3, "Rashee Rice", "WR", 12) });
        Eq(1, eb.Count, "passer + scorer both mine = one event"); Eq(3L, eb[0].PlayerId, "scorer id first"); Eq(2L, eb[0].Player2Id, "passer id second");
        // same name on the OTHER team must not be credited
        Eq(false, Live.NewEvents(Primed(), pass, new List<LiveStarter> { S(9, "Rashee Rice", "WR", 14) })[0].Mine, "name match requires the scoring team");

        // D/ST touchdown (pick six) credited to the DST starter
        string six = Sum(P("5", "Interception Return Touchdown", "P.Mahomes pass deep left INTERCEPTED by Q.Lake for 40 yards, TOUCHDOWN.", 40, true, true, false, "12", "14", "touchdown"), Sc("5", "Quentin Lake 40 Yd Interception Return (Kick)", "14", "touchdown"));
        List<LiveEvent> es = Live.NewEvents(Primed(), six, new List<LiveStarter> { S(-16014, "Rams D/ST", "D/ST", 14) });
        Eq("touchdown", es[0].Type, "pick six is a touchdown"); Eq(true, es[0].Mine, "DST starter gets it"); Eq(true, es[0].Dst, "flagged DST");
        Eq(false, Live.NewEvents(Primed(), six, new List<LiveStarter> { S(-16012, "Chiefs D/ST", "D/ST", 12) })[0].Mine, "the other DST does not");

        // ambiguity: two of my starters match the same token -> no guessed credit
        string amb = Sum(P("6", "Rush", "J.Smith up the middle for 25 yards", 25, false, false, false, "12", "14", null), "");
        List<LiveEvent> ea = Live.NewEvents(Primed(), amb, new List<LiveStarter> { S(1, "John Smith", "RB", 12), S(2, "Jack Smith", "RB", 12) });
        Eq(false, ea[0].Mine, "ambiguous token is never credited");

        // missing participant info: still safe
        string noPart = Sum(P("7", "Rush", "K.Walker for 30 yards", 30, false, false, false, "12", "14", null).Replace("'teamParticipants'", "'x'").Replace("\"teamParticipants\"", "\"x\""), "");
        Eq(1, Live.NewEvents(Primed(), noPart, ws).Count, "missing participants tolerated");

        // duplicate: same play twice
        LiveGameState d = Primed();
        Eq(1, Live.NewEvents(d, td40, ws).Count, "first sight fires");
        Eq(0, Live.NewEvents(d, td40, ws).Count, "same play never fires twice");
        // a later poll adds a new play: only the new one fires
        string both = Sum(P("1", "Rushing Touchdown", "K.Walker left end for 40 yards, TOUCHDOWN.", 40, true, false, false, "12", "14", "touchdown") + "," + P("8", "Pass Reception", "P.Mahomes pass to J.Downs for 33 yards", 33, false, false, false, "12", "14", null), Sc("1", "Kenneth Walker III 40 Yd Rush (Kick)", "12", "touchdown"));
        List<LiveEvent> en = Live.NewEvents(d, both, ws);
        Eq(1, en.Count, "only the new play fires"); Eq("8", en[0].Id, "new play id");

        // reversal: celebrated TD vanishes from the feed -> one 'reversed' event, never re-celebrated
        LiveGameState r = Primed();
        Live.NewEvents(r, td40, ws);
        string gone = Sum(P("9", "Rush", "K.Walker for 2 yards", 2, false, false, false, "12", "14", null), "");
        List<LiveEvent> rv = Live.NewEvents(r, gone, ws);
        Eq(1, rv.Count(x => x.Type == "reversed"), "vanished TD reported as reversed once");
        Eq("1", rv.First(x => x.Type == "reversed").Id, "reversal references the original play");
        Eq(true, rv.First(x => x.Type == "reversed").Mine, "reversal keeps mine flag");
        Eq(0, Live.NewEvents(r, gone, ws).Count, "reversal not repeated");
        Eq(0, Live.NewEvents(r, td40, ws).Count, "a reversed play that returns is not re-celebrated");
        // reversal flagged in text
        LiveGameState r2 = Primed();
        Live.NewEvents(r2, td40, ws);
        string flagged = Sum(P("1", "Rushing Touchdown", "K.Walker left end for 40 yards, TOUCHDOWN. PENALTY on KC, Holding, NO PLAY.", 40, true, false, false, "12", "14", "touchdown"), "");
        Eq(1, Live.NewEvents(r2, flagged, ws).Count(x => x.Type == "reversed"), "text saying NO PLAY reverses the play");
        // a never-celebrated play that disappears is silent
        LiveGameState r3 = Primed();
        Eq(0, Live.NewEvents(r3, gone, ws).Count, "no reversal for plays never celebrated");

        // garbage / empty
        Eq(null, Live.NewEvents(Primed(), "nope", ws), "unparseable summary = null (error state)");
        Eq(0, Live.NewEvents(Primed(), "{\"header\":{}}", ws).Count, "no drives yet = nothing, no crash");
        Eq(0, Live.NewEvents(Primed(), td40, new List<LiveStarter>()).Count(x => x.Mine), "no starters = nothing is mine");
        Eq(0, Live.NewEvents(Primed(), td40, null).Count(x => x.Mine), "null starters ok");
        // live game: drives.current is used
        string cur = ("{'header':{'competitions':[{'competitors':[{'homeAway':'home','team':{'id':'14','abbreviation':'LAR'}},{'homeAway':'away','team':{'id':'12','abbreviation':'KC'}}]}]},'drives':{'previous':[],'current':{'plays':[" + P("20", "Rush", "K.Walker for 31 yards", 31, false, false, false, "12", "14", null) + "]}}}").Replace("'", "\"");
        Eq(1, Live.NewEvents(Primed(), cur, ws).Count, "drives.current plays are read");
    }

    // ---------------- polling ----------------
    static void PollingTests()
    {
        List<LiveStarter> kc = new List<LiveStarter> { S(1, "A", "RB", 12) };
        List<Dictionary<string, object>> live = Live.Games(Board("in", "x", 3, "4:21", null), kc);
        List<Dictionary<string, object>> up = Live.Games(Board("pre", "x", 0, "0:00", null), kc);
        List<Dictionary<string, object>> fin = Live.Games(Board("post", "x", 4, "0:00", null), kc);
        Eq(5, Live.NextInterval(live, false, false), "live = 5 s");
        Eq(60, Live.NextInterval(up, false, false), "upcoming = 60 s");
        Eq(60, Live.NextInterval(fin, false, false), "final = 60 s");
        Eq(60, Live.NextInterval(null, false, false), "no data yet = 60 s");
        Eq(15, Live.NextInterval(live, true, false), "error = 15 s");
        Eq(15, Live.NextInterval(live, false, true), "slow = 15 s");
        Eq(5, Live.NextInterval(live, false, false), "recovers to 5 s");
        Eq(true, Live.IsSlow(4500), "4.5 s is slow"); Eq(false, Live.IsSlow(900), "0.9 s is not slow");
        DateTime t = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
        Eq(false, Live.IsDelayed(t, t.AddSeconds(30)), "30 s is not delayed");
        Eq(true, Live.IsDelayed(t, t.AddSeconds(31)), "31 s is delayed");
        Eq(false, Live.IsDelayed(t, t.AddSeconds(5)), "5 s fine");
        Eq(false, Live.MayRefreshEarly(t, t.AddSeconds(14)), "early refresh limited to once per 15 s");
        Eq(true, Live.MayRefreshEarly(t, t.AddSeconds(15)), "early refresh allowed at 15 s");
        // sidebar ! needs live AND fresh
        Eq(true, Live.ShowBang(live, false), "bang when live and fresh");
        Eq(false, Live.ShowBang(live, true), "no bang when data is delayed");
        Eq(false, Live.ShowBang(up, false), "no bang for upcoming");
        Eq(false, Live.ShowBang(fin, false), "no bang for final");
        Eq(false, Live.ShowBang(null, false), "no bang without data");
    }

    // ---------------- fantasy points follow-up ----------------
    static void PointsTests()
    {
        DateTime t = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
        PointsWatch w = new PointsWatch();
        w.Add(7, 10.5, t);
        w.Add(7, 99, t.AddSeconds(2));   // second add keeps the original baseline
        Dictionary<long, double> same = new Dictionary<long, double> { { 7, 10.5 } };
        Eq(0, w.Update(same, t.AddSeconds(30)).Count, "no change = no delta");
        Dictionary<long, double> up = new Dictionary<long, double> { { 7, 16.54 } };
        List<KeyValuePair<long, double>> d = w.Update(up, t.AddSeconds(60));
        Eq(1, d.Count, "delta reported"); Eq(7L, d[0].Key, "who"); Near(6.04, d[0].Value, "real new minus real old, nothing invented");
        Eq(0, w.Update(up, t.AddSeconds(61)).Count, "reported once");
        PointsWatch w2 = new PointsWatch();
        w2.Add(8, 3.0, t);
        Eq(0, w2.Update(new Dictionary<long, double> { { 8, 3.0 } }, t.AddSeconds(91)).Count, "gives up after 90 s without increase");
        Eq(0, w2.Update(new Dictionary<long, double> { { 8, 9.0 } }, t.AddSeconds(100)).Count, "expired watch does not report a late delta");
        Eq(false, w2.Watching(8), "expired removed");
        PointsWatch w3 = new PointsWatch();
        w3.Add(9, 5.0, t);
        Eq(0, w3.Update(new Dictionary<long, double>(), t.AddSeconds(10)).Count, "player missing from refresh = nothing");
        Eq(true, w3.Watching(9), "still watching");
        PointsWatch w4 = new PointsWatch();
        w4.Add(10, 5.0, t);
        Eq(0, w4.Update(new Dictionary<long, double> { { 10, 4.0 } }, t.AddSeconds(20)).Count, "decrease (stat correction) is not a bonus");
    }

    // ---------------- detail (scoring history, last play, stats) ----------------
    static void DetailTests()
    {
        string sum = Fix("live-summary-final.json");
        List<LiveStarter> mine = new List<LiveStarter> { S(4567048, "Kenneth Walker III", "RB", 12), S(3139477, "Patrick Mahomes", "QB", 12) };
        Dictionary<string, object> d = Live.Detail(sum, mine);
        Eq(true, d != null, "detail parsed");
        List<object> sc = (List<object>)d["scoring"];
        Eq(6, sc.Count, "six scoring plays in the real game");
        Eq("KC", Json.Get(sc[0], "team"), "first scoring team");
        Eq(2, Convert.ToInt32(Json.Get(sc[0], "period")), "period");
        Eq(3, Convert.ToInt32(Json.Get(sc[0], "awayScore")), "score after first FG");
        Eq(49, Convert.ToInt32(Json.Get(sc[0], "yards")), "yards parsed from 'Justin Tucker 49 Yd Field Goal'");
        Eq("Field Goal Good", Json.Get(sc[0], "type"), "type name");
        Eq(true, Convert.ToBoolean(Json.Get(sc[5], "newest")), "newest is flagged"); Eq(false, Convert.ToBoolean(Json.Get(sc[0], "newest")), "older not flagged");
        Eq("KC", Json.Get(d, "lastPlay", "team") ?? "KC", "last play present");
        Eq(true, Json.Str(Json.Get(d, "lastPlay", "text")).Length > 5, "last play text is ESPN's own");
        List<object> plays = (List<object>)d["plays"];
        Eq(true, plays.Count > 10 && plays.Count <= 40, "play list capped at 40");
        Dictionary<string, object> stats = (Dictionary<string, object>)d["stats"];
        Eq(true, stats.ContainsKey("3139477"), "boxscore stats found by athlete id");
        List<object> sl = (List<object>)stats["3139477"];
        Eq(true, sl.Count > 0 && Json.Str(Json.Get(sl[0], "group")) != "", "stat group");
        Eq(false, stats.ContainsKey("999"), "no stats invented for unknown ids");
        Eq(null, Live.Detail("junk", mine), "bad json -> null");
    }

    // ---------------- roster -> starters ----------------
    static void StarterTests()
    {
        string roster = ("[{'id':1,'name':'Kenneth Walker III','pos':'RB','team':'KC','proTeamId':12,'slot':'RB','actual':12.3,'headshot':'h.png','bye':false},"
            + "{'id':2,'name':'Bench Guy','pos':'WR','team':'KC','proTeamId':12,'slot':'BENCH','actual':3.0,'bye':false},"
            + "{'id':3,'name':'Hurt Guy','pos':'WR','team':'KC','proTeamId':12,'slot':'IR','actual':null,'bye':false},"
            + "{'id':-16014,'name':'Rams D/ST','pos':'D/ST','team':'LAR','proTeamId':14,'slot':'D/ST','actual':null,'bye':false},"
            + "{'id':4,'name':'Flex Guy','pos':'RB','team':'DET','proTeamId':8,'slot':'FLEX','actual':0,'bye':true},"
            + "{'name':'No Id','pos':'QB','slot':'QB'}]").Replace("'", "\"");
        List<LiveStarter> s = Live.StartersFrom(Json.Parse(roster));
        Eq(3, s.Count, "starters only: bench, IR and rows without an id dropped (bye starters stay, they just get no card)");
        Eq(1L, s[0].Id, "id"); Eq("Kenneth Walker III", s[0].Name, "name"); Eq(12, s[0].ProTeamId, "team id"); Near(12.3, s[0].Actual, "actual"); Eq("h.png", s[0].Headshot, "headshot");
        Eq("D/ST", s[1].Pos, "dst kept"); Eq(false, s[1].HasActual, "no number from ESPN = HasActual false (card shows a dash)"); Eq(true, s[0].HasActual, "number present");
        Eq(0, Live.StartersFrom(null).Count, "null roster"); Eq(0, Live.StartersFrom("junk").Count, "non-list roster");
    }

    // ---------------- one poll cycle (LiveSession) ----------------
    static string PE(string id, string endText, string team)
    {   // a plain play carrying an 'end' situation, like real ESPN plays
        return "{'id':'" + id + "','type':{'text':'Rush'},'text':'K.Walker up the middle for 4 yards.','scoringPlay':false,'isTurnover':false,'isPenalty':false,'statYardage':4,'period':{'number':2},'clock':{'displayValue':'5:00'},"
            + "'teamParticipants':[{'id':'12','type':'offense'},{'id':'14','type':'defense'}],'end':{'down':2,'distance':6,'yardsToEndzone':38,'downDistanceText':'2nd & 6 at " + endText + "','possessionText':'" + endText + "','team':{'id':'" + team + "'}}}";
    }

    static void SessionTests()
    {
        DateTime t0 = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
        List<LiveStarter> mine = new List<LiveStarter> { new LiveStarter { Id = 1, Name = "Kenneth Walker III", Pos = "RB", Team = "KC", ProTeamId = 12, Actual = 10.0, HasActual = true } };
        string live = Board("in", "STATUS_IN_PROGRESS", 2, "5:00", null);
        string tdSum = Sum(P("1", "Rushing Touchdown", "K.Walker left end for 12 yards, TOUCHDOWN.", 12, true, false, false, "12", "14", "touchdown"), Sc("1", "Kenneth Walker III 12 Yd Rush (Kick)", "12", "touchdown"));
        string emptySum = Sum("", "");
        int calls = 0;
        Func<string, string> fetchEmpty = delegate (string id) { calls++; return emptySum; };
        Func<string, string> fetchTd = delegate (string id) { calls++; return tdSum; };

        // first cycle is silent, game shows, message shape is right
        LiveSession s = new LiveSession(t0);
        Dictionary<string, object> m = s.Run(live, 300, fetchEmpty, mine, t0, 1000, null);
        Eq("live", m["type"], "message type"); Eq(1, ((List<Dictionary<string, object>>)m["games"]).Count, "one game"); Eq(0, ((List<object>)m["events"]).Count, "first cycle silent");
        Eq(false, (bool)m["delayed"], "fresh"); Eq(null, m["error"], "no error"); Eq(false, (bool)m["simulated"], "never simulated"); Eq(5, s.NextSeconds, "5 s while live"); Eq(true, s.AnyLive, "AnyLive");
        Eq(1000L, m["fantasyUpdated"], "fantasy timestamp passed through");
        // my touchdown arrives: one event, early refresh wanted, watch started
        m = s.Run(live, 300, fetchTd, mine, t0.AddSeconds(5), 1000, null);
        List<object> ev = (List<object>)m["events"];
        Eq(1, ev.Count, "touchdown event"); Eq("touchdown", Json.Get(ev[0], "type"), "type"); Eq(true, Convert.ToBoolean(Json.Get(ev[0], "mine")), "mine"); Eq("9001", Json.Get(ev[0], "gameId"), "game id attached");
        Eq(true, s.EarlyRefreshWanted, "early fantasy refresh requested"); Eq(true, s.Watch.Watching(1), "watching walker's points");
        Eq(1, ((List<object>)Json.Get(((List<Dictionary<string, object>>)m["games"])[0], "scoring")).Count, "scoring detail attached to the card");
        // same summary again: nothing new
        Eq(0, ((List<object>)s.Run(live, 300, fetchTd, mine, t0.AddSeconds(10), 1000, null)["events"]).Count, "no duplicate");
        // refresh arrives with a higher total: real delta, nothing invented
        m = s.Run(live, 300, fetchTd, mine, t0.AddSeconds(15), 2000, new Dictionary<long, double> { { 1, 16.04 } });
        List<object> dl = (List<object>)m["deltas"]; Eq(1, dl.Count, "delta reported"); Near(6.04, Json.Num(Json.Get(dl[0], "delta")), "real new minus real old");
        Eq(2000L, m["fantasyUpdated"], "timestamp updated");

        // failures: last data kept, error text, 15 s, delayed only after 30 s, recovery
        s = new LiveSession(t0);
        s.Run(live, 300, fetchEmpty, mine, t0, 0, null);
        m = s.Run(null, 0, fetchEmpty, mine, t0.AddSeconds(10), 0, null);
        Eq(1, ((List<Dictionary<string, object>>)m["games"]).Count, "last known games kept on failure"); Has((string)m["error"], "Could not reach", "error text"); Eq(false, (bool)m["delayed"], "10 s of trouble is not delayed yet"); Eq(15, s.NextSeconds, "15 s after an error");
        m = s.Run(null, 0, fetchEmpty, mine, t0.AddSeconds(31), 0, null);
        Eq(true, (bool)m["delayed"], "delayed after 30 s"); Eq(15, s.NextSeconds, "still 15 s");
        m = s.Run("{not json", 10, fetchEmpty, mine, t0.AddSeconds(36), 0, null);
        Has((string)m["error"], "did not look as expected", "malformed scoreboard is an error state, not blanks"); Eq(1, ((List<Dictionary<string, object>>)m["games"]).Count, "still keeps last data");
        // reconnect after being delayed: whatever happened meanwhile does not celebrate
        m = s.Run(live, 300, fetchTd, mine, t0.AddSeconds(41), 0, null);
        Eq(0, ((List<object>)m["events"]).Count, "reconnect is silent"); Eq(false, (bool)m["delayed"], "fresh again"); Eq(5, s.NextSeconds, "back to 5 s");
        // slow response
        m = s.Run(live, 5200, fetchEmpty, mine, t0.AddSeconds(46), 0, null); Eq(15, s.NextSeconds, "slow response backs off to 15 s");
        s.Run(live, 400, fetchEmpty, mine, t0.AddSeconds(61), 0, null); Eq(5, s.NextSeconds, "recovers to 5 s");

        // sleep/wake: a long gap re-primes silently
        s = new LiveSession(t0);
        s.Run(live, 300, fetchEmpty, mine, t0, 0, null);
        m = s.Run(live, 300, fetchTd, mine, t0.AddSeconds(400), 0, null);
        Eq(0, ((List<object>)m["events"]).Count, "after sleep the plays that happened meanwhile do not celebrate");

        // summary failure never crashes and keeps the scoreboard facts
        s = new LiveSession(t0);
        m = s.Run(live, 300, delegate (string id) { throw new Exception("boom"); }, mine, t0, 0, null);
        Eq(1, ((List<Dictionary<string, object>>)m["games"]).Count, "card present even if the summary request failed");
        m = s.Run(live, 300, delegate (string id) { return "garbage"; }, mine, t0.AddSeconds(5), 0, null);
        Eq(1, ((List<Dictionary<string, object>>)m["games"]).Count, "card present when the summary is malformed");

        // finished game: summary fetched once, then never again
        s = new LiveSession(t0);
        calls = 0;
        string real = Fix("live-scoreboard-final.json"), realSum = Fix("live-summary-final.json");
        List<LiveStarter> wk = new List<LiveStarter> { new LiveStarter { Id = 4567048, Name = "Kenneth Walker III", Pos = "RB", Team = "KC", ProTeamId = 12 } };
        m = s.Run(real, 300, delegate (string id) { calls++; return realSum; }, wk, t0, 0, null);
        Eq(1, calls, "final game summary fetched once"); Eq(0, ((List<object>)m["events"]).Count, "finished game never celebrates");
        Eq(6, ((List<object>)Json.Get(((List<Dictionary<string, object>>)m["games"])[0], "scoring")).Count, "final card has its scoring history");
        m = s.Run(real, 300, delegate (string id) { calls++; return realSum; }, wk, t0.AddSeconds(60), 0, null);
        Eq(1, calls, "final game is not polled again"); Eq(6, ((List<object>)Json.Get(((List<Dictionary<string, object>>)m["games"])[0], "scoring")).Count, "cached detail still attached");
        Eq(60, s.NextSeconds, "nothing live = 60 s");

        // field fallback from the last play when the scoreboard has no situation
        string fsum = ("{'header':{'competitions':[{'competitors':[{'homeAway':'home','team':{'id':'14','abbreviation':'LAR'}},{'homeAway':'away','team':{'id':'12','abbreviation':'KC'}}]}]},'drives':{'previous':[{'plays':[" + PE("a", "KC 30", "12") + "," + PE("b", "LAR 38", "12") + "]}]}}").Replace("'", "\"");
        s = new LiveSession(t0);
        m = s.Run(live, 300, delegate (string id) { return fsum; }, mine, t0, 0, null);
        Dictionary<string, object> card = ((List<Dictionary<string, object>>)m["games"])[0];
        Eq(true, Convert.ToBoolean(Json.Get(card, "field", "known")), "field filled from the last play");
        Near(62, Json.Num(Json.Get(card, "field", "ball")), "LAR 38 is x=62"); Eq("KC", card["possession"], "possession from play end"); Eq("2nd & 6 at LAR 38", card["downDistanceText"], "down text from play end");
        // scoreboard field wins when it has one
        string withSit = Board("in", "x", 2, "5:00", "{'possession':'12','possessionText':'KC 20','down':1,'distance':10}");
        card = ((List<Dictionary<string, object>>)new LiveSession(t0).Run(withSit, 300, delegate (string id) { return fsum; }, mine, t0, 0, null)["games"])[0];
        Near(20, Json.Num(Json.Get(card, "field", "ball")), "scoreboard situation is preferred");
    }
}

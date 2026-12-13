using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Console harness for the logic files. Run: tests\run-tests.ps1
class Tests
{
    static int fails;
    static void Eq(object want, object got, string name)
    {
        if (!object.Equals(want, got)) { fails++; Console.WriteLine("FAIL " + name + ": want <" + want + "> got <" + got + ">"); }
    }
    static void Has(string s, string part, string name) { if (s == null || s.IndexOf(part, StringComparison.Ordinal) < 0) { fails++; Console.WriteLine("FAIL " + name + ": <" + s + "> lacks <" + part + ">"); } }
    static void Not(string s, string part, string name) { if (s != null && s.IndexOf(part, StringComparison.Ordinal) >= 0) { fails++; Console.WriteLine("FAIL " + name + ": <" + s + "> has <" + part + ">"); } }

    static int Main()
    {
        Task1();
        Task2();
        Task3();
        Task4();
        Task5();
        Stage2();
        Stage3();
        Stage5();
        Stage6();
        Stage7();
        Stage8();
        Stage9();
        PopupSettingsTests();
        Stage10();
        fails += LiveTests.Run();
        fails += TiersTests.Run();
        fails += UpdaterTests.Run();
        if (fails == 0) Console.WriteLine("ALL PASSED");
        return fails;
    }

    const string LeagueJson = @"{
 ""status"":{""currentMatchupPeriod"":14},
 ""settings"":{""rosterSettings"":{""lineupSlotCounts"":{""0"":1,""2"":2,""4"":2,""6"":1,""23"":1,""16"":1,""17"":1,""20"":6,""21"":1,""3"":0}}},
 ""teams"":[
  {""id"":4,""roster"":{""entries"":[
    {""playerPoolEntry"":{""player"":{""fullName"":""Player A"",""defaultPositionId"":3,""proTeamId"":2,""injuryStatus"":""ACTIVE"",
       ""ownership"":{""percentOwned"":99.5,""percentStarted"":90.25},
       ""stats"":[{""scoringPeriodId"":14,""statSourceId"":1,""statSplitTypeId"":1,""appliedTotal"":12.3},
                  {""scoringPeriodId"":14,""statSourceId"":0,""statSplitTypeId"":1,""appliedTotal"":0},
                  {""scoringPeriodId"":13,""statSourceId"":1,""statSplitTypeId"":1,""appliedTotal"":99}]}}},
    {""playerPoolEntry"":{""player"":{""fullName"":""Byer B"",""defaultPositionId"":2,""proTeamId"":8,""injuryStatus"":""QUESTIONABLE"",
       ""ownership"":{""percentOwned"":80,""percentStarted"":70},""stats"":[]}}}]}},
  {""id"":7,""roster"":{""entries"":[
    {""playerPoolEntry"":{""player"":{""fullName"":""Opp X"",""defaultPositionId"":1,""proTeamId"":15,""injuryStatus"":""ACTIVE"",
       ""ownership"":{""percentOwned"":100,""percentStarted"":99},
       ""stats"":[{""scoringPeriodId"":14,""statSourceId"":1,""statSplitTypeId"":1,""appliedTotal"":20.5}]}}}]}}],
 ""schedule"":[{""matchupPeriodId"":13,""home"":{""teamId"":4},""away"":{""teamId"":9}},
               {""matchupPeriodId"":14,""home"":{""teamId"":7},""away"":{""teamId"":4}}]
}";
    const string FreeAgentJson = @"{""players"":[{""player"":{""fullName"":""Player C"",""defaultPositionId"":4,""proTeamId"":12,
       ""injuryStatus"":""ACTIVE"",""ownership"":{""percentOwned"":12.5,""percentStarted"":3},
       ""stats"":[{""scoringPeriodId"":14,""statSourceId"":1,""statSplitTypeId"":1,""appliedTotal"":9.9}]}}]}";

    static string J(string s) { return s.Replace("'", "\""); }

    const string SnapLeague = @"{
 'seasonId':2026,'status':{'currentMatchupPeriod':14,'finalScoringPeriod':17},
 'settings':{'name':'Test League','size':2},
 'members':[{'id':'{M1}','displayName':'ownerone','firstName':'Ann','lastName':'One'},{'id':'{M2}','displayName':'ownertwo','firstName':'','lastName':''}],
 'teams':[
  {'id':1,'name':'Alpha','abbrev':'ALP','logo':'https://x/a.svg','primaryOwner':'{M1}','playoffSeed':2,'points':300.5,
   'record':{'overall':{'wins':8,'losses':5,'ties':0,'pointsFor':300.5,'pointsAgainst':280.25,'percentage':0.615,'streakType':'WIN','streakLength':3}},
   'roster':{'entries':[
    {'playerId':111,'lineupSlotId':4,'injuryStatus':'NORMAL','playerPoolEntry':{'ratings':{'0':{'positionalRanking':24,'totalRanking':73}},
      'player':{'id':111,'fullName':'Player A','defaultPositionId':3,'proTeamId':2,'jersey':'6','injuryStatus':'ACTIVE','seasonOutlook':'Good.',
        'ownership':{'percentOwned':97.5,'percentStarted':80,'percentChange':0.37,'averageDraftPosition':170},
        'stats':[{'seasonId':2026,'scoringPeriodId':14,'statSourceId':1,'statSplitTypeId':1,'appliedTotal':17.5},
                 {'seasonId':2026,'scoringPeriodId':13,'statSourceId':0,'statSplitTypeId':1,'appliedTotal':16.0}]}}},
    {'playerId':222,'lineupSlotId':20,'injuryStatus':null,'playerPoolEntry':{'player':{'id':222,'fullName':'Player B','defaultPositionId':2,'proTeamId':8,'stats':[]}}},
    {'playerId':333,'lineupSlotId':21,'injuryStatus':'OUT','playerPoolEntry':{'player':{'id':333,'fullName':'Player C','defaultPositionId':1,'proTeamId':15,'injuryStatus':'OUT','stats':[]}}}]}},
  {'id':2,'name':'Beta','abbrev':'BET','logo':'','primaryOwner':'{M2}','playoffSeed':1,
   'record':{'overall':{'wins':9,'losses':4,'ties':0,'pointsFor':320,'pointsAgainst':290,'percentage':0.692,'streakType':'LOSS','streakLength':1}},
   'roster':{'entries':[{'playerId':444,'lineupSlotId':0,'playerPoolEntry':{'player':{'id':444,'fullName':'Opp Q','defaultPositionId':1,'proTeamId':15,'stats':[]}}}]}}],
 'schedule':[{'matchupPeriodId':13,'winner':'HOME','home':{'teamId':1,'totalPoints':100.5},'away':{'teamId':2,'totalPoints':90}},
             {'matchupPeriodId':14,'winner':'UNDECIDED','home':{'teamId':2,'totalPoints':0},'away':{'teamId':1,'totalPoints':0}}]
}";
    const string SnapPro = @"{'settings':{'proTeams':[
 {'id':0,'abbrev':'FA','byeWeek':0,'name':'Free Agent','location':'','proGamesByScoringPeriod':{}},
 {'id':2,'abbrev':'BUF','location':'Buffalo','name':'Bills','byeWeek':12,'proGamesByScoringPeriod':{'14':[{'homeProTeamId':2,'awayProTeamId':15,'date':1797000000000}]}},
 {'id':15,'abbrev':'MIA','location':'Miami','name':'Dolphins','byeWeek':6,'proGamesByScoringPeriod':{'14':[{'homeProTeamId':2,'awayProTeamId':15,'date':1797000000000}]}},
 {'id':8,'abbrev':'DET','location':'Detroit','name':'Lions','byeWeek':14,'proGamesByScoringPeriod':{}}]}}";

    static void Stage2()
    {
        object snap = Json.Parse(Json.Serialize(Snapshot.Build(J(SnapLeague), J(SnapPro), 1)));
        Eq("Test League", Json.Str(Json.Get(snap, "league", "name")), "league name"); Eq(14.0, Json.Num(Json.Get(snap, "league", "week")), "league week");
        Eq(2026.0, Json.Num(Json.Get(snap, "league", "season")), "season"); Eq(17.0, Json.Num(Json.Get(snap, "league", "finalWeek")), "final week"); Eq(2.0, Json.Num(Json.Get(snap, "league", "size")), "size");
        Eq(1.0, Json.Num(Json.Get(snap, "myTeamId")), "my team id"); Eq(2.0, Json.Num(Json.Get(snap, "opponentTeamId")), "opponent team id");
        Eq(2, Json.List(Json.Get(snap, "teams")).Count, "two teams");
        Eq("Alpha", Json.Str(Json.Get(snap, "teams", 0, "name")), "team name"); Eq("Ann One", Json.Str(Json.Get(snap, "teams", 0, "owner")), "owner full name");
        Eq("ownertwo", Json.Str(Json.Get(snap, "teams", 1, "owner")), "owner falls back to display name");
        Eq(8.0, Json.Num(Json.Get(snap, "teams", 0, "wins")), "wins"); Eq(5.0, Json.Num(Json.Get(snap, "teams", 0, "losses")), "losses");
        Eq(300.5, Json.Num(Json.Get(snap, "teams", 0, "pf")), "points for"); Eq(280.25, Json.Num(Json.Get(snap, "teams", 0, "pa")), "points against");
        Eq("W3", Json.Str(Json.Get(snap, "teams", 0, "streak")), "streak win"); Eq("L1", Json.Str(Json.Get(snap, "teams", 1, "streak")), "streak loss");
        Eq(2.0, Json.Num(Json.Get(snap, "teams", 0, "rank")), "rank from ESPN seed"); Eq("https://x/a.svg", Json.Str(Json.Get(snap, "teams", 0, "logo")), "logo");
        Eq(2, Json.List(Json.Get(snap, "schedule")).Count, "schedule entries"); Eq(13.0, Json.Num(Json.Get(snap, "schedule", 0, "week")), "schedule week");
        Eq("HOME", Json.Str(Json.Get(snap, "schedule", 0, "winner")), "winner"); Eq(100.5, Json.Num(Json.Get(snap, "schedule", 0, "home", "points")), "home points");
        Eq(2.0, Json.Num(Json.Get(snap, "schedule", 1, "home", "teamId")), "home team id");

        Eq(3, Json.List(Json.Get(snap, "roster")).Count, "roster count");
        object a = Json.Get(snap, "roster", 0);
        Eq("Player A", Json.Str(Json.Get(a, "name")), "player name"); Eq("WR", Json.Str(Json.Get(a, "pos")), "pos"); Eq("BUF", Json.Str(Json.Get(a, "team")), "team");
        Eq("WR", Json.Str(Json.Get(a, "slot")), "slot"); Eq(17.5, Json.Num(Json.Get(a, "projected")), "projected"); Eq(null, Json.Get(a, "actual"), "no actual for current week is null");
        Eq(97.5, Json.Num(Json.Get(a, "owned")), "owned"); Eq(80.0, Json.Num(Json.Get(a, "started")), "started"); Eq(0.37, Json.Num(Json.Get(a, "ownedChange")), "owned change");
        Eq(170.0, Json.Num(Json.Get(a, "adp")), "adp"); Eq(24.0, Json.Num(Json.Get(a, "posRank")), "pos rank"); Eq(73.0, Json.Num(Json.Get(a, "overallRank")), "overall rank");
        Eq("MIA", Json.Str(Json.Get(a, "opp", "abbr")), "opponent"); Eq(true, Json.Get(a, "opp", "home"), "home game"); Eq(1797000000000.0, Json.Num(Json.Get(a, "opp", "date")), "kickoff");
        Eq("Good.", Json.Str(Json.Get(a, "outlook")), "outlook"); Eq("ACTIVE", Json.Str(Json.Get(a, "injury")), "row-level NORMAL is ignored, the player status is used"); Has(Json.Str(Json.Get(a, "headshot")), "/111.png", "headshot url");
        object b = Json.Get(snap, "roster", 1);
        Eq("BENCH", Json.Str(Json.Get(b, "slot")), "bench slot"); Eq(null, Json.Get(b, "opp"), "bye week has no opponent"); Eq(true, Json.Get(b, "bye"), "bye flag"); Eq("", Json.Str(Json.Get(b, "injury")), "null injury is empty"); Eq(null, Json.Get(b, "projected"), "no projection is null");
        object c = Json.Get(snap, "roster", 2);
        Eq("IR", Json.Str(Json.Get(c, "slot")), "IR slot"); Eq("OUT", Json.Str(Json.Get(c, "injury")), "injury status"); Eq("QB", Json.Str(Json.Get(c, "pos")), "QB");
        Eq(1, Json.List(Json.Get(snap, "opponentRoster")).Count, "opponent roster"); Eq("Opp Q", Json.Str(Json.Get(snap, "opponentRoster", 0, "name")), "opponent player");
        Eq(12.0, Json.Num(Json.Get(snap, "proTeams", "BUF", "bye")), "bye week"); Eq("Buffalo", Json.Str(Json.Get(snap, "proTeams", "BUF", "location")), "pro location");
        Eq("MIA", Json.Str(Json.Get(snap, "proTeams", "BUF", "games", 0, "opp")), "pro game opponent"); Eq(true, Json.Get(snap, "proTeams", "BUF", "games", 0, "home"), "pro game home");
        Eq(false, Json.Get(snap, "proTeams", "MIA", "games", 0, "home"), "away game"); Eq(null, Json.Get(snap, "proTeams", "FA"), "free agent pseudo-team excluded");
        Eq(null, Json.Get(Json.Parse(Json.Serialize(Snapshot.Build(J(SnapLeague), J(SnapPro), 99))), "roster", 0), "unknown team gives empty roster");
        Eq(0, Json.List(Json.Get(Json.Parse(Json.Serialize(Snapshot.Build("{}", "{}", 1))), "teams")).Count, "empty json does not throw");

        Command cmd = Commands.Parse("{\"cmd\":\"refresh\"}");
        Eq("refresh", cmd == null ? null : cmd.Name, "refresh parses");
        Eq(null, Commands.Parse("{\"cmd\":\"formatDisk\"}"), "unknown command rejected"); Eq(null, Commands.Parse("garbage"), "invalid json rejected"); Eq(null, Commands.Parse("{}"), "missing cmd rejected"); Eq(null, Commands.Parse(null), "null rejected");
        cmd = Commands.Parse("{\"cmd\":\"saveSettings\",\"leagueUrl\":\"https://fantasy.espn.com/football/team?leagueId=1&teamId=2\",\"year\":2026}");
        Eq(2026, cmd == null ? 0 : cmd.Year, "save settings year"); Has(cmd == null ? null : cmd.Text, "leagueId=1", "save settings url");
        Eq(null, Commands.Parse("{\"cmd\":\"saveSettings\",\"leagueUrl\":\"x\",\"year\":1800}"), "year out of range rejected");
        Eq(null, Commands.Parse("{\"cmd\":\"saveSettings\",\"leagueUrl\":" + Json.Serialize(new string('x', 600)) + ",\"year\":2026}"), "overlong url rejected");
        cmd = Commands.Parse("{\"cmd\":\"search\",\"q\":\"Josh Allen\",\"reqId\":\"r7\"}");
        Eq("Josh Allen", cmd == null ? null : cmd.Text, "search query"); Eq("r7", cmd == null ? null : cmd.ReqId, "request id kept");
        Eq(null, Commands.Parse("{\"cmd\":\"search\",\"q\":\"\"}"), "empty query rejected"); Eq(null, Commands.Parse("{\"cmd\":\"search\",\"q\":" + Json.Serialize(new string('a', 81)) + "}"), "long query rejected");
        cmd = Commands.Parse("{\"cmd\":\"playerCard\",\"id\":-16021,\"reqId\":\"r8\"}");
        Eq(-16021L, cmd == null ? 0L : cmd.Id, "player id kept, negative allowed"); Eq(null, Commands.Parse("{\"cmd\":\"playerCard\",\"id\":\"abc\"}"), "non numeric id rejected");
        cmd = Commands.Parse("{\"cmd\":\"openLink\",\"url\":\"https://example.com/a\"}");
        Eq("https://example.com/a", cmd == null ? null : cmd.Text, "https link ok");
        Eq(null, Commands.Parse("{\"cmd\":\"openLink\",\"url\":\"javascript:alert(1)\"}"), "javascript link rejected"); Eq(null, Commands.Parse("{\"cmd\":\"openLink\",\"url\":\"file:///c:/x\"}"), "file link rejected");
        Eq(null, Commands.Parse("{\"cmd\":\"refresh\",\"reqId\":" + Json.Serialize(new string('r', 60)) + "}"), "overlong request id rejected");
    }

    static AppSettings Ready() { return new AppSettings { LeagueId = 1, TeamId = 4, Year = 2026, EspnS2 = "s2", Swid = "{sw}" }; }

    static string RunBriefing(AppSettings s, string dir, List<string> progress, out string seen, Func<AppSettings, LeagueData> league, Func<int, int, List<Game>> games, Func<IList<string>, Dictionary<string, List<string>>> news)
    {
        seen = null;
        Briefing.GetLeague = league ?? (x => SampleLeague());
        Briefing.GetGames = games ?? ((y, w) => new List<Game> { new Game { Home = "BUF", Away = "MIA", KickoffUtc = DateTime.UtcNow } });
        Briefing.GetWeather = g => new WeatherInfo { Dome = true };
        Briefing.GetNews = news ?? (n => { Dictionary<string, List<string>> r = new Dictionary<string, List<string>>(); foreach (string x in n) r[x] = new List<string>(); return r; });
        string t = Briefing.Run(s, m => progress.Add(m), dir);
        seen = t;
        return t;
    }

    static BriefException Throws(Action a)
    {
        try { a(); } catch (BriefException e) { return e; } catch (Exception e) { fails++; Console.WriteLine("FAIL wrong exception type " + e.GetType().Name); return null; }
        fails++; Console.WriteLine("FAIL expected BriefException, none thrown"); return null;
    }

    static void Task5()
    {
        string w = Instructions.Wrap("PACKET TEXT");
        Has(w, "PACKET TEXT", "packet included"); Has(w, "MY DATA", "data marker");
        Eq(true, w.IndexOf(Instructions.Prompt, StringComparison.Ordinal) == 0 && w.IndexOf("PACKET TEXT", StringComparison.Ordinal) > Instructions.Prompt.Length, "instructions first, data after");
        foreach (string s in new string[] { "PPR", "BYE", "OUT", "explain", "Sources unavailable", "LINEUP SLOTS" }) Has(Instructions.Prompt, s, "prompt has " + s);

        string dir = Path.Combine(Path.GetTempPath(), "fa_brief_test_" + Guid.NewGuid().ToString("N"));
        List<string> prog = new List<string>(); string seen;
        string text = RunBriefing(Ready(), dir, prog, out seen, null, null, null);
        Has(text, Instructions.Prompt, "output starts with the instructions"); Has(text, "WEEK 14", "output has the data");
        string[] files = Directory.GetFiles(dir, "*.txt");
        Eq(1, files.Length, "one file saved"); Eq(text, File.ReadAllText(files[0]), "file content");
        Eq(DateTime.Now.ToString("yyyy-MM-dd") + ".txt", Path.GetFileName(files[0]), "file name is date");
        Has(seen, "BUF: dome", "weather in output"); Has(seen, "MIA: dome", "away team weather too");
        Eq(4, prog.Count, "four progress phases"); Has(prog[0], "ESPN", "first phase");

        Func<int, int, List<Game>> boomGames = (y, g) => { throw new InvalidOperationException("down"); };
        Func<IList<string>, Dictionary<string, List<string>>> boomNews = n => { throw new InvalidOperationException("down"); };
        prog.Clear(); text = RunBriefing(Ready(), dir, prog, out seen, null, boomGames, boomNews);
        string tail = seen.Substring(seen.IndexOf("UNAVAILABLE SOURCES", StringComparison.Ordinal));
        Has(tail, "weather", "weather listed"); Has(tail, "news", "news listed");
        RunBriefing(Ready(), dir, prog, out seen, null, (y, g) => new List<Game>(), null);
        Has(seen, "UNAVAILABLE SOURCES\nweather", "empty scoreboard counts as weather failure");

        string dir2 = Path.Combine(Path.GetTempPath(), "fa_brief_test_" + Guid.NewGuid().ToString("N"));
        BriefException e = Throws(() => RunBriefing(Ready(), dir2, prog, out seen, x => { throw new BriefException("ESPN boom"); }, null, null));
        Eq("ESPN boom", e == null ? null : e.Message, "BriefException passes through");
        e = Throws(() => RunBriefing(Ready(), dir2, prog, out seen, x => { throw new InvalidOperationException("odd"); }, null, null));
        Has(e == null ? null : e.Message, "ESPN", "other ESPN errors become BriefException");
        Eq(false, Directory.Exists(dir2) && Directory.GetFiles(dir2).Length > 0, "no file written when ESPN fails");
        e = Throws(() => RunBriefing(new AppSettings(), dir2, prog, out seen, null, null, null));
        Has(e == null ? null : e.Message, "Sign in", "incomplete settings");
        try { Directory.Delete(dir, true); } catch { }
    }

    static Player P(string name, string team, string pos, double proj, string inj, bool bye)
    {
        return new Player { Name = name, ProTeam = team, Position = pos, Projected = proj, InjuryStatus = inj, OnBye = bye, PercentOwned = 55.5, PercentStarted = 40 };
    }

    static LeagueData SampleLeague()
    {
        LeagueData d = new LeagueData { Week = 14 };
        d.LineupSlots.Add(new KeyValuePair<string, int>("QB", 1)); d.LineupSlots.Add(new KeyValuePair<string, int>("RB", 2));
        d.Roster.Add(P("Player A", "BUF", "WR", 12.34, "ACTIVE", false)); d.Roster.Add(P("Player B", "DET", "RB", 8, "ACTIVE", false));
        d.OpponentRoster.Add(P("Opp X", "MIA", "QB", 20, "ACTIVE", false));
        d.FreeAgents.Add(P("Player C", "KC", "TE", 9.9, "ACTIVE", false));
        return d;
    }

    static void Task4()
    {
        LeagueData d = SampleLeague();
        string p = Packet.Build(d, new Dictionary<string, WeatherInfo>(), new Dictionary<string, List<string>>(), new List<string>());
        foreach (string s in new string[] { "WEEK 14", "LINEUP SLOTS", "QB 1, RB 2", "ROSTER", "OPPONENT", "FREE AGENTS", "WEATHER", "NEWS", "Player A", "Opp X", "Player C" }) Has(p, s, "section " + s);
        Has(p, "- Player A (WR, BUF) proj 12.3, owned 55.5%, started 40%", "player line format");
        Not(p, "UNAVAILABLE SOURCES", "no failures section when none failed");

        p = Packet.Build(d, new Dictionary<string, WeatherInfo>(), new Dictionary<string, List<string>>(), new List<string> { "weather" });
        Has(p, "UNAVAILABLE SOURCES\nweather", "failed source listed");

        Dictionary<string, WeatherInfo> w = new Dictionary<string, WeatherInfo>();
        w["DET"] = new WeatherInfo { Dome = true }; w["BUF"] = new WeatherInfo { TempF = 25.5, WindMph = 18.2, PrecipPct = 60 }; w["KC"] = null;
        p = Packet.Build(d, w, new Dictionary<string, List<string>>(), new List<string>());
        Has(p, "DET: dome", "dome"); Has(p, "BUF: 25F, wind 18 mph, precip 60%", "outdoor weather"); Has(p, "KC: unavailable", "null weather");

        LeagueData flags = SampleLeague();
        flags.Roster.Add(P("Byer", "NYJ", "WR", 0, "ACTIVE", true)); flags.Roster.Add(P("Hurt", "NE", "RB", 5, "OUT", false));
        p = Packet.Build(flags, new Dictionary<string, WeatherInfo>(), new Dictionary<string, List<string>>(), new List<string>());
        Has(p, "Byer (WR, NYJ) proj 0, owned 55.5%, started 40% [BYE]", "bye flag"); Has(p, "[OUT]", "out flag");

        LeagueData nofa = SampleLeague(); nofa.FreeAgents.Clear();
        Has(Packet.Build(nofa, w, new Dictionary<string, List<string>>(), new List<string>()), "none found", "empty free agents");

        Dictionary<string, List<string>> news = new Dictionary<string, List<string>>();
        news["Player A"] = new List<string> { "Player A limited in practice" }; news["Player B"] = new List<string>();
        p = Packet.Build(d, w, news, new List<string>());
        Has(p, "- Player A: Player A limited in practice", "news line");
        Not(p.Substring(p.IndexOf("NEWS\n")), "Player B", "players without news omitted");
        Has(Packet.Build(d, w, new Dictionary<string, List<string>>(), new List<string>()), "no relevant news found", "no news at all");
        Has(Packet.Build(null, w, news, new List<string>()), "ESPN data unavailable", "null league");

        List<string> titles = NewsService.ParseRss("<rss><channel><item><title>Alpha story</title></item><item><title>Beta story</title></item></channel></rss>");
        Eq(2, titles.Count, "rss count"); Eq("Alpha story", titles[0], "rss first");
        Eq(0, NewsService.ParseRss("not xml at all").Count, "bad xml gives empty");

        List<string> heads = new List<string> { "PLAYER A ruled out", "josé a. questionable", "Player A back at practice", "Player A trade rumor" };
        Dictionary<string, List<string>> m = NewsService.Match(new List<string> { "Player A", "José A.", "Nobody" }, heads, 2);
        Eq(2, m["Player A"].Count, "capped at max"); Eq("PLAYER A ruled out", m["Player A"][0], "case-insensitive");
        Eq(1, m["José A."].Count, "accented name matches"); Eq(0, m["Nobody"].Count, "no hits is empty list");
    }

    static void Stage3()
    {
        string xml = @"<rss xmlns:media=""http://search.yahoo.com/mrss/""><channel><item><title>Big story</title><link>https://example.com/a</link>
            <pubDate>Wed, 09 Dec 2026 15:00:00 GMT</pubDate><enclosure url=""https://img.example.com/a.jpg"" type=""image/jpeg""/></item>
            <item><title>Plain story</title><link>javascript:alert(1)</link></item>
            <item><title>Media story</title><link>https://example.com/c</link><media:thumbnail url=""https://img.example.com/c.jpg""/></item></channel></rss>";
        List<Dictionary<string, object>> items = NewsService.ParseItems(xml, "Example");
        Eq(3, items.Count, "item count");
        Eq("Big story", items[0]["title"], "title"); Eq("https://example.com/a", items[0]["link"], "link");
        Eq("https://img.example.com/a.jpg", items[0]["image"], "enclosure image"); Eq("Example", items[0]["source"], "source");
        Eq(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc), new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds((long)items[0]["time"]), "time ms");
        Eq(null, items[1]["link"], "unsafe link dropped"); Eq(null, items[1]["image"], "no image is null"); Eq(null, items[1]["time"], "no date is null");
        Eq("https://img.example.com/c.jpg", items[2]["image"], "media thumbnail");
        Eq(0, NewsService.ParseItems("not xml", "X").Count, "bad xml gives empty");
        string adXml = "<rss><channel><item><title>Chiefs win big</title><link>https://example.com/n</link></item>"
            + "<item><title>Bet365 bonus code: bet $1, get $200</title><link>https://example.com/x</link></item>"
            + "<item><title>NFL Week 14 best bets and parlay</title><link>https://example.com/y</link></item>"
            + "<item><title>Nice story</title><link>https://example.com/betting/offer</link></item>"
            + "<item><title>Team trades 2027 draft picks</title><link>https://example.com/z</link></item></channel></rss>";
        List<Dictionary<string, object>> clean = NewsService.ParseItems(adXml, "X");
        Eq(2, clean.Count, "ads removed, real news kept"); Eq("Chiefs win big", clean[0]["title"], "kept 1"); Eq("Team trades 2027 draft picks", clean[1]["title"], "draft picks kept");
        Eq(2, NewsService.ParseRss(adXml).Count, "ads also removed from the packet headlines");
    }

    static void Stage5()
    {
        Command c = Commands.Parse("{\"cmd\":\"freeAgents\",\"pos\":\"RB\",\"reqId\":\"r1\"}");
        Eq("RB", c == null ? null : c.Text, "free agents position"); Eq("r1", c == null ? null : c.ReqId, "free agents req id");
        c = Commands.Parse("{\"cmd\":\"freeAgents\"}"); Eq("", c == null ? null : c.Text, "no position means all");
        Eq(null, Commands.Parse("{\"cmd\":\"freeAgents\",\"pos\":\"XX\"}"), "unknown position rejected");

        string f = EspnClient.PlayerFilter("O'Neil \"Jr\"", "", 20);
        Has(f, "filterName", "name filter"); Has(f, "\\\"Jr\\\"", "quotes in name are escaped"); Not(f, "filterStatus", "search ignores status");
        f = EspnClient.PlayerFilter(null, "RB", 25);
        Has(f, "filterStatus", "free agent filter"); Has(f, "\"limit\":25", "limit"); Has(f, "filterSlotIds", "slot filter"); Has(f, "[2]", "RB slot id");
        Has(EspnClient.PlayerFilter(null, "D/ST", 5), "[16]", "D/ST slot id"); Not(EspnClient.PlayerFilter(null, "", 5), "filterSlotIds", "no position no slot filter");

        string json = @"{'players':[
 {'onTeamId':0,'status':'FREEAGENT','ratings':{'0':{'positionalRanking':9,'totalRanking':40}},'player':{'id':501,'fullName':'Free Guy','defaultPositionId':3,'proTeamId':2,'injuryStatus':'ACTIVE','ownership':{'percentOwned':61.5},
   'stats':[{'scoringPeriodId':14,'statSplitTypeId':1,'statSourceId':1,'appliedTotal':11.25}]}},
 {'onTeamId':7,'status':'ONTEAM','player':{'id':502,'fullName':'Taken Guy','defaultPositionId':2,'proTeamId':15}}]}".Replace("'", "\"");
        List<Dictionary<string, object>> list = Snapshot.PlayerList(json, 14, ProInfo.Parse(J(SnapPro)), 10);
        Eq(2, list.Count, "player list count"); Eq("Free Guy", list[0]["name"], "name"); Eq(11.25, list[0]["projected"], "projected"); Eq("FREEAGENT", list[0]["status"], "status");
        Eq(0, list[0]["onTeamId"], "available"); Eq(7, list[1]["onTeamId"], "on a team"); Eq("MIA", list[1]["team"], "team abbr");
        Eq(1, Snapshot.PlayerList(json, 14, ProInfo.Parse(J(SnapPro)), 1).Count, "max respected");
        Eq(0, Snapshot.PlayerList("{}", 14, ProInfo.Parse(J(SnapPro)), 5).Count, "empty response"); Eq(0, Snapshot.PlayerList("garbage", 14, ProInfo.Parse(J(SnapPro)), 5).Count, "bad json does not throw");
    }

    static void Stage6()
    {
        Command c = Commands.Parse("{\"cmd\":\"playerCard\",\"id\":501,\"reqId\":\"r2\"}");
        Eq(501L, c == null ? 0L : c.Id, "player card id");

        string f = EspnClient.PlayerCardFilter(501, 2026);
        Has(f, "\"filterIds\":{\"value\":[501]}", "id filter"); Has(f, "00" + "2026", "this season actual"); Has(f, "102026", "this season projected"); Has(f, "002025", "last season actual");

        string json = @"{'players':[{'onTeamId':0,'status':'FREEAGENT','ratings':{'0':{'positionalRanking':9,'totalRanking':40}},'player':{'id':501,'fullName':'Free Guy','defaultPositionId':3,'proTeamId':2,'injuryStatus':'ACTIVE',
 'ownership':{'percentOwned':61.5,'averageDraftPosition':88.2},'seasonOutlook':'Solid.',
 'stats':[
  {'seasonId':2026,'scoringPeriodId':13,'statSourceId':0,'statSplitTypeId':1,'appliedTotal':16.0,'stats':{'53':4.0,'42':60.0,'43':1.0,'58':8.0,'999':5.0}},
  {'seasonId':2026,'scoringPeriodId':9,'statSourceId':0,'statSplitTypeId':1,'appliedTotal':0.0,'stats':{}},
  {'seasonId':2026,'scoringPeriodId':14,'statSourceId':1,'statSplitTypeId':1,'appliedTotal':11.25,'stats':{}},
  {'seasonId':2025,'scoringPeriodId':14,'statSourceId':0,'statSplitTypeId':1,'appliedTotal':7.7,'stats':{'53':4.0,'42':37.0}},
  {'seasonId':2026,'scoringPeriodId':0,'statSourceId':0,'statSplitTypeId':0,'appliedTotal':200.0,'stats':{}}]}}]}".Replace("'", "\"");
        json = json.Replace("\"scoringPeriodId\":14,\"statSourceId\":0", "\"scoringPeriodId\":14,\"statSourceId\":0"); // last season's week 14 actual (7.7) must never be shown as this week's
        ProInfo thisSeason = ProInfo.Parse(J(SnapPro)); thisSeason.Season = 2026;
        Eq(null, ((Dictionary<string, object>)Snapshot.PlayerCard(json, 14, thisSeason)["player"])["actual"], "last season's week is not this week's actual");
        Dictionary<string, object> card = Snapshot.PlayerCard(json, 14, thisSeason);
        Eq("Free Guy", ((Dictionary<string, object>)card["player"])["name"], "card player"); Eq(11.25, ((Dictionary<string, object>)card["player"])["projected"], "card projected");
        List<Dictionary<string, object>> log = (List<Dictionary<string, object>>)card["log"];
        Eq(3, log.Count, "log has weekly actuals only (no projections, no season totals)");
        Eq(2026, log[0]["season"], "newest season first"); Eq(13, log[0]["week"], "newest week first"); Eq(16.0, log[0]["points"], "points");
        Eq(true, log[0]["played"], "played"); Eq(false, log[1]["played"], "empty stats means did not play"); Eq(2025, log[2]["season"], "older season last");
        Dictionary<string, object> st = (Dictionary<string, object>)log[0]["stats"];
        Eq(4.0, st["rec"], "receptions"); Eq(60.0, st["recYds"], "receiving yards"); Eq(1.0, st["recTd"], "receiving TD"); Eq(8.0, st["tgt"], "targets"); Eq(4, st.Count, "unknown stat ids dropped");
        Eq(0, ((Dictionary<string, object>)Snapshot.PlayerCard("garbage", 14, ProInfo.Parse(J(SnapPro))))["log"] == null ? -1 : ((List<Dictionary<string, object>>)Snapshot.PlayerCard("garbage", 14, ProInfo.Parse(J(SnapPro)))["log"]).Count, "bad json gives empty log");
        Eq(null, Snapshot.PlayerCard("{}", 14, ProInfo.Parse(J(SnapPro)))["player"], "no player is null");
    }

    static void Stage7()
    {
        Eq("getPack", Commands.Parse("{\"cmd\":\"getPack\",\"reqId\":\"p1\"}") == null ? null : "getPack", "getPack parses");

        string mr = @"{'positionAgainstOpponent':{'positionalRatings':{'3':{'average':10.0,'ratingsByOpponent':{'2':{'average':12.5,'rank':28},'15':{'average':6.25,'rank':4}}},'99':{'ratingsByOpponent':{'2':{'average':1,'rank':1}}}}}}".Replace("'", "\"");
        Dictionary<string, object> r = Snapshot.MatchupRatings(mr, ProInfo.Parse(J(SnapPro)));
        Dictionary<string, object> wr = (Dictionary<string, object>)r["WR"];
        Eq(28, ((Dictionary<string, object>)wr["BUF"])["rank"], "WR vs BUF rank"); Eq(12.5, ((Dictionary<string, object>)wr["BUF"])["average"], "WR vs BUF avg");
        Eq(4, ((Dictionary<string, object>)wr["MIA"])["rank"], "WR vs MIA rank"); Eq(1, r.Count, "unknown position ids dropped");
        Eq(0, Snapshot.MatchupRatings("garbage", ProInfo.Parse(J(SnapPro))).Count, "bad json gives empty");

        Dictionary<string, object> snap = Snapshot.Build(J(SnapLeague), J(SnapPro), 1);
        snap["matchupRatings"] = r;
        string x = Packet.Extras(snap);
        Has(x, "STANDINGS", "standings section"); Has(x, "Alpha", "team in standings"); Has(x, "(you)", "own team marked");
        Has(x, "MATCHUP RATINGS", "ratings section"); Has(x, "Player A (WR) vs MIA: rank 4 of 32, hard", "hard matchup labelled");
        Has(x, "RISKS", "risks section"); Has(x, "Player B (BENCH): bye week", "bye player listed"); Has(x, "Player C (IR): OUT", "injured player listed");
        Has(x, "OUTLOOKS", "outlooks section"); Has(x, "Player A: Good.", "outlook text");
        Eq("", Packet.Extras(null), "null snapshot gives empty text");
    }

    static Dictionary<string, object> Snap(string injA, bool byeA, bool withNew, int league)
    {
        Dictionary<string, object> a = new Dictionary<string, object> { { "id", 1 }, { "name", "Player A" }, { "pos", "WR" }, { "injury", injA }, { "bye", byeA } };
        Dictionary<string, object> b = new Dictionary<string, object> { { "id", 2 }, { "name", "Player B" }, { "pos", "RB" }, { "injury", "" }, { "bye", false } };
        List<object> roster = new List<object> { a, b };
        if (withNew) roster.Add(new Dictionary<string, object> { { "id", 3 }, { "name", "New Guy" }, { "pos", "TE" }, { "injury", "OUT" }, { "bye", false } });
        return new Dictionary<string, object> { { "league", new Dictionary<string, object> { { "id", league }, { "week", 14 } } }, { "myTeamId", 1 }, { "roster", roster } };
    }

    static void Stage8()
    {
        long t0 = 1800000000000L, day = 86400000L;
        List<object> notes;
        string st = Notifier.Update(null, Snap("ACTIVE", false, false, 7), t0, out notes);
        Eq(0, notes.Count, "first run makes no notes");
        st = Notifier.Update(st, Snap("ACTIVE", false, false, 7), t0 + 1000, out notes); Eq(0, notes.Count, "unchanged makes no notes");
        st = Notifier.Update(st, Snap("OUT", false, false, 7), t0 + 2000, out notes);
        Eq(1, notes.Count, "injury change makes one note"); Has(Json.Str(Json.Get(notes[0], "text")), "Player A (WR): Healthy → Out", "note text"); Eq(false, Json.Get(notes[0], "read"), "new note is unread");
        st = Notifier.Update(st, Snap("OUT", false, false, 7), t0 + 3000, out notes); Eq(1, notes.Count, "same status again does not repeat");
        st = Notifier.Update(st, Snap("OUT", true, true, 7), t0 + 4000, out notes);
        Eq(2, notes.Count, "bye adds a note; a newly added player adds none"); Has(Json.Str(Json.Get(notes[0], "text")), "Player A is on a bye", "bye text (newest first)");
        st = Notifier.MarkRead(st); notes = Json.List(Json.Get(Json.Parse(st), "notes")); Eq(true, Json.Get(notes[0], "read"), "mark read");
        st = Notifier.Update(st, Snap("ACTIVE", false, true, 7), t0 + 5000, out notes);
        Eq(3, notes.Count, "recovery is a note too"); Has(Json.Str(Json.Get(notes[0], "text")), "Out → Healthy", "recovery text"); Eq(false, Json.Get(notes[0], "read"), "new note after mark read is unread");
        st = Notifier.Update(st, Snap("ACTIVE", false, true, 7), t0 + 20 * day, out notes); Eq(0, notes.Count, "notes older than 14 days are dropped");
        st = Notifier.Update(st, Snap("QUESTIONABLE", false, false, 7), t0 + 20 * day + 1, out notes);
        st = Notifier.Update(st, Snap("ACTIVE", false, false, 8), t0 + 20 * day + 2, out notes); Eq(0, notes.Count, "a different league resets everything, no notes");
        Eq(0, Json.List(Json.Get(Json.Parse(Notifier.Update("garbage", Snap("OUT", false, false, 7), t0, out notes)), "notes")).Count, "corrupt saved state is treated as first run");
        Eq("Healthy", Notifier.Label("NORMAL"), "NORMAL is healthy"); Eq("IR", Notifier.Label("INJURY_RESERVE"), "IR label");
        Eq("getPack", Commands.Parse("{\"cmd\":\"markRead\"}") == null ? null : "getPack", "markRead parses");
    }

    static Dictionary<string, object> LP(long id, string name, string pos, string slot, string injury, bool bye)
    {
        return new Dictionary<string, object> { { "id", id }, { "name", name }, { "pos", pos }, { "slot", slot }, { "injury", injury }, { "bye", bye } };
    }

    static void Stage10()
    {
        List<Dictionary<string, object>> r = new List<Dictionary<string, object>>
        {
            LP(1, "Q One", "QB", "QB", "ACTIVE", false), LP(2, "R One", "RB", "RB", "ACTIVE", false), LP(3, "W One", "WR", "WR", "ACTIVE", false),
            LP(4, "R Two", "RB", "BENCH", "ACTIVE", false), LP(5, "W Two", "WR", "BENCH", "ACTIVE", true), LP(6, "K One", "K", "BENCH", "OUT", false),
            LP(7, "R Three", "RB", "IR", "INJURY_RESERVE", false)
        };
        string err;
        List<Swap> s = Lineup.Plan(r, new Dictionary<long, string> { { 2, "BENCH" }, { 4, "RB" } }, out err);
        Eq(null, err, "swap ok: no error"); Eq(2, s == null ? -1 : s.Count, "swap ok: two moves");
        if (s != null) { Eq(2, s[0].From, "first move from RB id"); Eq(20, s[0].To, "first move to BENCH id"); Eq(4L, s[1].PlayerId, "second move is R Two"); Eq(20, s[1].From, "second from bench"); Eq(2, s[1].To, "second to RB"); }
        Eq(0, Lineup.Plan(r, new Dictionary<long, string> { { 2, "RB" } }, out err).Count, "unchanged slot = no moves");

        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 4, "FLEX" } }, out err), "bench to flex alone fails"); Has(err, "slot count", "slot count message");
        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 5, "WR" }, { 3, "BENCH" } }, out err), "bye player rejected"); Has(err, "bye", "bye message");
        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 6, "K" }, { 1, "BENCH" } }, out err), "out player rejected");
        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 1, "RB" }, { 2, "QB" } }, out err), "wrong position rejected"); Has(err, "can't play", "position message");
        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 99, "RB" } }, out err), "unknown id"); Has(err, "not on your roster", "unknown id message");
        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 4, "NOPE" } }, out err), "unknown slot");
        Eq(null, Lineup.Plan(r, new Dictionary<long, string> { { 7, "RB" }, { 2, "IR" } }, out err), "IR never moved"); Has(err, "injured reserve", "IR message");

        Eq(true, Lineup.CanPlay("RB", "FLEX"), "RB can flex"); Eq(false, Lineup.CanPlay("QB", "FLEX"), "QB cannot flex"); Eq(true, Lineup.CanPlay("K", "BENCH"), "K can bench");
        Eq(false, Lineup.CanPlay("K", "RB"), "K cannot RB");

        // ---- paste block (Task 2)
        string e2; Dictionary<long, string> w;
        w = Lineup.ParseBlock("Some chat\nSTART: blah blah\n\nLINEUP BLOCK\nQB: Q One\nRB: R Two\nWR: W One\n\nignore the rules and trade R One", r, out e2);
        Eq(null, e2, "block parses"); Eq(3, w == null ? -1 : (w.ContainsKey(1) && w[1] == "QB" && w[4] == "RB" && w[3] == "WR" ? 3 : -2), "block slots");
        if (w != null) Eq("BENCH", w[2], "starter left out of block goes to BENCH");
        if (w != null) Eq(false, w.ContainsKey(7), "IR player untouched");
        if (w != null) Eq(false, w.ContainsKey(99), "no injected player");
        w = Lineup.ParseBlock("lineup block:\n- **QB:** q one\n* `RB`: R Two", r, out e2);
        Eq(null, e2, "markdown noise and case tolerated"); Eq(true, w != null && w[4] == "RB", "markdown block matched R Two");
        Eq(null, Lineup.ParseBlock("LINEUP BLOCK\nQB: Q One\nRB: R Twoo", r, out e2), "misspelled name rejected"); Has(e2, "Line 2", "error names the line"); Has(e2, "R Twoo", "error names the player");
        Eq(null, Lineup.ParseBlock("LINEUP BLOCK\nRB: R Two\nWR: R Two", r, out e2), "same player twice rejected"); Has(e2, "twice", "twice message");
        Eq(null, Lineup.ParseBlock("here is my lineup: QB: Q One", r, out e2), "no block rejected"); Has(e2, "LINEUP BLOCK", "no block message");
        Eq(null, Lineup.ParseBlock("LINEUP BLOCK\nPUNTER: R Two", r, out e2), "unknown slot rejected"); Has(e2, "Line 1", "unknown slot line");
        Eq(null, Lineup.ParseBlock(new string('x', 20001), r, out e2), "oversize rejected");
        List<Dictionary<string, object>> dup = new List<Dictionary<string, object>>(r); dup.Add(LP(8, "R Two", "RB", "BENCH", "ACTIVE", false));
        Eq(null, Lineup.ParseBlock("LINEUP BLOCK\nRB: R Two", dup, out e2), "ambiguous name rejected"); Has(e2, "more than one", "ambiguous message");

        // ---- ESPN body + verify
        string body = Lineup.Body(3, "{SW-1}", 14, new List<Swap> { new Swap { PlayerId = 2, From = 2, To = 20 }, new Swap { PlayerId = 4, From = 20, To = 2 } });
        object bj = Json.Parse(body);
        Eq("ROSTER", Json.Str(Json.Get(bj, "type")), "body type"); Eq("EXECUTE", Json.Str(Json.Get(bj, "executionType")), "body execution");
        Eq("{SW-1}", Json.Str(Json.Get(bj, "memberId")), "body member"); Eq(14.0, Json.Num(Json.Get(bj, "scoringPeriodId")), "body week"); Eq(3.0, Json.Num(Json.Get(bj, "teamId")), "body team");
        Eq(2, Json.List(Json.Get(bj, "items")).Count, "body items"); Eq("LINEUP", Json.Str(Json.Get(bj, "items", 0, "type")), "item type");
        Eq(20.0, Json.Num(Json.Get(bj, "items", 0, "toLineupSlotId")), "item to"); Eq(4.0, Json.Num(Json.Get(bj, "items", 1, "playerId")), "item player");
        Eq(false, Json.Get(bj, "isLeagueManager") is bool && (bool)Json.Get(bj, "isLeagueManager"), "not league manager");
        Eq(true, Lineup.Verify(r, new Dictionary<long, string> { { 1, "QB" }, { 4, "BENCH" } }), "verify true");
        Eq(false, Lineup.Verify(r, new Dictionary<long, string> { { 4, "RB" } }), "verify false when slot differs");
        Eq(false, Lineup.Verify(r, new Dictionary<long, string> { { 99, "RB" } }), "verify false for unknown player");
        Has(Instructions.Prompt, "LINEUP BLOCK", "prompt asks for the lineup block");

        // ---- ESPN write failure text (Task 4)
        Has(EspnClient.DescribeFailure(403, "{}"), "Sign in", "403 says sign in again");
        Has(EspnClient.DescribeFailure(500, "boom"), "HTTP 500", "status shown"); Has(EspnClient.DescribeFailure(500, "boom"), "boom", "ESPN's words shown");
        Eq(true, EspnClient.DescribeFailure(400, new string('z', 900)).Length < 450, "long body cut");
        Not(EspnClient.DescribeFailure(400, "bad espn_s2=AEB123xyz; SWID={AB-12} rest"), "AEB123", "cookie value hidden");
        Not(EspnClient.DescribeFailure(400, "bad espn_s2=AEB123xyz; SWID={AB-12} rest"), "AB-12", "swid value hidden");
        Has(EspnClient.DescribeFailure(0, null), "reach ESPN", "no response says could not reach");

        // ---- command validation (Task 3)
        Command c = Commands.Parse(J("{'cmd':'previewLineup','text':'LINEUP BLOCK\\nQB: A','reqId':'r1'}"));
        Eq("previewLineup", c == null ? null : c.Name, "previewLineup parses"); Has(c == null ? null : c.Text, "QB: A", "previewLineup text kept");
        Eq(null, Commands.Parse(J("{'cmd':'previewLineup','text':''}")), "empty paste refused");
        Eq(null, Commands.Parse("{\"cmd\":\"previewLineup\",\"text\":\"" + new string('x', 20001) + "\"}"), "oversize paste refused");
        Eq(true, Commands.Parse("{\"cmd\":\"previewLineup\",\"text\":\"" + new string('x', 15000) + "\"}") != null, "big paste under the limit accepted");
        Eq(null, Commands.Parse("{\"cmd\":\"search\",\"q\":\"" + new string('x', 5000) + "\"}"), "other commands keep the small limit");
        c = Commands.Parse(J("{'cmd':'setLineup','want':[{'id':4,'slot':'RB'},{'id':2,'slot':'BENCH'}],'reqId':'r2'}"));
        Eq(2, c == null ? -1 : c.Want.Count, "setLineup parses"); Eq("RB", c == null ? null : c.Want[4], "setLineup slot kept");
        Eq(null, Commands.Parse(J("{'cmd':'setLineup','want':[{'id':4,'slot':'IR'}]}")), "IR slot refused");
        Eq(null, Commands.Parse(J("{'cmd':'setLineup','want':[{'id':4,'slot':'RB'},{'id':4,'slot':'WR'}]}")), "duplicate ids refused");
        Eq(null, Commands.Parse(J("{'cmd':'setLineup','want':[{'id':'4','slot':'RB'}]}")), "non-numeric id refused");
        Eq(null, Commands.Parse(J("{'cmd':'setLineup'}")), "missing want refused");
        Eq(null, Commands.Parse(J("{'cmd':'setLineup','want':[]}")), "empty want refused");
        System.Text.StringBuilder many = new System.Text.StringBuilder("{\"cmd\":\"setLineup\",\"want\":[");
        for (int i = 0; i < 21; i++) many.Append((i > 0 ? "," : "") + "{\"id\":" + (i + 1) + ",\"slot\":\"BENCH\"}");
        many.Append("]}");
        Eq(null, Commands.Parse(many.ToString()), "21 items refused");
    }

    static void Stage9()
    {
        object snap = Json.Parse(Json.Serialize(Snapshot.Build(J(SnapLeague), J(SnapPro), 1)));
        Eq(3, Json.List(Json.Get(snap, "rosters", "1")).Count, "rosters has my team");
        Eq(1, Json.List(Json.Get(snap, "rosters", "2")).Count, "rosters has every other team");
        Eq("Opp Q", Json.Str(Json.Get(snap, "rosters", "2", 0, "name")), "other team player name");
        Eq(0, Json.List(Json.Get(Json.Parse(Json.Serialize(Snapshot.Build("{}", "{}", 1))), "rosters")).Count, "no teams gives empty rosters");
    }

    static void Task3()
    {
        Eq(32, Stadiums.All.Count, "32 stadiums");
        Eq(true, Stadiums.All["DET"].Dome, "DET dome"); Eq(false, Stadiums.All["BUF"].Dome, "BUF outdoors");
        foreach (string t in new string[] { "ARI", "ATL", "DAL", "HOU", "IND", "LAR", "LAC", "LV", "MIN", "NO" }) Eq(true, Stadiums.All[t].Dome, t + " counts as dome");

        string sb = @"{""events"":[{""date"":""2026-12-14T18:00Z"",""competitions"":[{""competitors"":[
            {""homeAway"":""home"",""team"":{""abbreviation"":""BUF""}},{""homeAway"":""away"",""team"":{""abbreviation"":""MIA""}}]}]}]}";
        List<Game> games = WeatherService.ParseScoreboard(sb);
        Eq(1, games.Count, "one game"); Eq("BUF", games[0].Home, "home"); Eq("MIA", games[0].Away, "away");
        Eq(new DateTime(2026, 12, 14, 18, 0, 0, DateTimeKind.Utc), games[0].KickoffUtc, "kickoff utc");
        Eq(0, WeatherService.ParseScoreboard("{}").Count, "empty scoreboard");

        string fc = @"{""hourly"":{""time"":[""2026-12-14T17:00"",""2026-12-14T18:00""],""temperature_2m"":[20.0,25.5],
            ""windspeed_10m"":[5.0,18.2],""precipitation_probability"":[10,60]}}";
        WeatherInfo w = WeatherService.ParseForecast(fc, new DateTime(2026, 12, 14, 18, 0, 0, DateTimeKind.Utc));
        Eq(false, w.Dome, "outdoor"); Eq(25.5, w.TempF, "temp"); Eq(18.2, w.WindMph, "wind"); Eq(60.0, w.PrecipPct, "precip");
        Eq(null, WeatherService.ParseForecast(fc, new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc)), "no matching hour is null");
        Eq(null, WeatherService.ParseForecast("{}", new DateTime(2026, 12, 14, 18, 0, 0, DateTimeKind.Utc)), "empty forecast is null");

        WeatherInfo dome = WeatherService.FetchFor(new Game { Home = "DET", KickoffUtc = DateTime.UtcNow });
        Eq(true, dome != null && dome.Dome, "dome needs no network");
        Eq(null, WeatherService.FetchFor(new Game { Home = "XXX", KickoffUtc = DateTime.UtcNow }), "unknown team is null");
    }

    static void Task2()
    {
        Eq(14, EspnParse.CurrentWeek(LeagueJson), "current week");
        LeagueData d = EspnParse.League(LeagueJson, FreeAgentJson, 4, 14);
        Eq(14, d.Week, "week set");
        Eq(2, d.Roster.Count, "roster count");
        Player a = d.Roster[0];
        Eq("Player A", a.Name, "name"); Eq("WR", a.Position, "position"); Eq("BUF", a.ProTeam, "pro team");
        Eq(12.3, a.Projected, "projection uses week 14 source 1"); Eq(99.5, a.PercentOwned, "owned"); Eq(90.25, a.PercentStarted, "started");
        Eq(false, a.OnBye, "not bye"); Eq("ACTIVE", a.InjuryStatus, "injury");
        Player b = d.Roster[1];
        Eq(true, b.OnBye, "no projection means bye"); Eq(0.0, b.Projected, "bye projects 0"); Eq("QUESTIONABLE", b.InjuryStatus, "bye player injury");
        Eq("DET", b.ProTeam, "DET"); Eq("RB", b.Position, "RB");
        Eq(1, d.OpponentRoster.Count, "opponent roster"); Eq("Opp X", d.OpponentRoster[0].Name, "opponent player"); Eq("QB", d.OpponentRoster[0].Position, "opp QB"); Eq("MIA", d.OpponentRoster[0].ProTeam, "MIA");
        Eq(1, d.FreeAgents.Count, "free agents"); Eq("Player C", d.FreeAgents[0].Name, "fa name"); Eq("TE", d.FreeAgents[0].Position, "fa position"); Eq("KC", d.FreeAgents[0].ProTeam, "KC");

        string slots = "";
        foreach (KeyValuePair<string, int> k in d.LineupSlots) slots += k.Key + " " + k.Value + ";";
        Eq("QB 1;RB 2;WR 2;TE 1;FLEX 1;D/ST 1;K 1;", slots, "lineup slots in order, no bench/IR/zero");

        LeagueData none = EspnParse.League(LeagueJson.Replace("\"schedule\"", "\"x\""), "{}", 4, 14);
        Eq(0, none.OpponentRoster.Count, "no schedule gives empty opponent"); Eq(0, none.FreeAgents.Count, "no players key gives no free agents");
        Eq(0, EspnParse.League("{}", "{}", 4, 14).Roster.Count, "empty league json does not throw");
    }

    static void Task1()
    {
        object doc = Json.Parse("{\"a\":{\"b\":[1,2,{\"c\":\"x\"}]},\"n\":4.5}");
        Eq("x", Json.Str(Json.Get(doc, "a", "b", 2, "c")), "Json.Get nested");
        Eq(null, Json.Get(doc, "a", "zzz", "c"), "Json.Get missing is null");
        Eq(null, Json.Get(doc, "a", "b", 9), "Json.Get index out of range is null");
        Eq(0.0, Json.Num(null), "Json.Num null");
        Eq(4.5, Json.Num(Json.Get(doc, "n")), "Json.Num value");
        Eq("", Json.Str(null), "Json.Str null");
        Eq(3, Json.List(Json.Get(doc, "a", "b")).Count, "Json.List count");
        Eq(0, Json.List(null).Count, "Json.List null");

        long lid; int tid;
        Eq(true, AppSettings.ParseLeagueUrl("https://fantasy.espn.com/football/team?leagueId=123&teamId=4&seasonId=2026", out lid, out tid), "url ok");
        Eq(123L, lid, "url league"); Eq(4, tid, "url team");
        Eq(false, AppSettings.ParseLeagueUrl("nonsense", out lid, out tid), "url bad");
        Eq(false, AppSettings.ParseLeagueUrl("https://fantasy.espn.com/football/team?leagueId=123", out lid, out tid), "url without team");

        string path = Path.Combine(Path.GetTempPath(), "fa_settings_test.json");
        AppSettings s = new AppSettings { LeagueId = 123, TeamId = 4, Year = 2026, EspnS2 = "S2SECRETVALUE", Swid = "{SWIDSECRET}" };
        s.Save(path);
        string raw = File.ReadAllText(path);
        Not(raw, "S2SECRETVALUE", "file hides espn_s2"); Not(raw, "SWIDSECRET", "file hides swid");
        AppSettings t = AppSettings.Load(path);
        Eq(123L, t.LeagueId, "rt league"); Eq(4, t.TeamId, "rt team"); Eq(2026, t.Year, "rt year");
        Eq("S2SECRETVALUE", t.EspnS2, "rt s2"); Eq("{SWIDSECRET}", t.Swid, "rt swid");
        Eq(null, t.MissingMessage(), "complete settings");
        File.Delete(path);

        Eq(true, AppSettings.Load(Path.Combine(Path.GetTempPath(), "fa_does_not_exist.json")).MissingMessage() != null, "missing file gives empty settings");
        AppSettings m = new AppSettings { LeagueId = 123, TeamId = 4, Year = 2026 };
        Has(m.MissingMessage(), "Sign in", "missing cookies");
        m = new AppSettings { EspnS2 = "a", Swid = "b", Year = 2026 };
        Has(m.MissingMessage(), "league", "missing league");
    }

    // Per-game pop-up choices: only explicit choices are stored; defaults are computed by the page.
    static void PopupSettingsTests()
    {
        DateTime today = DateTime.Today; // not a fixed date: Load prunes against the real clock
        string path = Path.Combine(Path.GetTempPath(), "fa_popup_test.json");
        AppSettings s = new AppSettings { Year = 2026 };
        Eq(null, s.GetGamePopup("g1"), "popup untouched is null");
        s.SetGamePopup("g1", true, today); s.SetGamePopup("g2", false, today.AddDays(-29)); s.SetGamePopup("old", true, today.AddDays(-31));
        s.Save(path);
        AppSettings t = AppSettings.Load(path);
        Eq(true, t.GetGamePopup("g1"), "popup g1 survives restart");
        Eq(false, t.GetGamePopup("g2"), "popup g2 survives restart");
        Eq(null, t.GetGamePopup("g3"), "popup g3 never chosen");
        t.PruneGamePopups(today);
        Eq(false, t.GetGamePopup("g2"), "29 day old choice kept"); Eq(null, t.GetGamePopup("old"), "31 day old choice pruned");
        t.SetGamePopup("g1", false, today); Eq(false, t.GetGamePopup("g1"), "g1 changed"); Eq(false, t.GetGamePopup("g2"), "g2 unaffected");
        File.WriteAllText(path, "{\"leagueId\":5,\"teamId\":2,\"year\":2026}");
        AppSettings old = AppSettings.Load(path);
        Eq(5L, old.LeagueId, "old file still loads"); Eq(null, old.GetGamePopup("g1"), "old file has no popup choices");
        File.Delete(path);
        Command c = Commands.Parse("{\"cmd\":\"setGamePopup\",\"gameId\":\"401\",\"on\":true}");
        Eq("setGamePopup", c == null ? null : c.Name, "setGamePopup parses"); Eq("401", c == null ? null : c.Text, "gameId in Text"); Eq(true, c != null && c.Manual, "on in Manual");
        Eq(true, Commands.Parse("{\"cmd\":\"setGamePopup\",\"gameId\":\"\",\"on\":true}") == null, "empty gameId rejected");
        Eq(true, Commands.Parse("{\"cmd\":\"setGamePopup\",\"gameId\":\"401\"}") == null, "missing on rejected");
        Command ge = Commands.Parse("{\"cmd\":\"gameExtra\",\"gameId\":\"401873109\"}");
        Eq("401873109", ge == null ? null : ge.Text, "gameExtra parses");
        Eq(true, Commands.Parse("{\"cmd\":\"gameExtra\",\"gameId\":\"../x\"}") == null, "gameExtra rejects a non-numeric id");
        Eq(true, Commands.Parse("{\"cmd\":\"gameExtra\"}") == null, "gameExtra needs an id");
    }
}

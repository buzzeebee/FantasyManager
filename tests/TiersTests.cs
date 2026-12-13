using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Tests for Tiers.cs / TiersStore.cs. Real saved FantasyPros pages (tests\fixtures\fp-*.html) plus small synthetic cases.
static class TiersTests
{
    static int fails;
    static void Eq(object want, object got, string name)
    {
        if (!object.Equals(want, got)) { fails++; Console.WriteLine("FAIL " + name + ": want <" + want + "> got <" + got + ">"); }
    }
    static string Dir() { string env = Environment.GetEnvironmentVariable("FF_FIXTURES"); return string.IsNullOrEmpty(env) ? AppDomain.CurrentDomain.BaseDirectory : env; }
    static string Fix(string n) { return File.ReadAllText(Path.Combine(Dir(), n), Encoding.UTF8); }

    static Dictionary<string, object> E(long id, string name, string pos, string team, string slot, object owned, string injury, string opp)
    {
        return new Dictionary<string, object> { { "id", id }, { "name", name }, { "pos", pos }, { "team", team }, { "slot", slot }, { "owned", owned }, { "injury", injury },
            { "opp", opp == null ? null : new Dictionary<string, object> { { "abbr", opp }, { "home", true } } } };
    }
    static TierPlayer P(long id, string name, string team, string pos, int rank) { return new TierPlayer { Id = id, Name = name, Team = team, Pos = pos, Rank = rank }; }
    static TierPage Pg(string pos, params TierPlayer[] ps) { TierPage p = new TierPage { Pos = pos, Mode = "weekly" }; p.Players.AddRange(ps); return p; }

    public static int Run()
    {
        Matching(); Mapping(); Hysteresis(); Parsing(); Filtering(); Comparison(); Refresh();
        return fails;
    }

    // ---------------------------------------------------------------- matching
    static void Matching()
    {
        Eq("kenneth walker", Tiers.NormName("Kenneth Walker III"), "suffix III");
        Eq("brian thomas", Tiers.NormName("Brian Thomas Jr."), "suffix Jr.");
        Eq("amonra st brown", Tiers.NormName("Amon-Ra St. Brown"), "punctuation");
        Eq(Tiers.NormName("D.J. Moore"), Tiers.NormName("DJ Moore"), "initials");
        Eq("jose ramirez", Tiers.NormName("José Ramírez"), "accents");
        Eq("JAX", Tiers.NormTeam("JAC"), "JAC to JAX"); Eq("WSH", Tiers.NormTeam("WAS"), "WAS to WSH"); Eq("LAR", Tiers.NormTeam("LA"), "LA to LAR"); Eq("DST", Tiers.NormPos("D/ST"), "D/ST to DST");

        List<Dictionary<string, object>> espn = new List<Dictionary<string, object>> {
            E(1, "Brian Thomas Jr.", "WR", "JAX", "WR", null, "", null), E(2, "Mike Williams", "WR", "NYJ", "BENCH", null, "", null), E(3, "Mike Williams", "WR", "LAC", "BENCH", null, "", null),
            E(4, "Vikings D/ST", "D/ST", "MIN", "D/ST", null, "", null), E(5, "Twin A", "RB", "DAL", "BENCH", null, "", null), E(6, "Twin A", "RB", "DAL", "BENCH", null, "", null) };
        var idx = Tiers.Index(espn);
        Eq(1L, (long)Json.Num(Tiers.Find(idx, P(10, "Brian Thomas", "JAC", "WR", 5))["id"]), "JAC matches JAX, suffix dropped");
        Eq(3L, (long)Json.Num(Tiers.Find(idx, P(11, "Mike Williams", "LAC", "WR", 5))["id"]), "same name, different team");
        Eq(null, Tiers.Find(idx, P(12, "Mike Williams", "DAL", "WR", 5)), "same name wrong team is unmatched");
        Eq(null, Tiers.Find(idx, P(13, "Nobody Here", "DAL", "RB", 5)), "unknown player unmatched");
        Eq(null, Tiers.Find(idx, P(14, "Twin A", "DAL", "RB", 5)), "two ESPN players with one key match nobody");
        Eq(4L, (long)Json.Num(Tiers.Find(idx, P(15, "Minnesota Vikings", "MIN", "DST", 1))["id"]), "D/ST by team");
    }

    static void Mapping()
    {
        Eq("S", Tiers.Letter(Tiers.RawTier("RB", 1)), "rank 1 is S"); Eq("S", Tiers.Letter(Tiers.RawTier("RB", 4)), "RB rank 4 is S"); Eq("A", Tiers.Letter(Tiers.RawTier("RB", 5)), "RB rank 5 is A");
        Eq("G", Tiers.Letter(Tiers.RawTier("RB", 73)), "RB rank 73 is G"); Eq("G", Tiers.Letter(Tiers.RawTier("RB", 200)), "deep rank is G"); Eq("S", Tiers.Letter(Tiers.RawTier("QB", 2)), "QB rank 2 is S");
        Eq("https://www.fantasypros.com/nfl/rankings/half-point-ppr-rb.php", Tiers.Url("weekly", "RB", 0.5), "weekly half url");
        Eq("https://www.fantasypros.com/nfl/rankings/ros-ppr-wr.php", Tiers.Url("ros", "WR", 1.0), "ros ppr url");
        Eq("https://www.fantasypros.com/nfl/rankings/te.php", Tiers.Url("weekly", "TE", 0.0), "standard url has no prefix");
        Eq("https://www.fantasypros.com/nfl/rankings/qb.php", Tiers.Url("weekly", "QB", 1.0), "QB has no scoring prefix");
        Eq("https://www.fantasypros.com/nfl/rankings/ros-dst.php", Tiers.Url("ros", "D/ST", 1.0), "DST url");
        Eq("half-point-ppr-", Tiers.ScoringPrefix(null), "unknown scoring is half");
        Eq(0.5, Snapshot.Rec(Json.Parse("{\"settings\":{\"scoringSettings\":{\"scoringItems\":[{\"statId\":4,\"points\":0.04},{\"statId\":53,\"points\":0.5}]}}}")), "reads points per reception from ESPN settings");
        Eq(null, Snapshot.Rec(Json.Parse("{}")), "no scoring settings: unknown, not guessed");
    }

    // ---------------------------------------------------------------- hysteresis (RB: A = ranks 5-12, B = 13-24)
    static void Hysteresis()
    {
        int A = 1, B = 2;
        Eq(A, Tiers.Assign("RB", 12, -1), "new player: plain boundary (12 is A)"); Eq(B, Tiers.Assign("RB", 13, -1), "new player: plain boundary (13 is B)");
        Eq(A, Tiers.Assign("RB", 13, A), "1 past the boundary: held"); Eq(A, Tiers.Assign("RB", 14, A), "2 past the boundary: held"); Eq(B, Tiers.Assign("RB", 15, A), "3 past the boundary: changes");
        Eq(B, Tiers.Assign("RB", 12, B), "1 above the boundary: held"); Eq(B, Tiers.Assign("RB", 11, B), "2 above the boundary: held"); Eq(A, Tiers.Assign("RB", 10, B), "3 above the boundary: changes");
        Eq(0, Tiers.Assign("RB", 3, 7), "large jump goes straight to the right tier"); Eq(7, Tiers.Assign("RB", 80, 1), "large drop goes straight to G");
        Eq(2, Tiers.Assign("RB", 0, 2), "missing rank keeps the tier"); Eq(-1, Tiers.Assign("RB", 0, -1), "missing rank, no history: no tier");

        TierPage p = Tiers.Parse(Fix("fp-rb-weekly.html"), "weekly"); var st = Tiers.NewState();
        Tiers.Apply(st, "weekly", p); var first = st["weekly|RB"].ToDictionary(k => k.Key, k => k.Value.Tier);
        Tiers.Apply(st, "weekly", p); bool same = true, calm = true;
        foreach (var kv in st["weekly|RB"]) { if (kv.Value.Tier != first[kv.Key]) same = false; if (kv.Value.Delta != 0 || kv.Value.ChipFrom != -1) calm = false; }
        Eq(true, same, "identical refresh: no tier changes"); Eq(true, calm, "identical refresh: no rank change, no chip");

        // one player slips just past a boundary and one far
        TierPage a = Pg("RB", P(1, "R One", "DAL", "RB", 12), P(2, "R Two", "DAL", "RB", 20)); var s2 = Tiers.NewState(); Tiers.Apply(s2, "weekly", a);
        TierPage b = Pg("RB", P(1, "R One", "DAL", "RB", 14), P(2, "R Two", "DAL", "RB", 40), P(3, "R New", "DAL", "RB", 3)); Tiers.Apply(s2, "weekly", b);
        var m = s2["weekly|RB"]; Eq(A, m[1].Tier, "inside the buffer keeps A"); Eq(-2, m[1].Delta, "rank delta shows the move"); Eq(-1, m[1].ChipFrom, "no tier chip inside the buffer");
        Eq(4, m[2].Tier, "big drop moves directly (rank 40 is D)"); Eq(B, m[2].ChipFrom, "tier chip remembers the old tier"); Eq(0, m[3].Tier, "new player gets the plain tier"); Eq(0, m[3].Delta, "new player has no delta");
        Tiers.Apply(s2, "weekly", Pg("RB", P(3, "R New", "DAL", "RB", 3))); Eq(false, s2["weekly|RB"].ContainsKey(1), "removed player's state is dropped");
        Tiers.ClearChips(s2, "weekly"); Eq(-1, s2["weekly|RB"][3].ChipFrom, "viewing clears chips");

        // weekly and ROS keep separate state
        var s3 = Tiers.NewState(); Tiers.Apply(s3, "weekly", Pg("RB", P(1, "R One", "DAL", "RB", 12))); Tiers.Apply(s3, "ros", Pg("RB", P(1, "R One", "DAL", "RB", 14)));
        Eq(A, s3["weekly|RB"][1].Tier, "weekly state untouched by ROS"); Eq(0, s3["ros|RB"][1].Delta, "ROS starts fresh, nothing carried over"); Eq(B, s3["ros|RB"][1].Tier, "ROS uses the plain boundary on first sight");

        // survives a restart
        string tmp = Path.Combine(Path.GetTempPath(), "fa_tiers_" + Guid.NewGuid().ToString("N")); TiersStore ts = new TiersStore(tmp); ts.State = s2; ts.Save();
        TiersStore back = new TiersStore(tmp); Eq(0, back.State["weekly|RB"][3].Tier, "state restored after restart");
        try { Directory.Delete(tmp, true); } catch { }
    }

    // ---------------------------------------------------------------- reading real pages
    static void Parsing()
    {
        TierPage rb = Tiers.Parse(Fix("fp-rb-weekly.html"), "weekly");
        Eq("RB", rb.Pos, "rb page position"); Eq(106, rb.Players.Count, "rb page count"); Eq("Jahmyr Gibbs", rb.Players[0].Name, "rank 1 name"); Eq(1, rb.Players[0].Rank, "rank 1"); Eq("DET", rb.Players[0].Team, "team");
        Eq(null, Tiers.Invalid(rb, 0), "real RB page is valid"); Eq(null, Tiers.Invalid(rb, 120), "slightly smaller than before is fine");
        Eq("DST", Tiers.Parse(Fix("fp-dst-weekly.html"), "weekly").Pos, "dst page position"); Eq("QB", Tiers.Parse(Fix("fp-qb-weekly.html"), "weekly").Pos, "qb page position");
        Eq(113, Tiers.Parse(Fix("fp-ros-rb.html"), "ros").Players.Count, "ros page count");
        Eq(null, Tiers.Parse("<html>nothing here</html>", "weekly"), "no data block"); Eq(null, Tiers.Parse("", "weekly"), "empty page"); Eq(null, Tiers.Parse("var ecrData = {\"players\":[]};", "weekly"), "no players");
        Eq(null, Tiers.Parse("var ecrData = {\"players\":[{\"player_name\":\"X\",\"player_position_id\":\"RB\"}]};", "weekly"), "missing rank column");
        Eq("empty", Tiers.Invalid(Pg("RB"), 10), "empty is invalid"); Eq(true, Tiers.Invalid(Pg("RB", P(1, "A", "X", "RB", 1)), 10).StartsWith("too few"), "partial is invalid");
        Eq("duplicate or bad rank", Tiers.Invalid(Pg("RB", P(1, "A", "X", "RB", 1), P(2, "B", "X", "RB", 1)), 0), "duplicate ranks"); Eq("ranks out of order", Tiers.Invalid(Pg("RB", P(1, "A", "X", "RB", 2), P(2, "B", "X", "RB", 1)), 0), "out of order");
    }

    // ---------------------------------------------------------------- filters
    static List<TierRow> Sample(out List<Dictionary<string, object>> mine)
    {
        mine = new List<Dictionary<string, object>> { E(101, "Alpha Back", "RB", "DAL", "RB", 90.0, "", "NYG"), E(102, "Bravo Wide", "WR", "NYG", "WR", 80.0, "", "DAL") };
        var other = new List<Dictionary<string, object>> { E(201, "Charlie Back", "RB", "PHI", "RB", 70.0, "", null) };
        var free = new List<Dictionary<string, object>> { E(301, "Delta Back", "RB", "KC", "", 40.0, "QUESTIONABLE", "LV"), E(302, "Echo Wide", "WR", "SEA", "", null, "", null) };
        var rost = new Dictionary<string, List<Dictionary<string, object>>> { { "1", mine }, { "2", other } };
        TierPage rb = Pg("RB", P(1, "Alpha Back", "DAL", "RB", 3), P(2, "Charlie Back", "PHI", "RB", 7), P(3, "Delta Back", "KC", "RB", 9), P(4, "Ghost Back", "TB", "RB", 11));
        TierPage wr = Pg("WR", P(5, "Bravo Wide", "NYG", "WR", 2), P(6, "Echo Wide", "SEA", "WR", 14));
        return Tiers.Rows("weekly", new[] { rb, wr }, Tiers.NewState(), rost, 1, free);
    }

    static string Names(List<TierRow> r) { return string.Join(",", r.Select(x => x.Name).ToArray()); }

    static void Filtering()
    {
        List<Dictionary<string, object>> mine; var rows = Sample(out mine);
        Eq("mine", rows.First(x => x.Name == "Alpha Back").Status, "my player"); Eq("rostered", rows.First(x => x.Name == "Charlie Back").Status, "other team's player"); Eq("free", rows.First(x => x.Name == "Delta Back").Status, "free agent");
        Eq("unmatched", rows.First(x => x.Name == "Ghost Back").Status, "not matched to ESPN");
        Eq("Bravo Wide,Alpha Back,Charlie Back,Delta Back,Ghost Back,Echo Wide", Names(Tiers.Filter(rows, "", "All", "all", "rank")), "all, rank sort (overall by rank)");
        Eq("Alpha Back,Bravo Wide,Charlie Back,Delta Back,Echo Wide,Ghost Back", Names(Tiers.Filter(rows, "", "All", "all", "name")), "alphabetical sort");
        Eq("Alpha Back,Charlie Back,Delta Back,Ghost Back", Names(Tiers.Filter(rows, "", "RB", "all", "rank")), "position filter RB"); Eq("Bravo Wide,Echo Wide", Names(Tiers.Filter(rows, "", "WR", "all", "rank")), "position filter WR");
        Eq("Alpha Back,Charlie Back", Names(Tiers.Filter(rows, "", "RB", "rostered", "rank")), "rostered includes mine, excludes unmatched"); Eq("Delta Back", Names(Tiers.Filter(rows, "", "RB", "free", "rank")), "free agents only");
        Eq("Delta Back,Echo Wide", Names(Tiers.Filter(rows, "", "All", "free", "name")), "free agents all positions, alphabetical");
        Eq("Delta Back", Names(Tiers.Filter(rows, "DELT", "All", "all", "rank")), "search is case-insensitive substring");
        Eq("Alpha Back,Charlie Back,Delta Back,Ghost Back", Names(Tiers.Filter(rows, "back", "RB", "all", "name")), "substring and position combine");
        Eq("Echo Wide", Names(Tiers.Filter(rows, "echo", "WR", "free", "rank")), "search + position + free combined");
        Eq(0, Tiers.Filter(rows, "zzz", "All", "all", "rank").Count, "no results");
        Eq(0, Tiers.Filter(rows, "Ghost", "All", "free", "rank").Count, "unmatched is never a free agent");

        // missing fields are omitted, never zero
        var d = Tiers.Extra(rows.First(x => x.Name == "Echo Wide")); Eq(false, d.ContainsKey("opp"), "no opponent when ESPN has none"); Eq(false, d.ContainsKey("owned"), "no ownership when missing"); Eq(false, d.ContainsKey("injury"), "no injury when missing");
        var d2 = Tiers.Extra(rows.First(x => x.Name == "Delta Back")); Eq("vs LV", d2["opp"], "opponent shown"); Eq(40.0, d2["owned"], "ownership shown"); Eq("QUESTIONABLE", d2["injury"], "injury shown");
    }

    // ---------------------------------------------------------------- pickup comparison
    static List<TierRow> CmpRows(List<Dictionary<string, object>> roster, params TierPlayer[] fa)
    {
        List<TierPlayer> rb = new List<TierPlayer>(), wr = new List<TierPlayer>(), qb = new List<TierPlayer>(), k = new List<TierPlayer>();
        foreach (TierPlayer t in fa) { if (t.Pos == "RB") rb.Add(t); else if (t.Pos == "WR") wr.Add(t); else if (t.Pos == "QB") qb.Add(t); else k.Add(t); }
        List<TierPage> pages = new List<TierPage>(); if (rb.Count > 0) pages.Add(Pg("RB", rb.ToArray())); if (wr.Count > 0) pages.Add(Pg("WR", wr.ToArray())); if (qb.Count > 0) pages.Add(Pg("QB", qb.ToArray())); if (k.Count > 0) pages.Add(Pg("K", k.ToArray()));
        var free = new List<Dictionary<string, object>> { E(900, "Free RB", "RB", "KC", "", null, "", null), E(901, "Free QB", "QB", "KC", "", null, "", null), E(902, "Free K", "K", "KC", "", null, "", null), E(903, "Free WR", "WR", "KC", "", null, "", null) };
        return Tiers.Rows("weekly", pages, Tiers.NewState(), new Dictionary<string, List<Dictionary<string, object>>> { { "1", roster } }, 1, free);
    }

    static void Comparison()
    {
        var roster = new List<Dictionary<string, object>> {
            E(1, "RB One", "RB", "DAL", "RB", null, "", null), E(2, "RB Two", "RB", "DAL", "RB", null, "", null), E(3, "Flex RB", "RB", "DAL", "FLEX", null, "", null), E(4, "Bench RB", "RB", "DAL", "BENCH", null, "", null),
            E(5, "WR One", "WR", "DAL", "WR", null, "", null), E(6, "Flex WR", "WR", "DAL", "RB/WR", null, "", null), E(7, "QB One", "QB", "DAL", "QB", null, "", null), E(8, "Super QB", "QB", "DAL", "OP", null, "", null) };
        TierPlayer fr = P(900, "Free RB", "KC", "RB", 8);
        var rows = CmpRows(roster, P(1, "RB One", "DAL", "RB", 3), P(2, "RB Two", "DAL", "RB", 20), P(3, "Flex RB", "DAL", "RB", 30), P(4, "Bench RB", "DAL", "RB", 99), fr,
            P(5, "WR One", "DAL", "WR", 4), P(6, "Flex WR", "DAL", "WR", 70), P(903, "Free WR", "KC", "WR", 10), P(7, "QB One", "DAL", "QB", 6), P(8, "Super QB", "DAL", "QB", 25), P(901, "Free QB", "KC", "QB", 12), P(902, "Free K", "KC", "K", 4));
        var c = Tiers.Compare(rows.First(x => x.Name == "Free RB"), rows, roster);
        Eq(true, c["available"], "RB comparison available"); Eq("Flex RB", c["worstName"], "worst RB starter is the FLEX occupant (bench RB ignored)"); Eq("FLEX", c["worstSlot"], "slot shown"); Eq(22, c["diff"], "rank difference 30 - 8"); Eq("Ranks 22 spots higher", c["text"], "positive wording"); Eq(true, c["outranks"], "outranks a starter");
        var w = Tiers.Compare(rows.First(x => x.Name == "Free WR"), rows, roster); Eq("Flex WR", w["worstName"], "WR compares with WR in RB/WR slot, never with RBs"); Eq("Ranks 60 spots higher", w["text"], "WR wording");
        var q = Tiers.Compare(rows.First(x => x.Name == "Free QB"), rows, roster); Eq("Super QB", q["worstName"], "QB in a superflex slot counts"); Eq("OP", q["worstSlot"], "superflex slot shown");
        var k = Tiers.Compare(rows.First(x => x.Name == "Free K"), rows, roster); Eq(false, k["available"], "no starter at position"); Eq("No starter at this position.", k["reason"], "reason text");
        var low = CmpRows(roster, P(1, "RB One", "DAL", "RB", 3), P(2, "RB Two", "DAL", "RB", 20), P(3, "Flex RB", "DAL", "RB", 30), P(900, "Free RB", "KC", "RB", 33));
        var lc = Tiers.Compare(low.First(x => x.Name == "Free RB"), low, roster); Eq("Ranks 3 spots lower", lc["text"], "negative wording"); Eq(false, lc["outranks"], "does not outrank");
        var one = CmpRows(roster, P(1, "RB One", "DAL", "RB", 3), P(900, "Free RB", "KC", "RB", 2)); var oc = Tiers.Compare(one.First(x => x.Name == "Free RB"), one, roster);
        Eq("RB One", oc["worstName"], "unranked starters are left out"); Eq(2, oc["left"], "and counted");
        var none = CmpRows(roster, P(900, "Free RB", "KC", "RB", 2)); Eq(false, Tiers.Compare(none[0], none, roster)["available"], "no ranked starter means unavailable");
        Eq(false, Tiers.Compare(rows.First(x => x.Name == "RB One"), rows, roster)["available"], "only free agents are compared");
        TierRow ghost = new TierRow { Name = "Ghost", Pos = "RB", Rank = 1, Status = "unmatched" }; Eq(false, Tiers.Compare(ghost, rows, roster)["available"], "unmatched player is not compared");
    }

    // ---------------------------------------------------------------- refresh reliability
    static void Refresh()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "fa_tstore_" + Guid.NewGuid().ToString("N")); long now = 1000000000000; string rb = Fix("fp-rb-weekly.html"), ros = Fix("fp-ros-rb.html");
        FetchResult next = null; int calls = 0; string lastUrl = "";
        TiersStore s = new TiersStore(tmp); s.Now = delegate { return now; }; s.Fetch = delegate(string url, string etag, string lm) { calls++; lastUrl = url; return next; };
        string[] rbOnly = { "RB" };

        next = new FetchResult { Status = 200, Body = rb, ETag = "abc" };
        Eq("ok", s.Refresh("weekly", rbOnly, 0.5, false), "first refresh works"); Eq("https://www.fantasypros.com/nfl/rankings/half-point-ppr-rb.php", lastUrl, "fetched the right page"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "cached"); Eq(true, s.FreshThisRun("weekly"), "just updated this run");
        TiersStore re = new TiersStore(tmp); Eq(106, re.Pages("weekly", rbOnly)[0].Players.Count, "cache survives a restart"); Eq(false, re.FreshThisRun("weekly"), "loaded from disk is labelled cached");

        now += Tiers.AutoMs - 1000; calls = 0; Eq("notdue", s.Refresh("weekly", rbOnly, 0.5, false), "auto refresh not due before 6 hours"); Eq(0, calls, "no request made when not due");
        now += 2000; next = new FetchResult { Status = 0 }; Eq("failed", s.Refresh("weekly", rbOnly, 0.5, false), "network failure"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "failed fetch keeps the cache"); Eq("failed", s.BannerKind, "banner says failed");
        Eq("notdue", s.Refresh("weekly", rbOnly, 0.5, false), "backs off after a failure");
        now += 3L * 3600 * 1000; next = new FetchResult { Status = 200, Body = "" }; s.NextTryMs = 0; Eq("format", s.Refresh("weekly", rbOnly, 0.5, false), "empty response is rejected"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "empty response keeps the cache");
        s.NextTryMs = 0; next = new FetchResult { Status = 200, Body = "<html><body>New design, no data</body></html>" }; Eq("format", s.Refresh("weekly", rbOnly, 0.5, false), "changed structure"); Eq("format", s.BannerKind, "banner says format changed"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "cache kept when page changed");
        TierPage small = Pg("RB", P(1, "Only One", "DAL", "RB", 1)); string smallHtml = "var ecrData = {\"position_id\":\"RB\",\"players\":[{\"player_id\":1,\"player_name\":\"Only One\",\"player_team_id\":\"DAL\",\"player_position_id\":\"RB\",\"rank_ecr\":1}]};";
        s.NextTryMs = 0; next = new FetchResult { Status = 200, Body = smallHtml }; Eq("failed", s.Refresh("weekly", rbOnly, 0.5, false), "partial response is rejected"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "partial response keeps the cache");
        s.NextTryMs = 0; next = new FetchResult { Status = 200, Body = Fix("fp-qb-weekly.html") }; Eq("format", s.Refresh("weekly", rbOnly, 0.5, false), "wrong position page is rejected");
        s.NextTryMs = 0; next = new FetchResult { Status = 304 }; long before = s.LastOk("weekly"); now += 100; Eq("ok", s.Refresh("weekly", rbOnly, 0.5, false), "not modified counts as fresh"); Eq(true, s.LastOk("weekly") > before, "last update time moves on 304"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "304 keeps the data"); Eq("", s.BannerKind, "banner cleared after success");

        // manual refresh limit, and ROS is separate from weekly
        now += 10; next = new FetchResult { Status = 200, Body = rb }; Eq("ok", s.Refresh("weekly", rbOnly, 0.5, true), "manual refresh allowed"); long t0 = now;
        now = t0 + 14 * 60 * 1000; Eq("recent", s.Refresh("weekly", rbOnly, 0.5, true), "second manual refresh within 15 minutes is refused"); now = t0 + 16 * 60 * 1000; Eq("ok", s.Refresh("weekly", rbOnly, 0.5, true), "allowed after 15 minutes");
        next = new FetchResult { Status = 200, Body = ros }; now += 16 * 60 * 1000; Eq("ok", s.Refresh("ros", rbOnly, 0.5, true), "ROS refresh"); Eq("https://www.fantasypros.com/nfl/rankings/ros-half-point-ppr-rb.php", lastUrl, "ROS url"); Eq(113, s.Pages("ros", rbOnly)[0].Players.Count, "ROS cached apart from weekly"); Eq(106, s.Pages("weekly", rbOnly)[0].Players.Count, "weekly untouched");
        Eq(true, Tiers.AutoDue(0, now), "no cache: due"); Eq(false, Tiers.AutoDue(now - Tiers.AutoMs + 1, now), "just under 6 hours: not due"); Eq(true, Tiers.AutoDue(now - Tiers.AutoMs, now), "6 hours: due"); Eq(true, Tiers.NextTryAfterFailure(1, now) < Tiers.NextTryAfterFailure(3, now), "back-off grows");
        // a corrupt cache file starts empty instead of crashing
        File.WriteAllText(Path.Combine(tmp, "tiers-cache.json"), "{not json"); Eq(0, new TiersStore(tmp).Pages("weekly", rbOnly).Count, "corrupt cache file is ignored");
        try { Directory.Delete(tmp, true); } catch { }
    }
}

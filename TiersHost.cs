using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

// The Tiers tab's side of MainForm: answers the page's tiers messages from the cache, refreshes FantasyPros and the ESPN free-agent list in the background.
partial class MainForm
{
    TiersStore tiers; List<Dictionary<string, object>> faPool; long faPoolMs; bool faBusy; string tiersMode = ""; // tiersMode is set once the tab has been opened: until then nothing is fetched
    const long FaMs = 15L * 60 * 1000;

    TiersStore TS
    {
        get
        {
            if (tiers == null) { tiers = new TiersStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FantasyAssistant")); tiers.Fetch = TiersNet.Fetch; }
            return tiers;
        }
    }

    // positions that appear on any team in this league, in the usual order
    List<string> TierPositions()
    {
        HashSet<string> have = new HashSet<string>();
        Dictionary<string, object> rosters = snapshot == null ? null : snapshot["rosters"] as Dictionary<string, object>;
        if (rosters != null) foreach (object list in rosters.Values) foreach (object p in (List<object>)list) have.Add(Tiers.NormPos(Json.Str(((Dictionary<string, object>)p)["pos"])));
        List<string> r = new List<string>(); foreach (string p in Tiers.AllPos) if (have.Contains(p)) r.Add(p);
        return r;
    }

    double? LeagueRec()
    {
        object o = snapshot == null ? null : Json.Get(snapshot, "league", "rec"); return o == null ? (double?)null : Json.Num(o);
    }

    Dictionary<string, List<Dictionary<string, object>>> RostersByTeam()
    {
        Dictionary<string, List<Dictionary<string, object>>> r = new Dictionary<string, List<Dictionary<string, object>>>();
        Dictionary<string, object> rosters = snapshot == null ? null : snapshot["rosters"] as Dictionary<string, object>;
        if (rosters != null) foreach (KeyValuePair<string, object> kv in rosters) { List<Dictionary<string, object>> l = new List<Dictionary<string, object>>(); foreach (object p in (List<object>)kv.Value) l.Add((Dictionary<string, object>)p); r[kv.Key] = l; }
        return r;
    }


    // ---------------------------------------------------------------- page -> app
    void TiersView(Command c)
    {
        try { TiersViewCore(c); } catch (Exception) { Respond(c, false, null, "Could not build the tier list from the saved data."); }
    }

    void TiersViewCore(Command c)
    {
        if (snapshot == null) { Respond(c, false, null, "League data is not loaded yet."); return; }
        tiersMode = c.Mode; List<string> positions = TierPositions(); TiersStore s = TS;
        if (faPool == null || NowMs() - faPoolMs > FaMs) LoadFreeAgents();
        if (Tiers.AutoDue(s.LastOk(c.Mode), NowMs()) && !s.Busy) StartTiers(c.Mode, false);
        List<Dictionary<string, object>> mine = RostersByTeam().ContainsKey(snapshot["myTeamId"].ToString()) ? RostersByTeam()[snapshot["myTeamId"].ToString()] : new List<Dictionary<string, object>>();
        List<TierRow> all = Tiers.Rows(c.Mode, s.Pages(c.Mode, positions), s.State, RostersByTeam(), (int)Json.Num(snapshot["myTeamId"]), faPool);
        List<TierRow> shown = Tiers.Filter(all, c.Q, c.Pos, c.Roster, c.Sort);
        List<object> rows = new List<object>();
        foreach (TierRow r in shown)
        {
            Dictionary<string, object> o = new Dictionary<string, object> { { "id", r.Id }, { "name", r.Name }, { "team", r.Team }, { "pos", r.Pos }, { "rank", r.Rank }, { "letter", r.Letter }, { "status", r.Status }, { "espnId", r.EspnId },
                { "ave", r.Ave }, { "best", r.Best }, { "worst", r.Worst } };
            if (r.HasDelta) o["delta"] = r.Delta;
            if (r.ChipFrom != "") o["chipFrom"] = r.ChipFrom;
            Dictionary<string, object> extra = Tiers.Extra(r); if (extra.Count > 0) o["extra"] = extra;
            if (r.Status == "free") { Dictionary<string, object> cmp = Tiers.Compare(r, all, mine); o["cmp"] = cmp; if (cmp.ContainsKey("outranks") && (bool)cmp["outranks"]) o["outranks"] = true; }
            rows.Add(o);
        }
        long lastOk = s.LastOk(c.Mode); long next = s.LastManualMs == 0 ? 0 : s.LastManualMs + Tiers.ManualMs;
        Respond(c, true, new Dictionary<string, object> {
            { "mode", c.Mode }, { "positions", positions }, { "rows", rows }, { "total", all.Count }, { "shown", rows.Count },
            { "lastOk", lastOk == 0 ? null : (object)lastOk }, { "source", lastOk == 0 ? "none" : s.FreshThisRun(c.Mode) ? "fresh" : "cached" },
            { "banner", s.BannerKind == "" ? null : (object)new Dictionary<string, object> { { "kind", s.BannerKind }, { "at", s.BannerMs } } },
            { "busy", s.Busy }, { "nextManualMs", next > NowMs() ? (object)next : null }, { "freeLoaded", faPool != null }, { "sample", s.Pages(c.Mode, positions).Count } }, null);
    }

    void TiersRefresh(Command c)
    {
        if (snapshot == null) { Respond(c, false, null, "League data is not loaded yet."); return; }
        tiersMode = c.Mode;
        if (TS.Busy) { Respond(c, true, new Dictionary<string, object> { { "started", false }, { "reason", "busy" } }, null); return; }
        if (c.Manual && !Tiers.ManualAllowed(TS.LastManualMs, NowMs())) { Respond(c, true, new Dictionary<string, object> { { "started", false }, { "reason", "recent" } }, null); return; }
        StartTiers(c.Mode, c.Manual); Respond(c, true, new Dictionary<string, object> { { "started", true } }, null);
    }

    // ---------------------------------------------------------------- background work
    void TiersAuto() { if (tiersMode != "" && snapshot != null) StartTiers(tiersMode, false); } // the store itself says "notdue" unless the cache is over 6 hours old

    void StartTiers(string mode, bool manual)
    {
        List<string> positions = TierPositions(); double? rec = LeagueRec(); TiersStore s = TS;
        if (positions.Count == 0) return;
        Thread t = new Thread(delegate()
        {
            string result = "failed";
            try { result = s.Refresh(mode, positions, rec, manual); } catch (Exception) { }
            Ui(delegate { Post(new Dictionary<string, object> { { "type", "tiersChanged" }, { "mode", mode }, { "result", result } }); });
        }) { IsBackground = true };
        t.Start();
    }

    // ESPN's free agents and waiver players for every position, so FantasyPros names can be told apart from "not matched to ESPN".
    void LoadFreeAgents()
    {
        if (faBusy || snapshot == null || proJson == null) return;
        faBusy = true; AppSettings s = cur; string pj = proJson; int week = snapWeek; List<string> positions = TierPositions();
        Thread t = new Thread(delegate()
        {
            List<Dictionary<string, object>> all = new List<Dictionary<string, object>>(); bool ok = true;
            try
            {
                ProInfo pro = ProInfo.Parse(pj).WithSeason(s.Year);
                foreach (string pos in positions)
                    all.AddRange(Snapshot.PlayerList(EspnClient.GetPlayersRaw(s, week, null, pos == "DST" ? "D/ST" : pos, 150), week, pro, 150));
            }
            catch (Exception) { ok = false; }
            Ui(delegate { faBusy = false; if (ok) { faPool = all; faPoolMs = NowMs(); Post(new Dictionary<string, object> { { "type", "tiersChanged" }, { "mode", tiersMode }, { "result", "free" } }); } else if (faPool == null) faPoolMs = NowMs() - FaMs + 60000; }); // on failure try again in a minute
        }) { IsBackground = true };
        t.Start();
    }
}

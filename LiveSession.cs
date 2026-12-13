using System;
using System.Collections.Generic;

// One poll cycle of the Games tab, without threads or network: scoreboard JSON in, a {type:"live"} message out.
// LivePoller does the fetching and the timing; everything that decides what to show lives here so it can be tested.
class LiveSession
{
    readonly Dictionary<string, LiveGameState> states = new Dictionary<string, LiveGameState>();
    readonly Dictionary<string, Dictionary<string, object>> finalDetail = new Dictionary<string, Dictionary<string, object>>();
    readonly Dictionary<string, Dictionary<string, object>> lastDetail = new Dictionary<string, Dictionary<string, object>>();
    List<Dictionary<string, object>> games = new List<Dictionary<string, object>>();
    List<Dictionary<string, object>> others = new List<Dictionary<string, object>>();   // games without my starters: scoreboard facts only, no summary requests
    DateTime lastOk, lastRun = DateTime.MinValue;
    bool needReprime;

    public readonly PointsWatch Watch = new PointsWatch();
    public bool EarlyRefreshWanted;     // a starter touchdown just happened: ask for a fantasy refresh (the poller rate-limits it)
    public int NextSeconds = Live.IdleSeconds;
    public bool AnyLive { get { return Live.AnyLive(games); } }

    public LiveSession(DateTime nowUtc) { lastOk = nowUtc; }

    // scoreboardJson == null means the request failed. freshActuals is non-null only when a new fantasy refresh arrived since the last cycle.
    public Dictionary<string, object> Run(string scoreboardJson, double scoreboardMs, Func<string, string> fetchSummary, List<LiveStarter> mine, DateTime now, long fantasyUpdatedMs, Dictionary<long, double> freshActuals)
    {
        if (mine == null) mine = new List<LiveStarter>();
        // woke from sleep: whatever happened meanwhile must not celebrate
        if (lastRun != DateTime.MinValue && (now - lastRun).TotalSeconds > 120) states.Clear();
        lastRun = now;

        string error = null; bool failed = scoreboardJson == null;
        List<Dictionary<string, object>> fresh = null;
        if (!failed)
        {
            fresh = Live.Games(scoreboardJson, mine);
            if (fresh == null) { failed = true; error = "ESPN's live scores did not look as expected. Showing the last known data."; }
        }
        else error = "Could not reach ESPN's live scores. Showing the last known data.";

        List<LiveEvent> events = new List<LiveEvent>();
        if (failed)
        {
            if (Live.IsDelayed(lastOk, now)) needReprime = true;
        }
        else
        {
            lastOk = now;
            if (needReprime) { states.Clear(); needReprime = false; }
            games = fresh;
            others = Live.Others(scoreboardJson, mine) ?? new List<Dictionary<string, object>>();
            foreach (Dictionary<string, object> card in games) UpdateGame(card, fetchSummary, mine, events, now);
        }

        // fantasy points: a new refresh may turn a touchdown into a real +X.X
        List<object> deltas = new List<object>();
        if (freshActuals != null)
            foreach (KeyValuePair<long, double> d in Watch.Update(freshActuals, now))
                deltas.Add(new Dictionary<string, object> { { "id", d.Key }, { "delta", d.Value } });
        else Watch.Update(new Dictionary<long, double>(), now);   // lets watches expire after 90 s

        bool slow = !failed && Live.IsSlow(scoreboardMs);
        List<Dictionary<string, object>> every = new List<Dictionary<string, object>>(games); every.AddRange(others);
        NextSeconds = Live.NextInterval(every, failed, slow);

        List<object> ev = new List<object>();
        foreach (LiveEvent e in events) ev.Add(e.ToDict());
        Dictionary<string, object> msg = new Dictionary<string, object>();
        msg["type"] = "live"; msg["games"] = games; msg["others"] = others; msg["events"] = ev; msg["deltas"] = deltas;
        msg["delayed"] = Live.IsDelayed(lastOk, now); msg["error"] = error; msg["simulated"] = false;
        msg["fantasyUpdated"] = fantasyUpdatedMs == 0 ? null : (object)fantasyUpdatedMs;
        return msg;
    }

    void UpdateGame(Dictionary<string, object> card, Func<string, string> fetchSummary, List<LiveStarter> mine, List<LiveEvent> events, DateTime now)
    {
        string id = Json.Str(card["id"]), state = Json.Str(card["state"]);
        if (state == "upcoming") return;
        Dictionary<string, object> cached;
        if (state == "final" && finalDetail.TryGetValue(id, out cached)) { Attach(card, cached); return; }   // final: never polled again

        LiveGameState st;
        if (!states.TryGetValue(id, out st)) { st = new LiveGameState(); states[id] = st; }
        string json = null;
        try { json = fetchSummary(id); } catch (Exception) { }
        List<LiveEvent> evs = json == null ? null : Live.NewEvents(st, json, mine);
        if (evs == null)
        {   // summary unavailable or malformed: keep the last good detail, show the scoreboard facts only
            if (lastDetail.TryGetValue(id, out cached)) Attach(card, cached);
            return;
        }
        foreach (LiveEvent m in st.NewMarks) { m.GameId = id; events.Add(m); }   // TD/FG field marks and their reversals
        foreach (LiveEvent e in evs)
        {
            e.GameId = id; events.Add(e);
            if (e.Type == "touchdown" && e.Mine)
            {
                EarlyRefreshWanted = true;
                foreach (long pid in new[] { e.PlayerId, e.Player2Id })
                    if (pid != 0) { LiveStarter s = mine.Find(delegate (LiveStarter x) { return x.Id == pid; }); Watch.Add(pid, s != null ? s.Actual : 0, now); }
            }
        }
        Dictionary<string, object> detail = Live.Detail(json, mine);
        if (detail == null) return;
        lastDetail[id] = detail;
        Live.FillField(card, json);
        Live.FillLastPass(card, json);
        if (state == "final") finalDetail[id] = detail;
        Attach(card, detail);
    }

    static void Attach(Dictionary<string, object> card, Dictionary<string, object> detail)
    {
        object v;
        if (detail.TryGetValue("scoring", out v)) card["scoring"] = v;
        if (detail.TryGetValue("plays", out v)) card["plays"] = v;
        if (detail.TryGetValue("stats", out v)) card["stats"] = v;
        if (detail.TryGetValue("lastPlay", out v)) card["last"] = v;
    }
}

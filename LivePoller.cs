using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Runs LiveSession on a background thread: one request at a time (so nothing overlaps and nothing arrives out of order),
// public ESPN scoreboard + game summaries, plus a rate-limited refresh of my fantasy points. The page never fetches anything.
// The public score feeds get NO cookies; the sign-in cookies only ever go to the fantasy league request.
class LivePoller
{
    const string ScoreboardUrl = "https://site.api.espn.com/apis/site/v2/sports/football/nfl/scoreboard";
    const string SummaryUrl = "https://site.api.espn.com/apis/site/v2/sports/football/nfl/summary?event=";
    const int RegularFantasySeconds = 60, TrySeconds = 15;

    readonly Func<List<LiveStarter>> starters;     // my current starting lineup; null until the first snapshot exists
    readonly Func<AppSettings> settings;
    readonly Func<string> proJson;                 // cached pro-team data the fantasy refresh needs
    readonly Func<long> snapshotMs;                // when the roster snapshot was fetched
    readonly Action<Dictionary<string, object>> post;
    readonly ManualResetEvent wake = new ManualResetEvent(false);
    readonly object sync = new object();
    LiveSession session;
    Thread thread;
    volatile bool stopping;
    Dictionary<string, object> lastMessage;

    // fantasy refresh state (worker thread writes, poll thread reads, under sync)
    bool fantasyBusy;
    DateTime lastFantasyTry = DateTime.MinValue;
    long fantasyMs;
    Dictionary<long, double> actuals = new Dictionary<long, double>();
    Dictionary<long, double> freshActuals;

    public LivePoller(Func<List<LiveStarter>> starters, Func<AppSettings> settings, Func<string> proJson, Func<long> snapshotMs, Action<Dictionary<string, object>> post)
    {
        this.starters = starters; this.settings = settings; this.proJson = proJson; this.snapshotMs = snapshotMs; this.post = post;
    }

    public void Start()
    {
        if (thread != null) return;
        session = new LiveSession(DateTime.UtcNow);
        thread = new Thread(Run) { IsBackground = true, Name = "LivePoller" };
        thread.Start();
    }
    public void Stop() { stopping = true; wake.Set(); }
    // Team stats + injuries for a game whose Details panel is open (the page asks every 15 s while it is open, nothing otherwise).
    // One request at a time and at most one per game per 10 s. It does not touch the poll loop's state, so it cannot disturb live events.
    bool extraBusy; readonly Dictionary<string, DateTime> extraAt = new Dictionary<string, DateTime>();
    public void RequestExtra(string gameId)
    {
        if (!Regex.IsMatch(gameId ?? "", @"^\d{1,12}$")) return;
        lock (sync)
        {
            DateTime t;
            if (extraBusy || (extraAt.TryGetValue(gameId, out t) && (DateTime.UtcNow - t).TotalSeconds < 10)) return;
            extraBusy = true; extraAt[gameId] = DateTime.UtcNow;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                Dictionary<string, object> x = Live.GameExtra(FetchSummary(gameId));
                if (x != null) { x["type"] = "gameExtra"; x["gameId"] = gameId; post(x); }
            }
            catch (Exception) { }   // no panel update this time; the page asks again in 15 s
            finally { lock (sync) extraBusy = false; }
        });
    }

    // The page just (re)loaded: give it the latest message right away instead of waiting up to a minute.
    public void Resend() { Dictionary<string, object> m = lastMessage; if (m != null) post(m); }

    void Run()
    {
        while (!stopping)
        {
            int wait = 3000;
            try { wait = Tick(); } catch (Exception) { wait = Live.TroubleSeconds * 1000; }
            wake.WaitOne(wait); wake.Reset();
        }
    }

    int Tick()
    {
        List<LiveStarter> mine = starters();
        if (mine == null) return 3000;                       // roster not loaded yet
        // my latest real fantasy totals override the (older) snapshot numbers
        Dictionary<long, double> a; Dictionary<long, double> fresh; long fMs;
        lock (sync) { a = actuals; fresh = freshActuals; freshActuals = null; fMs = fantasyMs; }
        foreach (LiveStarter s in mine) { double v; if (a.TryGetValue(s.Id, out v)) { s.Actual = v; s.HasActual = true; } }

        string board = null; double ms = 0;
        Stopwatch sw = Stopwatch.StartNew();
        try { board = GetPublic(ScoreboardUrl); } catch (Exception) { board = null; }
        ms = sw.Elapsed.TotalMilliseconds;

        DateTime now = DateTime.UtcNow;
        long updated = Math.Max(fMs, snapshotMs());
        Dictionary<string, object> msg = session.Run(board, ms, FetchSummary, mine, now, updated, fresh);
        lastMessage = msg; post(msg);

        MaybeRefreshFantasy(now);
        return session.NextSeconds * 1000;
    }

    static string FetchSummary(string eventId)
    {
        if (!Regex.IsMatch(eventId ?? "", @"^\d{1,12}$")) throw new ArgumentException("bad event id");
        return GetPublic(SummaryUrl + eventId);
    }

    static string GetPublic(string url)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
        r.Timeout = 8000; r.ReadWriteTimeout = 8000; r.UserAgent = "Mozilla/5.0"; r.Accept = "application/json";
        r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        using (WebResponse resp = r.GetResponse())
        using (StreamReader rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            return rd.ReadToEnd();
    }

    // Fantasy totals come from the whole league response (about 4 MB), so: about once a minute while a game is live,
    // plus one early request after my starter scores, never more than once per 15 s, never two at once.
    void MaybeRefreshFantasy(DateTime now)
    {
        if (!session.AnyLive) { session.EarlyRefreshWanted = false; return; }
        AppSettings s = settings(); string pro = proJson();
        if (s == null || s.MissingMessage() != null || pro == null) return;
        lock (sync)
        {
            if (fantasyBusy) return;
            double since = (now - lastFantasyTry).TotalSeconds;
            bool due = since >= RegularFantasySeconds || (session.EarlyRefreshWanted && Live.MayRefreshEarly(lastFantasyTry, now));
            if (!due) return;
            fantasyBusy = true; lastFantasyTry = now; session.EarlyRefreshWanted = false;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                Dictionary<string, object> snap = Snapshot.Build(EspnClient.GetLeagueRaw(s), pro, s.TeamId);
                Dictionary<long, double> d = new Dictionary<long, double>();
                foreach (object row in Json.List(snap["roster"]))
                {
                    object act = Json.Get(row, "actual"), id = Json.Get(row, "id");
                    if (act != null && id != null) d[(long)Json.Num(id)] = Json.Num(act);
                }
                lock (sync) { actuals = d; freshActuals = d; fantasyMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
            }
            catch (Exception) { /* keep the last good numbers; the page already shows how old they are */ }
            finally { lock (sync) { fantasyBusy = false; } wake.Set(); }
        });
    }
}

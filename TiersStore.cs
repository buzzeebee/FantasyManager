using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

class FetchResult { public int Status; public string Body = "", ETag = "", LastMod = ""; } // Status 0 = could not reach the site

class TierCacheEntry { public TierPage Page; public long FetchedMs; public string ETag = "", LastMod = ""; }

// Keeps the last good rankings on disk and refreshes them politely. A failed, empty, partial or odd-looking response never replaces what is cached.
class TiersStore
{
    public Func<string, string, string, FetchResult> Fetch; // url, etag, last-modified
    public Func<long> Now = delegate { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; };
    readonly string dir; readonly object gate = new object();
    public Dictionary<string, Dictionary<string, TierCacheEntry>> Cache = new Dictionary<string, Dictionary<string, TierCacheEntry>>(); // mode -> position -> entry
    public Dictionary<string, Dictionary<long, Tiers.PState>> State = Tiers.NewState();
    public string BannerKind = ""; public long BannerMs; // "failed" | "format" | ""
    public int Failures; public long NextTryMs, LastManualMs; public bool Busy;
    readonly Dictionary<string, long> freshMs = new Dictionary<string, long>(); // mode -> when this run of the app last got new data

    public TiersStore(string folder) { dir = folder; Load(); }
    string CachePath { get { return Path.Combine(dir, "tiers-cache.json"); } }
    string StatePath { get { return Path.Combine(dir, "tiers-state.json"); } }

    // ---------------------------------------------------------------- disk
    static Dictionary<string, object> PageObj(TierPage p)
    {
        List<object> pl = new List<object>();
        foreach (TierPlayer t in p.Players)
            pl.Add(new Dictionary<string, object> { { "id", t.Id }, { "n", t.Name }, { "t", t.Team }, { "p", t.Pos }, { "r", t.Rank }, { "a", t.Ave }, { "b", t.Best }, { "w", t.Worst }, { "y", t.Bye }, { "o", t.Opp } });
        return new Dictionary<string, object> { { "pos", p.Pos }, { "mode", p.Mode }, { "ts", p.UpdatedTs }, { "ex", p.Experts }, { "players", pl } };
    }

    static TierPage PageFrom(object o)
    {
        TierPage p = new TierPage { Pos = Json.Str(Json.Get(o, "pos")), Mode = Json.Str(Json.Get(o, "mode")), UpdatedTs = (long)Json.Num(Json.Get(o, "ts")), Experts = (int)Json.Num(Json.Get(o, "ex")) };
        foreach (object x in Json.List(Json.Get(o, "players")))
            p.Players.Add(new TierPlayer { Id = (long)Json.Num(Json.Get(x, "id")), Name = Json.Str(Json.Get(x, "n")), Team = Json.Str(Json.Get(x, "t")), Pos = Json.Str(Json.Get(x, "p")), Rank = (int)Json.Num(Json.Get(x, "r")),
                Ave = Json.Num(Json.Get(x, "a")), Best = Json.Num(Json.Get(x, "b")), Worst = Json.Num(Json.Get(x, "w")), Bye = (int)Json.Num(Json.Get(x, "y")), Opp = Json.Str(Json.Get(x, "o")) });
        return p;
    }

    void Load()
    {
        try
        {
            if (File.Exists(CachePath))
            {
                object d = Json.Parse(File.ReadAllText(CachePath, Encoding.UTF8));
                IDictionary<string, object> modes = Json.Get(d, "modes") as IDictionary<string, object>;
                if (modes != null) foreach (KeyValuePair<string, object> m in modes)
                {
                    Dictionary<string, TierCacheEntry> byPos = new Dictionary<string, TierCacheEntry>(); IDictionary<string, object> ps = m.Value as IDictionary<string, object>; if (ps == null) continue;
                    foreach (KeyValuePair<string, object> e in ps)
                    {
                        TierPage pg = PageFrom(Json.Get(e.Value, "page")); if (pg.Players.Count == 0) continue;
                        byPos[e.Key] = new TierCacheEntry { Page = pg, FetchedMs = (long)Json.Num(Json.Get(e.Value, "at")), ETag = Json.Str(Json.Get(e.Value, "etag")), LastMod = Json.Str(Json.Get(e.Value, "lm")) };
                    }
                    Cache[m.Key] = byPos;
                }
                BannerKind = Json.Str(Json.Get(d, "banner")); BannerMs = (long)Json.Num(Json.Get(d, "bannerAt"));
            }
        }
        catch { Cache = new Dictionary<string, Dictionary<string, TierCacheEntry>>(); BannerKind = ""; } // corrupt file = start empty
        try
        {
            if (File.Exists(StatePath))
            {
                object d = Json.Parse(File.ReadAllText(StatePath, Encoding.UTF8)); IDictionary<string, object> top = d as IDictionary<string, object>;
                if (top != null) foreach (KeyValuePair<string, object> k in top)
                {
                    Dictionary<long, Tiers.PState> m = new Dictionary<long, Tiers.PState>(); IDictionary<string, object> pl = k.Value as IDictionary<string, object>; if (pl == null) continue;
                    foreach (KeyValuePair<string, object> e in pl)
                    {
                        long id; if (!long.TryParse(e.Key, out id)) continue;
                        m[id] = new Tiers.PState { Tier = (int)Json.Num(Json.Get(e.Value, "t")), Rank = (int)Json.Num(Json.Get(e.Value, "r")), Delta = (int)Json.Num(Json.Get(e.Value, "d")), ChipFrom = Json.Get(e.Value, "c") == null ? -1 : (int)Json.Num(Json.Get(e.Value, "c")) };
                    }
                    State[k.Key] = m;
                }
            }
        }
        catch { State = Tiers.NewState(); }
    }

    static void WriteAtomic(string path, string text)
    {
        string tmp = path + ".tmp"; File.WriteAllText(tmp, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(tmp, path);
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(dir);
            Dictionary<string, object> modes = new Dictionary<string, object>();
            foreach (KeyValuePair<string, Dictionary<string, TierCacheEntry>> m in Cache)
            {
                Dictionary<string, object> byPos = new Dictionary<string, object>();
                foreach (KeyValuePair<string, TierCacheEntry> e in m.Value)
                    byPos[e.Key] = new Dictionary<string, object> { { "page", PageObj(e.Value.Page) }, { "at", e.Value.FetchedMs }, { "etag", e.Value.ETag }, { "lm", e.Value.LastMod } };
                modes[m.Key] = byPos;
            }
            WriteAtomic(CachePath, Json.Serialize(new Dictionary<string, object> { { "modes", modes }, { "banner", BannerKind }, { "bannerAt", BannerMs } }));
            Dictionary<string, object> st = new Dictionary<string, object>();
            foreach (KeyValuePair<string, Dictionary<long, Tiers.PState>> k in State)
            {
                Dictionary<string, object> pl = new Dictionary<string, object>();
                foreach (KeyValuePair<long, Tiers.PState> e in k.Value) pl[e.Key.ToString()] = new Dictionary<string, object> { { "t", e.Value.Tier }, { "r", e.Value.Rank }, { "d", e.Value.Delta }, { "c", e.Value.ChipFrom >= 0 ? (object)e.Value.ChipFrom : null } };
                st[k.Key] = pl;
            }
            WriteAtomic(StatePath, Json.Serialize(st));
        }
        catch (Exception ex) { if (Environment.GetEnvironmentVariable("FF_DEBUG") == "1") Console.WriteLine("save failed: " + ex.Message); } // a failed save only loses stability across a restart
    }

    public void Wipe()
    {
        lock (gate) { Cache.Clear(); State = Tiers.NewState(); BannerKind = ""; try { if (File.Exists(CachePath)) File.Delete(CachePath); if (File.Exists(StatePath)) File.Delete(StatePath); } catch { } }
    }

    // ---------------------------------------------------------------- reading
    public List<TierPage> Pages(string mode, IEnumerable<string> positions)
    {
        List<TierPage> r = new List<TierPage>(); Dictionary<string, TierCacheEntry> m;
        lock (gate) { if (!Cache.TryGetValue(mode, out m)) return r; foreach (string p in positions) { TierCacheEntry e; if (m.TryGetValue(p, out e)) r.Add(e.Page); } }
        return r;
    }

    // when this mode last got good data (newest position)
    public long LastOk(string mode)
    {
        long best = 0; Dictionary<string, TierCacheEntry> m;
        lock (gate) { if (Cache.TryGetValue(mode, out m)) foreach (TierCacheEntry e in m.Values) if (e.FetchedMs > best) best = e.FetchedMs; }
        return best;
    }

    public bool FreshThisRun(string mode) { lock (gate) { return freshMs.ContainsKey(mode); } }

    // ---------------------------------------------------------------- refreshing
    // Returns "ok", "partial", "failed", "format", "busy", "recent" (manual refresh too soon) or "notdue".
    public string Refresh(string mode, IList<string> positions, double? rec, bool manual)
    {
        long now = Now();
        lock (gate)
        {
            if (Busy) return "busy";
            if (manual) { if (!Tiers.ManualAllowed(LastManualMs, now)) return "recent"; }
            else if (!Tiers.AutoDue(LastOk(mode), now) || now < NextTryMs) return "notdue";
            Busy = true; if (manual) LastManualMs = now;
        }
        int ok = 0, bad = 0, format = 0;
        try
        {
            foreach (string pos in positions)
            {
                string url = Tiers.Url(mode, pos, rec); TierCacheEntry old = null; Dictionary<string, TierCacheEntry> m;
                lock (gate) { if (Cache.TryGetValue(mode, out m)) m.TryGetValue(pos, out old); }
                FetchResult res; try { res = Fetch(url, old == null ? "" : old.ETag, old == null ? "" : old.LastMod); } catch { res = new FetchResult(); }
                if (res == null || res.Status == 0 || res.Status >= 400 || (res.Status != 200 && res.Status != 304)) { bad++; continue; }
                if (res.Status == 304) { if (old != null) lock (gate) { old.FetchedMs = Now(); } ok++; continue; }
                TierPage pg = Tiers.Parse(res.Body, mode);
                if (pg == null || pg.Pos != pos) { format++; continue; }
                if (Tiers.Invalid(pg, old == null ? 0 : old.Page.Players.Count) != null) { bad++; continue; }
                lock (gate)
                {
                    if (!Cache.TryGetValue(mode, out m)) { m = new Dictionary<string, TierCacheEntry>(); Cache[mode] = m; }
                    m[pos] = new TierCacheEntry { Page = pg, FetchedMs = Now(), ETag = res.ETag ?? "", LastMod = res.LastMod ?? "" };
                    Tiers.Apply(State, mode, pg);
                }
                ok++;
            }
            string result;
            lock (gate)
            {
                if (ok > 0) freshMs[mode] = Now();
                if (bad == 0 && format == 0) { Failures = 0; NextTryMs = 0; BannerKind = ""; result = "ok"; }
                else { Failures++; NextTryMs = Tiers.NextTryAfterFailure(Failures, Now()); BannerKind = format > 0 ? "format" : "failed"; BannerMs = Now(); result = ok > 0 ? "partial" : format > 0 ? "format" : "failed"; }
            }
            Save();
            return result;
        }
        finally { lock (gate) { Busy = false; } }
    }

    public void ClearChips(string mode) { lock (gate) { Tiers.ClearChips(State, mode); } Save(); }
}

// The only place that talks to FantasyPros. Waits 5 s between requests (their crawl delay), asks for a small page at most once per use.
static class TiersNet
{
    static long lastReqTicks; static readonly object gate = new object();

    public static FetchResult Fetch(string url, string etag, string lastMod)
    {
        if (!url.StartsWith("https://www.fantasypros.com/nfl/rankings/", StringComparison.Ordinal)) return new FetchResult(); // never anything else
        lock (gate)
        {
            long wait = 5000 - (long)((DateTime.UtcNow.Ticks - lastReqTicks) / TimeSpan.TicksPerMillisecond); if (wait > 0 && wait <= 5000) Thread.Sleep((int)wait);
            lastReqTicks = DateTime.UtcNow.Ticks;
        }
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url); r.Timeout = 20000; r.UserAgent = "Mozilla/5.0"; r.AllowAutoRedirect = false;
        if (!string.IsNullOrEmpty(etag)) r.Headers["If-None-Match"] = etag;
        DateTime lm; if (!string.IsNullOrEmpty(lastMod) && DateTime.TryParse(lastMod, out lm)) r.IfModifiedSince = lm;
        try
        {
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            {
                FetchResult f = new FetchResult { Status = (int)resp.StatusCode, ETag = resp.Headers["ETag"] ?? "", LastMod = resp.Headers["Last-Modified"] ?? "" };
                using (Stream s = resp.GetResponseStream())
                {
                    byte[] buf = new byte[65536]; MemoryStream ms = new MemoryStream(); int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 4 * 1024 * 1024) return new FetchResult(); } // a ranking page is about 0.5 MB
                    f.Body = Encoding.UTF8.GetString(ms.ToArray());
                }
                return f;
            }
        }
        catch (WebException ex)
        {
            HttpWebResponse hr = ex.Response as HttpWebResponse;
            if (hr != null && hr.StatusCode == HttpStatusCode.NotModified) return new FetchResult { Status = 304 };
            return new FetchResult { Status = hr == null ? 0 : (int)hr.StatusCode };
        }
    }
}

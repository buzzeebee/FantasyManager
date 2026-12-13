using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// Tiers tab logic: reads FantasyPros consensus pages, turns ranks into S..G tiers with a stability buffer,
// lines them up with ESPN players, filters, and compares a free agent with your worst starter. Pure except TiersNet and TiersStore.
class TierPlayer
{
    public long Id; public string Name = "", Team = "", Pos = "", Opp = ""; public int Rank, Bye; public double Ave, Best, Worst;
}

class TierPage
{
    public string Pos = "", Mode = ""; public long UpdatedTs; public int Experts; public List<TierPlayer> Players = new List<TierPlayer>();
}

// What the page shows for one player.
class TierRow
{
    public long Id, EspnId; public string Name = "", Team = "", Pos = "", Status = "unmatched"; // mine | rostered | free | unmatched
    public int Rank, Tier = -1, Delta; public bool HasDelta; public string ChipFrom = "", Letter = "";
    public Dictionary<string, object> Espn; // the matched ESPN player (opponent, injury, owned, slot), or null
    public double Ave, Best, Worst;
}

static class Tiers
{
    public static readonly string[] Letters = { "S", "A", "B", "C", "D", "E", "F", "G" };
    public static readonly string[] AllPos = { "QB", "RB", "WR", "TE", "K", "DST" };
    public const int Buffer = 2;
    public const long AutoMs = 6L * 3600 * 1000, ManualMs = 15L * 60 * 1000;

    // first rank of tiers A..G (S starts at rank 1); everything from the last cutoff on is G
    static readonly Dictionary<string, int[]> Cuts = new Dictionary<string, int[]>
    {
        { "RB", new[] { 5, 13, 25, 37, 49, 61, 73 } }, { "WR", new[] { 5, 13, 25, 37, 49, 61, 73 } },
        { "QB", new[] { 3, 7, 13, 19, 25, 31, 37 } }, { "TE", new[] { 3, 6, 11, 15, 21, 27, 33 } },
        { "K", new[] { 3, 6, 11, 15, 21, 25, 29 } }, { "DST", new[] { 3, 6, 11, 15, 21, 25, 29 } }
    };

    public static string NormPos(string p)
    {
        p = (p ?? "").Trim().ToUpperInvariant();
        return p == "D/ST" || p == "DEF" || p == "D" ? "DST" : p == "PK" ? "K" : p;
    }

    static readonly Dictionary<string, string> TeamAlias = new Dictionary<string, string>
    {
        { "JAC", "JAX" }, { "WAS", "WSH" }, { "LA", "LAR" }, { "STL", "LAR" }, { "ARZ", "ARI" }, { "BLT", "BAL" }, { "CLV", "CLE" },
        { "HST", "HOU" }, { "OAK", "LV" }, { "LVR", "LV" }, { "SD", "LAC" }, { "NWE", "NE" }, { "NOR", "NO" }, { "GNB", "GB" }, { "KAN", "KC" }, { "SFO", "SF" }, { "TAM", "TB" }
    };

    public static string NormTeam(string t)
    {
        t = (t ?? "").Trim().ToUpperInvariant(); string a; return TeamAlias.TryGetValue(t, out a) ? a : t;
    }

    public static string NormName(string n)
    {
        if (n == null) return "";
        string d = n.Normalize(NormalizationForm.FormD); StringBuilder sb = new StringBuilder();
        foreach (char c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c)); else if (c == ' ' || c == '\t') sb.Append(' '); // . ' - and other punctuation vanish
        }
        string[] parts = sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        List<string> w = new List<string>(parts);
        while (w.Count > 1 && Array.IndexOf(new[] { "jr", "sr", "ii", "iii", "iv", "v" }, w[w.Count - 1]) >= 0) w.RemoveAt(w.Count - 1);
        return string.Join(" ", w.ToArray());
    }

    // ---------------------------------------------------------------- tiers
    static int[] CutsFor(string pos) { int[] c; return Cuts.TryGetValue(NormPos(pos), out c) ? c : Cuts["RB"]; }

    public static int RawTier(string pos, int rank)
    {
        int[] c = CutsFor(pos); int t = 0; while (t < c.Length && rank >= c[t]) t++; return t;
    }
    public static int TierStart(string pos, int t) { return t <= 0 ? 1 : CutsFor(pos)[t - 1]; }
    public static int TierEnd(string pos, int t) { int[] c = CutsFor(pos); return t >= c.Length ? int.MaxValue : c[t] - 1; }

    // The displayed tier. prev = tier shown last time (-1 for none). A tier only changes when the rank is more than Buffer places outside it.
    public static int Assign(string pos, int rank, int prev)
    {
        if (rank <= 0) return prev;
        int raw = RawTier(pos, rank);
        if (prev < 0 || prev == raw) return raw;
        int lo = TierStart(pos, prev), hi = TierEnd(pos, prev);
        if (rank >= lo - Buffer && (hi == int.MaxValue || rank <= hi + Buffer)) return prev;
        return raw;
    }

    public static string Letter(int tier) { return tier >= 0 && tier < Letters.Length ? Letters[tier] : ""; }

    // ---------------------------------------------------------------- reading a FantasyPros page
    static string ExtractObject(string html, string marker)
    {
        int i = html.IndexOf(marker, StringComparison.Ordinal); if (i < 0) return null;
        int s = html.IndexOf('{', i); if (s < 0) return null;
        int depth = 0; bool str = false, esc = false;
        for (int k = s; k < html.Length; k++)
        {
            char c = html[k];
            if (str) { if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') str = false; continue; }
            if (c == '"') str = true; else if (c == '{') depth++; else if (c == '}') { depth--; if (depth == 0) return html.Substring(s, k - s + 1); }
        }
        return null;
    }

    // Returns null when the page does not have the expected shape (the caller keeps its cache and shows the "format changed" banner).
    public static TierPage Parse(string html, string mode)
    {
        try
        {
            string obj = ExtractObject(html ?? "", "var ecrData");
            if (obj == null) return null;
            object d = Json.Parse(obj); List<object> list = Json.List(Json.Get(d, "players"));
            if (list.Count == 0 || Json.Get(d, "players") == null) return null;
            TierPage p = new TierPage { Mode = mode, Pos = NormPos(Json.Str(Json.Get(d, "position_id"))), UpdatedTs = (long)Json.Num(Json.Get(d, "last_updated_ts")), Experts = (int)Json.Num(Json.Get(d, "total_experts")) };
            foreach (object o in list)
            {
                object r = Json.Get(o, "rank_ecr"); string name = Json.Str(Json.Get(o, "player_name")), team = Json.Str(Json.Get(o, "player_team_id")), pos = Json.Str(Json.Get(o, "player_position_id"));
                if (r == null || name == "" || pos == "" || Json.Num(r) <= 0) return null;
                TierPlayer t = new TierPlayer { Id = (long)Json.Num(Json.Get(o, "player_id")), Name = name, Team = team, Pos = NormPos(pos), Rank = (int)Json.Num(r),
                    Ave = Json.Num(Json.Get(o, "rank_ave")), Best = Json.Num(Json.Get(o, "rank_min")), Worst = Json.Num(Json.Get(o, "rank_max")),
                    Bye = (int)Json.Num(Json.Get(o, "player_bye_week")), Opp = Json.Str(Json.Get(o, "player_opponent_id")) };
                p.Players.Add(t);
            }
            if (p.Pos == "") p.Pos = p.Players[0].Pos;
            return p;
        }
        catch { return null; }
    }

    // A parsed page may replace the cache only if it looks like a real ranking: not tiny next to the last one, ranks unique and in order.
    public static string Invalid(TierPage p, int prevCount)
    {
        if (p == null || p.Players.Count == 0) return "empty";
        if (prevCount > 0 && p.Players.Count * 2 < prevCount) return "too few players (" + p.Players.Count + " vs " + prevCount + ")";
        HashSet<int> seen = new HashSet<int>(); int last = 0;
        foreach (TierPlayer t in p.Players)
        {
            if (t.Rank <= 0 || !seen.Add(t.Rank)) return "duplicate or bad rank";
            if (t.Rank < last) return "ranks out of order";
            last = t.Rank;
        }
        return null;
    }

    public static string ScoringPrefix(double? rec) { return rec == null ? "half-point-ppr-" : rec.Value >= 0.99 ? "ppr-" : rec.Value >= 0.49 ? "half-point-ppr-" : ""; }

    public static string Url(string mode, string pos, double? rec)
    {
        pos = NormPos(pos); string slug = pos == "QB" ? "qb" : pos == "K" ? "k" : pos == "DST" ? "dst" : ScoringPrefix(rec) + pos.ToLowerInvariant();
        return "https://www.fantasypros.com/nfl/rankings/" + (mode == "ros" ? "ros-" : "") + slug + ".php";
    }

    // ---------------------------------------------------------------- stability state
    public class PState { public int Tier = -1, Rank, Delta, ChipFrom = -1; }

    // state[mode + "|" + pos][playerId]. Weekly and ROS never share an entry.
    public static Dictionary<string, Dictionary<long, PState>> NewState() { return new Dictionary<string, Dictionary<long, PState>>(); }

    public static void Apply(Dictionary<string, Dictionary<long, PState>> state, string mode, TierPage page)
    {
        string key = mode + "|" + page.Pos; Dictionary<long, PState> old; if (!state.TryGetValue(key, out old)) old = new Dictionary<long, PState>();
        Dictionary<long, PState> next = new Dictionary<long, PState>(); // players no longer ranked are dropped
        foreach (TierPlayer t in page.Players)
        {
            PState prev; bool had = old.TryGetValue(t.Id, out prev);
            PState s = new PState();
            int tier = Assign(page.Pos, t.Rank, had ? prev.Tier : -1);
            s.Tier = tier; s.Rank = t.Rank;
            s.Delta = had && t.Rank > 0 && prev.Rank > 0 ? prev.Rank - t.Rank : 0; // positive = moved up
            s.ChipFrom = had && prev.Tier >= 0 && tier != prev.Tier ? prev.Tier : -1;
            next[t.Id] = s;
        }
        state[key] = next;
    }

    public static void ClearChips(Dictionary<string, Dictionary<long, PState>> state, string mode)
    {
        foreach (KeyValuePair<string, Dictionary<long, PState>> kv in state)
            if (kv.Key.StartsWith(mode + "|", StringComparison.Ordinal)) foreach (PState s in kv.Value.Values) s.ChipFrom = -1;
    }

    // ---------------------------------------------------------------- matching to ESPN
    // ESPN players -> id lookup by normalized name + team + position (D/ST by team + position). Two ESPN players with the same key are ambiguous and match nobody.
    static string Key(string name, string team, string pos)
    {
        pos = NormPos(pos); team = NormTeam(team);
        return pos == "DST" ? "DST|" + team : NormName(name) + "|" + team + "|" + pos;
    }

    public static Dictionary<string, Dictionary<string, object>> Index(IEnumerable<Dictionary<string, object>> espn)
    {
        Dictionary<string, Dictionary<string, object>> idx = new Dictionary<string, Dictionary<string, object>>(); HashSet<string> dup = new HashSet<string>();
        foreach (Dictionary<string, object> p in espn)
        {
            string k = Key(Json.Str(p["name"]), Json.Str(p["team"]), Json.Str(p["pos"]));
            if (idx.ContainsKey(k)) dup.Add(k); else idx[k] = p;
        }
        foreach (string k in dup) idx.Remove(k);
        return idx;
    }

    public static Dictionary<string, object> Find(Dictionary<string, Dictionary<string, object>> idx, TierPlayer t)
    {
        Dictionary<string, object> p; return idx.TryGetValue(Key(t.Name, t.Team, t.Pos), out p) ? p : null;
    }

    // ---------------------------------------------------------------- rows
    // rostered: team id -> players. free: ESPN free agents/waivers (may be null when not loaded).
    public static List<TierRow> Rows(string mode, IEnumerable<TierPage> pages, Dictionary<string, Dictionary<long, PState>> state,
        IDictionary<string, List<Dictionary<string, object>>> rostered, int myTeamId, List<Dictionary<string, object>> free)
    {
        Dictionary<string, Dictionary<string, object>> idxMine = Index(rostered != null && rostered.ContainsKey(myTeamId.ToString()) ? rostered[myTeamId.ToString()] : new List<Dictionary<string, object>>());
        List<Dictionary<string, object>> others = new List<Dictionary<string, object>>();
        if (rostered != null) foreach (KeyValuePair<string, List<Dictionary<string, object>>> kv in rostered) if (kv.Key != myTeamId.ToString()) others.AddRange(kv.Value);
        Dictionary<string, Dictionary<string, object>> idxOthers = Index(others), idxFree = Index(free ?? new List<Dictionary<string, object>>());
        List<TierRow> rows = new List<TierRow>();
        foreach (TierPage pg in pages)
        {
            Dictionary<long, PState> st; state.TryGetValue(mode + "|" + pg.Pos, out st);
            foreach (TierPlayer t in pg.Players)
            {
                PState s = null; if (st != null) st.TryGetValue(t.Id, out s);
                TierRow r = new TierRow { Id = t.Id, Name = t.Name, Team = t.Team, Pos = t.Pos, Rank = t.Rank, Ave = t.Ave, Best = t.Best, Worst = t.Worst };
                r.Tier = s != null ? s.Tier : Assign(pg.Pos, t.Rank, -1); r.Letter = Letter(r.Tier);
                if (s != null) { r.HasDelta = s.Delta != 0; r.Delta = s.Delta; r.ChipFrom = s.ChipFrom >= 0 ? Letter(s.ChipFrom) : ""; }
                Dictionary<string, object> e;
                if ((e = Find(idxMine, t)) != null) r.Status = "mine";
                else if ((e = Find(idxOthers, t)) != null) r.Status = "rostered";
                else if (free != null && (e = Find(idxFree, t)) != null) r.Status = "free";
                if (e != null) { r.Espn = e; r.EspnId = (long)Json.Num(e["id"]); }
                rows.Add(r);
            }
        }
        return rows;
    }

    public static List<TierRow> Filter(List<TierRow> rows, string q, string pos, string roster, string sort)
    {
        List<TierRow> r = new List<TierRow>(); q = (q ?? "").Trim().ToLowerInvariant(); pos = pos == null ? "" : NormPos(pos);
        foreach (TierRow x in rows)
        {
            if (q.Length > 0 && x.Name.ToLowerInvariant().IndexOf(q, StringComparison.Ordinal) < 0) continue;
            if (pos != "" && pos != "ALL" && x.Pos != pos) continue;
            if (roster == "rostered" && x.Status != "mine" && x.Status != "rostered") continue; // unmatched players are in neither list
            if (roster == "free" && x.Status != "free") continue;
            r.Add(x);
        }
        if (sort == "name") r.Sort(delegate(TierRow a, TierRow b) { int c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : a.Rank.CompareTo(b.Rank); });
        else r.Sort(delegate(TierRow a, TierRow b)
        {
            int c = Array.IndexOf(AllPos, a.Pos).CompareTo(Array.IndexOf(AllPos, b.Pos)); if (pos == "" || pos == "ALL") { c = a.Rank.CompareTo(b.Rank); if (c == 0) c = Array.IndexOf(AllPos, a.Pos).CompareTo(Array.IndexOf(AllPos, b.Pos)); return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); }
            return c != 0 ? c : a.Rank.CompareTo(b.Rank);
        });
        return r;
    }

    // ---------------------------------------------------------------- pickup comparison (informational only)
    public static Dictionary<string, object> Compare(TierRow fa, List<TierRow> rows, List<Dictionary<string, object>> myRoster)
    {
        Dictionary<string, object> o = new Dictionary<string, object>();
        if (fa == null || fa.Status != "free") { o["available"] = false; o["reason"] = "Only free agents are compared."; return o; }
        Dictionary<long, TierRow> byEspn = new Dictionary<long, TierRow>(); foreach (TierRow r in rows) if (r.EspnId != 0 && r.Pos == fa.Pos) byEspn[r.EspnId] = r;
        TierRow worst = null; string worstSlot = ""; int starters = 0, left = 0;
        foreach (Dictionary<string, object> p in myRoster)
        {
            string slot = Json.Str(p["slot"]); if (slot == "" || slot == "BENCH" || slot == "IR") continue; // bench is never a starter
            if (Tiers.NormPos(Json.Str(p["pos"])) != fa.Pos) continue; // a FLEX occupant of another position is ignored
            starters++; TierRow t; if (!byEspn.TryGetValue((long)Json.Num(p["id"]), out t)) { left++; continue; }
            if (worst == null || t.Rank > worst.Rank) { worst = t; worstSlot = slot; }
        }
        if (starters == 0) { o["available"] = false; o["reason"] = "No starter at this position."; return o; }
        if (worst == null) { o["available"] = false; o["reason"] = "Your starters at this position are not ranked or not matched, so there is nothing to compare with."; return o; }
        int diff = worst.Rank - fa.Rank; // positive: the free agent ranks higher (lower number)
        o["available"] = true; o["worstName"] = worst.Name; o["worstRank"] = worst.Rank; o["worstLetter"] = worst.Letter; o["worstSlot"] = worstSlot;
        o["diff"] = diff; o["outranks"] = diff > 0; o["left"] = left;
        o["text"] = diff > 0 ? "Ranks " + diff + (diff == 1 ? " spot" : " spots") + " higher" : diff < 0 ? "Ranks " + (-diff) + (diff == -1 ? " spot" : " spots") + " lower" : "Ranks the same";
        return o;
    }


    // Opponent, ownership and injury from ESPN, only the ones ESPN actually sent.
    public static Dictionary<string, object> Extra(TierRow r)
    {
        Dictionary<string, object> d = new Dictionary<string, object>(); Dictionary<string, object> e = r.Espn; if (e == null) return d;
        object opp; if (e.TryGetValue("opp", out opp) && opp != null) { string ab = Json.Str(Json.Get(opp, "abbr")); if (ab != "") d["opp"] = (Json.Get(opp, "home") is bool && !(bool)Json.Get(opp, "home") ? "@ " : "vs ") + ab; }
        object own; if (e.TryGetValue("owned", out own) && own != null) d["owned"] = own;
        object inj; if (e.TryGetValue("injury", out inj)) { string i = Json.Str(inj); if (i != "" && i != "ACTIVE" && i != "NORMAL") d["injury"] = i; }
        return d;
    }

    // ---------------------------------------------------------------- refresh timing
    public static bool AutoDue(long lastOkMs, long nowMs) { return lastOkMs <= 0 || nowMs - lastOkMs >= AutoMs; }
    public static bool ManualAllowed(long lastTryMs, long nowMs) { return lastTryMs <= 0 || nowMs - lastTryMs >= ManualMs; }
    public static long NextTryAfterFailure(int failures, long nowMs)
    {
        long ms = 5L * 60 * 1000; for (int i = 1; i < failures && ms < AutoMs; i++) ms *= 2; return nowMs + Math.Min(ms, AutoMs);
    }
}

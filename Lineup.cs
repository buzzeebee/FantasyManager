using System;
using System.Collections.Generic;

// One player moving between lineup slots. From/To are ESPN lineup slot ids.
class Swap
{
    public long PlayerId; public int From, To; public string Name, FromSlot, ToSlot;
}

// The rules for changing a lineup. Pure logic: no network, no UI. Whatever the page or a pasted reply asks for is checked here first.
static class Lineup
{
    public static readonly Dictionary<string, int> SlotId = new Dictionary<string, int>
    {
        { "QB", 0 }, { "RB", 2 }, { "RB/WR", 3 }, { "WR", 4 }, { "WR/TE", 5 }, { "TE", 6 }, { "OP", 7 }, { "D/ST", 16 }, { "K", 17 }, { "BENCH", 20 }, { "IR", 21 }, { "FLEX", 23 }
    };

    static readonly Dictionary<string, string[]> Fits = new Dictionary<string, string[]>
    {
        { "QB", new[] { "QB", "OP" } }, { "RB", new[] { "RB", "RB/WR", "FLEX", "OP" } }, { "WR", new[] { "WR", "RB/WR", "WR/TE", "FLEX", "OP" } },
        { "TE", new[] { "TE", "WR/TE", "FLEX", "OP" } }, { "K", new[] { "K" } }, { "D/ST", new[] { "D/ST" } }
    };

    public static bool CanPlay(string pos, string slot)
    {
        if (slot == "BENCH") return true;
        string[] ok; return pos != null && Fits.TryGetValue(pos, out ok) && Array.IndexOf(ok, slot) >= 0;
    }

    static string S(object o) { return o as string ?? ""; }

    // null when the player may go into that slot, otherwise a plain reason.
    public static string Check(Dictionary<string, object> p, string toSlot)
    {
        string name = S(p["name"]), from = S(p["slot"]);
        if (toSlot == "IR" || from == "IR") return name + " is on injured reserve; the app does not move players on or off injured reserve.";
        if (toSlot == "BENCH") return null;
        if (!CanPlay(S(p["pos"]), toSlot)) return name + " (" + S(p["pos"]) + ") can't play " + toSlot + ".";
        if (p["bye"] is bool && (bool)p["bye"]) return name + " is on a bye this week and can't be started.";
        string inj = S(p["injury"]);
        if (inj == "OUT" || inj == "INJURY_RESERVE") return name + " is OUT and can't be started.";
        return null;
    }

    // want: player id -> target slot name. Players not listed keep their slot. Returns the players whose slot changes,
    // or null with an error when anything is not allowed (including a change in how many players fill each slot).
    public static List<Swap> Plan(List<Dictionary<string, object>> roster, Dictionary<long, string> want, out string error)
    {
        error = null;
        Dictionary<long, Dictionary<string, object>> byId = new Dictionary<long, Dictionary<string, object>>();
        foreach (Dictionary<string, object> p in roster) byId[Convert.ToInt64(p["id"])] = p;

        List<Swap> moves = new List<Swap>();
        Dictionary<string, int> delta = new Dictionary<string, int>();
        foreach (KeyValuePair<long, string> w in want)
        {
            Dictionary<string, object> p;
            if (!byId.TryGetValue(w.Key, out p)) { error = "Player " + w.Key + " is not on your roster."; return null; }
            if (!SlotId.ContainsKey(w.Value)) { error = "Unknown lineup slot \"" + w.Value + "\"."; return null; }
            string from = S(p["slot"]);
            if (from == w.Value) continue;
            if (!SlotId.ContainsKey(from)) { error = S(p["name"]) + " is in a slot the app can't change."; return null; }
            string why = Check(p, w.Value); if (why != null) { error = why; return null; }
            moves.Add(new Swap { PlayerId = w.Key, From = SlotId[from], To = SlotId[w.Value], Name = S(p["name"]), FromSlot = from, ToSlot = w.Value });
            int n; delta.TryGetValue(from, out n); delta[from] = n - 1;
            delta.TryGetValue(w.Value, out n); delta[w.Value] = n + 1;
        }
        foreach (KeyValuePair<string, int> d in delta)
            if (d.Value != 0) { error = "That would change how many players fill " + d.Key + " (slot count). Every player moved in has to replace one moved out."; return null; }
        return moves;
    }

    static readonly string[] BlockSlots = { "QB", "RB", "WR", "TE", "FLEX", "D/ST", "K" };

    static string Norm(string s)
    {
        return string.Join(" ", s.Replace('*', ' ').Replace('`', ' ').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    }

    // Reads the "LINEUP BLOCK" a Claude reply ends with: one "SLOT: Player Name" line per starting slot. Only that block is read;
    // everything else in the pasted text is ignored. Returns player id -> slot for every starter (starters left out go to BENCH).
    public static Dictionary<long, string> ParseBlock(string text, List<Dictionary<string, object>> roster, out string error)
    {
        error = null;
        if (text == null || text.Length > 20000) { error = "That text is too long to be a lineup reply."; return null; }
        string[] lines = text.Replace("\r", "").Split('\n');
        int start = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string t = Norm(lines[i]).TrimStart('-', '#', '>', ' ').TrimEnd(':', ' ');
            if (t == "lineup block") start = i;
        }
        if (start < 0) { error = "No LINEUP BLOCK found. Ask Claude to end its reply with a line LINEUP BLOCK followed by one SLOT: Player line per slot."; return null; }

        Dictionary<long, string> want = new Dictionary<long, string>();
        int n = 0;
        for (int i = start + 1; i < lines.Length; i++)
        {
            string raw = lines[i].Trim();
            if (raw.StartsWith("```")) continue;
            if (raw == "") { if (n > 0) break; else continue; }
            n++;
            string line = raw.Replace("*", "").Replace("`", "").TrimStart('-', '•', ' ');
            int c = line.IndexOf(':');
            if (c < 0) { error = "Line " + n + ": could not read \"" + raw + "\" (expected SLOT: Player Name)."; return null; }
            string slot = line.Substring(0, c).Trim().ToUpperInvariant(), name = line.Substring(c + 1).Trim();
            if (Array.IndexOf(BlockSlots, slot) < 0) { error = "Line " + n + ": unknown slot \"" + slot + "\"."; return null; }
            long found = 0; int hits = 0;
            foreach (Dictionary<string, object> p in roster)
                if (Norm(S(p["name"])) == Norm(name)) { found = Convert.ToInt64(p["id"]); hits++; }
            if (hits == 0) { error = "Line " + n + ": could not find \"" + name + "\" on your roster."; return null; }
            if (hits > 1) { error = "Line " + n + ": \"" + name + "\" matches more than one player on your roster."; return null; }
            if (want.ContainsKey(found)) { error = "Line " + n + ": \"" + name + "\" is listed twice."; return null; }
            want[found] = slot;
        }
        foreach (Dictionary<string, object> p in roster)
        {
            long id = Convert.ToInt64(p["id"]); string slot = S(p["slot"]);
            if (slot != "BENCH" && slot != "IR" && !want.ContainsKey(id)) want[id] = "BENCH";
        }
        return want;
    }

    // The request body ESPN's own site sends when a lineup changes.
    public static string Body(int teamId, string swid, int week, List<Swap> swaps)
    {
        List<object> items = new List<object>();
        foreach (Swap s in swaps)
            items.Add(new Dictionary<string, object> { { "playerId", s.PlayerId }, { "type", "LINEUP" }, { "fromLineupSlotId", s.From }, { "toLineupSlotId", s.To } });
        return Json.Serialize(new Dictionary<string, object>
        {
            { "isLeagueManager", false }, { "teamId", teamId }, { "type", "ROSTER" }, { "memberId", swid },
            { "scoringPeriodId", week }, { "executionType", "EXECUTE" }, { "items", items }
        });
    }

    // True only when the roster ESPN returned shows every wanted player in the wanted slot.
    public static bool Verify(List<Dictionary<string, object>> rosterAfter, Dictionary<long, string> want)
    {
        foreach (KeyValuePair<long, string> w in want)
        {
            bool ok = false;
            foreach (Dictionary<string, object> p in rosterAfter)
                if (Convert.ToInt64(p["id"]) == w.Key && S(p["slot"]) == w.Value) ok = true;
            if (!ok) return false;
        }
        return true;
    }
}

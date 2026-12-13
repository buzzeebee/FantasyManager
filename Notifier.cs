using System;
using System.Collections.Generic;

// Notes about the user's own players: an injury status change, or a player's team going on a bye.
// The saved state is the roster as it was last seen. A note is made only when something differs from that,
// so an unchanged status never repeats. Pure: no files, no network (MainForm saves the returned text).
static class Notifier
{
    const long MaxAgeMs = 14L * 24 * 60 * 60 * 1000;
    const int MaxNotes = 30;

    public static string Label(string injury)
    {
        switch ((injury ?? "").ToUpperInvariant())
        {
            case "": case "ACTIVE": case "NORMAL": return "Healthy";
            case "QUESTIONABLE": return "Questionable";
            case "DOUBTFUL": return "Doubtful";
            case "OUT": return "Out";
            case "INJURY_RESERVE": return "IR";
            case "SUSPENSION": return "Suspended";
            default: return injury;
        }
    }

    static string Key(object snap)
    {
        return Json.Str(Json.Get(snap, "league", "id")) + "/" + Json.Str(Json.Get(snap, "myTeamId")) + "/" + Json.Str(Json.Get(snap, "league", "season"));
    }

    // Returns the new saved state text. notes receives every kept note, newest first.
    public static string Update(string stateJson, Dictionary<string, object> snapshot, long nowMs, out List<object> notes)
    {
        object snap = Json.Parse(Json.Serialize(snapshot));
        string key = Key(snap);
        IDictionary<string, object> old = null; List<Dictionary<string, object>> kept = new List<Dictionary<string, object>>();
        try
        {
            object prev = stateJson == null ? null : Json.Parse(stateJson);
            if (prev != null && Json.Str(Json.Get(prev, "key")) == key)
            {
                old = Json.Get(prev, "players") as IDictionary<string, object>;
                foreach (object n in Json.List(Json.Get(prev, "notes")))
                {
                    long t = (long)Json.Num(Json.Get(n, "time")); if (nowMs - t > MaxAgeMs) continue;
                    kept.Add(new Dictionary<string, object> { { "text", Json.Str(Json.Get(n, "text")) }, { "time", t }, { "read", Json.Get(n, "read") is bool && (bool)Json.Get(n, "read") } });
                }
            }
        }
        catch { old = null; kept.Clear(); }

        Dictionary<string, object> players = new Dictionary<string, object>();
        List<Dictionary<string, object>> fresh = new List<Dictionary<string, object>>();
        foreach (object p in Json.List(Json.Get(snap, "roster")))
        {
            string id = Json.Str(Json.Get(p, "id")), name = Json.Str(Json.Get(p, "name")), pos = Json.Str(Json.Get(p, "pos"));
            string inj = Label(Json.Str(Json.Get(p, "injury"))); bool bye = Json.Get(p, "bye") is bool && (bool)Json.Get(p, "bye");
            players[id] = new Dictionary<string, object> { { "name", name }, { "injury", inj }, { "bye", bye } };
            object before = old != null && old.ContainsKey(id) ? old[id] : null;
            if (before == null) continue; // first sighting (or first run): remember it, say nothing
            string oldInj = Json.Str(Json.Get(before, "injury")); bool oldBye = Json.Get(before, "bye") is bool && (bool)Json.Get(before, "bye");
            if (oldInj != inj) fresh.Add(Note(name + " (" + pos + "): " + oldInj + " → " + inj, nowMs));
            if (bye && !oldBye) fresh.Add(Note(name + " is on a bye this week", nowMs));
        }

        List<Dictionary<string, object>> all = new List<Dictionary<string, object>>(fresh); all.AddRange(kept);
        if (all.Count > MaxNotes) all.RemoveRange(MaxNotes, all.Count - MaxNotes);
        notes = new List<object>(); foreach (Dictionary<string, object> n in all) notes.Add(n);
        return Json.Serialize(new Dictionary<string, object> { { "key", key }, { "players", players }, { "notes", notes } });
    }

    static Dictionary<string, object> Note(string text, long now)
    {
        return new Dictionary<string, object> { { "text", text }, { "time", now }, { "read", false } };
    }

    public static string MarkRead(string stateJson)
    {
        try
        {
            object s = Json.Parse(stateJson); List<object> notes = new List<object>();
            foreach (object n in Json.List(Json.Get(s, "notes")))
                notes.Add(new Dictionary<string, object> { { "text", Json.Str(Json.Get(n, "text")) }, { "time", (long)Json.Num(Json.Get(n, "time")) }, { "read", true } });
            return Json.Serialize(new Dictionary<string, object> { { "key", Json.Str(Json.Get(s, "key")) }, { "players", Json.Get(s, "players") }, { "notes", notes } });
        }
        catch { return stateJson; }
    }
}

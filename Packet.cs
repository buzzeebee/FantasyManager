using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Turns the collected data into the compact text the model reads. Takes no settings, so it cannot leak credentials.
static class Packet
{
    static string N(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }

    static string Line(Player p)
    {
        string flags = "";
        if (p.OnBye) flags += "BYE";
        if (p.InjuryStatus != "" && p.InjuryStatus != "ACTIVE") flags += (flags == "" ? "" : ", ") + p.InjuryStatus;
        return "- " + p.Name + " (" + p.Position + ", " + p.ProTeam + ") proj " + N(p.Projected) + ", owned " + N(p.PercentOwned) + "%, started " + N(p.PercentStarted) + "%"
            + (flags == "" ? "" : " [" + flags + "]");
    }

    static string Section(string title, List<Player> players, string empty)
    {
        if (players.Count == 0) return title + "\n(" + empty + ")";
        List<string> lines = new List<string>();
        foreach (Player p in players) lines.Add(Line(p));
        return title + "\n" + string.Join("\n", lines.ToArray());
    }

    static string WeatherLine(string team, WeatherInfo w)
    {
        if (w == null) return team + ": unavailable";
        if (w.Dome) return team + ": dome";
        return team + ": " + (int)w.TempF + "F, wind " + (int)w.WindMph + " mph, precip " + (int)w.PrecipPct + "%";
    }

    public static string Build(LeagueData league, Dictionary<string, WeatherInfo> weatherByTeam, Dictionary<string, List<string>> news, List<string> failed)
    {
        List<string> parts = new List<string>();
        if (league == null) parts.Add("ESPN data unavailable");
        else
        {
            parts.Add("WEEK " + league.Week);
            if (league.LineupSlots.Count > 0)
            {
                List<string> slots = new List<string>();
                foreach (KeyValuePair<string, int> k in league.LineupSlots) slots.Add(k.Key + " " + k.Value);
                parts.Add("LINEUP SLOTS\n" + string.Join(", ", slots.ToArray()));
            }
            parts.Add(Section("ROSTER", league.Roster, "empty"));
            parts.Add(Section("OPPONENT", league.OpponentRoster, "unknown"));
            parts.Add(Section("FREE AGENTS", league.FreeAgents, "none found"));
        }

        List<string> teams = new List<string>(weatherByTeam.Keys); teams.Sort(StringComparer.Ordinal);
        List<string> wl = new List<string>();
        foreach (string t in teams) wl.Add(WeatherLine(t, weatherByTeam[t]));
        parts.Add("WEATHER\n" + (wl.Count == 0 ? "(none)" : string.Join("\n", wl.ToArray())));

        List<string> nl = new List<string>();
        foreach (KeyValuePair<string, List<string>> kv in news) if (kv.Value.Count > 0) nl.Add("- " + kv.Key + ": " + string.Join("; ", kv.Value.ToArray()));
        parts.Add("NEWS\n" + (nl.Count == 0 ? "(no relevant news found)" : string.Join("\n", nl.ToArray())));

        if (failed.Count > 0) parts.Add("UNAVAILABLE SOURCES\n" + string.Join(", ", failed.ToArray()));
        return string.Join("\n\n", parts.ToArray());
    }

    // Extra sections built from the page's snapshot: standings, matchup ratings, risks, outlooks. Real ESPN data only; missing data is left out.
    public static string Extras(Dictionary<string, object> snapshot)
    {
        if (snapshot == null) return "";
        object s = Json.Parse(Json.Serialize(snapshot));
        StringBuilder b = new StringBuilder();
        int me = (int)Json.Num(Json.Get(s, "myTeamId")), opp = (int)Json.Num(Json.Get(s, "opponentTeamId"));
        b.Append("\nSTANDINGS (week " + (int)Json.Num(Json.Get(s, "league", "week")) + ")\n");
        List<object> teams = Json.List(Json.Get(s, "teams")); teams.Sort(delegate (object x, object y) { return Json.Num(Json.Get(x, "rank")).CompareTo(Json.Num(Json.Get(y, "rank"))); });
        foreach (object t in teams)
        {
            int id = (int)Json.Num(Json.Get(t, "id"));
            b.Append("- #" + (int)Json.Num(Json.Get(t, "rank")) + " " + Json.Str(Json.Get(t, "name")) + (id == me ? " (you)" : id == opp ? " (this week's opponent)" : "") + ": "
                + (int)Json.Num(Json.Get(t, "wins")) + "-" + (int)Json.Num(Json.Get(t, "losses")) + ", PF " + N(Json.Num(Json.Get(t, "pf"))) + ", PA " + N(Json.Num(Json.Get(t, "pa"))) + "\n");
        }

        List<object> roster = Json.List(Json.Get(s, "roster"));
        b.Append("\nMATCHUP RATINGS (fantasy points each defense allows to the position; rank 32 = easiest)\n");
        int rated = 0;
        foreach (object p in roster)
        {
            string slot = Json.Str(Json.Get(p, "slot")); if (slot == "BENCH" || slot == "IR") continue;
            string pos = Json.Str(Json.Get(p, "pos")), oa = Json.Str(Json.Get(p, "opp", "abbr"));
            object r = Json.Get(s, "matchupRatings", pos, oa); if (r == null || oa == "") continue;
            int rank = (int)Json.Num(Json.Get(r, "rank"));
            b.Append("- " + Json.Str(Json.Get(p, "name")) + " (" + pos + ") vs " + oa + ": rank " + rank + " of 32, " + (rank <= 10 ? "hard" : rank >= 23 ? "easy" : "average") + ", allows " + N(Json.Num(Json.Get(r, "average"))) + " pts/game\n");
            rated++;
        }
        if (rated == 0) b.Append("- not available\n");

        b.Append("\nRISKS\n"); int risks = 0;
        foreach (object p in roster)
        {
            string slot = Json.Str(Json.Get(p, "slot")), inj = Json.Str(Json.Get(p, "injury"));
            bool bye = Json.Get(p, "bye") is bool && (bool)Json.Get(p, "bye"), bad = inj != "" && inj != "ACTIVE" && inj != "NORMAL";
            if (!bye && !bad) continue;
            b.Append("- " + Json.Str(Json.Get(p, "name")) + " (" + slot + "): " + (bye ? "bye week" : inj) + "\n"); risks++;
        }
        if (risks == 0) b.Append("- none\n");

        b.Append("\nOUTLOOKS (ESPN's own text)\n"); int outs = 0;
        foreach (object p in roster)
        {
            string o = Json.Str(Json.Get(p, "outlook")); if (o == "") continue;
            if (o.Length > 400) o = o.Substring(0, 400) + "...";
            b.Append("- " + Json.Str(Json.Get(p, "name")) + ": " + o + "\n"); outs++;
        }
        if (outs == 0) b.Append("- none\n");
        return b.ToString();
    }
}

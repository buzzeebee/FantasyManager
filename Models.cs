using System;
using System.Collections.Generic;

// Plain data shared by the logic files. No UI, no network.
class Player
{
    public string Name = "", Position = "", ProTeam = "", InjuryStatus = "";
    public double Projected, PercentOwned, PercentStarted;
    public bool OnBye;
}

class LeagueData
{
    public int Week;
    public List<KeyValuePair<string, int>> LineupSlots = new List<KeyValuePair<string, int>>();
    public List<Player> Roster = new List<Player>(), OpponentRoster = new List<Player>(), FreeAgents = new List<Player>();
}

class Game { public string Home = "", Away = ""; public DateTime KickoffUtc; }

class WeatherInfo { public bool Dome; public double TempF, WindMph, PrecipPct; }

// A problem the user can read: shown as-is in the window. Never put secrets in its message.
// Kind tells the page how to react: "auth" (sign in again), "network", "format" (ESPN changed), or "".
class BriefException : Exception
{
    public string Kind = "";
    public BriefException(string message) : base(message) { }
    public BriefException(string message, string kind) : base(message) { Kind = kind; }
}

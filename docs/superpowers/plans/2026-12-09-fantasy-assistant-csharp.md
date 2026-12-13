# Fantasy Assistant (C#) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (the user chose native inline execution). Steps use checkbox (`- [ ]`) syntax.

**Goal:** A double-click Windows app that signs in to ESPN, then produces a weekly lineup/waiver briefing from ESPN, weather, news and Claude.

**Architecture:** UI-free logic files (parse, fetch, packet, Claude) tested by a console harness; thin WinForms UI on top. Each external source is wrapped so one failure never stops the brief.

**Tech Stack:** C# 5 via `csc.exe` (.NET Framework 4), WinForms, WebView2 DLLs copied from `..\MultiRbx`, `System.Web.Extensions` JSON, DPAPI (`System.Security`). No NuGet.

**Spec:** `docs/superpowers/specs/2026-12-09-fantasy-assistant-csharp-design.md`

## Global Constraints

- Folder: the project root. Build with `$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (C# 5: no `?.`, `$""`, `nameof`, `=>` members, `out var`).
- Read-only against ESPN. Never log or display `espn_s2`, `SWID` or the Claude key. Error messages use exception type names only.
- Claude model `claude-sonnet-5-5`; PPR league.
- Weather: Open-Meteo (no key). News: Rotowire, ESPN, CBS RSS. Game list: ESPN public scoreboard.
- Retractable/canopy roofs (ARI ATL DAL HOU IND LAR LAC) count as domes. No weekly projection means bye.
- Settings in `%APPDATA%\FantasyAssistant\settings.json` (key and cookies DPAPI-encrypted); briefs in `%APPDATA%\FantasyAssistant\briefs\YYYY-MM-DD.txt`.

## Review Focus

- Missing settings (no sign-in, no league URL, no key): a plain message naming what to set, not a crash.
- BYE or OUT player never recommended as a starter (prompt rule; packet marks them).
- Empty free agents, no news for a player: brief still builds and says so.
- Any one of weather/news failing: brief still builds and lists the source as unavailable.
- Dome game: packet says "dome", no forecast request.
- Expired ESPN cookies (HTTP 401/403): message tells the user to sign in again.

## File Structure

`Models.cs` (data classes), `Json.cs`, `AppSettings.cs`, `EspnParse.cs`, `EspnClient.cs`, `Stadiums.cs`, `Weather.cs`, `News.cs`, `Packet.cs`, `Claude.cs`, `Briefing.cs` (all logic, no UI); `Theme.cs`, `MainForm.cs`, `EspnLogin.cs`, `Program.cs` (UI); `tests/Tests.cs`, `tests/run-tests.ps1`, `build.ps1`.

---

### Task 1: Scaffold, models, JSON helper, settings

**Files:** Create `Models.cs`, `Json.cs`, `AppSettings.cs`, `tests/Tests.cs`, `tests/run-tests.ps1`, `build.ps1` (build added in Task 6, test runner now).

**Interfaces (produces):**
- `class Player { string Name, Position, ProTeam, InjuryStatus; double Projected, PercentOwned, PercentStarted; bool OnBye; }`
- `class LeagueData { int Week; List<KeyValuePair<string,int>> LineupSlots; List<Player> Roster, OpponentRoster, FreeAgents; }`
- `class Game { string Home, Away; DateTime KickoffUtc; }`; `class WeatherInfo { bool Dome; double TempF, WindMph, PrecipPct; }`
- `static class Json { static object Parse(string); static object Get(object node, params object[] path); static string Str(object); static double Num(object); static List<object> List(object); }` (`Get` returns null for any missing step; `Str(null)` is `""`; `Num(null)` is `0`).
- `class AppSettings { long LeagueId; int TeamId, Year; string EspnS2, Swid, ClaudeKey; static AppSettings Load(string path); void Save(string path); static bool ParseLeagueUrl(string url, out long leagueId, out int teamId); string MissingMessage(); }`. `MissingMessage()` returns null when complete, else names the first missing item (e.g. "Sign in to ESPN in Settings").

- [ ] **Step 1: Write failing tests** in `tests/Tests.cs` (harness style: `Eq`/`Has` helpers, `Main` returns fail count), asserting: `Json.Get` on missing path is null and `Json.Num(null)==0`; `ParseLeagueUrl("https://fantasy.espn.com/football/team?leagueId=123&teamId=4&seasonId=2026")` gives 123 and 4 and true, and `ParseLeagueUrl("nonsense")` is false; settings round-trip (`Save` then `Load` in a temp file) preserves all fields and the saved file text contains none of the plaintext key, `SWID` or `espn_s2` values; `MissingMessage()` names "Sign in" when cookies empty and "league" when league empty.
- [ ] **Step 2: Run** `tests\run-tests.ps1`. Expected: compile errors (types missing), no pass.
- [ ] **Step 3: Implement** Models/Json/AppSettings. `Json` wraps `JavaScriptSerializer` (set `MaxJsonLength = int.MaxValue`). Encrypt the three secret fields with `ProtectedData.Protect(..., null, DataProtectionScope.CurrentUser)`, base64 in the file.
- [ ] **Step 4: Run** the runner. Expected: `ALL PASSED` (the harness prints this when `fails == 0`).

### Task 2: ESPN parsing and client

**Files:** Create `EspnParse.cs`, `EspnClient.cs`; modify `tests/Tests.cs`, `tests/run-tests.ps1` (add the new source files).

**Interfaces:**
- Consumes: Task 1 models, `Json`, `AppSettings`.
- Produces:
  - `static class EspnParse { static LeagueData League(string leagueJson, string freeAgentsJson, int teamId, int week); static int CurrentWeek(string leagueJson); }`
  - `class EspnClient { static LeagueData Fetch(AppSettings s); }` throws `BriefException` (defined in `Models.cs`: `class BriefException : Exception`) with a plain message.

Shape to parse (from espn-api source; confirmed live in Task 7): league JSON has `status.currentMatchupPeriod`, `settings.rosterSettings.lineupSlotCounts` (slot id string to count; ids 0 QB, 2 RB, 4 WR, 6 TE, 16 D/ST, 17 K, 20 bench, 21 IR, 23 RB/WR/TE flex; skip bench/IR/zero), `teams[]` (`id`, `roster.entries[].playerPoolEntry.player`), `schedule[]` (`matchupPeriodId`, `home.teamId`, `away.teamId`). A player node has `fullName`, `defaultPositionId` (1 QB, 2 RB, 3 WR, 4 TE, 5 K, 16 D/ST), `proTeamId` (1 ATL 2 BUF 3 CHI 4 CIN 5 CLE 6 DAL 7 DEN 8 DET 9 GB 10 TEN 11 IND 12 KC 13 LV 14 LAR 15 MIA 16 MIN 17 NE 18 NO 19 NYG 20 NYJ 21 PHI 22 ARI 23 PIT 24 LAC 25 SF 26 SEA 27 TB 28 WSH 29 CAR 30 JAX 33 BAL 34 HOU), `injuryStatus`, `ownership.percentOwned`/`percentStarted`, `stats[]` where the weekly projection is the entry with `scoringPeriodId == week`, `statSourceId == 1`, `statSplitTypeId == 1`, value `appliedTotal`. Free-agent JSON is `players[].player` with the same player shape.

- [ ] **Step 1: Write failing tests** using small inline JSON fixtures: roster player normalised with correct name/position/team/projection/ownership; player with no weekly projection gets `OnBye == true` and `Projected == 0`; opponent roster chosen from the `schedule` entry for the week where the user's team is home or away; lineup slots exclude bench/IR and map ids to names in order; free agents parsed from `players[].player`; `CurrentWeek` reads `status.currentMatchupPeriod`; missing `schedule` match gives empty opponent roster (no throw).
- [ ] **Step 2: Run** the runner. Expected: FAIL (missing types).
- [ ] **Step 3: Implement** `EspnParse`. Then `EspnClient.Fetch`: GET `https://lm-api-reads.fantasy.espn.com/apis/v3/games/ffl/seasons/{Year}/segments/0/leagues/{LeagueId}?view=mTeam&view=mRoster&view=mSettings&view=mMatchup` with a `Cookie: espn_s2=...; SWID=...` header, then again with `scoringPeriodId={week}` for rosters; free agents via `?view=kona_player_info&scoringPeriodId={week}` with header `x-fantasy-filter: {"players":{"filterStatus":{"value":["FREEAGENT","WAIVERS"]},"limit":25,"sortPercOwned":{"sortPriority":1,"sortAsc":false}}}`. Enable TLS 1.2. Map HTTP 401/403 to `BriefException("ESPN rejected your sign-in. Sign in to ESPN again in Settings.")` and other failures to a message with the exception type name only.
- [ ] **Step 4: Run** the runner. Expected: `ALL PASSED`.

### Task 3: Stadiums and weather

**Files:** Create `Stadiums.cs`, `Weather.cs`; modify tests and runner.

**Interfaces:**
- Produces: `static class Stadiums { static Dictionary<string, Stadium> All; }` (32 teams keyed by ESPN abbreviation; `class Stadium { double Lat, Lon; bool Dome; }`). `static class WeatherService { static List<Game> ParseScoreboard(string json); static WeatherInfo ParseForecast(string json, DateTime kickoffUtc); static List<Game> FetchGames(int year, int week); static WeatherInfo FetchFor(Game g); }`. `FetchFor` returns `new WeatherInfo{Dome=true}` for domes without any network call, and `null` on failure.

- [ ] **Step 1: Write failing tests:** `Stadiums.All.Count == 32`; DET is dome, BUF is not; `ParseScoreboard` on a fixture (`events[].date` like `2026-12-14T18:00Z`, `competitions[0].competitors[]` with `homeAway` and `team.abbreviation`) returns the right home/away/kickoff in UTC; `ParseForecast` on an Open-Meteo fixture (`hourly.time/temperature_2m/windspeed_10m/precipitation_probability`) picks the hour matching kickoff; no matching hour returns null; `FetchFor` for DET returns Dome without network (use a game whose home is DET and assert no exception with no connectivity needed).
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** Scoreboard URL `https://site.api.espn.com/apis/site/v2/sports/football/nfl/scoreboard?seasontype=2&week={week}&year={year}`. Forecast URL `https://api.open-meteo.com/v1/forecast?latitude=..&longitude=..&hourly=temperature_2m,windspeed_10m,precipitation_probability&temperature_unit=fahrenheit&windspeed_unit=mph&timezone=UTC&forecast_days=16`. Stadium coordinates: reuse the table in `..\fantasy-football\stadiums.py`.
- [ ] **Step 4: Run.** Expected: `ALL PASSED`.

### Task 4: News and packet

**Files:** Create `News.cs`, `Packet.cs`; modify tests and runner.

**Interfaces:**
- Produces: `static class NewsService { static List<string> ParseRss(string xml); static Dictionary<string,List<string>> Match(IList<string> names, IList<string> headlines, int maxPerPlayer); static Dictionary<string,List<string>> Fetch(IList<string> names); }` (`Fetch` never throws; empty lists on failure). `static class Packet { static string Build(LeagueData league, Dictionary<string,WeatherInfo> weatherByTeam, Dictionary<string,List<string>> news, List<string> failed); }`

- [ ] **Step 1: Write failing tests** (port of the Python packet tests): sections `LINEUP SLOTS`, `ROSTER`, `OPPONENT`, `FREE AGENTS`, `WEATHER`, `NEWS` present; failed sources appear after `UNAVAILABLE SOURCES`; dome renders `DET: dome`; outdoor renders `BUF: 25F, wind 18 mph, precip 60%` for 25.5/18.2/60; BYE and OUT flags appear on player lines; empty free agents prints `none found`; news headline included and players with no news omitted from the NEWS section; `ParseRss` returns item titles from an `<rss><channel><item><title>` fixture; `Match` is case-insensitive, caps at `maxPerPlayer`, matches an accented name, and returns an empty list for players with no hits.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** Player line format: `- Name (POS, TEAM) proj 12.3, owned 55.5%, started 40%` plus ` [BYE, OUT]` flags when present (injury shown unless null/`ACTIVE`). Feeds: `https://www.rotowire.com/rss/news.php?sport=NFL`, `https://www.espn.com/espn/rss/nfl/news`, `https://www.cbssports.com/rss/headlines/nfl/`.
- [ ] **Step 4: Run.** Expected: `ALL PASSED`.

### Task 5: Claude client and orchestrator

**Files:** Create `Claude.cs`, `Briefing.cs`; modify tests and runner.

**Interfaces:**
- Consumes: Tasks 1-4.
- Produces: `static class ClaudeClient { const string Model = "claude-sonnet-5-5"; static string SystemPrompt; static string BuildRequest(string packet); static string ParseReply(string json); static string Brief(string packet, string apiKey); }`. `static class Briefing { static string Run(AppSettings s, Action<string> progress, string briefsDir); }` with injectable seams: `static Func<AppSettings,LeagueData> GetLeague; static Func<int,int,List<Game>> GetGames; static Func<Game,WeatherInfo> GetWeather; static Func<IList<string>,Dictionary<string,List<string>>> GetNews; static Func<string,string,string> GetBrief;` defaulting to the real services.
- `SystemPrompt` is the prompt from `..\fantasy-football\brief.py` (START/WATCH/WAIVERS/OPPONENT, never start BYE/OUT, use only the packet, end with "Sources unavailable:" line).

- [ ] **Step 1: Write failing tests:** `BuildRequest` JSON has model `claude-sonnet-5-5`, `max_tokens` 2500, the system prompt, and the packet as the user message; `ParseReply` returns `content[0].text`; `SystemPrompt` contains `PPR`, `BYE`, `OUT`, `explain`, `Sources unavailable`; `Briefing.Run` with fakes saves `YYYY-MM-DD.txt` containing the brief and returns it; with `GetGames` throwing, the packet passed to `GetBrief` lists `weather` under `UNAVAILABLE SOURCES`; with `GetNews` throwing, lists `news`; with `GetLeague` throwing `BriefException`, `Run` rethrows it and writes no file; with `GetBrief` throwing, `Run` throws a `BriefException` whose message contains "Claude" and not the fake error text; an incomplete `AppSettings` throws `BriefException` with `MissingMessage()`.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** `Brief` POSTs to `https://api.anthropic.com/v1/messages` with headers `x-api-key`, `anthropic-version: 2023-06-01`, `content-type: application/json`. Weather is keyed by both teams of each game. News names are roster plus free agents. `progress` is called before each phase ("Reading ESPN...", "Checking weather...", "Reading news...", "Asking Claude...").
- [ ] **Step 4: Run.** Expected: `ALL PASSED`.

### Task 6: Window, ESPN sign-in, build

**Files:** Create `Theme.cs`, `MainForm.cs`, `EspnLogin.cs`, `Program.cs`, `build.ps1`; copy `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`, `WebView2Loader.dll` and `logo.ico` from `..\MultiRbx`.

**Interfaces:**
- Consumes: `AppSettings`, `Briefing.Run`.
- Produces: `FantasyAssistant.exe`.
- `MainForm`: dark `Theme` colors copied from MultiRbx's `Theme`; tabs Brief / History / Settings. Brief: button "Get my brief" runs `Briefing.Run` on a background thread, shows progress, then the text in a read-only multiline box; an error `BriefException` shows its message in red. History: list of saved brief dates; selecting one shows it. Settings: "Sign in to ESPN" button (opens `EspnLogin`), league URL box (parsed with `AppSettings.ParseLeagueUrl`, shows the parsed IDs), year box (default current year), Claude key box (masked), Save button.
- `EspnLogin`: WebView2 window navigating to `https://www.espn.com/login`; after sign-in, reads cookies `espn_s2` and `SWID` via `CoreWebView2.CookieManager.GetCookiesAsync("https://www.espn.com")`; closes itself and returns them; a "Done" button lets the user confirm.

- [ ] **Step 1: Write `build.ps1`** modelled on MultiRbx's: `/target:winexe /platform:x64`, references `System.Windows.Forms`, `System.Drawing`, `System.Security`, `System.Web.Extensions`, and the WebView2 DLLs; compile every logic and UI file.
- [ ] **Step 2: Implement** the UI files. Keep logic out of them: they call `AppSettings`, `Briefing` and `EspnLogin` only.
- [ ] **Step 3: Build.** Run `.\build.ps1`. Expected: `FantasyAssistant.exe` exists, no compile errors.
- [ ] **Step 4: Smoke test.** Launch the exe, confirm the process stays alive for 5 seconds and the main window title is "Fantasy Assistant", then close it. Expected: alive and titled.
- [ ] **Step 5: Run** `tests\run-tests.ps1` again. Expected: `ALL PASSED`.

### Task 7: Live check with the user's league (needs the user)

- [ ] **Step 1:** User opens the exe, signs in to ESPN, pastes the league URL and Claude key in Settings, clicks "Get my brief".
- [ ] **Step 2:** If ESPN parsing or fields mismatch the real JSON, fix `EspnParse` and add a fixture test first for each mismatch, then rerun the suite.
- [ ] **Step 3:** Read the brief with the user: no BYE/OUT starters, plausible waivers, weather and news mentioned where relevant.

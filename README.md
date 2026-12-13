# Fantasy Manager

A Windows desktop app that shows your ESPN fantasy football league in a cleaner dark interface. It reads from ESPN, and the only thing it can change is which of your players start or sit this week (Edit lineup on My Team, or paste Claude's reply on the Lineup Helper), always after you confirm. It never claims players, makes trades or posts anything.

Unofficial and not affiliated with ESPN, FantasyPros or any NFL team. It uses ESPN's undocumented web API, which ESPN can change or block at any time.

## Run it
Download the newest `FantasyManager-v*.zip` from the [Releases](https://github.com/buzzeebee/FantasyManager/releases) page, unzip it anywhere you can write to, and double-click `FantasyAssistant.exe`. Windows 10 or 11 (64-bit) with the Microsoft Edge WebView2 runtime, which ships with Windows 11.

First time: open **Settings**, click **Sign in to ESPN**, paste your team page address (from espn.com, it contains `leagueId` and `teamId`), set the season and save.

## Pages
Home, My Team, Standings, Schedule, Players (free agents and search), Tiers (FantasyPros consensus rankings as S to G tiers, with your players and free agents marked), Player Details, Lineup Helper, Settings, plus a bell for injury and bye changes on your own players.

The Lineup Helper builds a text pack you paste into Claude yourself. There is no Claude API and no API key.

## Updates
The app looks for a newer release on this page when it starts and every few hours, and shows a popup with what is new. You choose whether to install: **Update now** downloads the release zip from GitHub, closes the app, replaces the files and opens it again. The old files are kept in `previous-version` and put back if anything fails. **Skip this version** hides that version, and Settings has a switch to turn the check off. Your ESPN sign-in and settings live outside the app folder and are never touched.

## Build from source
You need the three Microsoft WebView2 SDK files next to the sources (they are not in this repository). Get the NuGet package `Microsoft.Web.WebView2` (tested with 1.0.4370.26), open it as a zip, and copy `Microsoft.Web.WebView2.Core.dll` and `Microsoft.Web.WebView2.WinForms.dll` from `lib/net462`, and `WebView2Loader.dll` from `runtimes/win-x64/native`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-tests.ps1
```
Uses the .NET Framework C# 5 compiler (`csc.exe`) and no package manager. Close the app before building.

## Publish a release
Change `Current` in `Updater.cs` (for example `1.1.0`) and run `package.ps1`. It runs the tests, builds, and writes `dist\FantasyManager-v1.1.0.zip`. Create a GitHub release tagged `v1.1.0`, attach that zip, and write the release notes: they appear in the update popup as "What is new". Only a regular (not draft, not pre-release) release with a zip named `FantasyManager-v<version>.zip` is offered.

## Preview the UI without the app
Serve the `ui` folder (for example `python -m http.server --directory ui`) and open `index.html`. It then uses made-up sample data from `ui/mock-data.json`. Add `?mock=setup`, `?mock=error`, `?mock=auth` or `?mock=loading` to see other states.

## Tiers and FantasyPros
The Tiers page reads the public FantasyPros ranking pages (about one request every 5 seconds, only when you open the tab, at most every 6 hours, or every 15 minutes by hand). Their terms limit copying their content, so this is for your own use; see `TIERS_DECISIONS.md`. Rankings are cached in `%APPDATA%\FantasyAssistant\tiers-cache.json` and tier memory in `tiers-state.json`.

## Where things are stored
- `%APPDATA%\FantasyAssistant\settings.json`: league, team, season, and your ESPN sign-in encrypted for your Windows user.
- `%APPDATA%\FantasyAssistant\roster-state.json`: last-seen roster for the bell.
- `%APPDATA%\FantasyAssistant\briefs\`: saved Lineup Helper packs.
- Signing out removes the sign-in and the roster history.

## Code map
`MainForm.cs` hosts the page and handles commands; `Commands.cs` validates every message from the page; `Snapshot.cs` turns ESPN JSON into the one object the UI shows; `EspnClient.cs` talks to ESPN; `Notifier.cs` makes bell notes; `Packet.cs`/`Briefing.cs` build the Claude text. Data shapes are in `docs/espn-data.md`, progress in `docs/ledger.md`.

## Games tab (live game watching)

- One card per NFL game with at least one of your **starters** (including D/ST and K): score, clock, possession, down and distance, a field graphic with the ball and first-down line, ESPN's last play, scoring history, and your starters' live fantasy points. Click **Details** for quarter-by-quarter, play-by-play and starters' stats.
- A red **!** next to Games while a game with your starters is live (not for upcoming, final or stale data).
- When a starter scores, the whole app celebrates on any page; big plays and turnovers get banners. Settings has a Game Effects switch and a preview. Windows reduced-motion is respected.
- Data: ESPN's public scoreboard and game summaries (no sign-in sent), polled every 5 s while a relevant game is live, 60 s otherwise, 15 s after trouble. Fantasy points refresh about once a minute while live. Plays already on the feed when the app starts never celebrate.
- Status: tested with real finished-game data and a simulator; **not yet verified against a live game**. See `LIVE_DECISIONS.md` and `docs/espn-live.md`.
- Preview-only simulator: open `ui/` in a browser (see `.claude/launch.json` style server) and use the Simulate game button; it never loads inside the real app.

# Ledger: plan docs/superpowers/plans/2026-12-09-fantasy-assistant-csharp.md
(Not a git repo; no commits. Test command: powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-tests.ps1; bypass is per-process only.)
Pre-flight: Tasks 2-5 consume Models/Json from Task 1 as specified; no conflicts.
Task 1: complete (run-tests.ps1 -> ALL PASSED)
Task 2: complete (run-tests.ps1 -> ALL PASSED). Parsing verified on fixtures only; live ESPN shape check is Task 7.
Task 3: complete (run-tests.ps1 -> ALL PASSED). Live scoreboard/forecast check deferred to Task 7 smoke.
Task 4: complete (run-tests.ps1 -> ALL PASSED). Ruling: news matches headline text only, not RSS summary, to keep parsing simple (shortcut noted in News.cs).
Task 5: complete (run-tests.ps1 -> ALL PASSED). Logic layer done; Claude call, scoreboard, forecast, RSS and ESPN fetch untested live.
Task 6: complete (build.ps1 -> FantasyAssistant.exe, no errors; run-tests.ps1 -> ALL PASSED; smoke: process alive 5s, title "Fantasy Assistant", closed cleanly). UI not visually inspected.
Task 6: Ruling: sign-in uses a throwaway WebView2 profile deleted afterwards (same as MultiRbx login) - no ESPN session left behind, user signs in again whenever cookies expire.
Task 6: Ruling: added "plain text only, no markdown" to the Claude prompt - the window shows raw text.
Task 6: Ruling: a second brief on the same day overwrites that day's file - one file per date keeps History simple.
Live check (no credentials): scoreboard 15 games wk14, Open-Meteo forecast for NE, RSS news matched Higgins and Mahomes.
Task 7: pending - needs user (sign in, league URL, Claude key, first run).
Final: self-review only (no fresh reviewer).
Change of plans (2026-12-09): no-API data-block window replaced by full "Fantasy Football Manager" app (WebView2 UI). User spec has 9 stages; design doc docs/superpowers/specs/2026-12-09-fantasy-manager-webui-design.md. Second mockup (player detail page) adopted for Player Details look.
Stage 1: complete. Live ESPN discovery run with the app's own stored sign-in (cookies never printed). Findings in docs/espn-data.md. Raw dumps kept in the session scratchpad only (contain league member ids): delete when done.
Stage 1: Ruling: expert sentiment, EPA percentiles and injury body diagram from mockup 2 are omitted - ESPN does not return them and the spec forbids invented data.
Stage 1: Ruling: image 2 uses a lime/green data color; spec says muted purple accent. Purple stays for nav/buttons/links; lime-to-red scale used only for data quality (good/bad values), all via CSS variables so it is easy to change.

## Stage 2 (WebView2 shell) - complete
- Data layer: Snapshot.cs + Commands.cs tested (ALL PASSED); live snapshot verified on real league (8 teams, 56 games, images HTTP 200).
- Finding: roster-row injuryStatus is always NORMAL; use player.injuryStatus.
- Ruling: league fetch uses 4 views (mTeam,mRoster,mSettings,mMatchupScore) ~4MB instead of 6.7MB; verified it keeps members, schedule points, records, projections.
- UI foundation: index.html, styles.css, core.js, components.js, main.js, pages/*, mock.js + mock-data.json (fictional). Verified in browser (setup/error/auth states, no console errors) and in the real app via --screenshot (live data, Settings page).
- Pages other than Settings are placeholders until their stages.
- TODO Stage 9: remove --screenshot flag, delete scratchpad dump/, rebuild exe.

## Stage 3 (Home) - complete
- NewsService.ParseItems/Latest (title, link, image, source, time) tested; snapshot.news filled by MainForm; unsafe links dropped.
- Home: header, matchup (projected sums from starters, null if none), standings top 6, starting lineup (sorted by slot), news. Verified in browser and real app with live data.

## Stage 4 (My Team, Standings) - complete
- My Team: Starters/Bench/IR groups (sorted by slot), photo, status, opponent, projected and actual in separate columns, rostered %; rows open Player Details (#/player/id, built in stage 6).
- Ruling: "recent form" omitted - snapshot holds only the current week; weekly history comes with the player card in stage 6 (spec: omit missing data).
- Standings: sortable by every column (verified asc/desc in browser), own team highlighted. Verified in browser and real app with live data.

## Stage 5 (Schedule, Players) - complete
- C#: `freeAgents` command (position whitelist), `EspnClient.PlayerFilter/GetPlayersRaw`, `Snapshot.PlayerList`; search + freeAgents handled on a worker thread in MainForm using the cached NFL schedule. Tests added (Stage5) - ALL PASSED.
- Schedule: my season (result, score, current week highlighted) + all league matchups for any week (prev/next). Scores only for finished games.
- Players: position tabs, top available by rostered %, name search debounced 350 ms (4 keystrokes -> 1 request, verified), stale responses ignored, focus kept while typing, error/empty/loading states. Results cached in FF.playerCache for Player Details.
- Ruling: matchup "details" = League matchups card on Schedule (home matchup card links there); no separate page. Cost if wrong: small, one extra page later.
- Ruling: projected shown as a dash on bye weeks (ESPN sends 0). Injured players keep ESPN's own 0.0.
- Note: `--screenshot` can't write inside the OneDrive folder; use a temp path.

## Stage 6 (Player Details) - complete
- C#: `PlayerCardFilter`, `GetPlayerCardRaw`, `Snapshot.PlayerCard` (weekly actuals, 12 known stat ids only, newest first), `playerCard` command; Stage6 tests ALL PASSED.
- Bug found live and fixed (test first): the card includes last season, so last year's week-14 actual showed as this week's. `ProInfo.Season` now filters stats by season id.
- Page: photo/profile, ownership, ranks, ESPN outlook, points-by-week bar chart (actual only, season average line), game log this and last season with position-specific columns, upcoming opponents + bye. Omitted (not in ESPN data): expert sentiment, EPA, injury diagram, ADP trend.
- Card fields that are null fall back to league-data values (this week's projection).
- Verified in browser (mock) and real app with live QB and RB pages.

## Stage 7 (Lineup Helper) - complete
- C#: `Snapshot.MatchupRatings` (positionAgainstOpponent -> position/opponent -> avg + rank), `Packet.Extras` (standings, matchup ratings, risks, outlooks), `getPack`/`copyPack` commands, progress messages, `Briefing.Run` extras overload. Stage7 tests ALL PASSED. No Claude API anywhere.
- Live check with the real account: pack built (12.6k chars, all 8 sections present, cookies not in text); real matchup ratings returned for every starter.
- Page: Get my data / Copy for Claude / Open Claude (+ show text), weak spots (byes, injuries, missing projections, bench players ESPN projects higher, thin depth), projected points by position vs opponent, matchup favourability (Easy/Average/Hard, rank of 32), starters/bench/IR lists.
- Ruling: rank 32 = easiest (higher avg points allowed = higher rank, confirmed from ESPN's numbers). Easy >= 23, Hard <= 10.
- Bug found live: matchup table body empty (children passed as attrs); fixed.
- Note: copy to clipboard is done by the host (Clipboard.SetText), not the page.
- Not driven by click in the real window (no UI driver); getPack/copy logic verified through a scratch harness + browser mock.

## Stage 8 (Settings, notifications) - complete
- New `Notifier.cs` (pure): compares the roster with the last saved state (`%APPDATA%\FantasyAssistant\roster-state.json`); notes for injury status changes and for a player newly on a bye; first run, new players and unchanged status make no notes; notes kept 14 days, max 30; read flag; different league/season resets; corrupt file = first run. Stage8 tests ALL PASSED.
- MainForm: saves state on each refresh, `markRead` command, 15-minute auto-refresh timer, state deleted on sign out. Snapshot now carries league id.
- Bell: unread badge, panel marks read after 1.5 s open, unread notes in bold. Verified in browser (mock) and live: run 1 = 16 players saved, 0 notes; edited saved state to simulate a change -> run 2 = 1 note; run 3 = still 1 (no repeat).
- Settings: sign in/out, league URL, season, connection status, last updated, refresh, error banner (auth -> "Sign in again", network -> "Try again", setup -> "Open settings"), notifications/privacy card. Expired cookies: ESPN 401/403 -> kind "auth" -> banner with Sign in again (shipped in stage 2, behaviour unchanged).
- Ruling: "availability" notes = bye weeks and injury status only (the user's roster has no waiver/drop state to compare). Cost if wrong: add a kind later.
- Not verified: ESPN sign-in window itself (cookie capture) and a real expired-cookie response; both need the user.

## Stage 9 (polish and release) - complete
- WebView2 locked down: dev tools, context menu, zoom, browser shortcuts off; navigation away from https://app.local/ cancelled; new windows blocked; messages accepted only from https://app.local/ (plus Commands.Parse validation).
- Removed the --screenshot dev flag (Program.cs, MainForm.cs); grep for screenshot/ANTHROPIC/ClaudeKey/TODO/console.log finds nothing.
- Deleted scratch ESPN dumps (league member ids), preview launch config, test roster state. README.md added.
- Final: tests ALL PASSED; release exe built; launched from the project folder, window "Fantasy Manager", live Home page captured with real data (screen capture of the running exe).
- Left in place on purpose: `fantasy-football/` (old Python prototype, unused), ui/mock.js + mock-data.json (standalone preview only, inert inside the app).
- Known gaps: sign-in window and real expired-cookie response not exercised by me; buttons not clicked in the real window (no UI driver).

## Post-release changes
- Open ESPN lineup button (My Team header, Lineup Helper): opens fantasy.espn.com team page via existing openLink command. Read-only rule kept.
- Sidebar bigger (248px wide, 50px rows, 16px text, 22px icons; collapsed mode 72px).
- New Rosters page (#/rosters/<teamId>): team list on the left, picked team's starters / bench / IR on the right. Standings rows click through to it. Snapshot gains `rosters` (every team id -> players), test Stage9 RED->GREEN, suite ALL PASSED. Roster table moved to shared `ui.rosterGroup`.
- Verified: browser mock at 1280 wide; live exe launched, clicked Rosters, real league data shown.
- Known: table scrolls sideways in narrow windows, long names truncate; owner shows "username username" because ESPN sends that for some members.

## Lineup editing (plan docs/superpowers/plans/2026-12-09-lineup-edit.md)
Task 1: complete - Lineup.cs (SlotId, CanPlay, Check, Plan) + Swap class; Stage10 tests written first (compile-RED), then ALL PASSED; Lineup.cs added to build.ps1 and run-tests.ps1.
Task 2: complete - Lineup.ParseBlock/Body/Verify + prompt asks for LINEUP BLOCK; tests written first (compile-RED), then ALL PASSED. Ruling: markdown noise (**, `, bullets, code fences) in the block is ignored and block ends at first blank line after it starts; cost if wrong: a reply that puts blank lines inside the block loses lines after the blank (error shows, nothing is sent).
Task 3: complete - Commands.Parse accepts previewLineup (text 1..20000) and setLineup (1..20 {id,slot}, slot whitelist without IR, no duplicate ids); other commands keep the 4000-char cap; tests written first (compile-RED), then ALL PASSED.
Task 4: complete - EspnClient.DescribeFailure (tested: cookie values hidden, body cut at 300) + SetLineup (POST to lm-api-writes .../transactions/, UNVERIFIED shape, never sent yet); MainForm previewLineup (no network) and setLineup (re-Plans on held roster, writes, re-reads league, Verify, then Reload); Swap.FromSlot added. Tests ALL PASSED, build exit 0. Nothing sent to ESPN.
Task 5: complete - My Team Edit lineup mode (click two players or drag one onto another, local legality check via ui.moveProblem mirroring Lineup.cs, confirm banner, busy state, ESPN's real error shown); Lineup Helper 'Apply Claude's lineup' (paste, Check changes via previewLineup, list of changes, Apply to ESPN via setLineup); mock.js fakes both for the standalone preview only. Verified in browser preview: illegal swap toast, legal swap banner, confirm, drag, empty/no-block/good paste, apply. Bug found and fixed: Check button was disabled by an empty-at-render textarea. Tests ALL PASSED, build ok. Not yet verified in the real app window or against ESPN.
Task 6: complete - REAL test with the user's OK (Concepcion<->Fields, both Sunday WRs, unlocked): swap accepted by ESPN (200, isPending:false), roster re-read showed it; swap back accepted; first re-read right after the swap back still showed the old state (ESPN read lag), a later read showed the original lineup restored. Fix: MainForm.setLineup now re-reads up to 4 times, 1.5 s apart, before reporting "not shown". Endpoint/body shape confirmed (docs/espn-data.md). Settings text, README, EspnClient comment updated: app is no longer purely read-only. Tests ALL PASSED, build ok. Not exercised in the real window by mouse: Edit lineup clicks/drag and the paste box (verified in browser preview only).
Post-Task 6 UI: My Team swap flow reworked per user request - Swap button on each row, partner rows highlighted (others dimmed) with "Swap here", then a PREVIEW of the whole lineup after the swap (green "In at SLOT" / red "To bench" rows, starters projected before -> after) before Confirm. Drag and drop kept. Verified in browser preview (starter-first, bench-first, cancel, confirm). Real window not clicked.
## Games tab, Stage 2: Live.cs engine + tests complete (run-tests.ps1 -> ALL PASSED; mutation-checked).
## Games tab, Stage 3: UI + field complete (browser preview verified).
## Games tab, Stage 4: LiveSession/LivePoller + MainForm hookup complete; real scoreboard verified (upcoming); live behaviour not yet verified.
## Games tab, Stages 5-6 complete: effects + final testing (live behaviour not yet verified; see LIVE_DECISIONS.md).

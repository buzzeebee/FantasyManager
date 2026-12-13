# Fantasy Football Manager: staged build plan

> Executed inline (user chose native). Stage order and completion rules come from the user's spec: build, test, fix, report, then move on. No stage is complete without a compile, a UI check and (where it applies) a live ESPN check.

**Goal:** A Windows desktop app (C# 5 + WebView2) showing the user's real ESPN league in a clean dark UI: Home, My Team, Standings, Schedule, Players, Player Details, Lineup Helper, Settings, injury notifications.

**Specs:** `docs/superpowers/specs/2026-12-09-fantasy-manager-webui-design.md`; data shapes in `docs/espn-data.md`; the user's full spec (rules below).

## Global rules (from the user's spec)
- Read-only against ESPN. No trade page, premium, ads, lineup edits, Claude API or key, custom window chrome, avatar, banner photo.
- Every number shown comes from ESPN or an identified real source. Missing data is omitted or shown as unavailable. Projected and actual points are always labelled differently. Mock data is only for standalone UI development (`ui/mock-data.json`), never in the app.
- Never print or log cookies; never put secrets in UI files or in JSON sent to the page; validate every command the page sends.
- Reuse existing code: `EspnClient`, `EspnParse`, `Weather`, `News`, `Packet`, `Instructions`, `EspnLogin`, `AppSettings`.
- Look: neutral near-black, flat 1px-border cards, 6-8px radius, no gradients/glow/shadows, one muted purple accent for active nav, primary buttons and links only; lime-to-red scale only for data quality; Segoe UI; right-aligned tabular numbers; quiet line icons; independent scrolling; works from 1920x1080 down to a small window.

## Architecture
- C# reads ESPN and builds one normalized JSON "snapshot" (`Snapshot.Build`) that is posted to the page. Heavier lookups (search, player card) are requested by the page and answered with a message carrying the same request id.
- Page to C# commands (whitelist): `ready`, `refresh`, `signin`, `signout`, `saveSettings{leagueUrl, year}`, `copyPack`, `search{q}`, `playerCard{id}`, `openLink{url}` (http/https only).
- UI files in `ui/` (`index.html`, `styles.css`, `app.js` bridge/router/store, `components/*.js`, `pages/*.js`, `mock-data.json`), classic scripts under one `FF` namespace so the page also works opened as a plain file for design work. The app serves `ui/` at `https://app.local/` through a WebView2 virtual host mapping.
- A hidden dev flag `--screenshot <png>` loads the real page and saves a picture of it, so the real window can be checked without a human. Removed in Stage 9.

## Snapshot contract (C# to page)
`{ok, error, status{signedIn, leagueSet, fetchedAt}, league{name, season, week, finalWeek, size}, myTeamId, teams[{id, name, abbrev, logo, owner, wins, losses, ties, pf, pa, pct, streak, seed, rank}], schedule[{week, home{teamId, points}, away{teamId, points}, winner}], roster[player], opponentRoster[player], proTeams{ABBR:{name, location, bye, games[{week, opp, home, date}]}}, news[{title, source, time, link, image}], notifications[{id, playerId, text, time}]}`
`player = {id, name, pos, team, proTeamId, jersey, injury, slot, projected, actual, owned, started, ownedChange, adp, posRank, overallRank, opp{abbr, home, date}, headshot, outlook}`

---

## Stage 1: ESPN foundation (done)
Existing project inspected; live data confirmed and documented in `docs/espn-data.md`. Tests: 90+ assertions pass.

## Stage 2: WebView2 shell and UI architecture
- C#: `EspnClient` raw fetch methods (league, NFL schedule); `Snapshot.cs` with tests on fixtures; `Commands.cs` (parse and validate page messages) with tests; `MainForm.cs` rewritten as a WebView2 host (virtual host, message bridge, settings persistence, background refresh, `--screenshot`).
- UI: `index.html`, `styles.css` (design tokens), `app.js` (bridge, store, router, standalone mode using `mock-data.json`), shared components (icons, avatar with initials fallback, table, card, empty/error/loading states), sidebar with the 7 items, header with search box and notification bell shell.
- Done when: C# compiles, tests pass, the page renders in a normal browser from mock data with working navigation and no console errors, and the real app opens to the same shell (screenshot) and to Settings when not set up.

## Stage 3: Home
Header (team, league, rank, record, points for), next matchup card (both logos, week, projected points when available, click opens matchup details), standings preview, roster preview, latest NFL news (headline, thumbnail when the feed has one, source, time). Loading, empty and error states. Needs `News` extended to return link, image, source and time per item.

## Stage 4: My Team and Standings
Roster grouped Starters / Bench / IR-or-unavailable with photo, position, team, opponent, injury, projected vs actual, recent form; clicking a player opens Player Details. Standings table sortable by each column; own team highlighted.

## Stage 5: Schedule and Players
Schedule with week switcher and matchup detail. Players page: debounced search (ESPN `filterName`), free-agent list, availability from `onTeamId`, loading / no-results / error states.

## Stage 6: Player Details
Layout follows the second mockup: left column photo card, ownership/ADP card and ranks; right column outlook, game log table (weekly actual points and key stats from the player card, last two seasons), upcoming opponents, and a performance chart from real weekly points. Anything ESPN does not provide is omitted.

## Stage 7: Lineup Helper
Keep Get My Data and Copy for Claude. Add weaknesses (empty or weak positions, bye and injury risks), projected points by position, matchup favourability from `positionAgainstOpponent`, starters/bench/injured grouping, and a fuller structured packet (all roster data, outlooks, weather, news, opponent, standings context).

## Stage 8: Settings and notifications
Sign in/out, league URL, season, connection status, refresh, error info; expired-cookie handling. Bell lists changes (injury status or availability) on the user's own players, found by comparing the last saved roster state with the new one; no repeats for unchanged status.

## Stage 9: Final polish
Click every control, resize, offline and error states, clipboard, remove dev-only code (`--screenshot`, scratch dumps), final compile and tests.

# Fantasy Football Manager - Games Tab (Live NFL Game Watching) - v2

This is the user's own spec (approved by them on 2026-12-09, supersedes the draft design in `2026-12-09-games-tab-design.md`). Stored verbatim in substance; section numbers are referenced by the plan and tests.

Project: existing Fantasy Football Manager Windows desktop app (C# 5 + WebView2, no NuGet). New feature only; do not rebuild or replace existing functionality.

## 0. Global rules
- Inspect existing code before modifying it. Reuse existing ESPN auth and data structures. No second auth system, no second polling system.
- All network calls happen in C#, asynchronously. The HTML page NEVER fetches ESPN. Use existing WebView2 messaging and JSON conventions.
- Real ESPN data only. Never invent fields, plays, scores, stats or fantasy points. If a field is missing, omit it gracefully and say so in the decisions log.
- Never hardcode a touchdown as +6. Fantasy points always come from actual ESPN league data.
- Never fire events for old plays. Never fire the same play twice.
- Never freeze the UI. Never sacrifice performance for animation.
- Do not break existing pages. No placeholder buttons or unfinished UI.
- Do not stop for approval on small decisions: decide within this spec and record in a Decisions Log (`LIVE_DECISIONS.md`): what, why, alternatives.
- Run Stages 1-6 straight through, but never advance past a stage with failing tests or unresolved discovered problems.
- No destructive changes without explaining why.

## 1. Intent
A Games tab to follow NFL games involving the user's own fantasy STARTERS without leaving the app; feels like an NFL broadcast plus a live fantasy tracker. Show: live scores, quarter and clock, possession, down and distance, exact ball position, first-down marker, last play, scoring history, player stats, live fantasy points. Most important: the celebration system; when a starter scores, the whole app should feel like a big moment in a football video game. Priority: accurate live data, then visual quality and celebrations, then decoration.

## 2. Scope (v1)
- One game card per NFL game involving at least one player in the user's STARTING lineup (including DST and K).
- No bench players, no opponents' fantasy players, no unrelated NFL games.
- A starter on a bye, or whose team has no game, produces no card. Never crash or show an empty card.
- Games auto-update while played. A noticeable `!` beside Games in the sidebar while at least one relevant game is live (section 5).

## 3. Game card
- Header: LIVE / UPCOMING / FINAL, team abbreviations, logos when available, score, quarter, clock (e.g. `KC 17 - 14 CIN, Q3 4:21`).
- Situation: possession, down, distance, yard line, red-zone status (e.g. `CIN BALL - 2ND & 6 AT KC 38`).
- Broadcast-style football field (not a progress bar): both end zones, yard lines and numbers, ball marker, line of scrimmage, first-down marker, direction of play, red-zone shading. Positions come from ESPN's actual field-position data; if missing, show what is available, do not guess. Ball and marker animate smoothly; never re-render or flash the whole card.
- Last play: ESPN's actual play description, easy to read.
- Scoring history per scoring play: quarter, team, player, scoring type, yardage when available, updated score; newest clearly marked (e.g. `Q1 - CIN - C. Brown - 12-yard rushing TD`).
- Your starters in that game: photo, name, fantasy position, NFL team, current fantasy points, available live stats, injury/availability status when relevant. Fantasy points visually separate from NFL stats. Show "points last updated".

## 4. Page sections
LIVE (most visual attention, clear live indicator), UPCOMING (teams, kickoff, involved starters), FINAL (final score, result, starters' final fantasy points). Proper empty state when no relevant games. Game detail view (click to expand/open): full scoring history, available play-by-play, current situation, player stats, starters' fantasy points, team scores, quarter-by-quarter scoring. Main page stays compact.

## 5. Live definitions
- Live: ESPN game state in-progress (including halftime and weather delays) AND data is fresh.
- Delayed: no successful scoreboard response for more than 30 s. Show "Live data delayed", keep last known data clearly marked stale; never present stale data as fresh.
- Sidebar `!`: only when at least one relevant game is Live per the above. Not for upcoming, final, unrelated, or delayed/stale. Updates automatically.

## 6. Events and celebrations
### 6.1 What counts (decide once, apply everywhere)
- Starter touchdown: scoring player is a starter (rushing, receiving, return TD), OR the passer of a TD pass is a starter. If passer and scorer are both starters, ONE celebration naming both. A DST/ST touchdown counts for the DST starter.
- Starter big play: gain of 20+ yards by a starter (rush, reception, return), or a turnover involving a starter (interception thrown/caught, fumble lost/forced/recovered) where identifiable. Kicker field goals by a starter use big-play banner treatment.
- Other touchdown / other big play: same events by non-starters in tracked games.
- Penalty yardage does NOT count as a big play.
- One event per play; highest wins: touchdown > turnover > big play. A 40-yard TD is a touchdown only.
### 6.2 Effects (work on ANY page, never force navigation to Games)
- A. Starter touchdown: full-window celebration ~3.5 s: full-screen team-colored flash, giant TOUCHDOWN type, player name, team, actual play description, confetti across the whole app, stadium-light effect, brief card shake, highlighted game card. Fantasy points per 6.3.
- B. Starter big play: large animated notification with player, actual play description, team, bright card pulse. Turnovers use a red treatment. Smaller than A.
- C. Other player's touchdown in a tracked game: banner slides from top with scorer, team, play description; card pulses. Clearly smaller than A.
- D. Other big plays: small banner or card highlight only. Rate-limit and merge bursts.
- E. Quality: smooth, non-blocking, cheap on CPU/GPU, auto-dismiss, queue overlapping events (cap the queue; drop lowest-priority extras), never trigger twice for one play.
- F. Reversed plays: if a celebrated play later disappears from the feed or is marked nullified/reversed, show a small "Play reversed" banner and correct card and score. Do not re-celebrate.
- G. Reduced motion and settings: honor Windows reduced-motion (`prefers-reduced-motion`): no confetti, no shaking, no rapid flashing; simple static highlights. Settings switch "Game Effects" ON/OFF; OFF stops all celebrations and animated notifications; live data keeps updating.
### 6.3 Fantasy points on a touchdown
ESPN fantasy totals arrive on a 60 s refresh, not per play.
- The celebration fires immediately from play data; its points line reads "FANTASY POINTS UPDATING", never a guessed number.
- On a starter touchdown, request an early fantasy refresh (rate-limited to once per 15 s, never every 5 s).
- When refreshed data shows a higher total for that player, compute the delta (new total minus previous total, both real ESPN values) and show a follow-up `+X.X` badge on the card and a small toast.
- If no increase within 90 s, show no delta. Do not invent one. Always show when fantasy points were last updated.

## 7. ESPN data (Stage 1 verifies all before use)
Scoreboard `https://site.api.espn.com/apis/site/v2/sports/football/nfl/scoreboard`; Summary `https://site.api.espn.com/apis/site/v2/sports/football/nfl/summary?event=<id>`. Verify from real JSON: events, event IDs, teams, scores, state, quarter, clock, possession, down, distance, yard line, situation, last play; plays, play IDs, scoring plays, participants, yardage, TD and turnover markers, descriptions. Handle every missing field. Endpoints are unofficial: parse defensively; surface parse failures as an error state, not silent blanks.
Fantasy points: reuse the existing league integration (~4 MB); refresh about every 60 s only while a relevant game is live; show its age.
Player mapping: map starters to NFL teams and games by ESPN IDs and team abbreviations; handle missing IDs/abbreviations; confirm fantasy player IDs and play-participant athlete IDs share one ID space (and how DST maps).

## 8. Polling
- Relevant game live: 5 s. None live: 60 s. ESPN error or slow: 15 s temporary, auto-recover. Fantasy refresh while live: 60 s.
- Poll summaries only for relevant LIVE games; stop when final. No overlapping requests, ignore outdated responses, cancel irrelevant requests, back off on slowness, recover automatically.
- First poll per game is silent: mark all existing plays seen (also after app start, sleep/wake, reconnect). Plays missed while closed/asleep do not celebrate (intended).

## 9. C# architecture
New `Live.cs`, isolated, pure logic testable without UI or network: `Games(scoreboardJson, myStarters)`, `FieldPos(situation)` (0-100, direction, first-down position, red-zone flag; both directions, end zones, goal-to-go, missing yard line; verify ESPN's yard-line representation first), `NewEvents(seenPlayIds, summaryJson, myStarters)` (play id, player, team, type, description, yardage, belongs-to-my-starters; rules of 6.1; reversal detection), `NextInterval(games)`.
`MainForm` owns polling, fantasy refresh, event detection, duplicate prevention, error handling, messaging. Message shape (adapt to conventions): `{ "type": "live", "games": [], "events": [], "delayed": false, "fantasyUpdated": "<timestamp>" }`. Errors communicated clearly.

## 10. UI
`ui/pages/games.js` + sidebar item. Cards, sections, field, last play, scoring history, starter stats, expanded detail, sidebar `!`, notifications, celebrations. All data via WebView2 messages; update only what changed. The overlay/celebration layer is global (mounted outside any page) so it works on every page without disturbing page state. Match existing app design: flat colors, no gradients in UI chrome, no purple, no generic dashboard look; soft glows and light beams ONLY inside celebration effects and the field graphic.

## 11. Standalone preview and simulator
Games page works in the standalone browser preview using `ui/mock-data.json`, same schema as the real live message. Dev-only Simulate Game control: kickoff, live, scores, down and distance, ball movement, first downs, TDs (starter and non-starter), big plays, turnovers, reversals, delayed data, final. Simulated games are labeled SIMULATED, never appear in the real app, never enter the real event pipeline; the control is compiled/flagged out of production.

## 12. Tests (written before logic where practical; console harness)
Game mapping (one/multiple/none starters, missing player or team info, bye, DST and K). Field position (both directions, own goal line, opponent goal line, midfield, first-down math, goal-to-go, missing yard line, red-zone boundary). Events (TD, starter TD scorer, starter passer TD, other TD, 20+ gain, turnover, penalty not counted, TD beats big play, duplicate play, missing participant, first-poll-silent, reversed). Polling (live, upcoming, final, error, slow, recovery, 30 s stale threshold). UI via simulator (live indicator, sidebar `!`, field updates, TD celebration, big-play banner, turnover banner, other-TD banner, points-updating then +X.X, reversal banner, reduced motion, effects OFF, notifications on other pages, queue cap).

## 13. Stages
1. ESPN investigation (no UI): inspect integration and starter data; pull a finished game's scoreboard and summary JSON; document real field names, field-position format, play IDs, scoring formats, participants, ID-space match, fantasy data structure.
2. `Live.cs` engine + tests against real finished-game JSON; integrate with MainForm only after it works.
3. Games UI + field; refine with mock preview.
4. Live updates + fantasy: polling, summary polling, 60 s fantasy refresh, backoff, delayed indicator, async, multiple simultaneous games.
5. Celebrations + notifications: full effects, cross-page overlay, reduced motion, Game Effects setting, duplicate prevention, reversal handling.
6. Final testing: all of section 12, multi-game, responsiveness, ESPN errors.
Live verification: only when a real game with one of the user's starters is on. Until then state clearly that live behaviour is NOT yet fully verified; never claim it from simulated data.

## 14. Final goal
The user sees every relevant live game, follows the ball, understands the situation, sees starters' real fantasy points, gets major-play notifications, and when a starter scores a touchdown the entire app feels massive. Exciting, polished, accurate, reliable.

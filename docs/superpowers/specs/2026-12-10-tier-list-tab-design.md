# Tier List tab (Lineup Helper): design

## Intent
The user wants a new tab inside the Lineup Helper that shows a tier list of players at every position, so they can decide who to start and who to pick up. It should refresh itself when there is news. The user first asked for ten different tier lists merged into one. After seeing what can actually be read, they chose to use FantasyPros only. Tiers use letters: S, A, B, C, D, E, F, G.

## Why FantasyPros alone is enough
A test fetch showed each FantasyPros position page contains an embedded `ecrData` JSON block. It holds an expert consensus (13 of 65 experts this week) with average rank, best rank, worst rank, start/sit grade, bye week, opponent and global ownership. That already is "many lists merged into one". CBS, NumberFire, Footballguys and Rotowire load but draw their rankings with JavaScript, and NFL.com and Draft Sharks returned errors, so extra sites would each need their own fragile parser.

## Goals
- A "Tier List" tab on the Lineup Helper page (the page has no tabs today, so a small tab strip is added) with one list per position: QB, RB, WR, TE, K, DST.
- Letter tiers S to G per position, built from FantasyPros average rank.
- Weekly and rest-of-season views (toggle, default weekly).
- Players on the user's roster are marked. Free agents are marked. A free agent ranked above the user's worst starter at that position is highlighted as a pickup to consider.
- Refreshes by itself: when the tab opens and the cache is older than one hour, when FantasyPros `last_updated_ts` has moved, and when the existing 15-minute auto refresh sees new news items.
- Works offline from a cached copy, with "last updated" shown.

## Non-goals and anti-goals
- No scraping of other sites now. The fetch code is one source behind a small function so a second source can be added later.
- No waiver claims, drops or trades. The app stays read-only apart from the existing confirmed lineup swap.
- No tier letters that jump around between refreshes for no reason. If the ranking barely moved, the letters must not change.

## Constraints
- C# 5 / `csc.exe`, no NuGet, WebView2 UI in `ui/`, same pattern as `News.cs` (HttpWebRequest, 15 s timeout, failures swallowed per source).
- The page is public, so no sign-in. At most 12 page fetches per refresh (6 positions x 2 views), cached in `%APPDATA%\FantasyAssistant\tiers.json`.
- Pages are about 500 KB each, so fetch on a background thread and never block the UI.
- Tests follow `tests/Tests.cs` with a saved FantasyPros page in `tests/fixtures`.

## Approaches considered
1. **FantasyPros only (chosen).** Smallest, most reliable. Cost: one site to depend on.
2. **Ten separate sites.** Most cannot be read without a hidden browser and each redesign breaks one. Rejected.
3. **FantasyPros plus two or three extras.** More robust if extras load, but each extra is another thing that breaks. Left as a later step.

## Decisions (user's)
- FantasyPros only.
- Tiers are letters S, A, B, C, D, E, F, G.
- Used for both starts and pickups.

## My calls (please check these)
- **How letters are assigned:** fixed bands of positional rank, sized to how deep each position is, so a letter means the same thing every week. Starting values: RB and WR S 1-4, A 5-12, B 13-24, C 25-36, D 37-48, E 49-60, F 61-72, G the rest. QB S 1-2, A 3-6, B 7-12, C 13-18, D 19-24, E 25-30, F 31-36, G rest. TE S 1-2, A 3-5, B 6-10, C 11-14, D 15-20, E 21-26, F 27-32, G rest. K and DST S 1-2, A 3-5, B 6-10, C 11-14, D 15-20, E 21-24, F 25-28, G rest. Bands are one table in code, easy to tune.
- **Scoring:** use the league's scoring (standard, half or full PPR) when the snapshot has it, otherwise half PPR. K and DST have no scoring variant.
- **Free-agent marks:** ESPN's existing free-agent request returns 25 players per call. The builder should ask for a larger list per position and match to FantasyPros by name and team. A ranked player who cannot be matched is shown without a roster or free-agent mark rather than guessed.
- **Pickup highlight rule:** free agent's rank is better than the user's lowest-ranked player at that position, counting only players in a starting slot.

## Left to the builder
Exact layout of the tab strip and tier rows (match existing cards and the dark theme), tooltip content (average rank, best/worst, opponent), mock data for the browser preview, handling of players FantasyPros lists under a different name, and how the "News" refresh is wired to the existing timer.

## Done means
Opening the tab shows all six positions in letter tiers with correct roster and free-agent marks, a cached copy shows when offline, the new parsing and tier-banding code has tests that pass with the rest of the suite, and a live run against the real league shows real data.

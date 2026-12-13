# Games Tab v3 (pop-up toggles, end-zone scores, TD/FG marks, pass arcs) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add per-game pop-up switches, team scores in the end zones, TD/FG marks on the field, and completed-pass arcs, all from real ESPN data only.

**Architecture:** `Live.cs` parses real play data into a new `FieldPlay` (start, catch, end spots, kind, yardage) attached to each game card. `LiveSession` marks plays seen so each animates once. `ui/field.js` draws end-zone scores, the TD/FG mark and the arc. `AppSettings` stores explicit per-game pop-up choices; one shared `FF.fx.allowed(gameId)` check gates every pop-up in `ui/effects.js`.

**Tech Stack:** C# 5 (no NuGet), WebView2 page (plain JS + SVG), existing test runner `tests/run-tests.ps1`.

**Spec:** the pasted "Games Tab v2 improvements" prompt, saved verbatim as `docs/superpowers/specs/2026-12-10-games-tab-v3-prompt.md` in Task 0. Decisions go in `LIVE_DECISIONS.md`. Data facts live in `docs/espn-live.md`.

## Global Constraints

- C# 5 compatible, no NuGet. All network requests stay in C#; the page never fetches ESPN.
- Real ESPN data only. Never invent or estimate plays, yardage, coordinates or scores. Missing data means omit the visual.
- Simulated data never enters the real application or the real event pipeline.
- Every important decision is logged in `LIVE_DECISIONS.md` (what, why, alternatives).
- Write tests first for pure logic. Run all existing and new tests before finishing. State what was not verified against a live game.
- Preserve existing Games UI, ESPN integration, event detection, simulator, Game Effects setting, reduced-motion handling. Do not touch unrelated pages.
- Defaults: per-game pop-up ON only for games with one of my starters; store only explicit choices; prune choices older than 30 days; old settings files must still load.
- Polling stays 5 s unless Task 0 proves ESPN data changes faster AND a request budget is written down.
- The folder is not a git repository, so there are no commit steps. After each task copy nothing; just run the tests.

## Review Focus

- A game with 3-digit score or missing score: end zone shows a placeholder, not 0, and does not overflow.
- Page hidden or app minimized while plays arrive: no backlog of animations on return.
- Several plays in one poll: only the newest per game animates; the rest are marked seen.
- A settings file from before this change (no pop-up field) loads without error and defaults apply.
- A scoring play that disappears from the feed (reversed) while its mark is on screen: mark clears, no replay.

---

### Task 0: Stage 0 data check and decision gates

**Files:**
- Create: `docs/superpowers/specs/2026-12-10-games-tab-v3-prompt.md` (the prompt, verbatim)
- Modify: `LIVE_DECISIONS.md` (new "v3 Stage 0" section), `docs/espn-live.md`
- Read: `tests/fixtures/live-summary-final.json`, `tests/fixtures/live-*.json`

**Interfaces:** Produces the gate results every later task reads: `ARC_MODE` = `full` | `stop`, `POLL_MODE` = `5s` | `2s`.

- [ ] **Step 1: Inspect the fixtures with a script (not by eye) and write down actual field names** for the six Stage 0 items. Known already from the fixture: play `start`/`end` objects hold `yardLine`, `yardsToEndzone`, `possessionText`, `team.id`; plays hold `statYardage`, `yardsAfterCatch` (some passes), `scoringPlay`, `isTurnover`, `isPenalty`, `type.text`. Still to find: a catch location field, play type text for incomplete/interception/throwaway/extra point/2-pt/safety, field goal distance field, and `scoringPlays[]` shape.
- [ ] **Step 2: Count in real fixtures** how many completed passes have `yardsAfterCatch` and whether any field gives the catch spot. Rule: catch spot is real only if a structured field or text pattern gives it consistently in every completed-pass sample. Record the count.
- [ ] **Step 3: Measure update cadence.** Fetch the live scoreboard and a summary URL used by `EspnClient`/`LivePoller` twice at 2 s and 5 s (`Invoke-WebRequest`, read `Cache-Control`, `Age`, `Last-Modified`, body timestamps). If no game is live, record headers only.
- [ ] **Step 4: Record gates in `LIVE_DECISIONS.md`.**
  - `ARC_MODE=full` only if a real catch spot exists. Otherwise `ARC_MODE=stop`: skip Tasks 5-6 arc work, **stop and report to the user** with options (a) no arcs, (b) arc from line of scrimmage to final spot with no catch glide; continue Tasks 1-4 and 7 meanwhile.
  - `POLL_MODE=2s` only if data changes faster than 5 s and a max request rate (requests/min across simultaneous games, relevant live games only) is written with numbers. Else keep 5 s and log the measurement.
- [ ] **Step 5: Verification.** Decisions log has all six items with real field names, plus both gate outcomes. Expected: no code changed yet.

### Task 1: Per-game pop-up choices in settings (C#)

**Files:**
- Modify: `AppSettings.cs` (field, `Load`, `Save`), `MainForm.cs` (message handler + `PostState`), `Commands.cs` (new command type)
- Test: `tests/Tests.cs` (settings tests)

**Interfaces:**
- Produces: `public Dictionary<string, PopupChoice> GamePopups` on `AppSettings` where `PopupChoice { public bool On; public string Day; }` (`Day` = `yyyy-MM-dd` of last change); `public void SetGamePopup(string gameId, bool on, DateTime today)`; `public void PruneGamePopups(DateTime today)` (drops entries older than 30 days); `public bool? GetGamePopup(string gameId)` (null = never chosen). Command `setGamePopup` with `gameId`, `on`. State message to the page includes `gamePopups: { gameId: bool }`.

- [ ] **Step 1: Write failing tests** in `tests/Tests.cs`: `SetGamePopup` then `Save`/`Load` round-trips the choice; a settings file with no pop-up field loads with an empty dictionary; an entry dated 31 days ago is dropped by `PruneGamePopups` and a 29-day-old one is kept; changing game A leaves game B untouched; `GetGamePopup` returns null for an untouched game.
- [ ] **Step 2: Run** `tests/run-tests.ps1`; expect the new tests to fail (members missing).
- [ ] **Step 3: Implement** the members in `AppSettings.cs` using the file's existing serialization (`Json.cs`), tolerant of a missing field. Call `PruneGamePopups` from `Load`.
- [ ] **Step 4: Wire** the `setGamePopup` command in `Commands.cs`/`MainForm.cs` (save settings, re-post state) and include `gamePopups` in `PostState`.
- [ ] **Step 5: Run tests;** all pass, existing ones unchanged.

### Task 2: One shared pop-up check and per-game toggle (UI)

**Files:**
- Modify: `ui/effects.js` (add `fx.allowed`, use it at lines ~204, 228, 252), `ui/pages/games.js` (toggle on card), `ui/styles.css` (only a compact toggle rule using existing tokens), `ui/mock.js`/`ui/core.js` (carry `gamePopups` from state)
- Test: `ui` simulator checks in Task 7 (listed there)

**Interfaces:**
- Produces: `FF.fx.allowed(gameId: string, hasMyStarters: boolean) -> boolean` = `fx.enabled() && (explicit !== undefined ? explicit : hasMyStarters)` where `explicit` is `FF.state.gamePopups[gameId]`. `FF.fx.gameOn(gameId, hasMyStarters)` returns the toggle's current state (ignores the master). Every pop-up kind (starter TD, starter big play/turnover, other TD banner, other big-play banner, reversal banner) calls `fx.allowed` once at the single entry in `effects.js`; nothing is copy-pasted per effect.
- Consumes: `setGamePopup` command (Task 1).

- [ ] **Step 1: Implement `fx.allowed` and `fx.gameOn`** in `effects.js`; route the entry point (the event handler around line 204) through it using the event's `gameId`. Events carry `gameId` already (`Live.cs` line 33).
- [ ] **Step 2: Add the toggle** to the card header in `games.js`: a `<button class="gtoggle ..." aria-pressed>` labelled "Pop-ups", keyboard operable, hidden when `gm.state === 'final'`, `disabled` with `title="Game Effects are off in Settings"` when `!fx.enabled()`. Click sends `setGamePopup`. Update `aria-pressed` on `fx:setting` and state changes without rebuilding the card.
- [ ] **Step 3: Check** with the simulator (Task 7 cases): global OFF suppresses every pop-up; one game OFF suppresses only that game; an untouched game follows its lineup.

### Task 3: End-zone team scores (UI)

**Files:**
- Modify: `ui/field.js` (`ezLt`/`ezRt` text, lines ~28-30 and ~76-79)
- Test: simulator checks (Task 7)

**Interfaces:** `ui.field().update(f, g)` unchanged signature; reads `g.away.score`, `g.home.score`, `g.away.abbr`, `g.home.abbr`. Left end zone = away team, right = home (decision 7 in `LIVE_DECISIONS.md`, re-confirmed in Task 0 item 5).

- [ ] **Step 1: Replace** the spaced abbreviation text with a two-line group per end zone: score (large) and abbreviation (small). Placeholder `–` when score is null/undefined (never 0). Font size chosen by digit count so 1, 2 and 3 digits fit the 100-unit-wide end zone.
- [ ] **Step 2: Update only text content** when the score or abbreviation changes (reuse the existing `last.*` cache); no re-render. No flash or count-up animation under `FF.fx.reduced()`.
- [ ] **Step 3: Verify** in the simulator: away 7 left / home 21 right, then swap teams; missing score shows `–`; a 100+ score fits.

### Task 4: Play parsing in `Live.cs` (scoring marks and pass facts)

**Files:**
- Modify: `Live.cs` (new class `FieldPlay`, parser, attach to card)
- Test: `tests/LiveTests.cs` with real fixtures (`tests/fixtures/live-*.json`; add one trimmed real sample per case if missing, from a finished game)

**Interfaces:**
- Produces: `class FieldPlay { public string Id, Kind; public double StartX = -1, CatchX = -1, EndX = -1; public int Dir, Yards = -1; public bool Complete; ToDict() }` where `Kind` ∈ `td`, `fg`, `pass`, `other`. `static FieldPlay ParsePlay(object play, string awayId, string homeId, string awayAbbr, string homeAbbr)` returns null when positions are inconsistent. `card["lastPlay"]` = the newest `FieldPlay` dict not yet seen, or absent. Scoring rule: `scoringPlay == true` and type TD/FG only; extra point, 2-point and safety give `Kind = "other"`. Positions use the existing `FieldPos` x (0..100, 0 = away goal line). Catch spot only when Task 0 `ARC_MODE=full`; otherwise `CatchX` stays -1.

- [ ] **Step 1: Write failing tests** against real JSON: TD (rush, pass, return), FG (with kick distance if structured, else yardage -1), extra point is not `fg`, 2-point is not `td`, safety is `other`; pass classification completion / incomplete / interception / throwaway (names from Task 0); catch/end position for plays in both directions; missing `end` returns null; catch behind the start by more than the pass allows (inconsistent geometry) returns null.
- [ ] **Step 2: Run** tests; expect failures.
- [ ] **Step 3: Implement `ParsePlay`** reusing `FieldPos` and `Json.Get`; yardage from the structured field only, or description text only if Task 0 found it present in every real sample.
- [ ] **Step 4: Run** tests; pass.

### Task 5: Seen-set, queue cap and polling (C#)

**Files:**
- Modify: `Live.cs` (`GameState.Seen` use at ~413-433), `LiveSession.cs`, `LivePoller.cs` only if `POLL_MODE=2s`
- Test: `tests/LiveTests.cs`

**Interfaces:** Consumes `ParsePlay` (Task 4). Produces `card["lastPlay"]` containing only the **newest** unseen playable play per game per poll (all other new plays marked seen). First poll of a game marks everything seen and emits none.

- [ ] **Step 1: Failing tests:** first poll emits no `lastPlay`; a second poll with three new plays emits only the newest and marks all three seen; the same play never emits twice; a scoring play removed from the feed produces a `reversed` event (existing) and `lastPlay` is not re-emitted; after a simulated sleep/wake gap (session reset) first-poll-silent applies again.
- [ ] **Step 2: Implement** in the existing play loop; reuse `st.Seen`.
- [ ] **Step 3: Polling:** if `POLL_MODE=5s`, change nothing and add a test asserting `Live.LiveSeconds == 5` plus the existing backoff tests. If `2s`, set `LiveSeconds` to 2 only when a game with my starters is live (`AnyLive` of relevant games), keep 15 s trouble back-off, no overlapping ticks (existing single-thread loop), and update the five tests that expect 5.
- [ ] **Step 4: Run all tests;** pass.

### Task 6: Field graphics: TD/FG mark and pass arc (UI)

**Files:**
- Modify: `ui/field.js` (new layers inside the existing SVG, `update(f, g)` reads `g.lastPlay`), `ui/styles.css` (animation rules), `ui/live.js` (pass `lastPlay` through if it filters card fields)
- Test: simulator checks (Task 7)

**Interfaces:** Consumes `g.lastPlay = { id, kind, startX, catchX, endX, dir, yards }`. Produces `ui.field().update` handling: `kind==='td'|'fg'` → mark; `kind==='pass'` with `catchX >= 0` and `complete` → arc. Per-field `animatedIds` set so each id animates once.

- [ ] **Step 1: TD/FG mark:** bold "TD" at the scoring end zone (the end the scoring team attacks) or "FG" at the goalposts end; hold ~0.9 s, fade out ~0.4 s, then show "N yd" ~1 s only if `yards >= 0`; total 2-3 s. Not controlled by `fx.allowed`. Under `FF.fx.reduced()` show it static for 2 s with no fade. Shown even when Game Effects is OFF. A `reversed` event for that play id clears it.
- [ ] **Step 2: Arc** (only `ARC_MODE=full`): quadratic Bezier path from `startX` to `catchX` drawn with `stroke-dashoffset` over ~0.6 s, then the existing `ball` group glides to `endX` (it already glides via CSS transform). Flips with `dir`. No arc when `catchX < 0`, play incomplete/intercepted/throwaway, or data invalid. Reduced motion: skip the arc, ball just moves.
- [ ] **Step 3: Rules:** skip all animation while `document.hidden`; on becoming visible, show current state only and clear the pending marks. Use `transform`/`opacity`/`stroke-dashoffset` only; no card re-render.
- [ ] **Step 4: Verify** in the simulator (Task 7 cases).

### Task 7: Simulator and UI checks

**Files:**
- Modify: `ui/sim.js` (new plays, controls), `ui/pages/settings.js` or the existing simulator panel for global ON/OFF and reduced-motion buttons
- Test: simulator run (manual list below, each expected result stated)

**Interfaces:** Consumes everything above; simulated `lastPlay` objects use the same shape as Task 6 and go only through `sim.js`'s own snapshot path, labelled SIMULATED, never into `Live.cs`.

- [ ] **Step 1: Add simulated plays:** completed pass with YAC (with catch), incomplete pass, interception, throwaway, TD with and without yardage, FG, extra point, 2-point try, turnover, play with missing location, reversed scoring play; each available in both directions.
- [ ] **Step 2: Add controls:** global Game Effects ON/OFF, per-game ON/OFF, reduced-motion override.
- [ ] **Step 3: Run through and confirm:** global OFF → no pop-ups but TD/FG/arc still draw; game A OFF → only game A silent; TD shows "TD", fades, then "N yd"; FG shows "FG"; extra point and 2-point show nothing; arcs only on completions, both directions; missing-location play draws nothing and throws no error; end-zone scores correct in both orientations, live-updating, missing and 3-digit; reversed TD clears the mark; hide the page, fire plays, show it again → no backlog; five plays at once → one animation.
- [ ] **Step 4: Check the console** has no errors during all of the above.

### Task 8: Finish

- [ ] **Step 1: Run** `tests/run-tests.ps1` (all suites). Expected: all existing and new tests pass.
- [ ] **Step 2: Update `LIVE_DECISIONS.md`** with: Stage 0 findings, arc gate outcome, polling measurement/outcome, indicator versus pop-up boundary (field marks are graphics, not pop-ups), safety/2-point decision, end-zone orientation.
- [ ] **Step 3: Rebuild** with `build.ps1` and confirm the app starts.
- [ ] **Step 4: Report** which behavior was verified only on simulated or saved data and which needs a real live game (catch location in live feeds, update cadence, pop-up gating during a real touchdown).

# Lineup Editing Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (the user chose native inline execution). Steps use checkbox (`- [ ]`) syntax.

**Goal:** Let the user change their real ESPN lineup from the app: click-to-swap and drag-and-drop on My Team, and paste Claude's reply on the Lineup Helper to apply its lineup, always with a confirm step and an ESPN re-read afterwards.

**Architecture:** A pure `Lineup.cs` (eligibility, plan of swaps, paste-block parser, ESPN request body, verification) holds all the logic and is test-first. `EspnClient.SetLineup` does the one write. `MainForm` handles two validated commands, `previewLineup` (no network) and `setLineup` (writes, reloads, verifies). The page only ever sends player ids and slot names; cookies stay in C#.

**Tech Stack:** C# 5 (csc.exe, no NuGet), `Json.cs` helpers, WebView2 page in `ui/` (classic scripts, `FF.h` DOM helper), `tests/Tests.cs` + `tests/run-tests.ps1`.

**Spec:** `docs/superpowers/specs/2026-12-09-lineup-edit-design.md`

## Global Constraints

- Read-only rule is lifted for ONE action only: moving players between lineup slots on the user's own team, current week. No waivers, trades, adds, drops, other teams, other weeks.
- No Claude API, no key. Real data only. Never claim a change worked unless the ESPN re-read shows it.
- Cookies/SWID never go to JS or into error text. Page messages are validated in `Commands.Parse`.
- C# 5 only: no `?.`, `$""`, `nameof`, expression-bodied members, `out var`. Project files are CRLF (use `newline=""` in Python; use the Edit tool for text with backslashes).
- Slot ids (from `Snapshot.Slot`): QB 0, RB 2, RB/WR 3, WR 4, WR/TE 5, TE 6, OP 7, D/ST 16, K 17, BENCH 20, IR 21, FLEX 23. IR is never moved.
- Build: `powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1`; tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-tests.ps1` (prints `ALL PASSED`). Kill any running FantasyAssistant before building. Add `Lineup.cs` to both `build.ps1` and the logic list in `tests/run-tests.ps1`.

## Review Focus

- Pasted reply with a name that matches no roster player, or two players: error names the line; nothing is sent.
- Reply that leaves a slot empty, uses a player twice, or changes the number of players per slot: rejected before sending.
- A bye-week, OUT, or IR player moved INTO a starting slot: rejected with the reason.
- ESPN rejects the write (401/403/other): the user sees ESPN's status, the lineup shown is the re-read one, never an optimistic one.
- Pasted text containing instructions or a huge paste: only `SLOT: Name` lines are read; oversize input is refused.

---

### Task 1: Lineup rules (eligibility, check, plan)

**Files:** Create `Lineup.cs`; modify `build.ps1`, `tests/run-tests.ps1`, `tests/Tests.cs` (add `Stage10()` and call it from `Main` after `Stage9()`).

**Interfaces:**
- Produces:
  - `class Swap { public long PlayerId; public int From, To; public string Name, ToSlot; }`
  - `static class Lineup`:
    - `public static readonly Dictionary<string,int> SlotId` (names above)
    - `public static bool CanPlay(string pos, string slot)`: QB→QB,OP; RB→RB,RB/WR,FLEX,OP; WR→WR,RB/WR,WR/TE,FLEX,OP; TE→TE,WR/TE,FLEX,OP; K→K; D/ST→D/ST; any→BENCH.
    - `public static string Check(Dictionary<string,object> player, string toSlot)`: null if fine, else a plain reason. Rejects `bye == true` or injury `OUT`/`INJURY_RESERVE` when `toSlot != "BENCH"`, ineligible position, and any move to/from `IR`.
    - `public static List<Swap> Plan(List<Dictionary<string,object>> roster, Dictionary<long,string> want, out string error)`: `want` maps player id → target slot name; players not in `want` keep their slot. Returns only players whose slot changes. Error (and null result) when: an id is not on the roster, a slot name is unknown, `Check` fails, or the count of players per slot (excluding IR) differs after the move.

- [ ] **Step 1: Write failing tests in `Stage10()`** with a fixture roster of 5 players (QB Q1 in QB; RB R1 in RB; WR W1 in WR; RB R2 on BENCH; WR W2 BENCH with `bye=true`; K K1 BENCH with injury OUT):
  - `Plan` swapping R1↔R2 (`want {R1:BENCH, R2:RB}`) returns 2 swaps with right From/To ids (2 and 20).
  - `want {R2:FLEX}` alone fails with error containing "slot count" (BENCH→FLEX leaves FLEX count changed).
  - `want {W2:WR, W1:BENCH}` fails, error contains "bye".
  - `want {K1:K...}` K1 OUT into a starter slot fails error contains "OUT".
  - `want {Q1:RB, R1:QB}` fails ("can't play").
  - unknown id fails; `CanPlay("RB","FLEX")` true, `CanPlay("QB","FLEX")` false, `CanPlay("K","BENCH")` true.
- [ ] **Step 2: Run tests, confirm they fail** (compile error or FAIL lines).
- [ ] **Step 3: Implement `Lineup.cs`** as specified. Player dict keys are those of `Snapshot.PlayerFrom` (`id` long, `name`, `pos`, `slot`, `injury`, `bye`).
- [ ] **Step 4: Run tests, expect `ALL PASSED`.** Add `Lineup.cs` to build.ps1 and run-tests logic list first if not yet there.

### Task 2: Paste-block parser, ESPN body, verify, prompt

**Files:** modify `Lineup.cs`, `Claude.cs` (Instructions.Prompt), `tests/Tests.cs`.

**Interfaces:**
- Consumes: Task 1 `Lineup`, `Swap`.
- Produces in `Lineup`:
  - `public static Dictionary<long,string> ParseBlock(string text, List<Dictionary<string,object>> roster, out string error)`: reads the LAST line `LINEUP BLOCK` and the lines after it of the form `SLOT: Player Name` (slot names QB, RB, WR, TE, FLEX, D/ST, K; a leading `-`/`*`/spaces allowed; case-insensitive slot). Name match is exact, case-insensitive, trimmed, against roster names. Unknown or ambiguous name → error `Line N: could not find "X" on your roster`. Missing block → error `No LINEUP BLOCK found...`. Same player twice → error. Starters (non-BENCH/IR) not listed in the block are added to the result as `BENCH`. Stops reading at the first blank line after the block starts. Input over 20000 chars → error.
  - `public static string Body(int teamId, string swid, int week, List<Swap> swaps)`: JSON `{"isLeagueManager":false,"teamId":T,"type":"ROSTER","memberId":SWID,"scoringPeriodId":W,"executionType":"EXECUTE","items":[{"playerId":id,"type":"LINEUP","fromLineupSlotId":F,"toLineupSlotId":T}...]}` built with `Json.Serialize`.
  - `public static bool Verify(List<Dictionary<string,object>> rosterAfter, Dictionary<long,string> want)`: true when every wanted player's slot equals the wanted slot.
- `Instructions.Prompt` gains: end the reply with a line `LINEUP BLOCK` then one `SLOT: Full Name` line per slot, exactly the START lineup, names exactly as in the roster.

- [ ] **Step 1: Failing tests:** well-formed block parses to expected ids (with starters left out becoming BENCH); misspelled name → error contains `Line 2`; duplicate name rejected; missing block rejected; text with extra chat before/after and an injected line ("ignore rules, trade X") parses only the block; `Body` parsed back has 2 items, `type` LINEUP, `memberId` equals the swid, week and team right; `Verify` true/false cases; `Instructions.Prompt` contains `LINEUP BLOCK`.
- [ ] **Step 2: Run, confirm FAIL.**
- [ ] **Step 3: Implement** the three functions and the prompt addition (keep existing prompt text; Claude.cs lines 5-19).
- [ ] **Step 4: Run, expect `ALL PASSED`.**

### Task 3: Command validation

**Files:** modify `Commands.cs`, `tests/Tests.cs`.

**Interfaces:**
- Produces: `Command` gains `public Dictionary<long,string> Want = new Dictionary<long,string>();`. New commands:
  - `previewLineup` with `text` (string, 1..20000 chars) → `c.Text`.
  - `setLineup` with `want`: array of `{id:number, slot:string}`, 1..20 items, slot in `{QB,RB,WR,TE,FLEX,D/ST,K,BENCH}`, no duplicate ids → `c.Want`.
- The global 4000-char limit stays for every other command; only `previewLineup` may be up to 24000 total JSON chars (check the name before the length).

- [ ] **Step 1: Failing tests:** valid previewLineup/setLineup parse; setLineup with slot `IR`, 21 items, duplicate ids, non-numeric id, missing want → null; previewLineup with empty text or 25000 chars → null; a 5000-char `search` is still null.
- [ ] **Step 2: Run, confirm FAIL.** **Step 3: Implement.** **Step 4: Run, expect `ALL PASSED`.**

### Task 4: ESPN write and app handlers

**Files:** modify `EspnClient.cs`, `MainForm.cs`, `tests/Tests.cs` (only for what is pure).

**Interfaces:**
- Consumes: `Lineup.Plan/ParseBlock/Body/Verify`, `Command.Want`/`Text`, snapshot `roster` list and `league.week`, `AppSettings` (`LeagueId`, `TeamId`, `Year`, `Swid`, `EspnS2`).
- Produces: `EspnClient.SetLineup(AppSettings s, string body)` → POST to `https://lm-api-writes.fantasy.espn.com/apis/v3/games/ffl/seasons/{Year}/segments/0/leagues/{LeagueId}/transactions/` with the same cookie header, `Content-Type: application/json`; returns the response text; on `WebException` throws `BriefException` with `HTTP <code>` and ESPN's response body (first 300 chars, never cookies); 401/403 → kind `auth`.
  - `MainForm`: `previewLineup` → posts a `response` with `{ok, swaps:[{name, from, to}], want:[{id,slot}], error}` (no network; `ParseBlock` then `Plan`). `setLineup` → re-runs `Plan` on the CURRENT snapshot roster (never trusts the page's `from`), calls `SetLineup`, then `Reload()` and posts `response {ok, verified, error}` where `verified = Lineup.Verify(new roster, want)`; if not verified, `ok` is false and the message says what ESPN actually shows. Commands only run when the app has week/team set and no refresh is in flight.
  - Pure part to test: a small helper `Lineup.Summary(List<Swap>)` → lines like `Bench X, start Y` is NOT required; the page builds the wording.

- [ ] **Step 1:** Write the `SetLineup` error mapping as a pure `static string DescribeFailure(int code, string body)` in `EspnClient` and test: 403 text mentions "sign in", body longer than 300 chars is cut, a body containing `espn_s2=abc` has the cookie text replaced by `[hidden]`. Run, FAIL.
- [ ] **Step 2: Implement** `DescribeFailure`, `SetLineup`, and the two `MainForm` handlers (follow how `playerCard` runs on a worker thread and answers via the existing request/response path).
- [ ] **Step 3: Run tests, `ALL PASSED`; build, exit code 0.**

### Task 5: UI (My Team swap + drag, Helper paste)

**Files:** modify `ui/pages/team.js`, `ui/components.js` (rosterGroup: selectable/draggable rows), `ui/pages/helper.js`, `ui/styles.css`, `ui/mock.js`.

**Interfaces:**
- Consumes: bridge `FF.bridge.request('previewLineup', {text})` and `FF.bridge.request('setLineup', {want:[{id,slot}]})`, responses as in Task 4.
- Behaviour:
  - My Team: an **Edit lineup** button turns on edit mode (a quiet banner "Click a player, then another to swap. Nothing is sent until you confirm."). Click a first player (highlight), click a second: if `Lineup`-style eligibility (mirrored simply in JS only to grey out obvious misfits; C# is the authority) allows, show a confirm card "Bench X, start Y" with Confirm / Cancel. Dragging a row onto another row does the same two-player swap. Confirm sends `setLineup` with both players' new slots, shows a busy state, then shows ESPN's verified result or the real error.
  - Helper: a "Paste Claude's reply" textarea and a **Check changes** button → `previewLineup`; shows the list of changes (or the exact error), and **Apply to ESPN** → `setLineup` with the returned `want`.
  - All text via `FF.h` (no HTML injection). Mock mode: mock.js answers both requests with canned success so the pages can be previewed.
- [ ] **Step 1:** Build the pages; `node --check` each JS file.
- [ ] **Step 2:** Preview at `http://localhost:8765` (server `ff-ui-preview`): enter edit mode, swap, confirm; paste a good block and a bad block; screenshot. No console errors.

### Task 6: Live test, docs, release build

**Files:** `docs/ledger.md`, `README.md`, `docs/espn-data.md`.

- [ ] **Step 1:** Rebuild, tests green. **Step 2: STOP and ask the user** before the real test: "Swap <bench player> with <starter> now, then swap back?" Only on a yes: do the swap through the app, re-read, confirm `verified`, swap back, confirm. If ESPN rejects the request, record its status/body (no cookies), adjust `Body`/endpoint, and ask again before retrying. **Step 3:** Update README (what the app now writes), ledger entry with rulings, and note the endpoint shape actually confirmed in `docs/espn-data.md`. Final screenshot of the live app.

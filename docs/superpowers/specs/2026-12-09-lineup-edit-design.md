# Lineup editing - short design (approved 2026-12-09)

## Intent
The user wants to change their real ESPN lineup from the app: click or drag swaps on My Team, and paste Claude's reply on the Lineup Helper to apply its lineup. This deliberately reverses the original read-only rule for ONE action: moving players between lineup slots on the user's own team, current week.

## Goals
- Click-to-swap and drag-and-drop on My Team (same swap action).
- Paste Claude's reply, app reads a fixed lineup block, shows the differences, applies on confirm.
- Every change confirmed by the user first, then re-read from ESPN to verify.

## Non-goals / anti-goals
- No waivers, trades, drops, adds, other teams, past/future weeks, or any other ESPN write.
- No Claude API or key. No guessing at names. Never claim success ESPN did not confirm.

## Constraints
- Only commands validated in `Commands.Parse` (new `setLineup` with numeric player ids and slot ids); no cookies to JS.
- C# 5, no NuGet. Real data only. Tests first (TDD) for everything pure: legality rules, diff, block parser, request body.
- ESPN write request is unofficial; its exact shape is verified with ONE real swap and swap-back, with the user's OK at that moment.

## Approaches
- A (chosen): direct request from C# with the saved sign-in; re-read roster to verify. Fallback: existing "Open ESPN lineup" button.
- B (rejected): drive ESPN's page in a hidden WebView2 - fragile, slow.
- "Best lineup by projection" button: dropped in favour of pasting Claude's reply.

## Design
- `Lineup.cs` (pure): slot eligibility (QB, RB, WR, TE, FLEX=RB/WR/TE, D/ST, K, BENCH; league slot counts from settings), `Diff(current, wanted)` -> ordered swaps, rejects bye/OUT/IR-ineligible, `ParseBlock(text, roster)` reads the fixed block `SLOT: Player Name` (exact roster-name match, ambiguous/unknown -> error naming the line), `Body(...)` builds the ESPN request JSON.
- `EspnClient.SetLineup(...)`: POST via the write endpoint; returns ESPN's status; errors never include cookies.
- MainForm: `previewLineup` (pure, no network) and `setLineup` (writes, then re-reads league, posts state).
- UI: My Team swap mode + drag; Lineup Helper paste box + preview + Confirm; error banner shows ESPN's real reply.
- `Packet.cs` prompt: ask Claude to end with the lineup block.

## Left to the builder
Exact ESPN request shape and slot ids (check with the real swap test), visual details of selection/drag states.

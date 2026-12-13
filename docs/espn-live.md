# ESPN live data - what was actually verified (Stage 1, 2026-12-09)

Source: real responses fetched 2026-12-09 (Wednesday of week 14). Finished game used: week 13, KC @ LAR (event 401873096). Trimmed copies are in `tests/fixtures/live-*.json`.
**VERIFIED** = seen in real JSON. **UNVERIFIED** = expected from ESPN's format but not observable until a game is live; Stage 4 must confirm and the app must tolerate absence.

## Scoreboard `.../football/nfl/scoreboard` (VERIFIED, default = current week; `?week=13&seasontype=2&dates=2026` for a past week)
- `week.number`, `season.year`, `week.teamsOnBye[]`, `events[]` (15 for week 14).
- Event: `id`, `shortName` ("KC @ LAR"), `date` (UTC), `status.type.state` = `pre` | `in` | `post` (`.name` STATUS_FINAL, `.detail`, `.completed`), `status.period`, `status.displayClock`, `status.clock` (seconds).
- `competitions[0].competitors[]`: `homeAway`, `score` (string), `winner`, `linescores[] {period, value}` (quarter-by-quarter scoring), `team {id, abbreviation, displayName, color, alternateColor, logo, logoDark}`. Team `id` equals the fantasy `proTeamId` (KC 12, LAR 14, CLE 5, HOU 34).
- UNVERIFIED (live only): `competitions[0].situation` {down, distance, yardLine, possession (team id), downDistanceText, possessionText, isRedZone, lastPlay}; halftime / delay status names.

## Summary `.../football/nfl/summary?event=<id>` (VERIFIED for a finished game)
Keys: `drives.previous[]` (for a live game ESPN also sends `drives.current` - UNVERIFIED), `scoringPlays[]`, `boxscore.players[]`, `header`, `winprobability[]`, others unused.
- Drive: `id`, `team`, `description`, `result`, `isScore`, `plays[]`, `start`/`end` (with `yardLine`, `text` "KC 8").
- **Play**: `id` (string, unique, ordered by `sequenceNumber`), `type {id, text}` (seen: Rush, Rushing Touchdown, Pass Reception, Passing Touchdown, Pass Incompletion, Pass Interception Return, Sack, Punt, Kickoff, Field Goal Good, Field Goal Missed, Penalty, timeouts/periods), `text` (abbreviated names: "B.Corum up the middle ... for 4 yards"), `period.number`, `clock.displayValue`, `homeScore`/`awayScore` (after the play), `scoringPlay`, `scoringType {name, abbreviation}`, `isTurnover`, `isPenalty`, `statYardage` (penalties are negative), `teamParticipants[] {id, type: offense|defense}`, `start`/`end`.
- `start`/`end` situation: `down` (-1 after a score), `distance`, `yardsToEndzone` (from the offence's point of view), `downDistanceText` ("2nd & 1 at LAR 29"), `possessionText` ("LAR 29" = the side of the field and the number), `team.id` (the team with the ball).
  - **`yardLine` is NOT reliable** (equals the field number on one side, `100 - n` on the other; seen 51 for "KC 49"). Field position must be built from `possessionText` (side + number) and `yardsToEndzone` only.
  - `end` of a scoring play is `{down:-1, yardLine:0, yardsToEndzone:0}` with no text.
- `scoringPlays[]`: `id` (same as the play id), `type` (Passing Touchdown, Field Goal Good, ...), `text` with FULL names ("Max Klare 16 Yd pass from Matthew Stafford (Brandon McManus Kick)"), `team`, `period`, `clock`, `awayScore`, `homeScore`, `scoringType`.
- **No athlete participants on plays** (`teamParticipants` only). Players are named only in text. Consequence recorded in LIVE_DECISIONS.md.
- `boxscore.players[].statistics[]`: groups (passing, rushing, receiving, ...) with `labels` and `athletes[] {athlete {id, displayName, jersey}, stats[]}`.

## ID spaces (VERIFIED)
- Fantasy player id == ESPN athlete id in the boxscore: 8 of 8 of the user's real starters matched by id (Walker 4567048, Brown 4362238, Jacobs 4047365, Smith 4241478, McBride 4361307, Stroud 4432577, Collins 4258173, Aubrey 3953687).
- Defence/Special teams: fantasy id is `-(16000 + proTeamId)` (Texans -16034 = team 34, Browns -16005 = team 5), so a D/ST starter maps to a team, not an athlete.
- Fantasy `proTeamId` == scoreboard `team.id`.

## Fantasy data (existing integration, VERIFIED earlier)
Snapshot roster rows: `id`, `name`, `pos`, `team`, `proTeamId`, `slot`, `projected`, `actual` (this week's running total from ESPN's stats), `injury`, `bye`, `headshot`. Refresh = whole league response (~4 MB), so live points are polled about once a minute, never per play.

## Not verifiable until a game is live (must be confirmed in Stage 4 / live check)
Scoreboard `situation`, `drives.current`, halftime / delay states, how a reversed or nullified play appears (play disappears vs flagged), update latency of fantasy points.

# Games tab (live game watching) - design for review

Status: DRAFT for the user's review. Nothing is built. Written 2026-12-09.

## Intent
While NFL games are on, the user wants to watch their own starters without leaving the app: where the ball is on the field, what the last play was, who scored, and a loud, unmistakable effect when a touchdown or a huge play happens. A **!** next to the Games tab says a relevant game is live.

## Goals
- New **Games** tab: one card per NFL game that has at least one of the user's STARTERS (bench, opponent's players: not for now).
- Each card: teams, score, quarter and clock, who has the ball, down and distance, a field graphic with the ball (and first-down line), the last play in ESPN's words, the scoring plays so far, and the user's starters in that game with their live fantasy points.
- Updates every **5 seconds** while a relevant game is in progress.
- **!** on the sidebar tab only while at least one relevant game is in progress (not for upcoming or finished games).
- **BIG effects**: see "Effects".

## Non-goals / anti-goals
- No per-player position on the field (ESPN does not publish it; the ball position is shown, and plays name the player when ESPN does).
- No bench or opponent players yet (the starters-only list is easy to widen later).
- No betting odds, no sound in v1, no invented plays or scores. Anything ESPN does not send shows as a dash.
- Must not hammer ESPN: polling only while a relevant game is live; back off if ESPN slows down.

## Constraints
- C# 5, no NuGet; the page never fetches anything itself (C# polls and posts messages), same as the rest of the app.
- Real data only. Mock/simulated games exist ONLY in the standalone browser preview so the effects can be seen without a live game.
- Tests first for everything pure. Live behaviour can only be fully proven while a game is actually playing (today is Wednesday; next chance Thursday night, then Sunday).

## Data (to verify before building; I believe, not yet checked)
- **Public ESPN scoreboard** (`site.api.espn.com/apis/site/v2/sports/football/nfl/scoreboard`): all games with state (pre/in/post), score, period, clock, teams, and for live games a "situation" (down, distance, yard line, possession, last play text).
- **Public ESPN game summary** (`.../summary?event=<id>`): play list and scoring plays, with participants and yardage.
- **Fantasy points**: the user's own league data (already loaded) holds each starter's actual points; refreshed during live games roughly every 60 s (the league response is ~4 MB, too heavy for 5 s).
- First build step is a read-only check of these shapes against a finished game; if a field is missing, the card omits it rather than guessing.

## Design

### C# (all pure parts unit-tested)
- `Live.cs`:
  - `Games(scoreboardJson, myStarters)`: the cards: only games where a starter's pro team plays; maps player -> game by team abbreviation.
  - `FieldPos(situation)`: ball position as 0-100 from the left end zone, direction of play, first-down line, red zone flag.
  - `NewEvents(seenPlayIds, summaryJson, myStarters)`: returns events not seen before: touchdown (flag if one of my starters scored), turnover (interception, fumble lost), big play (gain of 20+ yards), each with player name, text, team, play id. **The first poll for a game after the app starts marks existing plays as seen without firing effects.**
  - `NextInterval(games)`: 5 s while any relevant game is "in"; 60 s otherwise; 15 s after errors/slow replies, then recovers.
- `MainForm`: a poll timer drives scoreboard + one summary request per live relevant game, posts `{type:"live", games, events, delayed}`. Errors are shown as "Live data delayed", never as stale data passed off as fresh.
- Settings: "Game effects" on/off (default on).

### Page
- `ui/pages/games.js` + a sidebar item with the **!** (appears/disappears with the live state).
- Card layout (text sketch):
  ```
  [ LIVE ]  KC 17 - 14 CIN    Q3 4:21
  CIN ball, 2nd & 6 at KC 38
  |ENDZONE|----+----+----+----+---*--->----+----+----|ENDZONE|   (ball, direction, first-down line)
  Last play: J.Burrow pass short right to C.Brown for 6 yards
  Scoring: Q1 CIN TD C.Brown 12 yd run ...
  Your starters here:  Kenneth Walker III 14.2 pts   Chase Brown 9.8 pts
  ```
- Groups: Live, Upcoming (kickoff time), Final.

### Effects (BIG; the user asked for big)
- **Touchdown by one of my starters:** full-window takeover for about 3.5 s: screen flash in the team's colour, giant "TOUCHDOWN" with the player's name and the play, confetti burst across the whole window, the card shakes and glows, a "+6 and counting" style points badge. Also shown as a toast in other tabs, so you see it wherever you are in the app.
- **Touchdown by anyone else in those games:** large banner sliding in from the top, card pulse.
- **Big play (20+ yard gain, turnover):** banner with the play text and a bright pulse on the card; turnovers get a red variant.
- Respect the system "reduce motion" setting: replace shake/confetti with a plain highlight. A Settings switch turns all effects off.
- In the standalone browser preview a "Simulate game" control plays a fake game so the effects can be reviewed (preview only, clearly labelled, never in the real app).

## Approaches
- **A (chosen): C# polls ESPN, computes events once, pushes to the page.** Same pattern as the rest of the app; one place decides "new play", so effects never double-fire; page stays dumb.
- B: the page polls ESPN directly. Rejected: breaks the "page never touches the network" rule and each tab could double-fire effects.
- C: poll only the scoreboard and skip plays. Rejected: no scoring plays or "who got a TD" detail.

## Testing and proof
- Unit tests (written first): card mapping, field position math for both directions and goal-line cases, event detection for TD / 20+ yard gain / turnover / duplicates / first-poll-silent, interval chooser, missing-field tolerance.
- Browser preview with simulated game: every effect, the **!** appearing and clearing.
- Live: read-only shape check on a finished game first; real live proof on the next game with the user's starters (Thursday night or Sunday). I will say plainly if it has not been seen live.

## My calls (please check)
1. Big play = gain of 20+ yards or a turnover.
2. Fantasy points refresh every 60 s, not 5 s.
3. 5 s polling only while a relevant game is live; 60 s idle (to notice kickoff); backs off to 15 s on trouble.
4. No sound in v1.
5. Effects for my starters are the biggest; other players' TDs get a smaller banner.
6. Cards are for games with a starter; bench and opponent can be added later.

## Left to the builder
Exact ESPN field names (verified in step one), colours and animation timing, the **!** styling.

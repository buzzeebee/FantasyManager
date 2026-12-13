# ESPN data: what the real API returns (confirmed live, 2026-12-09)

Base: `https://lm-api-reads.fantasy.espn.com/apis/v3/games/ffl/`. Auth: `Cookie: espn_s2=...; SWID=...`. Optional header `x-fantasy-filter` (JSON). All calls below returned HTTP 200 for the user's league.

## League call
`seasons/{year}/segments/0/leagues/{id}?view=mTeam&view=mRoster&view=mSettings&view=mMatchup&view=mMatchupScore&view=mStandings&view=mScoreboard&view=mStatus` (about 6.7 MB with all views; the app only needs mTeam, mRoster, mSettings, mMatchupScore).
- `status.currentMatchupPeriod` (current week), `status.latestScoringPeriod`, `status.finalScoringPeriod`, `status.teamsJoined`.
- `settings.name`, `settings.size`, `settings.rosterSettings.lineupSlotCounts`, `settings.scoringSettings`.
- `members[]`: `id`, `displayName`, `firstName`, `lastName` (owners; join to `teams[].owners`/`primaryOwner`).
- `teams[]`: `id`, `name`, `abbrev`, `logo` (an SVG URL), `owners[]`, `playoffSeed`, `points`, `record.{overall,home,away,division}` each with `wins losses ties percentage pointsFor pointsAgainst streakType streakLength gamesBack`, `roster.entries[]`.
- `schedule[]` (56 entries so far): `matchupPeriodId`, `winner` (`HOME`/`AWAY`/`UNDECIDED`), `home` and `away` each with `teamId`, `totalPoints`, `pointsByScoringPeriod`.

## Roster entry
`playerId`, `lineupSlotId` (0 QB, 2 RB, 4 WR, 6 TE, 16 D/ST, 17 K, 20 bench, 21 IR, 23 FLEX), `injuryStatus` (can be null), `status`, `acquisitionType`, `playerPoolEntry.{onTeamId, appliedStatTotal, ratings, player}`.

## Player
`id`, `fullName`, `firstName`, `lastName`, `defaultPositionId` (1 QB 2 RB 3 WR 4 TE 5 K 16 D/ST), `proTeamId`, `jersey`, `injuryStatus`, `injured`, `active`, `eligibleSlots[]`, `seasonOutlook` (ESPN's own written outlook), `outlooks`, `lastNewsDate`, `rankings`, `draftRanksByRankType`, and:
- `ownership`: `percentOwned`, `percentStarted`, `percentChange`, `averageDraftPosition`, `auctionValueAverage` (free-agent list also has `averageDraftPositionPercentChange`).
- `playerPoolEntry.ratings["0"]`: `positionalRanking`, `totalRanking`, `totalRating`.
- `stats[]`: each has `scoringPeriodId`, `seasonId`, `statSourceId` (0 actual, 1 projected), `statSplitTypeId` (0 season total, 1 single week, 2 other split), `appliedTotal`, `appliedAverage`, and a `stats` map of numeric stat ids to values. In the league call only the current and previous week are included per player.

## Weekly history for a player (player card)
`seasons/{year}/segments/0/leagues/{id}?view=kona_playercard` with filter `{"players":{"filterIds":{"value":[ID]},"filterStatsForTopScoringPeriodIds":{"value":18,"additionalValue":["00YYYY","10YYYY","00PREV","10PREV"]}}}`. Returns `players[0].player.stats` with one actual (source 0, split 1) entry per week played, for this and last season. A missing week means a bye or no game. The `stats` map ids need espn-api's `PLAYER_STATS_MAP` to get names (passing yards, receptions, and so on).

## Free agents and search
`...?view=kona_player_info&scoringPeriodId=W` with filter `{"players":{"filterStatus":{"value":["FREEAGENT","WAIVERS"]},"limit":25,"sortPercOwned":{"sortPriority":1,"sortAsc":false}}}`. Search: `"filterName":{"value":"Allen"}` instead of `filterStatus`. Each item: `onTeamId` (0 means available), `status` (`FREEAGENT`, `WAIVERS`, `ONTEAM`), `waiverProcessDate`, `player`. The response also contains `positionAgainstOpponent` (real matchup ratings by position).

## NFL schedule
`seasons/{year}?view=proTeamSchedules_wl` gives `settings.proTeams[]` (33 entries including id 0) with `abbrev`, `location`, `name`, `byeWeek`, `proGamesByScoringPeriod[week][]` (`homeProTeamId`, `awayProTeamId`, `date` in milliseconds, `id`). This supplies opponents, home/away, kickoff times and bye weeks.

## Not available from ESPN (so the app omits it)
Expert sentiment, EPA and percentile rankings, an injury history diagram, and an ADP trend line (only the current ADP and its change). Player headshots and team logos are images loaded by address: team logos come from the `logo` field, NFL logos and headshots from ESPN's CDN (verify in Stage 3).

## Lineup change (write) - confirmed live 2026-12-09
POST https://lm-api-writes.fantasy.espn.com/apis/v3/games/ffl/seasons/{year}/segments/0/leagues/{leagueId}/transactions/ with the same espn_s2/SWID cookies.
Body: {isLeagueManager:false, teamId, type:"ROSTER", memberId:SWID, scoringPeriodId:week, executionType:"EXECUTE", items:[{playerId, type:"LINEUP", fromLineupSlotId, toLineupSlotId}]}. One item per moving player; a swap is two items in one request.
ESPN answers 200 with the transaction echoed back (isPending:false). Reading the roster right after can lag; the app looks up to 4 times, 1.5 s apart.

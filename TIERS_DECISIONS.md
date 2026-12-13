# Tiers tab: decisions log

## Stage 1: investigation findings (2026-12-10)

**FantasyPros terms and robots (reported to the user, who chose to go ahead with scraping)**
- `robots.txt` (User-agent `*`) disallows only `/ajax/`, `/api/`, `/json/`, `/xml/`, `/nfl/ranker/`. The ranking pages `/nfl/rankings/...` are allowed. `Crawl-delay: 5`. It also says `Content-Signal: ai-train=no, search=yes, ai-input=yes`.
- Terms (`/about/legal/`): "Except for a single copy made for personal use only, you may not copy, reproduce, modify, republish, upload, post, transmit, or distribute any documents or information from this site ... without prior written permission". Scraping is not named. Scheduled fetching and storing is a grey area.
- Official option: FantasyPros sells a REST API (`api.fantasypros.com`, API key) whose consensus rankings include `tier`. Pricing not visible.
- **Decision (user):** scrape the public pages anyway. Mitigations built in: only the pages for the selected mode, at most 6 requests, 5 s between requests (their crawl delay), cached, auto refresh no more than every 6 h, manual refresh no more than every 15 min, back-off after failures, no call to the disallowed paths.

**Page structure (real pages, saved in `tests/fixtures`)**
- URL pattern: weekly `https://www.fantasypros.com/nfl/rankings/{slug}.php`, rest of season `.../ros-{slug}.php`. Slugs: `qb`, `k`, `dst` (no scoring variant); `rb`, `wr`, `te` with an optional scoring prefix `half-point-ppr-` or `ppr-` (none = standard).
- The table is drawn by JavaScript. The data is in the page as `var ecrData = {...};`. Top level: `type` (Weekly/ROS), `position_id`, `scoring`, `week`, `year`, `count`, `total_experts`, `last_updated`, `last_updated_ts`, `players[]`.
- Per player: `player_id`, `player_name`, `player_team_id`, `player_position_id`, `rank_ecr` (int, the rank), `rank_ave`, `rank_min`, `rank_max`, `rank_std`, `pos_rank`, `player_bye_week`, `player_owned_avg` (FantasyPros' own ownership), and on weekly pages `player_opponent_id`. ROS pages have no opponent.
- **There are no tier numbers** in `ecrData`; FantasyPros draws the tier rows with its own script. So tier letters come from rank cutoffs (below), as the spec requires me to record.
- Injury: not in the page data. It comes from ESPN only.
- D/ST: `player_position_id` is `DST`, name is the team name ("Minnesota Vikings"), team is the abbreviation.

**ESPN data already in the app (`Snapshot.cs`)**
- `snapshot.rosters[teamId]` = every team's players with `id, name, pos, team, slot, injury, owned, opp{abbr,home,date}, bye`. `slot` is the real lineup slot (`QB, RB, WR, TE, FLEX, RB/WR, WR/TE, OP, D/ST, K, BENCH, IR`). So "starter" = slot not `BENCH`/`IR`, and a FLEX/OP occupant counts at their own position automatically.
- Free agents are not in the snapshot. They come from ESPN `kona_player_info` with `filterStatus FREEAGENT/WAIVERS` per position (existing `EspnClient.GetPlayersRaw`), limit raised.
- Scoring: `settings.scoringSettings.scoringItems`, statId 53 = points per reception. Added to the snapshot as `league.rec`.

## Decisions
- **Tier cutoffs** (first rank of tiers A..G; S starts at 1): RB, WR `5,13,25,37,49,61,73`; QB `3,7,13,19,25,31,37`; TE `3,6,11,15,21,27,33`; K, DST `3,6,11,15,21,25,29`. One table, easy to tune. Mapping is S,A,B,C,D,E,F,G = tier 1..8.
- **Buffer meaning:** a player is "N positions past the boundary" when their rank is N beyond the last rank of their displayed tier (going down) or N above its first rank (going up). Rank 1 and 2 past: tier held. Rank 3 past: tier changes. So with A = ranks 5-12: ranks 13 and 14 stay in A, rank 15 moves to B.
- **Rank delta** is rank change since the previous refresh of that mode (identical refresh: 0, hidden). The tier chip shows the change at the last refresh that moved it and is cleared at the next refresh or when the user has viewed the tab.
- **Free agent** = matched to an ESPN player who is on no team (FREEAGENT or WAIVERS). A FantasyPros player matched to nobody is "not matched to ESPN" and never counted as free agent or rostered.
- **Unranked starters** at the compared position are left out of "worst starter" and the panel says how many were left out; they are never treated as the worst by guess.
- **Scoring prefix:** receptions 1 point = `ppr-`, 0.5 = `half-point-ppr-`, 0 = none; unknown = half.
- **Positions shown:** the positions that appear on any team in the league.
- Filters, sorting and the pickup comparison run in C# on cached data (local message round trip, no network); the page only asks.

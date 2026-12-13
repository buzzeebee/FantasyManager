# Fantasy Football Manager (desktop app, WebView2 UI): design

Supersedes the earlier "data block for Claude" window. The ESPN reading, weather, news, packet and Claude-instructions code from `2026-12-09-fantasy-assistant-csharp-design.md` is kept and reused.

## Intent and why
The user wants their ESPN fantasy league in a desktop app that does what the ESPN website does but looks better. They supplied a mockup (made by ChatGPT) and asked to use it, remove Premium, and clean it up because it looks too AI-generated.

## Goals
- A Windows app (`FantasyAssistant.exe`, name may change) that shows the user's real league in a polished dark UI close to the mockup.
- Screens: **Home, My Team, Standings, Schedule, Players, Lineup Helper, Settings**.
- Home: header with team name, rank, record, points for; next matchup card with both teams; standings preview; roster preview; latest NFL news.
- My Team: full roster with photo, position, team, opponent, injury status, projected and actual points.
- Standings: all teams, record, points for/against.
- Schedule: every week with opponent and result.
- Players: top free agents and a search box that finds any player.
- Lineup Helper: the existing "Get my data" and "Copy for Claude" feature (weather, news, projections, instructions block for a Claude chat).
- Settings: sign in to ESPN, paste league URL, season year. Opens on Settings when not set up.
- Bell: shows injury or status changes on the user's own players. No other notifications.

## Non-goals
- Trade page, Premium or upgrade anything, lineup changes, waiver claims, trade proposals (ESPN's API is read-only for us).
- Custom window chrome, a profile avatar, a banner photo, live scores.
- Any Claude API call or key.

## Anti-goals
- Looking like the ChatGPT mockup's "AI" style: glow, gradients, purple everywhere, an icon in a circle on every row, glossy banner, fake or invented stats.
- Any number on screen that did not come from ESPN. If something is unavailable, show a blank state or leave it out.
- Cookies leaking into logs, errors or the page.

## Look (the cleanup, the builder's calls)
- Neutral near-black background, flat cards with 1px borders, small corner radius (6-8px), no gradients or shadows or glow.
- One muted accent (a desaturated version of the mockup's purple) used only for the active nav item, primary buttons and links.
- Quiet line icons, no icon badges. Tables are dense with right-aligned numbers and tabular figures. Plain header, not a banner image. System font (Segoe UI).

## Constraints
- C# 5 via `csc.exe`; no NuGet; WebView2 DLLs already in the folder. The UI is HTML/CSS/JS files in `ui/` next to the exe, loaded through a virtual host name (`app.local`) so the UI can be edited without recompiling.
- C# reads ESPN and sends JSON to the page; the page sends commands back (refresh, open sign-in, save settings, copy). Remote images (player photos, team logos, news pictures) load from ESPN's and the feeds' public addresses and fall back to initials or a plain tile.
- ESPN's API is unofficial and can change; cookies expire (the app asks to sign in again).
- Offline or ESPN down: show the last error plainly, never a blank page.

## Approaches considered
- **A. WinForms drawn by hand** (like MultiRbx): consistent with it, but this card/image look is slow and costly to build and tune.
- **B. WebView2 HTML UI inside the C# app (chosen):** matches the mockup closely, easy to refine, and MultiRbx and our sign-in already use WebView2.

## Data needed from ESPN (beyond what is already read)
Team names and logos, record, points for/against, rank, full schedule with scores, player ids (for photos), actual points this week, player search. Field names come from the espn-api source and are confirmed on the first live run, as before.

## Dev loop
The page also runs outside the app with `ui/mock-data.json`, so its look can be checked in a normal browser while building.

## Left to the builder
- File layout, route handling, how data is cached between launches (none required), exact colors and spacing, empty and error states.

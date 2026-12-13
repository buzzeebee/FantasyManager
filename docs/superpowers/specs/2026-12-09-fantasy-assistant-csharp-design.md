# Fantasy Assistant (C# desktop app): design

Supersedes the Python design in `fantasy-football/docs/superpowers/specs/2026-12-09-fantasy-lineup-design.md`.
Goals, non-goals and anti-goals from that doc still apply, except where changed below.

## Intent and why
The user plays in an ESPN PPR league and spends too long on weekly research. They want a Windows desktop app, like MultiRbx, that they open and click once to get a short written briefing. The briefing says who to start and why, and which waiver pickups are worth it, using ESPN data, news, weather and what other managers are doing.

## What changed from the first design
- It is a double-click `FantasyAssistant.exe`, not a terminal script. The user chose C# to match MultiRbx.
- Everything is rewritten in C#. ESPN data comes from calling ESPN's undocumented web API directly (the Python `espn-api` package is only used as a reference for its URLs and JSON shape).
- The user signs in to ESPN in an embedded browser window and the app reads the `espn_s2` and `SWID` cookies itself. No copying cookies.
- The Claude key is entered in Settings and stored encrypted with Windows DPAPI for this user account.

## Window
Dark theme like MultiRbx. Three tabs:
- **Brief**: a "Get my brief" button, a progress line, and the briefing text below.
- **History**: past briefs by date. Click one to reopen it.
- **Settings**: "Sign in to ESPN" button, a box to paste the league URL (the app reads league ID and team ID from it), season year, Claude API key.

## Behaviour (unchanged in substance)
- Read-only against ESPN. It recommends only.
- Sources: ESPN roster, projections, injury status, ownership/started percentages, opponent roster, league lineup slots, top 25 free agents; Open-Meteo weather for each game (domes skipped); RSS news (Rotowire, ESPN, CBS); one Claude call (`claude-sonnet-5-5`) writes the brief.
- Each source is isolated. If weather or news fails, the brief still runs and says what it could not check. If ESPN or Claude fails, the app shows a plain message and no brief.
- Briefs are saved as text files under `%APPDATA%\FantasyAssistant\briefs\`.
- Cookies and key never appear in the brief, packet, logs or error messages.

## Constraints
- Built with `csc.exe` from .NET Framework 4 (C# 5: no `?.`, `$""`, `nameof`, expression-bodied members, `out var`). No NuGet. WebView2 DLLs are copied from the MultiRbx folder.
- ESPN's API is unofficial and can change. Cookies expire; the app prompts to sign in again.
- The Claude API costs money per run (cents).

## Approaches considered
- **tkinter window around the Python code**: fast, reuses tests, plainer look. Rejected by the user.
- **C# WinForms rewrite (chosen)**: matches MultiRbx, one exe, more work, and ESPN's JSON shape must be confirmed live.
- **WebView2 page over a Python backend**: nicer look but two runtimes to ship. Not chosen.

## Left to the builder (my calls)
- Logic lives in UI-free files so a console test harness (as in MultiRbx's `tests/`) can test it; UI files are thin.
- ESPN JSON parsing is written from the espn-api source and tested on hand-made fixtures. The first live run with the user's league confirms it; fixing any mismatch is part of the work.
- Retractable and canopy roofs are treated as domes.
- A player with no weekly projection is treated as on bye.

## Open items needing the user
- Sign in to ESPN once, paste the league URL and Claude key in Settings for the first live run.

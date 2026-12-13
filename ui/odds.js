// Win chance for this week's matchup, and the lineup-lock countdown. Both are pure estimates from fields already in the snapshot.
(function () {
  'use strict';
  var FF = window.FF, GAME_MS = 3.25 * 3600000, SD = 25;
  var O = FF.odds = {};

  function isStarter(p) { return p.slot !== 'BENCH' && p.slot !== 'IR'; }
  // Normal-curve probability (same approximation the Lineup Helper uses).
  function phi(x) { var t = 1 / (1 + 0.2316419 * Math.abs(x)), d = 0.3989423 * Math.exp(-x * x / 2), q = d * t * (0.3193815 + t * (-0.3565638 + t * (1.781478 + t * (-1.821256 + t * 1.330274)))); return x > 0 ? 1 - q : q; }
  // Share of a player's game still to play. shortcut: time since kickoff over a 3h15m game; swap for the live clock if it feels off.
  function left(p, now) {
    var d = p.opp && p.opp.date;
    if (!d || d > now) return 1;
    var e = now - d; return e >= GAME_MS ? 0 : 1 - e / GAME_MS;
  }
  function side(roster, now) {
    var exp = 0, rem = 0, proj = 0;
    (roster || []).filter(isStarter).forEach(function (p) {
      if (p.bye) return;
      var f = left(p, now), pr = out(p) ? 0 : p.projected || 0, act = p.actual || 0;
      exp += act + pr * f; rem += pr * f; proj += pr;
    });
    return { exp: exp, rem: rem, proj: proj };
  }

  // { pct: 0..1 chance that I win, diff: my expected final minus theirs, final: nothing left to play }, or null without projections.
  // `want` (optional, [{id, slot}] as sent to ESPN) asks "what if I made these lineup changes": the same calculation on a changed copy of my roster.
  O.matchup = function (snap, now, want) {
    now = now || Date.now();
    if (!snap || !snap.roster || !snap.opponentRoster || !snap.opponentRoster.length) return null;
    var mine = snap.roster;
    if (want && want.length) {
      var to = {}; want.forEach(function (x) { to[x.id] = x.slot; });
      mine = mine.map(function (p) { return to[p.id] == null ? p : Object.assign({}, p, { slot: to[p.id] }); });
    }
    var a = side(mine, now), b = side(snap.opponentRoster, now);
    if (a.proj + b.proj <= 0) return null;
    var diff = a.exp - b.exp, rem = a.rem + b.rem;
    if (rem < 0.05) return { pct: diff > 0 ? 1 : diff < 0 ? 0 : 0.5, diff: diff, final: true };
    // the spread shrinks as games are played: spread of two team totals ~ SD, scaled by the share still to play
    var sd = Math.max(2, SD * Math.sqrt(rem / (a.proj + b.proj)));
    return { pct: phi(diff / sd), diff: diff, final: false };
  };

  // ---- lineup lock: ESPN locks a player at his own kickoff
  function out(p) { var s = String(p.injury || '').toUpperCase(); return s === 'OUT' || s === 'INJURY_RESERVE' || s === 'SUSPENSION'; }
  function problem(p) {
    if (p.bye) return 'is on a bye';
    if (out(p)) return 'is listed ' + p.injury;
    var s = String(p.injury || '').toUpperCase();
    if (s === 'QUESTIONABLE' || s === 'DOUBTFUL') return 'is listed ' + p.injury;
    if (p.projected == null) return 'has no projection';
    return null;
  }
  // { next: {at, names[]}, groups: [{at, count}], problems: [{p, why, at}] }; null when none of my starters has a kickoff ahead.
  FF.lockInfo = function (snap, now) {
    now = now || Date.now();
    if (!snap || !snap.roster) return null;
    var by = {}, problems = [];
    snap.roster.filter(isStarter).forEach(function (p) {
      var at = p.opp && p.opp.date;
      var why = problem(p);
      if (why && (p.bye || (at && at > now))) problems.push({ p: p, why: why, at: p.bye ? null : at });
      if (p.bye || !at || at <= now) return;
      (by[at] = by[at] || []).push(p);
    });
    var keys = Object.keys(by).map(Number).sort(function (x, y) { return x - y; });
    if (!keys.length) return problems.length ? { next: null, groups: [], problems: problems } : null;
    return { next: { at: keys[0], names: by[keys[0]].map(function (p) { return p.name; }) }, groups: keys.map(function (k) { return { at: k, count: by[k].length }; }), problems: problems };
  };
  FF.fmtLeft = function (ms) {
    var s = Math.max(0, Math.floor(ms / 1000)), d = Math.floor(s / 86400), h = Math.floor(s % 86400 / 3600), m = Math.floor(s % 3600 / 60), sec = s % 60;
    if (d) return d + 'd ' + h + 'h';
    if (h) return h + 'h';                                  // whole hours until the last hour, then minutes and seconds
    return m + 'm ' + (sec < 10 ? '0' : '') + sec + 's';
  };
})();

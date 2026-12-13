// DEV-ONLY game simulator for the standalone browser preview. It exists so the Games page and every celebration can be reviewed without a live game.
// Hard rules: it does nothing inside the real app (FF.bridge.hosted), it only feeds FF.live.apply() in the same message shape the C# host sends,
// and everything it produces is labelled SIMULATED. It never touches the C# event pipeline.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h;
  if (FF.bridge.hosted) return;

  var PAL = ['0b5fa5', '9d2235', '175e54', 'f58220', '4f2683', '002244', 'a71930', '125740'];
  var FAKE = ['RVR', 'KNG', 'STM', 'BLZ'];
  var S = { on: false, auto: null, tick: null, games: [], delayed: false, events: [], deltas: [], uid: 1000, fantasyUpdated: Date.now(), timers: [], bangOff: false };

  function rnd(n) { return Math.floor(Math.random() * n); }
  function last(name) { var p = String(name).trim().split(/\s+/); return p[p.length - 1]; }
  function abbrName(name) { var p = String(name).trim().split(/\s+/); return p[0].charAt(0) + '.' + last(name); }
  function nextId() { return String(++S.uid); }
  function mmss(sec) { sec = Math.max(0, Math.round(sec)); return Math.floor(sec / 60) + ':' + ('0' + (sec % 60)).slice(-2); }

  function startersFromSnapshot() {
    var snap = FF.state.snapshot; if (!snap) return [];
    return snap.roster.filter(function (p) { return p.slot && p.slot !== 'BENCH' && p.slot !== 'IR' && !p.bye; });
  }

  function build() {
    var by = {}, order = [];
    startersFromSnapshot().forEach(function (p) { var k = p.team || '??'; if (!by[k]) { by[k] = []; order.push(k); } by[k].push(p); });
    S.games = order.slice(0, 3).map(function (abbr, i) {
      var mine = by[abbr], opp = FAKE[i % FAKE.length];
      var g = {
        id: 'sim' + (i + 1), state: 'upcoming', statusName: 'STATUS_SCHEDULED', detail: '', period: 0, clock: '15:00', secs: 900, kickoff: new Date(Date.now() + 3600000).toISOString(),
        away: { id: '9' + i, abbr: opp, name: opp + ' (sim)', color: PAL[(i + 3) % PAL.length], altColor: 'ffffff', logo: '', score: 0, lines: [0], winner: false },
        home: { id: String(mine[0].proTeamId), abbr: abbr, name: abbr + ' (sim)', color: PAL[i % PAL.length], altColor: 'ffffff', logo: '', score: 0, lines: [0], winner: false },
        possession: '', down: 0, distance: 0, downDistanceText: '', possessionText: '', lastPlay: '',
        field: { known: false, ball: -1, firstDown: -1, dir: 0, redZone: false, goalToGo: false, yardsToEndzone: -1 },
        starters: mine.map(function (p) { return { id: p.id, name: p.name, pos: p.pos, team: p.team, actual: 0, headshot: p.headshot || '' }; }),
        scoring: [], plays: [], stats: {}, last: null, off: 'home', ball: 25
      };
      return g;
    });
  }

  function clone(g) { var c = JSON.parse(JSON.stringify(g)); delete c.off; delete c.ball; delete c.secs; if (c.lastPlayId == null) c.lastPlayId = 'sim-start'; return c; }

  function setField(g) {
    // the sim keeps the ball as x from the away goal line; offence 'home' drives left (toward x=0)
    var dir = g.off === 'away' ? 1 : -1, x = Math.max(1, Math.min(99, g.ball)), yte = dir === 1 ? 100 - x : x;
    var fd = g.distance >= yte ? (dir === 1 ? 100 : 0) : x + dir * g.distance;
    g.field = { known: true, ball: x, firstDown: fd, dir: dir, redZone: yte <= 20, goalToGo: g.distance >= yte, yardsToEndzone: Math.round(yte) };
    g.possession = (g.off === 'away' ? g.away : g.home).abbr;
    var side = x <= 50 ? g.away.abbr : g.home.abbr, num = Math.round(x <= 50 ? x : 100 - x);
    g.possessionText = side + ' ' + num;
    var ord = ['', '1ST', '2ND', '3RD', '4TH'][g.down] || '';
    g.downDistanceText = (g.down ? (['1st', '2nd', '3rd', '4th'][g.down - 1]) + ' & ' + (g.field.goalToGo ? 'Goal' : g.distance) + ' at ' + side + ' ' + num : '');
  }

  function clockTick(g, spend) {
    g.secs = Math.max(0, g.secs - spend);
    if (g.secs === 0 && g.period < 4) { g.period++; g.secs = 900; if (g.home.lines.length < g.period) { g.home.lines.push(0); g.away.lines.push(0); } }
    g.clock = mmss(g.secs);
  }

  function pushPlay(g, text, extra) {
    var p = Object.assign({ id: nextId(), period: g.period, clock: g.clock, type: 'Play', text: text, yards: 0, scoring: false, turnover: false }, extra || {});
    g.plays.push(p); if (g.plays.length > 40) g.plays.shift();
    g.last = p; g.lastPlay = text; g.lastPlayId = p.id; delete g.lastPass; return p;
  }

  function addScore(g, teamKey, pts, text, type, yards) {
    var t = g[teamKey]; t.score += pts; t.lines[Math.max(0, g.period - 1)] = (t.lines[Math.max(0, g.period - 1)] || 0) + pts;
    g.scoring.forEach(function (x) { x.newest = false; });
    g.scoring.push({ id: nextId(), period: g.period, clock: g.clock, team: t.abbr, text: text, type: type, scoringType: type === 'Field Goal Good' ? 'Field Goal' : 'Touchdown', awayScore: g.away.score, homeScore: g.home.score, yards: yards || 0, newest: true });
    return g.scoring[g.scoring.length - 1];
  }

  function kickoff(g) {
    g.state = 'live'; g.statusName = 'STATUS_IN_PROGRESS'; g.period = 1; g.secs = 900; g.clock = '15:00'; g.off = 'home'; g.ball = 75; g.down = 1; g.distance = 10;
    setField(g); pushPlay(g, 'Kickoff. Return to the 25.');
  }

  function active() { return S.games.filter(function (g) { return g.state === 'live'; }); }
  function pick(list) { return list[rnd(list.length)]; }
  function offTeamKey(g) { return g.off; }

  function advanceBall(g, yards) {
    var dir = g.off === 'away' ? 1 : -1;
    g.ball = Math.max(1, Math.min(99, g.ball + dir * yards));
    g.distance -= yards; if (g.distance <= 0) { g.down = 1; g.distance = 10; } else g.down++;
    if (g.down > 4) { turnOnDowns(g); return; }
    setField(g);
  }
  function turnOnDowns(g) { g.off = g.off === 'home' ? 'away' : 'home'; g.down = 1; g.distance = 10; setField(g); }

  // ---- ordinary play
  function step() {
    active().forEach(function (g) {
      clockTick(g, 20 + rnd(25));
      var y = rnd(9) - 1, off = g.off === 'home' ? g.home : g.away;
      var carriers = g.starters.filter(function (s) { return s.team === off.abbr && /RB|WR|TE/.test(s.pos); });
      var who = carriers.length ? abbrName(pick(carriers).name) : 'A.Runner';
      pushPlay(g, who + ' up the middle for ' + y + ' yards.', { yards: y, type: 'Rush' });
      advanceBall(g, y);
    });
    flush();
  }

  // ---- forced events
  function starterOn(g, pred) { var l = g.starters.filter(pred); return l.length ? pick(l) : null; }

  function touchdown(opts) {
    var gs = active(); if (!gs.length) { FF.toast('warn', 'Start a game first (Kickoff).'); return; }
    var mine = opts.mine, g = mine ? (pick(gs.filter(function (x) { return x.starters.some(function (s) { return /QB|RB|WR|TE/.test(s.pos); }); })) || gs[0]) : pick(gs);
    var teamKey = 'home'; // starters belong to the home side in the sim
    var team = g[teamKey], yards = opts.yards || (5 + rnd(60));
    var scorer = mine ? starterOn(g, function (s) { return /RB|WR|TE/.test(s.pos); }) || starterOn(g, function (s) { return /QB/.test(s.pos); }) : null;
    var passer = opts.passer ? starterOn(g, function (s) { return s.pos === 'QB'; }) : null;
    var name = scorer ? scorer.name : (mine ? g.starters[0].name : 'Guest Receiver'), id = scorer ? scorer.id : 0;
    if (!mine) { teamKey = 'away'; team = g.away; name = 'Jaxon Reed'; id = 0; }
    var verb = scorer && scorer.pos === 'RB' ? 'rushing' : 'receiving';
    var text = abbrName(name) + (verb === 'rushing' ? ' left end for ' + yards + ' yards, TOUCHDOWN.' : ' pass deep right for ' + yards + ' yards, TOUCHDOWN.');
    var kind = yards >= 20 ? yards + '-YARD ' + verb.toUpperCase() + ' TOUCHDOWN' : verb.toUpperCase() + ' TOUCHDOWN';
    var play = pushPlay(g, text, { yards: yards, scoring: true, type: verb === 'rushing' ? 'Rushing Touchdown' : 'Passing Touchdown' });
    var sc = addScore(g, teamKey, 7, name + ' ' + yards + ' Yd ' + (verb === 'rushing' ? 'Rush' : 'pass') + ' (Kick)', play.type, yards);
    S.events.push({ id: play.id, gameId: g.id, type: 'touchdown', kind: verb === 'rushing' ? 'rush' : 'pass', mine: !!(scorer || passer), dst: false, priority: 3,
      player: name, player2: passer ? passer.name : '', playerId: id, player2Id: passer ? passer.id : 0, team: team.abbr, teamId: team.id, text: text, yards: yards, period: g.period, clock: g.clock, awayScore: g.away.score, homeScore: g.home.score, label: kind });
    S.events.push({ id: play.id, gameId: g.id, type: 'fieldmark', kind: 'td', team: team.abbr, teamId: team.id, yards: opts.noYards ? 0 : yards, text: text, period: g.period, clock: g.clock });   // field graphic (SIMULATED), same shape C# sends
    S.lastTd = { gameId: g.id, play: play, scoreRow: sc, teamKey: teamKey, event: S.events[S.events.length - 1] };
    if (mine && scorer && opts.refresh !== false) schedulePoints([scorer, passer].filter(Boolean), opts.refresh === 'never' ? 0 : 7);
    g.off = teamKey === 'home' ? 'away' : 'home'; g.ball = g.off === 'home' ? 75 : 25; g.down = 1; g.distance = 10; setField(g);
    flush();
  }

  function fieldGoal(mine) {
    var gs = active(); if (!gs.length) { FF.toast('warn', 'Start a game first (Kickoff).'); return; }
    var g = pick(gs), teamKey = mine ? 'home' : 'away', team = g[teamKey], yards = 20 + rnd(35);
    var text = 'G.Kicker ' + yards + ' yard field goal is GOOD, Center-A.Long, Holder-B.Punt.';
    var play = pushPlay(g, text, { yards: yards, scoring: true, type: 'Field Goal Good' });
    addScore(g, teamKey, 3, 'Gus Kicker ' + yards + ' Yd Field Goal', 'Field Goal Good', yards);
    S.events.push({ id: play.id, gameId: g.id, type: 'fieldmark', kind: 'fg', team: team.abbr, teamId: team.id, yards: yards, text: text, period: g.period, clock: g.clock });
    flush();
  }
  // Completed pass: same shape C# sends (start and end spot only; ESPN has no catch spot).
  function completion() {
    var gs = active(); if (!gs.length) { FF.toast('warn', 'Start a game first (Kickoff).'); return; }
    var g = pick(gs), dir = g.off === 'away' ? 1 : -1, y = 6 + rnd(24), start = Math.max(1, Math.min(99, g.ball));
    var p = pushPlay(g, 'Q.Sim pass short middle to W.Sim for ' + y + ' yards.', { type: 'Pass Reception', yards: y });
    advanceBall(g, y);
    g.lastPass = { id: p.id, startX: start, endX: Math.max(1, Math.min(99, start + dir * y)), dir: dir };
    flush();
  }
  // An extra point is not a scoring play in ESPN's feed: it must draw nothing on the field.
  function extraPoint() {
    var gs = active(); if (!gs.length) { FF.toast('warn', 'Start a game first (Kickoff).'); return; }
    var g = pick(gs); pushPlay(g, 'B.Kicker extra point is GOOD, Center-A.Long, Holder-B.Punt.', { type: 'Extra Point Good' }); flush();
  }
  function schedulePoints(list, bonus) {
    var t = setTimeout(function () {
      S.fantasyUpdated = Date.now();
      if (bonus > 0) list.forEach(function (st) {
        S.games.forEach(function (g) { g.starters.forEach(function (s) { if (s.id === st.id) { s.actual = Math.round((s.actual + bonus) * 10) / 10; S.deltas.push({ id: s.id, delta: bonus }); } }); });
      });
      flush();
    }, 8000);
    S.timers.push(t);
  }

  function bigPlay(mine, turnover) {
    var gs = active(); if (!gs.length) { FF.toast('warn', 'Start a game first (Kickoff).'); return; }
    var g = pick(gs), team = mine ? g.home : g.away, y = 22 + rnd(40);
    var p = mine ? starterOn(g, function (s) { return /RB|WR|TE|QB/.test(s.pos); }) : null, name = p ? p.name : 'Dre Walker';
    var text, type, kind;
    if (turnover) {
      text = (p ? abbrName(p.name) : 'T.Quinn') + ' pass deep left INTERCEPTED by C.Banks at ' + g.home.abbr + ' 31.'; type = 'turnover'; kind = 'interception';
      var pp = pushPlay(g, text, { type: 'Pass Interception Return', turnover: true, yards: 0 });
      S.events.push({ id: pp.id, gameId: g.id, type: 'turnover', kind: kind, mine: !!p, dst: false, priority: 2, player: name, player2: '', playerId: p ? p.id : 0, player2Id: 0, team: team.abbr, teamId: team.id, text: text, yards: 0, period: g.period, clock: g.clock, awayScore: g.away.score, homeScore: g.home.score });
      g.off = g.off === 'home' ? 'away' : 'home'; g.down = 1; g.distance = 10; setField(g);
    } else {
      text = abbrName(name) + ' pass deep middle to ' + abbrName(name) + ' for ' + y + ' yards.'; text = abbrName(name) + ' up the middle for ' + y + ' yards.';
      var bp = pushPlay(g, text, { type: 'Rush', yards: y });
      S.events.push({ id: bp.id, gameId: g.id, type: 'bigplay', kind: 'rush', mine: !!p, dst: false, priority: 1, player: name, player2: '', playerId: p ? p.id : 0, player2Id: 0, team: team.abbr, teamId: team.id, text: text, yards: y, period: g.period, clock: g.clock, awayScore: g.away.score, homeScore: g.home.score });
      advanceBall(g, y);
    }
    flush();
  }

  function reversal() {
    var t = S.lastTd; if (!t) { FF.toast('warn', 'Score a touchdown first, then reverse it.'); return; }
    var g = S.games.filter(function (x) { return x.id === t.gameId; })[0]; if (!g) return;
    g[t.teamKey].score -= 7; var li = Math.max(0, g.period - 1); g[t.teamKey].lines[li] = Math.max(0, (g[t.teamKey].lines[li] || 0) - 7);
    g.scoring = g.scoring.filter(function (x) { return x !== undefined && x.id !== t.scoreRow.id; }); if (g.scoring.length) g.scoring[g.scoring.length - 1].newest = true;
    g.plays = g.plays.filter(function (x) { return x.id !== t.play.id; });
    var ev = t.event; S.events.push({ id: ev.id, gameId: g.id, type: 'reversed', kind: 'touchdown', mine: ev.mine, dst: false, priority: 0, player: ev.player, player2: '', playerId: ev.playerId, player2Id: 0, team: ev.team, teamId: ev.teamId, text: ev.text, yards: 0, period: g.period, clock: g.clock, awayScore: g.away.score, homeScore: g.home.score });
    S.games.forEach(function (x) { x.starters.forEach(function (s) { if (s.id === ev.playerId && S.deltas.length === 0) s.actual = Math.max(0, s.actual); }); });
    S.lastTd = null; flush();
  }

  function finish() {
    S.games.forEach(function (g) {
      if (g.state !== 'live') return;
      g.state = 'final'; g.statusName = 'STATUS_FINAL'; g.period = 4; g.clock = '0:00'; g.field = { known: false, ball: -1, firstDown: -1, dir: 0, redZone: false, goalToGo: false, yardsToEndzone: -1 };
      g.home.winner = g.home.score > g.away.score; g.away.winner = g.away.score > g.home.score; g.possession = ''; g.downDistanceText = '';
      pushPlay(g, 'End of Game', { type: 'End of Game' });
    });
    flush();
  }

  function flush() {
    var msg = { type: 'live', games: S.games.map(clone), events: S.events, deltas: S.deltas, delayed: S.delayed, fantasyUpdated: S.fantasyUpdated, error: null, simulated: true };
    S.events = []; S.deltas = [];
    if (S.dead) return;
    FF.live.apply(msg);
  }

  function start() {
    if (S.on) return;
    if (!FF.state.snapshot) { FF.toast('warn', 'Open the preview with data loaded first.'); return; }
    build(); if (!S.games.length) { FF.toast('warn', 'No starters with a team in the sample data.'); return; }
    S.on = true; S.delayed = false; S.lastTd = null; flush();
    S.tick = setInterval(function () { if (!S.delayed) flush(); }, 5000);
    panelRender();
  }
  function stop() {
    S.on = false; clearInterval(S.tick); clearInterval(S.auto); S.auto = null; S.timers.forEach(clearTimeout); S.timers = [];
    S.games = []; S.events = []; S.deltas = []; FF.live.games = []; FF.live.simulated = false; FF.live.pending = {}; FF.live.deltas = {}; FF.live.delayed = false;
    FF.emit('live', null); FF.emit('live:bang'); panelRender();
  }

  // ---- floating dev panel (preview only)
  var panel = null;
  function btn(label, fn, title) { return h('button', { class: 'simb', title: title || '', onclick: fn }, label); }
  function panelRender() {
    if (!panel) return;
    var kids = [h('div', { class: 'simh' }, 'SIMULATOR · preview only')];
    if (!S.on) kids.push(btn('Start simulated games', start));
    else {
      kids.push(h('div', { class: 'simrow' }, btn('Kickoff', function () { S.games.forEach(function (g) { if (g.state === 'upcoming') kickoff(g); }); flush(); }), btn('Play', step), btn(S.auto ? 'Stop auto' : 'Auto', function () { if (S.auto) { clearInterval(S.auto); S.auto = null; } else S.auto = setInterval(step, 2500); panelRender(); })));
      kids.push(h('div', { class: 'simrow' }, btn('My TD', function () { touchdown({ mine: true }); }), btn('My TD (QB+WR)', function () { touchdown({ mine: true, passer: true }); }), btn('Other TD', function () { touchdown({ mine: false }); })));
      kids.push(h('div', { class: 'simrow' }, btn('My big play', function () { bigPlay(true, false); }), btn('My turnover', function () { bigPlay(true, true); }), btn('Other big play', function () { bigPlay(false, false); })));
      kids.push(h('div', { class: 'simrow' }, btn('Field goal (home)', function () { fieldGoal(true); }), btn('Field goal (away)', function () { fieldGoal(false); }), btn('TD, no yardage', function () { touchdown({ mine: false, noYards: true }); }), btn('Extra point (no mark)', extraPoint)));
      kids.push(h('div', { class: 'simrow' }, btn('Completed pass', completion), btn(FF.fx.arcsEnabled() ? 'Pass arcs: ON' : 'Pass arcs: OFF', function () { FF.fx.setArcs(!FF.fx.arcsEnabled()); panelRender(); })));
      kids.push(h('div', { class: 'simrow' }, btn(FF.fx.enabled() ? 'Game Effects: ON' : 'Game Effects: OFF', function () { FF.fx.setEnabled(!FF.fx.enabled()); panelRender(); }, 'Master switch. Per-game pop-up switches are on each game card.')));
      kids.push(h('div', { class: 'simrow' }, btn('My TD (points never update)', function () { touchdown({ mine: true, refresh: 'never' }); }), btn('Reverse last TD', reversal)));
      kids.push(h('div', { class: 'simrow' }, btn(S.delayed ? 'Data OK again' : 'Delay data', function () { S.delayed = !S.delayed; if (!S.delayed) flush(); else FF.live.apply({ type: 'live', games: S.games.map(clone), events: [], deltas: [], delayed: true, fantasyUpdated: S.fantasyUpdated, simulated: true }); panelRender(); }), btn('Final', finish), btn('Stop', stop)));
    }
    panel.replaceChildren.apply(panel, kids);
  }
  function mountPanel() {
    if (panel) return;
    panel = h('div', { class: 'simpanel' });
    var tab = h('button', { class: 'simtab', onclick: function () { panel.classList.toggle('open'); } }, 'Simulate game');
    var wrap = h('div', { class: 'simwrap' }, tab, panel);
    document.body.appendChild(wrap); panelRender();
  }
  FF.sim = { start: start, stop: stop, touchdown: touchdown, bigPlay: bigPlay, reversal: reversal, step: step, finish: finish, kickoff: function () { S.games.forEach(function (g) { if (g.state === 'upcoming') kickoff(g); }); flush(); }, state: S };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', mountPanel); else mountPanel();
})();

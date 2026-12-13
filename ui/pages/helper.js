// Lineup Helper: what is weak in your lineup, projected points by position, matchup favourability,
// and the data pack to paste into Claude. All numbers are ESPN's own; projections are labelled as projections.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;
  var SWAPPABLE = ['QB', 'RB', 'WR', 'TE', 'FLEX', 'D/ST', 'K'];   // slots the app can write to ESPN
  var W = { key: null, busy: false, error: null };           // the one-click swap being confirmed
  var P = { busy: false, step: '', text: null, folder: '', error: null, copied: false, show: false };

  var ACCEPTS = { QB: ['QB'], RB: ['RB'], WR: ['WR'], TE: ['TE'], 'D/ST': ['D/ST'], K: ['K'], FLEX: ['RB', 'WR', 'TE'], 'RB/WR': ['RB', 'WR'], 'WR/TE': ['WR', 'TE'], OP: ['QB', 'RB', 'WR', 'TE'] };
  var ORDER = ['QB', 'RB', 'WR', 'TE', 'FLEX', 'D/ST', 'K'];

  function isStarter(p) { return p.slot !== 'BENCH' && p.slot !== 'IR'; }
  function bad(p) { var s = (p.injury || '').toUpperCase(); return s === 'OUT' || s === 'INJURY_RESERVE' || s === 'SUSPENSION'; }
  function risky(p) { var s = (p.injury || '').toUpperCase(); return s === 'QUESTIONABLE' || s === 'DOUBTFUL'; }
  function usable(p) { return !p.bye && !bad(p); }
  function proj(p) { return p.bye ? null : p.projected; }
  function label(p) { return p.name + ' (' + p.pos + ')'; }
  function started(p) { return !!(p.opp && p.opp.date && p.opp.date < Date.now()); }          // kickoff has passed: ESPN locks the slot
  function kick(ms) { return new Date(ms).toLocaleString([], { weekday: 'short', hour: 'numeric', minute: '2-digit' }); }
  // Win chance comes from FF.odds.matchup (odds.js), the same calculation as the Home page; `want` asks "if I made these changes".
  function winOf(snap, want) { var o = FF.odds && FF.odds.matchup(snap, null, want); return o ? o.pct : null; }
  function pct(x) { return Math.round(x * 100) + '%'; }
  function total(list) { return list.reduce(function (n, p) { return n + (usable(p) && p.projected != null ? p.projected : 0); }, 0); }
  function matchupDiff(snap) {
    var opp = (snap.opponentRoster || []).filter(isStarter);
    if (!opp.length || opp.every(function (p) { return p.projected == null; })) return null;
    return { mine: total((snap.roster || []).filter(isStarter)), theirs: total(opp) };
  }

  // Plain reasons for a suggested swap, only from data we have: projections, injury/bye, ESPN's matchup rank, weather.
  function rate(snap, p) { return p.opp && snap.matchupRatings && snap.matchupRatings[p.pos] && snap.matchupRatings[p.pos][p.opp.abbr] || null; }
  function whyLines(snap, w) {
    var b = w.b, s = w.s, out = [], rb = rate(snap, b), rs = rate(snap, s), wb = FF.weather && FF.weather.flag(b), ws = FF.weather && FF.weather.flag(s);
    if (!usable(s)) out.push(s.name + (s.bye ? ' is on a bye.' : ' is listed ' + s.injury + '.'));
    else {
      out.push('ESPN projects ' + b.name + ' ' + F.pts(b.projected) + ' vs ' + F.pts(s.projected) + ' for ' + s.name + ' (+' + w.gain.toFixed(1) + ').');
      if (risky(s)) out.push(s.name + ' is listed ' + s.injury + '.');
    }
    if (rb && rb.rank >= 23) out.push(b.name + ' faces ' + b.opp.abbr + ', rank ' + rb.rank + ' of 32 for points allowed to ' + b.pos + ' (32 = easiest).');
    if (rs && rs.rank <= 10 && usable(s)) out.push(s.name + ' faces ' + s.opp.abbr + ', rank ' + rs.rank + ' of 32 for points allowed to ' + s.pos + ' (a tough matchup).');
    if (ws && ws.pen > 0) out.push(s.name + '\'s game: ' + ws.label + '.');
    if (wb && wb.pen > 0) out.push('Watch: ' + b.name + '\'s game has ' + wb.label + '.');
    return out;
  }
  // ---- analysis (pure; exported for the console/tests via FF.helperAnalysis)
  function analyse(snap) {
    var roster = snap.roster || [], starters = roster.filter(isStarter), bench = roster.filter(function (p) { return p.slot === 'BENCH'; });
    var items = [];
    starters.forEach(function (p) {
      if (p.bye) items.push({ level: 'bad', text: label(p) + ' is in your ' + p.slot + ' slot but is on a bye this week.' });
      else if (bad(p)) items.push({ level: 'bad', text: label(p) + ' is listed ' + p.injury + ' and is in your ' + p.slot + ' slot.' });
      else if (risky(p)) {
        var later = null;
        if (p.opp && p.opp.date && !started(p)) bench.forEach(function (b) {      // a healthy bench player who kicks off later lets you wait for the final status
          if (usable(b) && b.projected != null && b.opp && b.opp.date > p.opp.date + 1800000 && (ACCEPTS[p.slot] || []).indexOf(b.pos) >= 0 && (!later || b.projected > later.projected)) later = b;
        });
        items.push({ level: 'warn', text: label(p) + ' is listed ' + p.injury + '. ' + (p.opp && p.opp.date && !started(p) ? 'Kickoff ' + kick(p.opp.date) + '. ' : 'Check before kickoff. ') +
          (later ? label(later) + ' (proj ' + F.pts(later.projected) + ') kicks off later, at ' + kick(later.opp.date) + ', so you can wait for ' + p.name + '\'s final status and swap then.' : '') });
      }
      else if (p.projected == null) items.push({ level: 'warn', text: label(p) + ' has no ESPN projection this week.' });
    });
    // Bench players that ESPN projects higher than a starter they could replace. Greedy, each player used once.
    var swaps = [];
    bench.filter(function (b) { return usable(b) && b.projected != null; }).forEach(function (b) {
      starters.forEach(function (s) {
        if ((ACCEPTS[s.slot] || []).indexOf(b.pos) < 0) return;
        var gain = (!usable(s) || s.projected == null) ? b.projected : b.projected - s.projected;
        if (gain >= 1) swaps.push({ b: b, s: s, gain: gain });
      });
    });
    swaps.sort(function (x, y) { return y.gain - x.gain; });
    var usedB = {}, usedS = {};
    swaps.forEach(function (w) {
      if (usedB[w.b.id] || usedS[w.s.id]) return;
      usedB[w.b.id] = usedS[w.s.id] = true;
      items.push({ level: 'good', why: whyLines(snap, w), locked: started(w.s) || started(w.b), swap: SWAPPABLE.indexOf(w.s.slot) >= 0 && !started(w.s) && !started(w.b) ? w : null, gainPts: w.gain, text: 'Consider ' + label(w.b) + ' (proj ' + F.pts(w.b.projected) + ') over ' + label(w.s) + ' in ' + w.s.slot + (w.s.projected != null && usable(w.s) ? ' (proj ' + F.pts(w.s.projected) + ')' : '') + '.' });
    });
    // Thin depth: no healthy bench backup for a position that is started
    ['QB', 'RB', 'WR', 'TE'].forEach(function (pos) {
      var started = starters.filter(function (p) { return p.pos === pos; }).length;
      var backups = bench.filter(function (p) { return p.pos === pos && usable(p); }).length;
      if (started && !backups) items.push({ level: 'warn', text: 'No healthy ' + pos + ' on your bench to cover an injury or bye.' });
    });
    var ir = roster.filter(function (p) { return p.slot === 'IR'; });
    return { items: items, starters: starters, bench: bench, ir: ir };
  }
  FF.helperAnalysis = analyse;

  function byPosition(roster) {
    var out = {}, any = {};
    ORDER.forEach(function (k) { out[k] = 0; any[k] = false; });
    roster.filter(isStarter).forEach(function (p) {
      var k = ORDER.indexOf(p.slot) >= 0 ? p.slot : p.pos; if (!(k in out)) return;
      if (proj(p) != null) { out[k] += proj(p); any[k] = true; }
    });
    return { sum: out, has: any };
  }

  function posTable(snap) {
    var me = byPosition(snap.roster || []), op = byPosition(snap.opponentRoster || []), opp = ui.team(snap.opponentTeamId);
    var tm = 0, to = 0, anyM = false, anyO = false;
    var rows = ORDER.filter(function (k) { return me.has[k] || op.has[k]; }).map(function (k) {
      if (me.has[k]) { tm += me.sum[k]; anyM = true; } if (op.has[k]) { to += op.sum[k]; anyO = true; }
      var d = me.has[k] && op.has[k] ? me.sum[k] - op.sum[k] : null;
      return h('tr', null, h('td', null, k), h('td', { class: 'num' }, me.has[k] ? F.pts(me.sum[k]) : F.dash), h('td', { class: 'num' }, op.has[k] ? F.pts(op.sum[k]) : F.dash),
        h('td', { class: 'num ' + (d == null ? 'muted' : d > 0 ? 'good' : d < 0 ? 'bad' : 'muted') }, d == null ? F.dash : (d > 0 ? '+' : '') + d.toFixed(1)));
    });
    if (!rows.length) return ui.card('Projected points by position', ui.empty('No projections yet', 'ESPN has not published projections for this week.'));
    rows.push(h('tr', { style: { fontWeight: 600 } }, h('td', null, 'Total'), h('td', { class: 'num' }, anyM ? F.pts(tm) : F.dash), h('td', { class: 'num' }, anyO ? F.pts(to) : F.dash),
      h('td', { class: 'num' }, anyM && anyO ? (tm - to > 0 ? '+' : '') + (tm - to).toFixed(1) : F.dash)));
    return ui.card('Projected points by position', h('div', { class: 'tbl-wrap' }, h('table', { class: 'tbl' },
      h('thead', null, h('tr', null, h('th', null, 'Slot'), h('th', { class: 'num' }, 'You'), h('th', { class: 'num' }, opp ? opp.name : 'Opponent'), h('th', { class: 'num' }, 'Diff'))), h('tbody', null, rows))),
      h('span', { class: 'faint' }, 'ESPN projections'), true);
  }

  function matchupTable(snap) {
    var ratings = snap.matchupRatings || {};
    var rows = ui.sortRoster((snap.roster || []).filter(isStarter)).map(function (p) {
      var r = p.opp && ratings[p.pos] && ratings[p.pos][p.opp.abbr];
      var tag = p.bye ? h('span', { class: 'pill' }, 'BYE') : !r ? h('span', { class: 'faint' }, F.dash)
        : h('span', { class: 'pill ' + (r.rank >= 23 ? 'good' : r.rank <= 10 ? 'bad' : '') }, (r.rank >= 23 ? 'Easy' : r.rank <= 10 ? 'Hard' : 'Average') + ' · ' + r.rank + '/32');
      return h('tr', { class: 'link', onclick: function () { FF.go('#/player/' + p.id); } }, h('td', null, ui.who(ui.avatar(p.headshot, p.name, { size: 28 }), p.name, p.pos + ' · ' + p.team)),
        h('td', { class: 'muted' }, p.bye ? 'BYE' : p.opp ? (p.opp.home ? 'vs ' : '@ ') + p.opp.abbr : F.dash), h('td', null, tag), h('td', { class: 'num muted' }, r ? F.pts(r.average) : F.dash));
    });
    if (!Object.keys(ratings).length) return ui.card('Matchup favourability', ui.empty('Not available', 'ESPN did not send matchup ratings. Refresh to try again.'));
    return ui.card('Matchup favourability', h('div', { class: 'tbl-wrap' }, h('table', { class: 'tbl' },
      h('thead', null, h('tr', null, h('th', null, 'Starter'), h('th', null, 'Opp'), h('th', null, 'Rating (rank of 32)'), h('th', { class: 'num', title: 'Fantasy points this defense allows per game to the position' }, 'Allows'))), h('tbody', null, rows))),
      h('span', { class: 'faint' }, 'Rank 32 = easiest'), true);
  }

  function groups(a) {
    function col(title, list) {
      return ui.card(title + ' (' + list.length + ')', list.length ? h('div', null, ui.sortRoster(list).map(function (p) {
        return h('div', { style: { display: 'flex', justifyContent: 'space-between', gap: '8px', padding: '6px 0', cursor: 'pointer' }, onclick: function () { FF.go('#/player/' + p.id); } },
          h('span', null, p.name, ' ', h('span', { class: 'faint' }, p.pos + (p.slot && isStarter(p) ? ' · ' + p.slot : '')), ' ', FF.weather ? ui.flags(p) : (p.bye ? null : ui.injury(p))),
          h('span', { class: 'num muted' }, F.pts(proj(p))));
      })) : ui.empty('None'));
    }
    return h('div', { class: 'grid cols-2' }, col('Starters', a.starters), h('div', { class: 'grid' }, col('Bench', a.bench), a.ir.length ? col('Injured reserve', a.ir) : null));
  }

  // ---- ranges (floor / average / ceiling from the last games, loaded on request: one ESPN request per player)
  var R = { state: 'idle', done: 0, count: 0, data: {}, error: null };
  function loadRanges(snap) {
    var list = (snap.roster || []).filter(function (p) { return p.slot !== 'IR'; });
    R.state = 'loading'; R.done = 0; R.count = list.length; R.error = null; R.data = {}; redraw();
    (function next(i) {
      if (i >= list.length) { R.state = 'done'; redraw(); return; }
      FF.bridge.request('playerCard', { id: Number(list[i].id) }).then(function (c) {
        var pts = ((c && c.log) || []).filter(function (e) { return e.season === snap.league.season && e.played && e.week < snap.league.week; })
          .sort(function (a, b) { return b.week - a.week; }).slice(0, 6).map(function (e) { return e.points; });
        if (pts.length >= 3) R.data[list[i].id] = { floor: Math.min.apply(null, pts), ceil: Math.max.apply(null, pts), avg: pts.reduce(function (x, y) { return x + y; }, 0) / pts.length, n: pts.length };
        R.done++; redraw(); next(i + 1);
      }, function (e) { R.state = 'idle'; R.error = e.message; redraw(); });
    })(0);
  }
  function rangeCard(snap) {
    var rows = (snap.roster || []).filter(function (p) { return p.slot !== 'IR'; });
    var body;
    if (R.state === 'idle') body = h('div', { class: 'grid' }, h('div', { class: 'muted' }, 'Shows how steady each player has been: the worst game, the average and the best game of up to his last 6 this season. Loading takes one ESPN request per player.'),
      R.error ? h('div', { class: 'banner err' }, FF.icon('alert'), h('div', { class: 'grow' }, R.error)) : null,
      h('div', { class: 'row-actions' }, ui.button('Load ranges', function () { loadRanges(snap); }, { icon: 'refresh' })));
    else if (R.state === 'loading') body = h('div', { class: 'muted' }, 'Loading… ' + R.done + ' of ' + R.count);
    else body = h('div', { class: 'tbl-wrap' }, h('table', { class: 'tbl' }, h('thead', null, h('tr', null, h('th', null, 'Player'), h('th', null, 'Slot'), h('th', { class: 'num' }, 'Projected'), h('th', { class: 'num' }, 'Floor'), h('th', { class: 'num' }, 'Average'), h('th', { class: 'num' }, 'Ceiling'), h('th', { class: 'num' }, 'Games'))),
      h('tbody', null, rows.map(function (p) {
        var d = R.data[p.id];
        return h('tr', null, h('td', null, p.name, h('span', { class: 'faint' }, ' ' + p.pos)), h('td', { class: 'muted' }, p.slot), h('td', { class: 'num' }, F.pts(proj(p))),
          h('td', { class: 'num' }, d ? F.pts(d.floor) : F.dash), h('td', { class: 'num' }, d ? F.pts(d.avg) : F.dash), h('td', { class: 'num' }, d ? F.pts(d.ceil) : F.dash), h('td', { class: 'num muted' }, d ? d.n : F.dash));
      }))));
    return ui.card('Risk and range', body, R.state === 'done' ? h('span', { class: 'faint' }, 'Worst, average and best of up to the last 6 games') : null);
  }

  // ---- best lineup by projection (or leaning safe / swing once ranges are loaded)
  var O = { mode: 'bal', confirm: false, busy: false, error: null, done: false };
  function score(p) {
    var d = R.data[p.id], base = (p.projected || 0) * (FF.weather ? FF.weather.factor(p) : 1);   // wind, rain and cold lower a rating a little
    if (!d || O.mode === 'bal') return base;
    return O.mode === 'safe' ? base * 0.7 + d.floor * 0.3 : base * 0.7 + d.ceil * 0.3;
  }
  function bestLineup(snap) {
    var a = analyse(snap), slots = a.starters.map(function (p) { return p.slot; });
    var bad2 = slots.filter(function (sl) { return SWAPPABLE.indexOf(sl) < 0; });
    if (bad2.length) return { error: 'Your lineup has a slot the app cannot change on ESPN (' + bad2[0] + '), so it cannot build a lineup for you.' };
    var pool = (snap.roster || []).filter(function (p) { return p.slot !== 'IR' && usable(p) && p.projected != null && !started(p); });
    var locked = a.starters.filter(started);                                     // started games stay where they are
    var free = slots.slice(); locked.forEach(function (p) { var k = free.indexOf(p.slot); if (k >= 0) free.splice(k, 1); });
    var used = {}; locked.forEach(function (p) { used[p.id] = 1; });
    var order = free.slice().sort(function (x, y) { return (x === 'FLEX') - (y === 'FLEX'); });   // fixed positions first, FLEX takes the best of what is left
    var assign = [];
    order.forEach(function (sl) {
      var c = pool.filter(function (p) { return !used[p.id] && (ACCEPTS[sl] || []).indexOf(p.pos) >= 0; })
        .sort(function (x, y) { return score(y) - score(x) || (isStarter(y) ? 1 : 0) - (isStarter(x) ? 1 : 0) || (y.slot === sl ? 1 : 0) - (x.slot === sl ? 1 : 0); })[0];
      if (!c) c = a.starters.filter(function (p) { return p.slot === sl && !used[p.id]; })[0];    // nobody better: leave the current player there
      if (c) { used[c.id] = 1; assign.push({ slot: sl, p: c }); }
    });
    var want = [], lines = [];
    assign.forEach(function (x) { if (x.p.slot !== x.slot) { want.push({ id: x.p.id, slot: x.slot }); lines.push('Start ' + x.p.name + ' (' + x.p.pos + ') in ' + x.slot); } });
    a.starters.forEach(function (p) { if (!used[p.id]) { want.push({ id: p.id, slot: 'BENCH' }); lines.push('Bench ' + p.name + ' (' + p.pos + ')'); } });
    var now = total(a.starters), next = locked.reduce(function (n, p) { return n + (usable(p) && p.projected != null ? p.projected : 0); }, 0) + assign.reduce(function (n, x) { return n + (usable(x.p) ? x.p.projected || 0 : 0); }, 0);
    return { want: want, lines: lines, now: now, next: next, locked: locked.length };
  }
  function doBest(want) {
    O.busy = true; O.error = null; redraw();
    FF.bridge.request('setLineup', { want: want }).then(function () { O.busy = false; O.confirm = false; O.done = true; FF.toast('ok', 'Lineup changed on ESPN and checked against ESPN\'s own roster.'); redraw(); },
      function (e) { O.busy = false; O.error = e.message; redraw(); });
  }
  function bestCard(snap) {
    var b = bestLineup(snap), md = matchupDiff(snap);
    var seg = h('div', { class: 'seg' }, [['bal', 'Balanced'], ['safe', 'Safe'], ['swing', 'Swing']].map(function (m) {
      var disabled = m[0] !== 'bal' && R.state !== 'done';
      return h('button', { type: 'button', class: O.mode === m[0] ? 'on' : '', disabled: disabled || null, title: disabled ? 'Load ranges first (Risk and range card below)' : '', onclick: function () { O.mode = m[0]; O.confirm = false; redraw(); } }, m[1]);
    }));
    var body;
    if (b.error) body = h('div', { class: 'muted' }, b.error);
    else if (!b.want.length) body = h('div', null, ui.empty('Your lineup is already the best one', 'No bench player projects higher in any of your open slots.'), O.done ? h('div', { class: 'good' }, 'Done: ESPN now shows the new lineup.') : null);
    else {
      var gain = b.next - b.now;
      var w0 = winOf(snap), w1 = winOf(snap, b.want);
      var win = w0 != null && w1 != null ? 'Win chance ' + pct(w0) + ' to ' + pct(w1) + ' (estimate from projections and games still to play). ' : '';
      body = h('div', { class: 'grid' },
        h('div', null, h('b', null, (gain >= 0 ? '+' : '') + F.pts(gain) + ' projected points'), ' (' + F.pts(b.now) + ' to ' + F.pts(b.next) + '). ' + win),
        h('div', null, b.lines.map(function (l) { return h('div', { style: { padding: '4px 0' } }, l); })),
        b.locked ? h('div', { class: 'faint' }, b.locked + ' starter' + (b.locked > 1 ? 's are' : ' is') + ' in a game that already started and stay put.') : null,
        O.error ? h('div', { class: 'banner err' }, FF.icon('alert'), h('div', { class: 'grow' }, O.error)) : null,
        O.confirm ? h('div', { class: 'swapconf' }, h('div', null, 'This changes your lineup on ESPN. Nothing else is touched.'),
          h('div', { class: 'row-actions' }, ui.button(O.busy ? 'Sending to ESPN…' : 'Confirm lineup', function () { doBest(b.want); }, { primary: true, disabled: O.busy }), ui.button('Cancel', function () { O.confirm = false; redraw(); }, { disabled: O.busy })))
          : h('div', { class: 'row-actions' }, ui.button('Use this lineup', function () { O.confirm = true; O.error = null; redraw(); }, { primary: true })));
    }
    return ui.card('Best lineup', h('div', { class: 'grid' }, h('div', { class: 'row-actions', style: { justifyContent: 'space-between' } }, h('span', { class: 'muted' }, 'Fills your slots with the highest projected players. Safe and Swing lean on floor or ceiling.'), seg), body), h('span', { class: 'faint' }, 'Based on ESPN projections'));
  }

  // ---- free agent upgrades (reads ESPN's list; the app never adds anyone)
  var FA = { state: 'idle', pos: {}, error: null };
  function loadFA(snap) {
    var need = []; (snap.roster || []).filter(isStarter).forEach(function (p) { var ps = ACCEPTS[p.slot] || [p.pos]; ps.forEach(function (x) { if (need.indexOf(x) < 0) need.push(x); }); });
    FA.state = 'loading'; FA.error = null; FA.pos = {}; redraw();
    (function next(i) {
      if (i >= need.length) { FA.state = 'done'; redraw(); return; }
      FF.bridge.request('freeAgents', { pos: need[i] }).then(function (rows) { FA.pos[need[i]] = rows || []; next(i + 1); }, function (e) { FA.state = 'idle'; FA.error = e.message; redraw(); });
    })(0);
  }
  function faUpgrades(snap) {
    var used = {}, out = [];
    (snap.roster || []).filter(isStarter).filter(function (s) { return !started(s); }).forEach(function (s) {
      var cur = usable(s) && s.projected != null ? s.projected : 0, best = null;
      (ACCEPTS[s.slot] || []).forEach(function (ps) { (FA.pos[ps] || []).forEach(function (f) { if (!f.bye && f.projected != null && !(f.opp && started(f)) && (!best || f.projected > best.projected)) best = f; }); });
      if (best && best.projected - cur >= 2 && !used[best.id]) { used[best.id] = 1; out.push({ f: best, s: s, gain: best.projected - cur }); }
    });
    return out.sort(function (x, y) { return y.gain - x.gain; }).slice(0, 6);
  }
  function faCard(snap) {
    var body;
    if (FA.state === 'idle') body = h('div', { class: 'grid' }, h('div', { class: 'muted' }, 'Looks through ESPN\'s free agents for players projected well above one of your starters. The app never adds or drops anyone: you do that on ESPN.'),
      FA.error ? h('div', { class: 'banner err' }, FF.icon('alert'), h('div', { class: 'grow' }, FA.error)) : null, h('div', { class: 'row-actions' }, ui.button('Look for free agents', function () { loadFA(snap); }, { icon: 'search' })));
    else if (FA.state === 'loading') body = h('div', { class: 'muted' }, 'Looking…');
    else {
      var up = faUpgrades(snap);
      body = up.length ? h('div', null, up.map(function (u) {
        return h('div', { style: { display: 'flex', gap: '12px', padding: '9px 0', borderTop: '1px solid var(--border)', alignItems: 'center' } },
          h('div', { style: { flex: 1 } }, h('a', { href: '#/player/' + u.f.id }, u.f.name), ' (' + u.f.pos + ', proj ' + F.pts(u.f.projected) + ', ' + F.pctPlain(u.f.owned) + ' rostered) is projected ' + F.pts(u.gain) + ' above ' + u.s.name + ' in ' + u.s.slot + '.'));
      })) : ui.empty('No clear upgrades', 'No free agent is projected 2 or more points above one of your starters.');
    }
    return ui.card('Free agent upgrades', body, FA.state === 'done' ? ui.button('Look again', function () { loadFA(snap); }) : null);
  }

  // ---- text added to the Ask Claude pack, so Claude sees what the app already worked out
  function extraText(snap) {
    var a = analyse(snap), md = matchupDiff(snap), b = bestLineup(snap), L = [];
    L.push('HELPER ANALYSIS (worked out by the app from ESPN projections)');
    if (md) L.push('Projected totals this week: you ' + F.pts(md.mine) + ', opponent ' + F.pts(md.theirs) + '. Rough win chance ' + (winOf(snap) == null ? 'n/a' : pct(winOf(snap))) + '.');
    L.push('Weak spots:'); if (a.items.length) a.items.forEach(function (i) { L.push('- ' + i.text); }); else L.push('- none');
    if (b.want && b.want.length) { L.push('Highest-projection lineup: ' + b.lines.join('; ') + ' (' + F.pts(b.next - b.now) + ' projected points).'); }
    if (R.state === 'done') { L.push('Recent range (worst / average / best of up to the last 6 games):'); (snap.roster || []).filter(function (p) { return R.data[p.id]; }).forEach(function (p) { var d = R.data[p.id]; L.push('- ' + p.name + ' (' + p.slot + '): ' + F.pts(d.floor) + ' / ' + F.pts(d.avg) + ' / ' + F.pts(d.ceil)); }); }
    if (FA.state === 'done') { var up = faUpgrades(snap); if (up.length) { L.push('Free agents projected above a starter:'); up.forEach(function (u) { L.push('- ' + u.f.name + ' (' + u.f.pos + ', proj ' + F.pts(u.f.projected) + ') over ' + u.s.name + ' in ' + u.s.slot); }); } }
    return L.join('\n').slice(0, 7500);
  }

  // ---- one-click swap: the same setLineup the pasted-reply flow uses, so the app re-checks it against ESPN's roster and verifies it afterwards
  var CUR = null;   // the snapshot being drawn, for the win-chance note
  function winNote(w) {
    var w0 = CUR && winOf(CUR), w1 = CUR && winOf(CUR, [{ id: w.b.id, slot: w.s.slot }, { id: w.s.id, slot: 'BENCH' }]);
    return w0 != null && w1 != null ? ', win chance ' + pct(w0) + ' to ' + pct(w1) : '';
  }
  function swapKey(w) { return w.b.id + ':' + w.s.id; }
  function doSwap(w) {
    W.busy = true; W.error = null; redraw();
    FF.bridge.request('setLineup', { want: [{ id: w.b.id, slot: w.s.slot }, { id: w.s.id, slot: 'BENCH' }] }).then(function () {
      W.busy = false; W.key = null; FF.toast('ok', w.b.name + ' is now in your ' + w.s.slot + ' slot. Checked against ESPN\'s own roster.'); redraw();
    }, function (e) { W.busy = false; W.error = e.message; redraw(); });
  }
  function swapControl(w) {
    var k = swapKey(w);
    if (W.key !== k) return ui.button('Make this swap', function () { W.key = k; W.error = null; redraw(); }, { disabled: W.busy });
    return h('div', { class: 'swapconf' },
      h('div', null, 'Start ' + w.b.name + ' in ' + w.s.slot + ', bench ' + w.s.name + ' (' + (w.gain >= 0 ? '+' : '') + F.pts(w.gain) + ' projected points' + winNote(w) + '). This changes your lineup on ESPN.'),
      W.error ? h('div', { class: 'bad' }, W.error) : null,
      h('div', { class: 'row-actions' }, ui.button(W.busy ? 'Sending to ESPN…' : 'Confirm swap', function () { doSwap(w); }, { primary: true, disabled: W.busy }),
        ui.button('Cancel', function () { W.key = null; W.error = null; redraw(); }, { disabled: W.busy })));
  }

  // ---- data pack (host builds it; the page only shows and copies it)
  function getPack() {
    P.busy = true; P.error = null; P.copied = false; P.step = 'Starting…'; redraw();
    FF.bridge.request('getPack', { extra: CUR ? extraText(CUR) : '' }).then(function (d) { P.busy = false; P.text = d.text; P.folder = d.folder; P.show = false; redraw(); },
      function (e) { P.busy = false; P.error = e.message; redraw(); });
  }
  function copyPack() {
    FF.bridge.request('copyPack').then(function () { P.copied = true; FF.toast('ok', 'Copied. Paste it into Claude.'); redraw(); }, function (e) { FF.toast('error', e.message); });
  }
  FF.on('progress', function (t) { P.step = t; redraw(); });
  function redraw() { if (FF.route().name === 'helper') FF.emit('state'); }

  function packCard() {
    var note = P.error ? h('div', { class: 'banner err' }, FF.icon('alert'), h('div', { class: 'grow' }, P.error)) : null;
    var acts = h('div', { class: 'row-actions' },
      ui.button(P.busy ? 'Getting…' : P.text ? 'Get my data again' : 'Get my data', getPack, { primary: !P.text, disabled: P.busy, icon: 'refresh' }),
      ui.button(P.copied ? 'Copied' : 'Copy for Claude', copyPack, { primary: !!P.text, disabled: !P.text || P.busy, icon: 'copy' }),
      ui.espnButton(),
      ui.button('Open Claude', function () { FF.bridge.send('openLink', { url: 'https://claude.ai/new' }); }, { icon: 'external' }),
      P.text ? ui.button(P.show ? 'Hide text' : 'Show text', function () { P.show = !P.show; redraw(); }) : null);
    var status = P.busy ? h('div', { class: 'muted' }, P.step) : P.text ? h('div', { class: 'muted' }, 'Ready: ' + P.text.length.toLocaleString() + ' characters. A copy is saved in ' + P.folder + '.') :
      h('div', { class: 'muted' }, 'Collects your roster, opponent, free agents, weather and news into one text. Nothing is sent anywhere: you paste it into Claude yourself.');
    return ui.card('Ask Claude', h('div', { class: 'grid' }, status, note, acts,
      P.show && P.text ? h('pre', { style: { margin: 0, padding: '12px', maxHeight: '320px', overflow: 'auto', background: 'var(--bg)', border: '1px solid var(--border)', borderRadius: '6px', whiteSpace: 'pre-wrap', fontSize: '12px' } }, P.text) : null));
  }

  // ---- apply Claude's reply: the host reads the LINEUP BLOCK, shows what would change, and only sends to ESPN after Confirm
  var A = { text: '', swaps: null, want: null, error: null, busy: false, done: false };
  function checkReply() {
    if (!A.text.trim()) { A.error = 'Paste Claude\'s reply into the box first.'; redraw(); return; }
    A.busy = true; A.error = null; A.swaps = null; A.done = false; redraw();
    FF.bridge.request('previewLineup', { text: A.text }).then(function (d) { A.busy = false; A.swaps = d.swaps; A.want = d.want; redraw(); },
      function (e) { A.busy = false; A.error = e.message; redraw(); });
  }
  function applyReply() {
    A.busy = true; A.error = null; redraw();
    FF.bridge.request('setLineup', { want: A.want }).then(function () { A.busy = false; A.swaps = null; A.want = null; A.text = ''; A.done = true; FF.toast('ok', 'Lineup changed on ESPN and checked against ESPN\'s own roster.'); redraw(); },
      function (e) { A.busy = false; A.error = e.message; redraw(); });
  }
  function applyCard() {
    var ta = h('textarea', { class: 'paste', placeholder: 'Paste Claude\'s whole reply here. It must end with the LINEUP BLOCK.', value: A.text, oninput: function (e) { A.text = e.target.value; A.swaps = null; A.done = false; } });
    var list = A.swaps == null ? null : A.swaps.length === 0 ? h('div', { class: 'muted' }, 'Your lineup already matches Claude\'s. Nothing to change.')
      : h('div', null, A.swaps.map(function (s) { return h('div', { style: { padding: '5px 0' } }, (s.to === 'BENCH' ? 'Bench ' : 'Start ') + s.name, h('span', { class: 'faint' }, s.to === 'BENCH' ? ' (from ' + s.from + ')' : ' at ' + s.to + ' (from ' + s.from + ')')); }));
    return ui.card('Apply Claude\'s lineup', h('div', { class: 'grid' },
      h('div', { class: 'muted' }, 'Paste Claude\'s reply, check what would change, then confirm. Only the LINEUP BLOCK at the end is read. Nothing is sent to ESPN until you click Apply.'),
      ta,
      A.error ? h('div', { class: 'banner err' }, FF.icon('alert'), h('div', { class: 'grow' }, A.error)) : null,
      A.done ? h('div', { class: 'good' }, 'Done: ESPN now shows the new lineup.') : null,
      list,
      h('div', { class: 'row-actions' }, ui.button(A.busy && !A.swaps ? 'Checking…' : 'Check changes', checkReply, { disabled: A.busy }),
        A.swaps && A.swaps.length ? ui.button(A.busy ? 'Sending to ESPN…' : 'Apply to ESPN', applyReply, { primary: true, disabled: A.busy }) : null)));
  }

  FF.pages.helper = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('Lineup Helper'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      CUR = snap;
      var a = analyse(snap);
      var issues = a.items.length ? h('div', null, a.items.map(function (i) {
        return h('div', { style: { display: 'flex', gap: '10px', padding: '9px 0', borderTop: '1px solid var(--border)' } },
          h('span', { class: i.level === 'bad' ? 'bad' : i.level === 'warn' ? 'warn' : 'good', style: { marginTop: '2px' } }, FF.icon(i.level === 'good' ? 'right' : 'alert')),
          h('div', { style: { flex: 1 } }, h('div', null, i.text), i.why && i.why.length ? h('div', { class: 'why' }, i.why.map(function (t) { return h('div', null, t); })) : null, i.swap ? h('div', { style: { marginTop: '8px' } }, swapControl(i.swap)) : i.locked ? h('div', { class: 'faint', style: { marginTop: '4px' } }, 'One of these games has already started, so ESPN will not allow this change.') : null));
      })) : ui.empty('No problems found', 'No byes, injuries or better bench options in your starting lineup.');
      return h('div', { class: 'page' }, ui.pageHead('Lineup Helper', snap.league.name + ' · Week ' + snap.league.week), ui.errorBanner(st, true),
        h('div', { class: 'grid' }, packCard(), applyCard(), bestCard(snap), ui.card('Weak spots', issues, h('span', { class: 'faint' }, 'Based on ESPN projections')), faCard(snap), rangeCard(snap),
          h('div', { class: 'grid cols-2', style: { alignItems: 'start' } }, posTable(snap), matchupTable(snap)), groups(a)));
    }
  };
})();

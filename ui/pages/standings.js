// Standings: every team, sortable by any column, own team highlighted.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;
  var sort = { key: 'rank', dir: 1 };

  var COLS = [
    { key: 'rank', label: '#', num: true, val: function (t) { return t.rank; }, show: function (t) { return t.rank; } },
    { key: 'name', label: 'Team', val: function (t) { return t.name.toLowerCase(); } },
    { key: 'record', label: 'Record', num: true, val: function (t) { return t.pct; }, show: function (t) { return F.record(t); } },
    { key: 'pct', label: 'Win %', num: true, val: function (t) { return t.pct; }, show: function (t) { return t.pct == null ? F.dash : t.pct.toFixed(3).replace(/^0/, ''); } },
    { key: 'pf', label: 'PF', num: true, val: function (t) { return t.pf; }, show: function (t) { return F.pts(t.pf); } },
    { key: 'pa', label: 'PA', num: true, val: function (t) { return t.pa; }, show: function (t) { return F.pts(t.pa); } },
    { key: 'diff', label: 'Diff', num: true, val: function (t) { return t.pf - t.pa; }, show: function (t) { var d = t.pf - t.pa; return (d > 0 ? '+' : '') + d.toFixed(1); } },
    { key: 'streak', label: 'Streak', num: true, val: function (t) { return t.streak ? (t.streak.charAt(0) === 'W' ? 1 : -1) * parseInt(t.streak.slice(1), 10) : 0; }, show: function (t) { return t.streak || F.dash; } }
  ];

  // Power rankings: 50% average score over the last 3 finished weeks, 30% this week's projected starters, 20% win percentage.
  // Each part is scaled 0 to 100 across the league, so the order says who is strongest right now, not who has won most.
  var view = 'standings';
  function power(snap) {
    var wk = snap.league.week, last = {}, n = {};
    (snap.schedule || []).forEach(function (g) {
      if (g.week >= wk || !g.winner || g.winner === 'UNDECIDED') return;
      [g.home, g.away].forEach(function (s) { if (!s) return; (last[s.teamId] = last[s.teamId] || []).push([g.week, s.points]); });
    });
    var rows = snap.teams.map(function (t) {
      var l = (last[t.id] || []).sort(function (a, b) { return b[0] - a[0]; }).slice(0, 3), avg = l.length ? l.reduce(function (s, x) { return s + x[1]; }, 0) / l.length : null;
      var ros = (snap.rosters && snap.rosters[t.id]) || [], proj = ros.filter(function (p) { return p.slot !== 'BENCH' && p.slot !== 'IR' && !p.bye; }).reduce(function (s, p) { return s + (p.projected || 0); }, 0);
      return { t: t, avg: avg, proj: proj || null };
    });
    function scale(key) {
      var v = rows.map(function (r) { return r[key]; }).filter(function (x) { return x != null; });
      var lo = Math.min.apply(null, v), hi = Math.max.apply(null, v);
      rows.forEach(function (r) { r[key + 'S'] = r[key] == null ? null : hi === lo ? 50 : (r[key] - lo) / (hi - lo) * 100; });
    }
    scale('avg'); scale('proj');
    rows.forEach(function (r) {
      var parts = [[r.avgS, 0.5], [r.projS, 0.3], [(r.t.pct || 0) * 100, 0.2]].filter(function (x) { return x[0] != null; });
      var w = parts.reduce(function (s, x) { return s + x[1]; }, 0);
      r.score = parts.reduce(function (s, x) { return s + x[0] * x[1]; }, 0) / (w || 1);
    });
    rows.sort(function (a, b) { return b.score - a.score; });
    rows.forEach(function (r, i) { r.pr = i + 1; });
    return rows;
  }
  function powerTable(snap) {
    var rows = power(snap);
    return h('table', { class: 'tbl' }, h('thead', null, h('tr', null, ['#', 'Team', 'Last 3 avg', 'Projected', 'Record', 'Standings rank'].map(function (x, i) { return h('th', { class: i > 1 ? 'num' : '' }, x); }))),
      h('tbody', null, rows.map(function (r) {
        var t = r.t, mv = t.rank - r.pr;
        return h('tr', { class: (t.id === snap.myTeamId ? 'me ' : '') + 'link', onclick: function () { FF.go('#/rosters/' + t.id); } },
          h('td', { class: 'num' }, r.pr), h('td', null, ui.who(ui.teamLogo(t, 28), t.name, t.owner || null)),
          h('td', { class: 'num' }, r.avg == null ? F.dash : F.pts(r.avg)), h('td', { class: 'num' }, r.proj == null ? F.dash : F.pts(r.proj)), h('td', { class: 'num' }, F.record(t)),
          h('td', { class: 'num ' + (mv > 0 ? 'good' : mv < 0 ? 'bad' : 'muted'), title: mv > 0 ? 'Ranks better than the standings show' : mv < 0 ? 'Ranks worse than the standings show' : 'Matches the standings' }, '#' + t.rank + (mv ? (mv > 0 ? ' ▲' : ' ▼') + Math.abs(mv) : '')));
      })));
  }

  FF.pages.standings = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('Standings'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      var col = COLS.filter(function (c) { return c.key === sort.key; })[0] || COLS[0];
      var rows = snap.teams.slice().sort(function (a, b) {
        var x = col.val(a), y = col.val(b);
        var r = x < y ? -1 : x > y ? 1 : a.rank - b.rank;
        return r * sort.dir;
      });
      function head(c) {
        var on = sort.key === c.key;
        return h('th', { class: (c.num ? 'num ' : '') + 'sortable', onclick: function () {
          if (sort.key === c.key) sort.dir = -sort.dir; else { sort.key = c.key; sort.dir = (c.key === 'rank' || c.key === 'name') ? 1 : -1; }
          FF.emit('state');
        } }, c.label, on ? (sort.dir === 1 ? ' ▲' : ' ▼') : '');
      }
      var tbl = h('table', { class: 'tbl' }, h('thead', null, h('tr', null, COLS.map(head))),
        h('tbody', null, rows.map(function (t) {
          return h('tr', { class: (t.id === snap.myTeamId ? 'me ' : '') + 'link', title: 'See lineup and bench', onclick: function () { FF.go('#/rosters/' + t.id); } }, COLS.map(function (c) {
            if (c.key === 'name') return h('td', null, ui.who(ui.teamLogo(t, 28), t.name, t.owner || null));
            return h('td', { class: 'num' }, c.show(t));
          }));
        })));
      var seg = h('div', { class: 'seg' }, [['standings', 'Standings'], ['power', 'Power rankings']].map(function (m) {
        return h('button', { type: 'button', class: view === m[0] ? 'on' : '', onclick: function () { view = m[0]; FF.emit('state'); } }, m[1]);
      }));
      return h('div', { class: 'page' }, ui.pageHead('Standings', snap.league.name + ' · Week ' + snap.league.week, seg),
        ui.errorBanner(st, true), ui.card(null, h('div', { class: 'tbl-wrap' }, view === 'power' ? powerTable(snap) : tbl), null, true),
        view === 'power' ? h('p', { class: 'faint', style: { marginTop: '12px' } }, 'Power score: 50% average of the last 3 finished weeks, 30% this week\'s projected starters, 20% win percentage. The arrow shows places gained or lost against the standings.') : null);
    }
  };
})();

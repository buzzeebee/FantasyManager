// Schedule: your season week by week, plus every matchup in any chosen week. Scores are actual results only.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;
  var picked = null; // week chosen in the league view

  function played(m) { return m.winner && m.winner !== 'UNDECIDED'; }
  function side(m, mine) { return m.home.teamId === mine ? m.home : m.away; }
  function other(m, mine) { return m.home.teamId === mine ? m.away : m.home; }

  function mySeason(snap) {
    var me = snap.myTeamId, cur = snap.league.week;
    var games = snap.schedule.filter(function (m) { return m.home.teamId === me || m.away.teamId === me; }).sort(function (a, b) { return a.week - b.week; });
    var tbl = h('table', { class: 'tbl' },
      h('thead', null, h('tr', null, h('th', { class: 'num' }, 'Week'), h('th', null, 'Opponent'), h('th', { class: 'num' }, 'Result'), h('th', { class: 'num' }, 'Score'))),
      h('tbody', null, games.map(function (m) {
        var o = ui.team(other(m, me).teamId), isNow = m.week === cur;
        var res = F.dash, cls = 'muted';
        if (played(m)) { var won = (m.winner === 'HOME') === (m.home.teamId === me); res = m.winner === 'TIE' ? 'T' : won ? 'W' : 'L'; cls = won ? 'good' : 'bad'; }
        var sc = played(m) ? F.pts(side(m, me).points) + ' – ' + F.pts(other(m, me).points) : (isNow ? 'This week' : 'Upcoming');
        return h('tr', { class: (isNow ? 'me ' : '') + 'link', onclick: function () { picked = m.week; FF.emit('state'); } },
          h('td', { class: 'num' }, m.week), h('td', null, o ? ui.who(ui.teamLogo(o, 26), o.name) : '?'),
          h('td', { class: 'num ' + cls }, res), h('td', { class: 'num' }, sc));
      })));
    return ui.card('My schedule', h('div', { class: 'tbl-wrap' }, tbl), null, true);
  }

  function leagueWeek(snap, week) {
    var finalW = snap.league.finalWeek || 17;
    var games = snap.schedule.filter(function (m) { return m.week === week; });
    function step(d) { return h('button', { class: 'iconbtn', 'aria-label': d < 0 ? 'Previous week' : 'Next week', disabled: (week + d < 1 || week + d > finalW) || null,
      onclick: function () { picked = week + d; FF.emit('state'); } }, FF.icon(d < 0 ? 'left' : 'right')); }
    var nav = h('div', { class: 'row-actions' }, step(-1), h('span', { style: { minWidth: '60px', textAlign: 'center', fontWeight: 600 } }, 'Week ' + week), step(1));
    var body = !games.length ? ui.empty('No matchups', 'ESPN lists no games for week ' + week + '.') :
      h('div', null, games.map(function (m) {
        var a = ui.team(m.home.teamId), b = ui.team(m.away.teamId), done = played(m);
        function cell(t, pts, win) {
          return h('div', { style: { display: 'flex', alignItems: 'center', gap: '10px', flex: 1, minWidth: 0, justifyContent: 'space-between', opacity: done && !win ? 0.6 : 1 } },
            ui.who(ui.teamLogo(t, 28), t ? t.name : '?', t ? F.record(t) : null), h('span', { class: 'num', style: { fontWeight: 600 } }, done ? F.pts(pts) : ''));
        }
        var mine = m.home.teamId === snap.myTeamId || m.away.teamId === snap.myTeamId;
        return h('div', { style: { display: 'flex', alignItems: 'center', gap: '16px', padding: '12px 16px', borderTop: '1px solid var(--border)', background: mine ? 'var(--accent-weak)' : '' } },
          cell(a, m.home.points, m.winner === 'HOME'), h('span', { class: 'faint' }, done ? 'final' : 'vs'), cell(b, m.away.points, m.winner === 'AWAY'));
      }));
    return ui.card('League matchups', body, nav, true);
  }

  FF.pages.schedule = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('Schedule'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      var week = picked || snap.league.week;
      return h('div', { class: 'page' }, ui.pageHead('Schedule', snap.league.name + ' · Week ' + snap.league.week + ' of ' + snap.league.finalWeek), ui.errorBanner(st, true),
        h('div', { class: 'grid cols-2', style: { alignItems: 'start' } }, mySeason(snap), leagueWeek(snap, week)));
    }
  };
})();

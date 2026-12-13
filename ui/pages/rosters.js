// Rosters: every team's starting lineup, bench and injured reserve. Pick a team on the left.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;

  FF.pages.rosters = {
    render: function (state, route) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('Rosters'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      var teams = snap.teams.slice().sort(function (a, b) { return a.rank - b.rank; });
      var id = Number(route.param) || snap.myTeamId;
      var team = ui.team(id) || teams[0];
      var all = ui.sortRoster((snap.rosters && snap.rosters[team.id]) || []);
      var starters = all.filter(function (p) { return p.slot !== 'BENCH' && p.slot !== 'IR'; });
      var bench = all.filter(function (p) { return p.slot === 'BENCH'; });
      var ir = all.filter(function (p) { return p.slot === 'IR'; });
      var sum = 0, any = false;
      starters.forEach(function (p) { if (!p.bye && p.projected != null) { any = true; sum += p.projected; } });

      var list = h('nav', { class: 'card', style: { padding: '6px' } }, teams.map(function (t) {
        var on = t.id === team.id;
        return h('a', { href: '#/rosters/' + t.id, style: { display: 'flex', alignItems: 'center', gap: '10px', padding: '10px', borderRadius: '6px', textDecoration: 'none', color: on ? 'var(--accent-hi)' : 'var(--text)', background: on ? 'var(--accent-weak)' : '' } },
          ui.teamLogo(t, 30), h('div', { style: { minWidth: 0, flex: 1 } }, h('div', { style: { fontWeight: 500, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' } }, t.name + (t.id === snap.myTeamId ? ' (you)' : '')),
            h('div', { class: 'faint' }, F.record(t) + ' · #' + t.rank)));
      }));

      var head = h('div', { style: { display: 'flex', alignItems: 'flex-end', gap: '36px', flexWrap: 'wrap', marginBottom: '16px' } },
        h('h2', { style: { fontSize: '20px', fontWeight: 600, lineHeight: '1.1' } }, team.name),
        h('div', { class: 'stat' }, h('div', { class: 'v' }, F.record(team)), h('div', { class: 'l' }, 'Record')),
        h('div', { class: 'stat' }, h('div', { class: 'v' }, any ? F.pts(sum) : F.dash), h('div', { class: 'l' }, 'Starters projected, week ' + snap.league.week)),
        team.owner && team.owner !== 'username username' ? h('div', { class: 'stat' }, h('div', { class: 'v', style: { fontSize: '16px' } }, team.owner), h('div', { class: 'l' }, 'Owner')) : null);

      var body = !all.length ? ui.card(null, ui.empty('No players found', 'ESPN returned no roster for this team.')) :
        h('div', { class: 'grid' }, ui.rosterGroup('Starters', starters), ui.rosterGroup('Bench', bench), ir.length ? ui.rosterGroup('Injured reserve', ir) : null);

      return h('div', { class: 'page' }, ui.pageHead('Rosters', snap.league.name + ' · Week ' + snap.league.week), ui.errorBanner(st, true), head,
        h('div', { class: 'grid', style: { gridTemplateColumns: 'minmax(180px, 220px) minmax(0, 1fr)', alignItems: 'start' } }, list, body));
    }
  };
})();

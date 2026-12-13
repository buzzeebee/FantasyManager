// Home: team header, next matchup, standings preview, roster preview, latest NFL news.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;

  function starters(roster) { return roster.filter(function (p) { return p.slot !== 'BENCH' && p.slot !== 'IR'; }); }
  // Sum of projections; null when no starter has one (never shown as 0).
  function projTotal(roster) {
    var any = false, sum = 0;
    starters(roster).forEach(function (p) { if (p.projected != null) { any = true; sum += p.projected; } });
    return any ? sum : null;
  }
  function stat(value, label) { return h('div', { class: 'stat' }, h('div', { class: 'v' }, value), h('div', { class: 'l' }, label)); }
  function ago(ms) { return ms ? F.ago(ms) : ''; }

  function header(snap, me) {
    var rec = F.record(me);
    return h('div', { class: 'card' }, h('div', { class: 'card-b home-head' },
      ui.teamLogo(me, 56),
      h('div', { class: 'hh-name' }, h('h1', null, me.name),
        h('div', { class: 'muted' }, snap.league.name + ' · Week ' + snap.league.week + ' of ' + snap.league.finalWeek)),
      h('div', { class: 'stats sep' }, stat('#' + me.rank, 'Rank of ' + snap.league.size), stat(rec, 'Record'), stat(F.pts(me.pf), 'Points for'), stat(F.pts(me.pa), 'Points against'))));
  }
  // Sum of actual points of the starters; null until ESPN reports any (never shown as 0).
  function actualTotal(roster) {
    var any = false, sum = 0;
    starters(roster).forEach(function (p) { if (p.actual != null) { any = true; sum += p.actual; } });
    return any ? sum : null;
  }
  function matchup(snap, me) {
    var opp = ui.team(snap.opponentTeamId);
    if (!opp) return ui.card('Week ' + snap.league.week + ' matchup', ui.empty('No matchup this week', 'ESPN lists no opponent for your team.'));
    var mine = projTotal(snap.roster), theirs = projTotal(snap.opponentRoster);
    var aMine = actualTotal(snap.roster), aTheirs = actualTotal(snap.opponentRoster);
    // Scores are "underway" once ESPN reports points (or a game with your starters is live); otherwise only projections show.
    var underway = (aMine != null && aMine > 0) || (aTheirs != null && aTheirs > 0) || FF.live.anyLive();
    var live = FF.live.anyLive();
    function side(t, proj, actual) {
      var big = underway && actual != null ? actual : proj;
      return h('div', { class: 'mu-side' },
        ui.teamLogo(t, 64), h('div', { class: 'mu-name' }, t.name), h('div', { class: 'muted' }, F.record(t)),
        h('div', { class: 'mu-score' + (underway && actual != null ? ' actual' : '') }, F.pts(big)),
        h('div', { class: 'mu-lbl' }, underway && actual != null ? (live ? 'Live score' : 'Points so far') : 'Projected'),
        underway && actual != null && proj != null ? h('div', { class: 'mu-sub' }, 'Projected ' + F.pts(proj)) : null);
    }
    var body = h('div', { class: 'mu-row' }, side(me, mine, aMine), h('div', { class: 'mu-vs' }, 'vs'), side(opp, theirs, aTheirs));
    var bar = null;
    if (mine != null && theirs != null && mine + theirs > 0) {
      var pct = Math.round(mine / (mine + theirs) * 100);
      bar = h('div', { class: 'mu-cmp', title: 'Share of combined projected points' },
        h('div', { class: 'mu-bar' }, h('i', { style: { width: pct + '%' } })),
        h('div', { class: 'mu-cmp-l' }, h('span', null, pct + '%'), h('span', { class: 'faint' }, 'Projected'), h('span', null, (100 - pct) + '%')));
    }
    var od = FF.odds && FF.odds.matchup(snap), odds = null;
    if (od) {
      var wp = Math.round(od.pct * 100);
      odds = h('div', { class: 'mu-odds', title: 'Estimate from ESPN projections, points scored so far and how much of each game is left. Not a guarantee.' },
        h('span', { class: 'mu-odds-v ' + (wp >= 60 ? 'good' : wp <= 40 ? 'bad' : '') }, (od.final ? (od.pct > 0.5 ? 'Won' : od.pct < 0.5 ? 'Lost' : 'Tied') : wp + '%')),
        h('span', { class: 'faint' }, od.final ? 'All games finished' : 'chance to win, estimated from projections'));
    }
    var note = mine == null || theirs == null ? h('div', { class: 'hint', style: { marginTop: '12px' } }, 'Projections are not available for every player yet.') : null;
    return ui.card('Week ' + snap.league.week + ' matchup', h('div', null, body, bar, odds, note), ui.linkTo('Schedule', '#/schedule'));
  }
  // Countdown to my next lineup lock (a player locks at his own kickoff) and what to fix before then.
  function lockCard(snap) {
    var info = FF.lockInfo && FF.lockInfo(snap);
    if (!info) return null;
    var count = h('span', { class: 'lk-big' }), now = Date.now();
    function tick() {
      if (!count.isConnected && count.__seen) { clearInterval(count.__t); return; }
      count.__seen = true;
      if (info.next) count.textContent = FF.fmtLeft(info.next.at - Date.now());
    }
    var near = info.next && info.next.at - now < 3600000, warn = info.problems.length > 0;
    var head = info.next
      ? h('div', null, h('div', { class: 'lk-row' }, count, h('span', { class: 'muted' }, 'until the next lineup lock')),
          h('div', { class: 'muted', style: { marginTop: '4px' } }, new Date(info.next.at).toLocaleString([], { weekday: 'short', hour: 'numeric', minute: '2-digit' }) + ': ' +
            info.next.names.slice(0, 3).join(', ') + (info.next.names.length > 3 ? ' and ' + (info.next.names.length - 3) + ' more' : '')))
      : h('div', { class: 'muted' }, 'No more kickoffs for your starters this week.');
    var fix = warn
      ? h('div', { style: { marginTop: '12px' } }, h('div', { class: 'lk-h' }, near ? 'Fix now, it locks within the hour' : 'Fix before it locks'),
          info.problems.slice(0, 5).map(function (x) { return h('div', { class: 'lk-p' }, h('span', { class: x.p.bye || /OUT|RESERVE|SUSPEN/i.test(x.p.injury || '') ? 'bad' : 'warn' }, FF.icon('alert')), h('span', null, x.p.name + ' (' + x.p.pos + ', ' + x.p.slot + ') ' + x.why)); }))
      : h('div', { class: 'good', style: { marginTop: '12px' } }, 'No lineup problems found.');
    var later = info.groups.length > 1
      ? h('div', { class: 'faint', style: { marginTop: '10px' } }, 'Then: ' + info.groups.slice(1, 4).map(function (g) {
          return new Date(g.at).toLocaleString([], { weekday: 'short', hour: 'numeric', minute: '2-digit' }) + ' (' + g.count + ')';
        }).join(', '))
      : null;
    tick(); count.__t = setInterval(tick, 1000);
    return ui.card('Lineup lock', h('div', null, head, fix, later), ui.linkTo('Lineup Helper', '#/helper'));
  }
  function standingsPreview(snap, me) {
    var rows = snap.teams.slice().sort(function (a, b) { return a.rank - b.rank; }).slice(0, 6);
    var tbl = h('table', { class: 'tbl fixed' },
      h('thead', null, h('tr', null, h('th', { class: 'num', style: { width: '36px' } }, '#'), h('th', null, 'Team'), h('th', { class: 'num', style: { width: '64px' } }, 'Record'), h('th', { class: 'num', style: { width: '72px' } }, 'PF'))),
      h('tbody', null, rows.map(function (t) {
        var you = t.id === me.id;
        return h('tr', { class: 'link' + (you ? ' me' : ''), onclick: function () { FF.go('#/standings'); } }, h('td', { class: 'num' }, t.rank),
          h('td', null, ui.who(ui.teamLogo(t, 26), t.name, null, null, you ? h('span', { class: 'pill you' }, 'You') : null)), h('td', { class: 'num' }, F.record(t)), h('td', { class: 'num' }, F.pts(t.pf)));
      })));
    return ui.card('Standings', h('div', { class: 'tbl-wrap' }, tbl), ui.linkTo('All teams', '#/standings'), true);
  }
  function rosterPreview(snap) {
    var rows = ui.sortRoster(starters(snap.roster));
    if (!rows.length) return ui.card('Starting lineup', ui.empty('No starters set'), null);
    var tbl = h('table', { class: 'tbl fixed' },
      h('thead', null, h('tr', null, h('th', { style: { width: '56px' } }, 'Slot'), h('th', null, 'Player'), h('th', { style: { width: '72px' } }, 'Opp'), h('th', { class: 'num', style: { width: '64px' } }, 'Proj'), h('th', { class: 'num', style: { width: '64px' } }, 'Actual'))),
      h('tbody', null, rows.map(function (p) {
        var opp = p.bye ? 'BYE' : p.opp ? (p.opp.home ? 'vs ' : '@ ') + p.opp.abbr : F.dash;
        return h('tr', { class: 'link', onclick: function () { FF.go('#/player/' + p.id); } },
          h('td', { class: 'muted' }, p.slot),
          h('td', null, ui.who(ui.avatar(p.headshot, p.name, { size: 36 }), p.name, p.pos + ' · ' + p.team, null, ui.injury(p))),
          h('td', { class: 'muted' }, opp), h('td', { class: 'num muted' }, F.pts(p.bye ? null : p.projected)),
          h('td', { class: 'num strong' }, F.pts(p.bye ? null : p.actual)));
      })));
    return ui.card('Starting lineup', h('div', { class: 'tbl-wrap' }, tbl), ui.linkTo('My Team', '#/team'), true);
  }
  // Which of my players (any slot) a headline names. Full name only: last names alone gave false matches (two different Sanders).
  function relevantPlayer(title, roster) {
    var t = String(title || '').toLowerCase();
    for (var i = 0; i < roster.length; i++) { var name = String(roster[i].name || '').toLowerCase(); if (name && t.indexOf(name) >= 0) return roster[i].name; }
    return null;
  }
  function newsCard(snap) {
    var roster = snap.roster || [];
    var items = (snap.news || []).map(function (n, i) { return { n: n, i: i, who: relevantPlayer(n.title, roster) }; });
    // Stories about my own players first; each group keeps its newest-first order.
    items.sort(function (a, b) { return (b.who ? 1 : 0) - (a.who ? 1 : 0) || a.i - b.i; });
    var body = !items.length ? ui.empty('No headlines right now', 'The news feeds did not respond. Refresh to try again.') :
      h('div', null, items.slice(0, 6).map(function (it) {
        var n = it.n;
        var meta = [n.source, ago(n.time)].filter(Boolean).join(' · ');
        var row = h('div', { class: 'news' + (n.link ? ' link' : '') },
          n.image ? ui.avatar(n.image, n.title, { square: true, size: 64 }) : h('span', { class: 'news-ph' }),
          h('div', { class: 'news-t' }, h('div', { class: 'news-h' }, n.title),
            h('div', { class: 'news-m' }, it.who ? h('span', { class: 'mine' }, 'Your roster · ' + it.who) : null, it.who && meta ? ' · ' : null, meta)));
        if (n.link) row.addEventListener('click', function () { FF.bridge.send('openLink', { url: n.link }); });
        return row;
      }));
    return ui.card('Latest NFL news', body, null, true);
  }
  FF.pages.home = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) {
        return h('div', { class: 'page' }, ui.pageHead('Home'), ui.errorBanner(st, false),
          st.error ? null : ui.card(null, ui.loading(6)));
      }
      var me = ui.team(snap.myTeamId);
      if (!me) return h('div', { class: 'page' }, ui.pageHead('Home'), ui.errorBanner(st, true), ui.card(null, ui.empty('Could not find your team', 'Check the team address in Settings.')));
      return h('div', { class: 'page' }, ui.errorBanner(st, true), header(snap, me),
        h('div', { class: 'grid cols-main', style: { marginTop: '16px' } },
          h('div', { class: 'grid', style: { alignContent: 'start' } }, matchup(snap, me), lockCard(snap), rosterPreview(snap)),
          h('div', { class: 'grid', style: { alignContent: 'start' } }, standingsPreview(snap, me), newsCard(snap))));
    }
  };
})();

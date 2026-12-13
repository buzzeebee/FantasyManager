// Player Details: profile, ownership, ranks, outlook, weekly points chart, game log, upcoming opponents.
// Everything comes from ESPN. Anything ESPN did not send is left out, not filled in.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;
  FF.playerCache = FF.playerCache || {};
  var cards = {};        // id -> { state: 'loading' | 'ok' | 'error', log, player, error }

  var COLS = {
    QB: [['passCmp', 'Cmp'], ['passAtt', 'Att'], ['passYds', 'Pass yds'], ['passTd', 'Pass TD'], ['int', 'INT'], ['rushYds', 'Rush yds']],
    RB: [['rushAtt', 'Car'], ['rushYds', 'Rush yds'], ['rushTd', 'Rush TD'], ['tgt', 'Tgt'], ['rec', 'Rec'], ['recYds', 'Rec yds'], ['recTd', 'Rec TD']],
    WR: [['tgt', 'Tgt'], ['rec', 'Rec'], ['recYds', 'Rec yds'], ['recTd', 'Rec TD'], ['rushYds', 'Rush yds']],
    TE: [['tgt', 'Tgt'], ['rec', 'Rec'], ['recYds', 'Rec yds'], ['recTd', 'Rec TD']]
  };

  function findLocal(id, snap) {
    var all = (snap.roster || []).concat(snap.opponentRoster || []);
    for (var i = 0; i < all.length; i++) if (String(all[i].id) === String(id)) return all[i];
    return FF.playerCache[id] || null;
  }

  function fetchCard(id) {
    if (cards[id]) return;
    cards[id] = { state: 'loading' };
    FF.bridge.request('playerCard', { id: Number(id) }).then(function (c) {
      cards[id] = { state: 'ok', player: c && c.player, log: (c && c.log) || [], news: (c && c.news) || [] };
      if (c && c.player) FF.playerCache[id] = c.player;
      redraw(id);
    }, function (e) { cards[id] = { state: 'error', error: e.message }; redraw(id); });
  }
  function redraw(id) { var r = FF.route(); if (r.name === 'player' && String(r.param) === String(id)) FF.emit('state'); }

  function svg(tag, attrs) {
    var el = document.createElementNS('http://www.w3.org/2000/svg', tag);
    Object.keys(attrs || {}).forEach(function (k) { el.setAttribute(k, attrs[k]); });
    for (var i = 2; i < arguments.length; i++) if (arguments[i] != null) el.appendChild(typeof arguments[i] === 'string' ? document.createTextNode(arguments[i]) : arguments[i]);
    return el;
  }

  // Bars = actual points for each week of the current season. Played weeks only; byes/no-game weeks are left empty.
  function chart(log, season, week) {
    var rows = log.filter(function (e) { return e.season === season && e.week < week + 1 && e.played; });
    if (rows.length < 2) return ui.empty('Not enough games yet', 'The chart needs at least two games this season.');
    var W = 640, H = 200, L = 34, B = 24, T = 12, n = Math.max.apply(null, rows.map(function (e) { return e.week; }));
    var max = Math.max.apply(null, rows.map(function (e) { return e.points; }).concat([10]));
    max = Math.ceil(max / 5) * 5;
    var bw = (W - L) / n, avg = rows.reduce(function (s, e) { return s + e.points; }, 0) / rows.length;
    var y = function (v) { return T + (H - T - B) * (1 - v / max); };
    var s = svg('svg', { viewBox: '0 0 ' + W + ' ' + H, width: '100%', role: 'img', 'aria-label': 'Points by week' });
    [0, max / 2, max].forEach(function (v) {
      s.appendChild(svg('line', { x1: L, x2: W, y1: y(v), y2: y(v), stroke: 'var(--border)', 'stroke-width': 1 }));
      s.appendChild(svg('text', { x: L - 6, y: y(v) + 4, 'text-anchor': 'end', fill: 'var(--faint)', 'font-size': 10 }, String(Math.round(v))));
    });
    rows.forEach(function (e) {
      var x = L + (e.week - 1) * bw + bw * 0.18, w = bw * 0.64, top = y(Math.max(e.points, 0));
      var bar = svg('rect', { x: x, y: top, width: w, height: Math.max(1, y(0) - top), rx: 2, fill: 'var(--accent)', opacity: 0.85 });
      bar.appendChild(svg('title', {}, 'Week ' + e.week + ': ' + F.pts(e.points) + ' pts'));
      s.appendChild(bar);
    });
    for (var wk = 1; wk <= n; wk++) s.appendChild(svg('text', { x: L + (wk - 0.5) * bw, y: H - 6, 'text-anchor': 'middle', fill: 'var(--faint)', 'font-size': 10 }, String(wk)));
    s.appendChild(svg('line', { x1: L, x2: W, y1: y(avg), y2: y(avg), stroke: 'var(--muted)', 'stroke-width': 1, 'stroke-dasharray': '4 4' }));
    return h('div', null, s, h('div', { class: 'hint' }, 'Bars show actual points per week. Dashed line is the season average (' + F.pts(avg) + ').'));
  }

  function gameLog(log, pos, season) {
    var rows = log.filter(function (e) { return e.season === season; });
    if (!rows.length) return ui.empty('No games found', 'ESPN has no game log for ' + season + '.');
    var cols = (COLS[pos] || []).filter(function (c) { return rows.some(function (e) { return e.stats && e.stats[c[0]] != null; }); });
    var tbl = h('table', { class: 'tbl' },
      h('thead', null, h('tr', null, h('th', { class: 'num' }, 'Week'), cols.map(function (c) { return h('th', { class: 'num' }, c[1]); }), h('th', { class: 'num' }, 'Points'))),
      h('tbody', null, rows.map(function (e) {
        if (!e.played) return h('tr', null, h('td', { class: 'num' }, e.week), h('td', { class: 'faint', colSpan: cols.length + 1, style: { textAlign: 'right' } }, 'Did not play'));
        return h('tr', null, h('td', { class: 'num' }, e.week), cols.map(function (c) { var v = e.stats && e.stats[c[0]]; return h('td', { class: 'num muted' }, v == null ? F.dash : F.int(v)); }),
          h('td', { class: 'num', style: { fontWeight: 600 } }, F.pts(e.points)));
      })));
    return h('div', { class: 'tbl-wrap' }, tbl);
  }

  function upcoming(p, snap) {
    var pro = snap.proTeams && snap.proTeams[p.team];
    if (!pro) return ui.empty('No schedule', 'ESPN has no schedule for this team.');
    var games = (pro.games || []).filter(function (g) { return g.week >= snap.league.week; }).slice(0, 5);
    var list = games.map(function (g) { return h('tr', null, h('td', { class: 'num' }, g.week), h('td', null, (g.home ? 'vs ' : '@ ') + g.opp), h('td', { class: 'muted num' }, F.kickoff(g.date))); });
    if (pro.bye && pro.bye >= snap.league.week) list.push(h('tr', null, h('td', { class: 'num' }, pro.bye), h('td', null, 'BYE'), h('td', { class: 'muted num' }, F.dash)));
    list.sort(function (a, b) { return Number(a.firstChild.textContent) - Number(b.firstChild.textContent); });
    return h('div', { class: 'tbl-wrap' }, h('table', { class: 'tbl' }, h('thead', null, h('tr', null, h('th', { class: 'num' }, 'Week'), h('th', null, 'Opponent'), h('th', { class: 'num' }, 'Kickoff'))), h('tbody', null, list)));
  }

  function side(p, snap) {
    var t = p.onTeamId ? ui.team(p.onTeamId) : null;
    var avail = !p.onTeamId ? (p.status === 'WAIVERS' ? 'On waivers' : 'Free agent') : p.onTeamId === snap.myTeamId ? 'On your team' : t ? 'Rostered by ' + t.name : 'Rostered';
    var kvs = [['Rostered', F.pctPlain(p.owned)], ['Started', F.pctPlain(p.started)],
      ['Change this week', p.ownedChange == null ? F.dash : (p.ownedChange > 0 ? '+' : '') + p.ownedChange.toFixed(1) + '%'], ['Avg draft position', p.adp == null ? F.dash : p.adp.toFixed(1)]];
    var ranks = [['Position rank', p.posRank == null ? F.dash : p.pos + ' ' + p.posRank], ['Overall rank', p.overallRank == null ? F.dash : '#' + p.overallRank]];
    function kv(rows) { return h('div', { class: 'kv', style: { gridTemplateColumns: '1fr auto' } }, rows.map(function (r) { return [h('div', { class: 'k' }, r[0]), h('div', { class: 'num' }, r[1])]; })); }
    return h('div', { class: 'grid' },
      h('div', { class: 'card' }, h('div', { class: 'card-b', style: { display: 'flex', flexDirection: 'column', alignItems: 'center', gap: '8px', textAlign: 'center' } },
        ui.avatar(p.headshot, p.name, { size: 120 }), h('h1', { style: { fontSize: '18px', fontWeight: 600 } }, p.name),
        h('div', { class: 'muted' }, [p.pos, p.team, p.jersey ? '#' + p.jersey : ''].filter(Boolean).join(' · ')),
        h('div', { class: 'row-actions', style: { justifyContent: 'center' } }, ui.injury(p), h('span', { class: !p.onTeamId ? 'pill good' : 'pill' }, avail)))),
      ui.card('Ownership', kv(kvs)), ui.card('Ranks', kv(ranks)));
  }

  // ESPN's player updates (practice status, injuries, game notes). Newest first; each one opens to show the full note.
  var newsOpen = {};     // id -> panel open
  FF.openPlayerNews = function (id) { newsOpen[id] = true; };
  function seenKey(id) { return 'ff.pnews.' + id; }
  function latest(items) { return items.reduce(function (m, n) { return Math.max(m, n.time || 0); }, 0); }
  // Small bell by the Back link. A "!" shows while the newest update is one you have not opened yet.
  function newsBell(id, items) {
    if (!items.length) return null;
    var seen = 0; try { seen = Number(localStorage.getItem(seenKey(id))) || 0; } catch (e) { }
    var fresh = latest(items) > seen, open = !!newsOpen[id];
    if (open && fresh) { try { localStorage.setItem(seenKey(id), String(latest(items))); } catch (e) { } fresh = false; }
    var btn = h('button', { class: 'iconbtn pbell', title: 'More news', 'aria-label': 'More news', onclick: function () {
      newsOpen[id] = !open;
      if (newsOpen[id]) { try { localStorage.setItem(seenKey(id), String(latest(items))); } catch (e) { } }
      FF.emit('state');
    } }, FF.icon('bell'), fresh ? h('span', { class: 'badge' }, '!') : null);
    return h('div', { class: 'pbell-wrap' }, btn, open ? h('div', { class: 'pnews-pop' }, h('div', { class: 'pnews-title' }, 'More news'), newsList(items)) : null);
  }
  function newsList(items) {
    var rows = items.map(function (n, i) {
      var det = h('details', { class: 'pnews' }, h('summary', {}, h('span', { class: 'pnews-h' }, n.headline), n.time ? h('span', { class: 'muted pnews-t' }, F.ago(n.time)) : null));
      if (n.story) det.appendChild(h('p', { style: { lineHeight: 1.6, margin: '8px 0 0' } }, n.story));
      return det;
    });
    return h('div', { class: 'pnews-list' }, rows);
  }

  FF.pages.player = {
    render: function (state, route) {
      var st = state.status || {}, snap = state.snapshot;
      var cc = cards[route.param], news = cc && cc.state === 'ok' ? cc.news : [];
      var back = h('div', { class: 'pback' }, h('a', { href: '#/players', onclick: function (e) { e.preventDefault(); history.length > 1 ? history.back() : FF.go('#/players'); } }, FF.icon('left'), ' Back'), newsBell(route.param, news));
      if (!snap) return h('div', { class: 'page' }, back, ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      var id = route.param, c = cards[id];
      // The card has the richest profile; fields it leaves null (e.g. this week's projection) fall back to what the league data already knew.
      var local = findLocal(id, snap), p = local;
      if (c && c.player) { p = Object.assign({}, local || {}); Object.keys(c.player).forEach(function (k) { if (c.player[k] != null && c.player[k] !== '') p[k] = c.player[k]; }); }
      if (!c) fetchCard(id);
      if (!p) {
        return h('div', { class: 'page' }, back, c && c.state === 'error' ? ui.card(null, ui.empty('Could not load this player', c.error)) : ui.card(null, ui.loading(6)));
      }
      var log = c && c.state === 'ok' ? c.log : null, season = snap.league.season;
      var now = !p.bye && p.projected != null ? F.pts(p.projected) : null;
      var header = h('div', { class: 'stats', style: { marginBottom: '16px' } },
        h('div', { class: 'stat' }, h('div', { class: 'v' }, p.bye ? 'BYE' : p.opp ? (p.opp.home ? 'vs ' : '@ ') + p.opp.abbr : F.dash), h('div', { class: 'l' }, 'Week ' + snap.league.week + ' opponent')),
        now ? h('div', { class: 'stat' }, h('div', { class: 'v' }, now), h('div', { class: 'l' }, 'Projected this week')) : null,
        p.actual != null ? h('div', { class: 'stat' }, h('div', { class: 'v' }, F.pts(p.actual)), h('div', { class: 'l' }, 'Actual this week')) : null);

      var right = [header];
      if (p.outlook) right.push(ui.card('ESPN outlook', h('p', { style: { lineHeight: 1.6 } }, p.outlook)));
      right.push(ui.card('Points by week, ' + season, !log ? (c.state === 'error' ? ui.empty('History unavailable', c.error) : ui.loading(4)) : chart(log, season, snap.league.week)));
      right.push(ui.card('Game log, ' + season, !log ? ui.loading(4) : gameLog(log, p.pos, season), null, !!log));
      if (log && log.some(function (e) { return e.season === season - 1; })) right.push(ui.card('Game log, ' + (season - 1), gameLog(log, p.pos, season - 1), null, true));
      right.push(ui.card('Upcoming opponents', upcoming(p, snap), null, true));

      return h('div', { class: 'page' }, back, ui.errorBanner(st, true),
        h('div', { class: 'grid', style: { gridTemplateColumns: 'minmax(240px, 300px) minmax(0, 1fr)', alignItems: 'start' } }, side(p, snap), h('div', { class: 'grid' }, right)));
    }
  };
})();

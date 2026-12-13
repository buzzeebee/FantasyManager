// Players: top available players by position, and a search that finds any player in ESPN's pool (debounced).
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;
  var POS = ['All', 'QB', 'RB', 'WR', 'TE', 'K', 'D/ST'];
  var S = { pos: 'All', q: '', rows: null, error: null, busy: false, seq: 0, timer: null, sort: { key: null, dir: -1 } };   // sort.key null = ESPN's own order (most rostered first)
  var COLS = {
    name: { label: 'Player', text: true, val: function (p) { return String(p.name || '').toLowerCase(); } },
    opp: { label: 'Opponent', text: true, val: function (p) { return p.bye || !p.opp ? null : String(p.opp.abbr).toLowerCase(); } },
    proj: { label: 'Projected', val: function (p) { return p.bye ? null : p.projected; } },
    owned: { label: 'Rostered', val: function (p) { return p.owned; } },
    chg: { label: 'Change', val: function (p) { return p.ownedChange; } }
  };
  // Missing values (a bye, no projection) always sort last, whichever way the column goes.
  function sorted(rows) {
    var c = COLS[S.sort.key]; if (!c) return rows;
    return rows.map(function (p, i) { return { p: p, i: i, v: c.val(p) }; }).sort(function (a, b) {
      var an = a.v == null, bn = b.v == null; if (an || bn) return an && bn ? a.i - b.i : an ? 1 : -1;
      return (a.v < b.v ? -1 : a.v > b.v ? 1 : a.i - b.i) * S.sort.dir;
    }).map(function (x) { return x.p; });
  }
  function head(key, style, title) {
    var c = COLS[key], on = S.sort.key === key;
    return h('th', { class: (c.text ? '' : 'num ') + 'sortable', style: style, title: title || 'Click to sort', onclick: function () {
      if (on && S.sort.dir === (c.text ? -1 : 1)) S.sort = { key: null, dir: -1 };       // third click goes back to the default order
      else if (on) S.sort = { key: key, dir: -S.sort.dir };
      else S.sort = { key: key, dir: c.text ? 1 : -1 };
      FF.emit('state');
    } }, c.label, on ? (S.sort.dir === 1 ? ' ▲' : ' ▼') : '');
  }
  FF.playerCache = FF.playerCache || {}; // so Player Details can open a player that is not on your roster

  function load() {
    var mine = ++S.seq, q = S.q.trim();
    S.busy = true; S.error = null; redraw();
    var req = q ? FF.bridge.request('search', { q: q }) : FF.bridge.request('freeAgents', { pos: S.pos === 'All' ? '' : S.pos });
    req.then(function (rows) {
      if (mine !== S.seq) return; // a newer request replaced this one
      S.rows = rows || []; S.busy = false;
      S.rows.forEach(function (p) { FF.playerCache[p.id] = p; });
      redraw();
    }, function (e) { if (mine !== S.seq) return; S.error = e.message; S.rows = null; S.busy = false; redraw(); });
  }
  function redraw() { if (FF.route().name === 'players') FF.emit('state'); }

  function availability(p, snap) {
    if (!p.onTeamId) return h('span', { class: 'pill good' }, p.status === 'WAIVERS' ? 'Waivers' : 'Free agent');
    if (p.onTeamId === snap.myTeamId) return h('span', { class: 'pill' }, 'Your team');
    var t = ui.team(p.onTeamId); return h('span', { class: 'muted' }, t ? t.name : 'Rostered');
  }

  function table(rows, snap) {
    var tbl = h('table', { class: 'tbl', style: { tableLayout: 'fixed', minWidth: '760px' } },
      h('thead', null, h('tr', null, head('name', null), h('th', { style: { width: '80px' } }, 'Status'), head('opp', { width: '90px' }),
        head('proj', { width: '90px' }, 'ESPN projection for this week. Click to sort.'), head('owned', { width: '90px' }),
        head('chg', { width: '80px' }, 'Change in rostered % this week. Click to sort.'), h('th', { style: { width: '140px' } }, 'Availability'))),
      h('tbody', null, sorted(rows).map(function (p) {
        var opp = p.bye ? 'BYE' : p.opp ? (p.opp.home ? 'vs ' : '@ ') + p.opp.abbr : F.dash;
        var ch = p.ownedChange; var chText = ch == null ? F.dash : (ch > 0 ? '+' : '') + ch.toFixed(1) + '%';
        return h('tr', { class: 'link', onclick: function () { FF.go('#/player/' + p.id); } },
          h('td', null, ui.who(ui.avatar(p.headshot, p.name, { size: 40 }), p.name, [p.pos, p.team].filter(Boolean).join(' · '))),
          h('td', null, p.bye ? null : ui.injury(p)), h('td', { class: 'muted' }, opp),
          h('td', { class: 'num' }, F.pts(p.bye ? null : p.projected)), h('td', { class: 'num muted' }, F.pctPlain(p.owned)),
          h('td', { class: 'num ' + (ch > 0 ? 'good' : ch < 0 ? 'bad' : 'muted') }, chText), h('td', null, availability(p, snap)));
      })));
    return h('div', { class: 'tbl-wrap' }, tbl);
  }

  FF.pages.players = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('Players'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));

      var ae = document.activeElement, refocus = !!(ae && ae.getAttribute && ae.getAttribute('aria-label') === 'Find a player' && ae.closest('#view'));
      if (FF.searchTerm) { S.q = FF.searchTerm; FF.searchTerm = null; S.rows = null; clearTimeout(S.timer); S.timer = setTimeout(load, 0); }
      else if (S.rows === null && !S.busy && !S.error) S.timer = setTimeout(load, 0);

      var input = h('input', { class: 'input', type: 'text', placeholder: 'Search any player by name…', value: S.q, spellcheck: 'false', 'aria-label': 'Find a player' });
      input.addEventListener('input', function () {
        S.q = input.value; clearTimeout(S.timer);
        S.timer = setTimeout(load, 350); // wait for typing to pause
      });
      var tabs = h('div', { class: 'row-actions' }, POS.map(function (p) {
        return h('button', { class: 'btn' + (S.pos === p && !S.q.trim() ? ' primary' : ''), onclick: function () { S.pos = p; S.q = ''; S.rows = null; load(); } }, p);
      }));
      var title = S.q.trim() ? 'Results for “' + S.q.trim() + '”' : (S.pos === 'All' ? 'Top available players' : 'Top available ' + S.pos);
      var body;
      if (S.error) body = h('div', null, h('div', { class: 'banner err', style: { margin: '16px' } }, FF.icon('alert'), h('div', { class: 'grow' }, S.error), ui.button('Try again', load)));
      else if (S.rows === null) body = ui.loading(8);
      else if (!S.rows.length) body = ui.empty(S.q.trim() ? 'No players found' : 'No players available', S.q.trim() ? 'Check the spelling or try a last name only.' : 'ESPN returned no available players for this position.');
      else body = table(S.rows, snap);

      if (refocus) setTimeout(function () { input.focus(); input.setSelectionRange(input.value.length, input.value.length); }, 0);
      return h('div', { class: 'page' }, ui.pageHead('Players', S.sort.key ? 'Sorted by ' + COLS[S.sort.key].label.toLowerCase() + '. Click the column again to reverse it.' : 'Sorted by how widely rostered they are. Click a column title to sort.'), ui.errorBanner(st, true),
        h('div', { class: 'grid' }, h('div', { class: 'row-actions', style: { justifyContent: 'space-between' } }, h('div', { style: { flex: '1 1 320px', maxWidth: '420px' } }, input), tabs),
          ui.card(title, body, S.busy ? h('span', { class: 'faint' }, 'Loading…') : null, true)));
    }
  };

  FF.on('search', function () { if (FF.route().name === 'players') FF.emit('state'); });
})();

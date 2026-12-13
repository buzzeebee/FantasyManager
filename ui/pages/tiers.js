// Tiers: FantasyPros consensus rankings as S..G tiers, with your players and the league's free agents marked.
// All the work (tiers, filters, comparison) is done by the app on cached data; this page only asks and draws.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;
  var LETTERS = ['S', 'A', 'B', 'C', 'D', 'E', 'F', 'G'];
  // distinct but restrained; the letter is always printed, so colour is never the only signal
  var COLOR = { S: '#d9a441', A: '#86c06c', B: '#4fb3a9', C: '#5b9bd5', D: '#9a8de0', E: '#c486c4', F: '#d08a62', G: '#8b929c' };
  var T = { mode: 'weekly', q: '', pos: 'All', roster: 'all', sort: 'rank', data: null, error: null, seq: 0, timer: null, sel: null, note: null, refreshing: false, lastSnap: undefined, hadChips: false };

  function redraw() { if (FF.route().name === 'tiers') FF.emit('state'); }

  function load() {
    var mine = ++T.seq;
    FF.bridge.request('tiersView', { mode: T.mode, q: T.q, pos: T.pos, roster: T.roster, sort: T.sort }).then(function (d) {
      if (mine !== T.seq) return; // a newer request replaced this one
      T.data = d; T.error = null; T.hadChips = d.rows.some(function (r) { return r.chipFrom; }); redraw();
    }, function (e) { if (mine !== T.seq) return; T.error = e.message; redraw(); });
  }

  function refresh() {
    T.note = null;
    FF.bridge.request('tiersRefresh', { mode: T.mode, manual: true }).then(function (r) {
      if (r && r.started) { T.refreshing = true; }
      else if (r && r.reason === 'recent') { var n = T.data && T.data.nextManualMs; T.note = 'Refreshed recently.' + (n ? ' You can refresh again at ' + new Date(n).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }) + '.' : ''); }
      else if (r && r.reason === 'busy') { T.refreshing = true; }
      redraw();
    }, function (e) { T.note = e.message; redraw(); });
  }

  function select(opts, cur, onchange, label) {
    var s = h('select', { class: 'input', style: { width: 'auto' }, 'aria-label': label }, opts.map(function (o) { return h('option', { value: o[0] }, o[1]); }));
    s.value = cur; s.addEventListener('change', function () { onchange(s.value); });
    return s;
  }
  function ask() { T.sel = null; load(); }

  function bar(d) {
    var ae = document.activeElement, refocus = !!(ae && ae.getAttribute && ae.getAttribute('aria-label') === 'Find a player in the tiers' && ae.closest('#view'));
    var input = h('input', { class: 'input', type: 'text', placeholder: 'Search players…', value: T.q, spellcheck: 'false', 'aria-label': 'Find a player in the tiers', style: { width: '200px' } });
    input.addEventListener('input', function () { T.q = input.value; clearTimeout(T.timer); T.timer = setTimeout(ask, 200); }); // wait for typing to pause; answered from the cache, no network
    if (refocus) setTimeout(function () { input.focus(); input.setSelectionRange(input.value.length, input.value.length); }, 0);
    var pos = [['All', 'All positions']].concat(((d && d.positions) || []).map(function (p) { return [p, p === 'DST' ? 'D/ST' : p]; }));
    return h('div', { class: 'tiers-bar' },
      h('button', { class: 'btn' + (T.mode === 'weekly' ? ' primary' : ''), onclick: function () { if (T.mode !== 'weekly') { T.mode = 'weekly'; T.data = null; ask(); redraw(); } } }, 'Weekly'),
      h('button', { class: 'btn' + (T.mode === 'ros' ? ' primary' : ''), onclick: function () { if (T.mode !== 'ros') { T.mode = 'ros'; T.data = null; ask(); redraw(); } } }, 'Rest of season'),
      input,
      select(pos, T.pos, function (v) { T.pos = v; ask(); }, 'Position'),
      select([['all', 'All players'], ['rostered', 'Rostered'], ['free', 'Free agents']], T.roster, function (v) { T.roster = v; ask(); }, 'Roster filter'),
      select([['rank', 'FantasyPros rank'], ['name', 'Alphabetical']], T.sort, function (v) { T.sort = v; ask(); }, 'Sort'),
      h('span', { class: 'faint' }, d ? d.shown + (d.shown === 1 ? ' player' : ' players') : ''));
  }

  function row(r) {
    var click = r.status === 'free' ? function () { T.sel = T.sel === r.id ? null : r.id; redraw(); } : r.espnId ? function () { FF.go('#/player/' + r.espnId); } : null;
    var ex = r.extra || {};
    var kids = [h('span', { class: 'rk' }, r.rank), h('span', { class: 'nm', title: r.name }, r.name, ' ', h('span', { class: 'tm' }, r.team)), ex.injury ? ui.injury({ injury: ex.injury }) : null];
    if (r.status === 'mine') kids.push(h('span', { class: 'pill you' }, 'Mine'));
    else if (r.status === 'free') kids.push(h('span', { class: 'pill good' }, 'Free agent'));
    else if (r.status === 'unmatched') kids.push(h('span', { class: 'pill faintpill', title: 'This player could not be matched to an ESPN player, so roster and free-agent filters leave them out.' }, 'not matched to ESPN'));
    if (r.outranks) kids.push(h('span', { class: 'pill', title: 'Ranks above your lowest-ranked starter at this position. Information only.' }, 'Outranks a starter'));
    if (r.delta) kids.push(h('span', { class: 'delta ' + (r.delta > 0 ? 'up' : 'dn'), title: 'Rank change since the last update' }, (r.delta > 0 ? '▲' : '▼') + Math.abs(r.delta)));
    if (r.chipFrom) kids.push(h('span', { class: 'pill tchip', title: 'Tier changed at the last update' }, r.chipFrom + ' → ' + r.letter));
    var props = { class: 'trow' + (r.status === 'mine' ? ' mine' : '') + (click ? ' link' : '') + (T.sel === r.id ? ' sel' : '') };
    if (click) { props.onclick = click; props.role = 'button'; props.tabindex = '0'; props.onkeydown = function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); click(); } }; }
    return h('div', props, kids);
  }

  function sections(d) {
    var out = [];
    (d.positions || []).forEach(function (p) {
      var rows = d.rows.filter(function (r) { return r.pos === p; }); if (!rows.length) return;
      out.push(h('h3', { class: 'tiers-pos' }, p === 'DST' ? 'D/ST' : p, ' ', h('span', { class: 'faint' }, rows.length)));
      LETTERS.forEach(function (L) {
        var inTier = rows.filter(function (r) { return r.letter === L; }); if (!inTier.length) return;
        out.push(h('div', { class: 'tier' }, h('div', { class: 'tier-badge', style: { color: COLOR[L] }, title: 'Tier ' + L }, L), h('div', { class: 'tier-rows' }, inTier.map(row))));
      });
    });
    return out;
  }

  function panel(d) {
    var r = T.sel == null ? null : d.rows.filter(function (x) { return x.id === T.sel; })[0]; if (!r || r.status !== 'free') return null;
    var c = r.cmp || {}, ex = r.extra || {}, lines = [];
    var modeName = d.mode === 'ros' ? 'rest of season' : 'this week';
    lines.push(h('div', null, h('b', null, 'Tier ' + r.letter), ' · ranked #' + r.rank + ' at ' + (r.pos === 'DST' ? 'D/ST' : r.pos) + ' (' + modeName + ')'));
    if (c.available) {
      lines.push(h('div', null, 'Your lowest-ranked starter at this position: ', h('b', null, c.worstName), ' (#' + c.worstRank + ', tier ' + c.worstLetter + ', ' + c.worstSlot + ' slot)'));
      lines.push(h('div', null, c.diff === 0 ? 'Ranks the same as ' + c.worstName : c.text + ' than ' + c.worstName));
      if (c.left) lines.push(h('div', { class: 'faint' }, c.left + (c.left === 1 ? ' starter' : ' starters') + ' at this position left out: not ranked or not matched.'));
    } else lines.push(h('div', { class: 'muted' }, 'Comparison unavailable. ' + (c.reason || '')));
    var meta = [];
    if (ex.opp) meta.push('Opponent: ' + ex.opp);
    if (ex.owned != null) meta.push('Rostered in ESPN leagues: ' + F.pctPlain(ex.owned));
    if (ex.injury) meta.push('Injury: ' + ex.injury.replace(/_/g, ' ').toLowerCase());
    if (meta.length) lines.push(h('div', { class: 'muted' }, meta.join('  ·  ')));
    lines.push(h('div', { class: 'faint' }, 'Information only. This does not suggest adding or dropping anyone.'));
    return h('section', { class: 'card tcmp' }, h('div', { class: 'card-h' }, h('h2', null, r.name, ' ', h('span', { class: 'faint' }, [r.pos === 'DST' ? 'D/ST' : r.pos, r.team].join(' · '))),
      h('div', { class: 'row-actions' }, r.espnId ? ui.button('Player details', function () { FF.go('#/player/' + r.espnId); }) : null, ui.button('Close', function () { T.sel = null; redraw(); }))),
      h('div', { class: 'card-b tcmp-b' }, lines));
  }

  function banner(d) {
    if (!d.banner) return null;
    var when = d.lastOk ? new Date(d.lastOk).toLocaleString() : null, text;
    if (d.banner.kind === 'format') text = 'FantasyPros format changed — rankings could not be updated' + (when ? '. Showing data from ' + when + '.' : '.');
    else text = when ? 'FantasyPros update failed — showing data from ' + when : 'FantasyPros could not be reached and there is no saved data yet.';
    return h('div', { class: 'banner warn' }, FF.icon('alert'), h('div', { class: 'grow' }, text));
  }

  FF.pages.tiers = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('Tiers'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      if (T.lastSnap !== st.fetchedAt) { T.lastSnap = st.fetchedAt; setTimeout(load, 0); } // first visit, or the league data was refreshed

      var d = T.data, right = null;
      if (d) {
        var label = d.lastOk ? (d.source === 'fresh' ? 'Just updated' : 'Cached') + ' · updated ' + F.ago(d.lastOk) : 'No rankings saved yet';
        right = h('div', { class: 'row-actions' }, h('span', { class: 'faint', title: d.lastOk ? new Date(d.lastOk).toLocaleString() : '' }, label),
          h('button', { class: 'btn', disabled: (T.refreshing || d.busy) || null, onclick: refresh }, FF.icon('refresh'), T.refreshing || d.busy ? 'Updating…' : 'Refresh'));
      }
      var body;
      if (T.error) body = h('div', { class: 'banner err' }, FF.icon('alert'), h('div', { class: 'grow' }, T.error), ui.button('Try again', function () { T.error = null; load(); }));
      else if (!d) body = ui.card(null, ui.loading(8));
      else if (!d.rows.length) body = ui.card(null, d.sample === 0
        ? ui.empty('No rankings yet', T.refreshing || d.busy ? 'Getting rankings from FantasyPros…' : 'Press Refresh to get them from FantasyPros.')
        : ui.empty('No players match', 'Clear the search or change a filter.' + (T.roster === 'free' && !d.freeLoaded ? ' ESPN’s free-agent list has not loaded yet.' : '')));
      else body = h('div', { class: 'tiers' }, sections(d));
      return h('div', { class: 'page' }, ui.pageHead('Tiers', 'FantasyPros consensus rankings, grouped into tiers. Tiers only move when a player has clearly crossed a boundary.', right), ui.errorBanner(st, true),
        d ? banner(d) : null, bar(d), T.note ? h('div', { class: 'banner' }, h('div', { class: 'grow' }, T.note)) : null, d ? panel(d) : null, body,
        d && d.rows.length ? h('div', { class: 'faint tiers-foot' }, 'Source: FantasyPros expert consensus. Tier letters come from rank cutoffs (S best, G lowest). Roster marks use your ESPN league.') : null);
    }
  };

  FF.on('tiersChanged', function (m) { T.refreshing = false; if (m.result === 'free' || m.mode === T.mode) load(); });
  window.addEventListener('hashchange', function () { // the user has now seen the tier changes
    if (FF.route().name !== 'tiers' && T.hadChips) { T.hadChips = false; FF.bridge.send('tiersSeen', { mode: T.mode }); T.data = null; T.lastSnap = undefined; }
  });
})();

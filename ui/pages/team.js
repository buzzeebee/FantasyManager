// My Team: full roster grouped Starters / Bench / Injured reserve. Projected and actual points are separate columns.
// Edit lineup: press Swap on a player, press Swap here on a partner, SEE the new lineup, then confirm. Nothing goes to ESPN before that.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;

  var E = { on: false, first: null, swap: null, busy: false, error: null };

  function redraw() { if (FF.route().name === 'team') FF.emit('state'); }
  function find(snap, id) { return (snap.roster || []).filter(function (p) { return p.id === id; })[0]; }
  function lc(s) { return s.charAt(0).toLowerCase() + s.slice(1); }
  function describe(p, slot) { return slot === 'BENCH' ? 'Bench ' + p.name : 'Start ' + p.name + ' at ' + slot; }
  function isStarter(p) { return p.slot !== 'BENCH' && p.slot !== 'IR'; }
  function total(list) { var s = 0; list.forEach(function (p) { if (isStarter(p) && !p.bye && p.projected != null) s += p.projected; }); return s; }

  // Players that may legally trade places with p (both moves must be allowed).
  function targetsFor(snap, p) {
    var t = {};
    (snap.roster || []).forEach(function (q) {
      if (q.id === p.id || q.slot === p.slot || q.slot === 'IR') return;
      if (!ui.moveProblem(p, q.slot) && !ui.moveProblem(q, p.slot)) t[q.id] = true;
    });
    return t;
  }

  function start(snap, p) { E.first = p.id; E.swap = null; E.error = null; redraw(); }

  function propose(snap, a, b) {
    if (!a || !b) return;
    if (a.slot === b.slot) { E.first = null; FF.toast('error', a.name + ' and ' + b.name + ' are already in the same kind of slot.'); redraw(); return; }
    var why = ui.moveProblem(a, b.slot) || ui.moveProblem(b, a.slot);
    if (why) { E.first = null; E.swap = null; FF.toast('error', why); redraw(); return; }
    E.swap = { a: a, b: b, want: [{ id: a.id, slot: b.slot }, { id: b.id, slot: a.slot }] };
    E.first = null; E.error = null; redraw();
  }

  function press(snap, p) {
    if (E.busy) return;
    if (E.first == null) start(snap, p);
    else if (E.first === p.id) { E.first = null; redraw(); }
    else propose(snap, find(snap, E.first), p);
  }

  function confirm() {
    var s = E.swap; if (!s || E.busy) return;
    E.busy = true; E.error = null; redraw();
    FF.bridge.request('setLineup', { want: s.want }).then(function () {
      E.busy = false; E.swap = null; FF.toast('ok', 'Lineup changed on ESPN and checked against ESPN\'s own roster.'); redraw();
    }, function (e) { E.busy = false; E.error = e.message; redraw(); });
  }

  // The roster as it would look after the swap, for the preview.
  function after(snap) {
    var s = E.swap, slots = {}; slots[s.a.id] = s.b.slot; slots[s.b.id] = s.a.slot;
    return snap.roster.map(function (p) { return slots[p.id] ? Object.assign({}, p, { slot: slots[p.id] }) : p; });
  }

  function editBar(snap, before, preview) {
    if (!E.on) return null;
    var s = E.swap, first = E.first != null ? find(snap, E.first) : null;
    var body;
    if (s) {
      var b = total(before), a = total(preview), d = a - b;
      body = h('div', { class: 'grow' },
        h('div', { style: { fontWeight: 600 } }, describe(s.a, s.b.slot) + ', and ' + lc(describe(s.b, s.a.slot)) + '.'),
        h('div', { class: 'muted' }, (E.busy ? 'Sending to ESPN and checking the result… ' : 'This is how your lineup would look. Nothing has been sent yet. ') +
          'Starters projected ' + F.pts(b) + ' → ' + F.pts(a) + ' (' + (d >= 0 ? '+' : '') + F.pts(d) + ').'));
    } else if (first) body = h('div', { class: 'grow' }, h('div', { style: { fontWeight: 600 } }, 'Swapping ' + first.name + ' (' + first.slot + ')'), h('div', { class: 'muted' }, 'Press Swap here on the player to trade places with. Players who can\'t legally swap are dimmed.'));
    else body = h('div', { class: 'grow muted' }, 'Press Swap on a player, then Swap here on who to trade places with. You will see the new lineup before anything is sent.');
    return h('div', { class: 'banner' + (E.error ? ' err' : '') }, body,
      E.error ? h('div', { class: 'grow' }, E.error) : null,
      s ? ui.button(E.busy ? 'Sending…' : 'Confirm and send to ESPN', confirm, { primary: true, disabled: E.busy }) : null,
      s ? ui.button('Cancel', function () { E.swap = null; E.error = null; redraw(); }, { disabled: E.busy }) : null);
  }

  FF.pages.team = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (!snap) return h('div', { class: 'page' }, ui.pageHead('My Team'), ui.errorBanner(st, false), st.error ? null : ui.card(null, ui.loading(8)));
      var me = ui.team(snap.myTeamId) || {};
      var roster = E.on && E.swap ? after(snap) : snap.roster; // preview: show the swap already done
      var all = ui.sortRoster(roster);
      var starters = all.filter(isStarter);
      var bench = all.filter(function (p) { return p.slot === 'BENCH'; });
      var ir = all.filter(function (p) { return p.slot === 'IR'; });
      var sum = 0, any = false;
      starters.forEach(function (p) { if (p.projected != null) { any = true; sum += p.projected; } });
      var sub = (me.name || '') + (me.name ? ' · ' : '') + 'Week ' + snap.league.week + (any ? ' · starters projected ' + F.pts(sum) : '');
      if (!all.length) return h('div', { class: 'page' }, ui.pageHead('My Team', sub), ui.errorBanner(st, true), ui.card(null, ui.empty('No players on your roster', 'ESPN returned an empty roster.')));

      var ed = null;
      if (E.on) {
        var first = E.first != null ? find(snap, E.first) : null, tags = {};
        if (E.swap) [E.swap.a, E.swap.b].forEach(function (p) {
          var to = p === E.swap.a ? E.swap.b.slot : E.swap.a.slot;
          tags[p.id] = to === 'BENCH' ? { text: 'To bench', cls: 'bad', row: 'moving-out' } : { text: 'In at ' + to, cls: 'good', row: 'moving-in' };
        });
        ed = {
          selected: E.first, targets: first ? targetsFor(snap, first) : null, tags: tags, locked: !!E.swap || E.busy,
          press: function (p) { press(snap, p); },
          drag: function (p) { if (!E.busy) { E.first = p.id; E.swap = null; } }, // no redraw: replacing the row would cancel the drag
          drop: function (fromId, p) { if (!E.busy) { var a = find(snap, fromId); if (a && a.id !== p.id) propose(snap, a, p); } }
        };
      }
      var toggle = ui.button(E.on ? 'Done editing' : 'Edit lineup', function () { E.on = !E.on; E.first = null; E.swap = null; E.error = null; redraw(); }, { primary: !E.on, disabled: E.busy });
      var right = h('div', { class: 'row-actions' }, toggle, ui.espnButton());
      return h('div', { class: 'page' }, ui.pageHead('My Team', sub, right), ui.errorBanner(st, true), editBar(snap, snap.roster, roster),
        h('div', { class: 'grid' }, ui.rosterGroup('Starters', starters, null, ed), ui.rosterGroup('Bench', bench, null, ed), ir.length ? ui.rosterGroup('Injured reserve', ir) : null));
    }
  };
})();

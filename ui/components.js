// Shared building blocks used by every page.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt;

  // Image with an initials fallback, so a missing photo never leaves a broken icon.
  ui.avatar = function (src, name, opts) {
    var o = opts || {};
    var box = h('span', { class: 'avatar' + (o.square ? ' sq' : '') + (o.contain ? ' contain' : ''), style: o.size ? { width: o.size + 'px', height: o.size + 'px' } : null });
    var fallback = function () { box.textContent = FF.fmt.initials(name); };
    if (!src) { fallback(); return box; }
    var img = h('img', { alt: '', loading: 'lazy' });
    img.addEventListener('error', function () { img.remove(); fallback(); });
    img.src = src;
    box.appendChild(img);
    return box;
  };

  // A player or team cell: picture, name, small second line.
  // badge (optional, e.g. an injury pill) sits on the same line as the name.
  ui.who = function (pic, name, sub, onclick, badge) {
    var el = h('div', { class: 'who' }, pic, h('div', { style: { minWidth: 0 } }, badge ? h('div', { class: 'nline' }, h('div', { class: 'n' }, name), badge) : h('div', { class: 'n' }, name), sub ? h('div', { class: 's' }, sub) : null));
    if (onclick) { el.style.cursor = 'pointer'; el.addEventListener('click', onclick); }
    return el;
  };

  ui.card = function (title, body, action, flush) {
    return h('section', { class: 'card' },
      title ? h('div', { class: 'card-h' }, h('h2', null, title), action || null) : null,
      h('div', { class: 'card-b' + (flush ? ' flush' : '') }, body));
  };

  ui.linkTo = function (text, hash) {
    return h('a', { href: hash, onclick: function (e) { e.preventDefault(); FF.go(hash); } }, text, ' ', FF.icon('right'));
  };

  ui.button = function (text, onclick, opts) {
    var o = opts || {};
    return h('button', { class: 'btn' + (o.primary ? ' primary' : '') + (o.danger ? ' danger' : ''), disabled: o.disabled, onclick: onclick },
      o.icon ? FF.icon(o.icon) : null, text);
  };

  ui.pageHead = function (title, sub, right) {
    return h('div', { class: 'page-head' }, h('div', null, h('h1', null, title), sub ? h('div', { class: 'sub' }, sub) : null), right || null);
  };

  // ---- States: always something on screen, never blank
  ui.loading = function (rows) {
    var list = [];
    for (var i = 0; i < (rows || 5); i++) list.push(h('div', { class: 'skel', style: { margin: '14px 0', width: (60 + (i * 13) % 35) + '%' } }));
    return h('div', { class: 'card-b' }, list);
  };
  ui.empty = function (title, text) { return h('div', { class: 'state' }, h('h3', null, title), text ? h('p', null, text) : null); };

  // Banner for a failed update. Old data stays visible but is labelled as old.
  ui.errorBanner = function (status, hasData) {
    if (!status || !status.error) return null;
    var actions = [];
    if (status.errorKind === 'auth') actions.push(ui.button('Sign in again', function () { FF.bridge.send('signin'); }, { primary: true }));
    else if (status.errorKind === 'setup') actions.push(ui.button('Open settings', function () { FF.go('#/settings'); }, { primary: true }));
    else actions.push(ui.button('Try again', function () { FF.bridge.send('refresh'); }));
    return h('div', { class: 'banner err' }, FF.icon('alert'),
      h('div', { class: 'grow' }, h('div', null, status.error),
        hasData ? h('div', { class: 'muted' }, 'Showing data from ' + FF.fmt.ago(status.fetchedAt) + '. It may be out of date.') : null),
      actions);
  };

  // Injury / availability pill
  ui.injury = function (p) {
    if (p.bye) return h('span', { class: 'pill' }, 'BYE');
    var s = (p.injury || '').toUpperCase();
    if (!s || s === 'ACTIVE' || s === 'NORMAL') return null;
    var cls = (s === 'OUT' || s === 'INJURY_RESERVE' || s === 'SUSPENSION') ? 'bad' : 'warn';
    var label = { QUESTIONABLE: 'Q', DOUBTFUL: 'D', OUT: 'OUT', INJURY_RESERVE: 'IR', SUSPENSION: 'SUSP' }[s] || s;
    return h('span', { class: 'pill ' + cls, title: s }, label);
  };

  // A roster table card (used by My Team and Rosters).
  var oppText = function(p) { return p.bye ? 'BYE' : p.opp ? (p.opp.home ? 'vs ' : '@ ') + p.opp.abbr : F.dash; };

  // Why a player can't go into a slot (mirrors Lineup.cs; the app re-checks everything before sending). null = fine.
  var FITS = { QB: ['QB', 'OP'], RB: ['RB', 'RB/WR', 'FLEX', 'OP'], WR: ['WR', 'RB/WR', 'WR/TE', 'FLEX', 'OP'], TE: ['TE', 'WR/TE', 'FLEX', 'OP'], K: ['K'], 'D/ST': ['D/ST'] };
  ui.moveProblem = function (p, slot) {
    if (p.slot === 'IR' || slot === 'IR') return p.name + ' is on injured reserve; the app does not move players on or off injured reserve.';
    if (slot === 'BENCH') return null;
    if ((FITS[p.pos] || []).indexOf(slot) < 0) return p.name + ' (' + p.pos + ") can't play " + slot + '.';
    if (p.bye) return p.name + " is on a bye this week and can't be started.";
    var s = (p.injury || '').toUpperCase();
    if (s === 'OUT' || s === 'INJURY_RESERVE') return p.name + " is OUT and can't be started.";
    return null;
  };

  // edit (optional) turns the table into a swap picker:
  //   { selected: id, targets: {id:true}|null, tags: {id:{text,cls}}, locked: bool, press(p), drag(p), drop(fromId, p) }
  // A "Swap" button on each row starts a swap; once one is chosen, only valid partners keep a button.
  ui.rosterGroup = function (title, rows, note, edit) {
    var ed = edit || null;
    var th = function (txt, w, num, tip) { return h('th', { class: num ? 'num' : null, style: w ? { width: w } : null, title: tip || null }, txt); };
    var tbl = h('table', { class: 'tbl', style: { tableLayout: 'fixed', minWidth: ed ? '700px' : '600px' } },
      h('thead', null, h('tr', null, th('Slot', '64px'), th('Player'), ed ? th('Status', '104px') : null, th('Opponent', '84px'),
        th('Projected', '98px', true, 'ESPN projection for this week'), th('Actual', '98px', true, 'Points scored so far this week'), th('Rostered', '98px', true, 'Share of leagues where this player is rostered'), ed ? th('', '92px') : null)),
      h('tbody', null, rows.map(function (p) {
        var tag = ed && ed.tags && ed.tags[p.id], chosen = ed && ed.selected === p.id;
        var isTarget = ed && ed.targets && ed.targets[p.id];
        var dim = ed && ed.targets && !isTarget && !chosen && !tag;
        var action = null;
        if (ed && !ed.locked && p.slot !== 'IR') {
          if (chosen) action = ui.button('Cancel', function () { ed.press(p); });
          else if (!ed.targets) action = ui.button('Swap', function () { ed.press(p); }, { icon: 'refresh' });
          else if (isTarget) action = ui.button('Swap here', function () { ed.press(p); }, { primary: true });
        }
        return h('tr', {
          class: (ed ? '' : 'link') + (chosen ? ' sel' : '') + (tag ? ' ' + tag.row : '') + (isTarget ? ' target' : '') + (dim ? ' dim' : ''),
          draggable: ed && !ed.locked && p.slot !== 'IR' ? 'true' : null,
          ondragstart: ed ? function (e) { e.dataTransfer.setData('text/plain', String(p.id)); e.dataTransfer.effectAllowed = 'move'; ed.drag(p); } : null,
          ondragover: ed ? function (e) { e.preventDefault(); } : null,
          ondrop: ed ? function (e) { e.preventDefault(); ed.drop(Number(e.dataTransfer.getData('text/plain')), p); } : null,
          onclick: ed ? null : function () { FF.go('#/player/' + p.id); }
        },
          h('td', { class: 'muted' }, p.slot),
          h('td', null, ui.who(ui.avatar(p.headshot, p.name, { size: 40 }), p.name, [p.pos, p.team].filter(Boolean).join(' · '), null, FF.weather ? ui.flags(p) : (p.bye ? null : ui.injury(p)))),
          ed ? h('td', null, tag ? h('span', { class: 'pill ' + tag.cls }, tag.text) : null) : null,
          h('td', { class: 'muted' }, oppText(p)),
          h('td', { class: 'num' }, F.pts(p.bye ? null : p.projected)),
          h('td', { class: 'num' }, F.pts(p.actual)),
          h('td', { class: 'num muted' }, F.pctPlain(p.owned)),
          ed ? h('td', { class: 'num' }, action) : null);
      })));
    return ui.card(title + ' (' + rows.length + ')', rows.length ? h('div', { class: 'tbl-wrap' }, tbl) : ui.empty('None'), note || null, true);
  };

  // Opens your team page on espn.com in the normal browser, for lineup changes made on ESPN itself.
  ui.espnButton = function () {
    var st = FF.state.status || {};
    if (!st.leagueId || !st.teamId) return null;
    var url = 'https://fantasy.espn.com/football/team?leagueId=' + st.leagueId + '&seasonId=' + st.year + '&teamId=' + st.teamId;
    return ui.button('Open ESPN lineup', function () { FF.bridge.send('openLink', { url: url }); }, { icon: 'external' });
  };

  // ESPN returns roster rows unordered: sort into the usual lineup order.
  var SLOTS = ['QB', 'RB', 'RB/WR', 'WR', 'WR/TE', 'TE', 'FLEX', 'OP', 'D/ST', 'K', 'BENCH', 'IR'];
  ui.sortRoster = function (list) {
    return list.slice().sort(function (a, b) {
      var d = SLOTS.indexOf(a.slot) - SLOTS.indexOf(b.slot);
      return d || (b.projected || 0) - (a.projected || 0);
    });
  };

  // Lookups on the current snapshot
  ui.team = function (id) {
    var s = FF.state.snapshot; if (!s) return null;
    for (var i = 0; i < s.teams.length; i++) if (s.teams[i].id === id) return s.teams[i];
    return null;
  };
  // League logos come from other people's ESPN settings, so only ESPN's own image hosts are loaded; news photos (fixed feeds) may come from any https host.
  function espnImg(u) { return /^https:\/\/[a-z0-9-]+(\.[a-z0-9-]+)*\.espncdn\.com\//i.test(u || '') ? u : null; }
  ui.teamLogo = function (t, size) { return ui.avatar(t && espnImg(t.logo), t && t.name, { square: true, contain: true, size: size || 32 }); };
})();

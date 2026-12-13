// App shell: sidebar, header, router, re-render on every state or route change.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui;
  var NAV = [
    ['home', 'Home', 'home'], ['team', 'My Team', 'team'], ['helper', 'Lineup Helper', 'helper'], ['players', 'Players', 'players'], ['tiers', 'Tiers', 'tiers'],
    ['games', 'Games', 'games'], ['schedule', 'Schedule', 'schedule'], ['standings', 'Standings', 'standings'], ['rosters', 'Rosters', 'rosters'], ['settings', 'Settings', 'settings']
  ];
  var bellOpen = false, lastRouteKey = null;
  var side = document.getElementById('side'), top = document.getElementById('top'), view = document.getElementById('view');

  function status() { return FF.state.status || {}; }
  function needsSetup() { var st = FF.state.status; return !!st && (!st.signedIn || !st.leagueSet); }
  function activeName() { var n = FF.route().name; return n === 'player' ? 'players' : n; }

  function renderSide() {
    var st = status(), snap = FF.state.snapshot;
    var cls = st.loading ? 'busy' : st.error ? 'err' : snap ? 'ok' : '';
    var text = st.loading ? 'Updating…' : st.error ? 'Update failed' : snap ? 'Updated ' + FF.fmt.ago(st.fetchedAt) : st.signedIn ? 'Not loaded' : 'Not signed in';
    side.replaceChildren(
      h('div', { class: 'brand' }, h('img', { class: 'mark', src: 'logo.png', alt: '' }), h('span', { class: 'name' }, 'Fantasy Manager')),
      h('nav', { class: 'nav' }, NAV.map(function (n) {
        return h('a', { href: '#/' + n[0], class: activeName() === n[0] ? 'on' : '', title: n[1] }, FF.icon(n[2]), h('span', { class: 'l' }, n[1]),
          n[0] === 'games' && FF.live.showBang() ? h('span', { class: 'bang', title: 'A game with your starters is live', 'aria-label': 'A game with your starters is live' }, '!') : null);
      })),
      h('div', { class: 'conn', title: snap ? snap.league.name : '' }, h('span', { class: 'dot ' + cls }), h('span', { class: 't' }, text))
    );
  }

  // Notes are saved as text ("Name (POS): A → B"), so find the roster player whose name starts it.
  function notePlayer(n, snap) {
    var r = (snap && snap.roster) || [];
    for (var i = 0; i < r.length; i++) if (r[i].name && n.text.indexOf(r[i].name + ' ') === 0) return r[i];
    return null;
  }

  function renderTop() {
    var st = status(), snap = FF.state.snapshot;
    var notes = (snap && snap.notifications) || [], unread = notes.filter(function (n) { return !n.read; }).length;
    var q = h('input', { type: 'text', placeholder: 'Search players…', 'aria-label': 'Search players', spellcheck: 'false' });
    q.addEventListener('keydown', function (e) {
      if (e.key === 'Enter' && q.value.trim()) { FF.searchTerm = q.value.trim(); FF.go('#/players'); FF.emit('search'); }
    });
    var refresh = h('button', { class: 'iconbtn' + (st.loading ? ' spin' : ''), title: 'Refresh data', 'aria-label': 'Refresh data', disabled: st.loading || null, onclick: function () { FF.bridge.send('refresh'); } }, FF.icon('refresh'));
    var bell = h('button', { class: 'iconbtn', title: 'Notifications', 'aria-label': 'Notifications', onclick: function (e) { e.stopPropagation(); bellOpen = !bellOpen; if (bellOpen && unread) { setTimeout(function () { FF.bridge.send('markRead'); }, 1500); } renderTop(); } },
      FF.icon('bell'), unread ? h('span', { class: 'badge' }, unread > 9 ? '9+' : unread) : null);
    var kids = [h('div', { class: 'search' }, FF.icon('players'), q), h('div', { class: 'spacer' }),
      refresh, bell];   // the sidebar already says when the data was updated
    if (bellOpen) {
      kids.push(h('div', { class: 'pop', onclick: function (e) { e.stopPropagation(); } },
        h('h3', null, 'Changes to your players'),
        notes.length ? notes.map(function (n) {
          var p = notePlayer(n, snap);
          return h('div', { class: 'row' + (p ? ' link' : ''), title: p ? 'Open ' + p.name + ' and their news' : null, style: p ? { cursor: 'pointer' } : null,
            onclick: p ? function () { bellOpen = false; FF.openPlayerNews(p.id); FF.go('#/player/' + p.id); renderTop(); } : null },
            h('div', { style: { fontWeight: n.read ? 400 : 600 } }, n.text), h('div', { class: 'faint' }, FF.fmt.ago(n.time)));
        })
          : h('div', { class: 'state' }, h('p', null, 'No changes to your players.'))));
    }
    top.replaceChildren.apply(top, kids);
  }

  function renderView() {
    var route = FF.route();
    if (!FF.state.status) { view.replaceChildren(h('div', { class: 'page' }, ui.loading(6))); return; }
    if (needsSetup() && route.name !== 'settings') { FF.go('#/settings'); return; }
    var page = FF.pages[route.name] || FF.pages.home;
    var key = location.hash, keep = key === lastRouteKey ? view.scrollTop : 0;
    var node;
    try { node = page.render(FF.state, route); }
    catch (e) { console.error(e); node = h('div', { class: 'page' }, ui.empty('This page hit a problem', 'Try refreshing. If it keeps happening, the data from ESPN may have changed shape.')); }
    view.replaceChildren(node);
    view.scrollTop = keep; lastRouteKey = key;
  }

  function renderAll() { renderSide(); renderTop(); renderView(); }

  document.addEventListener('click', function () { if (bellOpen) { bellOpen = false; renderTop(); } });
  FF.on('state', renderAll);
  FF.on('live:bang', renderSide);
  window.addEventListener('hashchange', renderAll);
  setInterval(function () { if (FF.state.snapshot) { renderSide(); renderTop(); } }, 30000);

  renderAll();
  FF.bridge.send('ready');
})();

// Live game state shared by the Games page, the sidebar "!" and the celebration layer.
// Everything arrives from the C# host as {type:'live', ...}; this page never fetches ESPN itself.
(function () {
  'use strict';
  var FF = window.FF;

  var L = FF.live = {
    loaded: false,        // true after the first live message
    games: [],            // cards, already ordered live -> upcoming -> final
    delayed: false,       // host says no good scoreboard for 30 s
    error: null,          // text of the last host error, shown as a banner
    fantasyUpdated: 0,    // ms timestamp of the last fantasy-points refresh
    simulated: false,     // true only for the standalone preview's simulator
    deltas: {},           // starter id -> { delta, at }   (real new total minus real old total)
    pending: {},          // starter id -> ms when a touchdown celebration started ("points updating")
    lastMsgAt: 0,
    bang: false
  };

  // Live and fresh. Stale data never gives a "!" (spec section 5).
  L.anyLive = function () { return L.games.some(function (g) { return g.state === 'live'; }); };
  L.isDelayed = function () {
    if (L.delayed) return true;
    // The host talks every 5 s while a game is live. Silence for 30 s means the data is stale.
    return L.anyLive() && L.lastMsgAt && Date.now() - L.lastMsgAt > 30000;
  };
  L.showBang = function () { return L.anyLive() && !L.isDelayed(); };

  L.deltaFor = function (id) {
    var d = L.deltas[id];
    if (!d) return null;
    if (Date.now() - d.at > 90000) { delete L.deltas[id]; return null; }
    return d.delta;
  };
  L.pendingFor = function (id) {
    var t = L.pending[id];
    if (!t) return false;
    if (Date.now() - t > 90000) { delete L.pending[id]; return false; }
    return true;
  };

  L.apply = function (msg) {
    if (!msg || typeof msg !== 'object') return;
    var wasBang = L.showBang();
    L.loaded = true;
    L.games = Array.isArray(msg.games) ? msg.games : [];
    L.others = Array.isArray(msg.others) ? msg.others : [];
    L.delayed = !!msg.delayed;
    L.error = msg.error || null;
    L.simulated = !!msg.simulated;
    L.fantasyUpdated = msg.fantasyUpdated || L.fantasyUpdated;
    L.lastMsgAt = Date.now();

    (msg.deltas || []).forEach(function (d) {
      if (d && d.id != null && d.delta > 0) { L.deltas[d.id] = { delta: d.delta, at: Date.now() }; delete L.pending[d.id]; FF.emit('live:delta', d); }
    });
    var events = Array.isArray(msg.events) ? msg.events : [];
    events.forEach(function (e) {
      if (e && e.type === 'touchdown' && e.mine) {
        if (e.playerId) L.pending[e.playerId] = Date.now();
        if (e.player2Id) L.pending[e.player2Id] = Date.now();
      }
    });

    var sig = (L.games.length) + '/' + L.games.filter(function (g) { return g.state === 'live'; }).length + '/' + L.others.length + '/' + (L.error || '') + '/' + (L.delayed ? 'd' : '');
    if (sig !== L.watchSig || Date.now() - (L.watchAt || 0) > 300000) { L.watchSig = sig; L.watchAt = Date.now(); FF.watch && FF.watch('POLL my games ' + L.games.length + ', other games ' + L.others.length + (L.error ? ', ERROR ' + L.error : '') + (L.delayed ? ', delayed' : '') + (L.simulated ? ', SIMULATED' : '') + ', page ' + (document.hidden ? 'HIDDEN' : 'visible')); }
    FF.emit('live', msg);
    if (events.length) FF.emit('live:events', events);
    if (wasBang !== L.showBang()) FF.emit('live:bang');
  };

  // Staleness can arrive without any message, so re-check once a few seconds.
  setInterval(function () {
    var b = L.showBang();
    if (b !== L.bang) { L.bang = b; FF.emit('live:bang'); FF.emit('live', null); }
  }, 3000);

  // Helpers used by several files
  L.hex = function (c, fallback) { return /^[0-9a-f]{6}$/i.test(c || '') ? '#' + c : fallback || '#3a3f48'; };
  L.ink = function (hex) { // readable text colour on a team colour
    var m = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(hex || ''); if (!m) return '#fff';
    var y = (parseInt(m[1], 16) * 299 + parseInt(m[2], 16) * 587 + parseInt(m[3], 16) * 114) / 1000;
    return y > 150 ? '#111' : '#fff';
  };
  L.findGame = function (id) { for (var i = 0; i < L.games.length; i++) if (L.games[i].id === id) return L.games[i]; return null; };
})();

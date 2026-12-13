// Core: namespace, DOM helper, formatting, state, bridge to the C# host, toasts. No page logic here.
(function () {
  'use strict';
  var FF = window.FF = { pages: {}, ui: {}, state: { status: null, snapshot: null } };

  // ---- DOM helper. Text goes in as text nodes, never as HTML, so data cannot inject markup.
  FF.h = function (tag, attrs) {
    var el = document.createElement(tag);
    var a = attrs || {};
    Object.keys(a).forEach(function (k) {
      var v = a[k];
      if (v == null || v === false) return;
      if (k === 'class') el.className = v;
      else if (k === 'style' && typeof v === 'object') Object.keys(v).forEach(function (n) { if (n.indexOf('--') === 0) el.style.setProperty(n, v[n]); else el.style[n] = v[n]; });
      else if (k.indexOf('on') === 0 && typeof v === 'function') el.addEventListener(k.slice(2), v);
      else if (k === 'value') el.value = v;
      else el.setAttribute(k, v === true ? '' : v);
    });
    for (var i = 2; i < arguments.length; i++) add(el, arguments[i]);
    return el;
  };
  function add(el, c) {
    if (c == null || c === false) return;
    if (Array.isArray(c)) c.forEach(function (x) { add(el, x); });
    else if (c instanceof Node) el.appendChild(c);
    else el.appendChild(document.createTextNode(String(c)));
  }

  // ---- Icons: static, quiet line icons (the only place innerHTML is used)
  var ICONS = {
    home: '<path d="M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/><polyline points="9 22 9 12 15 12 15 22"/>',
    rosters: '<rect x="3" y="3" width="18" height="7" rx="1"/><rect x="3" y="14" width="18" height="7" rx="1"/>',
    team: '<path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M23 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/>',
    tiers: '<line x1="4" y1="6" x2="20" y2="6"/><line x1="4" y1="12" x2="16" y2="12"/><line x1="4" y1="18" x2="11" y2="18"/>',
    standings: '<line x1="18" y1="20" x2="18" y2="10"/><line x1="12" y1="20" x2="12" y2="4"/><line x1="6" y1="20" x2="6" y2="14"/>',
    schedule: '<rect x="3" y="4" width="18" height="18" rx="2"/><line x1="16" y1="2" x2="16" y2="6"/><line x1="8" y1="2" x2="8" y2="6"/><line x1="3" y1="10" x2="21" y2="10"/>',
    players: '<circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/>',
    helper: '<path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"/><rect x="8" y="2" width="8" height="4" rx="1"/>',
    settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/>',
    bell: '<path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/>',
    refresh: '<polyline points="23 4 23 10 17 10"/><polyline points="1 20 1 14 7 14"/><path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"/>',
    external: '<path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/><polyline points="15 3 21 3 21 9"/><line x1="10" y1="14" x2="21" y2="3"/>',
    right: '<polyline points="9 18 15 12 9 6"/>',
    left: '<polyline points="15 18 9 12 15 6"/>',
    copy: '<rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/>',
    login: '<path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4"/><polyline points="10 17 15 12 10 7"/><line x1="15" y1="12" x2="3" y2="12"/>',
    logout: '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><polyline points="16 17 21 12 16 7"/><line x1="21" y1="12" x2="9" y2="12"/>',
    alert: '<path d="M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"/><line x1="12" y1="9" x2="12" y2="13"/><line x1="12" y1="17" x2="12.01" y2="17"/>',
    games: '<ellipse cx="12" cy="12" rx="10" ry="6" transform="rotate(-35 12 12)"/><line x1="8.5" y1="15.5" x2="15.5" y2="8.5"/><line x1="10" y1="10" x2="12" y2="12"/><line x1="12" y1="12" x2="14" y2="14"/>',
    up: '<polyline points="18 15 12 9 6 15"/>',
    down: '<polyline points="6 9 12 15 18 9"/>'
  };
  FF.icon = function (name) {
    var s = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    s.setAttribute('class', 'i'); s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('aria-hidden', 'true');
    s.innerHTML = ICONS[name] || '';
    return s;
  };

  // ---- Formatting. Missing values show as an en dash, never as 0.
  var DASH = '–';
  FF.fmt = {
    dash: DASH,
    pts: function (n) { return n == null || isNaN(n) ? DASH : Number(n).toFixed(1); },
    int: function (n) { return n == null || isNaN(n) ? DASH : String(Math.round(n)); },
    pct: function (n) { return n == null || isNaN(n) ? DASH : (n * 100).toFixed(1).replace(/\.0$/, '') + '%'; },
    pctPlain: function (n) { return n == null || isNaN(n) ? DASH : Number(n).toFixed(1).replace(/\.0$/, '') + '%'; },
    record: function (t) { return t.wins + '-' + t.losses + (t.ties ? '-' + t.ties : ''); },
    ago: function (ms) {
      if (!ms) return DASH;
      var s = Math.max(0, Math.round((Date.now() - ms) / 1000));
      if (s < 45) return 'just now';
      if (s < 3600) return Math.round(s / 60) + ' min ago';
      if (s < 86400) return Math.round(s / 3600) + ' h ago';
      return Math.round(s / 86400) + ' d ago';
    },
    kickoff: function (ms) {
      if (!ms) return DASH;
      return new Date(ms).toLocaleString(undefined, { weekday: 'short', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });
    },
    initials: function (name) {
      var p = String(name || '').replace(/[^A-Za-z0-9 ]/g, '').trim().split(/\s+/);
      return ((p[0] || '').charAt(0) + (p.length > 1 ? p[p.length - 1].charAt(0) : '')).toUpperCase() || '?';
    }
  };

  // ---- Tiny event hub
  var handlers = {};
  FF.on = function (ev, fn) { (handlers[ev] = handlers[ev] || []).push(fn); };
  FF.emit = function (ev, data) { (handlers[ev] || []).forEach(function (fn) { fn(data); }); };

  // ---- Toasts
  FF.toast = function (level, text) {
    var box = document.getElementById('toasts');
    var t = FF.h('div', { class: 'toast ' + (level || '') }, text);
    box.appendChild(t);
    setTimeout(function () { t.remove(); }, level === 'error' ? 7000 : 3500);
  };

  // ---- Bridge to the C# host (or to mock.js when the page is opened on its own)
  var pending = {}, seq = 0;
  FF.bridge = {
    hosted: !!(window.chrome && window.chrome.webview),
    send: function (cmd, args) {
      var msg = Object.assign({ cmd: cmd }, args || {});
      if (FF.bridge.hosted) window.chrome.webview.postMessage(msg);
      else if (FF.mock) FF.mock.handle(msg);
    },
    // Resolves with the host's answer, rejects with its error text.
    request: function (cmd, args) {
      return new Promise(function (resolve, reject) {
        var id = 'r' + (++seq);
        pending[id] = { resolve: resolve, reject: reject };
        FF.bridge.send(cmd, Object.assign({ reqId: id }, args || {}));
        setTimeout(function () { if (pending[id]) { delete pending[id]; reject(new Error('The request timed out.')); } }, 30000);
      });
    },
    receive: function (msg) {
      if (!msg || typeof msg !== 'object') return;
      if (msg.type === 'state') {
        FF.state.status = msg.status || null;
        FF.state.snapshot = msg.snapshot || null;
        FF.state.gamePopups = msg.gamePopups || {};
        FF.emit('state');
      } else if (msg.type === 'gameExtra') {   // team stats + injuries for a game whose Details panel is open
        FF.state.extra = FF.state.extra || {};
        FF.state.extra[msg.gameId] = { stats: msg.stats || [], injuries: msg.injuries || [], at: Date.now() };
        FF.emit('gameExtra', msg.gameId);
      } else if (msg.type === 'live') {
        if (FF.live) FF.live.apply(msg);
      } else if (msg.type === 'tiersChanged') {
        FF.emit('tiersChanged', msg);
      } else if (msg.type === 'progress') {
        FF.emit('progress', msg.text);
      } else if (msg.type === 'toast') {
        FF.toast(msg.level, msg.text);
      } else if (msg.type === 'response' && pending[msg.reqId]) {
        var p = pending[msg.reqId]; delete pending[msg.reqId];
        if (msg.ok) p.resolve(msg.data); else p.reject(new Error(msg.error || 'Something went wrong.'));
      }
    }
  };
  if (FF.bridge.hosted) window.chrome.webview.addEventListener('message', function (e) { FF.bridge.receive(e.data); });

  // ---- Router: #/name or #/name/param
  FF.route = function () {
    var parts = (location.hash || '#/home').replace(/^#\/?/, '').split('?')[0].split('/');
    return { name: parts[0] || 'home', param: parts[1] ? decodeURIComponent(parts[1]) : null };
  };
  FF.go = function (hash) { location.hash = hash; };
})();

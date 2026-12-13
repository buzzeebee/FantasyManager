// Game-day weather for the players' teams: pills on rosters and a small rating drop for the Best lineup.
// The host sends one forecast per NFL team (kickoff hour at the home stadium); domes carry no numbers.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui;
  var W = FF.weather = { data: null, week: null, busy: false };
  var ALIAS = { WAS: 'WSH', JAC: 'JAX', LA: 'LAR' };
  function norm(a) { a = String(a || '').toUpperCase(); return ALIAS[a] || a; }

  // One verdict per player: { label, cls, pen } or null. pen is a fraction taken off the rating (never more than 15%).
  W.flag = function (p) {
    var e = W.data && p && !p.bye ? W.data[norm(p.team)] : null;
    if (!e || e.dome) return null;
    var wind = e.wind || 0, rain = e.precip || 0, temp = e.temp, air = p.pos === 'QB' || p.pos === 'WR' || p.pos === 'TE' || p.pos === 'K';
    var label = null, pen = 0;
    if (wind >= 15) { label = 'Wind ' + Math.round(wind) + ' mph'; pen += wind >= 20 ? (p.pos === 'K' ? 0.15 : 0.10) : (p.pos === 'K' ? 0.08 : 0.05); }
    if (rain >= 50) { label = label || (temp != null && temp <= 34 ? 'Snow likely' : 'Rain likely'); pen += rain >= 60 ? (p.pos === 'K' ? 0.05 : 0.04) : 0; }
    if (temp != null && temp <= 20) { label = label || 'Cold ' + Math.round(temp) + '°'; pen += 0.03; }
    if (!label) return null;
    return { label: label, cls: pen >= 0.1 ? 'bad' : 'warn', pen: air ? Math.min(pen, 0.15) : 0 };
  };
  W.factor = function (p) { var f = W.flag(p); return f ? 1 - f.pen : 1; };

  // Injury pill plus weather pill, for the badge slot next to a name.
  ui.flags = function (p) {
    var inj = p.bye ? null : ui.injury(p), f = W.flag(p);
    if (!f) return inj;
    var w = h('span', { class: 'pill ' + f.cls, title: 'Forecast near kickoff' + (f.pen ? '. Lowers this player\'s rating about ' + Math.round(f.pen * 100) + '% when the Best lineup is built.' : '') }, f.label);
    return inj ? h('span', { class: 'flags' }, inj, w) : w;
  };

  function load(snap) {
    var wk = snap.league.week;
    if (W.busy || W.week === wk) return;
    W.busy = true;
    FF.bridge.request('weather').then(function (d) { W.busy = false; W.week = wk; W.data = d || {}; FF.emit('state'); }, function () { W.busy = false; });
  }
  FF.on('state', function () { var s = FF.state.snapshot; if (s && s.league && W.week !== s.league.week && !W.busy) load(s); });
})();

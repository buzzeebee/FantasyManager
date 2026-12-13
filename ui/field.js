// Broadcast-style football field (SVG). Positions come from ESPN's own field data; nothing is guessed.
// x runs 0..100 along the playing field: 0 = away goal line (left), 100 = home goal line (right). Each yard is 10 units; end zones add 100 units each side.
(function () {
  'use strict';
  var FF = window.FF, ui = FF.ui, L = FF.live;
  var NS = 'http://www.w3.org/2000/svg';
  var W = 1200, H = 340, EZ = 100, Y = 10;

  function s(tag, attrs, parent) {
    var el = document.createElementNS(NS, tag);
    Object.keys(attrs || {}).forEach(function (k) { el.setAttribute(k, attrs[k]); });
    if (parent) parent.appendChild(el);
    return el;
  }
  function X(yard) { return EZ + yard * Y; }

  // Returns {el, update(field, game)}; update only touches what changed so the ball can glide.
  ui.field = function () {
    var svg = s('svg', { viewBox: '0 0 ' + W + ' ' + H, class: 'pitch', role: 'img', 'aria-label': 'Football field' });

    // turf stripes
    var turf = s('g', {}, svg);
    s('rect', { x: 0, y: 0, width: W, height: H, fill: '#1c4a2e' }, turf);
    for (var i = 0; i < 10; i++) if (i % 2) s('rect', { x: X(i * 10), y: 0, width: 10 * Y, height: H, fill: '#205334' }, turf);

    // end zones (filled with team colours on update)
    var ezL = s('rect', { x: 0, y: 0, width: EZ, height: H, fill: '#3a3f48' }, svg);
    var ezR = s('rect', { x: W - EZ, y: 0, width: EZ, height: H, fill: '#3a3f48' }, svg);
    var ezLt = s('text', { x: EZ / 2, y: H / 2 - 2, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'ez-t' }, svg);
    var ezLa = s('text', { x: EZ / 2, y: H / 2 + 40, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'ez-a' }, svg);
    var ezRt = s('text', { x: W - EZ / 2, y: H / 2 - 2, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'ez-t' }, svg);
    var ezRa = s('text', { x: W - EZ / 2, y: H / 2 + 40, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'ez-a' }, svg);
    // red-zone shading: the 20 yards in front of the goal line being attacked
    var rzL = s('rect', { x: X(0), y: 0, width: 20 * Y, height: H, class: 'rz' }, svg);
    var rzR = s('rect', { x: X(80), y: 0, width: 20 * Y, height: H, class: 'rz' }, svg);

    // yard lines, hash marks, numbers
    var lines = s('g', { class: 'yl' }, svg), d = '';
    for (var yd = 0; yd <= 100; yd += 5) {
      s('line', { x1: X(yd), y1: 0, x2: X(yd), y2: H, 'stroke-width': yd === 0 || yd === 100 ? 5 : (yd % 10 === 0 ? 2.5 : 1.2), opacity: yd % 10 === 0 ? 0.8 : 0.4 }, lines);
    }
    for (var y2 = 1; y2 < 100; y2++) { if (y2 % 5 === 0) continue; d += 'M' + X(y2) + ' 128v14M' + X(y2) + ' 198v14M' + X(y2) + ' 14v8M' + X(y2) + ' 318v8'; }
    s('path', { d: d, class: 'hash' }, svg);
    for (var n = 10; n <= 90; n += 10) {
      var label = String(Math.min(n, 100 - n));
      s('text', { x: X(n), y: 66, 'text-anchor': 'middle', class: 'yn' }, svg).textContent = label;
      var b = s('text', { x: X(n), y: 296, 'text-anchor': 'middle', class: 'yn', transform: 'rotate(180 ' + X(n) + ' 288)' }, svg); b.textContent = label;
    }

    // moving pieces: each is a group moved with a CSS transform so it glides
    var fd = s('g', { class: 'mv fdl' }, svg);
    s('rect', { x: -2.5, y: 0, width: 5, height: H, fill: '#f4d13d' }, fd);
    var los = s('g', { class: 'mv los' }, svg);
    s('rect', { x: -2, y: 0, width: 4, height: H, fill: '#3b86e8' }, los);
    var dirs = s('g', { class: 'mv dirs' }, svg);
    var arrows = s('g', { class: 'arrows' }, dirs);
    [-70, -46, -22].forEach(function (dx, k) { s('path', { d: 'M' + dx + ' -16 L' + (dx + 16) + ' 0 L' + dx + ' 16', class: 'chev c' + k }, arrows); });
    var ball = s('g', { class: 'mv ball' }, svg);
    s('ellipse', { cx: 0, cy: 0, rx: 19, ry: 12, class: 'ball-b' }, ball);
    s('path', { d: 'M-9 0H9M-4 -4V4M0 -4V4M4 -4V4', class: 'ball-l' }, ball);
    var tag = s('text', { x: 0, y: -26, 'text-anchor': 'middle', class: 'ball-t' }, ball);
    var none = s('text', { x: W / 2, y: H / 2, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'none-t' }, svg);

    // Pass arc: completed pass, line of scrimmage -> where the play ended (both ESPN's own spots; no catch spot exists). Once per play id.
    var arcP = s('path', { d: 'M0 0', pathLength: 1, class: 'arc' }, svg);
    var arcSeen = {}, arcPrimed = false, arcT = [];
    function arcCheck(g) {
      if (g.lastPlayId == null) return;
      var lp = g.lastPass, id = g.lastPlayId;
      if (!arcPrimed) { arcPrimed = true; arcSeen[id] = true; return; }   // first sight of this game: old plays stay silent
      var fresh = lp && !arcSeen[lp.id]; arcSeen[id] = true; if (lp) arcSeen[lp.id] = true;
      if (!fresh || document.hidden || FF.fx.reduced() || !FF.fx.arcsEnabled()) return;
      arcT.forEach(clearTimeout); arcT = [];
      var x1 = X(lp.startX), x2 = X(lp.endX), peak = Math.min(130, 40 + Math.abs(x2 - x1) * 0.22);
      arcP.setAttribute('d', 'M' + x1 + ' ' + H / 2 + ' Q' + (x1 + x2) / 2 + ' ' + (H / 2 - 2 * peak) + ' ' + x2 + ' ' + H / 2);
      arcP.style.transition = 'none'; arcP.style.strokeDashoffset = '1'; arcP.style.opacity = '1';
      void svg.getBoundingClientRect();
      arcP.style.transition = 'stroke-dashoffset 0.55s ease-out, opacity 0.4s'; arcP.style.strokeDashoffset = '0';
      arcT.push(setTimeout(function () { arcP.style.opacity = '0'; }, 1500));
    }
    // TD / FG mark: bold text in front of the end zone the scoring team attacks (away team scores on the right). Plays once per play id.
    var mk = s('text', { x: 0, y: H / 2, 'text-anchor': 'middle', 'dominant-baseline': 'middle', class: 'mk' }, svg);
    var mkSeen = {}, mkTimers = [], mkId = '';
    function mkClear() { mkTimers.forEach(clearTimeout); mkTimers = []; mk.style.opacity = '0'; mkId = ''; }
    function mkAt(fn, ms) { mkTimers.push(setTimeout(fn, ms)); }
    function sameTeam(t, e) { return !!t && ((e.teamId && String(t.id) === String(e.teamId)) || (e.team && String(t.abbr).toUpperCase() === String(e.team).toUpperCase())); }
    var last = {};
    function move(g, x) { g.style.transform = 'translate(' + x + 'px, ' + (g === ball || g === dirs ? H / 2 : 0) + 'px)'; }
    function show(el, on) { el.style.opacity = on ? '1' : '0'; }

    return {
      el: svg,
      mark: function (e, g) {
        if (!e || !e.id || mkSeen[e.id] || !g) return;
        mkSeen[e.id] = true;
        var away = sameTeam(g.away, e), home = !away && sameTeam(g.home, e);
        if (!away && !home) return;                                  // unknown scoring team: draw nothing
        var still = FF.fx && FF.fx.reduced();                        // reduced motion: no fade, shown static
        mkClear(); mkId = e.id;
        mk.style.transition = still ? 'none' : '';
        mk.setAttribute('x', away ? W - EZ - 80 : EZ + 80);
        mk.textContent = e.kind === 'fg' ? 'FG' : 'TD'; mk.style.opacity = '1';
        var yd = e.yards > 0 ? e.yards + ' yd' : '';                 // ESPN's own yardage; no yardage step when it is missing
        mkAt(function () { mk.style.opacity = '0'; }, still ? 1200 : 900);
        if (yd) {
          mkAt(function () { mk.textContent = yd; mk.style.opacity = '1'; }, still ? 1300 : 1400);
          mkAt(function () { mk.style.opacity = '0'; }, still ? 2300 : 2500);
        }
        mkAt(function () { mkId = ''; }, 2700);
      },
      clearMark: function (id) { if (id && id === mkId) mkClear(); },
      update: function (f, g) {
        var away = g.away, home = g.home, ac = L.hex(away.color), hc = L.hex(home.color);
        if (last.ac !== ac) { ezL.setAttribute('fill', ac); ezLt.style.fill = ezLa.style.fill = L.ink(ac); last.ac = ac; }
        if (last.hc !== hc) { ezR.setAttribute('fill', hc); ezRt.style.fill = ezRa.style.fill = L.ink(hc); last.hc = hc; }
        // end-zone score: away team always left, home always right; a missing score shows a dash, never 0
        var as = away.score == null ? '\u2013' : String(away.score), hs = home.score == null ? '\u2013' : String(home.score);
        if (last.as !== as) { ezLt.textContent = as; ezLt.style.fontSize = as.length > 2 ? '34px' : '52px'; last.as = as; }
        if (last.hs !== hs) { ezRt.textContent = hs; ezRt.style.fontSize = hs.length > 2 ? '34px' : '52px'; last.hs = hs; }
        if (last.an !== away.abbr) { ezLa.textContent = String(away.abbr || '').toUpperCase(); last.an = away.abbr; }
        if (last.hn !== home.abbr) { ezRa.textContent = String(home.abbr || '').toUpperCase(); last.hn = home.abbr; }
        arcCheck(g);
        var known = !!(f && f.known);
        none.textContent = known ? '' : (g.state === 'live' ? 'Ball position not available right now' : '');
        show(ball, known); show(los, known);
        show(fd, !!(known && f.firstDown >= 0)); show(dirs, !!(known && f.dir));
        rzL.style.opacity = known && f.redZone && f.dir === -1 ? '1' : '0';
        rzR.style.opacity = known && f.redZone && f.dir === 1 ? '1' : '0';
        if (!known) { last.k = false; return; }

        var bx = X(f.ball);
        if (!last.k) { // first sighting: place without gliding
          [ball, los, dirs, fd].forEach(function (e) { e.style.transition = 'none'; });
          move(ball, bx); move(los, bx); move(dirs, bx);
          if (f.firstDown >= 0) move(fd, X(f.firstDown));
          void svg.getBoundingClientRect();
          [ball, los, dirs, fd].forEach(function (e) { e.style.transition = ''; });
        } else {
          move(ball, bx); move(los, bx); move(dirs, bx);
          if (f.firstDown >= 0) move(fd, X(f.firstDown));
        }
        arrows.style.transform = f.dir === -1 ? 'scaleX(-1)' : 'scaleX(1)';
        tag.textContent = f.goalToGo ? 'GOAL TO GO' : '';
        last.k = true;
      }
    };
  };
})();

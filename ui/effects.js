// Celebration and notification layer. Mounted on <body>, outside every page, so it works on any page and never changes the route.
// Input: {type:'live'} events via FF.emit('live:events'). Rules (spec 6): one effect per play id, ever; touchdown > turnover > big play.
//   A  my touchdown        full-window celebration (~3.5 s)
//   B  my big play/turnover large notification (turnovers red)
//   C  other touchdown     banner from the top
//   D  other big plays     small banner, rate-limited and merged
//   F  reversal            small "Play reversed" banner
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, L = FF.live;
  var KEY = 'ff.effects', MAXQ = 6, A_MS = 3500, B_MS = 3000, C_MS = 2600, D_MS = 2200, F_MS = 2600;

  var rm = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : { matches: false };
  var layer = null, tops = null, smalls = null;
  var queue = [], busy = false, shown = {}, dBuf = [], dTimer = null, lastD = 0, current = null, seq = 0, active = 0;

  // Watch log (written by the app to live-watch.log) so a real game can be checked afterwards.
  FF.watch = function (t) { try { FF.bridge.send('fxLog', { text: String(t).slice(0, 500) }); } catch (e) { /* no host (browser preview) */ } };
  window.addEventListener('error', function (ev) { FF.watch('JS ERROR ' + ev.message + ' @' + (ev.filename || '').split('/').pop() + ':' + ev.lineno); });
  function dsc(e) { return e.type + '/' + (e.kind || '-') + ' ' + (e.yards || 0) + 'yd ' + (e.mine ? 'MINE' : 'other') + ' ' + (e.player || e.team || '') + ' play=' + e.id + ' game=' + e.gameId; }

  var fx = FF.fx = {
    enabled: function () { try { return localStorage.getItem(KEY) !== 'off'; } catch (e) { return fx._mem !== false; } },
    setEnabled: function (on) {
      try { localStorage.setItem(KEY, on ? 'on' : 'off'); } catch (e) { /* storage unavailable: setting lasts for this session only */ fx._mem = !!on; }
      if (!on) fx.clear();
      FF.emit('fx:setting');
    },
    host: function () { mount(); return layer; },   // where pixel effects put their canvas
    // Extra celebration switches, all on by default. name: scenes, shake, confetti, fireworks, pixel, plays, mon, fg, turnovers.
    opt: function (n) { try { return localStorage.getItem('ff.fx.' + n) !== 'off'; } catch (e) { return !(fx._o && fx._o[n] === false); } },
    setOpt: function (n, on) { try { localStorage.setItem('ff.fx.' + n, on ? 'on' : 'off'); } catch (e) { fx._o = fx._o || {}; fx._o[n] = !!on; } },
    len: function () { try { var v = localStorage.getItem('ff.fx.len'); return v === 'short' || v === 'long' ? v : 'normal'; } catch (e) { return fx._len || 'normal'; } },
    setLen: function (v) { try { localStorage.setItem('ff.fx.len', v); } catch (e) { fx._len = v; } },
    // Pass arcs on the field (a field graphic, separate from the pop-up switches). On by default.
    arcsEnabled: function () { try { return localStorage.getItem('ff.arcs') !== 'off'; } catch (e) { return fx._arcs !== false; } },
    setArcs: function (on) { try { localStorage.setItem('ff.arcs', on ? 'on' : 'off'); } catch (e) { fx._arcs = !!on; } },
    reduced: function () { return !!rm.matches; },
    // Per-game switch: an explicit choice (saved in C#) wins; otherwise on only for games with one of my starters.
    gameOn: function (gameId, hasStarters) {
      var p = (FF.state && FF.state.gamePopups) || {};
      return Object.prototype.hasOwnProperty.call(p, gameId) ? !!p[gameId] : !!hasStarters;
    },
    // The one shared check for every pop-up: global Game Effects (master) AND this game's switch.
    allowed: function (gameId) {
      if (!fx.enabled()) return false;
      var mine = (L.games || []).some(function (g) { return g.id === gameId; });
      return fx.gameOn(gameId, mine);
    },
    // exposed for the simulator-driven tests
    state: function () { return { queued: queue.length, busy: busy, shownCount: Object.keys(shown).length, current: current }; },
    clear: function () { queue = []; dBuf = []; clearTimeout(dTimer); dTimer = null; if (layer) { layer.replaceChildren.apply(layer, [tops, smalls]); tops.replaceChildren(); smalls.replaceChildren(); } busy = false; current = null; active = 0; stopConfetti(); }
  };

  function mount() {
    if (layer) return;
    tops = h('div', { class: 'fx-tops' }); smalls = h('div', { class: 'fx-smalls' });
    layer = h('div', { id: 'fx', 'aria-hidden': 'true' }, tops, smalls);
    document.body.appendChild(layer);
    syncRm();
  }
  function syncRm() { if (layer) layer.classList.toggle('rm', fx.reduced()); }
  if (rm.addEventListener) rm.addEventListener('change', syncRm);

  // ---------- helpers ----------
  function rank(e) {
    if (e.type === 'touchdown') return e.mine ? 5 : 3;
    if (tier(e) === 'mon') return 4.5;
    if (e.type === 'turnover' || e.type === 'bigplay') return e.mine ? 4 : 1;
    if (e.type === 'reversed') return e.mine ? 4 : 1;
    return 0;
  }
  function level(e) {
    if (e.type === 'touchdown') return e.mine ? 'A' : 'C';
    if (tier(e) === 'mon') return 'E';
    if (e.type === 'turnover' || e.type === 'bigplay') return e.mine ? 'B' : 'D';
    if (e.type === 'reversed') return 'F';
    return null;
  }
  function teamInfo(e) {
    var g = e.gameId ? L.findGame(e.gameId) : null, t = null;
    if (g) t = g.away.abbr === e.team ? g.away : g.home.abbr === e.team ? g.home : null;
    return { name: t && t.name ? t.name : (e.team || ''), color: L.hex(t && t.color, '#2b8a3e'), alt: L.hex(t && t.altColor, '#f4d13d') };
  }
  function names(e, ti) {
    if (e.dst) return { main: (ti.name || e.team) + ' D/ST', sub: e.player || '' };
    if (e.kind === 'passer') return { main: e.player2, sub: e.player ? 'pass to ' + e.player : '' };
    if (e.player2Id && e.playerId) return { main: e.player, sub: 'from ' + e.player2 };
    return { main: e.player || '', sub: '' };
  }
  function tdLabel(e) {
    var kind = e.kind === 'rush' ? 'RUSHING' : e.kind === 'pass' ? 'RECEIVING' : e.kind === 'passer' ? 'PASSING' : e.kind === 'defense' ? 'DEFENSIVE' : '';
    return ((e.yards > 0 ? e.yards + '-YARD ' : '') + kind + ' TOUCHDOWN').replace(/\s+/g, ' ').trim();
  }
  function up(s) { return String(s || '').toUpperCase(); }
  function snd(name, lead) { if (FF.sfx) FF.sfx.play(name, lead); }
  function tdSound(e) { return e.kind === 'rush' ? 'tdRush' : (e.kind === 'pass' || e.kind === 'passer') ? 'tdPass' : (e.kind === 'defense' || e.dst) ? 'tdDef' : 'td'; }
  // What the announcer says. Built only from the fields of the play itself (names and yards from ESPN).
  function speech(e) {
    var y = e.yards > 0 ? e.yards + ' yard ' : '', ys = e.yards > 0 ? ' for ' + e.yards + ' yards' : '', p = e.player || 'your player';
    if (e.type === 'touchdown') {
      if (e.kind === 'rush') return 'Touchdown! ' + p + ' rushes' + ys + ' for the touchdown.';
      if (e.kind === 'pass') return 'Touchdown! ' + p + ' catches' + (e.player2 ? ' a pass from ' + e.player2 : ' the ball') + ys + ' for the touchdown.';
      if (e.kind === 'passer') return 'Touchdown! ' + (e.player2 || p) + ' throws' + ys + ' to ' + (e.player || 'a teammate') + ' for the touchdown.';
      if (e.kind === 'defense' || e.dst) return 'Defensive touchdown! ' + (e.dst ? (teamInfo(e).name || e.team) + ' defense' : p) + ' scores.';
      return 'Touchdown! ' + p + '.';
    }
    if (e.type === 'turnover') return (e.kind === 'interception' ? 'Interception' : e.kind === 'fumble' ? 'Fumble' : 'Turnover') + '. ' + p + '.';
    if (e.type === 'bigplay') {
      var what = e.kind === 'fieldgoal' ? 'field goal' : e.kind === 'rush' ? 'run' : e.kind === 'pass' ? 'catch' : 'play';
      return (y ? y : 'Big ') + what + ' by ' + p + '.';
    }
    return '';
  }
  function say(e, delay) { if (FF.sfx && e.mine) FF.sfx.say(speech(e), delay); }
  // Size of one of my big plays by yardage: nice 20+, big 30+, huge 40+, mon 50+ (a full-window celebration)
  function tier(e) {
    if (e.type !== 'bigplay' || !e.mine || e.kind === 'fieldgoal') return null;
    var y = e.yards || 0;
    return y >= 50 ? 'mon' : y >= 40 ? 'huge' : y >= 30 ? 'big' : 'nice';
  }

  function cardFx(e, cls, ms) {
    if (!e.gameId) return;
    var el = document.querySelector('.gcard[data-id="' + String(e.gameId).replace(/"/g, '') + '"]');
    if (!el) return;
    var all = [cls].concat(e.type === 'turnover' ? ['turnover'] : []);
    if (fx.reduced()) all = ['hl'];
    all.forEach(function (c) { el.classList.add(c); });
    setTimeout(function () { all.forEach(function (c) { el.classList.remove(c); }); }, ms);
  }

  // ---------- confetti (one canvas, one animation frame loop, hard-capped) ----------
  var confetti = null;
  function stopConfetti() { if (confetti) { cancelAnimationFrame(confetti.raf); if (confetti.cv.parentNode) confetti.cv.remove(); confetti = null; } }
  function startConfetti(host, colors, dur, count) {
    dur = dur || A_MS; var sc = (count || 170) / 170;
    stopConfetti();
    var cv = h('canvas', { class: 'fx-confetti' }), W = window.innerWidth, H = window.innerHeight;
    cv.width = W; cv.height = H; host.appendChild(cv);
    var ctx = cv.getContext('2d'), P = [], start = performance.now(), prev = start;
    // Motion is in pixels per second, so it looks the same at any frame rate.
    for (var i = 0; i < Math.round(110 * sc); i++) {          // two cannons from the bottom corners
      var left = i % 2 === 0;
      P.push({ x: left ? 0 : W, y: H, vx: (left ? 1 : -1) * (250 + Math.random() * 750), vy: -(800 + Math.random() * 900), delay: 0,
        r: Math.random() * 6, vr: (Math.random() - 0.5) * 12, w: 8 + Math.random() * 9, h: 5 + Math.random() * 6, c: colors[i % colors.length] });
    }
    for (var k2 = 0; k2 < Math.round(60 * sc); k2++) {        // a second wave raining from the top
      P.push({ x: Math.random() * W, y: -20, vx: (Math.random() - 0.5) * 160, vy: 40 + Math.random() * 120, delay: 0.5 + Math.random() * 1.4,
        r: Math.random() * 6, vr: (Math.random() - 0.5) * 10, w: 8 + Math.random() * 8, h: 5 + Math.random() * 6, c: colors[k2 % colors.length] });
    }
    confetti = { cv: cv, raf: 0 };
    (function frame(now) {
      if (!confetti) return;
      var t = now - start, dt = Math.min(0.05, (now - prev) / 1000); prev = now;
      if (t > dur - 150) { stopConfetti(); return; }
      ctx.clearRect(0, 0, W, H);
      var fade = Math.max(0, Math.min(1, (dur - 150 - t) / 600));
      for (var k = 0; k < P.length; k++) {
        var p = P[k]; if (t / 1000 < p.delay) continue;
        p.vy += 1500 * dt; var drag = Math.pow(0.55, dt); p.vx *= drag; p.x += p.vx * dt; p.y += p.vy * dt; p.r += p.vr * dt;
        if (p.y > H + 30) continue;
        ctx.save(); ctx.translate(p.x, p.y); ctx.rotate(p.r); ctx.globalAlpha = fade; ctx.fillStyle = p.c; ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h); ctx.restore();
      }
      confetti.raf = requestAnimationFrame(frame);
    })(start);
  }

  // ---------- A: my touchdown ----------
  // Each kind of my touchdown gets its own full-screen scene. 40+ yards adds fireworks on top and runs longer.
  var SPOKES = [0, 20, 40, 60, 80, 100, 120, 140, 160, 180, 200, 220, 240, 260, 280, 300, 320, 340];
  var BURSTS = [[22, 30], [74, 24], [50, 44], [14, 62], [86, 58], [36, 20], [64, 66]];
  function sceneKind(e) { return e.type !== 'touchdown' ? null : !fx.opt('scenes') ? 'gen' : e.kind === 'rush' ? 'rush' : (e.kind === 'pass' || e.kind === 'passer') ? 'pass' : (e.kind === 'defense' || e.dst) ? 'def' : 'gen'; }
  function isLong(e) { return e.type === 'touchdown' && (e.yards || 0) >= 40; }
  function sceneLayers(e, ti) {
    var k = sceneKind(e), L = [], cols = [ti.color, ti.alt, '#ffffff', '#f4d13d'];
    if (k === 'rush') {
      var st = [], i;
      for (i = 0; i < 10; i++) st.push(h('i', { class: 'rs', style: { left: (i * 10) + '%', '--i': i, background: i % 2 ? 'var(--c2)' : 'var(--c)' } }));
      for (i = 0; i < 16; i++) st.push(h('i', { class: 'sl', style: { top: (4 + i * 6) + '%', '--d': ((i * 97) % 600) + 'ms', width: (30 + (i * 13) % 40) + 'vw' } }));
      L.push(h('div', { class: 'fx-scene sc-in' }, st));
    } else if (k === 'pass') {
      // A big football flies across the screen over the text (left to right, then back), tilting and swelling as it passes the camera.
      var balls = [];
      [0, 1].forEach(function (f) {
        for (var b = 0; b < 6; b++) balls.push(h('div', { class: 'ball-x' + (f ? ' rev' : ''), style: { '--d': (0.15 + f * 1.25 + b * 0.05) + 's', opacity: 1 - b * 0.16 } }, h('div', { class: 'ball-y', style: { '--d': (0.15 + f * 1.25 + b * 0.05) + 's' } }, h('div', { class: 'ball' }))));
      });
      L.push(h('div', { class: 'fx-scene over' }, balls));
    } else if (k === 'def') {
      L.push(h('div', { class: 'fx-scene' }, h('i', { class: 'siren' }), h('i', { class: 'sir sl-a' }), h('i', { class: 'sir sl-b' })));
    } else {
      L.push(h('div', { class: 'fx-beams' }, [8, 28, 50, 72, 92].map(function (x, i) { return h('i', { class: 'beam b' + i, style: { left: x + '%' } }); })));
    }
    if (isLong(e) && fx.opt('fireworks') && !(FF.pfx && fx.opt('pixel'))) L.push(h('div', { class: 'fx-scene' }, BURSTS.map(function (p, i) {
      return h('div', { class: 'burst', style: { left: p[0] + '%', top: p[1] + '%', '--d': (300 + i * 480) + 'ms', '--k': cols[i % 4] } }, SPOKES.map(function (a) { return h('b', { style: { '--a': a + 'deg' } }); }));
    })));
    return L;
  }

  // Pixel-art effects (pixelfx library) on top of the CSS scene: passing (under 40 yards) = confetti, 40+ yards = fireworks only.
  function pixelScene(e) {
    var P = FF.pfx, sk = sceneKind(e), W = window.innerWidth, H = window.innerHeight;
    if (!P || !fx.opt('pixel') || fx.reduced()) return false;
    if (sk === 'pass' && !isLong(e)) { P.play('confetti', { x: W * 0.3, y: H * 0.95, height: 0.7, delay: 0.9 }); P.play('confetti', { x: W * 0.7, y: H * 0.95, height: 0.7, delay: 1.4 }); }
    // defensive and other touchdowns get no pixel effect; fireworks are only for 40+ yards (below)
    if (isLong(e)) {                                                      // 40+ yards: a salvo of fireworks
      P.play('fireworkRocket', { x: W * 0.2, y: H * 0.98, height: 0.8, delay: 0.5 });
      P.play('fireworkBurst', { x: W * 0.82, y: H * 0.28, height: 0.55, delay: 1.1 });
      P.play('fireworkRocket', { x: W * 0.8, y: H * 0.98, height: 0.8, delay: 1.8 });
      P.play('fireworkBurst', { x: W * 0.18, y: H * 0.3, height: 0.55, delay: 2.4 });
    }
    return true;
  }

  function playA(e, done, preview, opt) {
    opt = opt || {}; var ms = Math.round((opt.ms || (isLong(e) ? 4800 : A_MS)) * ({ short: 0.7, normal: 1, long: 1.4 })[fx.len()]);
    var ti = teamInfo(e), nm = names(e, ti), rmo = fx.reduced();
    if (opt.sound) snd(opt.sound); else snd(tdSound(e), (e.yards || 0) >= 40);
    say(e, 1300);
    var sk = sceneKind(e);
    var el = h('div', { class: 'fx-td' + (rmo ? ' still' : '') + (sk ? ' sc-' + sk : '') + (fx.opt('shake') ? '' : ' nosh') + (isLong(e) ? ' sc-long' : ''), style: { '--c': ti.color, '--c2': ti.alt } },
      h('div', { class: 'fx-scrim' }), rmo ? null : h('div', { class: 'fx-flash' }),
      rmo ? null : sceneLayers(e, ti),
      h('div', { class: 'fx-card' },
        preview ? h('div', { class: 'fx-prev' }, 'PREVIEW') : null,
        h('div', { class: 'fx-big' }, opt.title || (sk === 'def' ? 'DEFENSE SCORES!' : 'TOUCHDOWN!')),
        h('div', { class: 'fx-name' }, up(nm.main)),
        nm.sub ? h('div', { class: 'fx-subn' }, up(nm.sub)) : null,
        h('div', { class: 'fx-team' }, up(ti.name)),
        h('div', { class: 'fx-what' }, opt.what || tdLabel(e)),
        e.text ? h('div', { class: 'fx-play' }, e.text) : null,
        h('div', { class: 'fx-pts' }, opt.pts || 'FANTASY POINTS UPDATING')));
    layer.appendChild(el);
    if (!rmo) pixelScene(e);
    if (!rmo && fx.opt('confetti')) startConfetti(el, [ti.color, ti.alt, '#ffffff', '#f4d13d', '#a3d35c'], ms, opt.n || (isLong(e) ? 280 : undefined));
    cardFx(e, 'celebrate', ms);
    setTimeout(function () { el.classList.add('out'); }, ms - 400);
    setTimeout(function () { el.remove(); stopConfetti(); done(); }, ms);
  }

  // ---------- B / C / D / F ----------
  function banner(host, cls, kids, ms, done) {
    var el = h('div', { class: cls }, kids); host.appendChild(el);
    setTimeout(function () { el.classList.add('out'); }, ms - 350);
    setTimeout(function () { el.remove(); if (done) done(); }, ms);
  }
  function playB(e, done) {
    var ti = teamInfo(e), turn = e.type === 'turnover', fg = e.kind === 'fieldgoal';
    var tr = tier(e), word = tr === 'huge' || tr === 'mon' ? 'HUGE PLAY' : tr === 'big' ? 'BIG PLAY' : 'NICE GAIN';
    var label = turn ? (e.kind === 'interception' ? 'INTERCEPTION' : e.kind === 'fumble' ? 'FUMBLE' : 'TURNOVER') : fg ? 'FIELD GOAL' : (e.yards ? e.yards + '-YARD ' : '') + word;
    var ms = tr === 'huge' || tr === 'mon' ? 3600 : B_MS;
    snd(turn ? (e.kind === 'interception' ? 'interception' : e.kind === 'fumble' ? 'fumble' : 'turnover') : fg ? 'fieldGoal' : tr || 'nice');
    say(e, 700);
    if ((tr === 'huge' || tr === 'mon') && !fx.reduced() && fx.opt('confetti')) { var bh = h('div', { class: 'fx-burst' }); layer.appendChild(bh); startConfetti(bh, [ti.color, ti.alt, '#ffffff', '#f4d13d'], 1800, 70); setTimeout(function () { bh.remove(); }, 1900); }
    banner(tops, 'fx-note' + (turn ? ' red' : '') + (tr ? ' ' + tr : ''), [
      h('div', { class: 'fx-nl' }, label, h('span', { class: 'fx-nt' }, ti.name ? ' · ' + up(e.team || ti.name) : '')),
      h('div', { class: 'fx-nn' }, e.player || ''), e.text ? h('div', { class: 'fx-np' }, e.text) : null], ms, done);
    cardFx(e, 'pulse', 1500);
  }
  function playC(e, done) {
    banner(tops, 'fx-ban', [h('b', null, 'TOUCHDOWN'), ' ' + (e.team || '') + (e.player ? ' · ' + e.player : ''), e.text ? h('span', { class: 'fx-bp' }, ' — ' + e.text) : null], C_MS, done);
    cardFx(e, 'pulse', 1200);
  }
  function playD(items, done) {
    var first = items[0], txt = items.length > 1 ? items.length + ' big plays in your games' : (first.type === 'turnover' ? 'Turnover' : (first.yards ? first.yards + '-yard play' : 'Big play')) + ' · ' + (first.team || '') + (first.player ? ' ' + first.player : '');
    banner(smalls, 'fx-sm', [txt], D_MS, done);
    items.slice(0, 3).forEach(function (e) { cardFx(e, 'hl', 900); });
  }
  function playF(e, done) {
    if (e.mine) snd('reversed');
    banner(smalls, 'fx-sm rev', [h('b', null, 'PLAY REVERSED'), ' ' + (e.kind === 'touchdown' ? 'Touchdown' : 'Play') + (e.player ? ' by ' + e.player : '') + ' was taken off the board'], F_MS, done);
  }

  // ---------- queue ----------
  function enqueue(e) {
    if (!e || !e.id || e.type === 'fieldmark' || e.kind === 'fieldmark') return;   // field marks are graphics (games.js), not pop-ups
    if (e.type === 'touchdown' || e.type === 'turnover' || e.type === 'bigplay' || e.type === 'reversed') FF.watch('EVENT ' + dsc(e));
    if (!fx.allowed(e.gameId)) { FF.watch('  skipped: effects off for this game (master ' + (fx.enabled() ? 'on' : 'OFF') + ')'); return; }
    var key = e.type + ':' + e.id;
    if (shown[key]) return;                    // never twice for one play
    shown[key] = true;
    var lv = level(e); if (!lv) return;
    if (e.type === 'touchdown') FF.watch('  queued level ' + lv + (queue.length || busy ? ' (behind ' + (queue.length + (busy ? 1 : 0)) + ')' : ''));
    if (lv === 'E' && !fx.opt('mon')) lv = 'B';                                   // no full-screen: show the big banner instead
    if (lv === 'B') {
      if (e.type === 'turnover' ? !fx.opt('turnovers') : e.kind === 'fieldgoal' ? !fx.opt('fg') : !fx.opt('plays')) return;
    }
    if (lv === 'D') {                          // merge bursts of small ones
      dBuf.push(e);
      if (!dTimer) dTimer = setTimeout(flushD, Math.max(600, 4000 - (Date.now() - lastD)));
      return;
    }
    push({ e: e, lv: lv, r: rank(e) });
  }
  function flushD() {
    dTimer = null; if (!dBuf.length) return;
    var items = dBuf; dBuf = []; lastD = Date.now();
    push({ items: items, lv: 'D', r: 1 });
  }
  function push(item) {
    queue.push(item);
    queue.sort(function (a, b) { return b.r - a.r; });   // stable for equal ranks in modern engines
    while (queue.length > MAXQ) queue.pop();               // cap: the lowest priority is dropped
    next();
  }
  function next() {
    if (busy || !queue.length || !fx.enabled()) return;
    mount();
    run(queue.shift(), false);
  }
  function run(it, preview) {
    busy = true; current = it.lv;
    if (!preview && it.e && it.e.type === 'touchdown') FF.watch('  PLAYING level ' + it.lv + ' ' + (it.e.player || '') + ' (page ' + (document.hidden ? 'HIDDEN' : 'visible') + ')');
    var token = ++seq; active = token;
    function done() { if (active !== token) return; active = 0; busy = false; current = null; next(); }   // only the effect that is current may release the queue
    try {
      if (it.lv === 'A') playA(it.e, done, preview);
      else if (it.lv === 'E') playA(it.e, done, preview, { title: (it.e.yards || 0) + ' YARDS!', what: 'MONSTER PLAY', pts: 'FANTASY POINTS UPDATING', ms: 2800, sound: 'mon', n: 110 });
      else if (it.lv === 'B') playB(it.e, done);
      else if (it.lv === 'C') playC(it.e, done);
      else if (it.lv === 'D') playD(it.items, done);
      else playF(it.e, done);
    } catch (err) { console.error(err); done(); }
    // small banners do not need to hold up the queue for long
    if (it.lv !== 'A' && it.lv !== 'E') setTimeout(done, it.lv === 'B' ? (tier(it.e) === 'huge' || tier(it.e) === 'mon' ? 2200 : 1400) : 900);
  }

  FF.on('live:events', function (events) { (events || []).forEach(enqueue); });

  // a real +X.X after a touchdown (both numbers from ESPN; the card shows the badge itself)
  FF.on('live:delta', function (d) {
    if (!fx.enabled()) return;
    var name = '';
    L.games.forEach(function (g) { (g.starters || []).forEach(function (s) { if (s.id === d.id) name = s.name; }); });
    FF.toast('ok', '+' + Number(d.delta).toFixed(1) + ' fantasy points' + (name ? ' · ' + name : ''));
  });

  // Settings page "Preview": plays one effect with placeholder text. It never touches the live event pipeline.
  var PREVIEWS = {
    rushTd: { type: 'touchdown', kind: 'rush', yards: 8, player: 'Your running back' },
    passTd: { type: 'touchdown', kind: 'pass', yards: 35, player: 'Your receiver', player2: 'Your quarterback', playerId: '1', player2Id: '2' },
    defTd: { type: 'touchdown', kind: 'defense', dst: true, team: 'DEF', player: 'Your defense' },
    longTd: { type: 'touchdown', kind: 'pass', yards: 62, player: 'Your receiver', player2: 'Your quarterback', playerId: '1', player2Id: '2' },
    fumble: { type: 'turnover', kind: 'fumble' }, fieldGoal: { type: 'bigplay', kind: 'fieldgoal', yards: 53, player: 'Your kicker' },
    nice: { type: 'bigplay', yards: 24 }, big: { type: 'bigplay', yards: 34 }, huge: { type: 'bigplay', yards: 46 }, mon: { type: 'bigplay', yards: 72 },
    turnover: { type: 'turnover', kind: 'interception' }
  };
  fx.preview = function (kind) {
    mount(); fx.clear();
    var e = { id: 'preview-' + Date.now(), mine: true, kind: 'rush', player: 'Your player', team: '', text: 'This is what it looks like when one of your starters makes this play.', yards: 0, gameId: '' };
    var pv = PREVIEWS[kind || 'rushTd'] || PREVIEWS.rushTd; for (var k in pv) e[k] = pv[k];
    run({ e: e, lv: level(e), r: rank(e) }, true);
  };

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', mount); else mount();
})();

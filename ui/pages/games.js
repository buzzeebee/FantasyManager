// Games: by default one card per NFL game with at least one of my starters; the "All games" view adds every other game on the scoreboard (scores only). Data arrives as {type:'live'} messages (see live.js).
// The page keeps its DOM and patches only what changed, so the ball can glide and nothing flashes on a 5-second update.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, F = FF.fmt, L = FF.live;

  var root = null, parts = null, cards = {}, openIds = {};
  var SECTIONS = [['live', 'Live'], ['upcoming', 'Upcoming'], ['final', 'Final']];
  var KEY_STATS = { passing: ['C/ATT', 'YDS', 'TD', 'INT'], rushing: ['CAR', 'YDS', 'TD'], receiving: ['REC', 'YDS', 'TD', 'TGTS'], kicking: ['FG', 'XP', 'LONG'], defensive: ['TOT', 'SACKS'], interceptions: ['INT', 'YDS', 'TD'] };

  function txt(el, s) { s = s == null ? '' : String(s); if (el.textContent !== s) el.textContent = s; }
  function toggleClass(el, c, on) { if (el.classList.contains(c) !== !!on) el.classList.toggle(c, !!on); }
  function show(el, on) { if (el.hidden === !!on) el.hidden = !on; }
  // Which games to show: 'mine' (default) or 'all'. Remembered between visits.
  var VIEW_KEY = 'ff.gamesView', memView = 'mine';
  function view() { try { return localStorage.getItem(VIEW_KEY) === 'all' ? 'all' : 'mine'; } catch (e) { return memView; } }
  function setView(v) { memView = v; try { localStorage.setItem(VIEW_KEY, v); } catch (e) { /* storage unavailable: lasts for this session */ } patch(); }
  function rankOf(s) { return s === 'live' ? 0 : s === 'upcoming' ? 1 : 2; }
  function when(g) { return g.kickoff ? Date.parse(g.kickoff) : 0; }

  function clockText(g) {
    if (g.state === 'final') return g.period > 4 ? 'Final / OT' : 'Final';
    if (g.state === 'upcoming') return F.kickoff(when(g));
    if (/half/i.test(g.statusName || '')) return 'Halftime';
    if (/delay|suspend/i.test(g.statusName || '')) return g.detail || 'Delayed';
    var q = g.period > 4 ? 'OT' : 'Q' + g.period;
    return q + (g.clock ? ' ' + g.clock : '');
  }
  function situationText(g) {
    if (g.state !== 'live') return '';
    var s = '';
    if (g.possession) s = g.possession + ' BALL';
    if (g.downDistanceText) s += (s ? ' — ' : '') + String(g.downDistanceText).toUpperCase();
    if (g.field && g.field.redZone) s += (s ? ' · ' : '') + 'Red zone';
    return s;
  }
  function lastText(g) { return (g.last && g.last.text) || g.lastPlay || ''; }
  function ptsStyle(n) { return F.pts(n); }

  function teamBlock(side) {
    var logo = h('span', { class: 'tlogo' }), abbr = h('span', { class: 'tabbr' }), name = h('span', { class: 'tname' });
    var score = h('span', { class: 'tscore num' });
    var el = h('div', { class: 'gteam ' + side }, logo, h('div', { class: 'tid' }, abbr, name), score);
    var lastLogo = null;
    return {
      el: el, score: score,
      update: function (t, state) {
        txt(abbr, t.abbr); txt(name, t.name);
        if (lastLogo !== t.logo + '|' + t.abbr) { logo.replaceChildren(ui.avatar(t.logo, t.abbr, { square: true, contain: true, size: 40 })); lastLogo = t.logo + '|' + t.abbr; }
        toggleClass(el, 'win', t.winner);
        var s = t.score == null || state === 'upcoming' ? F.dash : String(t.score);
        if (score.textContent !== s) { var had = score.textContent !== ''; txt(score, s); if (had) { score.classList.remove('bump'); void score.offsetWidth; score.classList.add('bump'); } }
      }
    };
  }

  function statLine(groups) {
    if (!groups || !groups.length) return '';
    var out = [];
    groups.forEach(function (gr) {
      var want = KEY_STATS[gr.group]; if (!want) return;
      var bits = [];
      want.forEach(function (lab) { var i = (gr.labels || []).indexOf(lab); if (i >= 0 && gr.stats && gr.stats[i] != null && gr.stats[i] !== '--') bits.push(lab + ' ' + gr.stats[i]); });
      if (bits.length) out.push(bits.join(' · '));
    });
    return out.slice(0, 2).join('   |   ');
  }

  function makeStarter(s) {
    var pts = h('div', { class: 'fp num' }), delta = h('span', { class: 'fp-d', hidden: true }), upd = h('span', { class: 'fp-u', hidden: true }, 'Updating');
    var name = h('div', { class: 'n' }), sub = h('div', { class: 's' }), stats = h('div', { class: 'gstats' }), pic = h('span', { class: 'pic' });
    var badge = h('span', { class: 'pill', hidden: true });
    var el = h('div', { class: 'gstarter', 'data-pid': s.id }, pic,
      h('div', { class: 'gsmain' }, h('div', { class: 'gsline' }, name, badge), sub, stats),
      h('div', { class: 'gsfp' }, h('div', { class: 'fpl' }, 'Fantasy'), pts, delta, upd));
    var lastPic = null;
    return {
      el: el, id: s.id,
      update: function (st, groups) {
        if (lastPic !== st.headshot + '|' + st.name) { pic.replaceChildren(ui.avatar(st.headshot, st.name, { size: 38 })); lastPic = st.headshot + '|' + st.name; }
        txt(name, st.name); txt(sub, st.pos + ' · ' + st.team);
        var line = statLine(groups); txt(stats, line); show(stats, !!line);
        var before = pts.textContent; var now = ptsStyle(st.actual);
        if (before !== now) { txt(pts, now); if (before !== '') { pts.classList.remove('bump'); void pts.offsetWidth; pts.classList.add('bump'); } }
        var d = L.deltaFor(st.id), pending = L.pendingFor(st.id) && d == null;
        show(delta, d != null); if (d != null) txt(delta, '+' + d.toFixed(1));
        show(upd, pending);
        toggleClass(el, 'scoring', d != null || pending);
      }
    };
  }

  // ---- one game card
  function makeCard(g) {
    var open = !!openIds[g.id];
    var away = teamBlock('away'), home = teamBlock('home');
    var pill = h('span', { class: 'gpill' }), clock = h('span', { class: 'gclock' }), simTag = h('span', { class: 'pill warn', hidden: true }, 'Simulated');
    var toggle = h('button', { class: 'gtoggle', 'aria-expanded': 'false', onclick: function () { open = !open; openIds[g.id] = open; paint(); if (open && current.state !== 'upcoming') FF.bridge.send('gameExtra', { gameId: current.id }); } }, 'Details ', FF.icon('down'));
    var situ = h('div', { class: 'gsitu' });
    var fieldC = ui.field(); var fieldBox = h('div', { class: 'gfield' }, fieldC.el);
    var lastLab = h('span', { class: 'gl-l' }, 'Last play'), lastT = h('span', { class: 'gl-t' }), lastBox = h('div', { class: 'glast' }, lastLab, lastT);
    var scList = h('div', { class: 'gscoring' }), scBox = h('div', { class: 'gsc-wrap' }, h('div', { class: 'gh' }, 'Scoring'), scList);
    var stHead = h('div', { class: 'gh' }), stList = h('div', { class: 'gstarters' });
    var stBox = h('div', { class: 'gst-wrap' }, stHead, stList);
    var detail = h('div', { class: 'gdetail', hidden: true });
    var mineTag = h('span', { class: 'pill you', hidden: true }, 'Your players');
    var popBtn = h('button', { class: 'gtoggle', 'aria-pressed': 'false', onclick: function () {
      if (!FF.fx.enabled()) return;
      var on = !FF.fx.gameOn(current.id, (current.starters || []).length > 0);
      (FF.state.gamePopups = FF.state.gamePopups || {})[current.id] = on; paintPop(); // show it now; C# saves it and echoes state
      FF.bridge.send('setGamePopup', { gameId: current.id, on: on });
    } }, 'Pop-ups');
    function paintPop() {
      var enabled = FF.fx.enabled(), on = enabled && FF.fx.gameOn(current.id, (current.starters || []).length > 0);
      popBtn.setAttribute('aria-pressed', String(on)); popBtn.disabled = !enabled; toggleClass(popBtn, 'on', on);
      popBtn.title = enabled ? (on ? 'Pop-ups on for this game' : 'Pop-ups off for this game') : 'Game Effects are off in Settings';
      show(popBtn, current.state !== 'final');
    }
    var el = h('article', { class: 'gcard', 'data-id': g.id },
      h('div', { class: 'ghead' }, pill, clock, simTag, mineTag, h('span', { class: 'spacer' }), popBtn, toggle),
      h('div', { class: 'gscore' }, away.el, h('div', { class: 'gvs' }, '–'), home.el),
      situ, fieldBox, lastBox, scBox, stBox, detail);
    var starters = {}, sig = {}, current = g;

    function paint() { toggle.setAttribute('aria-expanded', String(open)); toggle.replaceChildren('Details ', FF.icon(open ? 'up' : 'down')); show(detail, open); if (open) buildDetail(current); }

    function scoringRow(x, newest) {
      var parts = [h('span', { class: 'sc-q' }, 'Q' + x.period), h('span', { class: 'sc-t' }, x.team), h('span', { class: 'sc-x' }, x.text)];
      if (x.yards) parts.push(h('span', { class: 'pill' }, x.yards + ' yd'));
      if (x.scoringType) parts.push(h('span', { class: 'pill' }, x.scoringType));
      parts.push(h('span', { class: 'sc-s num' }, x.awayScore + '–' + x.homeScore));
      if (newest) parts.push(h('span', { class: 'pill good' }, 'Newest'));
      return h('div', { class: 'sc-row' + (newest ? ' newest' : '') }, parts);
    }

    // ESPN-style team stats: away value, label, home value, and a bar for each side.
    function numOf(key, v) {
      v = String(v == null ? '' : v);
      if (key === 'possessionTime') { var m = v.match(/^(\d+):(\d+)$/); return m ? +m[1] * 60 + +m[2] : 0; }
      if (key === 'totalPenaltiesYards') { var p = v.split('-'); return parseFloat(p[1]) || 0; }
      return parseFloat(v) || 0;
    }
    function barFrac(key, v, a, hv) {
      var ratio = /Eff$|^redZone/.test(key), m = String(v).match(/^(\d+)[-/](\d+)$/);
      if (ratio) return m && +m[2] > 0 ? +m[1] / +m[2] : 0;
      var x = numOf(key, v), tot = numOf(key, a) + numOf(key, hv); return tot > 0 ? x / tot : 0.5;
    }
    function extraSections(gm) {
      if (gm.state === 'upcoming') return { right: [], left: [] };
      var ex = (FF.state.extra || {})[gm.id], out = [];
      if (!ex) return { right: [h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'Team stats'), h('div', { class: 'faint' }, 'Loading team stats and injury updates…'))], left: [] };
      if (ex.stats.length) out.push(h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'Team stats'), h('div', { class: 'gx' },
        h('div', { class: 'gx-head' }, h('b', null, gm.away.abbr), h('b', null, gm.home.abbr)),
        ex.stats.map(function (r) {
          return h('div', { class: 'gx-row' }, h('span', { class: 'gx-v num' }, r.away), h('span', { class: 'gx-l' }, r.label), h('span', { class: 'gx-v num' }, r.home),
            h('span', { class: 'gx-bar a' }, h('i', { style: { width: Math.round(barFrac(r.key, r.away, r.away, r.home) * 100) + '%' } })),
            h('span', { class: 'gx-bar b' }, h('i', { style: { width: Math.round(barFrac(r.key, r.home, r.away, r.home) * 100) + '%' } })));
        }))));
      var inj = ex.injuries.map(function (i) {
        var when = i.at ? F.ago(new Date(i.at).getTime()) : '';
        return h('div', { class: 'gx-inj' }, h('span', { class: 'pill' }, i.abbr), h('b', null, i.name), ' ', h('span', { class: 'faint' }, i.pos),
          h('span', { class: 'gx-st ' + (/out/i.test(i.status) ? 'bad' : 'warn') }, i.status + ' · ' + i.detail), when ? h('span', { class: 'faint gx-when' }, when) : null);
      });
      var injSec = h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'Injury updates during the game'), inj.length ? inj : h('div', { class: 'faint' }, 'No injury updates from ESPN since kickoff.'));
      return { right: out, left: [injSec] };   // stats go in the right column, injuries under the scoring history
    }
    function buildDetail(gm) {
      var d = [], left = [];   // left: quarters, situation, scoring; the empty space beside them holds team stats and injuries
      // quarter by quarter
      var n = Math.max((gm.away.lines || []).length, (gm.home.lines || []).length), head = [h('th', null, '')], ra = [h('td', null, gm.away.abbr)], rh = [h('td', null, gm.home.abbr)];
      for (var i = 0; i < n; i++) { head.push(h('th', { class: 'num' }, i < 4 ? String(i + 1) : 'OT')); ra.push(h('td', { class: 'num' }, gm.away.lines[i] == null ? F.dash : gm.away.lines[i])); rh.push(h('td', { class: 'num' }, gm.home.lines[i] == null ? F.dash : gm.home.lines[i])); }
      head.push(h('th', { class: 'num' }, 'T')); ra.push(h('td', { class: 'num tot' }, gm.away.score == null ? F.dash : gm.away.score)); rh.push(h('td', { class: 'num tot' }, gm.home.score == null ? F.dash : gm.home.score));
      if (n) left.push(h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'Quarter by quarter'), h('table', { class: 'tbl qtbl' }, h('thead', null, h('tr', null, head)), h('tbody', null, h('tr', null, ra), h('tr', null, rh)))));
      // current situation
      var sit = situationText(gm); if (sit) left.push(h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'Situation'), h('div', null, sit)));
      // full scoring history
      var sc = gm.scoring || [];
      var noMine = !(gm.starters || []).length;
      left.push(h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'Scoring history'), sc.length ? sc.slice().reverse().map(function (x, k) { return scoringRow(x, k === 0 && gm.state === 'live'); }) : h('div', { class: 'faint' }, gm.state === 'upcoming' ? 'Game has not started.' : noMine ? 'Scoring plays and play by play are only loaded for games with your starters.' : 'No scoring yet.')));
      var extras = extraSections(gm);
      extras.left.forEach(function (sec) { left.push(sec); });
      d.push(h('div', { class: 'gd-grid' + (extras.right.length ? ' two' : '') }, h('div', { class: 'gd-left' }, left), extras.right.length ? h('div', { class: 'gd-right' }, extras.right) : null));
      // starters' full stats
      var stat = [];
      (gm.starters || []).forEach(function (s) {
        var groups = (gm.stats || {})[String(s.id)];
        if (!groups || !groups.length) return;
        groups.forEach(function (gr) { stat.push(h('div', { class: 'gd-stat' }, h('b', null, s.name), ' ', h('span', { class: 'faint' }, gr.group), '  ', (gr.labels || []).map(function (lab, i) { return lab + ' ' + (gr.stats && gr.stats[i] != null ? gr.stats[i] : F.dash); }).join(' · '))); });
      });
      if (!noMine) d.push(h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'YOUR STARTERS — NFL STATS'), stat.length ? stat : h('div', { class: 'faint' }, 'ESPN has no stats for them yet.')));
      // play by play
      var pl = (gm.plays || []).slice().reverse();
      if (pl.length) d.push(h('div', { class: 'gd-sec' }, h('div', { class: 'gh' }, 'PLAY BY PLAY (NEWEST FIRST)'), h('div', { class: 'gpbp' }, pl.map(function (p) {
        return h('div', { class: 'pb' + (p.scoring ? ' sc' : '') + (p.turnover ? ' to' : '') }, h('span', { class: 'pb-t num' }, 'Q' + p.period + ' ' + p.clock), h('span', { class: 'pb-x' }, p.text));
      }))));
      detail.replaceChildren.apply(detail, d);
    }

    function update(gm) {
      current = gm; paintPop();
      toggleClass(el, 'live', gm.state === 'live'); toggleClass(el, 'final', gm.state === 'final'); toggleClass(el, 'upcoming', gm.state === 'upcoming');
      toggleClass(el, 'stale', gm.state === 'live' && L.isDelayed());
      el.style.setProperty('--a', L.hex(gm.away.color)); el.style.setProperty('--b', L.hex(gm.home.color));
      pill.className = 'gpill ' + gm.state;
      txt(pill, gm.state === 'live' ? (L.isDelayed() ? 'Stale' : 'Live') : gm.state === 'final' ? 'Final' : 'Upcoming');
      txt(clock, clockText(gm)); show(simTag, !!L.simulated);
      away.update(gm.away, gm.state); home.update(gm.home, gm.state);
      var st = situationText(gm); txt(situ, st); show(situ, !!st);
      show(fieldBox, gm.state === 'live'); if (gm.state === 'live') fieldC.update(gm.field, gm);
      var lp = lastText(gm); txt(lastT, lp); show(lastBox, !!lp && gm.state !== 'upcoming');

      var sc = gm.scoring || [], scSig = sc.length + '|' + (sc.length ? sc[sc.length - 1].id : '') + '|' + gm.state;
      if (sig.sc !== scSig) {
        sig.sc = scSig;
        var shown = sc.slice(-3).reverse(); scList.replaceChildren.apply(scList, shown.map(function (x, k) { return scoringRow(x, k === 0 && gm.state === 'live'); }));
        if (sc.length > 3) scList.appendChild(h('div', { class: 'faint more' }, '+ ' + (sc.length - 3) + ' earlier — open Details'));
      }
      show(scBox, sc.length > 0);

      var list = gm.starters || [], ids = {};
      list.forEach(function (s) {
        ids[s.id] = true;
        if (!starters[s.id]) { starters[s.id] = makeStarter(s); stList.appendChild(starters[s.id].el); }
        starters[s.id].update(s, (gm.stats || {})[String(s.id)]);
      });
      Object.keys(starters).forEach(function (k) { if (!ids[k]) { starters[k].el.remove(); delete starters[k]; } });
      show(stBox, list.length > 0); show(mineTag, list.length > 0 && view() === 'all');
      txt(stHead, gm.state === 'upcoming' ? 'Your starters' : 'Your starters · ' + (L.fantasyUpdated ? 'points updated ' + F.ago(L.fantasyUpdated) : 'points not loaded yet'));

      var dSig = [gm.state, gm.period, gm.clock, (gm.plays || []).length, sc.length, gm.away.score, gm.home.score, Object.keys(gm.stats || {}).length, ((FF.state.extra || {})[gm.id] || {}).at || 0].join('|');
      if (open && sig.d !== dSig) { sig.d = dSig; buildDetail(gm); }
      if (!open) sig.d = null;
    }
    paint(); update(g);
    return { el: el, update: update, mark: function (e) { fieldC.mark(e, current); }, clearMark: function (id) { fieldC.clearMark(id); } };
  }

  // ---- page
  function build() {
    parts = {
      sub: h('div', { class: 'sub' }),
      banner: h('div', { class: 'gbanner', role: 'status', hidden: true }),
      empty: h('div', { class: 'gempty' }),
      secs: {}
    };
    parts.segBtns = {};
    parts.seg = h('div', { class: 'seg', role: 'group', 'aria-label': 'Which games to show' }, [['mine', 'My games'], ['all', 'All games']].map(function (o) {
      return parts.segBtns[o[0]] = h('button', { type: 'button', onclick: function () { setView(o[0]); } }, o[1]);
    }));
    SECTIONS.forEach(function (s) {
      var count = h('span', { class: 'faint gcount' }), grid = h('div', { class: 'ggrid' });
      parts.secs[s[0]] = { el: h('section', { class: 'gsec ' + s[0], hidden: true }, h('h2', null, s[1], ' ', count), grid), grid: grid, count: count };
    });
    root = h('div', { class: 'page games-page' },
      h('div', { class: 'page-head' }, h('div', null, h('h1', null, 'Games'), parts.sub), parts.seg),
      parts.banner, parts.empty, parts.secs.live.el, parts.secs.upcoming.el, parts.secs.final.el);
  }

  function patch() {
    if (!root) return;
    var v = view(), mineGames = L.games || [], others = L.others || [];
    var games = v === 'all' ? mineGames.concat(others).sort(function (a, b) { return rankOf(a.state) - rankOf(b.state) || (a.kickoff < b.kickoff ? -1 : a.kickoff > b.kickoff ? 1 : 0); }) : mineGames;
    Object.keys(parts.segBtns).forEach(function (k) { toggleClass(parts.segBtns[k], 'on', k === v); parts.segBtns[k].setAttribute('aria-pressed', String(k === v)); });
    // banner: delayed or error
    var msg = '';
    if (L.isDelayed()) msg = 'Live data delayed — showing the last known data. It will catch up on its own.' + (L.lastMsgAt ? ' Last update ' + F.ago(L.lastMsgAt) + '.' : '');
    else if (L.error) msg = L.error;
    txt(parts.banner, msg); show(parts.banner, !!msg); toggleClass(parts.banner, 'delayed', L.isDelayed());
    if (L.simulated && !msg) { txt(parts.banner, 'SIMULATED GAMES — preview only. Nothing here is real.'); show(parts.banner, true); toggleClass(parts.banner, 'delayed', false); }

    var seen = {}, counts = { live: 0, upcoming: 0, final: 0 }, ids = {};
    games.forEach(function (g) {
      seen[g.id] = true; counts[g.state] = (counts[g.state] || 0) + 1;
      if (!cards[g.id]) cards[g.id] = makeCard(g);
      cards[g.id].update(g);
      (g.starters || []).forEach(function (s) { ids[s.id] = true; });
    });
    Object.keys(cards).forEach(function (k) { if (!seen[k]) { cards[k].el.remove(); delete cards[k]; } });
    // place cards in their sections, in order, moving only what is out of place
    SECTIONS.forEach(function (s) {
      var grid = parts.secs[s[0]].grid, want = games.filter(function (g) { return g.state === s[0]; });
      want.forEach(function (g, i) { var node = cards[g.id].el; if (grid.children[i] !== node) grid.insertBefore(node, grid.children[i] || null); });
      show(parts.secs[s[0]].el, want.length > 0); txt(parts.secs[s[0]].count, want.length ? '(' + want.length + ')' : '');
    });

    var n = Object.keys(ids).length;
    var sub = mineGames.length ? 'Following ' + n + ' of your starters in ' + mineGames.length + ' game' + (mineGames.length === 1 ? '' : 's') : 'Nothing to follow right now';
    if (v === 'all' && games.length) sub = games.length + ' game' + (games.length === 1 ? '' : 's') + ' this week · ' + sub.charAt(0).toLowerCase() + sub.slice(1);
    txt(parts.sub, !L.loaded ? 'Checking ESPN…' : sub);
    if (!L.loaded) parts.empty.replaceChildren(ui.card(null, ui.loading(4)));
    else if (!games.length) parts.empty.replaceChildren(ui.card(null, ui.empty(v === 'all' ? 'No games on the scoreboard right now' : 'No games with your starters right now', v === 'all' ? 'ESPN has no games listed for this week yet.' : 'When one of your starting players has a game this week, it shows up here and updates by itself. Bench players and your opponent\'s players are not followed. Switch to All games to watch any game.')));
    else parts.empty.replaceChildren();
  }

  FF.on('live', function () { if (root && root.isConnected) patch(); });
  FF.on('state', function () { if (root && root.isConnected) patch(); });
  FF.on('gameExtra', function () { if (root && root.isConnected) patch(); });
  // Team stats and injuries are only fetched for games whose Details panel is open: ask every 15 s, only while this page is showing.
  setInterval(function () {
    if (!root || !root.isConnected || document.hidden) return;
    (L.games || []).concat(L.others || []).forEach(function (g) { if (openIds[g.id] && g.state !== 'upcoming') FF.bridge.send('gameExtra', { gameId: g.id }); });
  }, 15000);
  // TD / FG field marks: field graphics, not pop-ups, so the per-game and global pop-up switches do not apply.
  // Several at once: only the newest per game animates. Nothing is queued while the page is hidden.
  FF.on('live:events', function (events) {
    var latest = {};
    (events || []).forEach(function (e) {
      if (e.type === 'fieldmark') latest[e.gameId] = e;
      else if (e.type === 'reversed' && cards[e.gameId]) cards[e.gameId].clearMark(e.id);
    });
    if (document.hidden) return;
    Object.keys(latest).forEach(function (gid) { if (cards[gid]) cards[gid].mark(latest[gid]); });
  });
  FF.on('fx:setting', function () { if (root && root.isConnected) patch(); });
  setInterval(function () { if (root && root.isConnected && (L.games.length || (L.others || []).length)) patch(); }, 15000); // "points updated 20 s ago" and stale checks

  FF.pages.games = {
    render: function () { if (!root) { build(); patch(); } else patch(); return root; }
  };
})();

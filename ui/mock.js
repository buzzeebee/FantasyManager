// Standalone preview only: runs when the page is opened outside the app, so the design can be checked in a browser.
// Uses mock-data.json (made-up league). Never active inside the real app. Try ?mock=setup, ?mock=error, ?mock=auth, ?mock=loading.
(function () {
  'use strict';
  var FF = window.FF;
  if (FF.bridge.hosted) return;
  var mode = (new URLSearchParams(location.search)).get('mock') || '';
  var data = null;

  function status(over) {
    return Object.assign({ signedIn: true, leagueSet: true, leagueId: 1, teamId: data ? data.myTeamId : 0, year: data ? data.league.season : 2026,
      loading: false, error: null, errorKind: null, fetchedAt: Date.now() - 2 * 60000, version: '1.0.0' }, over || {});
  }

  // Tiers preview: made-up sample rankings built from the sample rosters, with the same shape the app sends. Not real FantasyPros data.
  var CUTS = { RB: [5, 13, 25, 37, 49, 61, 73], WR: [5, 13, 25, 37, 49, 61, 73], QB: [3, 7, 13, 19, 25, 31, 37], TE: [3, 6, 11, 15, 21, 27, 33], K: [3, 6, 11, 15, 21, 25, 29], DST: [3, 6, 11, 15, 21, 25, 29] };
  var LET = ['S', 'A', 'B', 'C', 'D', 'E', 'F', 'G'], tiersCache = {};
  function tiersBuild(mode) {
    var rows = [], mine = {}; data.roster.forEach(function (p) { mine[p.id] = p; });
    var others = data.opponentRoster || [], seed = mode === 'ros' ? 3 : 0, id = 1000;
    Object.keys(CUTS).forEach(function (pos) {
      var ep = pos === 'DST' ? 'D/ST' : pos, list = [];
      data.roster.filter(function (p) { return p.pos === ep; }).forEach(function (p, i) { list.push({ name: p.name, team: p.team, status: 'mine', espn: p, rank: 2 + i * 6 + seed }); });
      others.filter(function (p) { return p.pos === ep; }).forEach(function (p, i) { list.push({ name: p.name, team: p.team, status: 'rostered', espn: p, rank: 1 + i * 5 + seed }); });
      for (var i = 0; i < 14; i++) list.push({ name: 'Sample ' + pos + ' ' + (i + 1), team: ['KC', 'SEA', 'DEN', 'MIA'][i % 4], status: i === 13 ? 'unmatched' : 'free', rank: 4 + i * 3 + seed, espn: i === 13 ? null : { injury: i === 2 ? 'QUESTIONABLE' : '', owned: i === 4 ? null : 30 + i, opp: i === 5 ? null : { abbr: 'LV', home: i % 2 === 0 } } });
      list.sort(function (a, b) { return a.rank - b.rank; });
      var used = {}; list.forEach(function (x, i) { x.rank = i + 1; });
      list.forEach(function (x) {
        var t = 0; while (t < CUTS[pos].length && x.rank >= CUTS[pos][t]) t++;
        var r = { id: ++id, name: x.name, team: x.team, pos: pos, rank: x.rank, letter: LET[t], status: x.status, espnId: x.espn && x.espn.id ? x.espn.id : 0, ave: x.rank + 0.4, best: Math.max(1, x.rank - 3), worst: x.rank + 4 };
        if (x.espn && x.status !== 'mine') { var ex = {}; if (x.espn.opp) ex.opp = (x.espn.opp.home ? 'vs ' : '@ ') + x.espn.opp.abbr; if (x.espn.owned != null) ex.owned = x.espn.owned; if (x.espn.injury) ex.injury = x.espn.injury; if (Object.keys(ex).length) r.extra = ex; }
        if (x.rank % 7 === 3) r.delta = x.rank % 2 ? 3 : -2;
        if (x.rank === 9) { r.chipFrom = LET[Math.min(7, t + 1)]; }
        rows.push(r);
      });
    });
    // pickup comparison: worst-ranked starter at the same position (sample roster slots)
    rows.forEach(function (r) {
      if (r.status !== 'free') return;
      var starters = rows.filter(function (x) { return x.pos === r.pos && x.status === 'mine' && data.roster.some(function (p) { return p.name === x.name && p.slot !== 'BENCH' && p.slot !== 'IR'; }); });
      if (!starters.length) { r.cmp = { available: false, reason: 'No starter at this position.' }; return; }
      var w = starters.reduce(function (a, b) { return b.rank > a.rank ? b : a; }), slot = (data.roster.filter(function (p) { return p.name === w.name; })[0] || {}).slot, diff = w.rank - r.rank;
      r.cmp = { available: true, worstName: w.name, worstRank: w.rank, worstLetter: w.letter, worstSlot: slot, diff: diff, outranks: diff > 0, left: 0, text: diff > 0 ? 'Ranks ' + diff + (diff === 1 ? ' spot' : ' spots') + ' higher' : 'Ranks ' + (-diff) + (diff === -1 ? ' spot' : ' spots') + ' lower' };
      if (diff > 0) r.outranks = true;
    });
    return rows;
  }
  function tiersMock(m) {
    var all = tiersCache[m.mode] = tiersCache[m.mode] || tiersBuild(m.mode), q = (m.q || '').toLowerCase();
    var rows = all.filter(function (r) {
      return (!q || r.name.toLowerCase().indexOf(q) >= 0) && (m.pos === 'All' || r.pos === m.pos) && (m.roster === 'all' || (m.roster === 'rostered' ? r.status === 'mine' || r.status === 'rostered' : r.status === 'free'));
    });
    rows.sort(m.sort === 'name' ? function (a, b) { return a.name.localeCompare(b.name); } : function (a, b) { return a.rank - b.rank; });
    return { mode: m.mode, positions: Object.keys(CUTS), rows: rows, total: all.length, shown: rows.length, lastOk: Date.now() - 3 * 3600000, source: 'cached', banner: mode === 'tiersfail' ? { kind: 'failed', at: Date.now() } : null, busy: false, nextManualMs: null, freeLoaded: true, sample: all.length };
  }
  function load() {
    if (mode === 'setup') { FF.bridge.receive({ type: 'state', status: { signedIn: false, leagueSet: false, leagueId: 0, teamId: 0, year: 2026, loading: false, error: null, errorKind: null, fetchedAt: null }, snapshot: null }); return; }
    fetch('mock-data.json').then(function (r) { return r.json(); }).then(function (d) {
      data = d;
      if (!d.rosters) { // preview only: reuse the two sample rosters for every team
        d.rosters = {}; d.teams.forEach(function (t, i) { d.rosters[t.id] = t.id === d.myTeamId ? d.roster : (i % 2 ? d.opponentRoster : d.roster).map(function (p, j) { return Object.assign({}, p, { id: p.id + t.id * 100 + j }); }); });
      }
      if (!d.notifications || !d.notifications.length) d.notifications = [{ text: d.roster[3].name + ' (' + d.roster[3].pos + '): Healthy → Questionable', time: Date.now() - 600000, read: false }, { text: d.roster[6].name + ' is on a bye this week', time: Date.now() - 86400000, read: true }];
      if (!d.matchupRatings) { // made-up ratings for the preview only
        d.matchupRatings = {}; var abbrs = Object.keys(d.proTeams);
        ['QB', 'RB', 'WR', 'TE', 'K', 'D/ST'].forEach(function (pos, pi) { d.matchupRatings[pos] = {}; abbrs.forEach(function (a, i) { d.matchupRatings[pos][a] = { average: 5 + ((i * 7 + pi * 3) % 20) / 2, rank: 1 + ((i * 5 + pi * 11) % 32) }; }); });
      }
      if (mode === 'loading') FF.bridge.receive({ type: 'state', status: status({ loading: true, fetchedAt: null }), snapshot: null });
      else if (mode === 'error') FF.bridge.receive({ type: 'state', status: status({ error: 'Could not reach ESPN (NameResolutionFailure). Check your internet and try again.', errorKind: 'network' }), snapshot: d });
      else if (mode === 'auth') FF.bridge.receive({ type: 'state', status: status({ error: 'ESPN rejected your sign-in. Sign in to ESPN again in Settings.', errorKind: 'auth' }), snapshot: null });
      else FF.bridge.receive({ type: 'state', status: status(), snapshot: d });
    }).catch(function () {
      FF.bridge.receive({ type: 'state', status: { signedIn: true, leagueSet: true, leagueId: 1, teamId: 0, year: 2026, loading: false, error: 'The preview needs mock-data.json and a local web server (the file cannot be loaded from a plain file).', errorKind: 'format', fetchedAt: null }, snapshot: null });
    });
  }

  FF.mock = {
    handle: function (m) {
      if (m.cmd === 'ready' || m.cmd === 'refresh') { load(); return; }
      if (m.cmd === 'gameExtra') {   // preview only: sample numbers for simulated games, same shape C# sends
        setTimeout(function () { FF.bridge.receive({ type: 'gameExtra', gameId: m.gameId, stats: [
          { key: 'totalYards', label: 'Total Yards', away: '324', home: '178' }, { key: 'netPassingYards', label: 'Passing', away: '252', home: '110' }, { key: 'rushingYards', label: 'Rushing', away: '72', home: '68' },
          { key: 'firstDowns', label: '1st Downs', away: '17', home: '12' }, { key: 'turnovers', label: 'Turnovers', away: '3', home: '1' }, { key: 'totalPenaltiesYards', label: 'Penalties', away: '7-55', home: '3-34' },
          { key: 'thirdDownEff', label: '3rd Down', away: '3-13', home: '5-15' }, { key: 'fourthDownEff', label: '4th Down', away: '0-1', home: '0-0' }, { key: 'redZoneAttempts', label: 'Red Zone', away: '1-2', home: '0-1' }, { key: 'possessionTime', label: 'Possession', away: '32:02', home: '26:28' }],
          injuries: [{ team: 'away', abbr: 'AWY', name: 'Sample Receiver', pos: 'WR', status: 'Out', detail: 'Knee', at: new Date(Date.now() - 600000).toISOString() }, { team: 'home', abbr: 'HME', name: 'Sample Lineman', pos: 'OT', status: 'Questionable', detail: 'Ankle', at: new Date(Date.now() - 1500000).toISOString() }] }); }, 200);
        return;
      }
      if (m.cmd === 'weather' && m.reqId) { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: { GB: { dome: false, temp: 24, wind: 21, precip: 30 }, BUF: { dome: false, temp: 31, wind: 12, precip: 70 }, DET: { dome: true } } }); return; }
      if (m.cmd === 'notify') { return; }
      if (m.cmd === 'checkUpdate' && m.reqId) { var up = /[?&]update=1/.test(location.search); FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: up ? { current: '1.0.0', available: true, version: '1.1.0', size: 4400000, page: 'https://github.com/buzzeebee/FantasyManager/releases/tag/v1.1.0', error: null, notes: '## What is new\n- Update popup: the app tells you when a new version is out\n- **Faster** lineup checks\n- Fixed the lock countdown showing minutes too early\n\nThanks for testing.' } : { current: '1.0.0', available: false, error: null } }); return; }
      if (m.cmd === 'installUpdate' && m.reqId) { setTimeout(function () { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: false, error: 'Preview only: the real app installs the update here.' }); }, 1200); return; }
      if (m.cmd === 'markRead') { if (data) { data.notifications.forEach(function (n) { n.read = true; }); FF.bridge.receive({ type: 'state', status: status(), snapshot: data }); } return; }
      if (m.cmd === 'signin' || m.cmd === 'signout' || m.cmd === 'saveSettings') { FF.toast('ok', 'Preview only: this works in the real app.'); return; }
      if (m.cmd === 'getPack' && m.reqId) {
        ['Reading your ESPN league...', 'Checking game-day weather...', 'Reading the news...'].forEach(function (s, i) { setTimeout(function () { FF.bridge.receive({ type: 'progress', text: s }); }, 300 * (i + 1)); });
        setTimeout(function () { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: { text: 'SAMPLE DATA PACK (preview only) - WEEK 14 ...', folder: 'the briefs folder' } }); }, 1300); return;
      }
      if (m.cmd === 'copyPack' && m.reqId) { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true }); return; }
      if (m.cmd === 'playerCard' && m.reqId && data) {
        var pl = data.roster.concat(data.opponentRoster).filter(function (p) { return p.id === m.id; })[0] || null, log = [];
        for (var s = data.league.season; s >= data.league.season - 1; s--) for (var w = (s === data.league.season ? data.league.week - 1 : 17); w >= 1; w--) {
          var played = w % 7 !== 0, pts = played ? Math.round((6 + ((w * 37 + s) % 17)) * 10) / 10 : 0;
          log.push({ season: s, week: w, points: pts, played: played, stats: played ? { tgt: 4 + w % 6, rec: 2 + w % 5, recYds: 20 + (w * 13) % 70, recTd: w % 4 === 0 ? 1 : 0, rushYds: 0 } : {} });
        }
        setTimeout(function () { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: { player: pl, log: log, news: [{ headline: 'Limited in practice Thursday with a hamstring issue.', story: 'Preview sample. He was listed as limited and is expected to test it again Friday.', time: Date.now() - 7200000 }, { headline: 'Full practice participant Wednesday.', story: 'Preview sample.', time: Date.now() - 100000000 }] } }); }, 200); return;
      }
      if ((m.cmd === 'search' || m.cmd === 'freeAgents') && m.reqId && data) {
        var pool = data.roster.concat(data.opponentRoster).map(function (p, i) { return Object.assign({}, p, { slot: '', status: i % 3 ? 'ONTEAM' : 'FREEAGENT', onTeamId: i % 3 ? 2 : 0 }); });
        var q = (m.q || '').toLowerCase();
        var rows = m.cmd === 'search' ? pool.filter(function (p) { return p.name.toLowerCase().indexOf(q) >= 0; }) : pool.filter(function (p) { return !p.onTeamId && (!m.pos || p.pos === m.pos); });
        setTimeout(function () { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: rows }); }, 200); return;
      }
      if (m.cmd === 'previewLineup' && m.reqId) { // preview only: understands "SLOT: Name" lines against the sample roster
        var lines = (m.text || '').split(/\r?\n/), at = -1; lines.forEach(function (l, i) { if (/lineup block/i.test(l)) at = i; });
        if (at < 0) { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: false, error: 'No LINEUP BLOCK found. Ask Claude to end its reply with a line LINEUP BLOCK followed by one SLOT: Player line per slot.' }); return; }
        var wantNames = lines.slice(at + 1).map(function (l) { return (l.split(':')[1] || '').trim().toLowerCase(); }).filter(Boolean), swaps = [], want = [];
        data.roster.forEach(function (p) {
          var inBlock = wantNames.indexOf(p.name.toLowerCase()) >= 0;
          if (p.slot === 'BENCH' && inBlock) { swaps.push({ name: p.name, from: 'BENCH', to: 'FLEX' }); want.push({ id: p.id, slot: 'FLEX' }); }
          if (p.slot === 'FLEX' && !inBlock) { swaps.push({ name: p.name, from: 'FLEX', to: 'BENCH' }); want.push({ id: p.id, slot: 'BENCH' }); }
        });
        FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: { swaps: swaps, want: want } }); return;
      }
      if (m.cmd === 'setLineup' && m.reqId) { // preview only: pretend ESPN accepted, nothing changes
        setTimeout(function () { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: { verified: true } }); }, 600); return;
      }
      if (m.cmd === 'tiersSeen' || (m.cmd === 'tiersRefresh' && m.reqId)) { if (m.reqId) FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: { started: false, reason: 'recent' } }); return; }
      if (m.cmd === 'tiersView' && m.reqId && data) { setTimeout(function () { FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: true, data: tiersMock(m) }); }, 120); return; }
      if (m.reqId) FF.bridge.receive({ type: 'response', reqId: m.reqId, ok: false, error: 'Not available in the standalone preview.' });
    }
  };
})();

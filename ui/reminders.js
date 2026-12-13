// Kickoff reminders: 30 minutes before a starter's game, say so if that starter is out, injured or on a bye.
// Shows a toast and a Windows balloon (the balloon works with the window minimised). One reminder per player per week.
(function () {
  'use strict';
  var FF = window.FF, KEY = 'ff.remind', LEAD = 30 * 60000;
  var R = FF.remind = {
    on: function () { try { return localStorage.getItem(KEY) !== '0'; } catch (e) { return true; } },
    set: function (v) { try { localStorage.setItem(KEY, v ? '1' : '0'); } catch (e) { } }
  };
  function isStarter(p) { return p.slot !== 'BENCH' && p.slot !== 'IR'; }
  function kind(p) {
    if (p.bye) return 'bye';
    var s = String(p.injury || '').toUpperCase();
    if (s === 'OUT' || s === 'INJURY_RESERVE' || s === 'SUSPENSION') return 'out';
    return s === 'QUESTIONABLE' || s === 'DOUBTFUL' ? 'q' : null;
  }
  function seen(k) { try { return localStorage.getItem(k) === '1'; } catch (e) { return true; } }
  function mark(k) { try { localStorage.setItem(k, '1'); } catch (e) { } }

  R.check = function () {
    var snap = FF.state && FF.state.snapshot;
    if (!R.on() || !snap || !snap.roster) return [];
    var now = Date.now(), first = null, out = [];
    snap.roster.forEach(function (p) { if (p.opp && p.opp.date && p.opp.date > now - 3600000 && (first == null || p.opp.date < first)) first = p.opp.date; });
    snap.roster.filter(isStarter).forEach(function (p) {
      var k = kind(p); if (!k) return;
      var at = p.bye ? first : p.opp && p.opp.date;                       // a bye has no kickoff: use the first game on your roster
      if (!at || at < now || at - now > LEAD) return;
      var key = 'ff.remind.' + snap.league.season + '.' + snap.league.week + '.' + p.id + '.' + k;
      if (seen(key)) return;
      mark(key);
      var mins = Math.max(1, Math.round((at - now) / 60000));
      var why = k === 'bye' ? 'is on a bye' : k === 'out' ? 'is listed ' + p.injury : 'is listed ' + p.injury + ' (not confirmed)';
      out.push('Kickoff in ' + mins + ' min: ' + p.name + ' (' + p.pos + ') ' + why + ' and is in your ' + p.slot + ' slot. Check your lineup.');
    });
    out.forEach(function (t) { FF.toast('error', t); FF.bridge.send('notify', { text: t }); if (FF.watch) FF.watch('REMINDER ' + t); });
    return out;
  };
  setInterval(R.check, 30000);
  FF.on('state', function () { setTimeout(R.check, 500); });
})();

// Settings: ESPN sign-in, league address, season, connection status. Never shows cookies.
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui;
  var draft = { url: '', year: null };   // typed text survives re-renders

  function row(label, value) { return [h('div', { class: 'k' }, label), h('div', null, value)]; }


  // Game effects: celebrations and animated notifications on the Games tab data. Live scores keep updating when this is off.
  function effectsCard() {
    var box = h('input', { type: 'checkbox', id: 'fx-on' });
    box.checked = FF.fx.enabled();
    box.addEventListener('change', function () { FF.fx.setEnabled(box.checked); });
    var arc = h('input', { type: 'checkbox', id: 'fx-arc' }); arc.checked = FF.fx.arcsEnabled();
    arc.addEventListener('change', function () { FF.fx.setArcs(arc.checked); });
    var snd = h('input', { type: 'checkbox', id: 'fx-snd' }); snd.checked = FF.sfx.enabled();
    snd.addEventListener('change', function () { FF.sfx.setEnabled(snd.checked); if (snd.checked) FF.sfx.play('nice'); });
    var voice = h('input', { type: 'checkbox', id: 'fx-voice' }); voice.checked = FF.sfx.voiceOn();
    voice.addEventListener('change', function () { FF.sfx.setVoice(voice.checked); if (voice.checked) FF.sfx.say('Touchdown! Your player.'); });
    var vol = h('input', { type: 'range', min: '0', max: '100', value: String(Math.round(FF.sfx.volume() * 100)), style: { width: '160px' } });
    vol.addEventListener('change', function () { FF.sfx.setVolume(vol.value / 100); FF.sfx.play('nice'); });
    function sw(id, label, get, set) { var c = h('input', { type: 'checkbox', id: id }); c.checked = get(); c.addEventListener('change', function () { set(c.checked); }); return h('label', { class: 'switchrow', for: id }, c, h('span', null, label)); }
    function opt(n, label) { return sw('fxo-' + n, label, function () { return FF.fx.opt(n); }, function (on) { FF.fx.setOpt(n, on); }); }
    function slider(min, max, step, val, onset) { var r = h('input', { type: 'range', min: String(min), max: String(max), step: String(step), value: String(val), style: { width: '160px' } }); r.addEventListener('change', function () { onset(parseFloat(r.value)); }); return r; }
    var vsel = h('select', { class: 'input', style: { maxWidth: '320px' } });
    function fillVoices() {
      var vs = FF.sfx.voices(), cur = FF.sfx.pickVoice();
      vsel.replaceChildren.apply(vsel, vs.length ? vs.map(function (v) { var o = h('option', { value: v.name }, v.name + (v.localService ? '' : ' (online)')); if (cur && cur.name === v.name) o.selected = true; return o; }) : [h('option', { value: '' }, 'No voices found')]);
    }
    fillVoices();
    if (window.speechSynthesis) speechSynthesis.addEventListener('voiceschanged', fillVoices);
    vsel.addEventListener('change', function () { FF.sfx.setVoiceName(vsel.value); });
    function sayTest() { FF.sfx.say('Touchdown! Your running back rushes for 35 yards for the touchdown.'); }
    var len = h('div', { class: 'seg' }, [['short', 'Short'], ['normal', 'Normal'], ['long', 'Long']].map(function (p) {
      var b = h('button', { type: 'button', class: FF.fx.len() === p[0] ? 'on' : '', onclick: function () { FF.fx.setLen(p[0]); Array.prototype.forEach.call(len.children, function (x) { x.classList.toggle('on', x === b); }); } }, p[1]);
      return b;
    }));
    var more = h('div', { class: 'grid', style: { marginTop: '4px' } },
      h('h4', { style: { margin: '8px 0 0' } }, 'What celebrates'),
      opt('scenes', 'Different full-screen scene for each kind of touchdown (off = the plain searchlight one for all)'),
      opt('mon', 'Full-screen celebration for 50+ yard plays (off = a big banner instead)'),
      opt('plays', 'Banners for 20+ yard plays'),
      opt('fg', 'Banner for field goals'),
      opt('turnovers', 'Banner for turnovers'),
      h('h4', { style: { margin: '8px 0 0' } }, 'How it looks'),
      opt('shake', 'Screen shake on rushing and defensive touchdowns'),
      opt('confetti', 'Confetti'),
      opt('pixel', 'Pixel-art effects on touchdowns: ground slam, lightning, fireworks, confetti (from the pixelfx library)'),
      opt('fireworks', 'Fireworks on touchdowns of 40+ yards'),
      h('label', { class: 'switchrow' }, h('span', null, 'Touchdown length'), len),
      h('h4', { style: { margin: '8px 0 0' } }, 'Announcer voice'),
      h('label', { class: 'switchrow' }, h('span', null, 'Voice'), vsel),
      h('label', { class: 'switchrow' }, h('span', null, 'Speed'), slider(0.6, 1.6, 0.05, FF.sfx.voiceRate(), function (v) { FF.sfx.setVoiceRate(v); sayTest(); })),
      h('label', { class: 'switchrow' }, h('span', null, 'Pitch'), slider(0.5, 1.6, 0.05, FF.sfx.voicePitch(), function (v) { FF.sfx.setVoicePitch(v); sayTest(); })),
      sw('fx-hype', 'Hyped delivery: the call ("Touchdown!") is louder and higher than the rest', function () { return FF.sfx.voiceHype(); }, function (on) { FF.sfx.setVoiceHype(on); }),
      h('p', { class: 'muted' }, 'The list is whatever voices Windows gives this app, so the best ones (marked Natural or online) only appear if your PC has them. Plain Windows voices sound robotic whatever the settings.'),
      h('div', { class: 'row-actions' }, ui.button('Test the voice', sayTest)));
    return ui.card('Game effects', h('div', { class: 'grid' },
      h('p', null, 'When one of your starters scores, the whole app celebrates with sound, whatever page you are on. Their 20+ yard plays get a banner that grows with the yardage, and a 50+ yard play gets a full-screen celebration. Turnovers get a red banner. Turn this off and live scores, plays and points still update; only the animations and sounds stop.'),
      h('label', { class: 'switchrow', for: 'fx-on' }, box, h('span', null, 'Celebrations and animated notifications')),
      h('label', { class: 'switchrow', for: 'fx-arc' }, arc, h('span', null, 'Pass arcs on the field (a completed pass is drawn from the line of scrimmage to where the play ended)')),
      h('label', { class: 'switchrow', for: 'fx-snd' }, snd, h('span', null, 'Sound effects')),
      h('label', { class: 'switchrow', for: 'fx-voice' }, voice, h('span', null, 'Announcer: says the player and the play out loud')),
      h('label', { class: 'switchrow' }, h('span', null, 'Volume'), vol),
      more,
      FF.fx.reduced() ? h('p', { class: 'muted' }, 'Windows is set to reduce motion, so celebrations use simple static banners: no confetti, shaking or flashing.') : null,
      h('div', { class: 'row-actions' },
        [['Rushing TD', 'rushTd'], ['Passing TD', 'passTd'], ['Defensive TD', 'defTd'], ['Long TD (62 yd)', 'longTd'], ['20+ yard play', 'nice'], ['30+ yard play', 'big'], ['40+ yard play', 'huge'], ['50+ yard play', 'mon'], ['Field goal', 'fieldGoal'], ['Interception', 'turnover'], ['Fumble', 'fumble']].map(function (p) {
          return ui.button(p[0], function () { FF.fx.preview(p[1]); });
        }))));
  }

  FF.pages.settings = {
    render: function (state) {
      var st = state.status || {}, snap = state.snapshot;
      if (draft.year == null) draft.year = String(st.year || new Date().getFullYear());

      var conn = st.loading ? 'Updating…' : st.error ? 'Last update failed' : snap ? 'Connected' : st.signedIn && st.leagueSet ? 'Not loaded yet' : 'Setup needed';
      var connCls = st.error ? 'bad' : snap ? 'good' : 'muted';
      var leagueText = snap ? snap.league.name + ' · season ' + snap.league.season + ' · week ' + snap.league.week
        : st.leagueSet ? 'League ' + st.leagueId + ', team ' + st.teamId : 'Not set';

      var account = h('div', { class: 'row-actions' },
        h('span', { class: st.signedIn ? 'good' : 'warn' }, st.signedIn ? 'Signed in' : 'Not signed in'),
        st.signedIn ? ui.button('Sign out', function () { FF.bridge.send('signout'); }, { icon: 'logout', danger: true })
                    : ui.button('Sign in to ESPN', function () { FF.bridge.send('signin'); }, { icon: 'login', primary: true }));

      var statusCard = ui.card('Connection', h('div', { class: 'kv' },
        row('ESPN account', account),
        row('League', leagueText),
        row('Status', h('span', { class: connCls }, conn)),
        row('Last updated', snap ? FF.fmt.ago(st.fetchedAt) : FF.fmt.dash),
        row('Data', ui.button(st.loading ? 'Updating…' : 'Refresh league data', function () { FF.bridge.send('refresh'); }, { icon: 'refresh', disabled: st.loading || !st.signedIn || !st.leagueSet }))));

      var url = h('input', { class: 'input', type: 'text', placeholder: st.leagueSet ? 'Saved: league ' + st.leagueId + ', team ' + st.teamId + '. Paste a new address to change it.' : 'https://fantasy.espn.com/football/team?leagueId=…&teamId=…', value: draft.url, spellcheck: 'false' });
      url.addEventListener('input', function () { draft.url = url.value; });
      var year = h('input', { class: 'input', type: 'number', min: '2019', max: '2100', value: draft.year, style: { width: '120px' } });
      year.addEventListener('input', function () { draft.year = year.value; });
      var save = ui.button('Save', function () {
        FF.bridge.send('saveSettings', { leagueUrl: draft.url, year: parseInt(draft.year, 10) || 0 });
        draft.url = '';
      }, { primary: true });

      var leagueCard = ui.card('League', h('div', { class: 'grid' },
        h('div', { class: 'field' }, h('label', null, 'Team page address'), url,
          h('div', { class: 'hint' }, 'On espn.com open your team page, copy the address from the browser bar and paste it here. The league and team numbers are read from it.')),
        h('div', { class: 'field' }, h('label', null, 'Season'), year),
        h('div', { class: 'row-actions' }, save)));

      var help = !st.error && !st.signedIn ? h('div', { class: 'banner' }, FF.icon('alert'), h('div', { class: 'grow' },
        'Start here: sign in to ESPN, paste your team page address, then save. Nothing is sent anywhere except to ESPN.')) : null;

      return h('div', { class: 'page' },
        ui.pageHead('Settings', 'Connect your ESPN account and league.'),
        ui.errorBanner(st, !!snap), help,
        h('div', { class: 'grid cols-2', style: { alignItems: 'start' } }, statusCard, leagueCard),
        h('div', { style: { marginTop: '16px' } }, effectsCard()),
        h('div', { style: { marginTop: '16px' } }, ui.card('Reminders', h('div', { class: 'grid' }, h('p', { class: 'muted' }, 'Thirty minutes before kickoff, a pop-up and a Windows notification tell you if one of your starters is out, injured or on a bye. The app has to be open.'), (function () { var c = h('input', { type: 'checkbox', id: 'rm-on' }); c.checked = FF.remind.on(); c.addEventListener('change', function () { FF.remind.set(c.checked); }); return h('label', { class: 'switchrow', for: 'rm-on' }, c, h('span', null, 'Kickoff reminders')); })()))),
        h('div', { style: { marginTop: '16px' } }, ui.card('Updates', h('div', { class: 'grid' },
          h('p', { class: 'muted' }, 'The app looks for a newer version on GitHub when it starts and every few hours. You choose when to install it. Installing closes the app and opens it again.' + (st.version ? ' You have version ' + st.version + '.' : '')),
          (function () { var c = h('input', { type: 'checkbox', id: 'upd-on' }); c.checked = FF.update.on(); c.addEventListener('change', function () { FF.update.set(c.checked); }); return h('label', { class: 'switchrow', for: 'upd-on' }, c, h('span', null, 'Check for updates')); })(),
          h('div', { class: 'row-actions' }, ui.button('Check now', function () { FF.update.check(true); }, { icon: 'refresh' }))))),
        h('div', { style: { marginTop: '16px' } }, ui.card('Notifications and privacy', h('div', { class: 'grid' },
          h('p', null, 'The bell lists changes to your own players only: an injury status change, or a player going on a bye. Your data refreshes every 15 minutes while the app is open, and the bell compares each refresh with the last one, so an unchanged status never repeats.'),
          h('p', { class: 'muted' }, 'This app reads your league from ESPN. The only thing it ever changes is which of your players start or sit this week, and only after you click Confirm or Apply. It never claims players, makes trades or posts anything. Your ESPN sign-in is stored encrypted on this PC, and signing out removes it along with the saved notification history.')))));
    }
  };
})();

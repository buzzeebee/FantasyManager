// Sound effects, synthesized live with the Web Audio API. No audio files, nothing downloaded.
// FF.sfx.play(name) where name is one of: td, tdLong, mon, huge, big, nice, turnover, otherTd, reversed.
(function () {
  'use strict';
  var FF = window.FF;
  var KEY_ON = 'ff.sound', KEY_VOL = 'ff.volume', KEY_VOICE = 'ff.voice', KEY_VNAME = 'ff.voiceName', KEY_VRATE = 'ff.voiceRate', KEY_VPITCH = 'ff.voicePitch', KEY_VHYPE = 'ff.voiceHype';
  var ctx = null, master = null, noiseBuf = null;

  function store(k, v) { try { if (v === undefined) return localStorage.getItem(k); localStorage.setItem(k, v); } catch (e) { /* storage unavailable: setting lasts for this session only */ } return null; }
  var mem = { on: true, vol: 0.7, voice: true };

  var sfx = FF.sfx = {
    enabled: function () { var v = store(KEY_ON); return v == null ? mem.on : v !== 'off'; },
    setEnabled: function (on) { mem.on = !!on; store(KEY_ON, on ? 'on' : 'off'); },
    volume: function () { var v = parseFloat(store(KEY_VOL)); return isNaN(v) ? mem.vol : Math.max(0, Math.min(1, v)); },
    voiceOn: function () { var v = store(KEY_VOICE); return v == null ? mem.voice : v !== 'off'; },
    setVoice: function (on) { mem.voice = !!on; store(KEY_VOICE, on ? 'on' : 'off'); if (!on && window.speechSynthesis) speechSynthesis.cancel(); },
    // Spoken announcement with the Windows voice. Needs both sound and voice switched on. Only the newest line is spoken.
    say: function (text, delayMs) {
      if (!sfx.enabled() || !sfx.voiceOn() || !text || !window.speechSynthesis) return;
      setTimeout(function () {
        try {
          speechSynthesis.cancel();
          var v = sfx.pickVoice(), rate = sfx.voiceRate(), pitch = sfx.voicePitch(), vol = Math.min(1, sfx.volume() + 0.2);
          function utter(t, r, p, vl) { var u = new SpeechSynthesisUtterance(t); u.onstart = function () { FF.watch && FF.watch('  voice says: ' + t.slice(0, 60)); }; u.onerror = function (ev) { FF.watch && FF.watch('  VOICE ERROR ' + ev.error); }; u.rate = r; u.pitch = p; u.volume = vl; if (v) u.voice = v; speechSynthesis.speak(u); }
          var m = /^([^!.]{3,30}!)\s+(.+)$/.exec(text);
          if (sfx.voiceHype() && m) { utter(m[1], Math.min(2, rate * 0.95), Math.min(2, pitch + 0.3), 1); utter(m[2], rate, pitch, vol); }   // the call ("Touchdown!") is louder and higher, the rest is the play
          else utter(text, rate, pitch, vol);
        } catch (e) { console.error(e); }
      }, delayMs || 0);
    },
    // Voices Windows offers to this page. Natural/online voices sound best, so they sort first.
    voices: function () {
      if (!window.speechSynthesis) return [];
      var vs = speechSynthesis.getVoices().filter(function (v) { return /^en/i.test(v.lang); });
      function score(v) { return (/natural/i.test(v.name) ? 4 : 0) + (/online/i.test(v.name) ? 2 : 0) + (v.localService ? 0 : 1); }
      return vs.sort(function (a, b) { return score(b) - score(a) || a.name.localeCompare(b.name); });
    },
    pickVoice: function () {
      var n = store(KEY_VNAME), vs = sfx.voices();
      for (var i = 0; i < vs.length; i++) if (vs[i].name === n) return vs[i];
      return vs[0] || null;
    },
    voiceName: function () { return store(KEY_VNAME) || ''; },
    setVoiceName: function (n) { store(KEY_VNAME, n || ''); },
    voiceRate: function () { var v = parseFloat(store(KEY_VRATE)); return isNaN(v) ? 1.05 : Math.max(0.6, Math.min(1.6, v)); },
    setVoiceRate: function (v) { store(KEY_VRATE, String(v)); },
    voicePitch: function () { var v = parseFloat(store(KEY_VPITCH)); return isNaN(v) ? 0.95 : Math.max(0.5, Math.min(1.6, v)); },
    setVoicePitch: function (v) { store(KEY_VPITCH, String(v)); },
    voiceHype: function () { return store(KEY_VHYPE) !== 'off'; },
    setVoiceHype: function (on) { store(KEY_VHYPE, on ? 'on' : 'off'); },
    setVolume: function (v) { mem.vol = v; store(KEY_VOL, String(v)); if (master) master.gain.value = v; },
    // test hook: an analyser on the output, so a test can check that a sound is really audible
    tap: function () { if (!boot()) return null; var a = ctx.createAnalyser(); a.fftSize = 1024; master.connect(a); return a; },
    play: function (name, lead) {
      if (!sfx.enabled() || !SOUNDS[name]) return;
      if (!boot()) return;
      var go = function () { try { var t = ctx.currentTime + 0.02; if (lead) { whoosh(t, 0.5, 0.25); t += 0.45; } SOUNDS[name](t); } catch (e) { console.error(e); } };
      if (ctx.state === 'suspended') ctx.resume().then(go, function () { }); else go();
    }
  };

  function boot() {
    if (ctx) return true;
    var AC = window.AudioContext || window.webkitAudioContext;
    if (!AC) return false;
    ctx = new AC();
    var comp = ctx.createDynamicsCompressor();
    master = ctx.createGain(); master.gain.value = sfx.volume();
    master.connect(comp); comp.connect(ctx.destination);
    var n = ctx.sampleRate * 2; noiseBuf = ctx.createBuffer(1, n, ctx.sampleRate);
    var d = noiseBuf.getChannelData(0); for (var i = 0; i < n; i++) d[i] = Math.random() * 2 - 1;
    return true;
  }
  // Browsers may keep audio suspended until the first click or key press; unlock on that.
  function unlock() { if (boot() && ctx.state === 'suspended') ctx.resume(); }
  ['pointerdown', 'keydown'].forEach(function (ev) { window.addEventListener(ev, unlock, { once: true, capture: true }); });

  // ---------- building blocks ----------
  var NOTE = { C4: 261.63, E4: 329.63, G4: 392, A4: 440, C5: 523.25, D5: 587.33, E5: 659.25, G5: 783.99, A5: 880, C6: 1046.5, E6: 1318.5, G6: 1568, C3: 130.81, G3: 196 };
  function tone(f, t, dur, o) {
    o = o || {};
    var osc = ctx.createOscillator(), g = ctx.createGain(), nodes = osc;
    osc.type = o.type || 'sine'; osc.frequency.setValueAtTime(f, t);
    if (o.to) osc.frequency.exponentialRampToValueAtTime(o.to, t + dur);
    if (o.detune) osc.detune.value = o.detune;
    var peak = o.gain == null ? 0.25 : o.gain, a = o.attack == null ? 0.01 : o.attack;
    g.gain.setValueAtTime(0.0001, t); g.gain.exponentialRampToValueAtTime(peak, t + a);
    g.gain.setValueAtTime(peak, t + Math.max(a, dur * (o.hold == null ? 0.4 : o.hold)));
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    if (o.lp) { var lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.setValueAtTime(o.lp, t); if (o.lpTo) lp.frequency.exponentialRampToValueAtTime(o.lpTo, t + dur); osc.connect(lp); lp.connect(g); } else osc.connect(g);
    g.connect(master); osc.start(t); osc.stop(t + dur + 0.05);
  }
  // Brass-ish: two detuned saws through a lowpass that opens.
  function brass(f, t, dur, gain) {
    tone(f, t, dur, { type: 'sawtooth', gain: gain || 0.14, attack: 0.04, lp: 700, lpTo: 3200, detune: -6 });
    tone(f, t, dur, { type: 'sawtooth', gain: (gain || 0.14) * 0.8, attack: 0.04, lp: 700, lpTo: 3200, detune: 7 });
  }
  function noise(t, dur, o) {
    o = o || {};
    var src = ctx.createBufferSource(), f = ctx.createBiquadFilter(), g = ctx.createGain();
    src.buffer = noiseBuf; src.loop = true;
    f.type = o.type || 'bandpass'; f.Q.value = o.q || 0.7; f.frequency.setValueAtTime(o.from || 800, t);
    if (o.to) f.frequency.exponentialRampToValueAtTime(o.to, t + dur);
    var peak = o.gain == null ? 0.2 : o.gain, rise = o.rise == null ? dur * 0.3 : o.rise;
    g.gain.setValueAtTime(0.0001, t); g.gain.exponentialRampToValueAtTime(peak, t + Math.max(0.01, rise));
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    src.connect(f); f.connect(g); g.connect(master); src.start(t); src.stop(t + dur + 0.05);
  }
  function boom(t, gain) { tone(110, t, 0.7, { type: 'sine', to: 38, gain: gain || 0.6, attack: 0.005, hold: 0.1 }); noise(t, 0.25, { type: 'lowpass', from: 900, to: 120, gain: (gain || 0.6) * 0.5, rise: 0.01 }); }
  function whoosh(t, dur, gain) { noise(t, dur, { from: 300, to: 5200, q: 1.2, gain: gain || 0.22, rise: dur * 0.8 }); }
  function crowd(t, dur, gain) { noise(t, dur, { from: 500, to: 1500, q: 0.5, gain: gain || 0.18, rise: dur * 0.35 }); noise(t, dur, { from: 1800, to: 2600, q: 0.4, gain: (gain || 0.18) * 0.35, rise: dur * 0.3 }); }
  function ding(f, t, gain) { tone(f, t, 0.9, { type: 'sine', gain: gain || 0.22, attack: 0.004, hold: 0.05 }); tone(f * 2.01, t, 0.5, { type: 'sine', gain: (gain || 0.22) * 0.35, attack: 0.004, hold: 0.05 }); }
  function clap(t, gain) { noise(t, 0.09, { from: 1800, to: 900, q: 0.9, gain: gain || 0.25, rise: 0.003 }); }

  function snare(t, gain) { noise(t, 0.12, { from: 2600, to: 1200, q: 0.8, gain: gain || 0.22, rise: 0.003 }); tone(190, t, 0.1, { type: 'triangle', to: 120, gain: (gain || 0.22) * 0.8, attack: 0.002, hold: 0.1 }); }
  function roll(t, dur, from, to) { var x = 0, step = from; while (x < dur) { snare(t + x, 0.1 + 0.18 * (x / dur)); x += step; step = Math.max(to, step * 0.9); } }
  function airhorn(t, dur, gain) { [440, 554.4, 659.3].forEach(function (f) { tone(f, t, dur, { type: 'sawtooth', gain: (gain || 0.12), attack: 0.02, hold: 0.8, lp: 2400 }); }); }
  function whistle(t, dur, gain) { tone(2900, t, dur, { type: 'sine', gain: gain || 0.13, attack: 0.01, hold: 0.9 }); tone(3000, t, dur, { type: 'sine', gain: (gain || 0.13) * 0.6, attack: 0.01, hold: 0.9 }); }
  function wah(f, t, dur) { tone(f, t, dur, { type: 'sawtooth', to: f * 0.92, gain: 0.16, attack: 0.03, hold: 0.7, lp: 500, lpTo: 1300 }); }

  // ---------- the sounds ----------
  var SOUNDS = {
    // 20+ yard play: whoosh and two bright dings
    nice: function (t) { whoosh(t, 0.35, 0.16); ding(NOTE.E5, t + 0.25); ding(NOTE.A5, t + 0.4); crowd(t + 0.2, 1.0, 0.07); },
    // 30+: whoosh, three rising dings, a clap-roll and some crowd
    big: function (t) {
      whoosh(t, 0.45, 0.2);
      [NOTE.C5, NOTE.E5, NOTE.G5, NOTE.C6].forEach(function (f, i) { ding(f, t + 0.3 + i * 0.1, 0.2); });
      for (var i = 0; i < 4; i++) clap(t + 0.8 + i * 0.07, 0.16);
      crowd(t + 0.3, 1.5, 0.12);
    },
    // 40+: boom, two brass hits, crowd swell
    huge: function (t) {
      whoosh(t, 0.5, 0.24); boom(t + 0.45, 0.5);
      brass(NOTE.G4, t + 0.5, 0.35, 0.13); brass(NOTE.C5, t + 0.85, 0.9, 0.15);
      [NOTE.E6, NOTE.G6].forEach(function (f, i) { ding(f, t + 0.9 + i * 0.12, 0.12); });
      crowd(t + 0.45, 2.0, 0.16);
    },
    // 50+: the big one. Long whoosh, double boom, full brass chord, long roar
    mon: function (t) {
      whoosh(t, 0.8, 0.28); boom(t + 0.75, 0.55); boom(t + 1.0, 0.4);
      [NOTE.C4, NOTE.G4, NOTE.C5, NOTE.E5].forEach(function (f) { brass(f, t + 0.8, 1.9, 0.12); });
      brass(NOTE.G5, t + 1.5, 1.2, 0.1); brass(NOTE.C6, t + 1.9, 0.9, 0.09);
      for (var i = 0; i < 10; i++) ding(NOTE.C6 * (1 + (i % 4) * 0.25), t + 1.0 + i * 0.09, 0.07);
      crowd(t + 0.7, 3.0, 0.2);
    },
    // touchdown: boom, fanfare, cheering, sparkle
    td: function (t) {
      boom(t, 0.9);
      [[NOTE.C5, 0], [NOTE.C5, 0.18], [NOTE.C5, 0.36], [NOTE.E5, 0.54], [NOTE.G5, 0.9]].forEach(function (n) { brass(n[0], t + 0.1 + n[1], n[1] === 0.9 ? 1.5 : 0.22, 0.15); });
      [NOTE.C4, NOTE.G4, NOTE.E5].forEach(function (f) { brass(f / 2, t + 1.0, 1.6, 0.1); });
      for (var i = 0; i < 12; i++) ding(NOTE.C6 * Math.pow(2, (i % 5) / 5), t + 1.0 + i * 0.08, 0.08);
      crowd(t + 0.05, 3.2, 0.3);
      for (var k = 0; k < 6; k++) clap(t + 1.8 + k * 0.11, 0.14);
    },
    // rushing touchdown: stomping drums, a snare roll, then the "Charge!" bugle call over low brass
    tdRush: function (t) {
      [0, 0.22, 0.44].forEach(function (x) { boom(t + x, 0.55); });
      roll(t + 0.6, 0.7, 0.09, 0.03);
      boom(t + 1.3, 0.9);
      [[NOTE.G4, 1.3, 0.18], [NOTE.C5, 1.5, 0.18], [NOTE.E5, 1.7, 0.18], [NOTE.G5, 1.9, 0.5], [NOTE.E5, 2.45, 0.2], [NOTE.G5, 2.7, 1.2]].forEach(function (n) { brass(n[0], t + n[1], n[2], 0.13); });
      [NOTE.C3, NOTE.G3, NOTE.C4].forEach(function (f) { brass(f, t + 1.3, 2.3, 0.1); });
      crowd(t + 1.2, 3.0, 0.22); for (var i = 0; i < 6; i++) clap(t + 2.0 + i * 0.12, 0.14);
    },
    // passing / receiving touchdown: a ball-in-flight sweep, a bright trumpet run, sparkles and a cheer
    tdPass: function (t) {
      whoosh(t, 0.7, 0.28); tone(500, t, 0.7, { type: 'sine', to: 1800, gain: 0.06, attack: 0.05 });
      [NOTE.C5, NOTE.E5, NOTE.G5, NOTE.C6, NOTE.E6].forEach(function (f, i) { brass(f, t + 0.65 + i * 0.1, i === 4 ? 1.6 : 0.2, 0.13); });
      ding(NOTE.G6, t + 1.2, 0.18); ding(NOTE.C6, t + 1.3, 0.18);
      for (var i = 0; i < 14; i++) ding(NOTE.C6 * Math.pow(2, (i % 7) / 7), t + 1.1 + i * 0.07, 0.07);
      crowd(t + 0.7, 3.2, 0.3); boom(t + 0.65, 0.6);
    },
    // defensive touchdown: air horns, a siren and a deep boom
    tdDef: function (t) {
      boom(t, 0.9); airhorn(t + 0.1, 0.6, 0.14); airhorn(t + 0.85, 1.2, 0.14);
      tone(500, t + 0.2, 0.7, { type: 'sine', to: 1100, gain: 0.1, attack: 0.1, hold: 0.9 }); tone(1100, t + 0.9, 0.7, { type: 'sine', to: 500, gain: 0.1, attack: 0.1, hold: 0.9 });
      [NOTE.C3, NOTE.G3].forEach(function (f) { brass(f, t + 0.85, 1.6, 0.12); });
      crowd(t + 0.1, 3.0, 0.3); for (var i = 0; i < 5; i++) clap(t + 1.6 + i * 0.12, 0.13);
    },
    // field goal: a thump, a swish, a ding and polite applause
    fieldGoal: function (t) { boom(t, 0.4); noise(t + 0.45, 0.5, { type: 'highpass', from: 3000, gain: 0.1, rise: 0.15 }); ding(NOTE.G5, t + 1.0, 0.2); ding(NOTE.C6, t + 1.12, 0.2); crowd(t + 0.9, 1.6, 0.12); for (var i = 0; i < 5; i++) clap(t + 1.3 + i * 0.1, 0.1); },
    // interception: referee whistle chirps and a falling buzz
    interception: function (t) { whistle(t, 0.25); whistle(t + 0.35, 0.5); tone(260, t + 0.1, 0.8, { type: 'sawtooth', to: 70, gain: 0.18, lp: 1400, lpTo: 180 }); boom(t + 0.1, 0.4); },
    // fumble: a thud and a sad trombone
    fumble: function (t) { boom(t, 0.5); wah(NOTE.G3, t + 0.2, 0.4); wah(NOTE.G3 * 0.94, t + 0.65, 0.4); wah(NOTE.G3 * 0.88, t + 1.1, 0.4); wah(NOTE.G3 * 0.8, t + 1.55, 1.0); },
    // touchdown of 40+ yards: the touchdown plus a rising sweep ahead of it
    tdLong: function (t) { whoosh(t, 0.5, 0.25); SOUNDS.td(t + 0.45); },
    turnover: function (t) {
      tone(220, t, 0.45, { type: 'sawtooth', to: 80, gain: 0.2, lp: 1500, lpTo: 200 });
      tone(165, t + 0.3, 0.6, { type: 'sawtooth', to: 55, gain: 0.2, lp: 1200, lpTo: 150 });
      boom(t + 0.05, 0.4);
    },
    otherTd: function (t) { ding(NOTE.G5, t, 0.14); ding(NOTE.C6, t + 0.12, 0.14); crowd(t, 0.9, 0.05); },
    reversed: function (t) { tone(660, t, 0.18, { type: 'square', gain: 0.07, lp: 1800 }); tone(495, t + 0.18, 0.18, { type: 'square', gain: 0.07, lp: 1800 }); tone(330, t + 0.36, 0.3, { type: 'square', gain: 0.07, lp: 1800 }); }
  };
})();

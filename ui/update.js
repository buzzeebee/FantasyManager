// Update popup. The app (C#) looks for a newer release on GitHub; this shows what is new and asks before installing.
// The page never gives the app a download address: it can only say "install the release you just found".
(function () {
  'use strict';
  var FF = window.FF, h = FF.h, ui = FF.ui, KEY = 'ff.upd', SKIP = 'ff.upd.skip', EVERY = 6 * 3600000;
  var U = FF.update = { info: null, busy: false, error: null };
  var back = null, dlg = null, opener = null;

  U.on = function () { try { return localStorage.getItem(KEY) !== '0'; } catch (e) { return true; } };
  U.set = function (v) { try { localStorage.setItem(KEY, v ? '1' : '0'); } catch (e) { } };
  function skipped() { try { return localStorage.getItem(SKIP); } catch (e) { return null; } }
  function skip(v) { try { localStorage.setItem(SKIP, v); } catch (e) { } }

  // Release notes are Markdown from GitHub. Shown as plain text only: headings, bullets, paragraphs.
  function notes(text) {
    if (!text) return h('p', { class: 'muted' }, 'No release notes were written for this version.');
    var out = [], list = null;
    String(text).split('\n').forEach(function (raw) {
      var l = raw.replace(/\*\*|__|`/g, '').trim(), m;
      if (!l) { list = null; return; }
      if ((m = /^#{1,6}\s+(.*)$/.exec(l))) { list = null; if (!out.length && /^what('|’)?s new|^what is new/i.test(m[1])) return; out.push(h('h4', { class: 'upd-h' }, m[1])); return; }
      if ((m = /^[-*]\s+(.*)$/.exec(l))) { if (!list) { list = h('ul', { class: 'upd-list' }); out.push(list); } list.appendChild(h('li', null, m[1])); return; }
      list = null; out.push(h('p', null, l));
    });
    return h('div', null, out);
  }
  function size(n) { return n > 0 ? (n / 1048576).toFixed(1) + ' MB' : ''; }

  function focusables() { return Array.prototype.slice.call(dlg.querySelectorAll('button:not([disabled]), [tabindex="0"]')); }
  function onKey(e) {
    if (!dlg) return;
    if (e.key === 'Escape' && !U.busy) { e.preventDefault(); U.close(); return; }
    if (e.key !== 'Tab') return;
    var f = focusables(); if (!f.length) return;
    var i = f.indexOf(document.activeElement);
    if (e.shiftKey && i <= 0) { e.preventDefault(); f[f.length - 1].focus(); }
    else if (!e.shiftKey && i === f.length - 1) { e.preventDefault(); f[0].focus(); }
  }

  function draw() {
    if (!dlg) return;
    var i = U.info;
    dlg.replaceChildren.apply(dlg, [
      h('h2', { id: 'upd-t', class: 'upd-title' }, 'Version ' + i.version + ' is available'),
      h('p', { class: 'muted' }, 'You have version ' + i.current + (size(i.size) ? '. The download is ' + size(i.size) : '') + '.'),
      h('div', { class: 'upd-notes', tabindex: '0', role: 'region', 'aria-label': 'What is new' }, h('h3', { class: 'upd-sub' }, 'What is new'), notes(i.notes)),
      U.busy ? h('p', { class: 'muted', role: 'status' }, 'Downloading and installing. The app closes and opens again by itself when it is done.') : null,
      U.error ? h('div', { class: 'banner err', role: 'alert' }, FF.icon('alert'), h('div', { class: 'grow' }, U.error)) : null,
      h('div', { class: 'row-actions upd-actions' },
        ui.button(U.busy ? 'Installing…' : 'Update now', U.install, { primary: true, disabled: U.busy }),
        ui.button('Later', U.close, { disabled: U.busy }),
        ui.button('Skip this version', function () { skip(i.version); U.close(); }, { disabled: U.busy }),
        i.page ? ui.button('View on GitHub', function () { FF.bridge.send('openLink', { url: i.page }); }, { disabled: U.busy }) : null)
    ].filter(Boolean));
  }

  U.open = function () {
    if (dlg || !U.info) { draw(); return; }
    opener = document.activeElement;
    dlg = h('div', { class: 'upd', role: 'dialog', 'aria-modal': 'true', 'aria-labelledby': 'upd-t' });
    back = h('div', { class: 'upd-back', onclick: function (e) { if (e.target === back && !U.busy) U.close(); } }, dlg);
    document.body.appendChild(back);
    document.addEventListener('keydown', onKey, true);
    draw();
    var p = dlg.querySelector('button'); if (p) p.focus();
  };
  U.close = function () {
    if (back) back.remove();
    document.removeEventListener('keydown', onKey, true);
    back = dlg = null;
    if (opener && opener.focus) { try { opener.focus(); } catch (e) { } }
  };
  U.install = function () {
    U.busy = true; U.error = null; draw();
    FF.bridge.request('installUpdate').then(function () { /* the app closes itself now */ },
      function (e) { U.busy = false; U.error = (e && e.message) || 'The update failed.'; draw(); });
  };

  // manual = from the Settings button: always shows the result
  U.check = function (manual) {
    if (U.busy) return;
    FF.bridge.request('checkUpdate').then(function (r) {
      if (!r) return;
      if (r.available && (manual || skipped() !== r.version)) { U.info = r; U.info.current = r.current; U.error = null; U.open(); }
      else if (manual) FF.toast(r.error ? 'error' : 'ok', r.error || 'You have the latest version (' + r.current + ').');
    }, function (e) { if (manual) FF.toast('error', (e && e.message) || 'Could not check for updates.'); });
  };

  setTimeout(function () { if (U.on()) U.check(false); }, 8000);
  setInterval(function () { if (U.on() && !dlg) U.check(false); }, EVERY);
})();

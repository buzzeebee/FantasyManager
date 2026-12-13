// Plays pixel-art effects from the pixelfx library (MIT, see vendor/pixelfx/LICENSE) as a canvas on top of the celebration layer.
// FF.pfx.play('fireworkBurst', { x: 400, y: 300 })  - x, y are screen pixels of the effect's own origin point (e.g. the burst centre).
import { createFrame, clearFrame, createFx, composite } from './vendor/pixelfx/core/index.js';
import * as fireworkBurst from './vendor/pixelfx/fx/explosions/firework-burst.js';
import * as fireworkRocket from './vendor/pixelfx/fx/explosions/firework-rocket.js';
import * as confetti from './vendor/pixelfx/fx/ui/confetti.js';
import * as groundSlam from './vendor/pixelfx/fx/impacts/ground-slam.js';
import * as lightningStrike from './vendor/pixelfx/fx/lightning/lightning-strike.js';

var MODS = { fireworkBurst: fireworkBurst, fireworkRocket: fireworkRocket, confetti: confetti, groundSlam: groundSlam, lightningStrike: lightningStrike };

window.FF.pfx = {
  // opts: x, y, height (the effect's height as a fraction of the window, default 0.5), delay (seconds), seed, palette. Returns a stop function.
  play: function (name, opts) {
    var mod = MODS[name], host = window.FF.fx && window.FF.fx.host && window.FF.fx.host();
    if (!mod || !host) return function () { };
    opts = opts || {};
    var W = mod.meta.size[0], H = mod.meta.size[1], ox = mod.meta.origin[0], oy = mod.meta.origin[1];
    var k = Math.max(2, Math.round((opts.height || 0.5) * window.innerHeight / H));   // whole screen pixels per art pixel keeps it crisp
    var cv = document.createElement('canvas'); cv.width = W; cv.height = H;
    cv.style.cssText = 'position:absolute;pointer-events:none;image-rendering:pixelated;width:' + W * k + 'px;height:' + H * k + 'px;left:' + Math.round(opts.x - ox * k) + 'px;top:' + Math.round(opts.y - oy * k) + 'px';
    var ctx = cv.getContext('2d'), frame = createFrame(W, H), img = new ImageData(W, H);
    var o = { x: ox, y: oy, seed: opts.seed == null ? Math.floor(Math.random() * 1e6) : opts.seed };
    if (opts.palette) o.palette = opts.palette;                      // an undefined option would overwrite the effect's own colors
    var fx = createFx(mod, o);
    var raf = 0, stopped = false, last = 0;
    function stop() { stopped = true; cancelAnimationFrame(raf); clearTimeout(timer); if (cv.parentNode) cv.remove(); }
    function frameFn(now) {
      if (stopped) return;
      if (!cv.isConnected) { stop(); return; }                       // the celebration layer was cleared
      var dt = last ? Math.min(0.05, (now - last) / 1000) : 1 / 60; last = now;
      fx.update(dt); clearFrame(frame); fx.draw(frame); composite(frame, img.data, null); ctx.putImageData(img, 0, 0);
      if (fx.done()) { stop(); return; }
      raf = requestAnimationFrame(frameFn);
    }
    var timer = setTimeout(function () { if (stopped) return; host.appendChild(cv); raf = requestAnimationFrame(frameFn); }, (opts.delay || 0) * 1000);
    return stop;
  }
};

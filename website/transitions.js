/* One page transition per design. Each has:
   shape(t): the part of the new page that is visible at time t (0 to 1), as an SVG path. It must cover the page at t = 1
             and always use the same commands, so the browser can blend between steps.
   draw(g, t): optional extras painted above both pages. */
const Transitions = (() => {
  const TAU = Math.PI * 2, clamp = v => Math.min(1, Math.max(0, v)), n1 = v => v.toFixed(1);
  const out = t => 1 - (1 - t) ** 3, inOut = t => t < .5 ? 4 * t ** 3 : 1 - (2 - 2 * t) ** 3 / 2;
  const part = (t, start, length) => clamp((t - start) / length);
  const rnd = seed => () => { seed = seed * 16807 % 2147483647; return seed / 2147483647; };
  const poly = pts => 'M' + pts.map(p => n1(p[0]) + ' ' + n1(p[1])).join('L') + 'Z';
  const box = (x, y, w, h) => poly([[x, y], [x + w, y], [x + w, y + h], [x, y + h]]);
  const circle = (x, y, r) => { r = Math.max(r, .1); return `M${n1(x - r)} ${n1(y)}a${n1(r)} ${n1(r)} 0 1 0 ${n1(2 * r)} 0a${n1(r)} ${n1(r)} 0 1 0 ${n1(-2 * r)} 0Z`; };

  const make = {
    // The diamond of the logo opens from the button.
    classic: s => ({ ms: 750, shape(t) { const r = s.far * 1.45 * inOut(t); return poly([[s.x, s.y - r], [s.x + r, s.y], [s.x, s.y + r], [s.x - r, s.y]]); } }),

    // A soft pebble that swells, settles for a moment and fills the page.
    soft: s => ({ ms: 950, shape(t) {
      const r = s.far * 1.25 * (t < .45 ? .2 * (1 + Math.sin(part(t, 0, .45) * Math.PI * 1.5 - Math.PI / 2)) / 1.1 : .18 + .82 * inOut(part(t, .45, .55)));
      const p = []; for (let i = 0; i < 72; i++) { const a = i / 72 * TAU, q = r / (Math.abs(Math.cos(a)) ** 3 + Math.abs(Math.sin(a)) ** 3) ** (1 / 3); p.push([s.x + Math.cos(a) * q, s.y + Math.sin(a) * q]); }
      return poly(p);
    } }),

    // Typed line by line, with the cursor at the end of the line.
    terminal: s => {
      const rows = Math.ceil(s.h / 56), hh = s.h / rows, cell = 28, at = (t, r) => Math.min(s.w, Math.ceil(part(t, r / rows * .72, .28) * s.w / cell) * cell);
      return { ms: 1000, shape: t => Array.from({ length: rows }, (_, r) => box(0, r * hh, at(t, r) + .1, hh + 1)).join(''),
        draw(g, t) { g.fillStyle = s.c.accent; for (let r = 0; r < rows; r++) { const x = at(t, r); if (x > 0 && x < s.w) g.fillRect(x, r * hh + 4, 24, hh - 8); } } };
    },

    // The old page steps back and the new one rises from the dock.
    dock: () => ({ ms: 750, slide: true }),

    // Raindrops land, spread and run together.
    glass: s => {
      const r = rnd(11), cols = 9, rows = 6, drops = [];
      for (let y = 0; y < rows; y++) for (let x = 0; x < cols; x++) drops.push({ x: (x + .15 + r() * .7) / cols * s.w, y: (y + .15 + r() * .7) / rows * s.h, at: y / rows * .3 + r() * .25 });
      const big = Math.hypot(s.w / cols, s.h / rows) * 1.25;
      return { ms: 1200, shape: t => drops.map(d => circle(d.x, d.y, big * (.16 * out(part(t, d.at, .15)) + .84 * inOut(part(t, d.at + .08, .37))))).join(''),
        draw(g, t) { g.lineCap = 'round'; for (const d of drops) { const k = part(t, d.at - .12, .12), q = part(t, d.at, .4);
          if (k > 0 && k < 1) { g.strokeStyle = s.c.accent; g.globalAlpha = .7; g.lineWidth = 2; g.beginPath(); g.moveTo(d.x, d.y - 190 * (1 - k) - 46); g.lineTo(d.x, d.y - 190 * (1 - k)); g.stroke(); }
          if (q > 0 && q < 1) { g.strokeStyle = '#fff'; g.globalAlpha = .5 * (1 - q); g.lineWidth = 2; g.beginPath(); g.arc(d.x, d.y, big * (.16 * out(part(t, d.at, .15)) + .84 * inOut(part(t, d.at + .08, .37))), 0, TAU); g.stroke(); } } } };
    },

    // A flock crosses the page and pulls the night behind it.
    karasu: s => {
      const r = rnd(5), N = 26, jag = Array.from({ length: N + 1 }, () => r() * 130), span = s.w + 420, edge = t => s.w + 210 - span * (.5 - Math.cos(t * Math.PI) / 2);
      const birds = Array.from({ length: 46 }, () => ({ y: r() * s.h, dx: (r() - .42) * 300, size: 26 + r() * 62, f: r() * TAU, v: 26 + r() * 14 }));
      const bird = (g, x, y, z, flap) => { g.save(); g.translate(x, y); g.scale(z / 50, z / 50); const u = flap * 26; g.beginPath(); g.moveTo(-34, 2); g.quadraticCurveTo(-24, -7, -14, -4); g.quadraticCurveTo(-4, -12 - u * .6, 12, -8 - u * 1.7); g.quadraticCurveTo(17, -2 - u * .8, 13, -2); g.lineTo(36, 5); g.lineTo(30, 11); g.quadraticCurveTo(6, 12, 2, 7); g.quadraticCurveTo(0, 10 - u * .5, -9, 7 - u * 1.1); g.quadraticCurveTo(-12, 4, -22, 5); g.closePath(); g.fill(); g.restore(); };
      return { ms: 1150, shape: t => { const e = edge(t), p = [[s.w + 600, -20], [s.w + 600, s.h + 20]]; for (let i = N; i >= 0; i--) p.push([e + jag[i], i / N * (s.h + 40) - 20]); return poly(p); },
        draw(g, t) { const e = edge(t); g.fillStyle = '#08080A'; for (const b of birds) bird(g, e + 60 + b.dx, b.y - Math.sin(t * 4 + b.f) * 18, b.size, Math.sin(t * b.v + b.f)); } };
    },

    // The gate: two red pillars move apart and the new page is behind them.
    torii: s => {
      const half = t => (s.w / 2 + 90) * inOut(part(t, .16, .84));
      return { ms: 1150, shape: t => box(s.w / 2 - half(t), -5, half(t) * 2 + .1, s.h + 10),
        draw(g, t) {
          const drop = out(part(t, 0, .2)), hw = half(t), W = Math.max(46, s.w * .045), y = -s.h * (1 - drop);
          for (const d of [-1, 1]) { const x = s.w / 2 + d * (hw + W / 2) - W / 2, shade = g.createLinearGradient(x, 0, x + W, 0); shade.addColorStop(0, '#E8553A'); shade.addColorStop(1, '#A92A24'); g.fillStyle = shade; g.fillRect(x, y, W, s.h); g.fillStyle = '#1B1420'; g.fillRect(x - 5, y + s.h - 54, W + 10, 54); }
          const lift = -170 * inOut(part(t, .62, .38)) - 170 * (1 - drop), over = hw + W + 70, m = s.w / 2;
          g.fillStyle = '#D2432F'; g.fillRect(m - over + 34, lift + 96, over * 2 - 68, 26);
          g.fillStyle = '#C93C2B'; g.fillRect(m - over + 10, lift + 40, over * 2 - 20, 24);
          g.fillStyle = '#1B1420'; g.beginPath(); g.moveTo(m - over - 24, lift + 2); g.quadraticCurveTo(m, lift + 34, m + over + 24, lift + 2); g.lineTo(m + over, lift + 44); g.quadraticCurveTo(m, lift + 54, m - over, lift + 44); g.closePath(); g.fill();
        } };
    },

    // A cherry blossom opens and lets its petals go.
    sakura: s => {
      const r = rnd(23), petals = Array.from({ length: 70 }, () => ({ a: r() * TAU, d: .25 + r() * .95, z: 9 + r() * 15, f: r() * TAU, c: ['#FFD9E8', '#F9B3D0', '#F39ABF'][Math.floor(r() * 3)] }));
      return { ms: 1200, shape(t) {
          const R = s.far * 1.75 * inOut(t), p = []; for (let i = 0; i < 150; i++) { const a = i / 150 * TAU, u = (i / 30) % 1, k = .6 + .4 * Math.sin(u * Math.PI) ** .7 - .11 * Math.exp(-(((u - .5) / .07) ** 2)), b = a - Math.PI / 2 + t * .9; p.push([s.x + Math.cos(b) * R * k, s.y + Math.sin(b) * R * k]); }
          return poly(p); },
        draw(g, t) { for (const p of petals) { const D = s.far * 1.25 * p.d * out(t), x = s.x + Math.cos(p.a) * D + Math.sin(t * 5 + p.f) * 22, y = s.y + Math.sin(p.a) * D + 150 * t * t;
          g.save(); g.globalAlpha = clamp(t * 8) * (1 - part(t, .68, .32)); g.translate(x, y); g.rotate(p.f + t * 5); g.scale(1, .55 + .4 * Math.sin(t * 9 + p.f)); g.fillStyle = p.c; g.beginPath(); g.moveTo(0, p.z); g.bezierCurveTo(-p.z, p.z * .3, -p.z * .8, -p.z, -p.z * .15, -p.z); g.lineTo(0, -p.z * .7); g.lineTo(p.z * .15, -p.z); g.bezierCurveTo(p.z * .8, -p.z, p.z, p.z * .3, 0, p.z); g.fill(); g.restore(); } } };
    },

    // Fireworks: every burst shows a piece of the new page.
    newyear: s => {
      const r = rnd(7), colors = ['#F5BE4B', '#FF7A7A', '#7FE0B0', '#8FB6FF', '#F7A6E0'];
      const bursts = [[s.x, s.y, 0], [s.w * .74, s.h * .26, .1], [s.w * .3, s.h * .2, .2], [s.w * .86, s.h * .74, .27], [s.w * .5, s.h * .55, .34]].map(([x, y, at], i) => ({ x, y, at, c: colors[i], rays: Array.from({ length: 30 }, (_, k) => ({ a: k / 30 * TAU + r() * .1, d: .72 + r() * .3 })) }));
      const R = Math.min(s.w, s.h) * .42, rad = (b, t) => R * out(part(t, b.at, .3)) + s.far * 1.1 * inOut(part(t, .5 + b.at * .3, .4));
      return { ms: 1300, shape: t => bursts.map(b => circle(b.x, b.y, rad(b, t))).join(''),
        draw(g, t) { g.lineCap = 'round'; for (const b of bursts) { const k = part(t, b.at, .46); if (k <= 0 || k >= 1) continue; g.strokeStyle = g.fillStyle = b.c; g.globalAlpha = 1 - k ** 3; g.lineWidth = 3;
          for (const q of b.rays) { const e = R * 1.18 * q.d * out(k), f = e * (.55 + .4 * k), y = 34 * k * k; g.beginPath(); g.moveTo(b.x + Math.cos(q.a) * f, b.y + Math.sin(q.a) * f + y * .7); g.lineTo(b.x + Math.cos(q.a) * e, b.y + Math.sin(q.a) * e + y); g.stroke(); g.beginPath(); g.arc(b.x + Math.cos(q.a) * e, b.y + Math.sin(q.a) * e + y, 4, 0, TAU); g.fill(); } } } };
    },

    // Jigsaw pieces drop into place, nearest to the button first.
    puzzle: s => {
      const cols = Math.max(4, Math.round(s.w / 170)), rows = Math.max(4, Math.round(s.h / 170)), W = s.w / cols, H = s.h / rows, r = rnd(31), pieces = [];
      const v = {}, h = {}; for (let y = 0; y <= rows; y++) for (let x = 0; x <= cols; x++) { v[x + ',' + y] = r() < .5 ? 1 : -1; h[x + ',' + y] = r() < .5 ? 1 : -1; }
      const tab = Math.min(W, H) * .22;
      // One side from a to b as three curves: flat, knob, flat. dir 0 keeps the page edge straight.
      const side = (ax, ay, bx, by, dir) => { const ux = bx - ax, uy = by - ay, l = Math.hypot(ux, uy), nx = uy / l * tab * dir, ny = -ux / l * tab * dir, P = (k, m) => [ax + ux * k + nx * m, ay + uy * k + ny * m]; return [P(.14, 0), P(.3, 0), P(.4, .05), P(.26, 1.3), P(.74, 1.3), P(.6, .05), P(.7, 0), P(.86, 0), P(1, 0)]; };
      for (let y = 0; y < rows; y++) for (let x = 0; x < cols; x++) { const L = x * W, T = y * H, Rr = L + W, B = T + H;
        const pts = [[L, T], ...side(L, T, Rr, T, y ? h[x + ',' + y] : 0), ...side(Rr, T, Rr, B, x < cols - 1 ? v[x + 1 + ',' + y] : 0), ...side(Rr, B, L, B, y < rows - 1 ? -h[x + ',' + (y + 1)] : 0), ...side(L, B, L, T, x ? -v[x + ',' + y] : 0)];
        const cx = L + W / 2, cy = T + H / 2; pieces.push({ cx, cy, pts, at: Math.hypot(cx - s.x, cy - s.y) / s.far * .58 + r() * .1, turn: (r() - .5) * 1.6 }); }
      const place = (p, t) => { const k = out(part(t, p.at, .32)), z = k * 1.012, a = p.turn * (1 - k), c = Math.cos(a) * z, q = Math.sin(a) * z; return p.pts.map(([x, y]) => [p.cx + (x - p.cx) * c - (y - p.cy) * q, p.cy + (x - p.cx) * q + (y - p.cy) * c]); };
      const text = p => { let d = 'M' + p[0].map(n1).join(' '); for (let i = 1; i < p.length; i += 3) d += 'C' + [p[i], p[i + 1], p[i + 2]].map(q => q.map(n1).join(' ')).join(' '); return d + 'Z'; };
      return { ms: 1250, shape: t => pieces.map(p => text(place(p, t))).join(''),
        draw(g, t) { g.lineWidth = 3; g.strokeStyle = '#141414'; g.lineJoin = 'round'; for (const p of pieces) { const k = part(t, p.at, .32), fade = 1 - part(t, .9, .1); if (k <= 0) continue; g.globalAlpha = fade; g.stroke(new Path2D(text(place(p, t)))); } } };
    },
  };

  let turn = 0;
  /** Runs change() behind the transition that belongs to the design. */
  function run(id, x, y, colors, change, slow = 1) {
    const mine = ++turn, w = innerWidth, h = innerHeight, root = document.documentElement;
    const fx = document.querySelector('#fx'), scale = Math.min(devicePixelRatio || 1, 1.5);
    const s = { x, y, w, h, c: colors, far: Math.max(...[[0, 0], [w, 0], [0, h], [w, h]].map(p => Math.hypot(p[0] - x, p[1] - y))) };
    const m = make[id](s), g = fx.getContext('2d');
    fx.width = w * scale; fx.height = h * scale; fx.hidden = false;
    const view = document.startViewTransition(change), moves = [];
    const move = (frames, options) => moves.push(root.animate(frames, options));
    view.ready.then(() => {
      const time = { duration: m.ms * slow, fill: 'both' };
      if (m.slide) {
        move({ transform: ['translateY(100%)', 'none'] }, { ...time, easing: 'cubic-bezier(.2,.9,.25,1)', pseudoElement: '::view-transition-new(root)' });
        move({ transform: ['none', 'scale(.9)'], filter: ['none', 'brightness(.45)'] }, { ...time, easing: 'ease-out', pseudoElement: '::view-transition-old(root)' });
        return;
      }
      const steps = 40, frames = Array.from({ length: steps + 1 }, (_, i) => ({ clipPath: `path("${m.shape(i / steps)}")` }));
      move(frames, { ...time, pseudoElement: '::view-transition-new(root)' });
      if (!m.draw) return;
      const start = performance.now();
      (function tick() {
        const t = clamp((performance.now() - start) / (m.ms * slow)); if (mine !== turn) return;
        g.setTransform(scale, 0, 0, scale, 0, 0); g.clearRect(0, 0, w, h);
        if (t < 1) { g.save(); m.draw(g, t); g.restore(); requestAnimationFrame(tick); }
      })();
    }).catch(() => {});
    view.finished.finally(() => { moves.forEach(a => a.cancel()); if (mine === turn) fx.hidden = true; });
    return view;
  }
  return { run, make };
})();

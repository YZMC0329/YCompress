(() => {
  'use strict';
  const W = 2000, H = 1500;
  const canvas = document.getElementById('bgCanvas');
  const ctx = canvas.getContext('2d');
  const TAU = Math.PI * 2;

  let seed = 20261225;
  const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };

  function blob(x, y, r, c, a) {
    const g = ctx.createRadialGradient(x, y, 0, x, y, r);
    g.addColorStop(0, `rgba(${c[0]},${c[1]},${c[2]},${a})`);
    g.addColorStop(1, `rgba(${c[0]},${c[1]},${c[2]},0)`);
    ctx.fillStyle = g;
    ctx.fillRect(x - r, y - r, r * 2, r * 2);
  }

  function drawBackground() {
    ctx.clearRect(0, 0, W, H);
    ctx.globalCompositeOperation = 'lighter';
    blob(560, 360, 560, [59, 130, 246], 0.075);
    blob(1480, 700, 600, [34, 211, 238], 0.060);
    blob(1360, 1180, 520, [59, 130, 246], 0.055);
    blob(420, 1240, 460, [139, 92, 246], 0.040);

    // 细点阵与漂浮粒子
    ctx.globalCompositeOperation = 'source-over';
    for (let i = 0; i < 86; i++) {
      const x = rnd() * W;
      const y = rnd() * H;
      const r = 1.0 + rnd() * 2.0;
      const teal = rnd() > 0.72;
      const big = rnd() > 0.86;
      const a = 0.14 + rnd() * 0.34;
      if (big) {
        ctx.beginPath();
        ctx.fillStyle = teal ? `rgba(34,211,238,${(a * 0.18).toFixed(3)})` : `rgba(96,165,250,${(a * 0.20).toFixed(3)})`;
        ctx.arc(x, y, r * 6.5, 0, TAU);
        ctx.fill();
      }
      ctx.beginPath();
      ctx.fillStyle = teal ? `rgba(103,232,249,${a.toFixed(3)})` : `rgba(147,197,253,${a.toFixed(3)})`;
      ctx.arc(x, y, big ? r * 1.6 : r, 0, TAU);
      ctx.fill();
    }

    // 局部星点连线（左上与右下，轻微科技感）
    const clusters = [
      { cx: 330, cy: 280, n: 12, spread: 190 },
      { cx: 1710, cy: 1260, n: 12, spread: 210 }
    ];
    ctx.lineWidth = 1;
    for (const cl of clusters) {
      const pts = [];
      for (let i = 0; i < cl.n; i++) {
        const ang = rnd() * TAU;
        const rad = (0.25 + rnd() * 0.75) * cl.spread;
        pts.push({ x: cl.cx + Math.cos(ang) * rad, y: cl.cy + Math.sin(ang) * rad * 0.72 });
      }
      ctx.strokeStyle = 'rgba(96,165,250,0.12)';
      for (let i = 0; i < pts.length - 1; i++) {
        ctx.beginPath();
        ctx.moveTo(pts[i].x, pts[i].y);
        ctx.lineTo(pts[i + 1].x, pts[i + 1].y);
        ctx.stroke();
      }
      for (const p of pts) {
        ctx.beginPath();
        ctx.fillStyle = 'rgba(147,197,253,0.42)';
        ctx.arc(p.x, p.y, 1.8, 0, TAU);
        ctx.fill();
      }
    }
  }

  async function init() {
    drawBackground();
    try {
      const images = Array.from(document.images);
      await Promise.all(images.map((img) => {
        if (img.complete && img.naturalWidth > 0) return Promise.resolve();
        return new Promise((resolve) => {
          img.addEventListener('load', resolve, { once: true });
          img.addEventListener('error', resolve, { once: true });
        });
      }));
      if (document.fonts && document.fonts.ready) await document.fonts.ready;
    } catch (e) {
      console.warn('poster assets warning', e);
    }
    drawBackground();
    window.POSTER_READY = true;
  }
  init();
})();

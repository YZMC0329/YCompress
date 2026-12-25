(() => {
  'use strict';

  const DURATION = 60;
  const W = 1920, H = 1080;
  const clamp = (x, a = 0, b = 1) => Math.max(a, Math.min(b, x));
  const ramp = (t, a, b) => clamp((t - a) / (b - a));
  const mix = (a, b, p) => a + (b - a) * p;
  const ease = {
    outCubic: (p) => 1 - Math.pow(1 - p, 3),
    inCubic: (p) => p * p * p,
    inOutCubic: (p) => (p < 0.5 ? 4 * p * p * p : 1 - Math.pow(-2 * p + 2, 3) / 2),
    outQuint: (p) => 1 - Math.pow(1 - p, 5),
    outBack: (p, s = 1.70158) => 1 + (s + 1) * Math.pow(p - 1, 3) + s * Math.pow(p - 1, 2)
  };
  const $ = (id) => document.getElementById(id);
  const q = (sel) => Array.from(document.querySelectorAll(sel));
  const xf = (dx = 0, dy = 0, s = 1, r = 0, extra = '') =>
    `translate3d(${dx.toFixed(2)}px, ${dy.toFixed(2)}px, 0) scale(${s.toFixed(4)}) rotate(${r.toFixed(2)}deg) ${extra}`;

  function show(el, opacity, transform) {
    if (!el) return;
    const op = clamp(opacity);
    el.style.opacity = op.toFixed(3);
    el.style.visibility = op > 0.002 ? 'visible' : 'hidden';
    if (transform !== undefined) el.style.transform = transform;
  }

  // 通用入场：淡入 + 位移 + 缩放（opts.dx/dy 为起始位移，opts.scale 为起始缩放，opts.rotate 为起始旋转）
  function appear(el, t, start, dur = 0.65, opts = {}) {
    const p = ease.outQuint(ramp(t, start, start + dur));
    const dy = (opts.dy ?? 26) * (1 - p);
    const dx = (opts.dx ?? 0) * (1 - p);
    const s = mix(opts.scale ?? 1, 1, p);
    const r = (opts.rotate ?? 0) * (1 - p);
    const fade = Math.min(0.26, dur);
    const op = ramp(t, start, start + fade) * (opts.max ?? 1);
    show(el, op, xf(dx, dy, s, r, opts.extra ?? ''));
    return p;
  }

  function revealLine(el, t, start, dur = 0.74) {
    if (!el) return;
    const p = ease.outQuint(ramp(t, start, start + dur));
    const op = ramp(t, start, start + 0.14);
    el.style.opacity = op.toFixed(3);
    el.style.transform = `translate3d(0, ${((1 - p) * 112).toFixed(2)}%, 0)`;
  }

  // 场景交叉淡化：在上一个场景结束前后重叠，避免出现纯黑空档
  function sceneBase(t, start, end, inDur = 0.34, outDur = 0.32) {
    const a = start <= 0 ? 1 : ease.outCubic(ramp(t, start - 0.10, start + inDur));
    const b = end >= DURATION ? 1 : 1 - ease.inCubic(ramp(t, end - outDur, end + 0.12));
    return a * b;
  }

  // 缓存元素
  const ids = [
    'glowA', 'glowB', 'bgCanvas', 'hud', 'hudNum', 'hudName', 'sweep', 'progressFill', 'blackout',
    's0', 's0pain', 's0kicker', 's0slash', 's0note', 's0brand', 's0halo', 's0logo', 's0title', 's0tag', 's0pill',
    's1', 's1eyebrow', 's1line1', 's1line2', 's1lead', 's1pills', 's1formats', 's1visual', 's1glow', 's1window', 's1sheen', 's1calloutA', 's1calloutB',
    's2', 's2a', 's2b', 's2c',
    's2card', 's2tag1', 's2tag2', 's2aEyebrow', 's2aLine1', 's2aLead', 's2rows',
    's2bWin', 's2bLock', 's2bTags', 's2bEyebrow', 's2bLine1', 's2bLine2', 's2bLead', 's2bCrypto',
    's2cEyebrow', 's2cLine1', 's2cLine2', 's2cLead', 's2cliWindow', 's2cliCmd1', 's2cliO1', 's2cliCmd2', 's2cliO2', 's2cliCaret', 's2resultWin', 's2seal',
    's3', 's3eyebrow', 's3title', 's3sub', 's3bento', 's3toggle',
    's4', 's4eyebrow', 's4title', 's4sub', 's4table', 's4summary', 's4foot',
    's5', 's5glow', 's5ring1', 's5ring2', 's5ring3', 's5logo', 's5title', 's5tag', 's5chips', 's5exe', 's5fine'
  ];
  const els = {};
  ids.forEach((id) => { els[id] = $(id); });

  // 背景粒子
  let seed = 20261225;
  const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
  const particles = [];
  for (let i = 0; i < 64; i++) {
    particles.push({
      x: rnd() * W, y: rnd() * H, r: 1 + rnd() * 2.0, sp: 7 + rnd() * 16,
      amp: 20 + rnd() * 46, ph: rnd() * Math.PI * 2, tw: 0.5 + rnd() * 1.6,
      a: 0.16 + rnd() * 0.30, teal: rnd() > 0.72, big: rnd() > 0.88
    });
  }
  const bgCtx = els.bgCanvas.getContext('2d');

  function blob(ctx, x, y, r, c, a) {
    const g = ctx.createRadialGradient(x, y, 0, x, y, r);
    g.addColorStop(0, `rgba(${c[0]},${c[1]},${c[2]},${a})`);
    g.addColorStop(1, `rgba(${c[0]},${c[1]},${c[2]},0)`);
    ctx.fillStyle = g;
    ctx.fillRect(x - r, y - r, r * 2, r * 2);
  }

  function drawBg(t) {
    // 两个 CSS 大光斑缓慢呼吸
    const ax = Math.sin(t * 0.21) * 70 + Math.sin(t * 0.07 + 1.3) * 42;
    const ay = Math.cos(t * 0.17) * 46;
    els.glowA.style.transform = `translate3d(${ax.toFixed(1)}px, ${ay.toFixed(1)}px, 0) scale(${(1 + 0.08 * Math.sin(t * 0.3)).toFixed(3)})`;
    const bx = Math.cos(t * 0.19 + 0.6) * 80;
    const by = Math.sin(t * 0.16) * 54;
    els.glowB.style.transform = `translate3d(${bx.toFixed(1)}px, ${by.toFixed(1)}px, 0) scale(${(1 + 0.10 * Math.sin(t * 0.27 + 1)).toFixed(3)})`;

    const ctx = bgCtx;
    ctx.clearRect(0, 0, W, H);
    ctx.globalCompositeOperation = 'lighter';

    // 安全加密段落带一点青绿色调
    const secMix = ramp(t, 20.2, 20.8) * (1 - ramp(t, 25.0, 25.5));
    const cB = [Math.round(mix(34, 52, secMix)), Math.round(mix(211, 211, secMix)), Math.round(mix(238, 153, secMix))];

    blob(ctx, 560 + Math.sin(t * 0.23) * 200, 420 + Math.cos(t * 0.19) * 130, 540, [59, 130, 246], 0.085 + 0.025 * Math.sin(t * 0.35));
    blob(ctx, 1400 + Math.cos(t * 0.17) * 210, 690 + Math.sin(t * 0.21) * 150, 580, cB, 0.075 + 0.022 * Math.cos(t * 0.31));
    blob(ctx, 960 + Math.sin(t * 0.11 + 2) * 300, 160 + Math.cos(t * 0.13) * 80, 420, [139, 92, 246], 0.035);

    ctx.globalCompositeOperation = 'source-over';
    for (const p of particles) {
      const y = ((p.y - t * p.sp) % H + H) % H;
      const x = p.x + Math.sin(t * 0.25 + p.ph) * p.amp;
      const tw = 0.55 + 0.45 * Math.sin(t * p.tw + p.ph);
      const a = clamp(p.a * tw);
      if (a <= 0.01) continue;
      ctx.beginPath();
      ctx.fillStyle = p.teal ? `rgba(103,232,249,${a.toFixed(3)})` : `rgba(147,197,253,${a.toFixed(3)})`;
      ctx.arc(x, y, p.big ? p.r * 1.7 : p.r, 0, Math.PI * 2);
      ctx.fill();
      if (p.big) {
        ctx.beginPath();
        ctx.fillStyle = p.teal ? `rgba(34,211,238,${(a * 0.16).toFixed(3)})` : `rgba(96,165,250,${(a * 0.18).toFixed(3)})`;
        ctx.arc(x, y, p.r * 6.5, 0, Math.PI * 2);
        ctx.fill();
      }
    }
  }

  // ============================== HUD / 进度 / 过场 ==============================
  const chapters = [
    { s: 5.4, e: 15.0, num: '01', name: '轻量登场' },
    { s: 15.0, e: 30.0, num: '02', name: 'YZP 专属格式' },
    { s: 30.0, e: 42.0, num: '03', name: '细节体验' },
    { s: 42.0, e: 53.4, num: '04', name: '横向对比' }
  ];
  const boundaries = [5.4, 15.0, 30.0, 42.0, 53.4, 60.0];
  let currentChapter = '';
  let markersBuilt = false;

  function buildMarkers() {
    if (markersBuilt) return;
    const progress = $('progress');
    boundaries.slice(0, 5).forEach((b) => {
      const mark = document.createElement('div');
      mark.className = 'progress-mark';
      mark.style.left = `${(b / DURATION) * 100}%`;
      progress.appendChild(mark);
    });
    markersBuilt = true;
  }

  function renderChrome(t) {
    // HUD
    const hudOp = ramp(t, 5.72, 6.2) * (1 - ramp(t, 52.86, 53.26));
    const ch = chapters.find((c) => t >= c.s - 0.15 && t < c.e - 0.05);
    if (ch && ch.num !== currentChapter) {
      els.hudNum.textContent = ch.num;
      els.hudName.textContent = ch.name;
      currentChapter = ch.num;
    }
    show(els.hud, hudOp * 0.92, undefined);

    // 进度条
    els.progressFill.style.width = `${(clamp(t / DURATION) * 100).toFixed(3)}%`;

    // 过场扫光
    let sweepOp = 0, sweepX = -520;
    for (const b of [5.4, 15.0, 30.0, 42.0, 53.4, 60.0]) {
      const dist = Math.abs(t - b);
      if (dist < 0.46) {
        const p = (t - (b - 0.46)) / 0.92;
        sweepX = mix(-520, 1980, p);
        sweepOp = Math.sin(clamp(p) * Math.PI) * 0.85;
      }
    }
    show(els.sweep, sweepOp, `translate3d(${sweepX.toFixed(1)}px, 0, 0) skewX(-14deg)`);

    // 开场淡入 / 结尾淡出
    const fadeIn = 1 - ease.outCubic(ramp(t, 0.0, 0.82));
    const fadeOut = ease.inOutCubic(ramp(t, 59.12, 59.93));
    els.blackout.style.opacity = clamp(Math.max(fadeIn, fadeOut)).toFixed(3);
  }

  // ============================== 00 Hook ==============================
  function renderS0(t) {
    if (t > 5.75) { show(els.s0, 0, ''); return; }
    const sc = sceneBase(t, 0, 5.4, 0.1, 0.34);
    const zoom = 1 + 0.024 * ease.inOutCubic(ramp(t, 4.25, 5.4));
    show(els.s0, sc, `scale(${zoom.toFixed(4)})`);

    // 前半段：三个痛点
    if (t < 3.25) {
      const out = 1 - ease.inOutCubic(ramp(t, 2.93, 3.23));
      show(els.s0pain, out, `translate3d(0, ${(-18 * ramp(t, 2.93, 3.23)).toFixed(2)}px, 0) scale(${(1 - 0.035 * ramp(t, 2.93, 3.23)).toFixed(4)})`);

      const kIn = ease.outCubic(ramp(t, 0.28, 0.82));
      show(els.s0kicker, kIn, xf(0, (1 - kIn) * 14, 1));

      const slashP = ease.outCubic(ramp(t, 2.12, 2.52));
      show(els.s0slash, slashP > 0 ? 1 : 0, `rotate(-1.4deg) scaleX(${slashP.toFixed(4)})`);

      q('.pain-chip').forEach((chip, i) => {
        const st = 0.70 + i * 0.30;
        const p = ease.outBack(ramp(t, st, st + 0.52), 1.3);
        const inOp = ramp(t, st, st + 0.18);
        const shakeEnv = t > 2.12 ? 1 - ramp(t, 2.12, 2.64) : 0;
        const wob = Math.sin((t - 2.12) * 46 + i * 1.4) * 5.5 * shakeEnv;
        const wobY = Math.cos((t - 2.12) * 38 + i) * 2.2 * shakeEnv;
        const dy = (1 - clamp(p)) * 26 + wobY;
        show(chip, inOp, `translate3d(${wob.toFixed(2)}px, ${dy.toFixed(2)}px, 0) scale(${(0.82 + 0.18 * p).toFixed(4)})`);
      });

      const nIn = ease.outCubic(ramp(t, 1.52, 2.08));
      show(els.s0note, nIn, xf(0, (1 - nIn) * 12, 1));
    } else {
      show(els.s0pain, 0, '');
    }

    // 后半段：品牌登场
    const bs = 2.98;
    if (t < bs) { show(els.s0brand, 0, ''); return; }

    show(els.s0brand, 1, '');
    const haloP = ease.outCubic(ramp(t, bs, bs + 1.2));
    show(
      els.s0halo,
      ramp(t, bs, bs + 0.7) * (0.82 + 0.18 * Math.sin((t - 2) * 1.8)),
      `translate3d(0,0,0) scale(${(0.78 + 0.22 * haloP + 0.03 * Math.sin(t * 1.7)).toFixed(4)}) rotate(${(t * 2.2).toFixed(2)}deg)`
    );

    q('.s0-ring').forEach((ring, i) => {
      const p = ease.outCubic(ramp(t, bs + 0.12 + i * 0.12, bs + 1.25 + i * 0.22));
      show(ring, p * (i === 0 ? 0.95 : 0.8), `scale(${(0.70 + 0.30 * p + 0.015 * Math.sin(t * 1.2 + i)).toFixed(4)})`);
    });

    const lp = ease.outBack(ramp(t, bs + 0.02, bs + 0.74), 1.35);
    show(
      els.s0logo,
      ramp(t, bs + 0.02, bs + 0.28),
      `translate3d(0, ${((1 - clamp(lp)) * 24).toFixed(2)}px, 0) scale(${(0.50 + 0.50 * clamp(lp)).toFixed(4)}) rotate(${((1 - clamp(lp)) * -9).toFixed(2)}deg)`
    );

    const tp = ease.outQuint(ramp(t, bs + 0.20, bs + 0.96));
    show(els.s0title, ramp(t, bs + 0.20, bs + 0.52), `translate3d(0, ${((1 - tp) * 36).toFixed(2)}px, 0) scale(${(0.94 + 0.06 * tp).toFixed(4)})`);

    const tgp = ease.outQuint(ramp(t, bs + 0.56, bs + 1.16));
    show(els.s0tag, ramp(t, bs + 0.56, bs + 0.86), `translate3d(0, ${((1 - tgp) * 20).toFixed(2)}px, 0)`);

    const pp = ease.outQuint(ramp(t, bs + 0.94, bs + 1.50));
    show(els.s0pill, ramp(t, bs + 0.94, bs + 1.24), `translate3d(0, ${((1 - pp) * 16).toFixed(2)}px, 0) scale(${(0.94 + 0.06 * pp).toFixed(4)})`);
  }

  // ============================== 01 轻量登场 ==============================
  function renderS1(t) {
    const s = 5.4;
    if (t < s - 0.25 || t > 15.35) { show(els.s1, 0, ''); return; }
    const sc = sceneBase(t, s, 15.0, 0.36, 0.32);
    show(els.s1, sc, '');

    appear(els.s1eyebrow, t, s + 0.12, 0.6, { dy: 18 });
    revealLine(els.s1line1, t, s + 0.22, 0.72);
    revealLine(els.s1line2, t, s + 0.34, 0.78);
    appear(els.s1lead, t, s + 0.55, 0.7, { dy: 22 });

    q('#s1pills .feat-pill').forEach((el, i) => {
      appear(el, t, s + 0.78 + i * 0.065, 0.46, { dy: 14, scale: 0.9 });
    });

    appear(els.s1formats, t, s + 1.02, 0.6, { dy: 18 });
    q('#s1formats .fmt').forEach((el, i) => {
      const st = s + 1.10 + i * 0.035;
      const p = ease.outQuint(ramp(t, st, st + 0.4));
      show(el, ramp(t, st, st + 0.16), xf(0, (1 - p) * 10, 0.9 + 0.1 * p));
    });

    // 主界面窗口
    const ws = s + 0.28;
    const p = ease.outQuint(ramp(t, ws, ws + 0.95));
    const tiltY = mix(-11, -2.4, p);
    const tiltX = mix(3.2, 1.1, p);
    const floatY = Math.sin((t - s) * 1.05) * 5.5 * p;
    show(
      els.s1window,
      ramp(t, ws, ws + 0.30),
      `perspective(1800px) translate3d(${((1 - p) * 120).toFixed(2)}px, ${floatY.toFixed(2)}px, 0) rotateY(${tiltY.toFixed(3)}deg) rotateX(${tiltX.toFixed(3)}deg) scale(${(mix(0.94, 1, p)).toFixed(4)})`
    );
    show(els.s1glow, ramp(t, ws + 0.08, ws + 0.8) * (0.82 + 0.12 * Math.sin(t * 1.2)), `scale(${(0.92 + 0.06 * p).toFixed(4)})`);

    // 窗口扫光
    const shP = ramp(t, s + 1.95, s + 2.95);
    if (shP > 0 && shP < 1) {
      show(els.s1sheen, Math.sin(shP * Math.PI) * 0.9, `translate3d(${mix(-140, 380, ease.inOutCubic(shP)).toFixed(1)}%, 0, 0) skewX(-12deg)`);
    } else {
      show(els.s1sheen, 0, 'translate3d(-140%, 0, 0) skewX(-12deg)');
    }

    // 两个标注
    appear(els.s1calloutA, t, s + 1.28, 0.56, { dy: -16, scale: 0.9 });
    els.s1calloutA.style.transform += ` translateY(${(Math.sin((t - s) * 1.4) * 3).toFixed(2)}px)`;
    appear(els.s1calloutB, t, s + 1.88, 0.56, { dy: 16, scale: 0.9 });
    els.s1calloutB.style.transform += ` translateY(${(Math.cos((t - s) * 1.2) * 3).toFixed(2)}px)`;
  }

  // ============================== 02 YZP ==============================
  const cliCmd1Full = 'Y压缩.exe -silent -a 项目资料 -o 项目资料.yzp -p -';
  const cliCmd2Full = 'Y压缩.exe -silent -t 项目资料.yzp -p -';

  function renderS2a(t) {
    const op = ease.outCubic(ramp(t, 14.92, 15.36)) * (1 - ease.inOutCubic(ramp(t, 20.08, 20.36)));
    show(els.s2a, op, '');
    if (op <= 0.002) return;
    const s = 15.0;

    // 左侧 YZP 卡片
    const cardP = ease.outQuint(ramp(t, s + 0.12, s + 1.02));
    const floatY = Math.sin((t - s) * 0.92) * 6;
    show(
      els.s2card,
      ramp(t, s + 0.12, s + 0.44),
      `perspective(1700px) translate3d(0, ${(floatY + (1 - cardP) * 44).toFixed(2)}px, 0) rotateY(${mix(9, -4, cardP).toFixed(3)}deg) rotateX(${mix(4, 1.2, cardP).toFixed(3)}deg) rotateZ(${mix(-2, 0, cardP).toFixed(3)}deg) scale(${mix(0.84, 1, cardP).toFixed(4)})`
    );

    q('.orbit').forEach((orbit, i) => {
      const p = ease.outCubic(ramp(t, s + 0.05 + i * 0.1, s + 1.0 + i * 0.15));
      show(orbit, p * 0.9, `rotate(${((t - s) * (i === 0 ? 5.5 : -4)).toFixed(2)}deg) scale(${(0.78 + 0.22 * p).toFixed(4)})`);
    });
    q('.orbit-dot').forEach((dot, i) => {
      const p = ramp(t, s + 0.5 + i * 0.12, s + 0.9 + i * 0.12);
      show(dot, p, `translate3d(${(Math.sin(t * 1.3 + i * 2) * 6).toFixed(2)}px, ${(Math.cos(t * 1.1 + i) * 8).toFixed(2)}px, 0) scale(${(0.8 + 0.25 * Math.sin(t * 2.4 + i)).toFixed(3)})`);
    });

    // 卡片扫光（约 3.4s 一次，从 15.85 开始）
    let sheenPhase = ((t - (s + 0.85)) % 3.6) / 1.05;
    const sheenEl = els.s2card.querySelector('.yzp-sheen');
    if (t > s + 0.85 && sheenPhase >= 0 && sheenPhase <= 1) {
      show(sheenEl, Math.sin(sheenPhase * Math.PI) * 0.9, `translate3d(${mix(-160, 320, sheenPhase).toFixed(1)}%, 0, 0) skewX(-14deg)`);
    } else {
      show(sheenEl, 0, 'translate3d(-160%, 0, 0) skewX(-14deg)');
    }

    // 浮动标签
    appear(els.s2tag1, t, s + 0.86, 0.55, { dy: 18, scale: 0.9 });
    els.s2tag1.style.transform += ` translateY(${(Math.sin((t - s) * 1.25 + 0.5) * 5).toFixed(2)}px)`;
    appear(els.s2tag2, t, s + 1.16, 0.55, { dy: -16, scale: 0.9 });
    els.s2tag2.style.transform += ` translateY(${(Math.cos((t - s) * 1.15) * 5).toFixed(2)}px)`;

    // 右侧文案
    appear(els.s2aEyebrow, t, s + 0.10, 0.55, { dy: 16 });
    revealLine(els.s2aLine1, t, s + 0.16, 0.8);
    appear(els.s2aLead, t, s + 0.46, 0.7, { dy: 20 });

    const rows = q('#s2rows .open-row');
    const starts = [s + 0.84, s + 1.08, s + 1.32, s + 1.80];
    rows.forEach((row, i) => {
      const st = starts[i];
      const p = ease.outQuint(ramp(t, st, st + 0.56));
      const opa = ramp(t, st, st + 0.2);
      if (i < 3) {
        show(row, opa, `translate3d(${((1 - p) * 30).toFixed(2)}px, 0, 0) scale(${(0.975 + 0.025 * p).toFixed(4)})`);
      } else {
        const em = Math.sin(ramp(t, s + 2.55, s + 3.25) * Math.PI);
        show(row, opa, `translate3d(0, ${((1 - p) * 14).toFixed(2)}px, 0) scale(${((0.92 + 0.08 * p) * (1 + 0.016 * em)).toFixed(4)})`);
      }
    });
  }

  function renderS2b(t) {
    const op = ease.outCubic(ramp(t, 20.32, 20.64)) * (1 - ease.inOutCubic(ramp(t, 24.74, 25.02)));
    show(els.s2b, op, '');
    if (op <= 0.002) return;
    const s = 20.24;

    const winP = ease.outQuint(ramp(t, s + 0.06, s + 0.90));
    const floatY = Math.sin((t - s) * 1.0) * 4.5;
    show(
      els.s2bWin,
      ramp(t, s + 0.06, s + 0.36),
      `translate3d(${((1 - winP) * -64).toFixed(2)}px, ${(floatY + (1 - winP) * 22).toFixed(2)}px, 0) scale(${mix(0.94, 1, winP).toFixed(4)})`
    );

    const lockP = ease.outBack(ramp(t, s + 0.70, s + 1.20), 1.5);
    show(
      els.s2bLock,
      ramp(t, s + 0.70, s + 0.93),
      `translate3d(0, ${(floatY * 1.4).toFixed(2)}px, 0) scale(${(0.5 + 0.5 * lockP).toFixed(4)}) rotate(${((1 - lockP) * -18).toFixed(2)}deg)`
    );

    q('#s2bTags .mini-tag').forEach((el, i) => {
      appear(el, t, s + 0.94 + i * 0.11, 0.48, { dy: 14, scale: 0.9 });
    });

    appear(els.s2bEyebrow, t, s + 0.12, 0.55, { dy: 16 });
    revealLine(els.s2bLine1, t, s + 0.18, 0.74);
    revealLine(els.s2bLine2, t, s + 0.30, 0.78);
    appear(els.s2bLead, t, s + 0.56, 0.7, { dy: 20 });

    q('#s2bCrypto .crypto-item').forEach((el, i) => {
      appear(el, t, s + 0.82 + i * 0.14, 0.56, { dx: 36, dy: 0, scale: 0.985 });
    });
  }

  function renderS2c(t) {
    const op = ease.outCubic(ramp(t, 24.98, 25.30));
    show(els.s2c, op, '');
    if (op <= 0.002) return;
    const s = 24.91;

    appear(els.s2cEyebrow, t, s + 0.10, 0.55, { dy: 16 });
    revealLine(els.s2cLine1, t, s + 0.16, 0.74);
    revealLine(els.s2cLine2, t, s + 0.28, 0.78);
    appear(els.s2cLead, t, s + 0.52, 0.7, { dy: 20 });

    const cliP = ease.outQuint(ramp(t, s + 0.62, s + 1.24));
    show(els.s2cliWindow, ramp(t, s + 0.62, s + 0.90), `translate3d(0, ${((1 - cliP) * 24).toFixed(2)}px, 0) scale(${(0.97 + 0.03 * cliP).toFixed(4)})`);

    // 打字机（使用绝对时间，保证任意帧可重放）
    const tCmd1s = s + 0.92, tCmd1e = s + 1.82;
    const tO1 = s + 1.88;
    const tCmd2s = s + 2.14, tCmd2e = s + 2.86;
    const tO2 = s + 2.92;

    const n1 = Math.floor(ramp(t, tCmd1s, tCmd1e) * cliCmd1Full.length);
    els.s2cliCmd1.textContent = cliCmd1Full.slice(0, n1);
    const o1 = ease.outCubic(ramp(t, tO1, tO1 + 0.24));
    show(els.s2cliO1, ramp(t, tO1, tO1 + 0.12), `translate3d(${((1 - o1) * 10).toFixed(2)}px, 0, 0)`);

    const n2 = Math.floor(ramp(t, tCmd2s, tCmd2e) * cliCmd2Full.length);
    els.s2cliCmd2.textContent = cliCmd2Full.slice(0, n2);
    const o2 = ease.outCubic(ramp(t, tO2, tO2 + 0.24));
    show(els.s2cliO2, ramp(t, tO2, tO2 + 0.12), `translate3d(${((1 - o2) * 10).toFixed(2)}px, 0, 0)`);

    // 光标：第一条命令输入期间及输入完成后短暂闪烁
    const typing1 = t >= tCmd1s && t < tCmd1e;
    const blink = (Math.sin((t - tCmd1s) * 16) > -0.15);
    const caretOn = (typing1 || (t >= tCmd1e && t < tCmd2s)) && blink;
    show(els.s2cliCaret, caretOn ? 1 : 0, undefined);

    const rp = ease.outQuint(ramp(t, s + 0.26, s + 1.10));
    const floatY = Math.sin((t - s) * 1.05) * 4.5;
    show(
      els.s2resultWin,
      ramp(t, s + 0.26, s + 0.56),
      `perspective(1500px) translate3d(${((1 - rp) * 78).toFixed(2)}px, ${floatY.toFixed(2)}px, 0) rotateY(${mix(8, -3, rp).toFixed(3)}deg) scale(${mix(0.92, 1, rp).toFixed(4)})`
    );

    const sealP = ease.outBack(ramp(t, s + 1.58, s + 2.20), 1.4);
    show(
      els.s2seal,
      ramp(t, s + 1.58, s + 1.82),
      `translate3d(0, ${(Math.sin((t - s) * 1.4 + 1) * 4).toFixed(2)}px, 0) scale(${(0.45 + 0.55 * sealP).toFixed(4)}) rotate(${((1 - sealP) * -20 + 4).toFixed(2)}deg)`
    );
    const sealRing = els.s2seal.querySelector('.seal-ring');
    sealRing.style.transform = `rotate(${((t - s) * 9).toFixed(2)}deg)`;
  }

  function renderS2(t) {
    if (t < 14.65 || t > 30.4) { show(els.s2, 0, ''); return; }
    const sc = sceneBase(t, 15.0, 30.0, 0.34, 0.34);
    show(els.s2, sc, '');
    renderS2a(t);
    renderS2b(t);
    renderS2c(t);
  }

  // ============================== 03 Bento ==============================
  const cardStarts = [0.62, 1.95, 3.28, 4.61, 5.94];

  function renderS3(t) {
    const s = 30.0;
    if (t < s - 0.25 || t > 42.35) { show(els.s3, 0, ''); return; }
    const sc = sceneBase(t, s, 42.0, 0.34, 0.32);
    show(els.s3, sc, '');

    appear(els.s3eyebrow, t, s + 0.10, 0.55, { dy: 16 });
    appear(els.s3title, t, s + 0.20, 0.7, { dy: 26 });
    appear(els.s3sub, t, s + 0.40, 0.7, { dy: 18 });

    const cards = q('#s3bento .bcard');
    cards.forEach((card, i) => {
      const st = s + cardStarts[i];
      const p = ease.outQuint(ramp(t, st, st + 0.68));
      const op = ramp(t, st, st + 0.26);
      const lit = 1 - ramp(t, st + 0.08, st + 0.95);
      show(card, op, `translate3d(0, ${((1 - p) * 46).toFixed(2)}px, 0) scale(${(0.955 + 0.045 * p).toFixed(4)})`);
      const r = Math.round(mix(148, 96, lit));
      const g = Math.round(mix(163, 165, lit));
      const b = Math.round(mix(184, 250, lit));
      const a = mix(0.16, 0.58, lit);
      card.style.borderColor = `rgba(${r}, ${g}, ${b}, ${a.toFixed(3)})`;
      card.style.boxShadow = `0 24px 50px rgba(0, 0, 0, 0.28), 0 0 ${Math.round(10 + 30 * lit)}px rgba(59, 130, 246, ${(0.07 + 0.22 * lit).toFixed(3)}), inset 0 1px 0 rgba(255, 255, 255, 0.05)`;
    });

    // 卡片内的小动效
    const s3Progress = ramp(t, s + 0.5, 41.6);
    els.s3bento.style.transform = `translate3d(0, ${(-4 * s3Progress).toFixed(2)}px, 0) scale(${(1 + 0.010 * s3Progress).toFixed(4)})`;

    const toggle = els.s3toggle;
    if (toggle) {
      const cyc = 0.5 + 0.5 * Math.sin((t - s - 6.1) * 1.25);
      toggle.style.left = `${(25 + cyc * 50).toFixed(2)}%`;
    }
    const shot = q('.b4-shot')[0];
    if (shot) {
      const sf = Math.sin((t - s) * 1.1) * 4.5;
      shot.style.transform = `translate3d(0, ${sf.toFixed(2)}px, 0) rotate(${(Math.sin((t - s) * 0.8) * 0.5).toFixed(3)}deg)`;
    }
    const hot = q('#s3bento .fchip.hot')[0];
    if (hot) {
      const hp = 0.5 + 0.5 * Math.sin((t - s) * 2.2);
      hot.style.boxShadow = `0 0 ${Math.round(14 + 12 * hp)}px rgba(59, 130, 246, ${(0.18 + 0.16 * hp).toFixed(3)})`;
    }
  }

  // ============================== 04 对比 ==============================
  function renderS4(t) {
    const s = 42.0, e = 53.4;
    if (t < s - 0.25 || t > e + 0.35) { show(els.s4, 0, ''); return; }
    const sc = sceneBase(t, s, e, 0.34, 0.32);
    show(els.s4, sc, '');

    appear(els.s4eyebrow, t, s + 0.06, 0.55, { dy: 16 });
    appear(els.s4title, t, s + 0.16, 0.7, { dy: 26 });
    appear(els.s4sub, t, s + 0.34, 0.7, { dy: 18 });

    const tableP = ease.outQuint(ramp(t, s + 0.42, s + 1.04));
    show(els.s4table, ramp(t, s + 0.42, s + 0.72), `translate3d(0, ${((1 - tableP) * 34).toFixed(2)}px, 0) scale(${mix(0.982, 1, tableP).toFixed(4)})`);

    const headCells = q('#s4table .cmp-row.cmp-head .cmp-cell');
    headCells.forEach((cell, i) => {
      const st = s + 0.54 + i * 0.065;
      const p = ease.outQuint(ramp(t, st, st + 0.52));
      show(cell, ramp(t, st, st + 0.22), `translate3d(0, ${((1 - p) * 16).toFixed(2)}px, 0)`);
    });

    const heroTag = q('#s4table .cmp-hero-tag')[0];
    if (heroTag) {
      const tp = ramp(t, s + 0.95, s + 1.35);
      heroTag.style.opacity = tp.toFixed(3);
      heroTag.style.transform = `translate3d(0, ${((1 - ease.outBack(tp)) * 8).toFixed(2)}px, 0)`;
    }

    const rows = Array.from(document.querySelectorAll('#s4table .cmp-row')).slice(1);
    rows.forEach((row, i) => {
      const st = s + 0.98 + i * 0.60;
      const p = ease.outQuint(ramp(t, st, st + 0.56));
      const op = ramp(t, st, st + 0.22);
      show(row, op, `translate3d(${((1 - p) * -28).toFixed(2)}px, ${((1 - p) * 20).toFixed(2)}px, 0)`);
      const heroVal = row.querySelector('.hero .val');
      if (heroVal) {
        const hp = clamp(ease.outBack(ramp(t, st + 0.12, st + 0.56), 1.25));
        heroVal.style.transform = `scale(${(0.93 + 0.07 * hp).toFixed(4)})`;
        heroVal.style.transformOrigin = 'left center';
      }
    });

    q('#s4summary .sum-pill').forEach((pill, i) => {
      appear(pill, t, s + 8.42 + i * 0.08, 0.52, { dy: 16, scale: 0.9 });
    });
    const fp = ease.outCubic(ramp(t, s + 8.20, s + 8.72));
    show(els.s4foot, ramp(t, s + 8.20, s + 8.55), `translate3d(0, ${((1 - fp) * 8).toFixed(2)}px, 0)`);
  }

  // ============================== 05 Closing ==============================
  function renderS5(t) {
    const s = 53.4;
    if (t < s - 0.25) { show(els.s5, 0, ''); return; }
    const sc = ease.outCubic(ramp(t, s - 0.08, s + 0.44));
    show(els.s5, sc, '');

    const pIn = ease.outCubic(ramp(t, s, s + 1.35));
    const rings = [[els.s5ring1, 1, 0.24], [els.s5ring2, -1, 0.16], [els.s5ring3, 1, 0.11]];
    rings.forEach(([ring, dir, base], i) => {
      const rp = ramp(t, s + i * 0.08, s + 0.95 + i * 0.12);
      show(
        ring,
        rp * (0.72 + 0.16 * Math.sin((t - s) * 0.8 + i)),
        `rotate(${((t - s) * 3.2 * dir).toFixed(2)}deg) scale(${(0.72 + 0.28 * pIn + 0.012 * Math.sin((t - s) * 1.2 + i * 1.3)).toFixed(4)})`
      );
    });

    show(
      els.s5glow,
      ramp(t, s, s + 0.9) * (0.84 + 0.16 * Math.sin((t - s) * 1.4)),
      `scale(${(0.86 + 0.14 * pIn + 0.02 * Math.sin((t - s) * 1.1)).toFixed(4)}) rotate(${((t - s) * 2).toFixed(2)}deg)`
    );

    const lp = clamp(ease.outBack(ramp(t, s + 0.15, s + 0.92), 1.45));
    show(
      els.s5logo,
      ramp(t, s + 0.15, s + 0.38),
      `translate3d(0, ${((1 - lp) * 24 + Math.sin((t - s) * 1.1) * 4).toFixed(2)}px, 0) scale(${(0.5 + 0.5 * lp).toFixed(4)})`
    );

    const tp = ease.outQuint(ramp(t, s + 0.28, s + 1.02));
    show(els.s5title, ramp(t, s + 0.28, s + 0.60), `translate3d(0, ${((1 - tp) * 34).toFixed(2)}px, 0) scale(${(0.94 + 0.06 * tp).toFixed(4)})`);

    const tgp = ease.outQuint(ramp(t, s + 0.52, s + 1.14));
    show(els.s5tag, ramp(t, s + 0.52, s + 0.82), `translate3d(0, ${((1 - tgp) * 20).toFixed(2)}px, 0)`);

    q('#s5chips .s5-chip').forEach((chip, i) => {
      appear(chip, t, s + 0.88 + i * 0.085, 0.5, { dy: 16, scale: 0.9 });
    });

    appear(els.s5exe, t, s + 1.32, 0.62, { dy: 20, scale: 0.96 });

    const fp = ease.outCubic(ramp(t, s + 1.72, s + 2.14));
    show(els.s5fine, ramp(t, s + 1.72, s + 2.06), `translate3d(0, ${((1 - fp) * 8).toFixed(2)}px, 0)`);
  }

  // ============================== 主渲染 ==============================
  function renderAt(t) {
    t = clamp(Number(t) || 0, 0, DURATION);
    drawBg(t);
    renderChrome(t);
    renderS0(t);
    renderS1(t);
    renderS2(t);
    renderS3(t);
    renderS4(t);
    renderS5(t);
    window.__promoTime = t;
  }

  window.renderAt = renderAt;
  window.PROMO_DURATION = DURATION;

  (async () => {
    buildMarkers();
    renderAt(0);
    try {
      const imgs = Array.from(document.images);
      await Promise.all(imgs.map((img) => {
        if (img.complete && img.naturalWidth > 0) return Promise.resolve();
        return new Promise((resolve) => {
          img.addEventListener('load', resolve, { once: true });
          img.addEventListener('error', resolve, { once: true });
        });
      }));
      if (document.fonts && document.fonts.ready) await document.fonts.ready;
    } catch (e) {
      console.warn('资源预加载警告', e);
    }
    renderAt(0);
    window.PROMO_READY = true;
  })();
})();

#!/usr/bin/env node
/**
 * 纯代码合成宣传片配乐与音效（无任何人声）。
 * 100 BPM / 60s / 48kHz 立体声。输出 build/promo-audio.wav。
 * 音色：合成器 Pad + Sub Bass + 拨弦琶音 + 电子鼓组 + UI 提示音 / 转场音效。
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const BUILD = path.join(ROOT, 'build');
fs.mkdirSync(BUILD, { recursive: true });

const SR = 48000;
const DUR = 60;
const N = SR * DUR;
const TAU = Math.PI * 2;
const clamp = (x, a = 0, b = 1) => Math.max(a, Math.min(b, x));
const mtof = (m) => 440 * Math.pow(2, (m - 69) / 12);

const musicL = new Float32Array(N), musicR = new Float32Array(N);
const drumL = new Float32Array(N), drumR = new Float32Array(N);
const fxL = new Float32Array(N), fxR = new Float32Array(N);

// 确定性噪声
let noiseSeed = 0x9e3779b9;
function noise() {
  noiseSeed ^= noiseSeed << 13;
  noiseSeed ^= noiseSeed >>> 17;
  noiseSeed ^= noiseSeed << 5;
  return ((noiseSeed >>> 0) / 2147483648) - 1;
}
function panGains(pan) {
  const p = clamp(pan);
  return [Math.cos(p * Math.PI / 2), Math.sin(p * Math.PI / 2)];
}
function add(busL, busR, i, l, r) {
  if (i >= 0 && i < N) { busL[i] += l; busR[i] += r; }
}

// ============================== 乐器 ==============================
function addPad(t0, dur, tones, gain = 0.05, bright = 0.25, attack = 0.34, release = 0.85) {
  const start = Math.max(0, Math.floor(t0 * SR));
  const end = Math.min(N, Math.floor((t0 + dur + release) * SR));
  tones.forEach((m, idx) => {
    const f = mtof(m);
    const detL = 1 + 0.0030 * (1 + idx * 0.14), detR = 1 - 0.0030 * (1 + idx * 0.11);
    const pan = 0.5 + 0.24 * Math.sin(idx * 1.7 + m * 0.31);
    const [pl, pr] = panGains(pan);
    const gl = pl * gain, gr = pr * gain;
    let phL = idx * 0.7, phR = idx * 1.1 + 0.4;
    const lfoF = 0.11 + idx * 0.027;
    for (let i = start; i < end; i++) {
      const dt = (i - start) / SR;
      const env = dt < attack ? (dt / attack) * (dt / attack) * (3 - 2 * dt / attack)
        : dt < dur ? 1 : Math.max(0, 1 - (dt - dur) / release);
      const lfo = 1 + 0.035 * Math.sin(TAU * lfoF * dt + idx * 1.3);
      phL += TAU * f * detL * lfo / SR;
      phR += TAU * f * detR * lfo / SR;
      const sL = Math.sin(phL) + 0.25 * Math.sin(2 * phL + 0.4) + (0.09 + 0.07 * bright) * Math.sin(3 * phL + 0.8) + bright * 0.035 * Math.sin(4 * phL + 0.2);
      const sR = Math.sin(phR) + 0.25 * Math.sin(2 * phR + 0.9) + (0.09 + 0.07 * bright) * Math.sin(3 * phR + 0.2) + bright * 0.035 * Math.sin(4 * phR + 0.7);
      musicL[i] += sL * env * gl * 0.42;
      musicR[i] += sR * env * gr * 0.42;
    }
  });
}

// 低音（律动型）
function addBass(t0, dur, midi, gain = 0.2) {
  const start = Math.max(0, Math.floor(t0 * SR));
  const len = Math.floor((dur + 0.11) * SR);
  const f = mtof(midi);
  let ph = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const env = (dt < 0.012 ? dt / 0.012 : 1) * (0.58 + 0.42 * Math.exp(-dt / 0.17))
      * (dt < dur ? 1 : Math.max(0, 1 - (dt - dur) / 0.11));
    ph += TAU * f / SR;
    const s = Math.sin(ph) + 0.20 * Math.sin(2 * ph + 0.25) + 0.06 * Math.sin(3 * ph);
    const v = s * env * gain * 0.72;
    add(musicL, musicR, start + i, v * 0.707, v * 0.707);
  }
}

// 长低音（收尾 / 氛围）
function addSub(t0, dur, midi, gain = 0.15, attack = 0.06, release = 0.35) {
  const start = Math.max(0, Math.floor(t0 * SR));
  const end = Math.min(N, Math.floor((t0 + dur + release) * SR));
  const f = mtof(midi);
  let ph = 0;
  for (let i = start; i < end; i++) {
    const dt = (i - start) / SR;
    const env = dt < attack ? dt / attack : dt < dur ? 1 : Math.max(0, 1 - (dt - dur) / release);
    ph += TAU * f / SR;
    const s = Math.sin(ph) + 0.14 * Math.sin(2 * ph + 0.2);
    const v = s * env * gain * 0.72;
    add(musicL, musicR, i, v * 0.707, v * 0.707);
  }
}

// 拨弦 / 琶音
function addPluck(t0, midi, gain = 0.052, pan = 0.5, decay = 0.22, echoes = true) {
  const f = mtof(midi);
  const layers = echoes ? [[0, 1, pan], [0.30, 0.30, 1 - pan], [0.60, 0.13, pan]] : [[0, 1, pan]];
  for (const [delay, gmul, p] of layers) {
    const start = Math.max(0, Math.floor((t0 + delay) * SR));
    const len = Math.min(N - start, Math.floor(Math.min(2.2, decay * 7) * SR));
    if (len <= 0) continue;
    const [pl, pr] = panGains(p);
    let ph = 0;
    for (let i = 0; i < len; i++) {
      const dt = i / SR;
      const env = (1 - Math.exp(-dt / 0.004)) * Math.exp(-dt / decay);
      ph += TAU * f / SR;
      const s = Math.sin(ph) + 0.34 * Math.sin(2 * ph + 0.2) + 0.12 * Math.sin(3 * ph + 0.5);
      const v = s * env * gain * gmul;
      const k = start + i;
      if (k < N) { musicL[k] += v * pl; musicR[k] += v * pr; }
    }
  }
}

function addKick(t, gain = 0.8) {
  const start = Math.max(0, Math.floor(t * SR));
  const len = Math.min(N - start, Math.floor(0.46 * SR));
  let ph = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const f = 46 + 96 * Math.exp(-dt * 29);
    ph += TAU * f / SR;
    const env = Math.exp(-dt * 9.2) * (1 - Math.exp(-dt / 0.002));
    const click = Math.exp(-dt * 85) * Math.sin(TAU * 1250 * dt) * 0.22;
    const s = (Math.sin(ph) * env + click) * gain * 0.62;
    const k = start + i;
    if (k < N) { drumL[k] += s; drumR[k] += s; }
  }
}

function addHat(t, gain = 0.1, decay = 0.035, pan = 0.58) {
  const start = Math.max(0, Math.floor(t * SR));
  const len = Math.min(N - start, Math.floor(decay * 9 * SR));
  const [pl, pr] = panGains(pan);
  let prev = 0, prev2 = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const x = noise();
    const hp1 = x - prev; prev = x;
    const hp2 = hp1 - prev2; prev2 = hp1; // 近似高通
    const env = Math.exp(-dt / decay) * (1 - Math.exp(-dt / 0.0015));
    const s = hp2 * env * gain * 0.34;
    const k = start + i;
    if (k < N) { drumL[k] += s * pl; drumR[k] += s * pr; }
  }
}

function addClap(t, gain = 0.2) {
  const start = Math.max(0, Math.floor(t * SR));
  const len = Math.min(N - start, Math.floor(0.3 * SR));
  let lpL = 0, lpR = 0, hpL = 0, hpR = 0, prevL = 0, prevR = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const nL = noise(), nR = noise();
    lpL += 0.36 * (nL - lpL); lpR += 0.36 * (nR - lpR);
    const bL = lpL - hpL; const bR = lpR - hpR; hpL += 0.06 * (lpL - hpL); hpR += 0.06 * (lpR - hpR);
    let env = Math.exp(-dt * 34);
    if (dt > 0.012) env += 0.62 * Math.exp(-(dt - 0.012) * 36);
    if (dt > 0.025) env += 0.45 * Math.exp(-(dt - 0.025) * 34);
    const body = Math.sin(TAU * 178 * dt) * Math.exp(-dt * 46) * 0.35;
    const s = (bL * env + body) * gain * 0.30;
    const sR = (bR * env + body) * gain * 0.30;
    const k = start + i;
    if (k < N) { drumL[k] += s; drumR[k] += sR; }
  }
}

// ============================== 音效 ==============================
function addBlip(t, freq, gain = 0.06, decay = 0.22, pan = 0.5) {
  const start = Math.max(0, Math.floor(t * SR));
  const len = Math.min(N - start, Math.floor(decay * 7 * SR));
  if (len <= 0) return;
  const [pl, pr] = panGains(pan);
  let ph = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const env = (1 - Math.exp(-dt / 0.004)) * Math.exp(-dt / decay);
    ph += TAU * freq / SR;
    const s = (Math.sin(ph) + 0.22 * Math.sin(2 * ph + 0.3) + 0.08 * Math.sin(3 * ph + 0.2)) * env * gain;
    const k = start + i;
    if (k < N) { fxL[k] += s * pl; fxR[k] += s * pr; }
  }
}
function addChime(t, midis, gain = 0.05, spacing = 0.075, decay = 0.42, pan = 0.5) {
  midis.forEach((m, i) => addBlip(t + i * spacing, mtof(m), gain * (1 - i * 0.04), decay, mixPan(pan, i, midis.length)));
}
function mixPan(base, i, n) {
  if (n <= 1) return base;
  const spread = 0.24;
  const off = (i / (n - 1) - 0.5) * 2 * spread;
  return clamp(base + off);
}
function addTick(t, freq = 1400, gain = 0.045, pan = 0.5) {
  addBlip(t, freq, gain, 0.055, pan);
}
function addClick(t, gain = 0.018, pan = 0.5) {
  const start = Math.max(0, Math.floor(t * SR));
  const len = Math.min(N - start, Math.floor(0.035 * SR));
  const [pl, pr] = panGains(pan);
  let prev = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const x = noise();
    const hp = x - prev; prev = x;
    const env = Math.exp(-dt * 210) * (1 - Math.exp(-dt / 0.001));
    const s = hp * env * gain;
    const k = start + i;
    if (k < N) { fxL[k] += s * pl; fxR[k] += s * pr; }
  }
}

// 带通扫频噪声：whoosh / riser
function addSweep(t0, dur, gain = 0.1, fStart = 400, fEnd = 2600, shape = 'whoosh', pan = 0.5) {
  const start = Math.max(0, Math.floor(t0 * SR));
  const len = Math.min(N - start, Math.floor(dur * SR));
  if (len <= 0) return;
  let lpL = 0, bpL = 0, lpR = 0, bpR = 0;
  let ph = 0;
  const f0 = mtof(43), f1 = mtof(67);
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const u = dt / dur;
    const f = fStart * Math.pow(fEnd / fStart, u);
    const a = clamp(f / SR * 2.6, 0.02, 0.55);
    const nL = noise(), nR = noise();
    lpL += a * (nL - lpL); bpL += a * 0.42 * (lpL - bpL);
    lpR += a * (nR - lpR); bpR += a * 0.42 * (lpR - bpR);
    const bandL = lpL - bpL, bandR = lpR - bpR;
    let env;
    if (shape === 'riser') env = Math.pow(u, 2.2) * (1 - Math.pow(u, 12));
    else env = Math.pow(Math.sin(Math.PI * u), 2);
    const p = pan + (u - 0.5) * 0.35;
    const [pl, pr] = panGains(clamp(p));
    let sL = bandL * env * gain, sR = bandR * env * gain;
    if (shape === 'riser') {
      ph += TAU * (f0 * Math.pow(f1 / f0, u)) / SR;
      const tone = Math.sin(ph) * env * gain * 0.35;
      sL += tone * 0.7; sR += tone * 0.7;
    }
    const k = start + i;
    if (k < N) { fxL[k] += sL * (0.6 + 0.4 * pl); fxR[k] += sR * (0.6 + 0.4 * pr); }
  }
}

function addImpact(t, gain = 0.5, boom = true) {
  const start = Math.max(0, Math.floor(t * SR));
  const len = Math.min(N - start, Math.floor(1.5 * SR));
  if (len <= 0) return;
  let ph = 0;
  let lpL = 0, lpR = 0, hpL = 0, hpR = 0, pL = 0, pR = 0;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    let sL = 0, sR = 0;
    if (boom) {
      const f = 32 + 48 * Math.exp(-dt * 10);
      ph += TAU * f / SR;
      const b = Math.sin(ph) * Math.exp(-dt * 3.6) * (1 - Math.exp(-dt / 0.004)) * 0.85;
      sL += b; sR += b;
    }
    // 高频闪烁噪声尾音
    const nL = noise(), nR = noise();
    const hL = nL - pL; pL = nL;
    const hR = nR - pR; pR = nR;
    const tail = Math.exp(-dt * 2.4) * (1 - Math.exp(-dt / 0.002));
    sL += hL * tail * 0.22; sR += hR * tail * 0.22;
    lpL += 0.05 * (nL - lpL); lpR += 0.05 * (nR - lpR);
    const air = Math.exp(-dt * 1.6) * 1.2;
    sL += (lpL - hpL) * air * 0.22; hpL += 0.02 * (lpL - hpL);
    sR += (lpR - hpR) * air * 0.22; hpR += 0.02 * (lpR - hpR);
    const k = start + i;
    if (k < N) { fxL[k] += sL * gain * 0.6; fxR[k] += sR * gain * 0.6; }
  }
}

function addShimmer(t, midis, dur = 2.2, gain = 0.025) {
  midis.forEach((m, idx) => {
    const start = Math.max(0, Math.floor(t * SR));
    const len = Math.min(N - start, Math.floor(dur * SR));
    const f = mtof(m);
    let ph = idx * 1.1;
    const [pl, pr] = panGains(0.3 + idx * 0.4 / Math.max(1, midis.length - 1));
    for (let i = 0; i < len; i++) {
      const dt = i / SR;
      const env = Math.sin(Math.PI * Math.pow(dt / dur, 0.55)) * Math.exp(-dt * 1.2);
      const trem = 0.82 + 0.18 * Math.sin(TAU * (3.2 + idx * 0.6) * dt + idx);
      ph += TAU * f / SR;
      const s = (Math.sin(ph) + 0.18 * Math.sin(2 * ph + 0.4)) * env * trem * gain;
      const k = start + i;
      if (k < N) { fxL[k] += s * pl; fxR[k] += s * pr; }
    }
  });
}

// ============================== 和声与编曲 ==============================
const CH_DM = [50, 53, 57, 60, 64];   // Dm9
const CH_BB = [46, 50, 53, 57, 60];   // Bbmaj7
const CH_F  = [53, 57, 60, 64, 67];   // Fmaj9
const CH_C  = [48, 55, 60, 62, 64];   // Cadd9
const BASS_ROOT = { Dm: 38, Bb: 34, F: 41, C: 36 };
const mixCh = { Dm: CH_DM, Bb: CH_BB, F: CH_F, C: CH_C };
const prog = ['Dm', 'Bb', 'F', 'C', 'Dm', 'Bb', 'F', 'C', 'Dm', 'Bb', 'F', 'C', 'Dm', 'Bb', 'F', 'C', 'Dm', 'Bb', 'F', 'C', 'Dm', 'Bb', 'F', 'C', 'F'];
const chords = prog.map((name, i) => ({ t: i * 2.4, name, tones: mixCh[name], root: BASS_ROOT[name] }));
const CHORD_LEN = 2.4;

// 1) Pad：铺底
for (const ch of chords) {
  const t = ch.t;
  let gain = 0.050, bright = 0.25;
  if (t < 2.4) { gain = 0.040; bright = 0.10; }
  else if (t < 4.8) { gain = 0.046; bright = 0.18; }
  else if (t < 15.0) { gain = 0.050; bright = 0.28; }
  else if (t < 20.4) { gain = 0.054; bright = 0.34; }
  else if (t < 25.0) { gain = 0.056; bright = 0.30; }
  else if (t < 30.0) { gain = 0.058; bright = 0.40; }
  else if (t < 42.0) { gain = 0.054; bright = 0.34; }
  else if (t < 53.4) { gain = 0.052; bright = 0.28; }
  else { gain = 0.060; bright = 0.46; }
  addPad(t, CHORD_LEN, ch.tones, gain, bright, t < 2.4 ? 0.6 : 0.34, 0.9);
  // 高潮段落叠加高八度亮色垫音
  if (t >= 15.0 && t < 30.0) addPad(t, CHORD_LEN, [ch.tones[2] + 12, ch.tones[4] + 12], 0.017, 0.5, 0.5, 0.9);
  if (t >= 53.4) addPad(t, CHORD_LEN, [ch.tones[1] + 12, ch.tones[3] + 12], 0.022, 0.55, 0.5, 1.2);
}

// 2) Bass：律动 + 长音
for (const ch of chords) {
  const cs = ch.t;
  for (let k = 0; k < 8; k++) {
    const t = cs + k * 0.3;
    if (t < 5.4 || t >= 53.4) continue;
    if (t >= 20.4 && t < 25.0) {
      if (k % 2 !== 0) continue;
      const semi = [0, 0, 12, 7][k / 2] ?? 0;
      addBass(t, 0.5, ch.root + semi, 0.155);
    } else {
      const semi = [0, 0, 12, 0, 7, 0, 12, 7][k];
      addBass(t, 0.24, ch.root + semi, k % 2 === 0 ? 0.205 : 0.160);
    }
  }
}
// 开场低音与结尾长音
addSub(3.02, 2.25, 34, 0.08, 0.25, 0.3);
addSub(53.4, 1.75, 41, 0.16, 0.08, 0.4);
addSub(55.2, 2.35, 36, 0.16, 0.08, 0.4);
addSub(57.6, 2.3, 41, 0.17, 0.08, 0.9);

// 3) 琶音 / 拨弦
const arpSeq = [1, 2, 3, 2, 4, 3, 2, 3, 1, 2, 4, 3, 2, 3, 2, 1];
for (const ch of chords) {
  const cs = ch.t;
  for (let k = 0; k < 16; k++) {
    const t = cs + k * 0.15;
    if (t < 5.4 || t >= 58.8) continue;
    let gain = 0.050, decay = 0.21, note;
    const idx = arpSeq[k];
    if (t < 15.0) {
      if (k === 7 || k === 15) continue;
      gain = k % 4 === 0 ? 0.054 : 0.040;
      note = ch.tones[idx] + 12;
    } else if (t < 20.4) {
      gain = k % 4 === 0 ? 0.056 : 0.043;
      note = ch.tones[idx] + 12;
    } else if (t < 25.0) {
      if (k % 2 !== 0) continue;
      gain = 0.043; decay = 0.26;
      note = ch.tones[idx] + 12;
    } else if (t < 30.0) {
      gain = k % 4 === 0 ? 0.058 : 0.045;
      note = ch.tones[idx] + 12 + (k % 8 === 6 ? 12 : 0);
    } else if (t < 42.0) {
      gain = k % 4 === 0 ? 0.054 : 0.041;
      note = ch.tones[idx] + 12;
    } else if (t < 53.4) {
      gain = k % 4 === 0 ? 0.050 : 0.039;
      note = ch.tones[idx] + 12;
    } else {
      // 收尾：放缓为八分音符的闪烁琶音
      if (k % 2 !== 0) continue;
      gain = 0.040; decay = 0.42;
      note = ch.tones[[1, 2, 3, 4, 3, 2, 3, 1][k / 2] ?? 2] + 12;
    }
    const pan = 0.5 + 0.26 * Math.sin(k * 1.9 + (ch.t % 2.4));
    addPluck(t, note, gain, pan, decay, true);
    // 蒙太奇 / 对比段的高音闪烁
    if (t >= 30.0 && t < 53.4 && k % 4 === 2) addBlip(t, mtof(ch.tones[4] + 24), 0.012, 0.22, k % 8 === 2 ? 0.34 : 0.66);
  }
}

// 4) 鼓组
const kicks = [];
for (let k = 9; k <= 88; k++) {
  const t = k * 0.6;
  if (t >= 20.4 && t < 25.0) {
    if (k % 2 === 0) kicks.push({ t, gain: 0.56 });
    continue;
  }
  let gain = 0.72;
  if (t >= 15.0 && t < 20.4) gain = 0.82;
  else if (t >= 25.0 && t < 30.0) gain = 0.86;
  else if (t >= 30.0 && t < 42.0) gain = 0.80;
  else if (t >= 42.0) gain = 0.76;
  kicks.push({ t, gain });
}
for (const k of kicks) addKick(k.t, k.gain);
// 收尾的低频脉冲
addKick(53.4, 0.45); addKick(55.8, 0.34); addKick(58.2, 0.28);

// 踩镲（反拍 + 蒙太奇 16 分幽灵音）
for (let n = 0; n < 180; n++) {
  const t = 0.3 + 0.6 * n;
  if (t < 5.4 || t >= 53.2) continue;
  let g = 0.10;
  if (t >= 20.4 && t < 25.0) g = 0.060;
  if (t >= 42.0) g = 0.088;
  addHat(t, g, 0.034, 0.58 + 0.12 * Math.sin(n * 1.7));
  if (t >= 5.4 && t < 15.0 && n % 2 === 1) addHat(t, 0.030, 0.022, 0.42);
}
for (let n = 0; n < 80; n++) {
  const t = 30.0 + 0.15 * n;
  if (t >= 53.2) break;
  if (n % 2 === 1) addHat(t, 0.034, 0.020, 0.38 + 0.2 * Math.sin(n));
}
// 拍手 / 军鼓（二、四拍）
for (let m = 0; m < 24; m++) {
  for (const off of [0.6, 1.8]) {
    const t = m * 2.4 + off;
    if (t < 7.2 || t >= 53.0) continue;
    if (t >= 20.4 && t < 25.0) { if (off === 1.8) addClap(t, 0.12); continue; }
    addClap(t, t >= 30.0 && t < 42.0 ? 0.24 : 0.20);
  }
}

// ============================== 音效编排（与画面同步） ==============================
// 开场：提示音 / 划除 / 品牌登场
addBlip(0.72, 196, 0.04, 0.12, 0.4);
addBlip(1.02, 175, 0.04, 0.12, 0.5);
addBlip(1.32, 156, 0.04, 0.12, 0.6);
addSweep(2.08, 0.44, 0.16, 900, 3800, 'whoosh', 0.5);
addBlip(2.16, 92, 0.13, 0.22, 0.5);
addBlip(2.42, 62, 0.18, 0.35, 0.5);
addSweep(2.72, 0.62, 0.12, 320, 2200, 'riser', 0.5);
addImpact(3.0, 0.62, true);
addChime(3.02, [77, 81, 84, 88, 91], 0.055, 0.085, 0.85, 0.5);
addShimmer(3.05, [77, 84, 88, 91], 2.3, 0.022);
addSweep(4.80, 0.60, 0.12, 420, 2600, 'riser', 0.5);

// 01 轻量登场：界面元素与标注的轻微提示音
addSweep(5.22, 0.55, 0.10, 380, 2600, 'whoosh', 0.5);
addImpact(5.4, 0.34, true);
[5.66, 5.92, 6.18, 6.44, 6.70, 6.96].forEach((t, i) => addTick(t, 1100 + i * 95, 0.032, 0.35 + i * 0.06));
addSweep(5.62, 0.58, 0.07, 500, 2400, 'whoosh', 0.68);
addChime(6.5, [84, 88], 0.035, 0.09, 0.36, 0.6);
addTick(6.76, 1500, 0.030, 0.72);
addChime(7.3, [86, 91], 0.033, 0.09, 0.34, 0.35);

// 02 YZP：章节进入 → 排他性 → 安全加密 → 测试
addSweep(14.40, 0.60, 0.13, 420, 3200, 'riser', 0.5);
addImpact(15.0, 0.46, true);
addSweep(14.92, 0.55, 0.07, 600, 2600, 'whoosh', 0.45);
addBlip(15.16, 523.25, 0.045, 0.32, 0.4);
addChime(15.9, [79, 84], 0.03, 0.08, 0.3, 0.66);
// 7-Zip / WinRAR / 其他工具：否定提示音
[15.84, 16.08, 16.32].forEach((t, i) => {
  addBlip(t + 0.34, 330 - i * 22, 0.050, 0.10, 0.64);
  addBlip(t + 0.41, 247 - i * 18, 0.050, 0.13, 0.64);
});
// Y压缩打开成功
addChime(16.82, [76, 79, 84, 88], 0.056, 0.075, 0.55, 0.5);
addShimmer(16.86, [79, 84, 88], 1.3, 0.018);
// 过渡到安全加密
addSweep(20.04, 0.42, 0.08, 500, 2200, 'whoosh', 0.5);
addImpact(20.34, 0.28, false);
addSweep(20.3, 0.55, 0.06, 420, 2000, 'whoosh', 0.35);
addTick(20.96, 1320, 0.04, 0.72);
// 加密条目逐项点亮
[21.06, 21.20, 21.34, 21.48].forEach((t, i) => addBlip(t, 587.33 * Math.pow(2, [0, 2, 4, 7][i] / 12), 0.044, 0.20, 0.35 + i * 0.1));
// 过渡到测试 / CLI
addSweep(24.74, 0.42, 0.08, 520, 2400, 'whoosh', 0.5);
addTick(24.99, 1500, 0.032, 0.4);
// 终端打字声 + 输出提示
for (let t = 25.83; t < 26.74; t += 0.055) addClick(t, 0.020, 0.34);
for (let t = 27.05; t < 27.78; t += 0.055) addClick(t, 0.020, 0.34);
addChime(26.76, [79, 84], 0.045, 0.075, 0.32, 0.42);
addBlip(26.53, 620, 0.045, 0.16, 0.68); // 结果徽章弹出
addChime(26.57, [88, 91], 0.032, 0.08, 0.4, 0.68);
addChime(27.86, [81, 84, 88], 0.050, 0.075, 0.42, 0.42);
addShimmer(27.86, [81, 88], 1.2, 0.016);
addSweep(29.30, 0.70, 0.13, 420, 3300, 'riser', 0.5);

// 03 蒙太奇：五张卡片依次出现
addImpact(30.0, 0.42, true);
addSweep(29.9, 0.52, 0.075, 560, 2600, 'whoosh', 0.5);
const cardTimes = [30.62, 31.95, 33.28, 34.61, 35.94];
const cardNotes = [77, 81, 84, 88, 91];
cardTimes.forEach((t, i) => {
  addSweep(t - 0.08, 0.4, 0.050, 480, 2400, 'whoosh', 0.3 + i * 0.1);
  addBlip(t, 130, 0.07, 0.12, 0.5);
  addBlip(t + 0.03, mtof(cardNotes[i]), 0.036, 0.28, 0.3 + i * 0.1);
});
// 安全解压卡片的“通过”提示音
addChime(35.08, [84, 88], 0.028, 0.07, 0.28, 0.6);
addSweep(41.3, 0.7, 0.12, 420, 3200, 'riser', 0.5);

// 04 对比：表头、逐行出现、总结
addImpact(42.0, 0.40, true);
addSweep(41.9, 0.52, 0.08, 540, 2600, 'whoosh', 0.5);
addSweep(42.40, 0.55, 0.06, 500, 2200, 'whoosh', 0.68);
const rowTimes = [42.98, 43.58, 44.18, 44.78, 45.38, 45.98, 46.58];
rowTimes.forEach((t, i) => addBlip(t + 0.02, mtof(65 + [0, 2, 4, 7, 9, 12, 14][i]), 0.026, 0.16, 0.72));
addChime(44.28, [84, 88], 0.036, 0.08, 0.38, 0.25); // YZP 专属格式行
[50.42, 50.50, 50.58, 50.66].forEach((t, i) => addBlip(t, mtof(77 + [0, 2, 4, 7][i]), 0.034, 0.20, 0.32 + i * 0.12));
// 总结出现时的主题和弦提示，让结尾更有记忆点
addChime(50.44, [77, 81, 84, 88], 0.040, 0.065, 0.75, 0.5);
addSweep(52.70, 0.70, 0.13, 420, 3300, 'riser', 0.5);

// 05 Closing：定格、收束
addImpact(53.4, 0.62, true);
addSweep(53.3, 0.66, 0.08, 600, 2600, 'whoosh', 0.5);
addChime(53.46, [77, 81, 84, 88, 91, 96], 0.048, 0.085, 1.0, 0.5);
addShimmer(53.5, [77, 84, 88, 91], 4.8, 0.020);
[54.28, 54.365, 54.45, 54.535].forEach((t, i) => addTick(t, 1150 + i * 90, 0.034, 0.34 + i * 0.1));
addBlip(54.74, 180, 0.065, 0.14, 0.5);
addChime(54.78, [84, 88, 91], 0.036, 0.08, 0.5, 0.5);
addSweep(57.95, 1.6, 0.03, 500, 1800, 'whoosh', 0.5);

// ============================== 侧链与混音 ==============================
const duck = new Float32Array(N).fill(1);
for (const k of kicks) {
  const start = Math.floor(k.t * SR);
  const len = Math.min(N - start, Math.floor(0.55 * SR));
  const depth = k.gain < 0.6 ? 0.16 : 0.25;
  for (let i = 0; i < len; i++) {
    const dt = i / SR;
    const g = 1 - depth * Math.exp(-dt / 0.15) * (1 - Math.exp(-dt / 0.004));
    if (g < duck[start + i]) duck[start + i] = g;
  }
}

const outL = new Float32Array(N), outR = new Float32Array(N);
let peak = 0;
for (let i = 0; i < N; i++) {
  const t = i / SR;
  // 开头淡入与结尾淡出
  let master = 1;
  if (t < 0.35) master = t / 0.35;
  if (t > 58.8) master = Math.pow(clamp(1 - (t - 58.8) / 1.2), 1.3);
  const mL = musicL[i] * duck[i] * 0.92;
  const mR = musicR[i] * duck[i] * 0.92;
  const l = (mL + drumL[i] * 0.88 + fxL[i] * 0.90) * master;
  const r = (mR + drumR[i] * 0.88 + fxR[i] * 0.90) * master;
  outL[i] = l; outR[i] = r;
  const a = Math.max(Math.abs(l), Math.abs(r));
  if (a > peak) peak = a;
}
// 归一化 + 极轻微软限幅
const norm = 0.90 / (peak || 1);
for (let i = 0; i < N; i++) {
  outL[i] = Math.tanh(outL[i] * norm * 1.04) / Math.tanh(1.04) * 0.94;
  outR[i] = Math.tanh(outR[i] * norm * 1.04) / Math.tanh(1.04) * 0.94;
}

// 计算统计
let sumSq = 0, maxAbs = 0;
for (let i = 0; i < N; i++) {
  const l = outL[i], r = outR[i];
  sumSq += l * l + r * r;
  maxAbs = Math.max(maxAbs, Math.abs(l), Math.abs(r));
}
const rmsDb = 10 * Math.log10(sumSq / (2 * N) + 1e-12);
console.log(`音频合成完成：${DUR}s / ${SR}Hz / 立体声，raw peak=${peak.toFixed(3)}，normalized peak=${maxAbs.toFixed(3)} (${(20 * Math.log10(maxAbs)).toFixed(2)} dBFS)，RMS=${rmsDb.toFixed(2)} dBFS`);

// ============================== 写 WAV ==============================
const dataBytes = N * 4;
const buf = Buffer.alloc(44 + dataBytes);
buf.write('RIFF', 0); buf.writeUInt32LE(36 + dataBytes, 4); buf.write('WAVE', 8);
buf.write('fmt ', 12); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20); buf.writeUInt16LE(2, 22);
buf.writeUInt32LE(SR, 24); buf.writeUInt32LE(SR * 4, 28); buf.writeUInt16LE(4, 32); buf.writeUInt16LE(16, 34);
buf.write('data', 36); buf.writeUInt32LE(dataBytes, 40);
const dither = () => (noise() / 65536);
let off = 44;
for (let i = 0; i < N; i++) {
  const l = clamp(outL[i] + dither(), -1, 1);
  const r = clamp(outR[i] + dither(), -1, 1);
  buf.writeInt16LE(Math.round(l * 32767), off); off += 2;
  buf.writeInt16LE(Math.round(r * 32767), off); off += 2;
}
const outPath = path.join(BUILD, 'promo-audio.wav');
fs.writeFileSync(outPath, buf);
console.log('WAV ->', outPath, `(${(buf.length / 1024 / 1024).toFixed(1)} MB)`);

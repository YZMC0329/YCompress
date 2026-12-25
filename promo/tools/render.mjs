#!/usr/bin/env node
/**
 * 用无头 Edge + CDP 逐帧渲染 promo/src/index.html。
 *   node tools/render.mjs --stills "3,8.5,16,31,45,56"
 *   node tools/render.mjs --frames 0 60 30 png
 * 依赖：本机 Edge（或设置 EDGE_PATH）、Node 22+（内置 WebSocket/fetch）。
 */
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const BUILD = path.join(ROOT, 'build');
const WIDTH = 1920;
const HEIGHT = 1080;

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function findEdge() {
  const candidates = [
    process.env.EDGE_PATH,
    'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
    'C:/Program Files/Microsoft/Edge/Application/msedge.exe',
    'C:/Program Files/Google/Chrome/Application/chrome.exe',
    'C:/Program Files (x86)/Google/Chrome/Application/chrome.exe'
  ].filter(Boolean);
  for (const p of candidates) if (fs.existsSync(p)) return p;
  throw new Error('找不到 Edge/Chrome，请设置 EDGE_PATH');
}

class CDP {
  constructor(wsUrl) {
    this.wsUrl = wsUrl;
    this.nextId = 1;
    this.pending = new Map();
  }
  async connect() {
    this.ws = new WebSocket(this.wsUrl);
    await new Promise((resolve, reject) => {
      this.ws.addEventListener('open', resolve, { once: true });
      this.ws.addEventListener('error', reject, { once: true });
    });
    this.ws.addEventListener('message', (event) => {
      const msg = JSON.parse(event.data);
      if (msg.id && this.pending.has(msg.id)) {
        const { resolve, reject, timer } = this.pending.get(msg.id);
        clearTimeout(timer);
        this.pending.delete(msg.id);
        if (msg.error) reject(new Error(`${msg.error.message} (${msg.error.code})`));
        else resolve(msg.result);
      }
    });
  }
  send(method, params = {}, timeoutMs = 60000) {
    return new Promise((resolve, reject) => {
      const id = this.nextId++;
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new Error(`CDP timeout: ${method}`));
      }, timeoutMs);
      this.pending.set(id, { resolve, reject, timer });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }
  close() {
    try { this.ws?.close(); } catch {}
  }
}

async function launchBrowser() {
  const edge = findEdge();
  const profile = path.join(BUILD, 'edge-profile');
  fs.rmSync(profile, { recursive: true, force: true });
  fs.mkdirSync(profile, { recursive: true });
  const port = 9400 + Math.floor(Math.random() * 400);
  const args = [
    '--headless=new',
    `--remote-debugging-port=${port}`,
    `--user-data-dir=${profile}`,
    '--no-first-run',
    '--no-default-browser-check',
    '--disable-extensions',
    '--disable-background-networking',
    '--disable-component-update',
    '--disable-sync',
    '--hide-scrollbars',
    '--mute-audio',
    `--window-size=${WIDTH},${HEIGHT}`,
    '--force-device-scale-factor=1',
    '--allow-file-access-from-files',
    '--disable-features=Translate,OptimizationHints,msEdgeTranslate',
    'about:blank'
  ];
  const proc = spawn(edge, args, { stdio: ['ignore', 'ignore', 'pipe'] });
  let stderr = '';
  proc.stderr.on('data', (d) => { stderr += d.toString(); });
  let target = null;
  for (let i = 0; i < 120 && !target; i++) {
    try {
      const res = await fetch(`http://127.0.0.1:${port}/json/list`);
      const list = await res.json();
      target = list.find((x) => x.type === 'page');
    } catch {}
    if (!target) await sleep(100);
  }
  if (!target) {
    try { proc.kill(); } catch {}
    throw new Error('无法连接 Edge 调试端口\n' + stderr.slice(-2000));
  }
  return { proc, target };
}

async function evaluate(cdp, expression, awaitPromise = false) {
  const r = await cdp.send('Runtime.evaluate', { expression, awaitPromise, returnByValue: true });
  if (r.exceptionDetails) {
    const ex = r.exceptionDetails;
    throw new Error('页面脚本异常: ' + (ex.exception?.description || ex.text) + '\n' + JSON.stringify(ex));
  }
  return r.result?.value;
}

async function main() {
  const mode = process.argv[2];
  if (!mode) {
    console.error('用法: node tools/render.mjs --stills "1,10,20" | --frames [start] [end] [fps] [png|jpg]');
    process.exit(2);
  }
  fs.mkdirSync(BUILD, { recursive: true });
  const browser = await launchBrowser();
  const cdp = new CDP(browser.target.webSocketDebuggerUrl);
  const cleanup = () => {
    cdp.close();
    try { browser.proc.kill(); } catch {}
  };
  try {
    await cdp.connect();
    await cdp.send('Page.enable');
    await cdp.send('Runtime.enable');
    await cdp.send('Emulation.setDeviceMetricsOverride', {
      width: WIDTH, height: HEIGHT, deviceScaleFactor: 1, mobile: false,
      screenWidth: WIDTH, screenHeight: HEIGHT
    });
    const url = pathToFileURL(path.join(ROOT, 'src', 'index.html')).href;
    await cdp.send('Page.navigate', { url });

    let ready = false;
    for (let i = 0; i < 300; i++) {
      try {
        ready = await evaluate(cdp, 'Boolean(window.PROMO_READY)');
      } catch {}
      if (ready) break;
      await sleep(100);
    }
    if (!ready) throw new Error('页面在 30 秒内未就绪（window.PROMO_READY 未置位）');
    await evaluate(cdp, 'window.renderAt(0)');

    const duration = await evaluate(cdp, 'window.PROMO_DURATION || 60');
    console.log(`页面已就绪，时长 ${duration}s，视口 ${WIDTH}x${HEIGHT}`);

    const shoot = async (t, outPath, format, quality) => {
      await evaluate(cdp, `window.renderAt(${t})`);
      const params = { format, fromSurface: true, captureBeyondViewport: false };
      if (format === 'jpeg') params.quality = quality ?? 95;
      const shot = await cdp.send('Page.captureScreenshot', params);
      fs.writeFileSync(outPath, Buffer.from(shot.data, 'base64'));
    };

    if (mode === '--stills') {
      const times = (process.argv[3] || '0').split(',').map((x) => Number(x.trim())).filter(Number.isFinite);
      const dir = path.join(BUILD, 'stills');
      fs.mkdirSync(dir, { recursive: true });
      for (const t of times) {
        const out = path.join(dir, `t_${t.toFixed(2).padStart(5, '0')}.png`);
        const started = Date.now();
        await shoot(t, out, 'png');
        console.log(`still t=${t}s -> ${path.relative(ROOT, out)} (${Date.now() - started}ms)`);
      }
    } else if (mode === '--frames') {
      const start = Number(process.argv[3] ?? 0);
      const end = Number(process.argv[4] ?? duration);
      const fps = Number(process.argv[5] ?? 30);
      const fmt = (process.argv[6] ?? 'png').toLowerCase();
      const format = fmt === 'jpg' || fmt === 'jpeg' ? 'jpeg' : 'png';
      const ext = format === 'jpeg' ? 'jpg' : 'png';
      const dir = path.join(BUILD, 'frames');
      fs.mkdirSync(dir, { recursive: true });
      const first = Math.round(start * fps);
      const last = Math.round(end * fps);
      const total = last - first;
      const started = Date.now();
      for (let i = first; i < last; i++) {
        const t = i / fps;
        const out = path.join(dir, `frame_${String(i).padStart(5, '0')}.${ext}`);
        await shoot(t, out, format, 96);
        const done = i - first + 1;
        if (done % 30 === 0 || done === total) {
          const elapsed = (Date.now() - started) / 1000;
          const speed = done / elapsed;
          const eta = (total - done) / speed;
          console.log(`frames ${done}/${total} (${(done / total * 100).toFixed(1)}%) ${speed.toFixed(1)} fps, ETA ${eta.toFixed(0)}s`);
        }
      }
      console.log(`渲染完成: ${total} 帧 @ ${fps}fps，用时 ${((Date.now() - started) / 1000).toFixed(1)}s`);
    } else {
      throw new Error('未知模式: ' + mode);
    }
  } finally {
    cleanup();
  }
}

main().catch((err) => {
  console.error(err.stack || err.message || String(err));
  process.exit(1);
});

#!/usr/bin/env node
/**
 * 渲染宣传图（无头 Edge + CDP）：
 *   node tools/render-poster.mjs             # 横版 4:3（2000x1500）-> promo/Y压缩宣传图-4x3.png
 *   node tools/render-poster.mjs --vertical  # 竖版 3:4（1500x2000）-> promo/Y压缩宣传图-3x4.png
 */
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const VERTICAL = process.argv.includes('--vertical');
const WIDTH = VERTICAL ? 1500 : 2000;
const HEIGHT = VERTICAL ? 2000 : 1500;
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
  constructor(wsUrl) { this.wsUrl = wsUrl; this.nextId = 1; this.pending = new Map(); }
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
        clearTimeout(timer); this.pending.delete(msg.id);
        if (msg.error) reject(new Error(msg.error.message)); else resolve(msg.result);
      }
    });
  }
  send(method, params = {}, timeoutMs = 60000) {
    return new Promise((resolve, reject) => {
      const id = this.nextId++;
      const timer = setTimeout(() => { this.pending.delete(id); reject(new Error(`CDP timeout: ${method}`)); }, timeoutMs);
      this.pending.set(id, { resolve, reject, timer });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }
  close() { try { this.ws?.close(); } catch {} }
}

async function main() {
  const build = path.join(ROOT, 'build');
  fs.mkdirSync(build, { recursive: true });
  const profile = path.join(build, 'edge-poster-profile');
  fs.rmSync(profile, { recursive: true, force: true });
  fs.mkdirSync(profile, { recursive: true });
  const port = 9800 + Math.floor(Math.random() * 150);
  const proc = spawn(findEdge(), [
    '--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`,
    '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--hide-scrollbars',
    '--mute-audio', `--window-size=${WIDTH},${HEIGHT}`, '--force-device-scale-factor=1',
    '--allow-file-access-from-files', 'about:blank'
  ], { stdio: ['ignore', 'ignore', 'pipe'] });
  let target = null;
  for (let i = 0; i < 120 && !target; i++) {
    try {
      const res = await fetch(`http://127.0.0.1:${port}/json/list`);
      target = (await res.json()).find((x) => x.type === 'page');
    } catch {}
    if (!target) await sleep(100);
  }
  if (!target) { try { proc.kill(); } catch {} throw new Error('无法连接 Edge 调试端口'); }
  const cdp = new CDP(target.webSocketDebuggerUrl);
  try {
    await cdp.connect();
    await cdp.send('Page.enable');
    await cdp.send('Runtime.enable');
    await cdp.send('Emulation.setDeviceMetricsOverride', { width: WIDTH, height: HEIGHT, deviceScaleFactor: 1, mobile: false, screenWidth: WIDTH, screenHeight: HEIGHT });
    const htmlName = VERTICAL ? 'vertical.html' : 'poster.html';
    await cdp.send('Page.navigate', { url: pathToFileURL(path.join(ROOT, 'poster', htmlName)).href });
    let ready = false;
    for (let i = 0; i < 200; i++) {
      try {
        const r = await cdp.send('Runtime.evaluate', { expression: 'Boolean(window.POSTER_READY)', returnByValue: true });
        ready = Boolean(r.result?.value);
      } catch {}
      if (ready) break;
      await sleep(100);
    }
    if (!ready) throw new Error('宣传图页面未就绪');
    const shot = await cdp.send('Page.captureScreenshot', { format: 'png', fromSurface: true, captureBeyondViewport: false });
    const out = path.join(ROOT, VERTICAL ? 'Y压缩宣传图-3x4.png' : 'Y压缩宣传图-4x3.png');
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log(`Poster -> ${out} (${(fs.statSync(out).size / 1024).toFixed(0)} KB, ${WIDTH}x${HEIGHT})`);
  } finally {
    cdp.close();
    try { proc.kill(); } catch {}
    await sleep(300);
    try { fs.rmSync(profile, { recursive: true, force: true }); } catch {}
  }
}
main().catch((e) => { console.error(e); process.exit(1); });

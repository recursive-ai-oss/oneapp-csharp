// A small Chrome DevTools Protocol client for the page-driving scripts here: starts headless Chrome with a fresh profile (and optionally a static
// file server), and offers evaluate, click, type, key and screenshot helpers. Plain Node 22 or newer, no packages. It stops only the processes it started.

import { createServer } from 'node:http';
import { spawn } from 'node:child_process';
import { readFile, writeFile, mkdir, mkdtemp, rm } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';

const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm', '.css': 'text/css' };

/** Starts Chrome (and a server for `site`, when given; `spa` names the page that answers every address that is not a file) and returns the helpers; call `close()` when done. */
export async function launch({ site, out, chrome = '/usr/bin/google-chrome', width = 900, height = 700, spa = null }) {
  await mkdir(out, { recursive: true });
  let server = null, base = null;
  if (site) {
    server = createServer(async (req, res) => {
      const path = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
      let file = join(site, path.endsWith('/') ? path + 'index.html' : path);
      // A single-page app is served for every address that is not a file (spa names its page), as such an app's host does.
      if (spa && !extname(path) && !existsSync(file)) file = join(site, spa);
      else if (spa && path === '/') file = join(site, spa);
      let body;
      try { body = await readFile(file); } catch { res.writeHead(404); res.end('not found'); return; }
      res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream', 'cache-control': 'no-store' });
      res.end(body);
    });
    await new Promise((r) => server.listen(0, '127.0.0.1', r));
    base = `http://127.0.0.1:${server.address().port}`;
  }
  const profile = await mkdtemp(join(out, 'profile-'));
  const proc = spawn(chrome, ['--headless=new', `--user-data-dir=${profile}`, '--remote-debugging-port=0', '--no-first-run', '--no-default-browser-check',
    '--disable-gpu', ...(process.env.CDP_NO_SANDBOX ? ['--no-sandbox'] : []), `--window-size=${width},${height}`, 'about:blank'], { stdio: process.env.CDP_DEBUG ? 'inherit' : 'ignore' });
  console.log(`chrome pid ${proc.pid}${base ? ', server ' + base : ''}`);
  let ws;
  for (let i = 0; i < 300 && !ws; i++) {
    await new Promise((r) => setTimeout(r, 100));
    const f = join(profile, 'DevToolsActivePort');
    if (existsSync(f)) { const [port, path] = (await readFile(f, 'utf8')).trim().split('\n'); ws = `ws://127.0.0.1:${port}${path}`; }
  }
  if (!ws) throw new Error('Chrome did not start');
  const sock = new WebSocket(ws);
  await new Promise((r, j) => { sock.onopen = r; sock.onerror = j; });
  let seq = 0;
  const pending = new Map(), listeners = [], problems = [];
  sock.onmessage = (m) => {
    const msg = JSON.parse(m.data);
    if (msg.id) { const p = pending.get(msg.id); pending.delete(msg.id); msg.error ? p.j(new Error(JSON.stringify(msg.error))) : p.r(msg.result); } else listeners.forEach((l) => l(msg));
  };
  const send = (method, params = {}, sessionId) => new Promise((r, j) => { const id = ++seq; pending.set(id, { r, j }); sock.send(JSON.stringify({ id, method, params, sessionId })); });
  const { targetId } = await send('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
  const cdp = (method, params) => send(method, params, sessionId);
  listeners.push((m) => {
    if (m.sessionId !== sessionId) return;
    if (m.method === 'Runtime.consoleAPICalled' && ['error', 'assert'].includes(m.params.type)) problems.push('console.' + m.params.type + ': ' + m.params.args.map((a) => a.value ?? a.description).join(' '));
    if (m.method === 'Runtime.exceptionThrown') problems.push('exception: ' + (m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text));
  });
  await cdp('Page.enable'); await cdp('Runtime.enable'); await cdp('Log.enable');
  await cdp('Emulation.setFocusEmulationEnabled', { enabled: true });
  await cdp('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });

  const evaluate = async (expression) => {
    const r = await cdp('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
    return r.result.value;
  };
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  const until = async (expression, what, ms = 20000) => {
    const end = Date.now() + ms;
    while (Date.now() < end) { if (await evaluate(expression)) return; await sleep(50); }
    throw new Error('timed out waiting for ' + what);
  };
  const shot = async (name) => { const { data } = await cdp('Page.captureScreenshot', { format: 'png' }); await writeFile(join(out, name), Buffer.from(data, 'base64')); console.log('saved ' + name); };
  const mouse = async (type, x, y, extra = {}) => cdp('Input.dispatchMouseEvent', { type, x, y, ...extra });
  const click = async (x, y) => { await mouse('mouseMoved', x, y); await mouse('mousePressed', x, y, { button: 'left', clickCount: 1 }); await mouse('mouseReleased', x, y, { button: 'left', clickCount: 1 }); };
  const keyCodes = { Backspace: 8, Tab: 9, Enter: 13, Escape: 27, PageUp: 33, PageDown: 34, End: 35, Home: 36, ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, a: 65, k: 75 };
  const press = async (key, modifiers = 0) => {
    const o = { key, code: key, windowsVirtualKeyCode: keyCodes[key] ?? 0, modifiers };
    await cdp('Input.dispatchKeyEvent', { type: 'rawKeyDown', ...o });
    await cdp('Input.dispatchKeyEvent', { type: 'keyUp', ...o });
  };
  const close = async () => {
    proc.kill('SIGTERM');
    await new Promise((r) => { proc.once('exit', r); setTimeout(r, 3000); });
    server?.close();
    await rm(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  };
  const onEvent = (fn) => listeners.push((m) => { if (m.sessionId === sessionId) fn(m); });
  return { base, cdp, evaluate, until, sleep, shot, mouse, click, press, close, problems, onEvent, browser: send, targetId };
}

let failures = 0;
export function check(name, ok, detail = '') {
  console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${ok ? '' : ' ' + JSON.stringify(detail)}`);
  if (!ok) failures++;
}
export const failed = () => failures;

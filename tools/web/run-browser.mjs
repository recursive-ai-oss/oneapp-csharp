// Drives the published Todo.Browser sample in headless Chrome over the DevTools protocol, the way a person would use it, and checks the DOM
// after every step. Plain Node (22 or newer, for the built-in WebSocket and fetch), no packages.
//
//   node tools/web/run-browser.mjs --site <published wwwroot> --out <capture dir> [--chrome /usr/bin/google-chrome] [--bench]
//
// Starts a static server and Chrome with a fresh profile under --out, stops only those two processes, fails on any console error,
// uncaught exception or failed request, and writes PNG screenshots to --out.

import { createServer } from 'node:http';
import { spawn } from 'node:child_process';
import { readFile, writeFile, mkdir, mkdtemp, rm, readdir } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]?.startsWith('--') || all[i + 1] === undefined ? true : all[i + 1]]] : a), []));
const site = args.site, out = args.out, chromePath = args.chrome ?? '/usr/bin/google-chrome';
if (!site || !out) throw new Error('usage: run-browser.mjs --site <dir> --out <dir> [--chrome <path>] [--bench]');
await mkdir(out, { recursive: true });

const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm', '.css': 'text/css' };
const server = createServer(async (req, res) => {
  const path = normalize(decodeURIComponent(new URL(req.url, 'http://x').pathname)).replace(/^(\.\.[/\\])+/, '');
  const file = join(site, path.endsWith('/') ? path + 'index.html' : path);
  try {
    const body = await readFile(file);
    res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream', 'cache-control': 'no-store' });
    res.end(body);
  } catch {
    res.writeHead(404); res.end('not found');
  }
});
await new Promise((r) => server.listen(0, '127.0.0.1', r));
const base = `http://127.0.0.1:${server.address().port}`;

const profile = await mkdtemp(join(out, 'profile-'));
const chrome = spawn(chromePath, ['--headless=new', `--user-data-dir=${profile}`, '--remote-debugging-port=0', '--no-first-run',
  '--no-default-browser-check', '--disable-gpu', '--window-size=900,700', 'about:blank'], { stdio: 'ignore' });
console.log(`chrome pid ${chrome.pid}, server ${base}`);

const problems = [];
let failures = 0;
function check(name, ok, detail = '') {
  console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${ok ? '' : ' ' + JSON.stringify(detail)}`);
  if (!ok) failures++;
}
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

async function cleanup() {
  chrome.kill('SIGTERM');
  await new Promise((r) => { chrome.once('exit', r); setTimeout(r, 3000); });
  server.close();
  await rm(profile, { recursive: true, force: true });
}

try {
  // Chrome writes its debugging port and browser websocket path to the profile once it listens.
  let ws;
  for (let i = 0; i < 100 && !ws; i++) {
    await new Promise((r) => setTimeout(r, 100));
    const f = join(profile, 'DevToolsActivePort');
    if (existsSync(f)) { const [port, path] = (await readFile(f, 'utf8')).trim().split('\n'); ws = `ws://127.0.0.1:${port}${path}`; }
  }
  if (!ws) throw new Error('Chrome did not start');
  const sock = new WebSocket(ws);
  await new Promise((r, j) => { sock.onopen = r; sock.onerror = j; });
  let seq = 0;
  const pending = new Map();
  const listeners = [];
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
    if (m.method === 'Log.entryAdded' && m.params.entry.level === 'error') problems.push('log: ' + m.params.entry.text + ' ' + (m.params.entry.url ?? ''));
    if (m.method === 'Network.loadingFailed') problems.push('request failed: ' + m.params.errorText);
    if (m.method === 'Network.responseReceived' && m.params.response.status >= 400) problems.push(`HTTP ${m.params.response.status} ${m.params.response.url}`);
  });
  await cdp('Page.enable'); await cdp('Runtime.enable'); await cdp('Log.enable'); await cdp('Network.enable');
  await cdp('Emulation.setFocusEmulationEnabled', { enabled: true }); // headless pages are not focused otherwise, and focus events need a focused page
  await cdp('Emulation.setDeviceMetricsOverride', { width: 900, height: 700, deviceScaleFactor: 1, mobile: false });

  const evaluate = async (expression) => {
    const r = await cdp('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
    return r.result.value;
  };
  const until = async (expression, what, ms = 20000) => {
    const end = Date.now() + ms;
    while (Date.now() < end) { if (await evaluate(expression)) return; await new Promise((r) => setTimeout(r, 50)); }
    throw new Error('timed out waiting for ' + what);
  };
  const shot = async (name) => { const { data } = await cdp('Page.captureScreenshot', { format: 'png' }); await writeFile(join(out, name), Buffer.from(data, 'base64')); console.log('saved ' + name); };

  // Helpers evaluated inside the page: the todo element's shadow root, state of its list, the centre of an element in viewport coordinates.
  await cdp('Page.addScriptToEvaluateOnNewDocument', { source: `
    window.$$ = (id) => document.getElementById(id).shadowRoot;
    window.state = (id) => { const r = $$(id); return {
      heading: r.querySelector('h1')?.textContent ?? null,
      rows: [...r.querySelectorAll('li')].map((li) => ({ title: li.querySelector('.title').textContent, done: li.classList.contains('done'), checked: li.querySelector('input').checked })),
      summary: r.querySelector('.summary')?.textContent ?? null,
      empty: r.querySelector('.empty')?.textContent ?? null,
      draft: r.querySelector('#new-title').value,
      addDisabled: r.querySelector('#add').disabled }; };
    window.centre = (id, sel) => { const b = $$(id).querySelector(sel).getBoundingClientRect(); return { x: b.x + b.width / 2, y: b.y + b.height / 2 }; };
  ` });

  const click = async (id, sel) => {
    const { x, y } = await evaluate(`centre(${JSON.stringify(id)}, ${JSON.stringify(sel)})`);
    await cdp('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
    await cdp('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await cdp('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  };
  const type = async (text) => { for (const ch of text) { await cdp('Input.dispatchKeyEvent', { type: 'keyDown', key: ch, text: ch }); await cdp('Input.dispatchKeyEvent', { type: 'keyUp', key: ch }); } };
  const enter = async () => {
    await cdp('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13, text: '\r' });
    await cdp('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 });
  };

  if (args.bench) {
    await cdp('Page.navigate', { url: base + '/bench.html' });
    await until('window.ready === true', 'bench page');
    const run = async (label, expr) => {
      await evaluate('window.commits.length = 0');
      const total = await evaluate(`(() => { const t = performance.now(); ${expr}; document.getElementById('a').getBoundingClientRect(); return performance.now() - t; })()`);
      const commits = await evaluate('window.commits.slice()');
      console.log(`${label}: total ${total.toFixed(1)} ms (set, build, encode, apply, forced style+layout); commits ${JSON.stringify(commits.map((c) => ({ ops: c.ops, bytes: c.bytes, domMs: +c.ms.toFixed(2) })))}`);
      return { total, commits };
    };
    await run('warm-up (50 rows)', "document.getElementById('a').seed = 50");
    const append = await run('append 1000 rows in one commit', "document.getElementById('a').seed = 1000");
    const rows = await evaluate("state('a').rows.length");
    check('1050 rows in the DOM', rows === 1050, rows);
    await run('single text change (heading)', "document.getElementById('a').heading = 'Renamed'");
    await run('single text change (heading), again', "document.getElementById('a').heading = 'Renamed again'");
    await writeFile(join(out, 'bench.json'), JSON.stringify(append, null, 1));
  } else {
    await cdp('Page.navigate', { url: base + '/index.html' });
    await until('window.ready === true', 'the page to boot');
    await shot('01-loaded.png');

    let a = await evaluate("state('a')"), b = await evaluate("state('b')");
    check('both elements render into a shadow root', a.heading === 'Todo' && b.heading === 'Groceries', { a, b });
    check('empty list shows the empty message and Add is disabled', a.empty === 'Nothing to do.' && a.addDisabled === true && a.rows.length === 0, a);
    check('shadow styles are adopted by the shadow root, not added to the page',
      await evaluate("[...document.querySelectorAll('style')].every((s) => s.closest('#light') || s.parentElement === document.head)") &&
      await evaluate("$$('a').adoptedStyleSheets.length >= 2 && $$('a').querySelectorAll('style').length === 0"));
    check('page CSS does not leak in: a page rule on h1 does not reach the shadow heading',
      await evaluate("(() => { const s = document.createElement('style'); s.textContent = 'h1 { outline: 3px solid red }'; document.head.append(s); const ok = getComputedStyle($$('a').querySelector('h1')).outlineStyle === 'none'; s.remove(); return ok; })()"));
    check('the element is display:block through :host', await evaluate("getComputedStyle(document.getElementById('a')).display") === 'block');

    await evaluate("window.added = []; document.addEventListener('added', (e) => window.added.push([e.target.id, e.detail]))");
    await click('a', '#new-title');
    check('the input has focus after a click', await evaluate("$$('a').activeElement?.id") === 'new-title');
    await type('Write the docs');
    a = await evaluate("state('a')");
    check('typing updates the draft and enables Add; focus stays in the input', a.draft === 'Write the docs' && a.addDisabled === false && await evaluate("$$('a').activeElement?.id") === 'new-title', a);
    await shot('02-typed.png');
    await enter();
    await until("state('a').rows.length === 1", 'the row');
    a = await evaluate("state('a')");
    check('Enter adds the row, clears the input, updates the summary', same(a.rows, [{ title: 'Write the docs', done: false, checked: false }]) && a.draft === '' && a.summary === '1 of 1 left' && a.empty === null, a);
    check('the add event reached the page with the title, from element a', same(await evaluate('window.added'), [['a', 'Write the docs']]));
    await type('Ship it');
    await click('a', '#add');
    await until("state('a').rows.length === 2", 'the second row');
    a = await evaluate("state('a')");
    check('clicking Add adds a second row', same(a.rows.map((r) => r.title), ['Write the docs', 'Ship it']) && a.summary === '2 of 2 left', a);

    await click('a', 'li:nth-child(1) input');
    await until("state('a').rows[0].checked", 'the tick');
    a = await evaluate("state('a')");
    check('ticking the first row marks it done', a.rows[0].done && a.rows[0].checked && !a.rows[1].done && a.summary === '1 of 2 left', a);
    check('done rows are struck through (scoped CSS applies)', await evaluate("getComputedStyle($$('a').querySelector('li.done .title')).textDecorationLine") === 'line-through');
    await shot('03-ticked.png');

    // The second instance is independent of the first.
    b = await evaluate("state('b')");
    check('instance b is untouched by everything done in a', b.rows.length === 0 && b.heading === 'Groceries' && b.draft === '', b);
    await click('b', '#new-title');
    await type('Milk');
    await enter();
    await until("state('b').rows.length === 1", 'b row');
    await click('b', '#new-title');
    await type('Eggs');
    await enter();
    await until("state('b').rows.length === 2", 'b row 2');
    a = await evaluate("state('a')"); b = await evaluate("state('b')");
    check('instance b has its own rows, a keeps its own', same(b.rows.map((r) => r.title), ['Milk', 'Eggs']) && same(a.rows.map((r) => r.title), ['Write the docs', 'Ship it']), { a, b });
    check('events from b name b', same(await evaluate('window.added'), [['a', 'Write the docs'], ['a', 'Ship it'], ['b', 'Milk'], ['b', 'Eggs']]));
    await shot('04-two-instances.png');

    await click('a', 'li:nth-child(2) .remove');
    await until("state('a').rows.length === 1", 'removal');
    a = await evaluate("state('a')");
    b = await evaluate("state('b')");
    check('Remove deletes only that row of a', same(a.rows, [{ title: 'Write the docs', done: true, checked: true }]) && a.summary === '0 of 1 left' && b.rows.length === 2, { a, b });
    await click('b', 'li:nth-child(1) input');
    await until("state('b').rows[0].checked", 'b tick');
    check('ticking in b leaves a unchanged', (await evaluate("state('a')")).rows[0].done && !(await evaluate("state('b')")).rows[1].done);

    // Attributes and properties map to parameters; a removed attribute resets it.
    await evaluate("document.getElementById('b').setAttribute('heading', 'Errands')");
    check('an attribute change reaches the component', (await evaluate("state('b')")).heading === 'Errands');
    await evaluate("document.getElementById('b').heading = 'Via property'");
    check('a property set reaches the component and reads back', (await evaluate("state('b')")).heading === 'Via property' && await evaluate("document.getElementById('b').heading") === 'Via property');

    // Elements created later, moved, and removed.
    await evaluate("(() => { const e = document.createElement('oneui-todo'); e.id = 'c'; e.heading = 'Late'; document.body.append(e); })()");
    await until("document.getElementById('c')?.shadowRoot?.querySelector('h1')", 'a created element to mount');
    check('an element created from script mounts with its property', (await evaluate("state('c')")).heading === 'Late');
    await evaluate("document.querySelector('.row').append(document.getElementById('a'))");
    await new Promise((r) => setTimeout(r, 200));
    a = await evaluate("state('a')");
    check('moving an element in the DOM keeps its state', same(a.rows.map((r) => r.title), ['Write the docs']) && a.heading === 'Todo', a);
    await evaluate("window.late = document.getElementById('c'); window.late.remove()");
    await new Promise((r) => setTimeout(r, 100));
    check('a removed element unmounts: its shadow root is empty', await evaluate("window.late.shadowRoot.childNodes.length") === 0);
    await evaluate("document.body.append(window.late)");
    await until("window.late.shadowRoot.querySelector('h1')", 'the re-attached element to mount again');
    check('a re-attached element mounts a fresh component with its property', (await evaluate("state('c')")).heading === 'Late' && await evaluate("document.querySelectorAll('oneui-todo').length") === 3);
    // Light DOM: no shadow root, nodes are children of the element, styles are <style> elements inside it.
    const light = await evaluate("(() => { const e = document.getElementById('light'); return { shadow: e.shadowRoot, h1: e.querySelector('h1')?.textContent, styles: e.querySelectorAll('style').length, rows: e.querySelectorAll('li').length }; })()");
    check('the light-DOM element renders into itself with its own <style>', light.shadow === null && light.h1 === 'Light' && light.styles >= 1, light);
    await evaluate("(() => { const e = document.getElementById('light'); const i = e.querySelector('#new-title'); i.value = 'Plain'; i.dispatchEvent(new Event('input', { bubbles: true })); i.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); })()");
    await until("document.getElementById('light').querySelectorAll('li').length === 1", 'a light-DOM row');
    check('events work in light DOM', await evaluate("document.getElementById('light').querySelector('.summary').textContent") === '1 of 1 left');

    // Protocol 2: inline SVG (CreateElementNS) and focus from code (Focus), inside a shadow root.
    const rv = (js) => evaluate(`(() => { const r = $$('roving'); return ${js}; })()`);
    const press = async (key) => {
      await cdp('Input.dispatchKeyEvent', { type: 'rawKeyDown', key, code: key, windowsVirtualKeyCode: key === 'ArrowRight' ? 39 : 37 });
      await cdp('Input.dispatchKeyEvent', { type: 'keyUp', key, code: key, windowsVirtualKeyCode: key === 'ArrowRight' ? 39 : 37 });
    };
    const svg = await rv(`{ ns: r.querySelector('#icon').namespaceURI, tag: r.querySelector('#icon').tagName, grad: r.querySelector('linearGradient')?.namespaceURI,
      gradName: r.querySelector('linearGradient')?.localName, circle: r.querySelector('circle').namespaceURI, viewBox: r.querySelector('#icon').getAttribute('viewBox'),
      w: r.querySelector('#icon').getBoundingClientRect().width, cw: r.querySelector('circle').getBoundingClientRect().width,
      stroke: r.querySelector('#icon').getAttribute('stroke-width'), cls: typeof r.querySelector('circle').className }`);
    check('the icon is in the SVG namespace, keeps its names\' case and renders',
      svg.ns === 'http://www.w3.org/2000/svg' && svg.tag === 'svg' && svg.grad === svg.ns && svg.gradName === 'linearGradient' && svg.circle === svg.ns &&
      svg.viewBox === '0 0 24 24' && svg.w === 24 && svg.cw > 10, svg);
    check('a bound SVG attribute starts at 1', svg.stroke === '1', svg);
    await click('roving', '#t0');
    await until("$$('roving').activeElement?.id === 't0'", 'the first tab to take focus');
    check('clicking a tab focuses it inside the shadow root', await evaluate("document.activeElement.id === 'roving' && $$('roving').activeElement.id") === 't0');
    const log = () => rv("r.querySelector('.log').textContent.trim()");
    const before = await log();
    await press('ArrowRight');
    await until("$$('roving').activeElement?.id === 't1'", 'focus to move to the second tab');
    await until("$$('roving').querySelector('.selected-text').textContent === '1'", 'the selection to render');
    const after = await log();
    check('ArrowRight moves roving focus with Focus(): the second tab is active', await rv("r.activeElement.id") === 't1');
    check('the roving tabindex follows the selection', same(await rv("[...r.querySelectorAll('button')].map((b) => b.tabIndex)"), [-1, 0, -1]));
    check('the bound SVG attribute updated in the same commit', await rv("r.querySelector('#icon').getAttribute('stroke-width')") === '2');
    check('the class toggled on an SVG element works (classList)', await rv("r.querySelector('circle').classList.contains('selected')") === true);
    await press('ArrowRight');
    await until("$$('roving').activeElement?.id === 't2'", 'focus to reach the third tab');
    await press('ArrowRight');
    await until("$$('roving').activeElement?.id === 't0'", 'focus to wrap to the first tab');
    const events = (await log()).split(/\s+/);
    const tail = events.slice(events.length - 12);
    // Each move: the old tab blurs, the strip sees focusout, the new tab gets focus, the strip sees focusin. focus and blur reach only their own tab.
    check('focus events arrive in order: blur, focusout, focus, focusin (focus and blur reach only the target)',
      same(tail, ['blur0', 'focusout', 'focus1', 'focusin', 'blur1', 'focusout', 'focus2', 'focusin', 'blur2', 'focusout', 'focus0', 'focusin']), { before, after, events });
    await shot('05-roving.png');
    await shot('05-final.png');

  }

  await new Promise((r) => setTimeout(r, 300));
  check('no console errors, exceptions or failed requests', problems.length === 0, problems);
  sock.close();
} catch (e) {
  console.log('FAIL ' + (e.stack ?? e));
  for (const p of problems) console.log('  page: ' + p);
  failures++;
} finally {
  await cleanup();
}
console.log(failures === 0 ? 'ALL PASSED' : `${failures} FAILED`);
process.exit(failures === 0 ? 0 : 1);

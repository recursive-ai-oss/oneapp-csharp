// Drives the published Todo.Browser sample's hostprobe page in headless Chrome: ElementHost.Element is the custom element and
// ElementHost.RenderRoot its shadow root (or the element without one), both readable inside ElementProxies and create, the component's
// first node is a child of RenderRoot, and after a disconnect that lasts, a reconnect mounts with a new host while the old one is invalid.
//
//   node tools/web/run-hostprobe.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-hostprobe.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 520, height: 200 });
const state = () => b.evaluate(`(() => {
  const out = {};
  for (const [id, shadow] of [['shadow', true], ['light', false]]) {
    const el = document.getElementById(id), root = shadow ? el.shadowRoot : el;
    const first = root.querySelector('#probe-first');
    out[id] = { report: first?.textContent, firstIsChildOfRoot: first?.parentNode === root, rootIsShadowRoot: root instanceof ShadowRoot, tag: el.localName };
  }
  return out;
})()`);
try {
  await b.cdp('Page.navigate', { url: b.base + '/hostprobe.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.getElementById('light').querySelector('#probe-first')`, 'the probes to render');
  let s = await state();
  console.log(JSON.stringify(s));
  check('shadow: proxies and create saw the element and its shadow root',
    s.shadow.report === 'proxies[oneui-probe/#document-fragment/connected] create[oneui-probe/#document-fragment/connected]', s.shadow);
  check('shadow: the first node is a child of the shadow root', s.shadow.firstIsChildOfRoot && s.shadow.rootIsShadowRoot, s.shadow);
  check('light: proxies and create saw the element as its own render root',
    s.light.report === 'proxies[oneui-probe-light/ONEUI-PROBE-LIGHT/connected] create[oneui-probe-light/ONEUI-PROBE-LIGHT/connected]', s.light);
  check('light: the first node is a child of the element', s.light.firstIsChildOfRoot && !s.light.rootIsShadowRoot, s.light);
  await b.shot('hostprobe-1.png');

  // Fullscreen goes through the Fullscreen API, which needs a real click: enter from the button, leave from the same button.
  const click = async (sel) => {
    const r = await b.evaluate(`(() => { const r = document.getElementById('shadow').shadowRoot.querySelector('${sel}').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
    for (const type of ['mousePressed', 'mouseReleased']) await b.cdp('Input.dispatchMouseEvent', { type, x: r[0], y: r[1], button: 'left', clickCount: 1 });
  };
  const fs = () => b.evaluate(`({ api: document.fullscreenElement?.id ?? null, text: document.getElementById('shadow').shadowRoot.querySelector('#fs-state').textContent })`);
  check('fullscreen: off to begin with', (await fs()).api === null, await fs());
  await click('#fs');
  await b.until(`document.fullscreenElement !== null`, 'the element to go fullscreen');
  await b.until(`document.getElementById('shadow').shadowRoot.querySelector('#fs-state').textContent === 'fullscreen:on'`, 'the component to see fullscreen');
  check('fullscreen: the element is the fullscreen element', (await fs()).api === 'shadow', await fs());
  await b.shot('hostprobe-fullscreen.png');
  await click('#fs');
  await b.until(`document.fullscreenElement === null`, 'fullscreen to end');
  await b.until(`document.getElementById('shadow').shadowRoot.querySelector('#fs-state').textContent === 'fullscreen:off'`, 'the component to see fullscreen end');
  check('fullscreen: left again', (await fs()).api === null, await fs());

  // The browser owns print and zoom: BrowserHost.Print() is window.print(), whose beforeprint and afterprint reach the page, and DevicePixelRatio is the browser's own
  // (here the emulated display scale times the zoom).
  await b.evaluate(`window.__print = []; addEventListener('beforeprint', () => __print.push('before')); addEventListener('afterprint', () => __print.push('after')); window.print = ((p) => () => { dispatchEvent(new Event('beforeprint')); dispatchEvent(new Event('afterprint')); })(window.print)`);
  await click('#print');
  await b.until(`document.getElementById('shadow').shadowRoot.querySelector('#ratio').textContent === 'ratio:1'`, 'the ratio at scale 1');
  check('print: window.print ran and the page heard before and after', JSON.stringify(await b.evaluate('window.__print')) === '["before","after"]', await b.evaluate('window.__print'));
  await b.cdp('Emulation.setDeviceMetricsOverride', { width: 520, height: 200, deviceScaleFactor: 2, mobile: false });
  await click('#print');
  await b.until(`document.getElementById('shadow').shadowRoot.querySelector('#ratio').textContent === 'ratio:2'`, 'the ratio at scale 2');
  check('zoom: the ratio is the browser\'s own', true);
  await b.cdp('Emulation.setDeviceMetricsOverride', { width: 520, height: 200, deviceScaleFactor: 1, mobile: false });

  // A move disconnects and reconnects in one task: same host. A lasting disconnect unmounts; reconnecting mounts anew.
  await b.evaluate(`(() => { const e = document.getElementById('shadow'); window.__e = e; e.remove(); })()`);
  await b.sleep(100);
  await b.evaluate(`document.body.appendChild(window.__e)`);
  await b.until(`!!document.getElementById('shadow').shadowRoot.querySelector('#probe-first')`, 'the element to mount again');
  s = await state();
  check('reconnect: a fresh mount whose earlier host is invalid', s.shadow.report.endsWith('stale:throws'), s.shadow);
  check('reconnect: the new host sees the element and its root', s.shadow.firstIsChildOfRoot && s.shadow.report.includes('create[oneui-probe/#document-fragment/connected]'), s.shadow);
  await b.shot('hostprobe-2.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

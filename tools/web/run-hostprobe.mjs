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

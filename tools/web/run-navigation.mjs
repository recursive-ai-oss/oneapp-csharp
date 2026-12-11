// Drives the published Relay.Browser sample's addressable page (app.html) in headless Chrome: screens have their own addresses, the browser's back and
// forward buttons and the app's own back button move between them, a page opened on a deep link starts on that screen, what the person typed on a screen
// survives going back and forward, and the chosen language is kept (and flips the layout) after a reload. Fails on any console error.
//
//   node tools/web/run-navigation.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-navigation.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 1280, height: 800, spa: 'app.html' });

const q = (sel) => `(function find(sel, root) { const hit = root.querySelector(sel); if (hit) return hit; for (const e of root.querySelectorAll('*')) { if (e.shadowRoot) { const r = find(sel, e.shadowRoot); if (r) return r; } } return null; })(${JSON.stringify(sel)}, document)`;
const rect = (sel) => b.evaluate(`(() => { const e = ${q(sel)}; if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; })()`);
const text = (sel) => b.evaluate(`${q(sel)}?.textContent?.replace(/\\s+/g, ' ').trim() ?? null`);
const exists = (sel) => b.evaluate(`!!${q(sel)}`);
const tapSel = async (sel) => { const r = await rect(sel); if (!r) throw new Error('no element ' + sel); await b.click(r.x + r.w / 2, r.y + r.h / 2); await b.sleep(150); };
const path = () => b.evaluate('location.pathname + location.search');
const open = async (url) => { await b.cdp('Page.navigate', { url: b.base + url }); await b.until('window.ready === true', 'the page to boot'); await b.until(`!!${q('#page-title')}`, 'the app to render'); await b.sleep(150); };

try {
  await open('/');
  check('starts on the overview at /', (await text('#page-title')) === 'Overview' && (await path()) === '/', await path());

  await tapSel('#nav-deployments');
  check('a tab has its own address', (await path()) === '/deployments' && (await text('#page-title')) === 'Deployments', await path());
  const rows = await b.evaluate(`[...${q('#deployments-table')}.querySelectorAll('.row-link')].map(e => e.textContent)`);
  const id = rows[0];
  await tapSel('#open-' + id);
  check('opening a row pushes its page', (await path()) === '/deployments/' + id && (await text('#page-title')) === 'Deployment ' + id, await path());
  check('the tab title follows the page', (await b.evaluate('document.title')) === 'Deployment ' + id, await b.evaluate('document.title'));
  check('focus moved to the new page heading', await b.evaluate(`(() => { const a = document.activeElement?.shadowRoot?.activeElement ?? document.activeElement; return a?.id === 'page-title'; })()`));
  await tapSel('#detail-notes');
  await b.cdp('Input.insertText', { text: 'canary first' });
  await b.sleep(150);
  await b.shot('detail.png');

  await b.evaluate('history.back()'); await b.sleep(300);
  check("the browser's back returns to the list", (await path()) === '/deployments' && (await text('#page-title')) === 'Deployments', await path());
  check('the back button is gone at the top of the stack', !(await exists('#back')) || !((await rect('#back'))?.w > 0));
  await b.evaluate('history.forward()'); await b.sleep(300);
  check("the browser's forward returns to the page with its notes", (await path()) === '/deployments/' + id && (await b.evaluate(`${q('#detail-notes')}.value`)) === 'canary first', await path());

  await tapSel('#back');
  check("the app's own back button goes back in the browser's history too", (await path()) === '/deployments', await path());
  await b.evaluate('history.forward()'); await b.sleep(300);
  check('and forward still works after it', (await path()) === '/deployments/' + id, await path());

  // A page opened on a deep link starts on that screen; an unknown address shows the not-found page.
  await open('/deployments/d-4815');
  check('a deep link opens its page', (await text('#page-title')) === 'Deployment d-4815' && (await path()) === '/deployments/d-4815', await path());
  await open('/nothing/here');
  check('an unknown address shows not found', (await text('#page-title')) === 'Page not found', await text('#page-title'));
  await open('/settings');
  check('the settings address opens settings', (await text('#page-title')) === 'Settings');

  // The language is kept and the layout flips.
  await tapSel('#language');
  await tapSel('[data-value="ar"]');
  await b.sleep(300);
  check('the language switch translates the title', (await text('#page-title')) === 'الإعدادات', await text('#page-title'));
  check('and the layout is right to left', (await b.evaluate(`${q('.shell')}.getAttribute('dir')`)) === 'rtl');
  const sidebar = await rect('#sidebar');
  check('the sidebar moved to the right edge', sidebar && sidebar.x > 640, sidebar);
  await b.shot('settings-ar.png');
  await open('/settings');
  check('the language survives a reload', (await text('#page-title')) === 'الإعدادات' && (await b.evaluate(`${q('.shell')}.getAttribute('dir')`)) === 'rtl', await text('#page-title'));
  await b.evaluate('localStorage.clear()');

  check('no console errors or exceptions', b.problems.length === 0, b.problems);
} catch (e) {
  check('script ran to the end', false, String(e?.stack ?? e));
  await b.shot('failure.png').catch(() => {});
} finally {
  await b.close();
}
process.exit(failed() ? 1 : 0);

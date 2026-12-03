// Drives the published Relay.Browser sample in headless Chrome the way a person would: every screen in both themes, the new-deployment form (with
// its errors, then a valid submission), the command palette, search and sort in the table. Fails on any console error or unhandled exception and
// saves a screenshot after each step.
//
//   node tools/web/run-relay.mjs --site <published wwwroot> --out <dir> [--width 1280 --height 800]

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-relay.mjs --site <dir> --out <dir> [--width N --height N]');
const width = +(args.width ?? 1280), height = +(args.height ?? 800);
const tag = width < 761 ? 'phone' : 'desktop';
const b = await launch({ site: args.site, out: args.out, width, height });

// Finds an element by selector in the page or in any open shadow root below it.
const q = (sel) => `(function find(sel, root) { const hit = root.querySelector(sel); if (hit) return hit; for (const e of root.querySelectorAll('*')) { if (e.shadowRoot) { const r = find(sel, e.shadowRoot); if (r) return r; } } return null; })(${JSON.stringify(sel)}, document)`;
const rect = (sel) => b.evaluate(`(() => { const e = ${q(sel)}; if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; })()`);
const exists = (sel) => b.evaluate(`!!${q(sel)}`);
const text = (sel) => b.evaluate(`${q(sel)}?.textContent?.replace(/\\s+/g, ' ').trim() ?? null`);
const tapSel = async (sel) => { const r = await rect(sel); if (!r) throw new Error('no element ' + sel); await b.click(r.x + r.w / 2, r.y + r.h / 2); };
const typeText = async (s) => b.cdp('Input.insertText', { text: s });
const nav = (screen) => (tag === 'phone' ? '#tab-' : '#nav-') + screen;
const shot = (name) => b.shot(`${tag}-${name}.png`);

try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!${q('#page-title')}`, 'the app to render');
  const t0 = await b.evaluate('performance.now()');
  check('title shows the first screen', (await text('#page-title')) === 'Overview', await text('#page-title'));
  check('desktop shows the sidebar, phone the tab bar', tag === 'phone' ? (await rect('#tabbar'))?.h > 0 && !((await rect('#sidebar'))?.w > 0) : (await rect('#sidebar'))?.w > 0 && !((await rect('#tabbar'))?.h > 0));

  for (const dark of [false, true]) {
    if (dark) { await tapSel('#toggle-theme'); await b.sleep(200); }
    const theme = dark ? 'dark' : 'light';
    for (const s of ['overview', 'deployments', 'services', 'settings']) {
      await tapSel(nav(s));
      await b.until(`${q('#screen-' + s)} !== null`, s + ' screen');
      check(`${s} screen shown (${theme})`, (await text('#page-title')).toLowerCase() === s);
      await b.sleep(150);
      await shot(`${s}-${theme}`);
    }
  }
  await tapSel('#toggle-theme'); await b.sleep(200); // back to light

  // Table: search narrows, a sort button reorders, filters can be cleared.
  await tapSel(nav('deployments'));
  await b.until(`${q('#search')} !== null`, 'search box');
  const count0 = await text('#count');
  await tapSel('#search'); await typeText('billing'); await b.sleep(200);
  const count1 = await text('#count');
  check('search narrows the list', count0 !== count1 && /of \d+/.test(count1), { count0, count1 });
  await shot('deployments-search');
  await b.evaluate(`(() => { const i = ${q('#search')}; i.value = ''; i.dispatchEvent(new Event('input', { bubbles: true })); })()`);
  await b.sleep(150);
  check('clearing the search restores the list', (await text('#count')) === count0, await text('#count'));
  if (tag === 'desktop') { // phones show cards instead of the table
    const firstBefore = await text('tbody tr:first-child td:first-child');
    await tapSel('#sort-duration'); await b.sleep(150);
    const firstAfter = await text('tbody tr:first-child td:first-child');
    check('sorting by duration reorders the rows', firstBefore !== firstAfter, { firstBefore, firstAfter });
  }

  // New deployment: errors first, then a valid one.
  await tapSel(tag === 'phone' ? '#new-deployment-compact' : '#new-deployment');
  await b.until(`${q('#deploy-form')} !== null`, 'the form');
  await tapSel('#deploy-submit'); await b.sleep(150);
  check('empty form shows the service and branch errors', (await exists('#service-error')) && (await exists('#branch-error')));
  await shot('dialog-errors');
  await tapSel('#deploy-service'); await b.sleep(100);
  await tapSel('#deploy-service-list [data-value="checkout"]'); await b.sleep(100);
  await tapSel('#deploy-branch'); await typeText('release/3.0'); await b.sleep(100);
  await shot('dialog-filled');
  await tapSel('#deploy-submit'); await b.sleep(300);
  check('the dialog closes on a valid submit', !(await exists('#deploy-form')));
  check('a toast announces the queued deployment', /queued/i.test((await text('[data-slot=toast-viewport]')) ?? ''), await text('[data-slot=toast-viewport]'));
  check('the new row is first and queued', /d-4822/.test(await text('tbody tr:first-child, .row-card') ?? ''), await text('tbody tr:first-child, .row-card'));
  await shot('deployed');

  // Command palette from the keyboard (desktop) or the search button.
  if (tag === 'desktop') {
    await tapSel('#app'); await b.press('k', 2);
  } else {
    await tapSel('#open-palette');
  }
  await b.until(`${q('#palette-input')} !== null`, 'the palette');
  await typeText('set'); await b.sleep(150);
  await shot('palette');
  await b.press('Enter'); await b.sleep(200);
  check('the palette ran Go to Settings', (await text('#page-title')) === 'Settings', await text('#page-title'));

  // Settings: invalid email shows its error.
  await tapSel('#profile-email');
  await b.evaluate(`(() => { const i = ${q('#profile-email')}; i.value = 'not-an-address'; i.dispatchEvent(new Event('input', { bubbles: true })); })()`);
  await tapSel('#save-profile'); await b.sleep(150);
  check('an invalid email is refused with a message', await exists('#email-error'));
  await shot('settings-error');

  // The same components as separate custom elements.
  if (tag === 'desktop') {
    await b.cdp('Page.navigate', { url: b.base + '/elements.html' });
    await b.until('window.ready === true', 'elements page');
    await b.sleep(500);
    check('four screen elements rendered', await b.evaluate(`['el-overview','el-deployments','el-services','el-settings'].every(id => document.getElementById(id).shadowRoot && document.getElementById(id).shadowRoot.querySelector('.panel'))`));
    await shot('elements');
  }
  console.log('boot to first render took', Math.round(t0), 'ms (page clock)');
} catch (e) {
  console.error(String(e.stack ?? e));
  await shot('failure').catch(() => {});
  check('script ran to the end', false, String(e.message));
}
check('no console errors or exceptions', b.problems.length === 0, b.problems);
await b.close();
process.exit(failed() ? 1 : 0);

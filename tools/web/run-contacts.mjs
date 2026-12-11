// Drives the published Contacts.Browser sample in headless Chrome the way a person would: wheel and scroll to the middle and the end of a hundred thousand
// rows, arrow keys across the edge of the built rows, a selection that survives scrolling, rows inserted above the view, the data table's sort, and rows of
// different heights. Counts the row elements the page holds at each step, fails on any console error or unhandled exception, and saves screenshots.
//
//   node tools/web/run-contacts.mjs --site <published wwwroot> --out <dir> [--width 900 --height 640]

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-contacts.mjs --site <dir> --out <dir> [--width N --height N]');
const width = +(args.width ?? 900), height = +(args.height ?? 640);
const b = await launch({ site: args.site, out: args.out, width, height });
const measured = {};

// Finds an element by selector in the page or in any open shadow root below it.
const q = (sel) => `(function find(sel, root) { const hit = root.querySelector(sel); if (hit) return hit; for (const e of root.querySelectorAll('*')) { if (e.shadowRoot) { const r = find(sel, e.shadowRoot); if (r) return r; } } return null; })(${JSON.stringify(sel)}, document)`;
const qa = (sel) => `(function all(sel, root, out) { out.push(...root.querySelectorAll(sel)); for (const e of root.querySelectorAll('*')) { if (e.shadowRoot) all(sel, e.shadowRoot, out); } return out; })(${JSON.stringify(sel)}, document, [])`;
const rect = (sel) => b.evaluate(`(() => { const e = ${q(sel)}; if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; })()`);
const count = (sel) => b.evaluate(`${qa(sel)}.length`);
const text = (sel) => b.evaluate(`${q(sel)}?.textContent?.replace(/\\s+/g, ' ').trim() ?? null`);
const attr = (sel, name) => b.evaluate(`${q(sel)}?.getAttribute(${JSON.stringify(name)}) ?? null`);
const tap = async (sel) => { const r = await rect(sel); if (!r) throw new Error('no element ' + sel); await b.click(r.x + r.w / 2, r.y + r.h / 2); };
const indexes = () => b.evaluate(`${qa('[data-slot=virtual-list-row]')}.map(e => +e.dataset.index)`);
const scrollTop = () => b.evaluate(`${q('[data-slot=virtual-list-viewport]')}.scrollTop`);
const wheel = (dy) => b.cdp('Input.dispatchMouseEvent', { type: 'mouseWheel', x: 400, y: 300, deltaX: 0, deltaY: dy });
const settle = () => b.sleep(250);
const rowsNow = async (label) => { const n = await count('[data-slot=virtual-list-row]'); measured[label] = n; return n; };

try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  const t0 = Date.now();
  await b.until(`!!${q('[data-slot=virtual-list-row]')}`, 'the list to render');
  measured.firstRowsMs = Date.now() - t0;
  await b.shot('01-top.png');

  const n0 = await rowsNow('rowsAtTop');
  check('only the rows in view are built', n0 > 0 && n0 < 40, n0);
  check('the list says its true size', (await attr('[data-slot=virtual-list-row]', 'aria-setsize')) === '100000', await attr('[data-slot=virtual-list-row]', 'aria-setsize'));
  check('the list is a listbox', (await attr('[data-slot=virtual-list]', 'role')) === 'listbox');
  const total = await b.evaluate(`${q('[data-slot=virtual-list-viewport]')}.scrollHeight`);
  check('the scroll height is all the rows', total === 100000 * 52, total);

  // The wheel.
  for (let i = 0; i < 10; i++) await wheel(500);
  await settle();
  const top1 = await scrollTop();
  const idx1 = await indexes();
  check('the wheel scrolled and the rows follow', top1 > 4000 && idx1[0] <= Math.floor(top1 / 52) && idx1.at(-1) >= Math.floor(top1 / 52), { top1, first: idx1[0], last: idx1.at(-1) });
  await b.shot('02-wheel.png');

  // To the middle and the end.
  await tap('#go-middle'); await settle();
  const mid = await indexes();
  check('the middle row is built', mid.includes(50000), mid.slice(0, 3));
  measured.rowsAtMiddle = await rowsNow('rowsAtMiddle');
  await b.shot('03-middle.png');
  await tap('#go-end'); await settle();
  const end = await indexes();
  check('the last row is built and in view', end.includes(99999), end.slice(-3));
  const endTop = await scrollTop();
  const maxTop = await b.evaluate(`(() => { const v = ${q('[data-slot=virtual-list-viewport]')}; return v.scrollHeight - v.clientHeight; })()`);
  check('the end is the end of the scroll range', Math.abs(endTop - maxTop) < 1, { endTop, maxTop });
  await rowsNow('rowsAtEnd');
  await b.shot('04-end.png');

  // Keyboard across the edge of the built rows, from the first row.
  await b.evaluate(`${q('[data-slot=virtual-list-viewport]')}.scrollTop = 0`); await settle();
  await tap('[data-index="1"]');
  check('a click selects a row', (await attr('[data-index="1"]', 'aria-selected')) === 'true');
  for (let i = 0; i < 40; i++) await b.press('ArrowDown');
  await settle();
  const idsAfterKeys = await indexes();
  const activeId = await b.evaluate(`${q('[data-slot=virtual-list]')}.getAttribute('aria-activedescendant')`);
  const activeIdx = await b.evaluate(`${q('[data-slot=virtual-list-row].active')}?.dataset.index ?? null`);
  check('forty arrow keys crossed the edge of the built rows', idsAfterKeys[0] > 0 && activeIdx === '41', { activeIdx, first: idsAfterKeys[0] });
  check('aria-activedescendant names the active row', activeId && (await b.evaluate(`${q('#' + activeId)}?.dataset.index`)) === '41', activeId);
  check('focus stayed on the list', (await b.evaluate(`!!${q('[data-slot=virtual-list]')} && document.activeElement?.shadowRoot?.activeElement?.dataset.slot === 'virtual-list' || document.activeElement?.dataset?.slot === 'virtual-list'`)));
  await b.shot('05-keys.png');
  await b.press('End'); await settle();
  check('End goes to the last row', (await indexes()).includes(99999) && (await b.evaluate(`${q('[data-slot=virtual-list-row].active')}?.dataset.index`)) === '99999');
  await b.press('Home'); await settle();
  check('Home goes to the first row', (await scrollTop()) === 0 && (await b.evaluate(`${q('[data-slot=virtual-list-row].active')}?.dataset.index`)) === '0');
  check('the selected row survived being recycled', (await attr('[data-index="1"]', 'aria-selected')) === 'true' && (await b.evaluate(`${q('[data-index="1"]')}.dataset.state`)) === 'selected');

  // Rows inserted above the view do not move what is on screen.
  await tap('#go-middle'); await settle();
  const before = await b.evaluate(`(() => { const r = ${qa('[data-slot=virtual-list-row]')}.find(e => { const y = e.getBoundingClientRect().y; return y > 70 && y < 130; }); return r ? { id: r.querySelector('.name').textContent, y: Math.round(r.getBoundingClientRect().y), index: +r.dataset.index } : null; })()`);
  await tap('#insert-above'); await settle();
  const after = await b.evaluate(`(() => { const r = ${qa('[data-slot=virtual-list-row]')}.find(e => e.querySelector('.name').textContent === ${JSON.stringify(before.id)}); return r ? { y: Math.round(r.getBoundingClientRect().y), index: +r.dataset.index } : null; })()`);
  check('inserting rows above the view keeps the row where it was', after && Math.abs(after.y - before.y) <= 1 && after.index === before.index + 5, { before, after });
  await b.shot('06-inserted.png');

  // The data table.
  await tap('#mode-table'); await b.until(`!!${q('[role=columnheader]')}`, 'the table'); await settle();
  check('the table is a grid with its true row count', (await attr('[data-slot=virtual-list]', 'role')) === 'grid' && (await attr('[data-slot=virtual-list]', 'aria-rowcount')) === '100001', await attr('[data-slot=virtual-list]', 'aria-rowcount'));
  await rowsNow('tableRows');
  await b.shot('07-table.png');
  await tap('[role=columnheader]:nth-child(4) button'); await settle();
  check('the heading shows its sort', (await attr('[role=columnheader]:nth-child(4)', 'aria-sort')) === 'ascending', await attr('[role=columnheader]:nth-child(4)', 'aria-sort'));
  const firstScore = await text('[data-index="0"] [role=gridcell]:nth-child(4)');
  check('the rows are sorted by the column', firstScore === '0', firstScore);
  await tap('#go-end'); await settle();
  check('the heading stays at the top at the end of the table', (await rect('[role=columnheader]')).y >= 50 && (await rect('[role=columnheader]')).y < 120, await rect('[role=columnheader]'));
  await b.shot('08-table-end.png');

  // Rows of different heights.
  await tap('#mode-variable'); await b.until(`!!${q('[data-slot=virtual-list-row]')}`, 'variable rows'); await b.sleep(500);
  const heights = await b.evaluate(`[...new Set(${qa('[data-slot=virtual-list-row]')}.map(e => Math.round(e.getBoundingClientRect().height)))]`);
  check('rows have their own heights', heights.length >= 2, heights);
  const gaps = await b.evaluate(`(() => { const rows = ${qa('[data-slot=virtual-list-row]')}.sort((a, c) => +a.dataset.index - +c.dataset.index); let worst = 0; for (let i = 1; i < rows.length; i++) { const a = rows[i - 1].getBoundingClientRect(), c = rows[i].getBoundingClientRect(); worst = Math.max(worst, Math.abs(c.top - a.bottom)); } return worst; })()`);
  check('measured rows touch with no gap or overlap', gaps < 1.5, gaps);
  await b.shot('09-variable.png');

  await writeFile(join(args.out, 'measured.json'), JSON.stringify(measured, null, 2));
  console.log(JSON.stringify(measured));
  check('no console errors or exceptions', b.problems.length === 0, b.problems);
} finally {
  await b.close();
}
process.exit(failed() ? 1 : 0);

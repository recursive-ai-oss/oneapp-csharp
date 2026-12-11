// Opens ui.shadcn.com's data table example in headless Chrome and records what the rendered table measures: the heading and row heights, the cell padding, fonts,
// colours, rules and the table's border, with a screenshot of the table. The same measurements are taken from OneApp's DataTable (the harness's computed_style and layout
// verbs) to compare. Only the rendered page is used; nothing from the site's source.
//
//   node tools/web/shadcn-data-table.mjs --out <dir> [--width 1100 --height 900] [--dark]

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1] ?? true]] : a), []));
if (!args.out) throw new Error('usage: shadcn-data-table.mjs --out <dir> [--width N --height N] [--dark]');
const width = +(args.width ?? 1100), height = +(args.height ?? 900);
const b = await launch({ out: args.out, width, height });
try {
  await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/data-table' });
  await b.sleep(6000);
  if (args.dark) { await b.evaluate("document.documentElement.classList.add('dark')"); await b.sleep(300); }
  const found = await b.evaluate(`(() => {
    const tables = [...document.querySelectorAll('[data-slot=table]')].filter((t) => t.getClientRects().length && t.querySelectorAll('tbody tr').length > 2);
    const t = tables[0];
    if (!t) return null;
    t.closest('[data-slot=table-container]').scrollIntoView({ block: 'center' });
    return true;
  })()`);
  if (!found) throw new Error('no data table on the page');
  await b.sleep(400);
  const m = await b.evaluate(`(() => {
    const tables = [...document.querySelectorAll('[data-slot=table]')].filter((t) => t.getClientRects().length && t.querySelectorAll('tbody tr').length > 2);
    const t = tables[0];
    const box = (e) => { const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; };
    const cs = (e, props) => { const c = getComputedStyle(e); return Object.fromEntries(props.map((p) => [p, c.getPropertyValue(p)])); };
    const th = t.querySelector('thead th');
    const tr = t.querySelector('tbody tr');
    const td = [...tr.children].find((c) => c.textContent.trim().length > 0 && !c.querySelector('button, [role=checkbox]')) ?? tr.children[1];
    const wrap = t.closest('[data-slot=table-container]');
    const outer = wrap.parentElement;
    return {
      theme: document.documentElement.className,
      outer: { box: box(outer), style: cs(outer, ['border-top-width', 'border-top-color', 'border-top-left-radius', 'background-color']) },
      table: { box: box(t), style: cs(t, ['font-size', 'line-height', 'font-family', 'color', 'border-collapse']) },
      headRow: { box: box(th.parentElement), style: cs(th.parentElement, ['border-bottom-width', 'border-bottom-color']) },
      th: { box: box(th), text: th.textContent.trim(), style: cs(th, ['height', 'padding-left', 'padding-right', 'font-weight', 'color', 'text-align', 'white-space']) },
      firstRow: { box: box(tr), style: cs(tr, ['border-bottom-width', 'border-bottom-color', 'background-color']) },
      td: { box: box(td), text: td.textContent.trim(), style: cs(td, ['padding-top', 'padding-left', 'font-weight', 'color', 'white-space']) },
      rows: [...t.querySelectorAll('tbody tr')].slice(0, 6).map((r) => Math.round(r.getBoundingClientRect().height * 100) / 100),
      headings: [...t.querySelectorAll('thead th')].map((h) => ({ text: h.textContent.trim(), button: !!h.querySelector('button'), w: Math.round(h.getBoundingClientRect().width) })),
    };
  })()`);
  await writeFile(join(args.out, 'shadcn-data-table.json'), JSON.stringify(m, null, 2));
  const o = m.outer.box;
  const { data } = await b.cdp('Page.captureScreenshot', { format: 'png', clip: { x: o.x, y: o.y, width: o.w, height: Math.min(o.h, 520), scale: 1 } });
  await writeFile(join(args.out, 'shadcn-data-table' + (args.dark ? '-dark' : '') + '.png'), Buffer.from(data, 'base64'));
  console.log(JSON.stringify(m));
} finally {
  await b.close();
}

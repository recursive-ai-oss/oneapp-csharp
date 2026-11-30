// Opens ui.shadcn.com's popover, dropdown menu, tooltip and dialog examples in headless Chrome, pins each trigger where run-kit.mjs measured the
// kit's trigger (so both start from the same geometry against the same window edges), opens it like a person, and records where the layer
// went, which side the rendered layer reports in its data-side attribute and what has focus, with a screenshot. Only the rendered page is used; nothing from the site's source.
//
//   node tools/web/shadcn-edges.mjs --measured <run-kit out>/measured.json --out <dir> [--width 520 --height 420]

import { readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.measured || !args.out) throw new Error('usage: shadcn-edges.mjs --measured <measured.json> --out <dir>');
const width = +(args.width ?? 520), height = +(args.height ?? 420);
const ours = JSON.parse(await readFile(args.measured, 'utf8'));
const b = await launch({ out: args.out, width, height });
const result = {};

// Pins the first matching trigger at a rectangle, hides the rest of the page and keeps overlays visible; returns its centre.
const pin = (match, at) => b.evaluate(`(() => {
  const t = [...document.querySelectorAll('button')].filter((x) => x.offsetParent).find((x) => ${match});
  if (!t) return null;
  const s = document.createElement('style');
  s.textContent = 'html, body { overflow: hidden !important; } body { visibility: hidden !important; background: #fff !important; } [data-slot$=-content], [data-slot$=-content] *, [data-slot=dialog-overlay] { visibility: visible !important; }';
  document.head.appendChild(s);
  Object.assign(t.style, { position: 'fixed', left: ${at.x} + 'px', top: ${at.y} + 'px', margin: '0', visibility: 'visible', zIndex: 1 });
  t.scrollIntoView = () => {};
  const r = t.getBoundingClientRect();
  return { x: r.x + r.width / 2, y: r.y + r.height / 2 };
})()`);
const rect = (sel) => b.evaluate(`(() => { const e = [...document.querySelectorAll(${JSON.stringify(sel)})].find((x) => x.getClientRects().length); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height, r: r.right, b: r.bottom, side: e.dataset.side ?? e.closest('[data-side]')?.dataset.side ?? null, align: e.dataset.align ?? null }; })()`);

async function scenario(name, page, match, at, contentSel, then) {
  await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/' + page });
  await b.sleep(5000);
  const c = await pin(match, at);
  if (!c) throw new Error('no trigger for ' + name);
  if (name === 'tooltip') { await b.mouse('mouseMoved', c.x - 4, c.y); await b.mouse('mouseMoved', c.x, c.y); await b.sleep(1200); if (!(await rect('[data-slot=tooltip-content]'))) { await b.press('Tab'); await b.evaluate("[...document.querySelectorAll('button')].find((x) => (x.textContent||'').trim() === 'Hover').focus()"); await b.sleep(1200); } } else { await b.click(c.x, c.y); await b.sleep(900); }
  result[name] = { panel: await rect(contentSel), active: await b.evaluate("document.activeElement?.id || document.activeElement?.getAttribute('name') || document.activeElement?.tagName"), trigger: at };
  if (then) result[name].extra = await then();
  await b.shot(`shadcn-${name}.png`);
  console.log(name, JSON.stringify(result[name]));
}

try {
  await scenario('popover', 'popover', "(x.textContent||'').trim() === 'Open popover'", ours.popover.trigger, '[data-slot=popover-content]');
  await scenario('dropdown', 'dropdown-menu', "x.dataset.slot === 'dropdown-menu-trigger' && (x.textContent||'').trim() === 'Open'", ours.dropdown.trigger, '[data-slot=dropdown-menu-content]');
  await scenario('tooltip', 'tooltip', "(x.textContent||'').trim() === 'Hover'", ours.tooltip.trigger, '[data-slot=tooltip-content]');
  await scenario('dialog', 'dialog', "(x.textContent||'').trim() === 'Open Dialog'", { x: 160, y: 100 }, '[data-slot=dialog-content]');
  await writeFile(join(args.out, 'shadcn.json'), JSON.stringify(result, null, 1));
} finally {
  await b.close();
}

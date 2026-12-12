// Opens ui.shadcn.com's sheet, drawer, hover card, context menu, menubar, navigation menu, command and combobox examples in headless Chrome the way a
// person would (click, hover, right-click), and records for each the computed style of the opened layer and everything in it, with a screenshot, in light and
// dark. Only the rendered page is used: computed styles, geometry and ARIA attributes; nothing from the site's source.
//
//   node tools/web/shadcn-overlays.mjs --out <dir> [--only sheet,command] [--width 900 --height 640]

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.out) throw new Error('usage: shadcn-overlays.mjs --out <dir> [--only a,b]');
const width = +(args.width ?? 900), height = +(args.height ?? 640);
const only = args.only ? args.only.split(',') : null;
const b = await launch({ out: args.out, width, height });

const PROPS = ['display', 'position', 'flex-direction', 'align-items', 'justify-content', 'gap', 'width', 'height', 'min-width', 'max-width', 'padding', 'margin', 'border', 'border-radius',
  'background-color', 'color', 'box-shadow', 'font-family', 'font-size', 'font-weight', 'line-height', 'letter-spacing', 'opacity', 'transform', 'text-align', 'overflow', 'z-index', 'top', 'right', 'bottom', 'left', 'outline', 'backdrop-filter'];

// The computed style of a layer and its descendants (tag, data-slot, role, aria-*, own text, box, style subset).
const dump = (sel) => b.evaluate(`(() => {
  const root = [...document.querySelectorAll(${JSON.stringify(sel)})].find((x) => x.getClientRects().length);
  if (!root) return null;
  const props = ${JSON.stringify(PROPS)};
  const out = [];
  const walk = (e, depth) => {
    if (out.length > 90 || depth > 7) return;
    const cs = getComputedStyle(e), r = e.getBoundingClientRect();
    const o = { tag: e.tagName.toLowerCase(), depth, slot: e.dataset.slot ?? undefined, role: e.getAttribute('role') ?? undefined, box: [r.x, r.y, r.width, r.height].map((v) => Math.round(v * 10) / 10) };
    for (const a of e.attributes) if (a.name.startsWith('aria-') || a.name === 'tabindex' || a.name === 'data-state' || a.name === 'data-side') o[a.name] = a.value;
    const own = [...e.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent.trim()).join(' ').trim();
    if (own) o.text = own.slice(0, 60);
    o.css = Object.fromEntries(props.map((p) => [p, cs.getPropertyValue(p)]).filter(([, v]) => v && v !== 'none' && v !== 'normal' && v !== 'auto' && v !== '0px' && v !== 'rgba(0, 0, 0, 0)'));
    out.push(o);
    for (const c of e.children) walk(c, depth + 1);
  };
  walk(root, 0);
  return out;
})()`);

const pick = Object.fromEntries((args.pick ?? '').split(',').filter(Boolean).map((p) => p.split('=')));
const find = async (match, name) => {
  const idx = +(pick[name] ?? match.idx ?? 0);
  const r = await b.evaluate(`(() => { const all = [...document.querySelectorAll(${JSON.stringify(match.sel)})].filter((e) => e.getClientRects().length).filter((e) => ${match.test ?? 'true'});
    const list = all.map((e) => (e.textContent || '').trim().slice(0, 20) + '@' + Math.round(e.getBoundingClientRect().y + scrollY));
    const x = all[${idx}]; if (!x) return { list };
    x.scrollIntoView({ block: 'center' }); const r = x.getBoundingClientRect(); return { list, x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
  console.log(name, 'candidates:', r.list.join(' | '));
  return r.x === undefined ? null : r;
};

const scenarios = {
  sheet: { page: 'sheet', layer: '[data-slot=sheet-content]', trigger: { sel: 'button', test: "(e.textContent||'').trim() === 'Open'" }, how: 'click', extra: '[data-slot=sheet-overlay]' },
  drawer: { page: 'drawer', layer: '[data-slot=drawer-content]', trigger: { sel: 'button', test: "(e.textContent||'').trim() === 'Open Drawer'" }, how: 'click' },
  'hover-card': { page: 'hover-card', layer: '[data-slot=hover-card-content]', trigger: { sel: 'a, button', test: "(e.textContent||'').includes('@nextjs')" }, how: 'hover' },
  'context-menu': { page: 'context-menu', layer: '[data-slot=context-menu-content]', trigger: { sel: '[data-slot=context-menu-trigger]' }, how: 'right' },
  menubar: { page: 'menubar', layer: '[data-slot=menubar-content]', trigger: { sel: '[data-slot=menubar-trigger]' }, how: 'click', extra: '[data-slot=menubar]' },
  'navigation-menu': { page: 'navigation-menu', layer: '[data-slot=navigation-menu-content]', trigger: { sel: '[data-slot=navigation-menu-trigger]' }, how: 'hover', extra: '[data-slot=navigation-menu]' },
  command: { page: 'command', layer: '[data-slot=command]', how: 'none' },
  combobox: { page: 'combobox', layer: '[data-slot=combobox-content]', trigger: { sel: 'input[role=combobox]' }, how: 'click' },
};

scenarios.drawer.extra = '[data-slot=drawer-overlay]';
scenarios.drawer1 = { ...scenarios.drawer, trigger: { ...scenarios.drawer.trigger, idx: 1 } };
scenarios.drawer2 = { ...scenarios.drawer, trigger: { ...scenarios.drawer.trigger, idx: 2 } };
const result = {};
try {
  for (const theme of ['light', 'dark']) {
    for (const [name, s] of Object.entries(scenarios)) {
      if (only && !only.includes(name)) continue;
      await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/' + s.page });
      await b.sleep(5000);
      await b.evaluate(`document.documentElement.classList.${theme === 'dark' ? 'add' : 'remove'}('dark'); document.documentElement.classList.${theme === 'dark' ? 'remove' : 'add'}('light'); document.documentElement.style.colorScheme = '${theme}'; ''`);
      const key = `${name}-${theme}`;
      try {
        if (s.how === 'none') {
          await b.evaluate(`[...document.querySelectorAll(${JSON.stringify(s.layer)})].find((e) => e.getClientRects().length)?.scrollIntoView({ block: 'center' }); ''`);
          await b.sleep(500);
        } else {
          const c = await find(s.trigger, name);
          if (!c) throw new Error('no trigger');
          if (s.how === 'click') await b.click(c.x, c.y);
          else if (s.how === 'hover') { await b.mouse('mouseMoved', c.x - 6, c.y); await b.mouse('mouseMoved', c.x, c.y); await b.sleep(1500); }
          else if (s.how === 'right') { await b.mouse('mouseMoved', c.x, c.y); await b.mouse('mousePressed', c.x, c.y, { button: 'right', clickCount: 1 }); await b.mouse('mouseReleased', c.x, c.y, { button: 'right', clickCount: 1 }); }
          await b.sleep(2000);
        }
        result[key] = { layer: await dump(s.layer), extra: s.extra ? await dump(s.extra) : undefined, active: await b.evaluate("document.activeElement?.getAttribute('data-slot') ?? document.activeElement?.tagName") };
        await b.shot(`shadcn-${key}.png`);
        console.log(key, result[key].layer ? result[key].layer.length + ' elements' : 'NO LAYER');
        await b.press('Escape');
      } catch (e) {
        console.log(key, 'failed:', e.message);
        result[key] = { error: e.message };
      }
    }
  }
  await writeFile(join(args.out, 'shadcn-overlays.json'), JSON.stringify(result, null, 1));
} finally {
  await b.close();
}

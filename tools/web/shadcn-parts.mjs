// Opens ui.shadcn.com's component pages in headless Chrome, finds the first rendered preview of each component, and records its computed styles and a
// screenshot of just that preview, in light and dark. Only the rendered page is used: computed styles, geometry, ARIA attributes and text.
//
//   node tools/web/shadcn-parts.mjs --out <dir> [--only kbd,empty] [--list]      (--list prints each page's data-slot inventory instead)
//
// A scenario is { page, root: selector of the preview's outermost element, act?: steps run before capturing }.

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), v.startsWith('--list') ? true : all[i + 1]]] : a), []));
if (!args.out) throw new Error('usage: shadcn-parts.mjs --out <dir> [--only a,b] [--list]');
const only = args.only ? args.only.split(',') : null;
const b = await launch({ out: args.out, width: +(args.width ?? 1100), height: +(args.height ?? 800) });

const PROPS = ['display', 'position', 'flex-direction', 'flex-wrap', 'align-items', 'justify-content', 'gap', 'width', 'height', 'min-width', 'max-width', 'padding', 'margin', 'border', 'border-radius',
  'background-color', 'color', 'box-shadow', 'font-family', 'font-size', 'font-weight', 'line-height', 'letter-spacing', 'opacity', 'text-align', 'overflow', 'grid-template-columns', 'aspect-ratio',
  'fill', 'stroke', 'stroke-width', 'text-decoration-line', 'text-underline-offset', 'text-wrap', 'font-style'];

const dump = (sel, max = 140, depthMax = 9) => b.evaluate(`(() => {
  const root = [...document.querySelectorAll(${JSON.stringify(sel)})].find((x) => x.getClientRects().length);
  if (!root) return null;
  const props = ${JSON.stringify(PROPS)};
  const out = [];
  const walk = (e, depth) => {
    if (out.length > ${max} || depth > ${depthMax}) return;
    const cs = getComputedStyle(e), r = e.getBoundingClientRect();
    const o = { tag: e.tagName.toLowerCase(), depth, slot: e.dataset.slot ?? undefined, role: e.getAttribute('role') ?? undefined, box: [r.x, r.y, r.width, r.height].map((v) => Math.round(v * 10) / 10) };
    for (const a of e.attributes) if (a.name.startsWith('aria-') || a.name === 'tabindex' || a.name.startsWith('data-') && a.name !== 'data-slot' || a.name === 'type' || a.name === 'inputmode' || a.name === 'autocomplete') o[a.name] = a.value;
    const own = [...e.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent.trim()).join(' ').trim();
    if (own) o.text = own.slice(0, 60);
    o.css = Object.fromEntries(props.map((p) => [p, cs.getPropertyValue(p)]).filter(([, v]) => v && v !== 'none' && v !== 'normal' && v !== 'auto' && v !== '0px' && v !== 'rgba(0, 0, 0, 0)'));
    out.push(o);
    for (const c of e.children) walk(c, depth + 1);
  };
  walk(root, 0);
  return out;
})()`);

// Box of the preview around a root: the nearest ancestor whose data-slot is "preview", else the root itself.
const previewBox = (sel) => b.evaluate(`(() => {
  const root = [...document.querySelectorAll(${JSON.stringify(sel)})].find((x) => x.getClientRects().length);
  if (!root) return null;
  root.scrollIntoView({ block: 'center' });
  const p = root.closest('[data-slot=preview]') ?? root.closest('[data-slot=component-preview]') ?? root;
  const r = p.getBoundingClientRect();
  return { x: Math.max(0, r.x + scrollX), y: Math.max(0, r.y + scrollY), width: Math.min(r.width, 1100), height: Math.min(r.height, 760) };
})()`);

const scenarios = {
  sidebar: { page: 'sidebar', root: '[data-slot=sidebar-wrapper]' },
  resizable: { page: 'resizable', root: '[data-slot=preview] [data-slot=resizable-panel-group]' },
  carousel: { page: 'carousel', root: '[data-slot=preview] [data-slot=carousel]' },
  chart: { page: 'chart', root: '[data-slot=preview] [data-slot=chart]' },
  'input-otp': { page: 'input-otp', root: '[data-slot=preview] [data-slot=input-otp]' },
  'aspect-ratio': { page: 'aspect-ratio', root: '[data-slot=preview] [data-slot=aspect-ratio]' },
  kbd: { page: 'kbd', root: '[data-slot=preview] [data-slot=kbd-group]' },
  empty: { page: 'empty', root: '[data-slot=preview] [data-slot=empty]' },
  field: { page: 'field', root: '[data-slot=preview] [data-slot=field-group]' },
  'input-group': { page: 'input-group', root: '[data-slot=preview] [data-slot=input-group]' },
  'button-group': { page: 'button-group', root: '[data-slot=preview] [data-slot=button-group]' },
  item: { page: 'item', root: '[data-slot=preview] [data-slot=item]' },
  'native-select': { page: 'native-select', root: '[data-slot=preview] [data-slot=native-select-wrapper]' },
  attachment: { page: 'attachment', root: '[data-slot=preview] [data-slot=attachment]' },
  bubble: { page: 'bubble', root: '[data-slot=preview] [data-slot=bubble-group]' },
  'code-block': { page: 'code-block', root: '[data-slot=preview] [data-slot=code-block]' },
  direction: { page: 'direction', root: '[data-slot=preview] [data-slot=card]' },
  marker: { page: 'marker', root: '[data-slot=preview] [data-slot=marker]' },
  message: { page: 'message', root: '[data-slot=preview] [data-slot=message]' },
  trace: { page: 'trace', root: '[data-slot=preview] [data-slot=trace]' },
  typography: { page: 'typography', root: '[data-slot=docs] h1' },
};

const result = {};
try {
  for (const theme of ['light', 'dark']) {
    for (const [name, s] of Object.entries(scenarios)) {
      if (only && !only.includes(name)) continue;
      const key = `${name}-${theme}`;
      try {
        await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/base/' + s.page });
        await b.sleep(5000);
        await b.evaluate(`document.documentElement.classList.${theme === 'dark' ? 'add' : 'remove'}('dark'); document.documentElement.style.colorScheme = '${theme}'; ''`);
        await b.sleep(300);
        if (args.list) {
          console.log(key, await b.evaluate(`[...new Set([...document.querySelectorAll('[data-slot]')].map((e) => e.dataset.slot))].join(' ')`));
          continue;
        }
        const clip = await previewBox(s.root);
        if (!clip) throw new Error('no root ' + s.root);
        await b.sleep(600);
        const clip2 = await previewBox(s.root);
        const { data } = await b.cdp('Page.captureScreenshot', { format: 'png', clip: { ...clip2, scale: 1 } });
        await writeFile(join(args.out, `shadcn-${key}.png`), Buffer.from(data, 'base64'));
        result[key] = { clip: clip2, tree: await dump(s.root) };
        console.log(key, result[key].tree.length + ' elements', JSON.stringify(clip2));
      } catch (e) {
        console.log(key, 'failed:', e.message);
        result[key] = { error: e.message };
      }
    }
  }
  if (!args.list) await writeFile(join(args.out, 'shadcn-parts.json'), JSON.stringify(result, null, 1));
  if (b.problems.length) console.log('page problems (not ours):', b.problems.length);
} finally {
  await b.close();
}

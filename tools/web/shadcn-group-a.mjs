// Opens ui.shadcn.com's component pages for the kit's radio group, slider, progress, alert, skeleton, spinner, accordion, collapsible, breadcrumb,
// pagination, toggle and toggle group in headless Chrome, in the light and the dark theme, and records what a person sees: a screenshot of each
// page's first demo and, for the demo's elements, their boxes and the computed style values the kit is matched against.
//
//   node tools/web/shadcn-group-a.mjs --out <dir> [--only radio-group,slider]

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.out) throw new Error('usage: shadcn-group-a.mjs --out <dir>');
const pages = ['radio-group', 'slider', 'progress', 'alert', 'skeleton', 'spinner', 'accordion', 'collapsible', 'breadcrumb', 'pagination', 'toggle', 'toggle-group']
  .filter((p) => !args.only || args.only.split(',').includes(p));

const b = await launch({ out: args.out, width: 900, height: 900 });
const props = ['display', 'flexDirection', 'alignItems', 'justifyContent', 'gap', 'width', 'height', 'minWidth', 'minHeight', 'paddingTop', 'paddingRight', 'paddingBottom', 'paddingLeft',
  'marginTop', 'borderTopWidth', 'borderTopStyle', 'borderTopColor', 'borderBottomWidth', 'borderBottomColor', 'borderRadius', 'backgroundColor', 'color', 'fontFamily', 'fontSize', 'fontWeight',
  'lineHeight', 'letterSpacing', 'textDecorationLine', 'opacity', 'boxShadow', 'outline', 'overflow', 'cursor', 'transitionDuration', 'animationName', 'animationDuration', 'gridTemplateColumns'];
const result = {};
const slots = { 'radio-group': '[data-slot=radio-group]', slider: '[data-slot=slider]', progress: '[data-slot=progress]', alert: '[data-slot=alert]', skeleton: '[data-slot=skeleton]', spinner: '[data-slot=spinner], svg[role=status]', accordion: '[data-slot=accordion]', collapsible: '[data-slot=collapsible]', breadcrumb: '[data-slot=breadcrumb]', pagination: '[data-slot=pagination]', toggle: '[data-slot=toggle]', 'toggle-group': '[data-slot=toggle-group]' };
try {
  for (const page of pages) {
    for (const theme of ['light', 'dark']) {
      await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/' + page });
      await b.sleep(6000);
      await b.evaluate(`document.documentElement.classList.toggle('dark', ${theme === 'dark'}); document.documentElement.style.colorScheme = '${theme}'`);
      await b.sleep(400);
      // The demo is the first visible element of the component's own slot in the main column; its box, padded, is the capture.
      const info = await b.evaluate(`(() => {
        const props = ${JSON.stringify(props)};
        const sel = ${JSON.stringify(slots[page])};
        const first = [...document.querySelectorAll('main ' + sel + ', article ' + sel)].find((e) => !e.closest('[data-slot=sidebar]') && e.getClientRects().length && e.getBoundingClientRect().width > 4);
        if (!first) return null;
        first.scrollIntoView({ block: 'center' });
        const els = [first, ...first.querySelectorAll('*')].filter((e) => !['SCRIPT', 'STYLE'].includes(e.tagName)).slice(0, 60);
        return {
          clip: (() => { const r = first.getBoundingClientRect(); return { x: r.x + scrollX, y: r.y + scrollY, w: r.width, h: r.height }; })(),
          elements: els.map((e) => {
            const cs = getComputedStyle(e), r = e.getBoundingClientRect();
            const o = { tag: e.tagName.toLowerCase(), slot: e.dataset.slot ?? null, role: e.getAttribute('role'), text: (e.childNodes.length === 1 && e.firstChild.nodeType === 3 ? e.textContent.trim().slice(0, 40) : null),
              aria: Object.fromEntries([...e.attributes].filter((a) => a.name.startsWith('aria-') || a.name.startsWith('data-state') || a.name === 'tabindex').map((a) => [a.name, a.value])),
              box: { x: Math.round(r.x * 10) / 10, y: Math.round(r.y * 10) / 10, w: Math.round(r.width * 10) / 10, h: Math.round(r.height * 10) / 10 }, style: {} };
            for (const p of props) { const v = cs[p]; if (v && v !== 'none' && v !== 'normal' && v !== '0px' && v !== 'auto' && v !== 'rgba(0, 0, 0, 0)') o.style[p] = v; }
            return o;
          }),
        };
      })()`);
      if (!info) { console.log('no demo on', page); continue; }
      result[`${page}.${theme}`] = info.elements;
      const pad = 24;
      const { data } = await b.cdp('Page.captureScreenshot', { format: 'png', clip: { x: Math.max(0, info.clip.x - pad), y: Math.max(0, info.clip.y - pad), width: Math.min(880, info.clip.w + 2 * pad), height: Math.min(600, info.clip.h + 2 * pad), scale: 1 } });
      await writeFile(join(args.out, `shadcn-${page}-${theme}.png`), Buffer.from(data, 'base64'));
      console.log('saved', page, theme, info.elements.length, 'elements');
    }
  }
  await writeFile(join(args.out, 'shadcn-group-a.json'), JSON.stringify(result, null, 1));
} finally {
  await b.close();
}

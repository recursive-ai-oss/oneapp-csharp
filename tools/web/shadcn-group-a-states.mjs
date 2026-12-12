// Opens ui.shadcn.com's component pages in headless Chrome and captures the first demo of the toggle, toggle group, radio group, slider, accordion,
// pagination and breadcrumb under the pointer, with keyboard focus (Tab), and pressed or open, in the light theme. Reference for the kit's state captures.
//
//   node tools/web/shadcn-group-a-states.mjs --out <dir>

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.out) throw new Error('usage: shadcn-group-a-states.mjs --out <dir>');
const b = await launch({ out: args.out, width: 900, height: 900 });

// Each case: page, the demo's root selector, the element to act on (index into the matches of `target`), and the actions.
const cases = [
  ['toggle', '[data-slot=toggle]', '[data-slot=toggle]', 0, ['hover', 'focus', 'press']],
  ['toggle-group', '[data-slot=toggle-group]', '[data-slot=toggle-group-item]', 1, ['hover', 'focus', 'press']],
  ['radio-group', '[data-slot=radio-group]', '[data-slot=radio-group-item]', 0, ['hover', 'focus']],
  ['slider', '[data-slot=slider]', '[data-slot=slider-thumb]', 0, ['hover', 'focus']],
  ['accordion', '[data-slot=accordion]', '[data-slot=accordion-trigger]', 1, ['hover', 'focus', 'press']],
  ['pagination', '[data-slot=pagination]', '[data-slot=pagination-link]', 1, ['hover', 'focus']],
  ['breadcrumb', '[data-slot=breadcrumb]', '[data-slot=breadcrumb-link]', 0, ['hover']],
];
const measured = {};
try {
  for (const [page, rootSel, targetSel, index, actions] of cases) {
    for (const action of actions) {
      await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/' + page });
      await b.sleep(5500);
      const info = await b.evaluate(`(() => {
        const root = [...document.querySelectorAll('main ${rootSel}')].find((e) => !e.closest('[data-slot=sidebar]') && e.getClientRects().length);
        root.scrollIntoView({ block: 'center' });
        const t = [...root.querySelectorAll(${JSON.stringify(targetSel)})][${index}] ?? root;
        const r = t.getBoundingClientRect(), rr = root.getBoundingClientRect();
        return { x: r.x + r.width / 2, y: r.y + r.height / 2, root: { x: rr.x + scrollX, y: rr.y + scrollY, w: rr.width, h: rr.height } };
      })()`);
      await b.mouse('mouseMoved', 5, 5);
      if (action === 'hover') await b.mouse('mouseMoved', info.x, info.y);
      if (action === 'press') await b.click(info.x, info.y);
      if (action === 'focus') {
        // Keyboard focus: focus the element after a key press so that :focus-visible applies.
        await b.press('Tab');
        await b.evaluate(`(() => { const root = [...document.querySelectorAll('main ${rootSel}')].find((e) => e.getClientRects().length); const t = [...root.querySelectorAll(${JSON.stringify(targetSel)})][${index}] ?? root; t.focus({ focusVisible: true }); })()`);
      }
      await b.sleep(500);
      const pad = 24, rt = info.root;
      const { data } = await b.cdp('Page.captureScreenshot', { format: 'png', clip: { x: Math.max(0, rt.x - pad), y: Math.max(0, rt.y - pad), width: Math.min(860, rt.w + 2 * pad), height: Math.min(400, rt.h + 2 * pad), scale: 1 } });
      await writeFile(join(args.out, `shadcn-state-${page}-${action}.png`), Buffer.from(data, 'base64'));
      measured[`${page}.${action}`] = await b.evaluate(`(() => { const a = document.activeElement; return a ? a.tagName + ' ' + (a.dataset.slot ?? '') : null; })()`);
      console.log('saved', page, action, measured[`${page}.${action}`]);
    }
  }
  await writeFile(join(args.out, 'shadcn-states.json'), JSON.stringify(measured, null, 1));
} finally {
  await b.close();
}

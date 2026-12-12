// Drives the published Kit.Browser sample's <oneui-controls> element in headless Chrome the way a person would: chooses a radio and moves the
// choice with the arrow keys, drags and keys the slider, opens and closes an accordion item and the collapsible, pages through the pager and
// presses toggles. Writes a clip of each demo (light and dark) to --out and fails on any console error or exception.
//
//   node tools/web/run-controls.mjs --site <published wwwroot> --out <dir>

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-controls.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 1000, height: 1200 });
const demos = ['radio-group', 'radio-group-disabled', 'radio-invalid', 'slider', 'slider-disabled', 'slider-start', 'progress', 'progress-empty', 'progress-indeterminate', 'alert',
  'alert-destructive', 'alert-plain', 'skeleton', 'spinner', 'spinner-button', 'accordion', 'collapsible', 'breadcrumb', 'pagination', 'toggle', 'toggle-default', 'toggle-on',
  'toggle-disabled', 'toggle-group', 'toggle-group-single'];
const q = (s) => `document.querySelector(${JSON.stringify(s)})`;
const rect = (s) => b.evaluate(`(() => { const r = ${q(s)}.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; })()`);
const clip = async (name, selector) => {
  const r = await b.evaluate(`(() => { const r = ${q(selector)}.getBoundingClientRect(); return { x: r.x + scrollX, y: r.y + scrollY, width: r.width, height: r.height }; })()`);
  const { data } = await b.cdp('Page.captureScreenshot', { format: 'png', clip: { x: r.x, y: r.y, width: r.width, height: r.height, scale: 1 } });
  await writeFile(join(args.out, name), Buffer.from(data, 'base64'));
};
const click = async (s) => { const r = await rect(s); await b.click(r.x + r.w / 2, r.y + r.h / 2); await b.sleep(80); };
const attr = (s, a) => b.evaluate(`${q(s)}.getAttribute(${JSON.stringify(a)})`);
const active = () => b.evaluate('document.activeElement?.id || document.activeElement?.getAttribute("aria-label") || document.activeElement?.tagName');
// Keys that type a character need the text for Chrome to run a button's activation.
const space = async () => {
  const o = { key: ' ', code: 'Space', windowsVirtualKeyCode: 32 };
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyDown', text: ' ', ...o });
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', ...o });
};
const load = async (query) => {
  await b.cdp('Page.navigate', { url: `${b.base}/controls.html${query}` });
  await b.until('window.ready === true', 'the page to boot');
  await b.until("!!document.querySelector('[data-demo=radio-group] [role=radio]')", 'the controls to render');
};

try {
  for (const theme of ['light', 'dark']) {
    await load(theme === 'dark' ? '?dark' : '');
    await b.mouse('mouseMoved', 5, 1190);
    for (const d of demos) await clip(`browser-${d}-${theme}.png`, `[data-demo=${d}]`);
  }

  await load('');
  // Radio group: click, then the arrow keys move the choice and focus.
  check('radio starts on comfortable', (await attr('#rg-comfortable', 'aria-checked')) === 'true');
  await click('#rg-compact');
  check('clicking a radio chooses it', (await attr('#rg-compact', 'aria-checked')) === 'true' && (await attr('#rg-comfortable', 'aria-checked')) === 'false');
  await b.press('ArrowUp');
  check('arrow up chooses the previous radio and moves focus', (await attr('#rg-comfortable', 'aria-checked')) === 'true' && (await active()) === 'rg-comfortable', await active());
  await b.press('ArrowLeft');
  await b.press('ArrowLeft');
  check('arrows wrap', (await attr('#rg-compact', 'aria-checked')) === 'true', await active());
  check('a disabled group cannot be changed', (await attr('#rl-b', 'aria-checked')) === 'false' && (await attr('#rl-b', 'disabled')) !== null);

  // Slider: click the middle of the track, drag, then keys.
  let s = await rect('[data-demo=slider] .slider');
  await b.click(s.x + s.w / 2, s.y + s.h / 2);
  const mid = +(await attr('[data-demo=slider] [role=slider]', 'aria-valuenow'));
  check('clicking the track moves the thumb to about the middle', Math.abs(mid - 50) <= 3, mid);
  await b.mouse('mouseMoved', s.x + s.w / 2, s.y + s.h / 2);
  await b.mouse('mousePressed', s.x + s.w / 2, s.y + s.h / 2, { button: 'left', buttons: 1, clickCount: 1 });
  await b.mouse('mouseMoved', s.x + s.w * 0.9, s.y + s.h / 2, { buttons: 1 });
  await b.mouse('mouseReleased', s.x + s.w * 0.9, s.y + s.h / 2, { button: 'left', clickCount: 1 });
  const dragged = +(await attr('[data-demo=slider] [role=slider]', 'aria-valuenow'));
  check('dragging moves the thumb to the pointer', Math.abs(dragged - 90) <= 4, dragged);
  await b.press('Home');
  check('Home goes to the minimum', (await attr('[data-demo=slider] [role=slider]', 'aria-valuenow')) === '0');
  await b.press('ArrowRight');
  await b.press('PageUp');
  check('arrow and page keys step', (await attr('[data-demo=slider] [role=slider]', 'aria-valuenow')) === '11', await attr('[data-demo=slider] [role=slider]', 'aria-valuenow'));
  check('progress reports its value', (await attr('[data-demo=progress] [role=progressbar]', 'aria-valuenow')) === '66' && (await attr('[data-demo=progress-indeterminate] [role=progressbar]', 'aria-valuenow')) === null);

  // Accordion: opening another closes the first; the header's keys.
  const trig = (n) => `[data-demo=accordion] [data-slot=accordion-item]:nth-child(${n}) button`;
  check('accordion starts with the first item open', (await attr(trig(1), 'aria-expanded')) === 'true' && (await attr(trig(2), 'aria-expanded')) === 'false');
  await click(trig(2));
  check('opening a second item closes the first', (await attr(trig(2), 'aria-expanded')) === 'true' && (await attr(trig(1), 'aria-expanded')) === 'false');
  await b.press('ArrowDown');
  check('arrow down moves to the next header', (await active()) !== '' && (await b.evaluate(`document.activeElement === ${q(trig(3))}`)));
  await space();
  check('space opens the focused item', (await attr(trig(3), 'aria-expanded')) === 'true');
  await clip('browser-accordion-opened.png', '[data-demo=accordion]');

  // Collapsible.
  check('collapsible starts closed', (await b.evaluate(`!${q('[data-slot=collapsible-content]')}`)));
  await click('[data-slot=collapsible-trigger]');
  check('collapsible opens', (await attr('[data-slot=collapsible-trigger]', 'aria-expanded')) === 'true' && (await b.evaluate(`!!${q('[data-slot=collapsible-content]')}`)));
  await clip('browser-collapsible-opened.png', '[data-demo=collapsible]');
  await click('[data-slot=collapsible-trigger]');
  check('collapsible closes again', (await b.evaluate(`!${q('[data-slot=collapsible-content]')}`)));

  // Pagination.
  const pageNow = () => b.evaluate(`${q('[data-demo=pagination] [aria-current=page]')}.textContent.trim()`);
  check('pager starts on page 2', (await pageNow()) === '2');
  await click('[data-demo=pagination] [aria-label="Go to next page"]');
  check('next goes to page 3', (await pageNow()) === '3');
  await click('[data-demo=pagination] [aria-label="Go to previous page"]');
  await click('[data-demo=pagination] [aria-label="Go to previous page"]');
  check('previous goes back to page 1 and is then disabled', (await pageNow()) === '1' && (await attr('[data-demo=pagination] [aria-label="Go to previous page"]', 'disabled')) !== null);
  await clip('browser-pagination-page1.png', '[data-demo=pagination]');

  // Toggles.
  await click('[data-demo=toggle] button');
  check('toggle presses', (await attr('[data-demo=toggle] button', 'aria-pressed')) === 'true');
  await clip('browser-toggle-pressed.png', '[data-demo=toggle]');
  await click('[data-demo=toggle-group] [aria-label="Toggle italic"]');
  const on = await b.evaluate(`[...document.querySelectorAll('[data-demo=toggle-group] button')].filter((x) => x.getAttribute('aria-pressed') === 'true').map((x) => x.getAttribute('aria-label')).join()`);
  check('toggle group keeps several on', on === 'Toggle bold,Toggle italic', on);
  await click('[data-demo=toggle-group-single] button:nth-child(3)');
  const single = await b.evaluate(`[...document.querySelectorAll('[data-demo=toggle-group-single] button')].filter((x) => x.getAttribute('aria-pressed') === 'true').map((x) => x.textContent.trim()).join()`);
  check('a single toggle group keeps one on', single === 'Right', single);
  await clip('browser-toggle-group-pressed.png', '[data-demo=toggle-group]');
  await b.press('ArrowLeft');
  check('arrow left moves focus to the previous toggle', (await b.evaluate(`document.activeElement.textContent.trim()`)) === 'Center');

  check('no console errors or exceptions', b.problems.length === 0, b.problems);
} finally {
  await b.close();
}
process.exit(failed() ? 1 : 0);

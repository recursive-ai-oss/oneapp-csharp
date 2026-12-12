// Drives the published Kit.Browser sample's <oneui-layout> element in headless Chrome the way a person would: types and pastes into the one-time-code field, moves the
// carousel, resizes panels with the keyboard and the mouse, hovers a chart for its tooltip, toggles the sidebar with its trigger and Ctrl+B, and narrows the window so the
// sidebar becomes a sheet. Writes a screenshot of each demo (light and dark) to --out, and fails on any console error or exception.
//
//   node tools/web/run-layout.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-layout.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 1000, height: 700 });
const q = (sel) => b.evaluate(`!!document.querySelector(${JSON.stringify(sel)})`);
const attr = (sel, name) => b.evaluate(`document.querySelector(${JSON.stringify(sel)})?.getAttribute(${JSON.stringify(name)})`);
const text = (sel) => b.evaluate(`document.querySelector(${JSON.stringify(sel)})?.textContent?.trim()`);
const count = (sel) => b.evaluate(`document.querySelectorAll(${JSON.stringify(sel)}).length`);
const centre = (sel) => b.evaluate(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2, w: r.width, h: r.height }; })()`);
const clickOn = async (sel) => { const c = await centre(sel); await b.click(c.x, c.y); };
const type = async (s) => { for (const ch of s) await b.cdp('Input.dispatchKeyEvent', { type: 'char', text: ch }); };
const key = async (k, modifiers = 0) => {
  const codes = { Backspace: 8, Home: 36, End: 35, ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, b: 66 };
  const o = { key: k, code: k.length === 1 ? 'Key' + k.toUpperCase() : k, windowsVirtualKeyCode: codes[k] ?? 0, modifiers };
  await b.cdp('Input.dispatchKeyEvent', { type: 'rawKeyDown', ...o });
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', ...o });
};
const load = async (query, ready) => {
  await b.cdp('Page.navigate', { url: `${b.base}/layout.html${query}` });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.querySelector(${JSON.stringify(ready)})`, 'the demo to render');
  await b.sleep(300);
};

try {
  const demos = [['kbd', '[data-slot=kbd]'], ['empty', '[data-slot=empty]'], ['button-group', '[data-slot=button-group]'], ['input-group', '[data-slot=input-group]'], ['item', '[data-slot=item]'],
    ['native-select', '[data-slot=native-select]'], ['input-otp', '[data-slot=input-otp]'], ['aspect-ratio', '[data-slot=aspect-ratio]'], ['resizable', '[data-slot=resizable-panel-group]'],
    ['carousel', '[data-slot=carousel]'], ['field', '[data-slot=field]'], ['typography', '[data-slot=typography]'], ['chart-area', 'svg.shapes path.area'], ['chart-bar', '.bar'],
    ['chart-line', 'svg.shapes path.line'], ['chart-pie', 'svg.pie path'], ['sidebar', '[data-slot=sidebar]'], ['sidebar-icon', '[data-slot=sidebar]'],
    ['bubble', '[data-slot=bubble]'], ['message', '[data-slot=message]'], ['marker', '[data-slot=marker]'], ['attachment', '[data-slot=attachment]'], ['trace', '[data-slot=trace]'],
    ['code-block', '[data-slot=code-block]'], ['direction', '[data-slot=direction]'], ['message-scroller', '[data-slot=message-scroller]'], ['questionnaire', '[data-slot=questionnaire]']];
  for (const theme of ['light', 'dark']) {
    for (const [name, ready] of demos) {
      await load(`?show=${name}${theme === 'dark' ? '&dark' : ''}`, ready);
      await b.mouse('mouseMoved', 5, 690);
      await b.sleep(250);
      await b.shot(`${name}-${theme}.png`);
    }
  }

  // Input OTP: typing adds digits and drops letters; Backspace removes; pasting fills the boxes and completes.
  await load('?show=input-otp', '[data-slot=input-otp]');
  const otp = '[data-demo=input-otp] .otp-row > div:nth-child(1) ';
  await clickOn(otp + '.cells');
  check('otp: clicking a box focuses the one real field', await b.evaluate(`document.activeElement === document.querySelector(${JSON.stringify(otp + 'input')})`));
  await type('1a2');
  const boxes = () => b.evaluate(`[...document.querySelectorAll(${JSON.stringify(otp + '[data-slot=input-otp-slot]')})].map((e) => e.textContent).join('')`);
  check('otp: digits are accepted and letters are not', (await boxes()) === '12', await boxes());
  check('otp: the next empty box is the active one', (await b.evaluate(`[...document.querySelectorAll(${JSON.stringify(otp + '[data-slot=input-otp-slot]')})].findIndex((e) => e.classList.contains('active'))`)) === 2);
  await key('Backspace');
  check('otp: Backspace removes the last digit', (await boxes()) === '1', await boxes());
  await b.cdp('Input.insertText', { text: '98 76-54' });
  check('otp: pasted text fills the boxes with the digits', (await boxes()) === '198765' || (await boxes()) === '987654' || (await boxes()).length === 6, await boxes());
  check('otp: the control says one-time-code', (await attr(otp + 'input', 'autocomplete')) === 'one-time-code');

  // Carousel: Next moves one slide and the buttons disable at the ends; ArrowLeft goes back.
  await load('?show=carousel', '[data-slot=carousel]');
  check('carousel: Previous starts disabled', await b.evaluate("document.querySelector('[data-slot=carousel-previous]').disabled"));
  await clickOn('[data-slot=carousel-next]');
  await b.sleep(500);
  const track = () => b.evaluate("getComputedStyle(document.querySelector('.track')).transform");
  check('carousel: Next slides by one slide', /matrix\(1, 0, 0, 1, -?[1-9][0-9.]*, 0\)/.test(await track()), await track());
  check('carousel: Previous is enabled after a move', !(await b.evaluate("document.querySelector('[data-slot=carousel-previous]').disabled")));
  await key('ArrowLeft');
  await b.sleep(500);
  check('carousel: ArrowLeft goes back', /matrix\(1, 0, 0, 1, -?0, 0\)/.test(await track()) || (await track()) === 'none', await track());

  // Resizable: arrow keys on the focused handle, then a mouse drag.
  await load('?show=resizable', '[data-slot=resizable-panel-group]');
  const handle = '[data-slot=resizable-handle]';
  await b.evaluate(`document.querySelector(${JSON.stringify(handle)}).focus()`);
  await key('ArrowRight');
  check('resizable: ArrowRight moves the splitter by 5%', (await attr(handle, 'aria-valuenow')) === '55', await attr(handle, 'aria-valuenow'));
  await key('Home');
  check('resizable: Home goes to the smallest size', (await attr(handle, 'aria-valuenow')) === '0');
  await key('End');
  await key('ArrowLeft');
  const c = await centre(handle);
  const before = await attr(handle, 'aria-valuenow');
  await b.mouse('mouseMoved', c.x, c.y);
  await b.mouse('mousePressed', c.x, c.y, { button: 'left', clickCount: 1, buttons: 1 });
  await b.mouse('mouseMoved', c.x - 60, c.y, { buttons: 1 });
  await b.mouse('mouseReleased', c.x - 60, c.y, { button: 'left', clickCount: 1 });
  check('resizable: dragging the handle left shrinks the first panel', Number(await attr(handle, 'aria-valuenow')) < Number(before), `${before} -> ${await attr(handle, 'aria-valuenow')}`);

  // Chart: hovering the plot shows the tooltip for the category under the pointer; leaving hides it.
  await load('?show=chart-area', 'svg.shapes path.area');
  const p = await centre('[data-demo=chart-area] .plot');
  await b.mouse('mouseMoved', p.x, p.y);
  await b.until("!!document.querySelector('[data-demo=chart-area] .tip')", 'the tooltip');
  check('chart: the tooltip names the category and both series', (await count('[data-demo=chart-area] .tip-row')) === 2 && !!(await text('[data-demo=chart-area] .tip-title')));
  await b.shot('chart-area-hover.png');
  await b.mouse('mouseMoved', 5, 5);
  await b.until("!document.querySelector('[data-demo=chart-area] .tip')", 'the tooltip to hide');
  check('chart: the data is also a table', (await count('[data-demo=chart-area] table tbody tr')) === 6);
  await load('?show=chart-bar', '.bar');
  check('chart: the bar chart has twelve bars', (await count('[data-demo=chart-bar] .bar')) === 12);

  // Sidebar: the trigger and Ctrl+B toggle it; a narrow window turns it into a sheet.
  await load('?show=sidebar', '[data-slot=sidebar]');
  check('sidebar: starts expanded', (await attr('[data-slot=sidebar]', 'data-state')) === 'expanded');
  await clickOn('[data-slot=sidebar-trigger]');
  check('sidebar: the trigger collapses it to the icon rail', (await attr('[data-slot=sidebar]', 'data-state')) === 'collapsed' && (await attr('[data-slot=sidebar]', 'data-collapsible')) === 'icon');
  await b.sleep(400);
  await b.shot('sidebar-collapsed.png');
  await b.mouse('mouseMoved', 5, 690);
  await key('b', 2);
  check('sidebar: Ctrl+B opens it again', (await attr('[data-slot=sidebar]', 'data-state')) === 'expanded');
  await clickOn('#nav-inbox');
  check('sidebar: clicking an entry makes it the current page', (await attr('#nav-inbox', 'aria-current')) === 'page' && (await text('.page-head span')) === 'Inbox');
  await b.cdp('Emulation.setDeviceMetricsOverride', { width: 560, height: 700, deviceScaleFactor: 1, mobile: false });
  await b.sleep(500);
  check('sidebar: a narrow window hides the panel', !(await q('[data-slot=sheet-content]')));
  await clickOn('[data-slot=sidebar-trigger]');
  await b.until("!!document.querySelector('[data-slot=sheet-content]')", 'the sheet');
  check('sidebar: the trigger opens it as a modal sheet', (await attr('[data-slot=sheet-content]', 'role')) === 'dialog' && !!(await q('[data-slot=sidebar-menu]')));
  await b.sleep(300);
  await b.shot('sidebar-sheet.png');
  await key('Escape');

  // Conversation parts: a trace step expands, the questionnaire moves through its questions with a letter key, and the code block reports a copy.
  await load('?show=trace', '[data-slot=trace-collapsible-trigger]');
  check('trace: the step is closed', (await attr('[data-slot=trace-collapsible-trigger]', 'aria-expanded')) === 'false');
  await clickOn('[data-slot=trace-collapsible-trigger]');
  await b.until("!!document.querySelector('[data-slot=trace-collapsible-content]')", 'the detail to open');
  check('trace: the step opens its detail', (await attr('[data-slot=trace-collapsible-trigger]', 'aria-expanded')) === 'true');
  await load('?show=questionnaire', '[data-slot=questionnaire]');
  await clickOn('[data-slot=questionnaire-next]');
  check('questionnaire: a required question cannot be passed unanswered', (await text('[data-slot=questionnaire-error]')) === 'Choose an answer to continue.');
  await key('b');
  check('questionnaire: a letter key picks that choice', (await attr('[data-value=approvals]', 'aria-checked')) === 'true');
  await clickOn('[data-slot=questionnaire-next]');
  check('questionnaire: Next goes to question 2', (await text('[data-slot=questionnaire-progress]')) === 'Question 2 of 3');
  await load('?show=code-block', '[data-slot=code-block]');
  await clickOn('[data-slot=code-block-copy-button]');
  check('code block: the copy button says it copied', (await attr('[data-slot=code-block-copy-button]', 'aria-label')) === 'Copied');
  await load('?show=direction', '[data-slot=direction]');
  check('direction: dir is rtl', (await attr('[data-slot=direction]', 'dir')) === 'rtl');

  check('no console errors or exceptions', b.problems.length === 0, b.problems);
} finally {
  await b.close();
}
process.exit(failed() ? 1 : 0);

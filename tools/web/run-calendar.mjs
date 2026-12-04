// Drives the published Kit.Browser sample's <oneui-calendars> element in headless Chrome the way a person would: opens the date picker, moves with the
// keys, picks a date, closes with Escape, and checks the roles of the grid. Writes clips of each calendar and picker (light and dark) to --out, and fails
// on any console error or exception.
//
//   node tools/web/run-calendar.mjs --site <published wwwroot> --out <dir>

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-calendar.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 1100, height: 800 });
const measured = {};
const clip = async (name, selector, margin = 0) => {
  const r = await b.evaluate(`(() => { const e = document.querySelector(${JSON.stringify(selector)}); const r = e.getBoundingClientRect(); return { x: r.x + scrollX, y: r.y + scrollY, width: r.width, height: r.height }; })()`);
  const { data } = await b.cdp('Page.captureScreenshot', { format: 'png', clip: { x: r.x - margin, y: r.y - margin, width: r.width + 2 * margin, height: r.height + 2 * margin, scale: 1 } });
  await writeFile(join(args.out, name), Buffer.from(data, 'base64'));
  return r;
};
// A key that types a character (Enter on a button) needs the text for Chrome to run the button's activation.
const enter = async () => {
  const o = { key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 };
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyDown', text: '\r', ...o });
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', ...o });
};
const active = () => b.evaluate('document.activeElement?.getAttribute("aria-label") ?? document.activeElement?.id ?? document.activeElement?.tagName');
const load = async (query) => {
  await b.cdp('Page.navigate', { url: `${b.base}/calendar.html${query}` });
  await b.until('window.ready === true', 'the page to boot');
  await b.until("!!document.querySelector('[data-demo=calendar-single] [role=grid]')", 'the calendars to render');
};

try {
  for (const theme of ['light', 'dark']) {
    const q = theme === 'dark' ? '?dark' : '';
    await load(q);
    await b.mouse('mouseMoved', 5, 790);
    for (const [name, sel] of [['cal-single', '[data-demo=calendar-single] .calendar'], ['cal-range', '[data-demo=calendar-range] .calendar'], ['cal-limited', '[data-demo=calendar-limited] .calendar'],
      ['trigger-date', '#picker-date'], ['trigger-chosen', '#picker-chosen'], ['trigger-range', '#picker-range']]) {
      measured[`${name}-${theme}`] = await clip(`${name}-${theme}.png`, sel);
    }

    // The roles the pattern asks for.
    const roles = await b.evaluate(`(() => { const c = document.querySelector('[data-demo=calendar-single]'); return { grid: c.querySelectorAll('[role=grid]').length, columnheaders: c.querySelectorAll('[role=columnheader]').length, rows: c.querySelectorAll('[role=row]').length, cells: c.querySelectorAll('[role=gridcell]').length, selected: c.querySelectorAll('[role=gridcell][aria-selected=true]').length, name: c.querySelector('[role=grid]').getAttribute('aria-label') }; })()`);
    check(`${theme}: grid, 7 column headers, 6 rows (header and five weeks), 35 cells, one selected`, roles.grid === 1 && roles.columnheaders === 7 && roles.rows === 6 && roles.cells === 35 && roles.selected === 1 && roles.name === 'December 2026', roles);

    // Open the picker with a click, as a person would.
    const trig = await b.evaluate(`(() => { const r = document.querySelector('#picker-date').getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
    await b.click(trig.x, trig.y);
    await b.until("!!document.querySelector('[role=dialog] [role=grid]')", 'the picker to open');
    check(`${theme}: the dialog has the trigger's label and the trigger says it is expanded`, await b.evaluate(`document.querySelector('[role=dialog]').getAttribute('aria-label') === 'Date' && document.querySelector('#picker-date').getAttribute('aria-expanded') === 'true' && document.querySelector('#picker-date').getAttribute('aria-haspopup') === 'dialog'`));
    await b.until("document.activeElement?.getAttribute('aria-label')?.includes('December 3')", 'focus on today');
    check(`${theme}: focus landed on today`, (await active()).includes('December 3'), await active());
    await b.mouse('mouseMoved', 5, 790);
    measured[`open-${theme}`] = await clip(`picker-open-${theme}.png`, '[role=dialog]', 8);
    await b.press('ArrowRight');
    await b.press('ArrowDown');
    await b.until("document.activeElement?.getAttribute('aria-label')?.includes('December 11')", 'focus to move');
    await b.press('PageDown');
    await b.until("document.activeElement?.getAttribute('aria-label')?.includes('January 11')", 'next month');
    check(`${theme}: Page Down shows January and keeps the day`, (await b.evaluate("document.querySelector('[role=dialog] [role=grid]').getAttribute('aria-label')")) === 'January 2027', await active());
    await b.press('PageUp');
    await b.until("document.activeElement?.getAttribute('aria-label')?.includes('December 11')", 'previous month');
    await b.press('ArrowLeft');
    await enter();
    await b.until("!document.querySelector('[role=dialog]')", 'the picker to close after Enter');
    const label = await b.evaluate("document.querySelector('#picker-date [data-slot=date-picker-value]').textContent");
    check(`${theme}: the chosen date is shown`, label === 'December 10, 2026', label);
    check(`${theme}: focus returned to the trigger`, (await active()) === 'Date', await active());

    // Reopen on the chosen day; Escape closes and the value stays.
    await enter();
    await b.until("!!document.querySelector('[role=dialog]')", 'the picker to reopen from the keyboard');
    await b.until("document.activeElement?.getAttribute('aria-label')?.includes('December 10')", 'focus on the chosen day');
    await b.press('Escape');
    await b.until("!document.querySelector('[role=dialog]')", 'Escape to close');
    check(`${theme}: Escape closed it and kept the value`, (await b.evaluate("document.querySelector('#picker-date [data-slot=date-picker-value]').textContent")) === 'December 10, 2026');

    // The range picker, open, in its own page load so the state is the starting one.
    await load(`${q}${q ? '&' : '?'}show=range`);
    await b.until("!!document.querySelector('[role=dialog] [role=grid]')", 'the range picker to open');
    await b.mouse('mouseMoved', 5, 790);
    measured[`range-${theme}`] = await clip(`picker-range-open-${theme}.png`, '[role=dialog]', 8);
    check(`${theme}: the range picker shows two months`, (await b.evaluate("document.querySelectorAll('[role=dialog] [role=grid]').length")) === 2);
    check(`${theme}: the range's 21 days are selected`, (await b.evaluate("document.querySelectorAll('[role=dialog] [role=gridcell][aria-selected=true]').length")) === 21);
  }

  await writeFile(join(args.out, 'measured.json'), JSON.stringify(measured, null, 1));
  check('no console errors or exceptions', b.problems.length === 0, b.problems);
} catch (e) {
  console.log('FAIL ' + e.message);
  await b.shot('failure.png').catch(() => {});
  process.exitCode = 1;
} finally {
  await b.close();
}
if (failed()) process.exitCode = 1;

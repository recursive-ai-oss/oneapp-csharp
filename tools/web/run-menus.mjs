// Drives the published Kit.Browser sample's <oneui-menus> element in headless Chrome the way a person would: opens the sheet and drawer, right-clicks the context-menu
// area, walks the menubar and navigation menu with the keyboard, types into the command palette and the combobox, and checks the roles each exposes. Writes a
// screenshot of each demo (light and dark) to --out, and fails on any console error or exception.
//
//   node tools/web/run-menus.mjs --site <published wwwroot> --out <dir>

import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-menus.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 1000, height: 700 });
const q = (sel) => b.evaluate(`!!document.querySelector(${JSON.stringify(sel)})`);
const attr = (sel, name) => b.evaluate(`document.querySelector(${JSON.stringify(sel)})?.getAttribute(${JSON.stringify(name)})`);
const active = () => b.evaluate('document.activeElement?.textContent?.trim().split("\\n")[0].slice(0, 30) || document.activeElement?.tagName');
const centre = (sel) => b.evaluate(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
const clickOn = async (sel) => { const c = await centre(sel); await b.click(c.x, c.y); };
const type = async (text) => { for (const ch of text) await b.cdp('Input.dispatchKeyEvent', { type: 'char', text: ch }); };
const enter = async () => {
  const o = { key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 };
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyDown', text: '\r', ...o });
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', ...o });
};
const load = async (query, ready) => {
  await b.cdp('Page.navigate', { url: `${b.base}/menus.html${query}` });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.querySelector(${JSON.stringify(ready)})`, 'the demo to render');
};

try {
  // The demos, each opened by the page, in both themes.
  const demos = [['sheet', '[data-slot=sheet-content]'], ['drawer', '[data-slot=drawer-content]'], ['hover-card', '[data-slot=hover-card-content]'], ['context-menu', '[role=menu]'], ['menubar', '[role=menu]'],
    ['navigation-menu', '[data-slot=navigation-menu-content]'], ['command', '[role=listbox] [role=option]'], ['command-dialog', '[data-slot=dialog-content] [role=option]'], ['combobox', '[role=listbox] [role=option]']];
  for (const theme of ['light', 'dark']) {
    for (const [name, ready] of demos) {
      await load(`?show=${name}${theme === 'dark' ? '&dark' : ''}`, ready);
      await b.mouse('mouseMoved', 5, 690);
      await b.sleep(250);
      await b.shot(`${name}-${theme}.png`);
    }
  }

  // Sheet: the trigger opens it, focus moves in, Escape closes it and focus returns.
  await load('?show=sheet', '[data-slot=sheet-content]');
  await b.press('Escape');
  await b.until("!document.querySelector('[data-slot=sheet-content]')", 'the sheet to close');
  await load('', '[data-demo=sheet] button');
  await clickOn('[data-demo=sheet] button');
  await b.until("!!document.querySelector('[data-slot=sheet-content]')", 'the sheet to open');
  check('sheet: modal dialog named by its title', (await attr('[data-slot=sheet-content]', 'role')) === 'dialog' && (await attr('[data-slot=sheet-content]', 'aria-modal')) === 'true' && (await attr('[data-slot=sheet-content]', 'aria-labelledby')) === 'edit-profile-sheet-title');
  check('sheet: focus moved into it', await b.evaluate("!!document.activeElement?.closest('[data-slot=sheet-content]')"), await active());
  await b.press('Escape');
  await b.until("!document.querySelector('[data-slot=sheet-content]')", 'the sheet to close');
  check('sheet: focus returned to the trigger', (await active()) === 'Open', await active());

  // Context menu: a right-click opens it at the pointer; Escape closes it.
  await load('', '[data-demo=context-menu] .drop-area');
  const area = await centre('[data-demo=context-menu] .drop-area');
  await b.mouse('mousePressed', area.x, area.y, { button: 'right', clickCount: 1 });
  await b.mouse('mouseReleased', area.x, area.y, { button: 'right', clickCount: 1 });
  await b.until("!!document.querySelector('[role=menu]')", 'the context menu to open');
  const at = await b.evaluate("(() => { const r = document.querySelector('[role=menu]').getBoundingClientRect(); return { x: r.x, y: r.y }; })()");
  check('context menu: opens at the pointer', Math.abs(at.x - area.x) < 2 && Math.abs(at.y - area.y) < 2, JSON.stringify({ at, area }));
  await b.press('ArrowDown');
  check('context menu: arrows move through items', (await active()).startsWith('Back'), await active());
  await b.press('Escape');
  await b.until("!document.querySelector('[role=menu]')", 'the context menu to close');

  // Menubar: arrows between triggers, Down opens, Right switches menus, Escape returns to the trigger.
  await load('', '[data-demo=menubar] [role=menubar]');
  await b.evaluate("document.querySelector('[data-demo=menubar] [role=menuitem]').focus()");
  await b.press('ArrowRight');
  check('menubar: Right moves to the next trigger', (await active()) === 'Edit', await active());
  await b.press('ArrowLeft');
  await b.press('ArrowDown');
  await b.until("!!document.querySelector('[data-slot=menubar-content]')", 'the menu to open');
  check('menubar: Down opens on the first item', (await active()).startsWith('New Tab'), await active());
  await b.press('ArrowRight');
  await b.until("document.activeElement?.textContent?.trim().startsWith('Undo')", 'Edit menu to open');
  check('menubar: Right switches to the next menu', true);
  await b.press('Escape');
  check('menubar: Escape returns to the trigger', (await active()) === 'Edit', await active());

  // Navigation menu: Enter opens the panel on its first link; Escape returns to the trigger.
  await load('', '[data-demo=navigation-menu] button');
  await b.evaluate("document.querySelector('[data-demo=navigation-menu] button').focus()");
  await enter();
  await b.until("!!document.querySelector('[data-slot=navigation-menu-content]')", 'the panel to open');
  await b.until("document.activeElement?.closest('[data-slot=navigation-menu-content]')", 'focus in the panel');
  check('navigation menu: focus on the first link', (await active()).startsWith('Introduction'), await active());
  await b.press('Escape');
  await b.until("!document.querySelector('[data-slot=navigation-menu-content]')", 'the panel to close');
  check('navigation menu: focus back on the trigger', (await active()) === 'Getting started', await active());

  // Command palette: typing filters, Enter runs the selection.
  await load('?show=command', '[data-demo=command] [role=option]');
  await clickOn('[data-demo=command] [data-slot=command-input]');
  await type('set');
  await b.until("document.querySelectorAll('[data-demo=command] [role=option]:not([hidden])').length === 1", 'the list to filter');
  check('command: the match is selected and the input points at it', await b.evaluate("document.querySelector('[data-demo=command] [aria-selected=true]')?.id === document.querySelector('[data-demo=command] [role=combobox]').getAttribute('aria-activedescendant')"));
  await enter();
  await b.until("document.querySelector('[data-demo=command] [data-demo=last-action]')?.textContent === 'Settings'", 'the item to run');

  // Combobox: typing filters, Enter picks, the field shows the label.
  await load('', '[data-demo=combobox] input');
  await clickOn('[data-demo=combobox] input');
  await b.until("!!document.querySelector('[data-demo=combobox] [role=listbox]')", 'the list to open');
  await type('nu');
  await b.until("document.querySelectorAll('[data-demo=combobox] [role=option]').length === 1", 'the list to filter');
  await b.press('ArrowDown');
  await enter();
  await b.until("document.querySelector('[data-demo=combobox] input').value === 'Nuxt.js'", 'the field to show the pick');
  check('combobox: picked label in the field and the list closed', !(await q('[data-demo=combobox] [role=listbox]')));
} finally {
  const problems = b.problems;
  check('no console errors or exceptions', problems.length === 0, problems.slice(0, 5).join(' | '));
  await b.close();
}
process.exit(failed() ? 1 : 0);

// Drives the published Kit.Browser sample (the kit's overlays with their triggers pinned against the window's edges) in headless Chrome the
// way a person would, and checks that layers flip and shift to stay on screen, that a dialog takes focus and keeps Tab inside, and that a
// tooltip waits for its delay. Writes screenshots and measured.json to --out.
//
//   node tools/web/run-kit.mjs --site <published wwwroot> --out <dir> [--width 520 --height 420]

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-kit.mjs --site <dir> --out <dir>');
const width = +(args.width ?? 520), height = +(args.height ?? 420);
const b = await launch({ site: args.site, out: args.out, width, height });
const measured = {};
try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until("!!document.querySelector('#popover-trigger')", 'the kit to render');
  await b.shot('01-loaded.png');

  const rect = (sel) => b.evaluate(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height, r: r.right, b: r.bottom }; })()`);
  const centre = async (sel) => { const r = await rect(sel); return { x: r.x + r.w / 2, y: r.y + r.h / 2 }; };
  const inside = (r) => r && r.x >= -0.5 && r.y >= -0.5 && r.r <= width + 0.5 && r.b <= height + 0.5;
  const active = () => b.evaluate('document.activeElement?.id ?? document.activeElement?.tagName');

  // Popover in the bottom-right corner: Side=Bottom, Align=Start must flip above the trigger and shift left.
  let c = await centre('#popover-trigger');
  await b.click(c.x, c.y);
  await b.until("!!document.querySelector('[data-slot=popover-content]')", 'popover');
  let panel = await rect('[data-slot=popover-content]');
  const trig = await rect('#popover-trigger');
  measured.popover = { panel, trigger: trig, side: await b.evaluate("document.querySelector('.popover .layer').dataset.side") };
  check('popover stays inside the window', inside(panel), panel);
  check('popover flipped above its trigger', panel.b <= trig.y, { panel, trig });
  check('popover side reported', measured.popover.side === 'top', measured.popover.side);
  check('popover focused its first control', (await active()) === 'pw', await active());
  await b.shot('02-popover.png');
  await b.press('Escape');
  await b.until("!document.querySelector('[data-slot=popover-content]')", 'popover to close');
  check('focus returned to the popover trigger', (await active()) === 'popover-trigger', await active());

  // Dropdown on the right edge, below the middle: it shifts left, and goes where there is room vertically.
  c = await centre('#menu-trigger');
  await b.click(c.x, c.y);
  await b.until("!!document.querySelector('[data-slot=dropdown-menu-content]')", 'menu');
  panel = await rect('[data-slot=dropdown-menu-content]');
  measured.dropdown = { panel, trigger: await rect('#menu-trigger'), side: await b.evaluate("document.querySelector('.menu .layer').dataset.side") };
  check('dropdown stays inside horizontally', panel.x >= -0.5 && panel.r <= width + 0.5, panel);
  await b.shot('03-dropdown.png');
  await b.press('Escape');
  await b.until("!document.querySelector('[data-slot=dropdown-menu-content]')", 'menu to close');

  // Tooltip at the top edge: waits its 300 ms delay, then shows below the trigger (above would leave the window).
  c = await centre('#tooltip-trigger');
  await b.mouse('mouseMoved', c.x, c.y);
  await b.sleep(120);
  check('tooltip has not appeared before its delay', (await rect('[data-slot=tooltip-content]')) === null);
  await b.until("!!document.querySelector('[data-slot=tooltip-content]')", 'tooltip after its delay', 3000);
  panel = await rect('[data-slot=tooltip-content]');
  const tt = await rect('#tooltip-trigger');
  measured.tooltip = { panel, trigger: tt, side: await b.evaluate("document.querySelector('.tooltip .layer').dataset.side") };
  check('tooltip stays inside', inside(panel), panel);
  check('tooltip flipped below its trigger', panel.y >= tt.b, { panel, tt });
  await b.shot('04-tooltip.png');
  await b.mouse('mouseMoved', width - 5, height - 5);
  await b.until("!document.querySelector('[data-slot=tooltip-content]')", 'tooltip to leave');

  // Dialog: first control focused on open, Tab and Shift+Tab stay inside and wrap, Escape restores focus.
  c = await centre('#dialog-trigger');
  await b.click(c.x, c.y);
  await b.until("!!document.querySelector('[data-slot=dialog-content]')", 'dialog');
  check('dialog focused its first control', (await active()) === 'dlg-name', await active());
  await b.shot('05-dialog.png');
  const seen = [await active()];
  for (let i = 0; i < 6; i++) { await b.press('Tab'); seen.push(await active()); }
  const inDialog = await b.evaluate(`(() => { const d = document.querySelector('[data-slot=dialog-content]'); return d.contains(document.activeElement); })()`);
  check('Tab stays inside the dialog and wraps', inDialog && seen.slice(1).includes('dlg-name'), seen);
  await b.press('Tab', 8); // Shift
  check('Shift+Tab stays inside', await b.evaluate("document.querySelector('[data-slot=dialog-content]').contains(document.activeElement)"));
  measured.dialogTabOrder = seen;
  await b.press('Escape');
  await b.until("!document.querySelector('[data-slot=dialog-content]')", 'dialog to close');
  check('focus returned to the dialog trigger', (await active()) === 'dialog-trigger', await active());

  // Select in the bottom-left corner: the list stays inside the window.
  c = await centre('#fruit');
  await b.click(c.x, c.y);
  await b.until("document.querySelector('[data-slot=select-content]')?.getClientRects().length > 0", 'select list');
  panel = await rect('[data-slot=select-content]');
  measured.select = { panel, trigger: await rect('#fruit') };
  check('select list stays inside the window', inside(panel), panel);
  await b.shot('06-select.png');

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

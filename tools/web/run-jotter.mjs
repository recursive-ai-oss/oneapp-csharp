// Drives the published Jotter.Browser sample in headless Chrome the way a person would: add lines, name the notebook, edit a line, undo and redo with the
// keys and the buttons, save to the database in the page's private file system, then reload the page and check that what was saved is still there.
// Fails on any console error or unhandled exception, and saves screenshots.
//
//   node tools/web/run-jotter.mjs --site <published wwwroot> --out <dir>

import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-jotter.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 640, height: 480 });

// The component renders inside the element's shadow root; this finds an element by selector there or anywhere below the document.
const q = (sel) => `(function find(sel, root) { const hit = root.querySelector(sel); if (hit) return hit; for (const e of root.querySelectorAll('*')) { if (e.shadowRoot) { const r = find(sel, e.shadowRoot); if (r) return r; } } return null; })(${JSON.stringify(sel)}, document)`;
const qa = (sel) => `(function all(sel, root, out) { out.push(...root.querySelectorAll(sel)); for (const e of root.querySelectorAll('*')) { if (e.shadowRoot) all(sel, e.shadowRoot, out); } return out; })(${JSON.stringify(sel)}, document, [])`;
const rect = (sel, i = 0) => b.evaluate(`(() => { const e = ${qa(sel)}[${i}]; if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; })()`);
const text = (sel) => b.evaluate(`${q(sel)}?.textContent?.replace(/\\s+/g, ' ').trim() ?? null`);
const tap = async (sel, i = 0) => { const r = await rect(sel, i); if (!r) throw new Error('no element ' + sel); await b.click(r.x + r.w / 2, r.y + r.h / 2); await b.sleep(150); };
const lines = () => b.evaluate(`${qa('.line')}.map(e => e.value)`);
const title = () => b.evaluate(`${q('#title')}.value`);
const type = async (s) => { await b.cdp('Input.insertText', { text: s }); await b.sleep(100); };
// Ctrl+Z, Ctrl+Shift+Z and Ctrl+Y as a keyboard sends them (modifiers: Ctrl 2, Shift 8).
const chord = async (key, vk, modifiers) => {
  const o = { key, code: 'Key' + key.toUpperCase(), windowsVirtualKeyCode: vk, modifiers };
  await b.cdp('Input.dispatchKeyEvent', { type: 'rawKeyDown', ...o });
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', ...o });
  await b.sleep(150);
};
const state = async (label) => {
  const s = { undo: await text('#undo'), redo: await text('#redo'), dirty: await text('#dirty'), lines: await lines(), title: await title() };
  console.log(label, JSON.stringify(s));
  return s;
};
const same = (a, c) => JSON.stringify(a) === JSON.stringify(c);

try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`${q('#status')}?.textContent?.length > 0 && ${q('#status')}.textContent !== 'Loading...'`, 'the database to open');
  check('the database opened in the page\'s file system', (await text('#status')) === 'New notebook', await text('#status'));
  await b.shot('01-new.png');

  await tap('#draft'); await type('Milk'); await b.press('Enter');
  await tap('#add3');
  await tap('#title'); await type('Groceries'); await b.press('Tab');
  await tap('.line', 1); await type(' x'); await b.press('Tab');
  let s = await state('edited');
  check('lines and title are as typed', same(s.lines, ['Milk', 'First x', 'Second', 'Third']) && s.title === 'Groceries', s);
  check('the history names the last step and the page is dirty', s.undo === 'Undo edit line' && s.dirty === 'Unsaved changes', s);
  await b.shot('02-edited.png');

  // Keys outside a field: click on empty page space first, so the window gets the chord.
  await b.click(600, 450); await b.sleep(150);
  await chord('z', 90, 2);
  s = await state('ctrl+z');
  check('Ctrl+Z takes back the line edit', same(s.lines, ['Milk', 'First', 'Second', 'Third']) && s.redo === 'Redo edit line', s);
  await chord('z', 90, 2); await chord('z', 90, 2);
  s = await state('ctrl+z x2');
  check('two more take back the title and the group of three as one step', same(s.lines, ['Milk']) && s.title === '' && s.redo === 'Redo three lines', s);
  await chord('z', 90, 10);
  s = await state('ctrl+shift+z');
  check('Ctrl+Shift+Z applies the group again', same(s.lines, ['Milk', 'First', 'Second', 'Third']), s);
  await chord('y', 89, 2);
  s = await state('ctrl+y');
  check('Ctrl+Y applies the title', s.title === 'Groceries' && s.redo === 'Redo edit line', s);
  await tap('#undo'); await tap('#redo');
  s = await state('buttons');
  check('the in-page Undo and Redo buttons do the same', s.title === 'Groceries' && s.undo === 'Undo title', s);
  await b.shot('03-undone-redone.png');

  await tap('#save');
  await b.until(`${q('#status')}.textContent.startsWith('Saved')`, 'the save');
  s = await state('saved');
  const saved = { lines: s.lines, title: s.title };
  check('Save marks the document clean', s.dirty === 'All changes saved', s);
  await b.shot('04-saved.png');

  // A reload keeps the page's private file system, so the database is there when the page boots again.
  await b.cdp('Page.reload');
  await b.until('window.ready === true', 'the page to boot again');
  await b.until(`${q('#status')}?.textContent?.startsWith('Loaded')`, 'the saved notebook to load');
  s = await state('after reload');
  check('after a reload the saved lines and title are back', same(s.lines, saved.lines) && s.title === saved.title && saved.lines.length > 0, { saved, s });
  check('the reloaded page starts with no undo history and no unsaved changes', s.undo === 'Undo' && s.dirty === 'All changes saved', s);
  await b.shot('05-reloaded.png');

  check('no console errors or exceptions', b.problems.length === 0, b.problems);
} finally {
  await b.close();
}
process.exit(failed() ? 1 : 0);

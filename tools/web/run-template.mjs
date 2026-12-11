// Drives the browser project of `dotnet new oneapp --browser` in headless Chrome the way a person would: the page boots, the counter button is
// clicked, a name is typed into the field and the greeting follows. Saves a capture and fails on any console error or unhandled rejection.
//
//   node tools/web/run-template.mjs --site <published wwwroot or dev server folder> --out <dir> [--tag app-main-page]

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-template.mjs --site <dir> --out <dir> [--tag <custom element>]');
const tag = args.tag ?? 'app-main-page';
const b = await launch({ site: args.site, out: args.out, width: 480, height: 360 });
try {
  const root = `document.querySelector('${tag}').shadowRoot`;
  const q = (sel) => `${root}.querySelector('${sel}')`;
  const center = async (sel) => b.evaluate(`(() => { const r = ${q(sel)}.getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!(${root} && ${q('#count')})`, 'the component to render');
  const text = (sel) => b.evaluate(`${q(sel)}.textContent.trim()`);
  await b.shot('browser-initial.png');
  check('the button starts at zero', (await text('#count')) === 'Clicked 0 times', await text('#count'));

  const [bx, by] = await center('#count');
  await b.click(bx, by);
  await b.until(`${q('#count')}.textContent.trim() === 'Clicked 1 time'`, 'the counter to follow the click');
  check('one click counted', true);

  // Focus the field and select the "World" it starts with, so the typed text replaces it.
  await b.evaluate(`(() => { const e = ${q('#name')}; e.focus(); e.select(); })()`);
  await b.cdp('Input.insertText', { text: 'Ada' });
  await b.until(`${q('#name')}.value === 'Ada'`, 'the field to show what was typed');
  const greeting = await b.evaluate(`${root}.textContent`);
  check('the greeting follows the typed name', greeting.includes('Ada'), greeting);
  await b.shot('browser-used.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

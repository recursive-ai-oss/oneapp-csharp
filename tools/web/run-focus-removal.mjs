// Drives the published FocusRemoval.Browser sample in headless Chrome: focuses an input, hides the block that holds it, and checks that the
// component's blur and focusout handlers (on the input and on the block around it) ran, once each.
//
//   node tools/web/run-focus-removal.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-focus-removal.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 320, height: 160 });
const text = (id) => b.evaluate(`document.getElementById('${id}')?.textContent ?? null`);
const center = (id) => b.evaluate(`(() => { const r = document.getElementById('${id}').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.getElementById('field')`, 'the component to render');
  const [fx, fy] = await center('field');
  await b.click(fx, fy);
  check('the input has focus', await b.evaluate(`document.activeElement.id`) === 'field');
  await b.shot('focus-removal-before.png');
  const [tx, ty] = await center('toggle');
  await b.click(tx, ty);
  await b.sleep(300);
  check('the input is gone', await b.evaluate(`document.getElementById('field')`) === null);
  const log = await text('log');
  console.log('log:', log);
  check('the input blur and focusout and the block focusout ran', log === 'blur;focusout;box-focusout;', log);
  await b.shot('focus-removal-after.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

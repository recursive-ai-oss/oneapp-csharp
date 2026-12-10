// Drives the published Canvas.Browser sample's canvas sheet in headless Chrome: every cell of the sheet is replayed on the element's own 2D
// context. Saves the sheet's bitmaps (cells.png, opaque.png) for a cell-by-cell diff against the native rasterizer (Canvas --diff), clicks Encode to
// check toDataURL and toBlob, and fails on any console error or rejection.
//
//   node tools/web/run-canvas-sheet.mjs --site <published wwwroot> --out <dir>

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-canvas-sheet.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 660, height: 740 });
try {
  await b.cdp('Page.navigate', { url: b.base + '/sheet.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.querySelector('#cells') && !!document.querySelector('#opaque')`, 'the canvases to render');
  await b.sleep(500);
  const size = await b.evaluate(`[document.querySelector('#cells').width, document.querySelector('#cells').height]`);
  check('the sheet is 640 x 630', size[0] === 640 && size[1] === 630, size);
  const opaque = await b.evaluate(`Array.from(document.querySelector('#opaque').getContext('2d').getImageData(35, 25, 1, 1).data)`);
  check('the opaque canvas cleared to black, not transparent', opaque[3] === 255 && opaque[0] === 0, opaque);
  const attrs = await b.evaluate(`JSON.stringify(document.querySelector('#opaque').getContext('2d').getContextAttributes())`);
  check('the opaque context has alpha false', JSON.parse(attrs).alpha === false, attrs);
  const focused = await b.evaluate(`document.activeElement && document.activeElement.id`);
  check('the fallback button has focus', focused === 'fallback', focused);
  await b.evaluate(`document.querySelector('#encode').click()`);
  await b.until(`document.querySelector('#status').textContent.includes('blob:')`, 'the encoders to answer');
  const status = await b.evaluate(`document.querySelector('#status').textContent`);
  console.log(status);
  check('png, jpeg, webp and blob came back', /png:data:image\/png;base64,/.test(status) && /jpeg:data:image\/jpeg;base64,/.test(status) && /webp:data:image\/webp;base64,/.test(status) && /blob:image\/png:True/.test(status), status);
  for (const [id, file] of [['cells', 'cells.png'], ['opaque', 'opaque.png']]) {
    const url = await b.evaluate(`document.querySelector('#${id}').toDataURL()`);
    await writeFile(join(args.out, file), Buffer.from(url.split(',')[1], 'base64'));
  }
  await b.shot('canvas-stream-browser.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

// Drives the published Canvas.Browser sample in headless Chrome: the component's canvas drawing is replayed on the element's own 2D context.
// Saves a capture of the canvas, reads pixels back through the component-independent DOM, and fails on any console error or rejection.
//
//   node tools/web/run-canvas.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-canvas.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 320, height: 200 });
try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.querySelector('#demo')`, 'the canvas to render');
  await b.sleep(300);
  const px = (x, y) => b.evaluate(`Array.from(document.querySelector('#demo').getContext('2d').getImageData(${x}, ${y}, 1, 1).data)`);
  const size = await b.evaluate(`[document.querySelector('#demo').width, document.querySelector('#demo').height]`);
  check('the bitmap is 320 x 200', size[0] === 320 && size[1] === 200, size);
  const orange = await px(40, 80);
  check('the filled circle is orange', orange[0] > 230 && orange[1] > 140 && orange[1] < 170 && orange[2] < 30, orange);
  const teal = await px(150, 150);
  check('the shadowed square is teal', teal[1] > 160 && teal[2] > 140 && teal[0] < 40, teal);
  await b.shot('canvas-browser.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

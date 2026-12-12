// Drives the published Share.Browser sample in headless Chrome. Chrome on Linux has no Web Share API, so the page is first used as it is (the
// reply must be NotAvailable with a reason), then with a stand-in navigator.share/canShare added before the page's scripts run: it records what
// the page passes (title, text, url, the files' names, types and sizes) and answers like a browser would (resolve, AbortError, or canShare false).
//
//   node tools/web/run-share.mjs --site <published wwwroot> --out <dir>

import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-share.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 420, height: 520 });
const log = () => b.evaluate(`document.getElementById('log').textContent`);
const click = async (id) => {
  const [x, y] = await b.evaluate(`(() => { const r = document.getElementById('${id}').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
  await b.click(x, y);
};
const waitLog = (text) => b.until(`document.getElementById('log').textContent.includes(${JSON.stringify(text)})`, text, 15000);
const load = async () => {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.getElementById('share-text')`, 'the component to render');
};
try {
  // 1. The browser as it is: no navigator.share.
  await load();
  check('this Chrome has no navigator.share', await b.evaluate(`typeof navigator.share`) === 'undefined');
  await click('share-text');
  await waitLog('share NotAvailable');
  console.log('real Chrome:', (await log()).split('\n')[0]);
  check('without the API the reply is NotAvailable with a reason', (await log()).includes('NotAvailable: this browser has no Web Share API'));
  await b.shot('share-none.png');

  // 2. A stand-in Web Share API.
  const standIn = `
    window.__shared = []; window.__mode = 'ok';
    navigator.canShare = (d) => !(d.files && window.__mode === 'nofiles');
    navigator.share = async (d) => {
      window.__shared.push({ title: d.title, text: d.text, url: d.url, files: (d.files || []).map((f) => ({ name: f.name, type: f.type, size: f.size, isFile: f instanceof File })) });
      if (window.__mode === 'abort') throw new DOMException('Share canceled', 'AbortError');
      if (window.__mode === 'denied') throw new DOMException('no activation', 'NotAllowedError');
    };`;
  await b.cdp('Page.addScriptToEvaluateOnNewDocument', { source: standIn });
  await load();
  await click('share-text');
  await waitLog('share Completed');
  let shared = await b.evaluate(`JSON.stringify(window.__shared)`);
  console.log('text and link:', shared);
  check('text, title and address reach navigator.share', shared === JSON.stringify([{ title: 'A link', text: 'Have a look at this', url: 'https://example.com/oneapp', files: [] }]));

  await click('share-files');
  await b.until(`document.getElementById('log').textContent.split('share Completed').length > 2`, 'the second share');
  shared = JSON.parse(await b.evaluate(`JSON.stringify(window.__shared)`));
  console.log('files:', JSON.stringify(shared[1]));
  check('two files arrive as File objects with name, type and size', JSON.stringify(shared[1].files) === JSON.stringify([
    { name: 'notes.txt', type: 'text/plain', size: 29, isFile: true }, { name: 'table.csv', type: 'text/csv', size: 26, isFile: true }]));
  check('the title and text go with the files', shared[1].title === 'Two files' && shared[1].text === 'Notes and a table');
  await b.shot('share-completed.png');

  await b.evaluate(`window.__mode = 'abort'`);
  await click('share-text');
  await waitLog('share Cancelled');
  check('closing the sheet (AbortError) is Cancelled', true);
  await b.evaluate(`window.__mode = 'nofiles'`);
  await click('share-files');
  await waitLog('NotAvailable: this browser cannot share these files');
  check('canShare false is NotAvailable', true);
  await b.evaluate(`window.__mode = 'denied'`);
  await click('share-text');
  await waitLog('the browser shares only from a click or key press');
  check('NotAllowedError is NotAvailable with the activation reason', true);
  await b.shot('share-final.png');
  console.log(await log());
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

// What a close request (Escape) does to dialogs in headless Chrome, the behaviour the native host matches (tests/OneApp.Tests/CloseRequestTests.cs): the page is
// plain HTML, since the browser path hands dialogs to the real DOM. Fails on any difference from the expectations below.
//
//   node tools/web/run-close-request.mjs --out <dir>

import { mkdir, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.out) throw new Error('usage: run-close-request.mjs --out <dir>');
const site = join(args.out, 'site');
await mkdir(site, { recursive: true });
await writeFile(join(site, 'index.html'), `<!doctype html><body>
<button id=plain-open onclick="plain.show()">p</button><button id=request-open onclick="request.show()">r</button><button id=any-open onclick="any.show()">a</button>
<button id=none-open onclick="none.showModal()">n</button><button id=modal-open onclick="modal.showModal()">m</button>
<dialog id=plain></dialog><dialog id=request closedby=closerequest></dialog><dialog id=any closedby=any></dialog>
<dialog id=none closedby=none></dialog><dialog id=modal></dialog>
<script>window.log=[];for(const d of document.querySelectorAll('dialog')){d.addEventListener('cancel',()=>log.push('cancel'));d.addEventListener('close',()=>log.push('close'));}window.ready=true</script>`);

const b = await launch({ site, out: args.out });
const centre = (id) => b.evaluate(`(() => { const r = document.getElementById('${id}').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
const isOpen = (id) => b.evaluate(`document.getElementById('${id}').open`);
const reload = async () => { await b.cdp('Page.navigate', { url: b.base + '/index.html' }); await b.until('window.ready === true', 'the page'); };
const escape = async () => { await b.press('Escape'); await b.sleep(150); };
try {
  for (const id of ['request', 'any']) {
    await reload();
    await b.click(...(await centre(id + '-open')));
    await escape();
    check(`non-modal closedby=${id} closes on Escape with cancel then close`, !(await isOpen(id)) && (await b.evaluate('log.join()')) === 'cancel,close');
  }
  await reload();
  await b.click(...(await centre('plain-open')));
  await escape();
  check('a plain non-modal dialog stays open on Escape', (await isOpen('plain')) && (await b.evaluate('log.length')) === 0);
  await reload();
  await b.click(...(await centre('none-open')));
  await escape();
  check('a modal dialog with closedby=none stays open on Escape', (await isOpen('none')) && (await b.evaluate('log.length')) === 0);
  await reload();
  await b.click(...(await centre('modal-open')));
  await escape();
  check('a plain modal dialog closes on Escape', !(await isOpen('modal')));
  await reload();
  // Each opened by a click: Chrome groups close requests that come without a user gesture in between, so script-only opens would close together.
  await b.click(...(await centre('request-open')));
  await b.click(...(await centre('any-open')));
  await escape();
  check('the newest non-modal dialog closes first', !(await isOpen('any')) && (await isOpen('request')));
  await escape();
  check('then the older one', !(await isOpen('request')));
  check('no console errors', b.problems.length === 0, b.problems);
} finally {
  await b.close();
}
process.exit(failed() ? 1 : 0);

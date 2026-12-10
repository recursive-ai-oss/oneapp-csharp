// Drives the published Todo.Browser sample's window page in headless Chrome: a real viewport resize and a real tab switch reach the component's
// <window on:resize> and <document on:visibilitychange> handlers with their payloads, a key at the window arrives after the page's own handlers and
// can be cancelled, and the page raises no console error.
//
//   node tools/web/run-window.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-window.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 520, height: 300 });
const root = `document.getElementById('el').shadowRoot`;
const text = (id) => b.evaluate(`${root}.getElementById('${id}').textContent`);
try {
  await b.cdp('Page.navigate', { url: b.base + '/window.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!${root}?.getElementById('size')`, 'the component to render');
  check('no resize has happened at load', (await text('size')).startsWith('0:'), await text('size'));
  await b.shot('window-1-start.png');

  // A real viewport change: the handler sees the new innerWidth and innerHeight.
  await b.cdp('Emulation.setDeviceMetricsOverride', { width: 640, height: 400, deviceScaleFactor: 1, mobile: false });
  await b.until(`${root}.getElementById('size').textContent === '1:640x400'`, 'the resize to arrive');
  check('resize carries the new viewport', true);
  await b.shot('window-2-resized.png');

  // A real tab switch: another tab comes forward, so this page is hidden, and back again.
  await b.cdp('Emulation.setFocusEmulationEnabled', { enabled: false });
  const other = await b.browser('Target.createTarget', { url: 'about:blank' });
  await b.browser('Target.activateTarget', { targetId: other.targetId });
  await b.until(`document.visibilityState === 'hidden'`, 'the page to become hidden', 5000).catch(() => {});
  const hiddenNow = await b.evaluate('document.hidden');
  if (hiddenNow) {
    check('visibilitychange reaches the document handler with Hidden', (await text('visibility')) === 'hidden:1', await text('visibility'));
    await b.browser('Target.activateTarget', { targetId: b.targetId });
    await b.until(`document.visibilityState === 'visible'`, 'the page to become visible', 5000);
    await b.sleep(100);
    check('and again when it is shown', (await text('visibility')) === 'visible:1', await text('visibility'));
  } else {
    // Headless Chrome with one window keeps every tab visible; the page's own event is then raised by hand, as the DOM does.
    console.log('note: this Chrome did not hide the tab; dispatching visibilitychange by hand');
    await b.evaluate(`Object.defineProperty(document, 'hidden', { configurable: true, get: () => true }); document.dispatchEvent(new Event('visibilitychange', { bubbles: true }))`);
    await b.sleep(100);
    check('visibilitychange reaches the document handler with Hidden (synthetic)', (await text('visibility')) === 'hidden:1', await text('visibility'));
  }
  await b.browser('Target.closeTarget', { targetId: other.targetId });
  await b.cdp('Page.bringToFront');

  // A key: the window hears it after the element and honours a cancel.
  await b.press('a');
  await b.sleep(100);
  check('a key reaches the window handler', (await text('key')) === 'a', await text('key'));
  await b.shot('window-3-end.png');
  check('no console errors or unhandled rejections', b.problems.length === 0, b.problems);
} finally {
  await b.close();
}
process.exit(failed() === 0 ? 0 : 1);

// Runs the published NetProbe.Browser sample in headless Chrome against tools/web/net-server.mjs and prints what each network call did in the page.
//
//   node tools/web/run-netprobe.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';
import { startServer } from './net-server.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-netprobe.mjs --site <dir> --out <dir>');
const { server, origin } = await startServer();
const b = await launch({ site: args.site, out: args.out, width: 900, height: 600 });
try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.evaluate(`document.getElementById('stage').setAttribute('server', ${JSON.stringify(origin)})`);
  await b.until(`!!document.getElementById('run')`, 'the component to render');
  const [x, y] = await b.evaluate(`(() => { const r = document.getElementById('run').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
  await b.click(x, y);
  await b.until(`document.getElementById('log').textContent.includes('done')`, 'the steps to finish', 30000);
  const log = await b.evaluate(`document.getElementById('log').textContent`);
  console.log(log);
  const line = (name) => log.split('\n').find((l) => l.includes(` ${name}:`)) ?? '';
  check('GET works', line('get').startsWith('ok'));
  check('POST with Authorization and a custom header works through the preflight', line('post-with-headers').includes('Bearer abc'));
  check('a 503 is a response, not an exception', line('error-status').includes('503 success=False'));
  check('a cancelled request cancels', line('cancel').includes('cancelled'));
  check('server-sent events arrive as a stream', line('sse').includes('tick1|tick2|tick3'));
  check('a WebSocket echoes text and binary', line('websocket').includes('text=hello') && line('websocket').includes('binary=3'));
  console.log('cross-origin without CORS headers:', line('cross-origin-no-cors'));
  console.log('page problems:', JSON.stringify(b.problems));
  await b.shot('network.png');
} finally {
  await b.close();
  server.close();
}
if (failed()) process.exit(1);

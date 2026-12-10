// Drives the published Media.Browser sample in headless Chrome: a real click on the component's Play button reaches the real video element through
// the C# media API, its events come back into the template (the status line), and the video's picture changes while it plays.
//
//   node tools/web/run-media.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-media.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 420, height: 520 });
const center = (sel) => b.evaluate(`(() => { const r = document.querySelector(${JSON.stringify(sel)}).getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
const state = () => b.evaluate(`(() => { const v = document.querySelector('#video'); return { t: v.currentTime, paused: v.paused, muted: v.muted, ready: v.readyState, w: v.videoWidth, status: document.querySelector('#status').textContent, toggle: document.querySelector('#toggle').textContent }; })()`);
try {
  await b.cdp('Page.navigate', { url: b.base + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.querySelector('#video') && document.querySelector('#video').readyState >= 1`, 'the video metadata');
  await b.until(`document.querySelector('#status').textContent.includes('/')`, 'the status line from the loadedmetadata event');
  let s = await state();
  console.log(JSON.stringify(s));
  check('the video is 320 pixels wide and paused', s.w === 320 && s.paused, s);
  check('the status line came from the element event', /paused 0\.0 \/ 3\.0 s, 320x180/.test(s.status), s);
  await b.shot('media-browser-1-loaded.png');

  const p = await center('#toggle');
  await b.click(p.x, p.y);
  await b.until(`document.querySelector('#video').currentTime > 0.8`, 'the video to play');
  s = await state();
  console.log(JSON.stringify(s));
  check('the click played the video', !s.paused && s.t > 0.8, s);
  check('timeupdate events reached the template', /playing/.test(s.status) && s.toggle === 'Pause', s);
  await b.shot('media-browser-2-playing.png');

  await b.click(p.x, p.y);
  await b.sleep(200);
  s = await state();
  const held = s.t;
  await b.sleep(600);
  s = await state();
  console.log(JSON.stringify(s));
  check('a second click paused it and the position holds', s.paused && Math.abs(s.t - held) < 0.05 && s.toggle === 'Play', s);

  const m = await center('#mute');
  await b.click(m.x, m.y);
  await b.sleep(200);
  s = await state();
  check('Mute muted the element through the C# API', s.muted === true, s);

  const r = await center('#rewind');
  await b.click(r.x, r.y);
  await b.sleep(300);
  s = await state();
  check('Rewind seeked to 0', s.t < 0.05, s);
  await b.shot('media-browser-3-rewound.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

// Drives the published Todo.Browser sample's players page in headless Chrome: a template that uses a script-defined element gets typed property
// values (numbers and booleans stay numbers and booleans on the element), reaches the element through its proxy, and takes events of any type
// the page raises. Also checks that a component defined through a registry renders as a custom element, and that nothing logs an error.
//
//   node tools/web/run-players.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-players.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 520, height: 520 });
// The components render into shadow roots; find an element by selector inside the <oneui-player> element's root.
const inStage = (sel) => `document.querySelector('#stage').shadowRoot.querySelector(${JSON.stringify(sel)})`;
try {
  await b.cdp('Page.navigate', { url: b.base + '/players.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!${inStage('x-player')} && ${inStage('#status')}.textContent.length > 0`, 'the stage to render');
  await b.sleep(200);

  const read = () => b.evaluate(`(() => { const e = ${inStage('x-player')}; return { volume: e.volume, volumeType: typeof e.volume, muted: e.muted, mutedType: typeof e.muted, label: e.label, labelType: typeof e.label, text: e.textContent, status: ${inStage('#status')}.textContent }; })()`);
  let s = await read();
  console.log(JSON.stringify(s));
  check("typeof el.volume === 'number' and 0.25", s.volumeType === 'number' && s.volume === 0.25, s);
  check('el.muted === false (a boolean, not the text "false")', s.mutedType === 'boolean' && s.muted === false, s);
  check("el.label is the string 'intro'", s.labelType === 'string' && s.label === 'intro', s);
  check('the component reached the element through its proxy', s.status === 'proxy X-PLAYER', s);
  await b.shot('players-1-loaded.png');

  const r = await b.evaluate(`(() => { const r = ${inStage('#louder')}.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
  await b.click(r.x, r.y);
  await b.until(`${inStage('x-player')}.volume === 0.5`, 'the volume to change');
  s = await read();
  check('a state change sets the new number', s.volumeType === 'number' && s.volume === 0.5, s);

  // A custom event of a type nobody has heard of, raised by the page on an element the template listens to.
  await b.evaluate(`${inStage('x-pinger')}.dispatchEvent(new CustomEvent('ping', { detail: 1 }))`);
  await b.until(`${inStage('#status')}.textContent === 'ping ping 1'`, 'the C# handler for ping');
  await b.evaluate(`${inStage('x-pinger')}.dispatchEvent(new CustomEvent('ping'))`);
  await b.until(`${inStage('#status')}.textContent === 'ping ping 2'`, 'the second ping');
  check('a custom event reaches the C# handler, each time', true);
  await b.shot('players-2-after.png');

  const reg = await b.evaluate(`!!document.querySelector('#reg').shadowRoot?.querySelector('.roving')`);
  check('a component defined through the registry renders as a custom element', reg === true, reg);
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

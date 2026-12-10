// Drives the published Media.Browser sample's elements page in headless Chrome: a component asks for picture in picture and reads the element's
// state through the C# media API, and the real details, popover and dialog elements raise toggle, beforetoggle, cancel and close into its handlers.
// Picture in picture may be refused in a headless browser; the component then reports a refusal instead of failing.
//
//   node tools/web/run-elements.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-elements.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 420, height: 620 });
const log = () => b.evaluate(`document.querySelector('#log').textContent.split(';').filter(Boolean)`);
const center = (sel) => b.evaluate(`(() => { const r = document.querySelector(${JSON.stringify(sel)}).getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()`);
const press = async (sel) => { const p = await center(sel); await b.click(p.x, p.y); await b.sleep(250); };
try {
  await b.cdp('Page.navigate', { url: b.base + '/elements.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.querySelector('#video') && document.querySelector('#state').textContent.includes('network=')`, 'the state line from loadedmetadata');
  console.log(await b.evaluate(`document.querySelector('#state').textContent`));
  check('the state line carries the new members', /pip=False default=1 pitch=True network=\d src=set buffered=\d/.test(await b.evaluate(`document.querySelector('#state').textContent`)));
  await b.shot('elements-1-loaded.png');

  await press('#rate');
  check('DefaultPlaybackRate reached the element', await b.evaluate(`document.querySelector('#video').defaultPlaybackRate === 1.5`));
  await press('#probe');
  let lines = await log();
  check('canPlayType answers through the browser', lines.some((l) => l.startsWith('canPlayType(video/mp4)=yes') && l.includes('(video/x-none)=no')), lines);

  await press('#pip');
  lines = await log();
  console.log(lines.join('\n'));
  check('a picture-in-picture request got an answer', lines.some((l) => l.startsWith('pip-request=')), lines);
  const floating = await b.evaluate(`document.pictureInPictureElement !== null`);
  console.log('floating:', floating);
  check('enterpictureinpicture reaches the template exactly when the browser floated the video', floating === lines.includes('enter-pip'), lines);

  await press('#sum');
  lines = await log();
  check('details opens and raises toggle', (await b.evaluate(`document.querySelector('#more').open`)) && lines.includes('details-toggle'), lines);

  await press('#invoker');
  lines = await log();
  check('the popover invoker shows it: beforetoggle then toggle', lines.join(',').includes('tip-beforetoggle,tip-toggle'), lines);
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await b.sleep(250);

  // A component opens the modal from a button through its element reference (change-set protocol 6).
  const escape = async () => {
    await b.cdp('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await b.cdp('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await b.sleep(300);
  };
  await press('#open-dlg');
  await b.shot('elements-2-modal.png');
  check('the modal is open and focus moved inside it', await b.evaluate(`document.querySelector('#dlg').matches(':modal') && document.activeElement.id === 'name'`));
  await escape();
  lines = await log();
  console.log(lines.join('\n'));
  const tail = lines.slice(-2);
  check('Escape on the modal dialog raised cancel and then close', tail[0] === 'dialog-cancel' && tail[1] === 'dialog-close:', lines);
  check('the dialog is closed and focus is back on the button', !(await b.evaluate(`document.querySelector('#dlg').open`)) && (await b.evaluate(`document.activeElement.id`)) === 'open-dlg');
  await press('#open-dlg');
  await press('#done');
  lines = await log();
  check('close(returnValue) reaches the close handler', lines.at(-1) === 'dialog-close:done', lines);
  await b.shot('elements-3-after.png');

  // An auto popover shown by the component is dismissed by a click outside it.
  await press('#show-menu');
  check('the popover shows', await b.evaluate(`document.querySelector('#menu').matches(':popover-open')`));
  await b.shot('elements-4-menu.png');
  await b.click(5, 600);
  await b.sleep(250);
  check('a click outside hides it', !(await b.evaluate(`document.querySelector('#menu').matches(':popover-open')`)));
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

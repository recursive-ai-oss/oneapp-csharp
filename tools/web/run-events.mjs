// Drives the published Todo.Browser sample's events page in headless Chrome: real pointer, wheel, touch, IME, text, selection and drag input
// through the DevTools protocol, and a paste and a drop carrying a DataTransfer, reach the component's handlers with their fields; what the
// handlers decide (a cancelled beforeinput, a paste taken over, a drop accepted) reaches the real events.
//
//   node tools/web/run-events.mjs --site <published wwwroot> --out <dir> [--files <dir with hello.txt and data.json>]

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-events.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 520, height: 420 });
const root = `document.getElementById('el').shadowRoot`;
const log = () => b.evaluate(`${root}.getElementById('log').textContent.split('\\n').filter(Boolean)`);
const center = (id) => b.evaluate(`(() => { const r = ${root}.getElementById('${id}').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
const has = (lines, prefix) => lines.some((l) => l.startsWith(prefix));
try {
  await b.cdp('Page.navigate', { url: b.base + '/events.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!${root}?.getElementById('field')`, 'the component to render');

  // Text: a cancelled beforeinput, an IME composition.
  let lines;
  const [fx, fy] = await center('field');
  await b.click(fx, fy);
  await b.cdp('Input.insertText', { text: 'x' });
  await b.cdp('Input.insertText', { text: 'y' });
  await b.cdp('Input.imeSetComposition', { text: 'ni', selectionStart: 2, selectionEnd: 2 });
  await b.cdp('Input.imeSetComposition', { text: '你', selectionStart: 1, selectionEnd: 1 });
  await b.cdp('Input.insertText', { text: '你' });
  await b.sleep(150);
  lines = await log();
  const value = await b.evaluate(`${root}.getElementById('field').value`);
  check('beforeinput for x was cancelled: the field has no x', !value.includes('x') && value.includes('y'), value);
  check('beforeinput names its inputType', has(lines, 'beforeinput:insertText:y'), lines);
  check('composition events carry the text', has(lines, 'compositionstart') && lines.includes('compositionupdate:你'), lines);
  check('a composing beforeinput says so', lines.some((l) => l.includes('composing=True')), lines);

  // Pointer: a real mouse press and click, three clicks for detail 3.
  const [bx, by] = await center('box');
  await b.mouse('mouseMoved', bx, by);
  for (let n = 1; n <= 3; n++) {
    await b.mouse('mousePressed', bx, by, { button: 'left', buttons: 1, clickCount: n });
    await b.mouse('mouseReleased', bx, by, { button: 'left', clickCount: n });
  }
  // A pen contact with its pressure.
  await b.mouse('mousePressed', bx, by, { button: 'left', buttons: 1, clickCount: 1, pointerType: 'pen', force: 0.8 });
  await b.mouse('mouseReleased', bx, by, { button: 'left', clickCount: 1, pointerType: 'pen' });
  await b.sleep(150);
  lines = await log();
  console.log(lines.join('\n'));
  check('pointerdown says mouse with buttons 1', lines.some((l) => l.startsWith('pointerdown:mouse:') && l.includes(':buttons=1:')), lines);
  check('click detail reaches 3', has(lines, 'click:detail=3'), lines);
  check('a pen pointer says pen with its pressure', lines.some((l) => l.startsWith('pointerdown:pen:p=0.8')), lines);
  // Touch.
  const [tx, ty] = await center('touch');
  await b.cdp('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
  await b.sleep(100);
  await b.cdp('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: tx, y: ty, id: 1 }] });
  await b.cdp('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await b.sleep(100);
  lines = await log();
  check('touchstart carries one touch', has(lines, 'touchstart:touches=1:changed=1'), lines);

  // Wheel with Shift (CDP modifier 8) and with Ctrl (2).
  await b.mouse('mouseWheel', bx, by, { deltaX: 0, deltaY: 120, modifiers: 8 });
  await b.mouse('mouseWheel', bx, by, { deltaX: 0, deltaY: 120, modifiers: 2 });
  await b.sleep(150);
  lines = await log();
  check('wheel carries Shift and Ctrl', has(lines, 'wheel:ctrl=False:shift=True') && has(lines, 'wheel:ctrl=True:shift=False'), lines);
  const scrolled = await b.evaluate(`${root}.getElementById('box').scrollLeft`);
  check('Shift+wheel scrolled the box sideways (Chrome)', scrolled > 0, scrolled);

  // Paste and drop with a DataTransfer (a script-made event: Chrome has no protocol call that pastes real clipboard data with files).
  await b.evaluate(`(() => {
    const f = ${root}.getElementById('field');
    const dt = new DataTransfer();
    dt.setData('text/plain', '  hello  ');
    dt.items.add(new File(['abc'], 'a.txt', { type: 'text/plain' }));
    f.dispatchEvent(new ClipboardEvent('paste', { clipboardData: dt, bubbles: true, cancelable: true, composed: true }));
  })()`);
  await b.sleep(100);
  lines = await log();
  check('paste carries the clipboard text and its file, and the handler took it over', has(lines, 'paste:HELLO:files=1'), lines);

  // A real drag of a draggable element onto the target, with the drop carrying the data dragstart set.
  await b.cdp('Input.setInterceptDrags', { enabled: true });
  const [sx, sy] = await center('src');
  const [dx, dy] = await center('dst');
  let data = null;
  b.onEvent((m) => { if (m.method === 'Input.dragIntercepted') data = m.params.data; });
  await b.mouse('mousePressed', sx, sy, { button: 'left', buttons: 1, clickCount: 1 });
  for (let i = 1; i <= 8; i++) await b.mouse('mouseMoved', sx + (dx - sx) * i / 8, sy + (dy - sy) * i / 8, { button: 'left', buttons: 1 });
  for (let i = 0; i < 100 && !data; i++) await b.sleep(20);
  check('the drag started and Chrome handed over its data', data !== null && data.items?.some((i) => i.data === 'payload'), data);
  if (data) {
    await b.cdp('Input.dispatchDragEvent', { type: 'dragEnter', x: dx, y: dy, data });
    await b.cdp('Input.dispatchDragEvent', { type: 'dragOver', x: dx, y: dy, data });
    await b.cdp('Input.dispatchDragEvent', { type: 'drop', x: dx, y: dy, data });
  }
  await b.mouse('mouseReleased', dx, dy, { button: 'left', clickCount: 1 });
  await b.sleep(150);
  lines = await log();
  check('dragstart ran and the drop saw the data', has(lines, 'dragstart') && has(lines, 'drop:payload'), lines);

  // Real files dropped from outside the page: Chrome's drag protocol with file paths. The drop's handler reads each file's content in C#.
  if (args.files) {
    const dir = args.files;
    const dropData = { items: [], files: [`${dir}/hello.txt`, `${dir}/data.json`], dragOperationsMask: 1 };
    const [fx2, fy2] = await center('files');
    await b.cdp('Input.dispatchDragEvent', { type: 'dragEnter', x: fx2, y: fy2, data: dropData });
    await b.cdp('Input.dispatchDragEvent', { type: 'dragOver', x: fx2, y: fy2, data: dropData });
    await b.cdp('Input.dispatchDragEvent', { type: 'dragOver', x: fx2 + 1, y: fy2, data: dropData });
    await b.cdp('Input.dispatchDragEvent', { type: 'drop', x: fx2, y: fy2, data: dropData });
    for (let i = 0; i < 100 && !(await log()).some((l) => l.startsWith('file:data.json')); i++) await b.sleep(50);
    lines = await log();
    console.log(lines.filter((l) => l.startsWith('file')).join('\n'));
    check('dragover sees the Files type before the drop', lines.some((l) => l.startsWith('filesover:types=') && l.includes('Files')), lines);
    check('the drop reads the text file in C#', has(lines, 'file:hello.txt:text/plain:11:hello world'), lines);
    check('the drop reads the second file in C#', has(lines, 'file:data.json:application/json:'), lines);
  }

  // Selection: a triple click selects the paragraph, and the document announces it.
  const [px, py] = await center('text');
  await b.mouse('mousePressed', px, py, { button: 'left', buttons: 1, clickCount: 3 });
  await b.mouse('mouseReleased', px, py, { button: 'left', clickCount: 3 });
  await b.sleep(250);
  lines = await log();
  check('selectionchange reaches the component', has(lines, 'selectionchange'), lines);

  await b.shot('events.png');
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

// Drives the published Kit.Browser sample's <oneui-styled> element in headless Chrome the way a person would: the field takes a click and typing
// (capped by its forwarded maxlength), and the dark theme fills the whole document. Saves captures and fails on any console error or exception.
//
//   node tools/web/run-styled.mjs --site <published wwwroot> --out <dir>

import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-styled.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 640, height: 520 });
try {
  for (const theme of ['light', 'dark']) {
    await b.cdp('Page.navigate', { url: `${b.base}/styled.html${theme === 'dark' ? '?dark' : ''}` });
    await b.until('window.ready === true', 'the page to boot');
    await b.until("!!document.querySelector('#name')", 'the component to render');
    await b.shot(`browser-${theme}-1.png`);
    const info = await b.evaluate(`(() => { const s = document.querySelector('#save'); const n = document.querySelector('#name');
      return { saveWidth: s.getBoundingClientRect().width, max: n.getAttribute('maxlength'), auto: n.getAttribute('autocomplete'),
        canvas: getComputedStyle(document.documentElement).backgroundColor, scheme: getComputedStyle(document.documentElement).colorScheme,
        role: s.dataset.role, cls: s.className }; })()`);
    check(`${theme}: the button is 220 px wide`, Math.round(info.saveWidth) === 220, info.saveWidth);
    check(`${theme}: maxlength and autocomplete reach the input`, info.max === '8' && info.auto === 'name', JSON.stringify(info));
    check(`${theme}: data-role reaches the button`, info.role === 'primary' && info.cls.includes('wide') && info.cls.includes('btn'), info.cls);
    check(`${theme}: the document takes the theme`, theme === 'dark' ? info.scheme === 'dark' && info.canvas !== 'rgba(0, 0, 0, 0)' && info.canvas !== 'rgb(255, 255, 255)' : info.scheme === 'light', JSON.stringify(info));
    await b.evaluate("document.querySelector('#name').focus()");
    await b.cdp('Input.insertText', { text: 'Ada Lovelace' });
    await b.until("document.querySelector('#name').value.length > 0", 'the field to take the text');
    const echo = await b.evaluate("document.querySelector('#echo').textContent.trim()");
    check(`${theme}: typing follows through bind:value`, /^\d+ \/ 8$/.test(echo), echo);
    await b.shot(`browser-${theme}-2.png`);
  }
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

// Records the computed styles of the typography page's sample text on ui.shadcn.com (heading levels, paragraph, quote, list, lead, large, small, muted, inline code),
// found by their sample text, and a screenshot of the sample's container. Only rendered output is read.
//
//   node tools/web/shadcn-typography.mjs --out <dir>

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch } from './cdp.mjs';

const out = process.argv[process.argv.indexOf('--out') + 1];
if (!out) throw new Error('usage: shadcn-typography.mjs --out <dir>');
const b = await launch({ out, width: 1100, height: 900 });
try {
  await b.cdp('Page.navigate', { url: 'https://ui.shadcn.com/docs/components/base/typography' });
  await b.sleep(5000);
  const props = ['font-size', 'font-weight', 'line-height', 'letter-spacing', 'color', 'margin-top', 'margin-bottom', 'padding', 'border-bottom', 'border-left', 'font-style', 'font-family', 'background-color', 'border-radius', 'text-wrap'];
  const found = await b.evaluate(`(() => {
    const props = ${JSON.stringify(props)};
    const wants = ['The Joke Tax Chronicles', 'Once upon a time', 'The People of the Kingdom', 'The Joke Tax', 'People stopped telling jokes', 'After all', '1st level of puns', 'Are you absolutely sure', 'Email address', 'Enter your email address', 'A modal dialog', '@radix-ui', 'npm', 'King'];
    const out = [];
    for (const w of wants) {
      const el = [...document.querySelectorAll('h1,h2,h3,h4,p,blockquote,li,div,small,code,table,th,td,tr')].filter((e) => e.children.length < 3 && (e.textContent || '').trim().startsWith(w)).sort((a, c) => a.textContent.length - c.textContent.length)[0];
      if (!el) { out.push({ want: w, missing: true }); continue; }
      const cs = getComputedStyle(el); const r = el.getBoundingClientRect();
      out.push({ want: w, tag: el.tagName.toLowerCase(), box: [r.x, r.y + scrollY, r.width, r.height].map(Math.round), css: Object.fromEntries(props.map((p) => [p, cs.getPropertyValue(p)])) });
    }
    return out;
  })()`);
  await writeFile(join(out, 'shadcn-typography.json'), JSON.stringify(found, null, 1));
  console.log(found.map((f) => f.missing ? `${f.want}: MISSING` : `${f.want} <${f.tag}> ${f.css['font-size']}/${f.css['line-height']} w${f.css['font-weight']} ls${f.css['letter-spacing']} mt${f.css['margin-top']}`).join('\n'));
} finally { await b.close(); }

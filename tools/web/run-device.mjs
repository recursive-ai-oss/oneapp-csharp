// Drives the published Device.Browser sample in headless Chrome: a position (with the Geolocation override), a watch that follows new positions,
// a refused permission, the camera input (a file chosen for the capture input), and "confirm it's you" through a virtual platform authenticator
// that verifies the user and then does not.
//
//   node tools/web/run-device.mjs --site <published wwwroot> --out <dir>

import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { launch, check, failed } from './cdp.mjs';

const args = Object.fromEntries(process.argv.slice(2).reduce((a, v, i, all) => (v.startsWith('--') ? [...a, [v.slice(2), all[i + 1]]] : a), []));
if (!args.site || !args.out) throw new Error('usage: run-device.mjs --site <dir> --out <dir>');
const b = await launch({ site: args.site, out: args.out, width: 420, height: 520 });
// WebAuthn refuses an IP address as the relying party, so the page is opened as localhost, which browsers also treat as secure.
const origin = b.base.replace('127.0.0.1', 'localhost');
const log = () => b.evaluate(`document.getElementById('log').textContent`);
const click = async (id) => {
  const [x, y] = await b.evaluate(`(() => { const r = document.getElementById('${id}').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
  await b.click(x, y);
};
const waitLog = async (text, what) => {
  try { await b.until(`document.getElementById('log').textContent.includes(${JSON.stringify(text)})`, what ?? text, 15000); } catch (e) {
    console.log('log was:', JSON.stringify(await log()), 'problems:', b.problems);
    throw e;
  }
};
try {
  await b.cdp('Page.navigate', { url: origin + '/index.html' });
  await b.until('window.ready === true', 'the page to boot');
  await b.until(`!!document.getElementById('position')`, 'the component to render');

  // Position: refused first (no grant), then allowed with an overridden location.
  await b.browser('Browser.setPermission', { permission: { name: 'geolocation' }, setting: 'denied', origin });
  await click('position');
  await waitLog('position error PermissionDenied', 'a refused permission to be reported as code 1');
  check('a refused permission is PermissionDenied (code 1)', (await log()).includes('position error PermissionDenied'));

  await b.browser('Browser.setPermission', { permission: { name: 'geolocation' }, setting: 'granted', origin });
  await b.cdp('Emulation.setGeolocationOverride', { latitude: 52.521, longitude: 13.406, accuracy: 5 });
  await click('position');
  await waitLog('position lat=52.521 lon=13.406 acc=5');
  check('a position with the overridden fix', true);

  // Watch: follows a new override.
  await click('watch');
  await waitLog('watch started');
  await b.cdp('Emulation.setGeolocationOverride', { latitude: 48.8566, longitude: 2.3522, accuracy: 10 });
  await waitLog('watch position lat=48.8566 lon=2.3522 acc=10', 'the watch to follow the new location');
  check('the watch followed the new location', true);
  await click('watch');
  await waitLog('watch stopped');
  await b.cdp('Emulation.setGeolocationOverride', { latitude: 1, longitude: 2, accuracy: 3 });
  await b.sleep(800);
  check('a stopped watch is quiet', !(await log()).includes('lat=1 '));

  // Camera: the capture input opens a chooser; answer it with a file.
  const jpg = join(args.out, 'shot.jpg');
  await writeFile(jpg, Buffer.from([0xff, 0xd8, 0xff, 0xe0, 0, 16, 0x4a, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xff, 0xd9]));
  await b.cdp('Page.setInterceptFileChooserDialog', { enabled: true });
  b.onEvent(async (m) => {
    if (m.method === 'Page.fileChooserOpened') await b.cdp('DOM.setFileInputFiles', { files: [jpg], backendNodeId: m.params.backendNodeId });
  });
  await click('photo');
  await waitLog('capture shot.jpg length=22 type=image/jpeg head=FFD8FFE0', 'the captured file');
  check('the capture came back with name, size, type and bytes', true);
  await b.shot('device-after-capture.png');

  // Presence: a virtual authenticator that verifies the user.
  await b.cdp('WebAuthn.enable');
  const { authenticatorId } = await b.cdp('WebAuthn.addVirtualAuthenticator', { options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true } });
  await click('confirm');
  await waitLog('confirm Success', 'a verified user');
  check('a verified user is Success', (await log()).includes('can Success'));
  await b.cdp('WebAuthn.setUserVerified', { authenticatorId, isUserVerified: false });
  await click('confirm');
  await b.until(`document.getElementById('log').textContent.split('confirm Cancelled').length > 1`, 'a failed verification');
  check('a failed verification is Cancelled', true);
  await b.shot('device-final.png');
  console.log((await log()));
  check('no console error or unhandled rejection', b.problems.length === 0, b.problems);
} finally { await b.close(); }
if (failed()) process.exit(1);

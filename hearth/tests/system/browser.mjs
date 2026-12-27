// The whole chain on Windows, in Chromium: the real extension, the real tracker as its host, and the running tracker
// counting the site that's open, then covering it once its time is up.
//   node tests/system/browser.mjs <folder with Hearth.Tracker.exe> <Hearth.Tests.dll>
import { chromium } from 'playwright';
import { createServer } from 'node:http';
import { execFileSync, spawn } from 'node:child_process';
import { mkdtempSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { tmpdir } from 'node:os';

const [programs, tests] = process.argv.slice(2).map(p => resolve(p));
const tracker = join(programs, 'Hearth.Tracker.exe');
const db = join(process.env.LOCALAPPDATA, 'Hearth', 'usage.db');
const HOST = 'com.siammohammad10.hearth';
const wait = ms => new Promise(r => setTimeout(r, ms));
const dump = () => execFileSync('dotnet', [tests, '--dump', db], { encoding: 'utf8' });

// The running tracker registers itself for Chrome and Edge. Chromium looks under its own name.
spawn(tracker, [], { detached: true, stdio: 'ignore' }).unref();
await wait(3000);
execFileSync('reg', ['add', `HKCU\\Software\\Chromium\\NativeMessagingHosts\\${HOST}`, '/ve', '/t', 'REG_SZ', '/f', '/d', join(process.env.LOCALAPPDATA, 'Hearth', `${HOST}.json`)]);

const server = createServer((q, r) => { r.setHeader('content-type', 'text/html'); r.end('<title>Videos</title><h1>A test site</h1>'); });
await new Promise(r => server.listen(0, '127.0.0.1', r));
const site = `http://videos.test:${server.address().port}/`;
const extension = resolve('extension');
const ctx = await chromium.launchPersistentContext(mkdtempSync(join(tmpdir(), 'hearth-')), {
  headless: false, viewport: null, channel: 'chromium',
  args: [`--disable-extensions-except=${extension}`, `--load-extension=${extension}`, '--host-resolver-rules=MAP *.test 127.0.0.1', '--start-maximized'],
});
let ok = false;
try {
  const page = ctx.pages()[0] ?? await ctx.newPage();
  await page.goto(site);
  await page.bringToFront();
  await wait(45000); // the tracker saves every 30 seconds
  const seconds = Number((dump().split(/\r?\n/).find(l => l.startsWith('app|site:videos.test|')) || '||0').split('|')[2]);
  if (seconds < 5) throw new Error(`the site was counted for ${seconds} s\n${dump()}`);
  console.log(`SYS ok    the site in Chromium was counted: ${seconds} s so far`);
  execFileSync('dotnet', [tests, '--timer', db, 'site:videos.test', '1', '60']);
  for (let i = 0; i < 60 && !page.url().startsWith('chrome-extension://'); i++) await wait(250);
  if (!page.url().startsWith('chrome-extension://')) throw new Error('its tab was not covered');
  console.log('SYS ok    and its tab was covered once its time was up');
  ok = true;
} catch (e) {
  console.log(`SYS FAIL  the extension with the real tracker on Windows: ${e.message}`);
}
await ctx.close().catch(() => {});
server.close();
execFileSync(tracker, ['--quit']);
process.exit(ok ? 0 : 1);

// End-to-end test of the browser extension with its native host, in Chromium.
// The host is the test program (it runs the same NativeHost code as the tracker), so this runs on Linux too.
//
//   dotnet build tests/Hearth.Tests -c Release
//   node tests/extension/e2e.mjs
import { createRequire } from 'node:module';
import { mkdtempSync, writeFileSync, mkdirSync, chmodSync, existsSync, readdirSync } from 'node:fs';
import { tmpdir, homedir } from 'node:os';
import { join, resolve, dirname } from 'node:path';
import { createServer } from 'node:http';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '..', '..');
const extension = join(root, 'extension');
const ID = 'kpghpjoigdhnhclnkjgomobmikopcgil';
const HOST = 'com.siammohammad10.hearth';

function findDll() {
  const base = join(root, 'tests', 'Hearth.Tests', 'bin');
  for (const cfg of ['Release', 'Debug']) {
    const dir = join(base, cfg, 'net10.0');
    if (existsSync(join(dir, 'Hearth.Tests.dll'))) return join(dir, 'Hearth.Tests.dll');
  }
  throw new Error('Build tests/Hearth.Tests first');
}

const work = mkdtempSync(join(tmpdir(), 'st-ext-'));
const db = join(work, 'usage.db');
const profile = join(work, 'profile');
mkdirSync(profile);

// The host: a small script that starts the test program, which Chrome launches with the extension's origin.
const hostScript = join(work, 'host.sh');
writeFileSync(hostScript, `#!/bin/sh\nexec dotnet "${findDll()}" "$@"\n`);
chmodSync(hostScript, 0o755);
const manifest = JSON.stringify({ name: HOST, description: 'test', path: hostScript, type: 'stdio', allowed_origins: [`chrome-extension://${ID}/`] });
for (const dir of [join(profile, 'NativeMessagingHosts'), join(homedir(), '.config', 'chromium', 'NativeMessagingHosts'), join(homedir(), '.config', 'google-chrome-for-testing', 'NativeMessagingHosts')]) {
  mkdirSync(dir, { recursive: true });
  writeFileSync(join(dir, `${HOST}.json`), manifest);
}

// A local site at videos.test.
const server = createServer((req, res) => {
  res.writeHead(200, { 'content-type': 'text/html' });
  res.end(`<!doctype html><title>Videos ${req.url}</title><h1>Videos</h1>`);
}).listen(0, '127.0.0.1');
await new Promise(r => server.once('listening', r));
const port = server.address().port;
const site = `http://videos.test:${port}/watch`;

// Sets data through sqlite3 so the test checks what the app would read.
const sql = q => execFileSync('python3', ['-c', `import sqlite3,sys;c=sqlite3.connect(sys.argv[1]);r=c.execute(sys.argv[2]).fetchall();c.commit();print(r)`, db, q]).toString().trim();
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(what, fn, ms = 15000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    // The database may exist a moment before its tables do, so a failed read just means "not yet".
    let v = false;
    try { v = await fn(); } catch { v = false; }
    if (v) return v;
    await sleep(250);
  }
  throw new Error(`Timed out: ${what}`);
}

process.env.HEARTH_DB = db;
const ctx = await chromium.launchPersistentContext(profile, {
  channel: 'chromium',
  headless: true,
  args: [`--disable-extensions-except=${extension}`, `--load-extension=${extension}`, '--host-resolver-rules=MAP *.test 127.0.0.1'],
  env: { ...process.env, HEARTH_DB: db },
});
let failed = 0;
const check = (cond, what) => { console.log(`${cond ? 'ok  ' : 'FAIL'}  ${what}`); if (!cond) failed++; };
try {
  const worker = ctx.serviceWorkers()[0] || await ctx.waitForEvent('serviceworker', { timeout: 10000 });
  check(worker.url().startsWith(`chrome-extension://${ID}/`), `the extension loaded with ID ${ID}`);

  const page = ctx.pages()[0] || await ctx.newPage();
  await page.goto(site);
  await page.bringToFront();
  const reported = await until('the site reaches the database', () => existsSync(db) && /videos\.test/.test(sql("SELECT browser, site FROM browser_state")));
  check(reported, `the host saved the active site: ${sql("SELECT browser, site FROM browser_state")}`);

  // A one-minute timer, already used up today.
  const now = Math.floor(Date.now() / 60000);
  sql(`INSERT OR IGNORE INTO apps (key, name, category) VALUES ('site:videos.test', 'videos.test', NULL)`);
  sql(`INSERT INTO usage (minute, app, seconds) SELECT ${now - 1}, id, 60 FROM apps WHERE key = 'site:videos.test'`);
  sql(`INSERT INTO usage (minute, app, seconds) SELECT ${now - 2}, id, 60 FROM apps WHERE key = 'site:videos.test'`);
  sql(`INSERT INTO timers (app, minutes) SELECT id, 1 FROM apps WHERE key = 'site:videos.test'`);
  await until('the tab is covered', () => page.url().startsWith(`chrome-extension://${ID}/paused.html`));
  await page.waitForLoadState();
  check((await page.title()) === 'videos.test is paused', `the paused page covers the site: "${await page.title()}"`);
  check((await page.textContent('#body')).includes('1 m for videos.test'), `it explains the timer: "${await page.textContent('#body')}"`);
  // With SHOTS=<folder>, keep real captures of the paused page for the store listings.
  if (process.env.SHOTS) {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.screenshot({ path: join(process.env.SHOTS, 'paused-timer.png') });
  }

  // Opening the site in a new tab is covered too.
  const second = await ctx.newPage();
  await second.goto(site).catch(() => {});
  await until('a new tab on the site is covered', () => second.url().startsWith(`chrome-extension://${ID}/paused.html`));
  check(true, 'a new tab on the paused site is covered');
  await second.close();

  // Remove the timer: the page goes back to the site by itself.
  sql(`DELETE FROM timers`);
  await page.bringToFront();
  await until('the page returns to the site', () => page.url() === site, 20000);
  check(true, 'with the timer gone, the tab goes back to the site');

  // A limit on its whole category covers it too, and can be ignored from the page.
  sql(`INSERT INTO category_timers (category, minutes) VALUES (7, 1)`);
  await until('the category limit covers the tab', () => page.url().startsWith(`chrome-extension://${ID}/paused.html`));
  await page.waitForLoadState();
  check((await page.textContent('#body')).includes('1 m for Web browsing'), `it names the category: "${await page.textContent('#body')}"`);
  await page.click('#ignore');
  if (process.env.SHOTS) await page.screenshot({ path: join(process.env.SHOTS, 'paused-ignore.png') });
  await page.click('#choices button[data-minutes="15"]');
  await until('ignoring the limit lets the site through', () => page.url() === site, 20000);
  check(/\d{10}/.test(sql('SELECT ignore_until FROM category_timers')), 'ignoring the limit was saved');
  sql(`DELETE FROM category_timers`);

  // Focus mode pauses it, and a break lets it through.
  sql(`INSERT INTO focus_apps (app) SELECT id FROM apps WHERE key = 'site:videos.test'`);
  sql(`INSERT INTO settings (key, value) VALUES ('focus.on', '1') ON CONFLICT (key) DO UPDATE SET value = '1'`);
  await until('Focus mode covers the tab', () => page.url().startsWith(`chrome-extension://${ID}/paused.html`));
  await page.waitForLoadState();
  check((await page.textContent('#body')).includes('Focus mode'), 'Focus mode pauses the site');
  if (process.env.SHOTS) {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.screenshot({ path: join(process.env.SHOTS, 'paused-focus.png') });
  }
  await page.click('#break');
  await until('the break lets the site through', () => page.url() === site, 20000);
  const brk = sql("SELECT value FROM settings WHERE key = 'focus.break'");
  check(/\d{10}/.test(brk), `the break was saved: ${brk}`);
} catch (e) {
  failed++;
  console.log(`FAIL  ${e.message}`);
} finally {
  await ctx.close();
  server.close();
}
console.log(failed ? `\n${failed} failed` : '\nall passed');
process.exit(failed ? 1 : 0);

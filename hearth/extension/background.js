// Tells Hearth which site is in the active tab, and covers tabs on sites that are paused.
// It talks to the app on this PC through native messaging; nothing leaves the computer.

const HOST = 'com.siammohammad10.hearth';
const BROWSER = (navigator.userAgentData?.brands || []).some(b => /Edge/i.test(b.brand)) ? 'edge' : 'chrome';
const SECOND_LEVEL = new Set(['co.uk', 'org.uk', 'ac.uk', 'gov.uk', 'com.au', 'net.au', 'org.au', 'edu.au', 'co.jp', 'ne.jp', 'or.jp',
  'co.in', 'net.in', 'org.in', 'ac.in', 'com.bd', 'edu.bd', 'gov.bd', 'net.bd', 'org.bd', 'com.br', 'com.mx', 'co.nz', 'co.za',
  'com.cn', 'com.tw', 'com.hk', 'com.sg', 'co.kr', 'com.tr', 'com.pk', 'com.ng']);

let port = null;
let paused = new Map(); // site -> { reason, minutes, limit }
let focusOn = false;
let lastSent = '';

// Same rule as the app: www.youtube.com -> youtube.com, bbc.co.uk stays whole.
function siteOf(url) {
  let u;
  try { u = new URL(url); } catch { return null; }
  if (u.protocol !== 'http:' && u.protocol !== 'https:') return null;
  const host = u.hostname.toLowerCase().replace(/\.$/, '');
  if (!host) return null;
  if (/^[\d.]+$/.test(host) || host.includes(':')) return host;
  const parts = host.split('.');
  if (parts.length <= 2) return host;
  const lastTwo = parts.slice(-2).join('.');
  return SECOND_LEVEL.has(lastTwo) ? parts.slice(-3).join('.') : lastTwo;
}

function connect() {
  if (port) return;
  try {
    port = chrome.runtime.connectNative(HOST);
  } catch {
    port = null;
    return;
  }
  port.onMessage.addListener(onState);
  port.onDisconnect.addListener(() => {
    port = null;
    lastSent = '';
    chrome.action.setTitle({ title: 'Hearth: the app isn\'t installed or isn\'t running' });
    chrome.action.setBadgeText({ text: 'off' });
  });
  chrome.action.setTitle({ title: 'Hearth: counting websites' });
  chrome.action.setBadgeText({ text: '' });
  report(true);
}

function send(message) {
  connect();
  if (!port) return;
  try { port.postMessage(message); } catch { port = null; }
}

async function activeSite() {
  const [tab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  if (!tab || tab.url?.startsWith(chrome.runtime.getURL(''))) return null;
  return siteOf(tab.url || tab.pendingUrl || '');
}

// The app keeps the latest report for a few seconds, so this repeats every two seconds.
async function report(force = false) {
  const site = await activeSite();
  const key = site || '';
  if (!force && key === lastSent && port) { send({ type: 'active', browser: BROWSER, site }); return; }
  lastSent = key;
  send({ type: 'active', browser: BROWSER, site });
}

function onState(msg) {
  if (!msg || msg.type !== 'state') return;
  paused = new Map((msg.paused || []).map(p => [p.site, p]));
  focusOn = !!msg.focusOn;
  coverPausedTabs();
}

function pausedUrl(site, info, from) {
  const q = new URLSearchParams({ site, reason: info.reason, minutes: String(info.minutes || 0), limit: info.limit || site, from });
  return chrome.runtime.getURL('paused.html') + '?' + q.toString();
}

async function coverPausedTabs() {
  if (paused.size === 0) return;
  const tabs = await chrome.tabs.query({});
  for (const tab of tabs) coverTab(tab);
}

function coverTab(tab) {
  const url = tab.url || tab.pendingUrl || '';
  const site = siteOf(url);
  if (!site || !paused.has(site)) return;
  chrome.tabs.update(tab.id, { url: pausedUrl(site, paused.get(site), url) }).catch(() => {});
}

chrome.tabs.onActivated.addListener(() => report(true));
chrome.tabs.onUpdated.addListener((id, change, tab) => {
  if (change.url || change.status === 'loading') coverTab(tab);
  if (change.url && tab.active) report(true);
});
chrome.windows.onFocusChanged.addListener(() => report(true));

// The paused page asks whether its site is still paused, and asks for Focus mode breaks or to ignore a limit.
chrome.runtime.onMessage.addListener((msg, sender, reply) => {
  if (msg?.type === 'isPaused') reply({ paused: paused.has(msg.site), connected: !!port });
  else if (msg?.type === 'break') { send({ type: 'break', minutes: msg.minutes || 5 }); reply({ ok: true }); }
  else if (msg?.type === 'ignore') { send({ type: 'ignore', site: msg.site, minutes: msg.minutes }); reply({ ok: true }); }
});

// Keep the connection up: a heartbeat while the worker runs, and an alarm that wakes it if it stopped.
chrome.alarms.create('heartbeat', { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => report(true));
chrome.runtime.onStartup.addListener(() => connect());
chrome.runtime.onInstalled.addListener(() => connect());
setInterval(() => report(), 2000);
connect();

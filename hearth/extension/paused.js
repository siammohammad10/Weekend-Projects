// The page that covers a paused site. It goes back to the site by itself once it isn't paused anymore.
const q = new URLSearchParams(location.search);
const site = q.get('site') || 'This site';
const reason = q.get('reason');
const minutes = Number(q.get('minutes') || 0);
const limit = q.get('limit') || site;   // the site, or its category's name
const from = q.get('from') || '';

function duration(m) {
  const h = Math.floor(m / 60), r = m % 60;
  if (h === 0) return `${r} m`;
  return r === 0 ? `${h} h` : `${h} h ${r} m`;
}

document.title = `${site} is paused`;
document.getElementById('mark').textContent = site.charAt(0).toUpperCase();
document.getElementById('title').textContent = `${site} is paused`;
document.getElementById('body').textContent = reason === 'focus'
  ? `${site} is paused while Focus mode is on.`
  : `You've used your ${duration(minutes)} for ${limit} today. It starts again at midnight.`;
document.getElementById('note').textContent = reason === 'focus'
  ? 'Turn Focus mode off in Hearth to use it again.'
  : 'You can change the timer in Hearth.';

document.getElementById('close').addEventListener('click', async () => {
  const tab = await chrome.tabs.getCurrent();
  if (tab) chrome.tabs.remove(tab.id);
});

const breakButton = document.getElementById('break');
if (reason === 'focus') {
  breakButton.hidden = false;
  breakButton.addEventListener('click', () => chrome.runtime.sendMessage({ type: 'break', minutes: 5 }));
}

const ignoreButton = document.getElementById('ignore');
if (reason !== 'focus') {
  ignoreButton.hidden = false;
  ignoreButton.addEventListener('click', () => {
    const choices = document.getElementById('choices');
    choices.hidden = !choices.hidden;
  });
  for (const b of document.querySelectorAll('#choices button'))
    b.addEventListener('click', () => {
      chrome.runtime.sendMessage({ type: 'ignore', site, minutes: Number(b.dataset.minutes) });
      setTimeout(backIfFree, 400);
    });
}

function backIfFree() {
  chrome.runtime.sendMessage({ type: 'isPaused', site }, r => {
    if (chrome.runtime.lastError || !r) return;
    if (!r.paused && r.connected && /^https?:/.test(from)) location.replace(from);
  });
}
setInterval(backIfFree, 3000);

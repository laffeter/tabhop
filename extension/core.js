// The extension's logic. `chrome` is passed in so tests can supply a fake one.

const HOST = 'com.everytab.host';
// toWellFormed: cutting an emoji in half would leave text the app cannot decode.
const clip = (text, max) => (text || '').slice(0, max).toWellFormed();

export function toWindows(windows) {
  return windows
    .filter((w) => !w.incognito)
    .map((w) => ({
      id: w.id,
      tabs: (w.tabs || []).map((t) => ({
        id: t.id,
        title: clip(t.title, 500),
        url: clip(t.url || t.pendingUrl, 2000), // data: URLs can be megabytes long
        active: !!t.active,
      })),
    }));
}

export function start(chrome, { delay = 150 } = {}) {
  let port = null;
  let appConnected = false;
  let timer = null;

  async function identity() {
    let { profileId, label } = await chrome.storage.local.get(['profileId', 'label']);
    if (!profileId) {
      profileId = crypto.randomUUID();
      await chrome.storage.local.set({ profileId });
    }
    return { profileId, label: label || '' };
  }

  function connect() {
    if (port) return;
    const mine = chrome.runtime.connectNative(HOST);
    port = mine;
    mine.onMessage.addListener(handle);
    mine.onDisconnect.addListener(() => {
      void chrome.runtime.lastError; // read it, or Chrome logs an error when the app is not installed
      if (port === mine) port = null;
      appConnected = false;
    });
  }

  function post(message) {
    try { port?.postMessage(message); } catch { /* closing; onDisconnect follows */ }
  }

  async function sendSnapshot() {
    if (!appConnected) return;
    const [who, windows] = await Promise.all([
      identity(),
      chrome.windows.getAll({ populate: true, windowTypes: ['normal'] }),
    ]);
    post({ type: 'snapshot', ...who, windows: toWindows(windows) });
  }

  // The first event starts the clock and later ones join it, so a page that keeps
  // changing its title cannot postpone the update forever.
  function schedule() {
    if (timer || !appConnected) return;
    timer = setTimeout(() => { timer = null; sendSnapshot(); }, delay);
  }

  async function handle(message) {
    if (message.type === 'app') {
      appConnected = !!message.connected;
    } else if (message.type === 'refresh') {
      appConnected = true;
      await sendSnapshot();
    } else if (message.type === 'activate' || message.type === 'close') {
      let ok = true;
      try {
        if (message.type === 'close') {
          await chrome.tabs.remove(message.tabId);
        } else {
          const tab = await chrome.tabs.update(message.tabId, { active: true });
          await chrome.windows.update(tab.windowId, { focused: true });
        }
      } catch {
        ok = false; // the tab is already gone
        schedule();
      }
      post({ type: 'done', requestId: message.requestId, ok });
    }
  }

  const { tabs, windows, runtime, storage, alarms } = chrome;
  for (const event of [tabs.onCreated, tabs.onRemoved, tabs.onActivated, tabs.onMoved,
    tabs.onAttached, tabs.onDetached, tabs.onReplaced, windows.onRemoved]) event.addListener(schedule);
  tabs.onUpdated.addListener((_id, change) => { if (change.title || change.url) schedule(); });
  storage.onChanged.addListener((changes) => { if (changes.label) schedule(); });

  runtime.onMessage.addListener((message, _sender, reply) => {
    if (message.type !== 'status') return;
    connect();
    setTimeout(() => reply({ installed: !!port, appConnected }), 300);
    return true; // reply arrives later
  });

  runtime.onStartup.addListener(connect);
  runtime.onInstalled.addListener(connect);
  alarms.create('reconnect', { periodInMinutes: 0.5 });
  alarms.onAlarm.addListener(connect);
  connect();
}

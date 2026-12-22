import test from 'node:test';
import assert from 'node:assert/strict';
import { start, toWindows } from '../extension/core.js';

const event = () => { const l = []; return { addListener: (f) => l.push(f), fire: (...a) => l.map((f) => f(...a)) }; };
const wait = (ms) => new Promise((r) => setTimeout(r, ms));

function fakeChrome() {
  const sent = [], calls = [], ports = [], stored = {};
  const c = {
    sent, calls, ports, stored,
    tabs: {
      ...Object.fromEntries(['onCreated', 'onRemoved', 'onActivated', 'onMoved', 'onAttached', 'onDetached', 'onReplaced', 'onUpdated'].map((e) => [e, event()])),
      update: async (id, o) => { if (id === 404) throw new Error('No tab'); calls.push(['tab', id, o]); return { windowId: 9 }; },
      remove: async (id) => { calls.push(['remove', id]); },
    },
    windows: {
      onRemoved: event(),
      update: async (id, o) => { calls.push(['window', id, o]); },
      getAll: async () => [{ id: 9, tabs: [{ id: 1, title: 'A', url: 'https://a', active: true }] }],
    },
    storage: { onChanged: event(), local: { get: async () => ({ ...stored }), set: async (o) => { Object.assign(stored, o); } } },
    alarms: { create() {}, onAlarm: event() },
    runtime: {
      onStartup: event(), onInstalled: event(), onMessage: event(),
      connectNative: () => { const p = { onMessage: event(), onDisconnect: event(), postMessage: (m) => sent.push(m) }; ports.push(p); return p; },
    },
  };
  return c;
}

test('sends nothing until the app asks, then a full snapshot with a stable id', async () => {
  const c = fakeChrome();
  start(c, { delay: 5 });
  c.tabs.onCreated.fire({});
  await wait(20);
  assert.equal(c.sent.length, 0);
  c.ports[0].onMessage.fire({ type: 'refresh' });
  await wait(5);
  assert.deepEqual(c.sent[0].windows, [{ id: 9, tabs: [{ id: 1, title: 'A', url: 'https://a', active: true }] }]);
  c.ports[0].onMessage.fire({ type: 'refresh' });
  await wait(5);
  assert.equal(c.sent[0].profileId, c.sent[1].profileId);
  assert.equal(c.sent[0].profileId, c.stored.profileId);
});

test('many changes become one update, even while they keep coming', async () => {
  const c = fakeChrome();
  start(c, { delay: 30 });
  c.ports[0].onMessage.fire({ type: 'refresh' });
  await wait(5);
  for (let i = 0; i < 10; i++) { c.tabs.onUpdated.fire(1, { title: 'x' + i }); await wait(5); }
  assert.ok(c.sent.length >= 2 && c.sent.length <= 4, 'sent ' + c.sent.length);
  const before = c.sent.length;
  await wait(50);
  c.tabs.onUpdated.fire(1, { status: 'loading' });
  await wait(50);
  assert.ok(c.sent.length <= before + 1);
});

test('activate, close, and a tab that is gone', async () => {
  const c = fakeChrome();
  start(c, { delay: 5 });
  const send = async (m) => { await Promise.all(c.ports[0].onMessage.fire(m)); return c.sent.at(-1); };
  assert.deepEqual(await send({ type: 'activate', requestId: 1, tabId: 7 }), { type: 'done', requestId: 1, ok: true });
  assert.deepEqual(c.calls, [['tab', 7, { active: true }], ['window', 9, { focused: true }]]);
  assert.deepEqual(await send({ type: 'close', requestId: 2, tabId: 7 }), { type: 'done', requestId: 2, ok: true });
  assert.deepEqual(await send({ type: 'activate', requestId: 3, tabId: 404 }), { type: 'done', requestId: 3, ok: false });
});

test('reconnects after the connection drops, without opening duplicates', () => {
  const c = fakeChrome();
  start(c);
  c.runtime.onStartup.fire();
  c.alarms.onAlarm.fire();
  assert.equal(c.ports.length, 1);
  c.ports[0].onDisconnect.fire();
  c.alarms.onAlarm.fire();
  assert.equal(c.ports.length, 2);
});

test('incognito is dropped and huge URLs are cut', () => {
  const out = toWindows([{ id: 1, incognito: true, tabs: [] }, { id: 2, tabs: [{ id: 3, url: 'data:' + 'x'.repeat(1e6) }] }]);
  assert.equal(out.length, 1);
  assert.equal(out[0].tabs[0].url.length, 2000);
  const cut = toWindows([{ id: 1, tabs: [{ id: 1, title: 'x'.repeat(499) + '😀' }] }])[0].tabs[0].title;
  assert.ok(cut.isWellFormed());
});

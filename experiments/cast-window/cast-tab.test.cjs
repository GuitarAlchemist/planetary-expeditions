'use strict';
const assert = require('node:assert/strict');
const vm = require('node:vm');
const {readFileSync} = require('node:fs');
const {join} = require('node:path');
const {test} = require('node:test');
const script = readFileSync(join(__dirname, 'cast-tab.js'), 'utf8');

function mockEventTarget(extra = {}) {
  return Object.assign({handlers: {},
    addEventListener(event, fn) { this.handlers[event] = fn; },
    dispatch(event) { return this.handlers[event]?.(); }
  }, extra);
}

function makeStream(surface, audio = false) {
  const track = mockEventTarget({
    readyState: 'live',
    getSettings: () => ({displaySurface: surface}),
    stopCalls: 0,
    stop() { this.stopCalls++; }
  });
  return {
    track, getTracks: () => [track], getVideoTracks: () => [track],
    getAudioTracks: () => audio ? [track] : []
  };
}

function harness(getDisplayMedia, isSecureContext = true, search = "") {
  const ui = {
    choose: mockEventTarget(), stop: mockEventTarget(),
    preview: mockEventTarget({play: async () => {}, setAttribute() {}}),
    status: {}, title: {}, instructions: {}
  };
  const window = mockEventTarget();
  const document = {documentElement: {}, getElementById: id => ui[id]};
  vm.runInNewContext(script, {
    document, location: {search}, URLSearchParams,
    navigator: {mediaDevices: {getDisplayMedia}},
    window, isSecureContext
  });
  return {ui, window, document};
}

test('feature detection is fail closed without a secure origin or API', () => {
  for (const [api, secure] of [[undefined, true], [() => {}, false]]) {
    const {ui} = harness(api, secure);
    assert.equal(ui.choose.disabled, true);
    assert.equal(ui.preview.srcObject, null);
  }
});
test('accept one visible-window track only after click and stop it manually', async () => {
  const stream = makeStream('window');
  let calls = 0;
  const {ui} = harness(async constraints => {
    calls++;
    assert.equal(constraints.audio, false);
    assert.equal(constraints.monitorTypeSurfaces, 'exclude');
    return stream;
  });
  assert.equal(calls, 0);
  await ui.choose.dispatch('click');
  assert.equal(calls, 1);
  assert.equal(ui.preview.srcObject, stream);
  assert.equal(ui.preview.hidden, false);
  assert.equal(ui.preview.muted, true);
  ui.stop.dispatch('click');
  assert.equal(stream.track.stopCalls, 1);
  assert.equal(ui.preview.srcObject, null);
});
test('do not attach monitor, browser, unknown surface or audio to preview', async () => {
  for (const stream of [makeStream('monitor'), makeStream('browser'), makeStream(undefined), makeStream('window', true)]) {
    const {ui} = harness(async () => stream);
    await ui.choose.dispatch('click');
    assert.equal(stream.track.stopCalls, 1);
    assert.equal(ui.preview.srcObject, null);
    assert.equal(ui.preview.hidden, true);
  }
});
test('release stale picker result after stop while the chooser is open', async () => {
  let resolveCapture;
  const {ui} = harness(() => new Promise(resolve => { resolveCapture = resolve; }));
  const starting = ui.choose.dispatch('click');
  ui.stop.dispatch('click');
  const stream = makeStream('window');
  resolveCapture(stream);
  await starting;
  assert.equal(stream.track.stopCalls, 1);
  assert.equal(ui.preview.srcObject, null);
});
test('close preview on browser or window ended and on pagehide', async () => {
  for (const end of ['ended', 'pagehide']) {
    const stream = makeStream('window');
    const {ui, window} = harness(async () => stream);
    await ui.choose.dispatch('click');
    if (end === 'ended') stream.track.dispatch(end); else window.dispatch(end);
    assert.equal(stream.track.stopCalls, 1);
    assert.equal(ui.preview.srcObject, null);
  }
});
test('recover after picker refuses or playback fails', async () => {
  const canceled = harness(async () => { throw new Error('denied'); });
  await canceled.ui.choose.dispatch('click');
  assert.equal(canceled.ui.choose.disabled, false);
  assert.equal(canceled.ui.preview.srcObject, null);

  const stream = makeStream('window');
  const {ui} = harness(async () => stream);
  ui.preview.play = async () => { throw new Error('blocked'); };
  await ui.choose.dispatch('click');
  assert.equal(stream.track.stopCalls, 1);
  assert.equal(ui.preview.srcObject, null);
});

test('default EN and optional FR local page tell the user to verify window and choose cast tab', () => {
  const en = harness(() => {});
  assert.equal(en.document.documentElement.lang, 'en');
  assert.match(en.ui.instructions.textContent, /Verify the preview.*Cast tab/);
  assert.equal(en.ui.status.textContent, 'Ready: no sharing active.');
  const fr = harness(() => {}, true, '?lang=fr');
  assert.equal(fr.document.documentElement.lang, 'fr');
  assert.match(fr.ui.instructions.textContent, /Vérifie l'aperçu.*Caster l'onglet/);
  assert.equal(fr.ui.status.textContent, 'Prêt : aucun partage actif.');
});
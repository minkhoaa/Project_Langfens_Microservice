import './offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, dirname } from 'node:path';
import { spawnSync } from 'node:child_process';
import { PassThrough } from 'node:stream';
import { pathToFileURL } from 'node:url';
import { configuration } from '../scripts/configuration.mjs';
import { loginProvider, openProviderLogin } from '../scripts/configuration-login.mjs';
import { resourceConfigurationPanel } from '../scripts/configuration-resources-ui.mjs';
import { harnessRoot } from '../scripts/runtime.mjs';

const credential = { type: 'oauth', access: 'SYNTHETIC_ACCESS', refresh: 'SYNTHETIC_REFRESH', expires: Date.now() + 3600000, accountId: 'fixture-account' };
function fixture(t) {
  const root = mkdtempSync(join(tmpdir(), 'config-login-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  mkdirSync(join(root, '.generation'));
  const env = { GENERATION_HARNESS_RUNTIME_DIR: join(root, 'runtime') };
  return { root, env, controller: configuration({ root, env }) };
}
const interaction = () => ({ prompt: async () => 'browser', notify() {} });
function terminal(t) {
  const input = new PassThrough(), output = new PassThrough();
  input.isTTY = output.isTTY = true;
  let text = '';
  output.on('data', chunk => { text += chunk; });
  t.after(() => { input.destroy(); output.destroy(); });
  return { input, output, text: () => text };
}
function deviceTransport(t, { fail = false } = {}) {
  const calls = [];
  const access = `e30.${Buffer.from(JSON.stringify({ 'https://api.openai.com/auth': { chatgpt_account_id: 'fixture-account' } })).toString('base64url')}.fixture`;
  t.mock.method(globalThis, 'fetch', async (url, init) => {
    calls.push(String(url));
    assert.equal(init.method, 'POST');
    if (url === 'https://auth.openai.com/api/accounts/deviceauth/usercode') {
      return Response.json({ device_auth_id: 'synthetic-device', user_code: 'TEST-CODE', interval: 0 });
    }
    if (url === 'https://auth.openai.com/api/accounts/deviceauth/token') {
      return Response.json({ authorization_code: 'SYNTHETIC_CODE', code_verifier: 'SYNTHETIC_VERIFIER' });
    }
    assert.equal(url, 'https://auth.openai.com/oauth/token');
    assert.equal(init.body.get('code'), 'SYNTHETIC_CODE');
    assert.equal(init.body.get('redirect_uri'), 'https://auth.openai.com/deviceauth/callback');
    return fail ? new Response('SYNTHETIC_PRIVATE_RESPONSE', { status: 400 }) :
      Response.json({ access_token: access, refresh_token: 'SYNTHETIC_REFRESH', expires_in: 3600 });
  });
  return { calls, access };
}

test('OAuth login delegates to SDK interaction and privately persists only in selected runtime', async t => {
  const { controller } = fixture(t);
  controller.setProviderApiKey('other-provider', 'SYNTHETIC_OTHER');
  const originalSettings = controller.show().preferences;
  const ui = interaction();
  const result = await loginProvider(controller, 'openai-codex', ui, { loadOAuth: async () => ({
    async login(received, options) {
      assert.equal(received.prompt, ui.prompt);
      assert.equal(received.notify, ui.notify);
      assert.equal(options.agentName, 'Langfens');
      assert.equal(received.signal.aborted, false);
      return credential;
    }
  }) });
  const stored = JSON.parse(readFileSync(controller.paths.auth, 'utf8'));
  assert.deepEqual(stored['openai-codex'], credential);
  assert.equal(stored['other-provider'].key, 'SYNTHETIC_OTHER');
  assert.equal(result.authPath, controller.paths.auth);
  assert.doesNotMatch(JSON.stringify([result, controller.show()]), /SYNTHETIC_/);
  assert.deepEqual(controller.show().preferences, originalSettings);
  if (process.platform !== 'win32') assert.equal(statSync(controller.paths.auth).mode & 0o777, 0o600);
  assert.equal(controller.removeProviderApiKey('openai-codex').removed, true);
  assert.equal(JSON.parse(readFileSync(controller.paths.auth, 'utf8'))['other-provider'].key, 'SYNTHETIC_OTHER');
});

test('native Codex device flow works with fully mocked HTTP, no model session/inference', async t => {
  const { controller } = fixture(t), { calls, access } = deviceTransport(t), events = [];
  await loginProvider(controller, 'openai-codex', {
    prompt: async prompt => { assert.equal(prompt.type, 'select'); return 'device_code'; },
    notify: event => events.push(event)
  });
  assert.equal(calls.length, 3);
  assert.equal(events[0].type, 'device_code');
  assert.equal(JSON.parse(readFileSync(controller.paths.auth, 'utf8'))['openai-codex'].access, access);
});

test('failed, invalid and cancelled login leave credentials untouched', async t => {
  const { controller } = fixture(t);
  controller.setProviderApiKey('openai-codex', 'SYNTHETIC_EXISTING');
  const before = readFileSync(controller.paths.auth, 'utf8');
  for (const login of [async () => { throw new Error('failed'); }, async () => ({ ...credential, refresh: '' })]) {
    await assert.rejects(loginProvider(controller, 'openai-codex', interaction(), { loadOAuth: async () => ({ login }) }));
    assert.equal(readFileSync(controller.paths.auth, 'utf8'), before);
  }
  const abort = new AbortController();
  await assert.rejects(loginProvider(controller, 'openai-codex', { ...interaction(), signal: abort.signal }, {
    loadOAuth: async () => ({ login: async () => { abort.abort(); return credential; } })
  }));
  assert.equal(readFileSync(controller.paths.auth, 'utf8'), before);
});

test('corrupt files and symlink escapes fail before loading OAuth or contacting a provider', async t => {
  const { root, controller } = fixture(t);
  mkdirSync(dirname(controller.paths.auth), { recursive: true });
  const outside = join(root, 'outside.json');
  writeFileSync(outside, '{"private":"SYNTHETIC_PRIVATE"}');
  const loadOAuth = async () => { assert.fail('must fail before loading OAuth'); };
  symlinkSync(outside, controller.paths.auth);
  await assert.rejects(loginProvider(controller, 'openai-codex', interaction(), { loadOAuth }));
  assert.equal(readFileSync(outside, 'utf8'), '{"private":"SYNTHETIC_PRIVATE"}');
  rmSync(controller.paths.auth);
  writeFileSync(controller.paths.auth, '{broken');
  await assert.rejects(loginProvider(controller, 'openai-codex', interaction(), { loadOAuth }));
  assert.equal(readFileSync(controller.paths.auth, 'utf8'), '{broken');
});

test('unsupported providers and already aborted login never load OAuth or create state', async t => {
  const { controller } = fixture(t);
  const loadOAuth = async () => { assert.fail('OAuth must not be loaded'); };
  await assert.rejects(loginProvider(controller, 'openai', interaction(), { loadOAuth }), /openai-codex/);
  await assert.rejects(loginProvider(controller, 'openai-codex', { ...interaction(), signal: AbortSignal.abort() }, { loadOAuth }));
  assert.equal(existsSync(controller.runtime), false);
});

test('standalone terminal selects device login; output never prints credentials', async t => {
  const { controller } = fixture(t), term = terminal(t);
  const { calls, access } = deviceTransport(t);
  term.output.on('data', chunk => { if (String(chunk).includes('Choose [1]')) setImmediate(() => term.input.write('2\n')); });
  await openProviderLogin(controller, 'openai-codex', term);
  assert.equal(calls.length, 3);
  assert.match(term.text(), /TEST-CODE/);
  assert.equal(term.text().includes(access), false);
  assert.doesNotMatch(term.text(), /SYNTHETIC_REFRESH|SYNTHETIC_CODE|SYNTHETIC_VERIFIER/);
});

test('terminal errors redact provider response bodies and do not save credentials', async t => {
  const { controller } = fixture(t), term = terminal(t);
  deviceTransport(t, { fail: true });
  term.output.on('data', chunk => { if (String(chunk).includes('Choose [1]')) setImmediate(() => term.input.write('2\n')); });
  await assert.rejects(openProviderLogin(controller, 'openai-codex', term), error => {
    assert.match(error.message, /login failed/);
    assert.doesNotMatch(error.message, /SYNTHETIC_PRIVATE_RESPONSE/);
    return true;
  });
  assert.equal(existsSync(controller.paths.auth), false);
});

test('EOF cancels a pending prompt and cleans up process signal listeners', async t => {
  const { controller } = fixture(t), term = terminal(t);
  const signals = ['SIGINT', 'SIGTERM', 'SIGHUP'], counts = signals.map(name => process.listenerCount(name));
  term.output.on('data', chunk => { if (String(chunk).includes('Choose [1]')) setImmediate(() => term.input.end()); });
  await assert.rejects(openProviderLogin(controller, 'openai-codex', term), /cancelled/);
  assert.deepEqual(signals.map(name => process.listenerCount(name)), counts);
  assert.equal(existsSync(controller.runtime), false);
});

test('CLI login validates arguments, rejects non-TTY; help, creds and logout remain offline', t => {
  const { root, env, controller } = fixture(t);
  const run = args => spawnSync(process.execPath, ['--import', pathToFileURL(join(harnessRoot, 'test/offline.mjs')).href,
    join(harnessRoot, 'scripts/config.mjs'), ...args], { cwd: root, env: { ...process.env, ...env }, encoding: 'utf8', timeout: 15000 });
  for (const args of [['--login'], ['--login', 'openai-codex', '--creds'], ['--login', 'openai-codex']]) {
    const result = run(args);
    assert.equal(result.status, 1, result.stderr);
    assert.equal(existsSync(controller.runtime), false);
  }
  assert.match(run(['--help']).stdout, /--login openai-codex/);
  controller.setProviderOAuthCredential('openai-codex', credential);
  const result = run(['--creds']);
  assert.equal(result.status, 0, result.stderr);
  assert.doesNotMatch(result.stdout, /SYNTHETIC_/);
  assert.equal(run(['--logout', 'openai-codex']).status, 0);
  assert.deepEqual(controller.getAuthProviders(), []);
});

test('configuration credential card exposes native TUI and standalone Codex login commands', async t => {
  const { controller } = fixture(t);
  const catalog = { global: {}, project: {}, packages: [], launcher: [] };
  const panel = await resourceConfigurationPanel(controller, { inspect: async () => catalog });
  panel.handleInput('\x1bOQ'); // F2
  const text = panel.render(140).join('\n');
  assert.match(text, /\/login openai-codex/);
  assert.match(text, /npm run config -- --login openai-codex/);
});

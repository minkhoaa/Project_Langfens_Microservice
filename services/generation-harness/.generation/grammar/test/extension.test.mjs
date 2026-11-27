import '../../../test/offline.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createAgentSession, DefaultResourceLoader, ModelRuntime, SessionManager, SettingsManager } from 'generation-harness-core';
import { InMemoryCredentialStore, fauxAssistantMessage, fauxProvider, fauxToolCall } from 'generation-ai';
import { discoverAgents } from 'generation-subagents';
import { runtimeLaunch, harnessRoot } from '../../../scripts/runtime.mjs';

function createValidGrammarArtifact() {
  return {
    version: '2.0.0',
    domain: 'GRAMMAR',
    title: 'Inversion and Negative Adverbials in Academic Discourse',
    targetCEFR: 'B2-C1',
    theme: 'Rhetoric & Formal Discourse',
    instructions: 'Complete all 10 academic grammar items carefully.',
    itemCount: 10,
    items: [
      { id: 'q-1', type: 'MULTIPLE_CHOICE', rule: 'Negative inversion', prompt: 'Seldom ______ such shifts been observed.', options: ['have', 'has', 'were', 'had'], key: 'have', explanation: 'Plural subject requires auxiliary "have" after negative fronting.' },
      { id: 'q-2', type: 'MULTIPLE_CHOICE', rule: 'Inverted conditional', prompt: '______ the sensor been calibrated, the drift would not have occurred.', options: ['Had', 'Were', 'Should', 'If'], key: 'Had', explanation: 'Third conditional inversion begins with "Had".' },
      { id: 'q-3', type: 'MULTIPLE_CHOICE', rule: 'It-cleft focus', prompt: 'It was the thermal gradient ______ drove the convection.', options: ['that', 'what', 'where', 'whom'], key: 'that', explanation: 'Standard it-cleft uses "that" to introduce the relative clause.' },
      { id: 'q-4', type: 'MULTIPLE_CHOICE', rule: 'Reporting passive', prompt: 'The glacier is estimated ______ retreated by 400 metres.', options: ['to have', 'having', 'that it', 'to be'], key: 'to have', explanation: 'Personal passive with prior reference takes perfect infinitive "to have".' },
      { id: 'q-5', type: 'SENTENCE_TRANSFORMATION', rule: 'Should inversion', prompt: 'If the protocol should fail, abort immediately. (Begin with "Should...")', key: 'Should the protocol fail, abort immediately.', explanation: 'First conditional inversion replaces "If...should" with "Should + subject + bare infinitive".' },
      { id: 'q-6', type: 'SENTENCE_TRANSFORMATION', rule: 'Not only inversion', prompt: 'The team measured salinity and recorded temperature. (Begin with "Not only...")', key: 'Not only did the team measure salinity, but it also recorded temperature.', explanation: 'Fronted "Not only" triggers do-support inversion.' },
      { id: 'q-7', type: 'ERROR_CORRECTION', rule: 'Mandative subjunctive', prompt: 'The board insisted that the lab submits its audit.', key: 'submit', explanation: 'Mandative subjunctive requires bare infinitive "submit".' },
      { id: 'q-8', type: 'ERROR_CORRECTION', rule: 'Dangling participle', prompt: 'Having calibrated the array, the data was logged.', key: 'Having calibrated the array, the researchers logged the data.', explanation: 'Main clause subject must match the implied agent of the participle.' },
      { id: 'q-9', type: 'GAP_FILL', rule: 'Quantifier relative', prompt: 'Twenty samples were tested, four ______ proved sterile.', key: 'of which', explanation: 'Non-human quantifier relative requires "of which".' },
      { id: 'q-10', type: 'GAP_FILL', rule: 'Mixed conditional', prompt: 'Had funding been approved earlier, the station ______ now be operational.', key: 'would', explanation: 'Mixed conditional present result uses "would".' },
    ],
  };
}

test('Grammar runtime profile and validate_grammar extension tool', async (t) => {
  const root = mkdtempSync(join(tmpdir(), 'grammar-ext-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const env = { GENERATION_HARNESS_RUNTIME_DIR: join(root, 'runtime') };

  const launch = runtimeLaunch(['--grammar', '--mode', 'rpc'], env);
  assert.equal(launch.cwd, join(root, 'runtime/grammar/workspace'));
  assert.equal(launch.args.includes('--grammar'), false);
  assert.ok(launch.args.includes(join(harnessRoot, '.generation/extensions/grammar.ts')));
  assert.ok(launch.args.includes(join(harnessRoot, 'scripts/config-extension.mjs')));
  const allowlist = launch.args[launch.args.indexOf('--tools') + 1].split(',');
  assert.ok(allowlist.includes('validate_grammar'));
  assert.ok(allowlist.includes('subagent'));

  assert.throws(() => runtimeLaunch(['--reading', '--grammar'], env), /cannot be combined/);

  // Verify grammar agents discovery
  const discovered = discoverAgents(join(harnessRoot, '.generation/grammar'), join(harnessRoot, '.generation/grammar'));
  const names = discovered.map(a => a.name).sort();
  assert.ok(names.includes('grammar-author'), `Expected grammar-author in ${names.join(', ')}`);
  assert.ok(names.includes('grammar-verifier'), `Expected grammar-verifier in ${names.join(', ')}`);

  // Load extension in an isolated session and invoke validate_grammar via fauxProvider
  const modelRuntime = await ModelRuntime.create({ credentials: new InMemoryCredentialStore(), modelsPath: null, refreshOnCreate: false });
  const faux = fauxProvider({ models: [{ id: 'parent' }] });
  modelRuntime.registerNativeProvider(faux.provider);
  const settingsManager = SettingsManager.create(launch.cwd, launch.env.GENERATION_HARNESS_AGENT_DIR, { projectTrusted: false });
  const extPaths = launch.args.flatMap((arg, i) => arg === '--extension' ? [launch.args[i + 1]] : []);
  const loader = new DefaultResourceLoader({
    cwd: launch.cwd,
    agentDir: launch.env.GENERATION_HARNESS_AGENT_DIR,
    settingsManager,
    noExtensions: true,
    noSkills: true,
    noThemes: true,
    noPromptTemplates: true,
    noContextFiles: true,
    additionalExtensionPaths: extPaths,
  });
  await loader.reload();
  assert.deepEqual(loader.getExtensions().errors, []);

  const { session } = await createAgentSession({
    cwd: launch.cwd,
    agentDir: launch.env.GENERATION_HARNESS_AGENT_DIR,
    modelRuntime,
    model: faux.getModel('parent'),
    settingsManager,
    resourceLoader: loader,
    sessionManager: SessionManager.inMemory(launch.cwd),
  });
  t.after(async () => {
    try { await session.extensionRunner.emit({ type: 'session_shutdown', reason: 'quit' }); }
    finally { session.dispose(); }
  });
  await session.bindExtensions({ mode: 'rpc' });

  assert.ok(session.getAllTools().some(x => x.name === 'validate_grammar'), 'validate_grammar tool must be registered');

  async function invokeValidateGrammar(args) {
    let result;
    const unsub = session.subscribe(e => {
      if (e.type === 'tool_execution_end' && e.toolName === 'validate_grammar') result = e.result;
    });
    faux.setResponses([
      fauxAssistantMessage(fauxToolCall('validate_grammar', args), { stopReason: 'toolUse' }),
      fauxAssistantMessage('done'),
    ]);
    try {
      await session.prompt('Validate grammar artifact.');
      assert.ok(result, 'Expected validate_grammar tool result');
      return result;
    } finally {
      unsub();
    }
  }

  // 1. Valid exam.json -> PASS
  const valid = createValidGrammarArtifact();
  writeFileSync(join(launch.cwd, 'exam.json'), JSON.stringify(valid, null, 2));
  const passRes = await invokeValidateGrammar({ artifact: { file: 'exam.json' } });
  assert.equal(passRes.isError, false);
  assert.equal(passRes.details.status, 'PASS');

  // 2. Invalid exam.json (duplicate option + bad id) -> FAIL
  const invalid = createValidGrammarArtifact();
  invalid.items[0].options[1] = invalid.items[0].options[0];
  invalid.items[0].id = 'bad-id';
  writeFileSync(join(launch.cwd, 'exam.json'), JSON.stringify(invalid, null, 2));
  const failRes = await invokeValidateGrammar({ artifact: { file: 'exam.json' } });
  assert.equal(failRes.isError, true);
  assert.equal(failRes.details.status, 'FAIL');
  assert.ok(failRes.details.diagnostics.some(d => d.code === 'CHOICE_COLLISION_DUPLICATE_TEXT'));
  assert.ok(failRes.details.diagnostics.some(d => d.code === 'SCHEMA_VIOLATION'));
});

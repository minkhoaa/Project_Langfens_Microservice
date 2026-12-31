import "./offline.mjs";
import test from "node:test";
import assert from "node:assert/strict";
import { createHmac } from "node:crypto";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createServer, verifyAdminAuth } from "../src/server/server.mjs";
import { GenerationAdapter } from "../src/server/adapter.mjs";
import { runtimeLaunch } from "../scripts/runtime.mjs";
import { createValidGrammarExam } from "../.generation/grammar/test/fixture.mjs";

function makeJwt(payload, secret) {
  const header = Buffer.from(JSON.stringify({ alg: "HS256", typ: "JWT" })).toString("base64url");
  const body = Buffer.from(JSON.stringify(payload)).toString("base64url");
  const sig = createHmac("sha256", secret).update(`${header}.${body}`).digest("base64url");
  return `${header}.${body}.${sig}`;
}

test("Generation Server - Endpoints & Security", async (t) => {
  const secretKey = "test_very_secret_signing_key_for_langfens_auth";
  process.env.JwtSettings__SignKey = secretKey;
  // The obsolete opt-out must not bypass auth.
  process.env.GENERATION_HARNESS_AUTH_OPTIONAL = "1";
  const runsDir = mkdtempSync(join(tmpdir(), "langfens-mock-server-"));
  const { server } = createServer({ mockMode: true, runsDir });

  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  const port = server.address().port;
  const baseUrl = `http://127.0.0.1:${port}`;

  t.after(async () => {
    delete process.env.JwtSettings__SignKey;
    delete process.env.GENERATION_HARNESS_AUTH_OPTIONAL;
    await new Promise((resolve) => server.close(resolve));
    rmSync(runsDir, { recursive: true, force: true });
  });

  const adminToken = makeJwt(
    {
      sub: "admin-user-id-123",
      email: "admin@langfens.local",
      roles: ["Admin"],
      exp: Math.floor(Date.now() / 1000) + 3600,
    },
    secretKey
  );

  const studentToken = makeJwt(
    {
      sub: "student-user-id-456",
      email: "student@langfens.local",
      roles: ["User"],
      exp: Math.floor(Date.now() / 1000) + 3600,
    },
    secretKey
  );

  await t.test("GET /health responds with 200 OK", async () => {
    const res = await fetch(`${baseUrl}/health`);
    assert.equal(res.status, 200);
    const body = await res.json();
    assert.equal(body.status, "ok");
  });

  await t.test("GET /config returns supported domains and allowed models", async () => {
    const res = await fetch(`${baseUrl}/config`);
    assert.equal(res.status, 200);
    const body = await res.json();
    assert.deepEqual(body.supportedDomains, ["reading", "grammar"]);
    assert.deepEqual(body.domainProfiles, {
      reading: { label: "Reading", questionCount: 13 }, grammar: { label: "Grammar", questionCount: 10 },
    });
    assert.equal(body.defaultQuestionCount, 13);
    assert.equal(body.mode, "mock");
    assert.ok(Array.isArray(body.allowedProviders));
  });

  await t.test("POST /jobs rejects unauthenticated requests with 401", async () => {
    const res = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ domain: "reading", topic: "The Urban Heat Island" }),
    });
    assert.equal(res.status, 401);
  });

  await t.test("POST /jobs rejects non-admin users with 401/403", async () => {
    const res = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${studentToken}`,
      },
      body: JSON.stringify({ domain: "reading", topic: "The Urban Heat Island" }),
    });
    assert.equal(res.status, 401);
    const body = await res.json();
    assert.match(body.message, /Administrator privileges/);
  });

  await t.test("POST /jobs validates input fields", async () => {
    // Missing topic
    const res1 = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${adminToken}`,
      },
      body: JSON.stringify({ domain: "reading", topic: "" }),
    });
    assert.equal(res1.status, 400);

    // Unsupported domain
    const res2 = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${adminToken}`,
      },
      body: JSON.stringify({ domain: "speaking", topic: "Climate Change" }),
    });
    assert.equal(res2.status, 400);
  });

  let createdRunId = "";

  await t.test("POST /jobs starts a job and returns safe configuration summary", async () => {
    const res = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${adminToken}`,
      },
      body: JSON.stringify({
        domain: "reading",
        topic: "The Urban Heat Island",
        questionCount: 13,
      }),
    });
    assert.equal(res.status, 201);
    const body = await res.json();
    assert.ok(body.data.id.startsWith("gen-"));
    assert.equal(body.data.domain, "reading");
    assert.equal(body.data.status, "running");
    assert.equal(body.data.configuration.topic, "The Urban Heat Island");
    assert.equal(body.data.configuration.questionCount, 13);
    createdRunId = body.data.id;
  });

  await t.test("GET /jobs/:id returns existing run without duplication", async () => {
    const res = await fetch(`${baseUrl}/jobs/${createdRunId}`, {
      headers: { Authorization: `Bearer ${adminToken}` },
    });
    assert.equal(res.status, 200);
    const body = await res.json();
    assert.equal(body.data.id, createdRunId);
    assert.equal(body.data.configuration.topic, "The Urban Heat Island");
  });

  await t.test("GET /jobs/:id/events streams SSE progress events", async () => {
    const res = await fetch(`${baseUrl}/jobs/${createdRunId}/events`, {
      headers: { Authorization: `Bearer ${adminToken}` },
    });
    assert.equal(res.status, 200);
    assert.equal(res.headers.get("content-type"), "text/event-stream");

    const reader = res.body.getReader();
    const decoder = new TextDecoder();
    let receivedData = "";

    const readPromise = new Promise(async (resolve) => {
      while (true) {
        const { done, value } = await reader.read();
        if (done) break;
        receivedData += decoder.decode(value, { stream: true });
        if (receivedData.includes("data:")) {
          break;
        }
      }
      resolve();
    });

    await Promise.race([
      readPromise,
      new Promise((r) => setTimeout(r, 2000)),
    ]);
    reader.cancel();

    assert.ok(receivedData.includes("data:"));
    const dataLine = receivedData.split("\n").find((l) => l.startsWith("data:"));
    assert.ok(dataLine);
    const progress = JSON.parse(dataLine.replace("data:", "").trim());
    assert.equal(progress.runId, createdRunId);
    assert.ok(Array.isArray(progress.milestones));
  });

  await t.test("Wait for run completion and verify GET /jobs/:id/result", async () => {
    // Wait for mock run to finish (up to 3 seconds)
    for (let i = 0; i < 30; i++) {
      const res = await fetch(`${baseUrl}/jobs/${createdRunId}`, {
        headers: { Authorization: `Bearer ${adminToken}` },
      });
      const body = await res.json();
      if (body.data.status === "completed") break;
      await new Promise((r) => setTimeout(r, 100));
    }

    const res = await fetch(`${baseUrl}/jobs/${createdRunId}/result`, {
      headers: { Authorization: `Bearer ${adminToken}` },
    });
    assert.equal(res.status, 200);
    const body = await res.json();
    const result = body.data;

    assert.equal(result.runId, createdRunId);
    assert.equal(result.publicationReady, false);
    assert.equal(result.publicationIntegration, "NOT_IMPLEMENTED");
    assert.equal(result.researchAcceptance, "UNVERIFIED");
    assert.equal(result.questionCount, 13);
    assert.equal(result.answerSlotCount, 13);
    assert.ok(result.axes);
    assert.ok(result.studentPreview);
    assert.ok(result.adminInspection);

    // CRITICAL: Ensure private keys are STRIPPED from student preview!
    const studentSec = result.studentPreview.sections[0];
    assert.ok(studentSec.passageMd.length > 50);
    for (const grp of studentSec.questionGroups) {
      for (const q of grp.questions) {
        assert.equal(q.explanationMd, undefined);
        assert.equal(q.isCorrect, undefined);
        assert.equal(q.blankAcceptTexts, undefined);
        assert.equal(q.matchPairs, undefined);
        for (const o of q.options || []) {
          assert.equal(o.isCorrect, undefined);
        }
      }
    }

    // Admin inspection DOES contain answers and explanations
    assert.equal(result.adminInspection.questions.length, result.questionCount);
    assert.ok(result.adminInspection.questions[0].explanationMd.length > 0);
  });

  await t.test("Grammar jobs enforce 10 items and keep the answer key admin-only", async () => {
    const admin = { Authorization: `Bearer ${adminToken}`, "Content-Type": "application/json" };
    const start = questionCount => fetch(`${baseUrl}/jobs`, {
      method: "POST", headers: admin, body: JSON.stringify({ domain: "grammar", topic: "Academic hedging", questionCount }),
    });
    assert.equal((await start(13)).status, 400);
    const started = await start(10);
    assert.equal(started.status, 201);
    const { data: run } = await started.json();
    assert.equal(run.configuration.domain, "grammar");
    assert.equal(run.configuration.questionCount, 10);
    const endpoint = `${baseUrl}/jobs/${run.id}`;
    assert.equal((await fetch(`${endpoint}/artifact`, { headers: admin })).status, 404);
    assert.match(await (await fetch(`${endpoint}/events`, { headers: admin, signal: AbortSignal.timeout(8000) })).text(), /"status":"completed"/);
    const { data: result } = await (await fetch(`${endpoint}/result`, { headers: admin })).json();
    assert.equal(result.questionCount, 10);
    assert.equal(result.answerSlotCount, 10);
    assert.equal(result.ruleGates.contract.status, "PASS");
    assert.equal(result.publicationReady, false);
    assert.deepEqual(new Set(result.adminInspection.questions.map(q => q.type)),
      new Set(["MULTIPLE_CHOICE_SINGLE", "SENTENCE_COMPLETION", "SHORT_ANSWER"]));
    assert.doesNotMatch(JSON.stringify(result.studentPreview), /isCorrect|explanationMd|blankAcceptTexts|shortAnswerAcceptTexts/);
    assert.equal((await fetch(`${endpoint}/artifact`)).status, 401);
    const artifact = await fetch(`${endpoint}/artifact`, { headers: admin });
    assert.equal(artifact.headers.get("cache-control"), "no-store");
    const exam = await artifact.json();
    assert.equal(exam.items.length, 10);
    assert.equal(new Set(exam.items.map(q => q.type)).size, 4);
    assert.ok(exam.items.every(q => q.key));
  });

  await t.test("POST /jobs/:id/cancel aborts a running job", async () => {
    const startRes = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${adminToken}`,
      },
      body: JSON.stringify({
        domain: "reading",
        topic: "Topic to Cancel",
      }),
    });
    const run = (await startRes.json()).data;

    const cancelRes = await fetch(`${baseUrl}/jobs/${run.id}/cancel`, {
      method: "POST",
      headers: { Authorization: `Bearer ${adminToken}` },
    });
    assert.equal(cancelRes.status, 200);

    const getRes = await fetch(`${baseUrl}/jobs/${run.id}`, {
      headers: { Authorization: `Bearer ${adminToken}` },
    });
    const updated = (await getRes.json()).data;
    assert.equal(updated.status, "cancelled");
  });

  await t.test("GET /jobs/:id/artifact blocks path traversal attempts", async () => {
    const res = await fetch(`${baseUrl}/jobs/..%2F..%2Fetc/artifact`, {
      headers: { Authorization: `Bearer ${adminToken}` },
    });
    assert.ok(res.status === 400 || res.status === 403 || res.status === 404);
  });

  await t.test("Auth fail-closed: missing signing key or forged signature fails closed", async () => {
    // 1. Forged signature against the running server
    const forgedToken = makeJwt(
      { sub: "attacker", roles: ["Admin"], exp: Math.floor(Date.now() / 1000) + 3600 },
      "wrong_signing_key_not_matching_server"
    );
    const res = await fetch(`${baseUrl}/jobs`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${forgedToken}`,
      },
      body: JSON.stringify({ domain: "reading", topic: "Hacked Topic" }),
    });
    assert.equal(res.status, 401);
    const body = await res.json();
    assert.match(body.message, /signature mismatch/i);

    // 2. Fail-closed when server has no signing key configured
    const savedKey = process.env.JwtSettings__SignKey;
    try {
      delete process.env.JwtSettings__SignKey;
      delete process.env.JWT_SIGN_KEY;
      const fakeReq = {
        headers: { authorization: `Bearer ${adminToken}` },
      };
      const auth = verifyAdminAuth(fakeReq);
      assert.equal(auth.authorized, false);
      assert.match(auth.reason, /fail-closed/i);
    } finally {
      process.env.JwtSettings__SignKey = savedKey;
    }
  });

  await t.test("Telemetry: does not double-count streaming deltas, accumulates model calls with cost", async () => {
    const adapter = new GenerationAdapter({ mockMode: true, runsDir });
    const runState = {
      meta: { id: "test-telemetry-run", status: "running", stats: { tokens: {}, cost: {} } },
      tokens: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0, total: 0 },
      cost: { amount: null, currency: "USD", source: "unknown" },
      modelCalls: new Map(),
      sessionId: "session-telemetry-1",
      milestones: [
        { id: "COMPLETION_GATE", status: "pending" },
      ],
      logs: [],
      listeners: new Set(),
      phase: "authoring",
      startTime: Date.now(),
      settleGate: null,
    };

    // 1. Simulate 3 streaming updates for the same in-flight response
    adapter.handleNativeEvent(runState, {
      type: "message_update",
      usage: { input: 100, output: 10, totalTokens: 110 },
      assistantMessageEvent: { type: "text_delta", delta: "hel" },
    });
    assert.equal(runState.tokens.output, 10);
    assert.equal(runState.tokens.total, 110);

    adapter.handleNativeEvent(runState, {
      type: "message_update",
      usage: { input: 100, output: 25, totalTokens: 125 },
      assistantMessageEvent: { type: "text_delta", delta: "lo" },
    });
    // Crucial: output should be 25, NOT 10 + 25 = 35!
    assert.equal(runState.tokens.output, 25);
    assert.equal(runState.tokens.total, 125);

    adapter.handleNativeEvent(runState, {
      type: "message_update",
      usage: { input: 100, output: 40, totalTokens: 140 },
      assistantMessageEvent: { type: "text_delta", delta: " world" },
    });
    assert.equal(runState.tokens.output, 40);
    assert.equal(runState.tokens.total, 140);

    // 2. Finalize first message
    adapter.handleNativeEvent(runState, {
      type: "message_end",
      message: {
        id: "msg-1",
        role: "assistant",
        usage: { input: 100, output: 50, cacheRead: 200, totalTokens: 350, cost: { total: 0.0015 } },
      },
    });
    assert.equal(runState.tokens.input, 100);
    assert.equal(runState.tokens.output, 50);
    assert.equal(runState.tokens.cacheRead, 200);
    assert.equal(runState.tokens.total, 350);
    assert.equal(runState.cost.amount, 0.0015);
    assert.equal(runState.cost.source, "provider_reported");

    // 3. Second call (e.g. subagent or sequential call)
    adapter.handleNativeEvent(runState, {
      type: "message_end",
      message: {
        id: "msg-2",
        role: "assistant",
        usage: { input: 150, output: 50, cacheRead: 0, totalTokens: 200, cost: { total: 0.0025 } },
      },
    });
    // Must accumulate msg-1 + msg-2: 350 + 200 = 550 tokens, cost = 0.0015 + 0.0025 = 0.0040
    assert.equal(runState.tokens.total, 550);
    assert.equal(Number(runState.cost.amount.toFixed(4)), 0.004);
  });

  await t.test("Completion gate: correctly parses entry_appended wrapping reading-completion", async () => {
    const adapter = new GenerationAdapter({ mockMode: true, runsDir });
    const runState = {
      meta: { id: "test-gate-run", status: "running", stats: { tokens: {}, cost: {} } },
      tokens: { input: 0, output: 0, total: 0 },
      cost: { amount: null, currency: "USD", source: "unknown" },
      modelCalls: new Map(),
      sessionId: "session-gate-1",
      milestones: [
        { id: "COMPLETION_GATE", status: "pending" },
      ],
      logs: [],
      listeners: new Set(),
      phase: "reviewing",
      startTime: Date.now(),
      settleGate: null,
    };

    const completionEvent = {
      type: "entry_appended",
      entry: {
        type: "custom_message",
        customType: "reading-completion",
        content: "Reading completion: UNVERIFIED. publicationReady=false.",
        details: {
          overallStatus: "UNVERIFIED",
          publicationReady: false,
          axes: { structure: "PASS", semantic: "UNVERIFIED" },
        },
      },
    };

    adapter.handleNativeEvent(runState, completionEvent);
    assert.ok(runState.settleGate);
    assert.equal(runState.settleGate.overallStatus, "UNVERIFIED");
    const gateMilestone = runState.milestones.find((m) => m.id === "COMPLETION_GATE");
    assert.equal(gateMilestone.status, "completed");
    assert.match(gateMilestone.message, /UNVERIFIED/);

    // Agent settled preserves evaluated gate
    adapter.handleNativeEvent(runState, { type: "agent_settled", aborted: false });
    assert.equal(runState.meta.status, "completed");
    assert.equal(gateMilestone.status, "completed");
  });
});

async function demoServer(t, options) {
  const key = "test-only-midterm-harness-signing-key-no-provider-secrets";
  const original = process.env.JwtSettings__SignKey;
  process.env.JwtSettings__SignKey = key;
  const runsDir = mkdtempSync(join(tmpdir(), "langfens-demo-http-"));
  const { server } = createServer({ ...options, runsDir });
  await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
  t.after(async () => {
    await new Promise(resolve => server.close(resolve));
    rmSync(runsDir, { recursive: true, force: true });
    if (original === undefined) delete process.env.JwtSettings__SignKey;
    else process.env.JwtSettings__SignKey = original;
  });
  const token = makeJwt({ sub: "offline-admin", roles: ["ADMIN"], exp: Math.floor(Date.now() / 1000) + 60 }, key);
  const admin = { Authorization: `Bearer ${token}`, "Content-Type": "application/json" };
  return { url: `http://127.0.0.1:${server.address().port}`, admin };
}

test("evidence-only HTTP requires Admin and cannot launch a job", async t => {
  const saved = { mode: "OFFLINE_REPLAY_OF_HISTORICAL_LIVE_RUN", publication_ready: false };
  const { url, admin } = await demoServer(t, { getEvidence: () => saved, launchNative: () => assert.fail("must not launch") });
  assert.equal((await (await fetch(`${url}/config`)).json()).mode, "evidence");
  assert.equal((await fetch(`${url}/evidence`)).status, 401);
  const receipt = await fetch(`${url}/evidence`, { headers: admin });
  assert.equal(receipt.status, 200);
  assert.deepEqual((await receipt.json()).data, saved);
  assert.equal((await fetch(`${url}/jobs`, { method: "POST", headers: admin, body: '{"topic":"Reading test"}' })).status, 503);
});

test("Historical artifacts fail closed on missing verification and reject non-Admin and unpinned requests", async t => {
  const absent = mkdtempSync(join(tmpdir(), "langfens-missing-evidence-"));
  t.after(() => rmSync(absent, { recursive: true, force: true }));
  const { url, admin } = await demoServer(t, { evidenceRunDir: absent });
  const endpoint = `${url}/evidence/GRAM-MAIN-01-arm-c/artifact`;
  const student = makeJwt({ sub: "offline-student", roles: ["User"], exp: Math.floor(Date.now() / 1000) + 60 }, process.env.JwtSettings__SignKey);
  assert.equal((await fetch(endpoint)).status, 401);
  assert.equal((await fetch(endpoint, { headers: { Authorization: `Bearer ${student}` } })).status, 401);
  for (const id of ["GRAM-MAIN-01-arm-a", "..%2F..%2Fprivate"]) {
    assert.equal((await fetch(`${url}/evidence/${id}/artifact`, { headers: admin })).status, 404);
  }
  const response = await fetch(endpoint, { headers: admin });
  assert.equal(response.status, 503);
  assert.equal(response.headers.get("cache-control"), "no-store");
  assert.doesNotMatch(await response.text(), /langfens-missing-evidence|artifactSha256/);
  writeFileSync(join(absent, "experiment-config.json"), "{}");
  assert.equal((await fetch(endpoint, { headers: admin })).status, 503);
});

test("HTTP starts native RPC for both domains and refuses a settled run with an invalid artifact", { timeout: 40000 }, async t => {
  const dir = mkdtempSync(join(tmpdir(), "langfens-native-adapter-"));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const archive = readFileSync(new URL("../.generation/reading/test/fixtures/evaluator-13q.v1.json", import.meta.url), "utf8");
  const ext = join(dir, "faux-provider.mjs");
  const guard = new URL("./offline.mjs", import.meta.url).href;
  let artifact = archive;
  let domain = "reading";
  const { url, admin } = await demoServer(t, {
    nativeProfile: { provider: "faux", model: "midterm-fixture" },
    launchNative(args, inherited) {
      assert.ok(!inherited.JwtSettings__SignKey);
      assert.ok(args.includes("faux/midterm-fixture"));
      assert.ok(args.includes(`--${domain}`));
      writeFileSync(ext, `import ${JSON.stringify(guard)};
import {fauxProvider,fauxAssistantMessage,fauxToolCall} from ${JSON.stringify(import.meta.resolve("generation-ai"))};
export default api => {
 const fake = fauxProvider({models:[{id:'midterm-fixture'}]});
 fake.setResponses([${artifact ? `fauxAssistantMessage(fauxToolCall('write',{path:'exam.json',content:${JSON.stringify(artifact)}}),{stopReason:'toolUse'}),` : ""}
 fauxAssistantMessage('Offline transport fixture only.')]);
 api.registerProvider(fake.provider);
};`);
      const launch = runtimeLaunch(args, { ...inherited, GENERATION_HARNESS_RUNTIME_DIR: dir, GENERATION_HARNESS_OFFLINE: "1" });
      launch.args = ["--import", guard, ...launch.args, "--extension", ext];
      return launch;
    },
  });
  const start = () => fetch(`${url}/jobs`, {
    method: "POST", headers: admin,
    body: JSON.stringify({ domain, topic: "Offline academic test", provider: "unused", model: "unused" }),
  });
  const completed = (await (await start()).json()).data;
  assert.equal(completed.configuration.model, "midterm-fixture");
  const stream = async id => (await fetch(`${url}/jobs/${id}/events`, { headers: admin, signal: AbortSignal.timeout(14000) })).text();
  assert.match(await stream(completed.id), /"status":"completed"/);
  const result = (await (await fetch(`${url}/jobs/${completed.id}/result`, { headers: admin })).json()).data;
  assert.equal(result.questionCount, 13);
  assert.equal(result.answerSlotCount, 13);
  assert.equal(result.ruleGates.rules.status, "PASS");
  assert.equal(result.publicationReady, false);
  assert.match(result.artifactSha256, /^[a-f0-9]{64}$/);
  assert.equal(await (await fetch(`${url}/jobs/${completed.id}/artifact`, { headers: admin })).text(), archive);

  domain = "grammar";
  artifact = JSON.stringify(createValidGrammarExam());
  const grammar = (await (await start()).json()).data;
  assert.match(await stream(grammar.id), /"status":"completed"/);
  const grammarResult = (await (await fetch(`${url}/jobs/${grammar.id}/result`, { headers: admin })).json()).data;
  assert.equal(grammarResult.questionCount, 10);
  assert.equal(grammarResult.ruleGates.contract.status, "PASS");
  assert.equal(grammarResult.publicationReady, false);

  const incomplete = createValidGrammarExam();
  for (const item of incomplete.items) if (item.type === "ERROR_CORRECTION") item.type = "SENTENCE_TRANSFORMATION";
  artifact = JSON.stringify(incomplete);
  const second = await start();
  assert.equal(second.status, 201);
  const failed = (await second.json()).data;
  assert.match(await stream(failed.id), /"status":"failed"/);
  assert.equal((await fetch(`${url}/jobs/${failed.id}/result`, { headers: admin })).status, 404);
});

test("B03/B04: /ready verifies mode dependencies (200/503) and echoes X-Correlation-Id + traceparent", async t => {
  const { url } = await demoServer(t, { mockMode: true });
  const corr = "corr-gen-harness-b03-001";
  const traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
  const res = await fetch(`${url}/ready`, {
    headers: {
      "X-Correlation-Id": corr,
      traceparent: `00-${traceId}-00f067aa0ba902b7-01`,
    },
  });
  assert.equal(res.status, 200);
  assert.equal(res.headers.get("x-correlation-id"), corr);
  assert.ok(res.headers.get("x-trace-id"));
  const body = await res.json();
  assert.equal(body.ready, true);
  assert.equal(body.mode, "mock");

  // Evidence mode with unavailable evidence directory must return HTTP 503 on /ready
  const { url: brokenUrl } = await demoServer(t, {
    mockMode: false,
    getEvidence: () => { throw new Error("missing manifest"); },
  });
  const badRes = await fetch(`${brokenUrl}/ready`);
  assert.equal(badRes.status, 503);
  const badBody = await badRes.json();
  assert.equal(badBody.ready, false);
  assert.equal(badBody.status, "not_ready");
});

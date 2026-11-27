import "./offline.mjs";
import test from "node:test";
import assert from "node:assert/strict";
import { createHmac } from "node:crypto";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createServer, verifyAdminAuth } from "../src/server/server.mjs";
import { GenerationAdapter } from "../src/server/adapter.mjs";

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
    assert.deepEqual(body.supportedDomains, ["reading"]);
    assert.equal(body.defaultQuestionCount, 13);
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
    assert.equal(result.questionCount, 10);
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

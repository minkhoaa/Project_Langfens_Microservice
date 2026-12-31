#!/usr/bin/env node
/**
 * B09: Technical `native` Generation Workflow E2E Verification Script.
 *
 * Clearly distinguishes:
 *  - `evidence` mode (historical midterm archive replay)
 *  - `native (fauxProvider technical workflow)` (this script: real native RPC transport,
 *    SSE streaming, rule gates, SHA-256 artifact download, followed by .NET AdminDraftImport ->
 *    approve -> publish -> attempt start -> submit -> deterministic grade)
 *  - `native (live LLM)` (NOT executed here; avoids paid API calls and is reported honestly as unrun)
 */
import { mkdtempSync, readFileSync, rmSync, writeFileSync, mkdirSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { createHash, createHmac } from "node:crypto";
import { execFileSync } from "node:child_process";
import { pathToFileURL } from "node:url";
import { createServer } from "../../services/generation-harness/src/server/server.mjs";
import { runtimeLaunch } from "../../services/generation-harness/scripts/runtime.mjs";
import { createValidGrammarExam } from "../../services/generation-harness/.generation/grammar/test/fixture.mjs";

const ROOT = resolve(import.meta.dirname, "../..");
const HARNESS_DIR = join(ROOT, "services/generation-harness");
const REPORT_PATH = join(ROOT, "research/eval-reports/group2_native_technical_e2e.json");

const SIGN_KEY = "group2-b09-native-e2e-signing-key-32bytes";
process.env.JwtSettings__SignKey = SIGN_KEY;
process.env.JwtSettings__Issuer = "langfens-e2e";
process.env.JwtSettings__Audience = "langfens-e2e";

function mintAdminJwt() {
  const b64 = (obj) => Buffer.from(JSON.stringify(obj)).toString("base64url");
  const header = b64({ alg: "HS256", typ: "JWT" });
  const now = Math.floor(Date.now() / 1000);
  const payload = b64({
    sub: "00000000-0000-0000-0000-000000000001",
    roles: ["ADMIN"],
    iss: "langfens-e2e",
    aud: "langfens-e2e",
    exp: now + 3600,
  });
  const sig = createHmac("sha256", SIGN_KEY).update(`${header}.${payload}`).digest("base64url");
  return `${header}.${payload}.${sig}`;
}

async function main() {
  const tempDir = mkdtempSync(join(tmpdir(), "langfens-b09-native-"));
  const guardUrl = new URL("../../services/generation-harness/test/offline.mjs", import.meta.url).href;
  const readingArchive = readFileSync(
    join(HARNESS_DIR, ".generation/reading/test/fixtures/evaluator-13q.v1.json"),
    "utf8",
  );
  const extPath = join(tempDir, "faux-provider.mjs");
  let activeArtifact = readingArchive;
  let activeDomain = "reading";

  const genAiUrl = pathToFileURL(join(HARNESS_DIR, "packages/ai/dist/index.js")).href;
  const runsDir = join(tempDir, "runs");
  mkdirSync(runsDir, { recursive: true });
  const serverOpts = {
    runsDir,
    nativeProfile: { provider: "faux", model: "b09-technical-fixture" },
    launchNative(args, inherited) {
      writeFileSync(
        extPath,
        `import ${JSON.stringify(guardUrl)};
import {fauxProvider,fauxAssistantMessage,fauxToolCall} from ${JSON.stringify(genAiUrl)};
export default api => {
  const fake = fauxProvider({models:[{id:'b09-technical-fixture'}]});
  fake.setResponses([
    fauxAssistantMessage(fauxToolCall('write',{path:'exam.json',content:${JSON.stringify(activeArtifact)}}),{stopReason:'toolUse'}),
    fauxAssistantMessage('Technical native RPC fixture completed.')
  ]);
  api.registerProvider(fake.provider);
};`,
      );
      const launch = runtimeLaunch(args, {
        ...inherited,
        GENERATION_HARNESS_RUNTIME_DIR: tempDir,
        GENERATION_HARNESS_OFFLINE: "1",
      });
      launch.args = ["--import", guardUrl, ...launch.args, "--extension", extPath];
      return launch;
    },
  };
  const { server } = createServer(serverOpts);

  await new Promise((res) => server.listen(0, "127.0.0.1", res));
  const { port } = server.address();
  const baseUrl = `http://127.0.0.1:${port}`;
  const headers = {
    Authorization: `Bearer ${mintAdminJwt()}`,
    "Content-Type": "application/json",
    "X-Correlation-Id": "corr-group2-b09-native-workflow",
  };

  const domainRuns = [];
  const dotnetManifest = [];
  try {
    const readyRes = await fetch(`${baseUrl}/ready`);
    const readyBody = await readyRes.json();

    for (const [domain, artifactText] of [
      ["reading", readingArchive],
      ["grammar", JSON.stringify(createValidGrammarExam())],
    ]) {
      activeDomain = domain;
      activeArtifact = artifactText;
      const t0 = performance.now();
      const postRes = await fetch(`${baseUrl}/jobs`, {
        method: "POST",
        headers,
        body: JSON.stringify({
          domain,
          topic: `B09 technical workflow ${domain}`,
          provider: "faux",
          model: "b09-technical-fixture",
        }),
      });
      if (!postRes.ok) {
        throw new Error(`POST /jobs failed (${postRes.status}): ${await postRes.text()}`);
      }
      const job = (await postRes.json()).data;
      const sseText = await (await fetch(`${baseUrl}/jobs/${job.id}/events`, { headers, signal: AbortSignal.timeout(15000) })).text();
      const resultRes = await fetch(`${baseUrl}/jobs/${job.id}/result`, { headers });
      if (!resultRes.ok) {
        throw new Error(`GET /jobs/${job.id}/result failed (${resultRes.status}): ${await resultRes.text()} | SSE=${sseText.slice(-300)}`);
      }
      const resultBody = (await resultRes.json()).data;
      const artifactRes = await fetch(`${baseUrl}/jobs/${job.id}/artifact`, { headers });
      const downloaded = await artifactRes.text();
      const durationMs = Math.round(performance.now() - t0);

      // Persist the EXACT downloaded native artifact for direct chained import into .NET exam-service + attempt-service!
      const artifactPath = join(tempDir, `native-${domain}-${job.id}.json`);
      writeFileSync(artifactPath, downloaded, "utf8");
      const rawFileSha256 = createHash("sha256").update(downloaded, "utf8").digest("hex");
      dotnetManifest.push({
        domain,
        jobId: job.id,
        artifactPath,
        rawFileSha256,
        artifactSha256: resultBody.artifactSha256,
        expectedQuestionCount: resultBody.questionCount,
      });

      domainRuns.push({
        domain,
        job_id: job.id,
        http_status_create: postRes.status,
        sse_contains_completed: sseText.includes('"status":"completed"'),
        question_count: resultBody.questionCount,
        answer_slot_count: resultBody.answerSlotCount,
        rule_gates: resultBody.ruleGates,
        publication_ready_default: resultBody.publicationReady,
        raw_downloaded_sha256: rawFileSha256,
        artifact_sha256: resultBody.artifactSha256,
        artifact_exact_match: downloaded === artifactText,
        duration_ms: durationMs,
      });
    }

    // Chain the EXACT downloaded native artifacts + SHA-256 + job_id directly through
    // .NET import-draft -> approve -> publish -> gRPC StartAttempt -> Submit -> deterministic grade!
    const manifestPath = join(tempDir, "b09-native-manifest.json");
    const dotnetResultPath = join(tempDir, "b09-dotnet-chained-result.json");
    writeFileSync(manifestPath, JSON.stringify(dotnetManifest, null, 2), "utf8");

    const tDotnet = performance.now();
    const dotnetOut = execFileSync(
      "dotnet",
      [
        "test",
        "services/attempt-service.Tests/attempt-service.Tests.csproj",
        "--filter",
        "FullyQualifiedName~NativeHarnessArtifacts_ImportApprovePublishAttemptAndGrade_WithExactSha256",
        "--verbosity",
        "minimal",
      ],
      {
        cwd: ROOT,
        encoding: "utf8",
        env: {
          ...process.env,
          B09_NATIVE_MANIFEST_PATH: manifestPath,
          B09_DOTNET_RESULT_OUT: dotnetResultPath,
        },
      },
    );
    const dotnetMs = Math.round(performance.now() - tDotnet);
    const chainedResults = JSON.parse(readFileSync(dotnetResultPath, "utf8"));

    mkdirSync(join(ROOT, "research/eval-reports"), { recursive: true });
    const report = {
      executed_at_utc: new Date().toISOString(),
      workflow_label: "native (fauxProvider technical workflow — NOT live LLM E2E)",
      distinction_note: {
        evidence_mode: "Replays pinned historical midterm artifacts without launching generation RPC.",
        native_faux_provider_mode: "Exercises real native RPC transport, SSE streaming, schema/rule gates, SHA-256 artifact retrieval, AND chains those exact downloaded Reading (13Q) and Grammar (10Q) artifacts & SHA-256 hashes through .NET import-draft -> approve -> publish -> attempt -> deterministic grade using offline fauxProvider (zero paid LLM calls).",
        native_live_llm_mode: "Not executed in this offline/cost-bounded verification pass.",
      },
      harness_ready_check: { http_status: readyRes.status, body: readyBody },
      native_rpc_runs: domainRuns,
      dotnet_chained_import_approve_publish_attempt_grade: {
        suite: "attempt-service.Tests::GeneratedDraftLifecycleTests::NativeHarnessArtifacts_ImportApprovePublishAttemptAndGrade_WithExactSha256",
        passed: dotnetOut.includes("Passed!"),
        duration_ms: dotnetMs,
        summary_line: dotnetOut.split(/\r?\n/).find((l) => l.includes("Passed!"))?.trim() ?? "",
        all_sha256_matched_end_to_end: chainedResults.every((r) => r.raw_file_sha256_matched && r.harness_receipt_sha256_accepted_by_import && r.harness_job_id_matched && r.graded_correct === r.graded_total),
        chained_domains: chainedResults,
      },
    };
    writeFileSync(REPORT_PATH, JSON.stringify(report, null, 2), "utf8");
    console.log(`Wrote ${REPORT_PATH}`);
  } finally {
    server.close();
    rmSync(tempDir, { recursive: true, force: true });
  }
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});

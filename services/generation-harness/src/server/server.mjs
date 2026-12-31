import http from "node:http";
import { createHmac, createPublicKey, createVerify, timingSafeEqual } from "node:crypto";
import { context, propagation, SpanStatusCode, trace } from "@opentelemetry/api";
import { domainProfiles, GenerationAdapter } from "./adapter.mjs";
import { readMidtermEvidence } from "../../benchmarks/midterm-evidence.mjs";

const SERVICE_NAME = process.env.OTEL_SERVICE_NAME || "generation-harness";
let telemetryProviderPromise = null;

/**
 * Initialize OpenTelemetry OTLP/HTTP tracing when OTEL_EXPORTER_OTLP_ENDPOINT is set.
 * Safe no-op when unset so offline tests run with zero exporter/timer overhead.
 */
export async function initTelemetry(endpoint = process.env.OTEL_EXPORTER_OTLP_ENDPOINT) {
  const normalized = typeof endpoint === "string" ? endpoint.trim() : "";
  if (!normalized) return { enabled: false, shutdown: async () => {} };
  if (!telemetryProviderPromise) {
    telemetryProviderPromise = (async () => {
      if (!process.env.OTEL_SERVICE_NAME) process.env.OTEL_SERVICE_NAME = SERVICE_NAME;
      const [{ NodeTracerProvider, BatchSpanProcessor }, { OTLPTraceExporter }] = await Promise.all([
        import("@opentelemetry/sdk-trace-node"),
        import("@opentelemetry/exporter-trace-otlp-http"),
      ]);
      const base = normalized.replace(/\/+$/, "");
      const url = base.endsWith("/v1/traces") ? base : `${base}/v1/traces`;
      const provider = new NodeTracerProvider({
        spanProcessors: [new BatchSpanProcessor(new OTLPTraceExporter({ url }))],
      });
      provider.register();
      return {
        enabled: true,
        provider,
        shutdown: async () => {
          telemetryProviderPromise = null;
          await provider.shutdown().catch(() => {});
        },
      };
    })().catch((err) => {
      telemetryProviderPromise = null;
      console.warn("OTLP telemetry initialization skipped:", err?.message || err);
      return { enabled: false, shutdown: async () => {} };
    });
  }
  return telemetryProviderPromise;
}

function json(res, status, body) {
  res.writeHead(status, { "Content-Type": "application/json" });
  res.end(JSON.stringify(body));
}

const failure = (res, status, message) => json(res, status, { success: false, message });

const jwksCache = new Map();
const JWKS_TTL_MS = 5 * 60_000;
const JWKS_MIN_REFRESH_MS = 30_000;
const ALLOWED_ROLES = new Set(["ADMIN", "CONTENT_REVIEWER"]);

function parsePublicKeyFromJwk(jwk) {
  if (!jwk || jwk.kty !== "RSA") return null;
  try {
    return createPublicKey({ key: jwk, format: "jwk" });
  } catch {
    return null;
  }
}

async function resolveJwksKeys(jwksUrl, kid) {
  const now = Date.now();
  const cached = jwksCache.get(jwksUrl);
  if (cached) {
    const age = now - cached.fetchedAt;
    const hasKid = !kid || cached.keys.some((k) => k.kid === kid);
    if (age < JWKS_TTL_MS && (hasKid || age < JWKS_MIN_REFRESH_MS)) {
      return cached.keys;
    }
  }
  try {
    const resp = await fetch(jwksUrl, { signal: AbortSignal.timeout(5000) });
    if (!resp.ok) throw new Error(`JWKS HTTP ${resp.status}`);
    const body = await resp.json();
    const keys = (Array.isArray(body?.keys) ? body.keys : [])
      .map((jwk) => ({ kid: jwk.kid || null, key: parsePublicKeyFromJwk(jwk) }))
      .filter((entry) => entry.key !== null);
    jwksCache.set(jwksUrl, { keys, fetchedAt: now });
    return keys;
  } catch {
    return cached ? cached.keys : [];
  }
}

function verifyTokenClaimsAndSignature(parts, header, payload, signKey, rsaKeys) {
  const signingInput = `${parts[0]}.${parts[1]}`;
  const signature = Buffer.from(parts[2], "base64url");

  if (header.alg === "HS256") {
    if (!signKey) return { authorized: false, reason: "HS256 signing key is not configured on server" };
    const expected = createHmac("sha256", signKey).update(signingInput).digest();
    if (signature.length !== expected.length || !timingSafeEqual(expected, signature)) {
      return { authorized: false, reason: "JWT signature mismatch" };
    }
  } else if (header.alg === "RS256") {
    if (!rsaKeys.length) return { authorized: false, reason: "RS256 verification key is not configured on server" };
    const candidates = header.kid
      ? rsaKeys.filter((k) => !k.kid || k.kid === header.kid)
      : rsaKeys;
    const keysToTry = candidates.length ? candidates : rsaKeys;
    const verified = keysToTry.some(({ key }) => {
      try {
        const verifier = createVerify("RSA-SHA256");
        verifier.update(signingInput);
        verifier.end();
        return verifier.verify(key, signature);
      } catch {
        return false;
      }
    });
    if (!verified) return { authorized: false, reason: "JWT RS256 signature mismatch" };
  } else {
    return { authorized: false, reason: "Invalid JWT algorithm" };
  }

  const now = Math.floor(Date.now() / 1000);
  if (!Number.isFinite(payload?.exp) || payload.exp <= now || (payload.nbf != null && (!Number.isFinite(payload.nbf) || payload.nbf > now))) {
    return { authorized: false, reason: "Invalid JWT lifetime" };
  }
  const { JwtSettings__Issuer: issuer, JwtSettings__Audience: audience } = process.env;
  if ((issuer && payload.iss !== issuer) || (audience && ![payload.aud].flat().includes(audience))) {
    return { authorized: false, reason: "Invalid JWT issuer or audience" };
  }

  const rolesClaim =
    payload.roles ||
    payload.role ||
    payload["http://schemas.microsoft.com/ws/2008/06/identity/claims/role"];

  const roles = (Array.isArray(rolesClaim) ? rolesClaim : typeof rolesClaim === "string" ? [rolesClaim] : [])
    .map((r) => String(r).toUpperCase());
  const hasAllowedRole = roles.some((r) => ALLOWED_ROLES.has(r));

  if (!hasAllowedRole) {
    return { authorized: false, reason: "User does not have Administrator privileges (ADMIN or CONTENT_REVIEWER required)" };
  }

  return {
    authorized: true,
    user: payload,
    roles,
    isAdmin: roles.includes("ADMIN"),
    isContentReviewer: roles.includes("CONTENT_REVIEWER"),
  };
}

function getConfiguredRsaKeys(jwksUrl, jwksKeys = []) {
  const keys = [...jwksKeys];
  const publicKeyPem = process.env.JwtSettings__PublicKeyPem || process.env.JWT_PUBLIC_KEY;
  if (publicKeyPem) {
    try {
      keys.push({ kid: null, key: createPublicKey(publicKeyPem) });
    } catch {}
  }
  if (jwksUrl && jwksKeys.length === 0) {
    const cached = jwksCache.get(jwksUrl);
    if (cached) keys.push(...cached.keys);
  }
  return keys;
}

/**
 * Validate JWT token from Authorization header (HS256 and RS256/PEM or cached JWKS).
 */
export function verifyAdminAuth(req) {
  const authHeader = req.headers["authorization"] || req.headers["Authorization"];
  if (!authHeader || typeof authHeader !== "string" || !authHeader.startsWith("Bearer ")) {
    return { authorized: false, reason: "Missing or invalid Authorization header" };
  }

  const token = authHeader.slice(7).trim();
  const parts = token.split(".");
  if (parts.length !== 3) {
    return { authorized: false, reason: "Malformed JWT token" };
  }

  const signKey = process.env.JwtSettings__SignKey || process.env.JWT_SIGN_KEY;
  const publicKeyPem = process.env.JwtSettings__PublicKeyPem || process.env.JWT_PUBLIC_KEY;
  const jwksUrl = process.env.JwtSettings__JwksUrl || process.env.JWT_JWKS_URL;
  if (!signKey && !publicKeyPem && !jwksUrl) {
    return { authorized: false, reason: "JWT signing/verification key is not configured on server (fail-closed)" };
  }

  let header, payload;
  try {
    header = JSON.parse(Buffer.from(parts[0], "base64url").toString("utf8"));
    payload = JSON.parse(Buffer.from(parts[1], "base64url").toString("utf8"));
  } catch {
    return { authorized: false, reason: "Invalid JWT header or payload" };
  }

  const rsaKeys = getConfiguredRsaKeys(jwksUrl);
  return verifyTokenClaimsAndSignature(parts, header, payload, signKey, rsaKeys);
}

/**
 * Async JWT verification supporting live RS256 JWKS key resolution alongside HS256/PEM.
 */
export async function verifyAdminAuthAsync(req) {
  const authHeader = req.headers["authorization"] || req.headers["Authorization"];
  if (!authHeader || typeof authHeader !== "string" || !authHeader.startsWith("Bearer ")) {
    return { authorized: false, reason: "Missing or invalid Authorization header" };
  }

  const token = authHeader.slice(7).trim();
  const parts = token.split(".");
  if (parts.length !== 3) {
    return { authorized: false, reason: "Malformed JWT token" };
  }

  const signKey = process.env.JwtSettings__SignKey || process.env.JWT_SIGN_KEY;
  const publicKeyPem = process.env.JwtSettings__PublicKeyPem || process.env.JWT_PUBLIC_KEY;
  const jwksUrl = process.env.JwtSettings__JwksUrl || process.env.JWT_JWKS_URL;
  if (!signKey && !publicKeyPem && !jwksUrl) {
    return { authorized: false, reason: "JWT signing/verification key is not configured on server (fail-closed)" };
  }

  let header, payload;
  try {
    header = JSON.parse(Buffer.from(parts[0], "base64url").toString("utf8"));
    payload = JSON.parse(Buffer.from(parts[1], "base64url").toString("utf8"));
  } catch {
    return { authorized: false, reason: "Invalid JWT header or payload" };
  }

  let jwksKeys = [];
  if (header.alg === "RS256" && jwksUrl) {
    jwksKeys = await resolveJwksKeys(jwksUrl, header.kid);
  }
  const rsaKeys = getConfiguredRsaKeys(jwksUrl, jwksKeys);
  return verifyTokenClaimsAndSignature(parts, header, payload, signKey, rsaKeys);
}

/**
 * Creates the Generation HTTP Server.
 */
export function createServer(adapterOptions = {}) {
  const adapter = new GenerationAdapter(adapterOptions);
  const profile = adapterOptions.nativeProfile;
  const mode = adapter.mockMode ? "mock" : profile ? "native" : "evidence";
  const evidenceRunDir = adapterOptions.evidenceRunDir ?? process.env.GENERATION_EVIDENCE_RUN_DIR;
  const getEvidence = adapterOptions.getEvidence ?? (() => readMidtermEvidence(evidenceRunDir));
  void initTelemetry(adapterOptions.otlpEndpoint ?? process.env.OTEL_EXPORTER_OTLP_ENDPOINT);
  const tracer = trace.getTracer(SERVICE_NAME);

  const server = http.createServer((req, res) => {
    // Browser traffic and CORS go through YARP. This service listens on loopback.
    let pathname;
    try { pathname = new URL(req.url, "http://localhost").pathname; }
    catch { return failure(res, 400, "Invalid path."); }

    // Normalize path by stripping gateway prefix if present
    if (pathname.startsWith("/api-generation/")) {
      pathname = pathname.replace("/api-generation", "");
    } else if (pathname === "/api-generation") {
      pathname = "/";
    }

    // B03: Extract parent W3C traceparent context & correlation ID across gateway/services.
    const parentCtx = propagation.extract(context.active(), req.headers);
    const span = tracer.startSpan(`${req.method ?? "GET"} ${pathname}`, {
      attributes: {
        "http.request.method": req.method ?? "GET",
        "url.path": pathname,
        "generation.mode": mode,
      },
    }, parentCtx);
    const rawTraceId = span.spanContext().traceId;
    const tpParts = String(req.headers.traceparent || "").trim().split("-");
    const headerTraceId = tpParts.length >= 2 && /^[0-9a-f]{32}$/i.test(tpParts[1]) ? tpParts[1].toLowerCase() : "";
    const spanTraceId = (rawTraceId && !/^0+$/.test(rawTraceId)) ? rawTraceId : (headerTraceId || rawTraceId);
    const incomingCorr = String(req.headers["x-correlation-id"] || "").trim().slice(0, 128);
    const correlationId = incomingCorr || spanTraceId;
    span.setAttribute("correlation.id", correlationId);
    res.setHeader("X-Correlation-Id", correlationId);
    res.setHeader("X-Trace-Id", spanTraceId);
    let spanEnded = false;
    const endSpan = () => {
      if (!spanEnded) {
        spanEnded = true;
        span.end();
      }
    };
    res.once("finish", () => {
      span.setAttribute("http.response.status_code", res.statusCode);
      if (res.statusCode >= 500) span.setStatus({ code: SpanStatusCode.ERROR });
      endSpan();
    });
    res.once("close", endSpan);

    Promise.resolve(context.with(trace.setSpan(parentCtx, span), async () => {

    // Health check (liveness)
    if (pathname === "/health" || pathname === "/api/generation/health") {
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ status: "ok", timestamp: new Date().toISOString() }));
      return;
    }

    // B04: Readiness check (verifies mode dependencies, returning HTTP 503 if not ready)
    if (pathname === "/ready" || pathname === "/api/generation/ready") {
      let ready = true;
      let detail = "ok";
      if (mode === "evidence") {
        try {
          const ev = getEvidence();
          if (!ev || typeof ev !== "object") {
            ready = false;
            detail = "Evidence manifest returned empty";
          }
        } catch (err) {
          ready = false;
          detail = err?.message || "Evidence directory unavailable";
        }
      } else if (mode === "native") {
        ready = Boolean(profile && profile.provider && profile.model);
        detail = ready ? `${profile.provider}/${profile.model}` : "Native profile incomplete";
      }
      res.writeHead(ready ? 200 : 503, { "Content-Type": "application/json" });
      res.end(JSON.stringify({
        status: ready ? "ready" : "not_ready",
        ready,
        mode,
        detail,
        timestamp: new Date().toISOString(),
      }));
      return;
    }

    // Config endpoint (public or authenticated)
    if (pathname === "/config" || pathname === "/api/generation/config") {
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(
        JSON.stringify({
          supportedDomains: Object.keys(domainProfiles),
          domainProfiles,
          defaultDomain: "reading",
          defaultQuestionCount: 13,
          mode,
          allowedProviders: mode === "native"
            ? [{ id: "default", label: `${profile.provider}/${profile.model}` }]
            : [{ id: "default", label: mode === "mock" ? "Offline fixture" : "Historical evidence only" }],
        })
      );
      return;
    }

    // Auth verification for all job operations
    const auth = await verifyAdminAuthAsync(req);
    if (!auth.authorized) {
      res.writeHead(401, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ success: false, message: auth.reason || "Unauthorized" }));
      return;
    }

    if (req.method === "GET" && pathname === "/evidence") {
      try {
        const evidence = getEvidence();
        res.setHeader("Cache-Control", "no-store");
        return json(res, 200, { data: evidence });
      } catch (err) {
        console.error("Generation evidence unavailable:", err.message);
        return failure(res, 503, "Historical generation evidence is missing or failed verification.");
      }
    }

    const evidenceArtifact = pathname.match(/^\/(?:api\/generation\/)?evidence\/([a-zA-Z0-9_-]+)\/artifact$/);
    if (req.method === "GET" && evidenceArtifact) {
      res.setHeader("Cache-Control", "no-store");
      try {
        const artifact = readMidtermEvidence(evidenceRunDir, { artifactJobId: evidenceArtifact[1] });
        return artifact
          ? json(res, 200, { data: artifact })
          : failure(res, 404, "No pinned evidence artifact for this job.");
      } catch (err) {
        console.error("Generation evidence artifact unavailable:", err.message);
        return failure(res, 503, "Historical generation artifact is missing or failed verification.");
      }
    }

    // GET /jobs - list runs
    if (req.method === "GET" && (pathname === "/jobs" || pathname === "/api/generation/jobs")) {
      const runs = adapter.listRuns();
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ data: runs }));
      return;
    }

    // POST /jobs - start a new run
    if (req.method === "POST" && (pathname === "/jobs" || pathname === "/api/generation/jobs")) {
      if (mode === "evidence") return failure(res, 503, "New AI generation is disabled by the operator.");
      let body;
      try {
        let size = 0;
        const chunks = [];
        for await (const chunk of req) {
          size += chunk.length;
          if (size > 8192) return failure(res, 413, "Generation request is too large.");
          chunks.push(chunk);
        }
        body = JSON.parse(Buffer.concat(chunks));
      } catch {
        return failure(res, 400, "Invalid JSON request body.");
      }
      const topic = typeof body?.topic === "string" ? body.topic.trim() : "";
      if (!/^[\p{L}\p{N}][\p{L}\p{N} ,.'’()&:\-]{2,159}$/u.test(topic)) {
        return failure(res, 400, "Enter a plain academic topic (3–160 characters).");
      }
      const domain = body.domain ?? "reading";
      const domainProfile = typeof domain === "string" && Object.hasOwn(domainProfiles, domain) && domainProfiles[domain];
      if (!domainProfile || (body.questionCount != null && body.questionCount !== domainProfile.questionCount)) {
        return failure(res, 400, "Choose Reading (13 questions) or Grammar (10 questions).");
      }
      const requestedBy = auth.user?.sub ? String(auth.user.sub) : null;
      const maxPerAdmin = Math.max(1, Number(adapterOptions.maxPerAdmin ?? process.env.GENERATION_MAX_PER_ADMIN ?? 4) || 4);
      if (requestedBy) {
        const adminActiveCount = [...adapter.activeRuns.values()].filter(
          (r) => ["running", "queued"].includes(r.meta.status) && r.meta.requestedBy === requestedBy
        ).length;
        if (adminActiveCount >= maxPerAdmin) {
          return failure(res, 429, "Per-admin generation slot limit reached. Wait for active jobs to finish.");
        }
      }
      if (adapter.queuedCount >= adapter.maxQueue && adapter.runningCount >= adapter.maxConcurrent) {
        return failure(res, 429, "Generation queue is full. Wait for active jobs to finish.");
      }
      try {
        const run = await adapter.startRun({
          domain, topic, questionCount: domainProfile.questionCount,
          provider: profile?.provider ?? "default", model: profile?.model ?? "default",
          requestedBy,
        });
        return json(res, 201, { data: run });
      } catch (err) {
        if (err?.code === "QUEUE_FULL") {
          return failure(res, 429, "Generation queue is full. Wait for active jobs to finish.");
        }
        return failure(res, 503, "Could not start generation.");
      }
    }

    // Match /jobs/:id or /jobs/:id/*
    const jobMatch = pathname.match(/^\/(?:api\/generation\/)?jobs\/([a-zA-Z0-9_-]+)(?:\/(events|cancel|result|artifact))?$/);
    if (jobMatch) {
      const runId = jobMatch[1];
      const action = jobMatch[2];

      // SSE: /jobs/:id/events
      if (action === "events" && req.method === "GET") {
        const run = adapter.getRun(runId);
        if (!run) {
          res.writeHead(404, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Job not found" }));
          return;
        }

        res.writeHead(200, {
          "Content-Type": "text/event-stream",
          "Cache-Control": "no-cache, no-transform",
          Connection: "keep-alive",
        });

        const unsubscribe = adapter.subscribe(runId, (progress) => {
          if (res.writableEnded) return;
          res.write(`data: ${JSON.stringify(progress)}\n\n`);
          if (["completed", "failed", "cancelled"].includes(progress.status)) res.end();
        });

        if (!unsubscribe) res.end();
        res.on("close", () => unsubscribe?.());
        return;
      }

      // POST /jobs/:id/cancel
      if (action === "cancel" && req.method === "POST") {
        const success = await adapter.cancelRun(runId);
        res.writeHead(200, { "Content-Type": "application/json" });
        res.end(JSON.stringify({ success, message: success ? "Run cancelled" : "Unable to cancel run" }));
        return;
      }

      // GET /jobs/:id/result
      if (action === "result" && req.method === "GET") {
        const result = adapter.getResult(runId);
        if (!result) {
          res.writeHead(404, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Result not available for this run" }));
          return;
        }
        res.writeHead(200, { "Content-Type": "application/json", "Cache-Control": "no-store" });
        res.end(JSON.stringify({ data: result }));
        return;
      }

      // GET /jobs/:id/artifact
      if (action === "artifact" && req.method === "GET") {
        const run = adapter.getRun(runId);
        if (!run) {
          res.writeHead(404, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Job not found" }));
          return;
        }

        if (run.status !== "completed") return failure(res, 404, "Artifact is not available.");
        let content;
        try { content = adapter.readArtifact(runId); }
        catch { return failure(res, 404, "Artifact not found."); }
        res.writeHead(200, {
          "Content-Type": "application/json",
          "Content-Disposition": `attachment; filename="exam-${runId}.json"`,
          "Cache-Control": "no-store",
        });
        res.end(content);
        return;
      }

      // GET /jobs/:id - single run summary
      if (!action && req.method === "GET") {
        const run = adapter.getRun(runId);
        if (!run) {
          res.writeHead(404, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Job not found" }));
          return;
        }
        res.writeHead(200, { "Content-Type": "application/json" });
        res.end(JSON.stringify({ data: run }));
        return;
      }
    }

    res.writeHead(404, { "Content-Type": "application/json" });
    res.end(JSON.stringify({ success: false, message: "Endpoint not found" }));
    })).catch((err) => {
      span.recordException(err);
      span.setStatus({ code: SpanStatusCode.ERROR });
      if (!res.headersSent) failure(res, 500, "Internal server error.");
      else if (!res.writableEnded) res.end();
      endSpan();
    });
  });

  return { server, adapter };
}

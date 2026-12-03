import http from "node:http";
import { createHmac, timingSafeEqual } from "node:crypto";
import { domainProfiles, GenerationAdapter } from "./adapter.mjs";
import { readMidtermEvidence } from "../../benchmarks/midterm-evidence.mjs";

function json(res, status, body) {
  res.writeHead(status, { "Content-Type": "application/json" });
  res.end(JSON.stringify(body));
}

const failure = (res, status, message) => json(res, status, { success: false, message });

/**
 * Validate JWT token from Authorization header for the local prototype.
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

  // Fail-closed if signing key is not configured on server
  const signKey = process.env.JwtSettings__SignKey || process.env.JWT_SIGN_KEY;
  if (!signKey) {
    return { authorized: false, reason: "JWT signing key is not configured on server (fail-closed)" };
  }

  try {
    const header = JSON.parse(Buffer.from(parts[0], "base64url").toString("utf8"));
    if (header.alg !== "HS256") return { authorized: false, reason: "Invalid JWT algorithm" };
    const expected = createHmac("sha256", signKey).update(`${parts[0]}.${parts[1]}`).digest();
    const signature = Buffer.from(parts[2], "base64url");
    if (signature.length !== expected.length || !timingSafeEqual(expected, signature)) {
      return { authorized: false, reason: "JWT signature mismatch" };
    }
  } catch {
    return { authorized: false, reason: "Signature verification error" };
  }

  let payload;
  try {
    const rawPayload = Buffer.from(parts[1], "base64url").toString("utf8");
    payload = JSON.parse(rawPayload);
  } catch {
    return { authorized: false, reason: "Invalid JWT payload" };
  }

  const now = Math.floor(Date.now() / 1000);
  if (!Number.isFinite(payload?.exp) || payload.exp <= now || (payload.nbf != null && (!Number.isFinite(payload.nbf) || payload.nbf > now))) {
    return { authorized: false, reason: "Invalid JWT lifetime" };
  }
  const { JwtSettings__Issuer: issuer, JwtSettings__Audience: audience } = process.env;
  if ((issuer && payload.iss !== issuer) || (audience && ![payload.aud].flat().includes(audience))) {
    return { authorized: false, reason: "Invalid JWT issuer or audience" };
  }

  // Verify Admin role claim
  const rolesClaim =
    payload.roles ||
    payload.role ||
    payload["http://schemas.microsoft.com/ws/2008/06/identity/claims/role"];

  const roles = Array.isArray(rolesClaim) ? rolesClaim : typeof rolesClaim === "string" ? [rolesClaim] : [];
  const isAdmin = roles.some((r) => String(r).toUpperCase() === "ADMIN");

  if (!isAdmin) {
    return { authorized: false, reason: "User does not have Administrator privileges" };
  }

  return { authorized: true, user: payload };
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

  const server = http.createServer(async (req, res) => {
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

    // Health check
    if (pathname === "/health" || pathname === "/api/generation/health") {
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ status: "ok", timestamp: new Date().toISOString() }));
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
    const auth = verifyAdminAuth(req);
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
      if (mode === "native" && [...adapter.activeRuns.values()].some(run => run.meta.status === "running" || run.childProcess)) {
        return failure(res, 409, "Wait for the running job to finish.");
      }
      try {
        const run = await adapter.startRun({
          domain, topic, questionCount: domainProfile.questionCount,
          provider: profile?.provider ?? "default", model: profile?.model ?? "default",
        });
        return json(res, 201, { data: run });
      } catch {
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
  });

  return { server, adapter };
}

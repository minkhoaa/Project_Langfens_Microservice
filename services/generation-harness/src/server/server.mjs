import http from "node:http";
import { createHmac } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { GenerationAdapter } from "./adapter.mjs";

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
    const hmac = createHmac("sha256", signKey);
    hmac.update(`${parts[0]}.${parts[1]}`);
    const expectedSig = hmac.digest("base64url");
    if (expectedSig !== parts[2]) {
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

  // Check expiration
  if (payload.exp && typeof payload.exp === "number") {
    const now = Math.floor(Date.now() / 1000);
    if (payload.exp < now) {
      return { authorized: false, reason: "Token has expired" };
    }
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

  const server = http.createServer(async (req, res) => {
    // CORS headers
    res.setHeader("Access-Control-Allow-Origin", req.headers.origin || "*");
    res.setHeader("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
    res.setHeader("Access-Control-Allow-Headers", "Authorization, Content-Type, Accept, X-Feedback-Reasons, X-Feedback-Comment, Idempotency-Key");
    res.setHeader("Access-Control-Allow-Credentials", "true");

    if (req.method === "OPTIONS") {
      res.writeHead(204);
      res.end();
      return;
    }

    const parsedUrl = new URL(req.url, `http://${req.headers.host || "localhost"}`);
    let pathname = parsedUrl.pathname;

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
          supportedDomains: ["reading"],
          defaultDomain: "reading",
          defaultQuestionCount: 13,
          allowedProviders: [
            { id: "default", label: "Default (MiniMax-M2.7 Native Profile)" },
            { id: "minimax", label: "MiniMax", models: ["MiniMax-M2.7"] },
            { id: "anthropic", label: "Anthropic", models: ["claude-3-7-sonnet", "claude-3-5-sonnet"] },
            { id: "openai", label: "OpenAI", models: ["gpt-4o", "o3-mini"] },
          ],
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

    // GET /jobs - list runs
    if (req.method === "GET" && (pathname === "/jobs" || pathname === "/api/generation/jobs")) {
      const runs = adapter.listRuns();
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ data: runs }));
      return;
    }

    // POST /jobs - start a new run
    if (req.method === "POST" && (pathname === "/jobs" || pathname === "/api/generation/jobs")) {
      let bodyText = "";
      req.on("data", (chunk) => {
        bodyText += chunk.toString();
        if (bodyText.length > 50000) req.destroy();
      });

      req.on("end", async () => {
        let body;
        try {
          body = JSON.parse(bodyText);
        } catch {
          res.writeHead(400, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Invalid JSON request body" }));
          return;
        }

        if (!body.topic || typeof body.topic !== "string" || body.topic.trim().length < 3) {
          res.writeHead(400, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Topic is required (minimum 3 characters)" }));
          return;
        }

        if (body.domain && body.domain !== "reading") {
          res.writeHead(400, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Only 'reading' domain is currently supported" }));
          return;
        }

        const runMeta = await adapter.startRun({
          domain: "reading",
          topic: body.topic.trim(),
          questionCount: Number(body.questionCount) || 13,
          provider: body.provider || "default",
          model: body.model || "default",
        });

        res.writeHead(201, { "Content-Type": "application/json" });
        res.end(JSON.stringify({ data: runMeta }));
      });
      return;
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
          res.write(`data: ${JSON.stringify(progress)}\n\n`);
          if (progress.status === "completed" || progress.status === "failed" || progress.status === "cancelled") {
            // Keep stream open briefly then end
            setTimeout(() => {
              try {
                res.end();
              } catch {}
            }, 1000);
          }
        });

        req.on("close", () => {
          unsubscribe?.();
        });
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
        res.writeHead(200, { "Content-Type": "application/json" });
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

        const workspaceDir = join(adapter.runsDir, runId);
        const artifactPath = join(workspaceDir, "exam.json");

        // Prevent path traversal
        if (!resolve(artifactPath).startsWith(resolve(adapter.runsDir))) {
          res.writeHead(403, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Forbidden path" }));
          return;
        }

        if (!existsSync(artifactPath)) {
          res.writeHead(404, { "Content-Type": "application/json" });
          res.end(JSON.stringify({ success: false, message: "Artifact not found" }));
          return;
        }

        const content = readFileSync(artifactPath, "utf8");
        res.writeHead(200, {
          "Content-Type": "application/json",
          "Content-Disposition": `attachment; filename="exam-${runId}.json"`,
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

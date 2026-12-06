#!/usr/bin/env node
import { execFileSync } from "node:child_process";
import { existsSync, readdirSync } from "node:fs";
import { delimiter, dirname, join } from "node:path";
import { cliPath, harnessRoot } from "./runtime.mjs";

// ponytail: auto-build workspace dist once when missing so Aspire/CLI starts cleanly after clean
const missingDist = !existsSync(cliPath) || readdirSync(join(harnessRoot, "packages"), { withFileTypes: true })
  .filter((d) => d.isDirectory())
  .some((d) => !existsSync(join(harnessRoot, "packages", d.name, "dist/index.js")));
if (missingDist) {
  const nodeDir = dirname(process.execPath);
  const npmName = process.platform === "win32" ? "npm.cmd" : "npm";
  const npmBin = existsSync(join(nodeDir, npmName)) ? join(nodeDir, npmName) : npmName;
  execFileSync(npmBin, ["run", "build"], {
    cwd: harnessRoot,
    stdio: "inherit",
    env: { ...process.env, PATH: `${nodeDir}${delimiter}${process.env.PATH ?? ""}` },
  });
}

const { createServer } = await import("../src/server/server.mjs");

const port = Number(process.env.PORT || process.env.GENERATION_SERVICE_PORT || 5050);
const runtimeDir = process.env.GENERATION_HARNESS_RUNTIME_DIR || join(harnessRoot, ".runtime");
const mode = process.env.GENERATION_SERVER_MODE ?? "evidence";
const provider = process.env.GENERATION_SERVER_PROVIDER;
const model = process.env.GENERATION_SERVER_MODEL;
if (!["evidence", "mock", "native"].includes(mode)) throw new Error("Invalid generation server mode");
if (mode === "native" && (!provider || !model || process.env.GENERATION_HARNESS_OFFLINE !== "0")) {
  throw new Error("Native mode requires an approved server provider/model and explicit GENERATION_HARNESS_OFFLINE=0");
}
const { server, adapter } = createServer({
  mockMode: mode === "mock", runsDir: join(runtimeDir, `server-${mode}`),
  nativeProfile: mode === "native" ? { provider, model } : undefined,
});

const host = process.env.HOST || "127.0.0.1";
server.listen(port, host, () => {
  console.log(`Langfens Generation (${mode}) on http://${host}:${server.address().port}`);
});

for (const signal of ["SIGINT", "SIGTERM", "SIGHUP"]) {
  process.once(signal, () => {
    server.close();
    for (const id of adapter.activeRuns.keys()) void adapter.cancelRun(id);
  });
}

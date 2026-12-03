#!/usr/bin/env node
import { join } from "node:path";
import { createServer } from "../src/server/server.mjs";
import { harnessRoot } from "./runtime.mjs";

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

server.listen(port, "127.0.0.1", () => {
  console.log(`Langfens Generation (${mode}) on http://127.0.0.1:${server.address().port}`);
});

for (const signal of ["SIGINT", "SIGTERM", "SIGHUP"]) {
  process.once(signal, () => {
    server.close();
    for (const id of adapter.activeRuns.keys()) void adapter.cancelRun(id);
  });
}

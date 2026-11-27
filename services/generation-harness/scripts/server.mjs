#!/usr/bin/env node
import { join } from "node:path";
import { createServer } from "../src/server/server.mjs";
import { harnessRoot } from "./runtime.mjs";

const port = Number(process.env.PORT || process.env.GENERATION_SERVICE_PORT || 5050);
const runtimeDir = process.env.GENERATION_HARNESS_RUNTIME_DIR || join(harnessRoot, ".runtime");
const { server } = createServer({ mockMode: true, runsDir: join(runtimeDir, "server-mock") });

server.listen(port, "127.0.0.1", () => {
  console.log(`Langfens mock Generation Adapter on http://127.0.0.1:${server.address().port}`);
});

for (const signal of ["SIGINT", "SIGTERM", "SIGHUP"]) {
  process.on(signal, () => {
    console.log(`Received ${signal}, stopping Generation Adapter...`);
    server.close(() => process.exit(0));
  });
}

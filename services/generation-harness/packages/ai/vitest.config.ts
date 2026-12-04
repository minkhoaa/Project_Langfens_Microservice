import { fileURLToPath } from "node:url";
import { defineConfig } from "vitest/config";

const offlineSetup = fileURLToPath(new URL("../../test/offline.mjs", import.meta.url));

export default defineConfig({
	test: {
		globals: true,
		environment: "node",
		testTimeout: 30000,
		reporters: process.env.GITHUB_ACTIONS ? ["dot", "github-actions"] : ["dot"],
		silent: "passed-only",
		setupFiles: [offlineSetup],
		exclude: [
			"**/*e2e*.test.ts",
			"**/*live*.test.ts",
			"**/openai-responses-tool-result-images.test.ts",
			"**/node_modules/**",
			"**/dist/**",
		],
	},
});

import { afterEach, describe, expect, it } from "vitest";
import { findEnvKeys, getEnvApiKey } from "../src/env-api-keys.ts";

const originalGroqApiKey = process.env.GROQ_API_KEY;

afterEach(() => {
	if (originalGroqApiKey === undefined) {
		delete process.env.GROQ_API_KEY;
	} else {
		process.env.GROQ_API_KEY = originalGroqApiKey;
	}
});

describe("environment API keys", () => {
	it("resolves Groq credentials from GROQ_API_KEY", () => {
		process.env.GROQ_API_KEY = "groq-test-key";

		expect(findEnvKeys("groq")).toEqual(["GROQ_API_KEY"]);
		expect(getEnvApiKey("groq")).toBe("groq-test-key");
	});

	it("returns undefined for OAuth-only openai-codex and unknown providers", () => {
		expect(findEnvKeys("openai-codex")).toBeUndefined();
		expect(getEnvApiKey("openai-codex")).toBeUndefined();
		expect(findEnvKeys("unknown-provider")).toBeUndefined();
		expect(getEnvApiKey("unknown-provider")).toBeUndefined();
	});
});

import { describe, expect, it } from "vitest";
import { getModel, getSupportedThinkingLevels } from "../src/compat.ts";

describe("getSupportedThinkingLevels", () => {
	it.each([
		"gpt-5.6-sol",
		"gpt-5.6-terra",
		"gpt-5.6-luna",
		"gpt-6-astra",
		"gpt-6-sol",
		"gpt-6-luna",
		"gpt-6.1-sol",
	] as const)("includes xhigh for openai-codex %s models", (modelId) => {
		const model = getModel("openai-codex", modelId);
		expect(model).toBeDefined();
		expect(getSupportedThinkingLevels(model!)).toContain("xhigh");
	});

	it("does not support off for openai-codex GPT-6.1 Sol", () => {
		const model = getModel("openai-codex", "gpt-6.1-sol");
		expect(model).toBeDefined();
		expect(getSupportedThinkingLevels(model!)).toEqual(["minimal", "low", "medium", "high", "xhigh", "max"]);
		expect(model!.thinkingLevelMap?.off).toBeNull();
	});

	it.each([
		["gpt-6-sol", { input: 2, output: 10, cacheRead: 0.2, cacheWrite: 2.5 }, 272000],
		["gpt-6-luna", { input: 0.1, output: 0.5, cacheRead: 0.01, cacheWrite: 0.125 }, 272000],
		["gpt-6.1-sol", { input: 2, output: 10, cacheRead: 0.1, cacheWrite: 2.5 }, 500000],
	] as const)("includes official metadata for openai-codex %s", (modelId, cost, codexContextWindow) => {
		const model = getModel("openai-codex", modelId);
		expect(model).toMatchObject({
			input: ["text", "image"],
			cost: {
				...cost,
				tiers: [
					{
						inputTokensAbove: 272000,
						input: cost.input * 2,
						output: cost.output * 1.5,
						cacheRead: cost.cacheRead * 2,
						cacheWrite: cost.cacheWrite * 2,
					},
				],
			},
			contextWindow: codexContextWindow,
			maxTokens: 128000,
			compat: {
				supportsAdditionalTools: true,
				supportsMidConvoSystemMessages: true,
				supportsOpenAIGrammarTools: true,
				supportsToolSearch: true,
			},
		});
	});
});

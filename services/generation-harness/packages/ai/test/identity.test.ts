import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { stream as streamCompletions, streamSimple as streamSimpleCompletions } from "../src/api/openai-completions.ts";
import { createModels, createProvider } from "../src/models.ts";
import type { ClientIdentity, FetchFunction, Model, ProviderHeaders } from "../src/types.ts";
import {
	formatUserAgent,
	getAttributionHeaders,
	getIdentityHeaders,
	mergeClientIdentity,
	GENERATION_ATTRIBUTION,
	withClientIdentity,
} from "../src/utils/identity.ts";
import { normalizeContext } from "../src/utils/transcript.ts";
import { GENERATION_AI_VERSION } from "../src/utils/version.ts";

const runtime = `node/${process.version}`;

function completionsModel(provider: string, baseUrl: string, headers?: Record<string, string>) {
	return {
		id: "test-model",
		name: "Test Model",
		api: "openai-completions",
		provider,
		baseUrl,
		reasoning: false,
		input: ["text"],
		cost: { input: 0, output: 0, cacheRead: 0, cacheWrite: 0 },
		contextWindow: 128000,
		maxTokens: 4096,
		...(headers ? { headers } : {}),
	} satisfies Model<"openai-completions">;
}

function capturingFetch(): { fetch: FetchFunction; headers: () => Headers } {
	let captured: Headers | undefined;
	const fetch: FetchFunction = async (input, init) => {
		captured = new Request(input, init).headers;
		const chunks = [
			{ id: "chatcmpl-identity", choices: [{ delta: { content: "ok" }, finish_reason: null, index: 0 }] },
			{
				id: "chatcmpl-identity",
				choices: [{ delta: {}, finish_reason: "stop", index: 0 }],
				usage: { prompt_tokens: 1, completion_tokens: 1 },
			},
		];
		const body = `${chunks.map((chunk) => `data: ${JSON.stringify(chunk)}`).join("\n\n")}\n\ndata: [DONE]\n\n`;
		return new Response(body, { status: 200, headers: { "content-type": "text/event-stream" } });
	};
	return {
		fetch,
		headers: () => {
			if (!captured) throw new Error("no request was sent");
			return captured;
		},
	};
}

const context = normalizeContext({ messages: [{ role: "user", content: "hello", timestamp: 1 }] });

describe("client identity", () => {
	it("keeps the version constant in sync with package.json", () => {
		const pkg = JSON.parse(readFileSync(new URL("../package.json", import.meta.url), "utf8")) as { version: string };
		expect(GENERATION_AI_VERSION).toBe(pkg.version);
	});

	it("formats user agents", () => {
		expect(formatUserAgent()).toBe(`generation-harness/${GENERATION_AI_VERSION} (${process.platform}; ${runtime}; ${process.arch})`);
		expect(formatUserAgent({ version: "9.9.9" })).toBe(`generation-harness/9.9.9 (${process.platform}; ${runtime}; ${process.arch})`);
		expect(formatUserAgent({ userAgent: "short", version: "9.9.9" })).toBe("generation-harness");
		expect(formatUserAgent({ userAgent: { custom: "acme/1.0" } })).toBe("acme/1.0");
	});

	it("merges identities field by field", () => {
		expect(mergeClientIdentity(undefined, undefined)).toBeUndefined();
		expect(
			mergeClientIdentity(
				{ attribution: GENERATION_ATTRIBUTION, userAgent: "short" },
				{ attribution: undefined, version: "1.0.0" },
			),
		).toEqual({ attribution: GENERATION_ATTRIBUTION, userAgent: "short", version: "1.0.0" });
		expect(mergeClientIdentity({ attribution: GENERATION_ATTRIBUTION }, { attribution: null })).toEqual({
			attribution: null,
		});
	});

	it("sends default User-Agent without third-party attribution headers", () => {
		const groq = { provider: "groq", baseUrl: "https://api.groq.com/openai/v1" };
		expect(getAttributionHeaders(groq)).toEqual({});
		expect(getAttributionHeaders(groq, { attribution: GENERATION_ATTRIBUTION })).toEqual({});
		expect(getIdentityHeaders(groq)).toEqual({ "User-Agent": formatUserAgent() });
	});
});

describe("client identity in requests", () => {
	it("applies the identity below model and request headers", async () => {
		const capture = capturingFetch();
		const model = completionsModel("groq", "https://api.groq.com/openai/v1", {
			"X-Model-Header": "model-value",
		});
		await streamCompletions(model, context, {
			apiKey: "key",
			fetch: capture.fetch,
			identity: { userAgent: "short" },
			headers: { "X-Request-Header": "req-value" } as ProviderHeaders,
		}).result();

		const headers = capture.headers();
		expect(headers.get("user-agent")).toBe("generation-harness");
		expect(headers.get("x-model-header")).toBe("model-value");
		expect(headers.get("x-request-header")).toBe("req-value");
	});

	it("merges request identity over Models and wrapper identities", async () => {
		const model = completionsModel("groq", "https://api.groq.com/openai/v1");
		const models = createModels({ identity: { userAgent: "short" } });
		models.setProvider(
			createProvider({
				id: "groq",
				auth: { apiKey: { name: "Test", resolve: async () => ({ auth: { apiKey: "key" } }) } },
				models: [model],
				api: { stream: streamCompletions, streamSimple: streamSimpleCompletions },
			}),
		);
		const send = async (target: typeof models, identity?: ClientIdentity) => {
			const capture = capturingFetch();
			await target.streamSimple(model, context, { fetch: capture.fetch, identity }).result();
			return capture.headers();
		};

		expect((await send(models)).get("user-agent")).toBe("generation-harness");
		const wrapped = withClientIdentity(models, { userAgent: { custom: "wrapper/1.0" } });
		expect((await send(wrapped)).get("user-agent")).toBe("wrapper/1.0");
		expect((await send(wrapped, { userAgent: { custom: "request/2.0" } })).get("user-agent")).toBe("request/2.0");
		wrapped.deleteProvider("groq");
		expect(models.getProvider("groq")).toBeUndefined();
	});
});

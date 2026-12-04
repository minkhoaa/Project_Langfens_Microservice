// Generated model catalog for retained Langfens providers (groq, openai-codex).

import { GROQ_CLASSIFIER_MODELS, GROQ_IMAGE_MODELS, GROQ_MODELS } from "./providers/groq.models.ts";
import { OPENAI_CODEX_CLASSIFIER_MODELS, OPENAI_CODEX_IMAGE_MODELS, OPENAI_CODEX_MODELS } from "./providers/openai-codex.models.ts";

export const MODELS: {
	readonly "groq": typeof GROQ_MODELS;
	readonly "openai-codex": typeof OPENAI_CODEX_MODELS;
} = {
	"groq": GROQ_MODELS,
	"openai-codex": OPENAI_CODEX_MODELS,
};

export const IMAGE_MODELS: {
	readonly "groq": typeof GROQ_IMAGE_MODELS;
	readonly "openai-codex": typeof OPENAI_CODEX_IMAGE_MODELS;
} = {
	"groq": GROQ_IMAGE_MODELS,
	"openai-codex": OPENAI_CODEX_IMAGE_MODELS,
};

export const CLASSIFIER_MODELS: {
	readonly "groq": typeof GROQ_CLASSIFIER_MODELS;
	readonly "openai-codex": typeof OPENAI_CODEX_CLASSIFIER_MODELS;
} = {
	"groq": GROQ_CLASSIFIER_MODELS,
	"openai-codex": OPENAI_CODEX_CLASSIFIER_MODELS,
};

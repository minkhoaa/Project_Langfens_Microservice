import type { ClientIdentity } from "generation-ai";
import { VERSION } from "../config.ts";
import type { SettingsManager } from "./settings-manager.ts";

/**
 * How generation-harness requests identify to providers: a detailed `User-Agent` with the harness version.
 * Telemetry attribution is disabled.
 */
export function getClientIdentity(_settingsManager?: SettingsManager): ClientIdentity {
	return {
		userAgent: "detailed",
		version: VERSION,
		attribution: null,
	};
}

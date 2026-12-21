# Harness configuration CLI

Headless CLI and `/config` slash-command configuration for the Langfens exam-generation harness.

From `services/generation-harness/`:

```sh
npm run start:reading -- --mode rpc     # Reading extension + Subagents + /config over RPC
npm run start:grammar -- --mode rpc     # Grammar extension + Subagents + /config over RPC
npm run config                          # JSON preferences + resource inventory; no model call
npm run config -- --local               # Project scope (.generation/settings.json)
npm run config -- --show                # JSON summary including roles, agents, and tools
npm run config -- --resources           # native resource inventory, without executing it
npm run config -- --paths
npm run config -- --validate            # settings only, no credential/model catalog read
npm run config -- --creds               # configured provider metadata only (never prints secrets)
```

Within RPC/headless sessions use `/config`, `/config local`, `/config full` or `/config creds`. It is a native extension command, not a model tool. An explicit `--cwd` overrides the working directory; `--no-extensions` disables launcher extensions. Native project trust remains in effect; the alias never auto-approves a project or starts inference.

## Settings and credentials

- Project overrides: `.generation/settings.json` (created only on an explicit edit).
- Isolated user settings: `.runtime/agent/settings.json`.
- Provider keys: `.runtime/agent/auth.json`; only provider/type metadata is displayed.
- Custom provider/model endpoints: `.runtime/agent/models.json`; see `models.example.json` for a placeholder-only example, which is not loaded automatically.
- `GENERATION_HARNESS_RUNTIME_DIR` selects a different runtime. `/config` launched through the launcher retains the harness configuration root even when its working CWD differs.

```sh
npm run config -- --set defaultProvider openai-codex
npm run config -- --set defaultModel gpt-6-luna
npm run config -- --set defaultThinkingLevel high
npm run config -- --scope project --set retry.enabled false
npm run config -- --unset defaultModel
```

For ChatGPT/Codex account login, run `npm run config -- --login openai-codex` in an interactive terminal. This reuses the native browser PKCE or device-code OAuth flow without starting a model session or inference. The browser URL is printed for you to open; Ctrl+C/EOF cancels. Tokens are saved only in the selected runtime's `agent/auth.json`, never printed. Use `--logout openai-codex` to remove the saved local credential (no remote revocation). For profile-scoped credentials, set `GENERATION_HARNESS_RUNTIME_DIR="$PWD/.runtime/reading"` before running the command.

For Groq API keys, supply `GROQ_API_KEY` or run `npm run config -- --set-key groq <KEY>` (and `--unset-key groq` to remove). Key writes are local, mode-0600 atomic replacements; symlink escapes/corrupt credential files fail rather than silently overwrite them. Do not use real keys in tests. Config never imports global host credentials or syncs host keys.

Native resource discovery runs in a sanitized, filesystem-permission-bounded metadata worker, with no network, installation, child execution, resource imports or model/session creation. Changing settings affects a later native launch/reload. Local runtime separation is not filesystem isolation, consumer compatibility, IELTS quality or permission for paid inference/production operations.

## Verification

```sh
GENERATION_HARNESS_OFFLINE=1 node --test test/config.test.mjs test/config-resources.test.mjs test/config-restoration.test.mjs test/config-login.test.mjs
GENERATION_HARNESS_OFFLINE=1 npm test
GENERATION_HARNESS_OFFLINE=1 node --test .generation/reading/test/*.test.mjs
```

Fixtures use disposable project/runtime directories, synthetic credentials, the existing offline guard and native virtual-terminal/SDK/RPC paths. No global credential discovery, real-provider test or production mutation is required.

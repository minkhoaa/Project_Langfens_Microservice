# Langfens Harness

Independent headless Node.js exam-generation harness with a native agent loop, JSON-lines RPC, HTTP Admin server, and Subagents delegation. Requires Node.js 22.19 or newer.

## Architecture

| Workspace | Purpose |
| --- | --- |
| `generation-harness-core` | Sessions, configuration, native extensions, headless print/JSON/RPC and four built-in tools: `read`, `bash`, `edit`, `write` |
| `generation-subagents` | Agent discovery, isolated child sessions, single/parallel delegation and native workflows |
| `generation-agent-core` | Agent loop, messages and tool execution |
| `generation-ai` | Streamlined provider/model APIs (`openai-codex` OAuth, `groq` API key, `faux` offline mock) |

`scripts/run.mjs` launches the local Core bundle, native Subagents and the headless `/config` command extension. See [Subagents documentation](packages/generation-subagents/README.md) for delegation and configuration.

IELTS specifications and passive test vectors live in [`.generation/contracts/`](.generation/contracts/README.md). The independent [Reading extension](.generation/reading/README.md) is loaded by `npm run start:reading`; it selects a minimal Academic Reading author profile with seven native domain tools and two native review specialists, not a coordinator. Schema validity alone does not establish semantic correctness or consumer compatibility.

## Commands

Run from `services/generation-harness/`:

```sh
npm ci
npm run build
npm run typecheck
GENERATION_HARNESS_OFFLINE=1 npm test
GENERATION_HARNESS_OFFLINE=1 npm run smoke

npm run start:rpc
npm run start:reading -- --mode rpc
npm run start:grammar -- --mode rpc
npm run start:server
npm run config -- --show
npm run dev
```

Build creates both the SDK modules and the bundled CLI. `npm run dev` uses the TypeScript source entry. Dependency installation requires available packages or a populated local cache; the offline test flag is not an installation mechanism.

## Offline testing and safety

- Tests must use `GENERATION_HARNESS_OFFLINE=1` and the `test/offline.mjs` bootstrap, which removes ambient provider credentials and blocks external fetch, HTTP(S), TCP, TLS and WebSocket connections. Loopback mock servers remain permitted.
- AI test credentials are explicitly registered in-memory fixtures, not host credential files. Default AI test configuration excludes live-provider suites.
- Use disposable runtime directories for subprocess tests. Never import host credentials, refresh real tokens or run live inference as a test.
- The offline startup flag controls startup network operations; it is not a sandbox or a substitute for the test network guard.
- Offline/mock results do not authorize paid inference, database access, publication or deployment.

## Runtime isolation

Configuration, credentials, sessions, installed packages and scratch workspaces use `.runtime/`, or the directory selected by `GENERATION_HARNESS_RUNTIME_DIR`. The launcher invokes workspace-owned Core/Subagents entries and isolates their configuration from global Pi installations.

The shell tool retains the system `PATH` for local commands. Runtime path/configuration isolation is not a filesystem or process sandbox for tools or explicitly loaded extensions.

## Provider & Model Configuration

`npm run config` inspects and updates isolated harness settings, resource filters, and credentials from the CLI (JSON output, no interactive TUI). Use `--scope project` (or `--local`) for `.generation/settings.json` overrides and default `--scope user` for `.runtime/agent/settings.json`. See [configuration usage](.generation/config/README.md) for CLI flags, paths and safety boundaries.

`npm run start:reading` and `npm run start:grammar` use separate `.runtime/{reading,grammar}/` state/workspaces, domain system prompts and tool allowlists, and domain-only native specialist discovery.

Supported model providers:
1. **`openai-codex`** — ChatGPT / Codex OAuth (browser PKCE or headless device-code flow)
2. **`groq`** — Groq API key (`GROQ_API_KEY` or `npm run config -- --set-key groq <KEY>`)
3. **`faux`** — Deterministic offline mock provider for tests (`GENERATION_HARNESS_OFFLINE=1`)

Local credentials are stored under `.runtime/agent/auth.json` in the default runtime.

### ChatGPT / Codex account login

Uses the native OAuth PKCE / device-code flow:

```sh
npm run config -- --login openai-codex   # choose browser or headless device-code login
npm run config -- --creds               # metadata only, never prints tokens
npm run config -- --logout openai-codex # remove local credential; does not revoke it remotely
```

Standalone browser login prints a URL to open; the native flow accepts the callback on port 1455 or a pasted authorization code/redirect URL. Ctrl+C cancels. Login does not change your default model or start inference.

For profile-scoped credentials, set `GENERATION_HARNESS_RUNTIME_DIR="$PWD/.runtime/reading"` before running `npm run config -- --login openai-codex`. No global host credentials are read or copied.

| Provider | Authentication |
| --- | --- |
| ChatGPT / Codex (`openai-codex`) | `npm run config -- --login openai-codex` (OAuth stored in `.runtime/agent/auth.json`) |
| Groq (`groq`) | `GROQ_API_KEY` or `npm run config -- --set-key groq <KEY>` |

Provider configuration is not permission to run paid inference.

## Limitations

- `npm run start:server` serves the Langfens Admin integration on loopback. Default `evidence` revalidates pinned historical runs; `mock` uses fixtures; `native` requires an explicitly approved server model and offline-mode override. Development Gateway enforces Admin access; no mode can publish or import generated content. Native tests use offline faux providers.
- The default Core tool set is exactly `read`, `bash`, `edit`, `write`. Native Subagents registers its own delegation/supervision tools separately.
- Static model catalogs may remain available while startup network access is disabled.

## Source and licenses

Original MIT license notices are retained in `LICENSE` and workspace license files.

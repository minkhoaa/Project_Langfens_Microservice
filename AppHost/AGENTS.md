# AppHost
`Program.cs` owns Aspire's resource graph and dynamic endpoint injection.

- `WithComposeEnvFile(name)` loads `deploy/envs/<name>.env`; preserve graph-owned exclusions.
- Use `WithRabbitMqEnv` with broker references, secret parameters and `WaitFor` dependencies.
- Preserve legacy connection mappings: auth needs `ConnectionStrings__auth-redis`; writing needs `CONNECTIONSTRING__WRITING`.
- Set the secret Aspire parameter `Parameters:exam-internal-api-key` (via `deploy/envs/apphost.env` `Parameters__exam-internal-api-key`, `AppHost/.env`, `.env`, `EXAMSERVICE__INTERNAL__API__KEY` in `deploy/envs/{exam,attempt}.env`, or environment); AppHost injects the same `EXAMSERVICE__INTERNAL__API__KEY` into exam and attempt. No placeholder key is supplied.
- Named `http`/`grpc` endpoints must match gateway destination overrides and attempt's exam HTTP/gRPC addresses; exam uses `Kestrel__HttpPort` / `Kestrel__GrpcPort` outside Aspire.
- AI waits for Ollama's BGE-M3 initialization; chat and embeddings use different providers.
- Discover live URLs from Aspire; point the external frontend's `NEXT_PUBLIC_GATEWAY_URL` at the gateway.
- Wave P2-B `p2b_prod_conformer` runs in ai-service by default (set `PRONUNCIATION_ENGINE=ens3` to roll back, or `p2b_e2e_u16` for E2E). The graph mounts `services/ai-service/models/koel-ens3` read-only at `/app/models/koel-ens3` (`ENS3_MODEL_HOST_DIR`, supplies base Koel weights and ENS3 fallback) and `services/ai-service/models/koel0-18k-v2` read-only at `/app/models/koel0-18k-v2` (`P2B_MODEL_HOST_DIR`). Set the secret `Parameters:pronunciation-internal-api-key` (at least 32 characters) through environment, AppHost parameters, or the local env files. The graph shares it between ai-service and speaking-service and sets both Hugging Face offline flags.
- `LangfensDemo__EnableGenerationHarness=true` enables the separate generation demo in Development. Use isolated tests to verify the graph and Speaking changes.

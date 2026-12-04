# API gateway
YARP routes/clusters live in `appsettings.json`; JWT/CORS and proxy clients in `Program.cs`.

- Preserve `/api-<service>/` and direct `/api/...` routes with their distinct prefix transforms.
- Check downstream paths, not just route matches; cluster/destination IDs must match AppHost overrides.
- Authentication middleware does not protect every route: inspect route policies and downstream authorization.
- `/api-ai` requires a User/Admin JWT except for `GET /api-ai/health`. Set the same private, random ASCII `GATEWAY_INTERNAL_AUTH_SECRET` on the gateway and AI service and enable `REQUIRE_GATEWAY_AUTH=true` on AI. For Compose, set the secret in the shell or Compose `.env`; for Aspire, set `Parameters__gateway-internal-auth-secret`. Keep the downstream AI endpoint on a trusted network.
- Internal does not imply authenticated; do not expose answer-bearing exam delivery through new proxy routes.
- Preserve pooled connection lifetime/DNS refresh; verify changed paths and unauthorized responses with isolated downstreams.
- Keep YARP's forwarded-URI logs below the configured threshold. Speaking WebSocket clients may pass JWTs in the query string.

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using CommunityToolkit.Aspire.MassTransit.RabbitMQ;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = DistributedApplication.CreateBuilder(args);
builder.Configuration.AddAppHostEnvDefaults();

// ── Shared infra ──────────────────────────────────────────────────────────
// RabbitMQ: declare credentials as parameters so we can both hand them to
// AddRabbitMQ and reuse them when pushing the discrete RABBITMQ__USERNAME /
// RABBITMQ__PASSWORD env vars to services. Without explicit parameters,
// Aspire only materializes UserNameParameter/PasswordParameter later in the
// pipeline and they read as null at AddProject-time.
var rabbitUser = builder.AddParameter("rabbitmq-user", "guest");
var rabbitPass = builder.AddParameter("rabbitmq-password", "guest", secret: true);
var rabbitmq = builder.AddRabbitMQ("rabbitmq", userName: rabbitUser, password: rabbitPass)
    .WithManagementPlugin();

// Single shared Redis instance. The auth-service still uses Aspire's
// AddRedisClient("auth-redis") which looks up ConnectionStrings__auth-redis,
// so we explicitly inject that key onto the auth resource below.
var redis = builder.AddRedis("redis");

var qdrant = builder.AddContainer("qdrant", "qdrant/qdrant", "latest")
    .WithHttpEndpoint(targetPort: 6333, name: "http")
    .WithVolume("qdrant-data", "/qdrant/storage")
    .WithLifetime(ContainerLifetime.Persistent);

var minioUser = builder.AddParameter("minio-root-user", "langfensminio");
var minioPass = builder.AddParameter("minio-root-password", "langfensminiosecret", secret: true);
var minioKmsKey = builder.AddParameter("minio-kms-secret-key", "langfens-audio-key:bGFuZ2ZlbnMtZGV2LWttcy1rZXktMzItYnl0ZXMtb2s=", secret: true);
var minio = builder.AddContainer("minio", "bitnamilegacy/minio", "latest")
    .WithHttpEndpoint(targetPort: 9000, name: "http")
    .WithContainerRuntimeArgs("--user", "0")
    .WithEnvironment("MINIO_ROOT_USER", minioUser)
    .WithEnvironment("MINIO_ROOT_PASSWORD", minioPass)
    .WithEnvironment("MINIO_KMS_SECRET_KEY", minioKmsKey)
    .WithEnvironment("MINIO_API_PORT_NUMBER", "9000")
    .WithEnvironment("MINIO_CONSOLE_PORT_NUMBER", "9001")
    .WithVolume("minio-data", "/bitnami/minio/data")
    .WithLifetime(ContainerLifetime.Persistent);

var minioInit = builder.AddContainer("minio-init", "bitnamilegacy/minio-client", "latest")
    .WithEnvironment("MC_CONFIG_DIR", "/tmp/.mc")
    .WithEnvironment("MINIO_ENDPOINT", minio.GetEndpoint("http"))
    .WithEnvironment("MINIO_ROOT_USER", minioUser)
    .WithEnvironment("MINIO_ROOT_PASSWORD", minioPass)
    .WithEntrypoint("/bin/sh")
    .WithArgs("-c", "i=0; until mc alias set myminio \"$MINIO_ENDPOINT\" \"$MINIO_ROOT_USER\" \"$MINIO_ROOT_PASSWORD\" >/dev/null 2>&1 || [ $i -ge 30 ]; do i=$((i+1)); sleep 1; done; mc mb --ignore-existing myminio/langfens-audio && mc anonymous set none myminio/langfens-audio && (mc ilm rule ls myminio/langfens-audio | grep -qiE 'Expiration|Enabled' || mc ilm rule add --expire-days 1 myminio/langfens-audio)")
    .WaitFor(minio);

// Ollama: chat/grading default to Groq (USE_OLLAMA=false), but EMBEDDINGS are
// always served by Ollama, so bge-m3 must be present or all RAG features
// (writing compare, grammar explain/search) 404. Persist the volume and pull
// bge-m3 via a one-shot init that ai-service waits for.
var ollama = builder.AddContainer("ollama", "ollama/ollama", "latest")
    .WithHttpEndpoint(targetPort: 11434, name: "http")
    .WithEnvironment("OLLAMA_HOST", "0.0.0.0")
    .WithEnvironment("OLLAMA_KEEP_ALIVE", "5m")
    .WithEnvironment("OLLAMA_NUM_PARALLEL", "1")
    .WithVolume("ollama-data", "/root/.ollama")
    .WithLifetime(ContainerLifetime.Persistent);

var ollamaInit = builder.AddContainer("ollama-init", "ollama/ollama", "latest")
    .WithEnvironment("OLLAMA_HOST", ollama.GetEndpoint("http"))
    .WithEntrypoint("/bin/sh")
    .WithArgs("-c", "i=0; until ollama list >/dev/null 2>&1 || [ $i -ge 30 ]; do i=$((i+1)); sleep 1; done; if ollama show bge-m3 >/dev/null 2>&1; then echo 'bge-m3 already present'; else ollama pull bge-m3; fi")
    .WaitFor(ollama);

// ── AI Service (Python, built from Dockerfile) ───────────────────────────
// Declared here so all downstream .NET services can reference its endpoint
// for AI_SERVICE_URL injection. Python ai-service listens on container port
// 8080; Aspire allocates the host port dynamically.
// Channel-isolated internal secrets (least-privilege per service pair):
// 1. gateway-internal-auth-secret: gateway -> ai-service proxy only
// 2. ai-internal-api-key:          backend S2S (attempt/writing/vocabulary/speaking) -> ai-service
// 3. kb-admin-api-key:             gateway -> ai-service /api/v1/kb/* only
// 4. pronunciation-internal-api-key: speaking -> ai-service pronunciation/grade only
// 5. internal-service-bridge-key:  ai-service -> auth-service / speaking-service internal bridges
// 6. roleplay-provenance-secret:   ai-service <-> speaking-service HMAC turn-score attestation
var pronunciationKey = builder.AddParameter("pronunciation-internal-api-key", secret: true);
var aiInternalKey = builder.AddParameter("ai-internal-api-key", secret: true);
var kbAdminKey = builder.AddParameter("kb-admin-api-key", secret: true);
var serviceBridgeKey = builder.AddParameter("internal-service-bridge-key", secret: true);
var roleplayProvenanceSecret = builder.AddParameter("roleplay-provenance-secret", secret: true);
var ens3ModelSource = builder.Configuration["ENS3_MODEL_HOST_DIR"] ?? "../services/ai-service/models/koel-ens3";
var p2bModelSource = builder.Configuration["P2B_MODEL_HOST_DIR"] ?? "../services/ai-service/models/koel0-18k-v2";
var pronunciationEngine = builder.Configuration["PRONUNCIATION_ENGINE"] ?? "p2b_prod_conformer";
var gatewayAuthSecret = builder.AddParameter("gateway-internal-auth-secret", secret: true);
var aiService = builder.AddDockerfile("ai-service", "../", "services/ai-service/Dockerfile")
    .WithHttpEndpoint(targetPort: 8080, name: "http")
    .WithBindMount("../services/ai-service/app", "/app/app")
    .WithBindMount("../services/ai-service/data", "/app/data", isReadOnly: true)
    .WithBindMount(ens3ModelSource, "/app/models/koel-ens3", isReadOnly: true)
    .WithBindMount(p2bModelSource, "/app/models/koel0-18k-v2", isReadOnly: true)
    .WithEntrypoint("uvicorn")
    .WithArgs("app.main:app", "--host", "0.0.0.0", "--port", "8080",
              "--reload", "--reload-dir", "/app/app")
    .WithEnvironment("REDIS_HOST", redis.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("REDIS_PORT", redis.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("REDIS_PASSWORD", redis.Resource.PasswordParameter!)
    .WithEnvironment("REDIS_SSL", "false")
    .WithEnvironment("QDRANT_HOST", qdrant.GetEndpoint("http").Property(EndpointProperty.Host))
    .WithEnvironment("QDRANT_PORT", qdrant.GetEndpoint("http").Property(EndpointProperty.Port))
    .WithEnvironment("MINIO_ENDPOINT", minio.GetEndpoint("http"))
    .WithEnvironment("MINIO_ACCESS_KEY", minioUser)
    .WithEnvironment("MINIO_SECRET_KEY", minioPass)
    .WithEnvironment("MINIO_BUCKET", "langfens-audio")
    .WithEnvironment("OLLAMA_BASE_URL", ollama.GetEndpoint("http"))
    .WithComposeEnvFile("ai")
    .WithEnvironment("GATEWAY_INTERNAL_AUTH_SECRET", gatewayAuthSecret)
    .WithEnvironment("REQUIRE_GATEWAY_AUTH", "true")
    .WithEnvironment("PRONUNCIATION_INTERNAL_KEY", pronunciationKey)
    .WithEnvironment("AI_INTERNAL_KEY", aiInternalKey)
    .WithEnvironment("KB_ADMIN_KEY", kbAdminKey)
    .WithEnvironment("INTERNAL_SERVICE_BRIDGE_KEY", serviceBridgeKey)
    .WithEnvironment("ROLEPLAY_PROVENANCE_SECRET", roleplayProvenanceSecret)
    .WithEnvironment("PRONUNCIATION_ENGINE", pronunciationEngine)
    .WithEnvironment("P2B_MODEL_DIR", "/app/models/koel0-18k-v2")
    .WithEnvironment("ENS3_MODEL_DIR", "/app/models/koel-ens3")
    .WithEnvironment("HF_HUB_OFFLINE", "1")
    .WithEnvironment("TRANSFORMERS_OFFLINE", "1")
    .WaitFor(redis)
    .WaitFor(qdrant)
    .WaitFor(minio)
    .WaitForCompletion(ollamaInit);

// ── Postgres servers (host ports kept for developer DX: psql/pgAdmin) ────
// Credentials match compose.local.yaml exactly for standalone dev parity.
// Pin postgres:17.6 so Aspire 13.6.5 keeps mounting existing PG17 data volumes
// at /var/lib/postgresql/data instead of failing on postgres:18.3 PGDATA layout.
var examDbUser = builder.AddParameter("exam-db-user", "exam");
var examDbPass = builder.AddParameter("exam-db-pass", "exam", secret: true);
var examDbServer = builder.AddPostgres("exam-db-server", userName: examDbUser, password: examDbPass, port: 5433).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var examDb = examDbServer.AddDatabase("exam-db");

var gamificationDbUser = builder.AddParameter("gamification-db-user", "gamification");
var gamificationDbPass = builder.AddParameter("gamification-db-pass", "gamification", secret: true);
var gamificationDbServer = builder.AddPostgres("gamification-db-server", userName: gamificationDbUser, password: gamificationDbPass, port: 5444).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var gamificationDb = gamificationDbServer.AddDatabase("gamification-db");

var courseDbUser = builder.AddParameter("course-db-user", "course");
var courseDbPass = builder.AddParameter("course-db-pass", "course", secret: true);
var courseDbServer = builder.AddPostgres("course-db-server", userName: courseDbUser, password: courseDbPass, port: 5446).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var courseDb = courseDbServer.AddDatabase("course-db");

var speakingDbUser = builder.AddParameter("speaking-db-user", "speaking");
var speakingDbPass = builder.AddParameter("speaking-db-pass", "speaking", secret: true);
var speakingDbServer = builder.AddPostgres("speaking-db-server", userName: speakingDbUser, password: speakingDbPass, port: 5441).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var speakingDb = speakingDbServer.AddDatabase("speaking-db");

var dictionaryDbUser = builder.AddParameter("dictionary-db-user", "dictionary");
var dictionaryDbPass = builder.AddParameter("dictionary-db-pass", "dictionary", secret: true);
var dictionaryDbServer = builder.AddPostgres("dictionary-db-server", userName: dictionaryDbUser, password: dictionaryDbPass, port: 5443).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var dictionaryDb = dictionaryDbServer.AddDatabase("dictionary-db");

var vocabularyDbUser = builder.AddParameter("vocabulary-db-user", "vocabulary");
var vocabularyDbPass = builder.AddParameter("vocabulary-db-pass", "vocabulary", secret: true);
var vocabularyDbServer = builder.AddPostgres("vocabulary-db-server", userName: vocabularyDbUser, password: vocabularyDbPass, port: 5987).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var vocabularyDb = vocabularyDbServer.AddDatabase("vocabulary-db");

var writingDbUser = builder.AddParameter("writing-db-user", "writing");
var writingDbPass = builder.AddParameter("writing-db-pass", "writing", secret: true);
var writingDbServer = builder.AddPostgres("writing-db-server", userName: writingDbUser, password: writingDbPass, port: 5440).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var writingDb = writingDbServer.AddDatabase("writing-db");

var authDbUser = builder.AddParameter("auth-db-user", "auth");
var authDbPass = builder.AddParameter("auth-db-pass", "auth", secret: true);
var authDbServer = builder.AddPostgres("auth-db-server", userName: authDbUser, password: authDbPass, port: 5434).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var authDb = authDbServer.AddDatabase("auth-db");

var attemptDbUser = builder.AddParameter("attempt-db-user", "attempt");
var attemptDbPass = builder.AddParameter("attempt-db-pass", "attempt", secret: true);
var attemptDbServer = builder.AddPostgres("attempt-db-server", userName: attemptDbUser, password: attemptDbPass, port: 5435).WithImageTag("17.6").WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
var attemptDb = attemptDbServer.AddDatabase("attempt-db");

// ── exam-service ─────────────────────────────────────────────────────────
// Let Aspire allocate Kestrel ports. Agent 4 is making Kestrel ports env-
// configurable (Kestrel__HttpPort / Kestrel__GrpcPort), but we deliberately
// don't pin them — service discovery handles addressing.
var examInternalApiKey = builder.AddParameter("exam-internal-api-key", secret: true);
var exam = builder.AddProject("exam-service", "../services/exam-service/exam-service.csproj")
    .WithReference(examDb)
    .WithReference(rabbitmq)
    .WithHttpEndpoint(name: "http", env: "Kestrel__HttpPort")
    .WithHttpEndpoint(name: "grpc", env: "Kestrel__GrpcPort")
    .WithComposeEnvFile("exam")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WithEnvironment("EXAMSERVICE__INTERNAL__API__KEY", examInternalApiKey)
    .WaitFor(examDb)
    .WaitFor(rabbitmq);

// ── gamification-service ─────────────────────────────────────────────────
var gamification = builder.AddProject("gamification-service", "../services/gamification-service/gamification-service.csproj")
    .WithReference(gamificationDb)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("gamification")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(gamificationDb)
    .WaitFor(rabbitmq);

// ── email-service ────────────────────────────────────────────────────────
var email = builder.AddProject("email-service", "../services/email-service/email-service.csproj")
    .WithReference(rabbitmq)
    .WithComposeEnvFile("email")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(rabbitmq);

// ── course-service ───────────────────────────────────────────────────────
var course = builder.AddProject("course-service", "../services/course-service/course-service.csproj")
    .WithReference(courseDb)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("course")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(courseDb)
    .WaitFor(rabbitmq);

// ── speaking-service ─────────────────────────────────────────────────────
var speaking = builder.AddProject("speaking-service", "../services/speaking-service/speaking-service.csproj")
    .WithReference(speakingDb)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("speaking")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(speakingDb)
    .WaitFor(rabbitmq);

// ── dictionary-service ───────────────────────────────────────────────────
var dictionary = builder.AddProject("dictionary-service", "../services/dictionary-service/dictionary-service.csproj")
    .WithReference(dictionaryDb)
    .WithComposeEnvFile("dictionary")
    .WaitFor(dictionaryDb);

// ── vocabulary-service ───────────────────────────────────────────────────
var vocabulary = builder.AddProject("vocabulary-service", "../services/vocabulary-service/vocabulary-service.csproj")
    .WithReference(vocabularyDb)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("vocabulary")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(vocabularyDb)
    .WaitFor(rabbitmq);

// ── writing-service ──────────────────────────────────────────────────────
// writing-service reads CONNECTIONSTRING__WRITING directly (legacy bridge in
// its Program.cs), so we inject that on top of Aspire's auto-injected
// ConnectionStrings__writing-db.
var writing = builder.AddProject("writing-service", "../services/writing-service/writing-service.csproj")
    .WithReference(writingDb)
    .WithEnvironment("CONNECTIONSTRING__WRITING", writingDb.Resource.ConnectionStringExpression)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("writing")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(writingDb)
    .WaitFor(rabbitmq);

// ── auth-service ─────────────────────────────────────────────────────────
// auth-service uses AddRedisClient("auth-redis"), which reads
// ConnectionStrings__auth-redis. The shared Redis resource is named "redis",
// so we explicitly map its connection string under the auth-redis key.
var auth = builder.AddProject("auth-service", "../services/auth-service/auth-service.csproj")
    .WithReference(authDb)
    .WithReference(redis)
    .WithEnvironment("ConnectionStrings__auth-redis", redis.Resource.ConnectionStringExpression)
    .WithEnvironment("INTERNAL_SERVICE_BRIDGE_KEY", serviceBridgeKey)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("auth")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WaitFor(authDb)
    .WaitFor(redis)
    .WaitFor(rabbitmq);

aiService.WithEnvironment("AUTH_SERVICE_URL", auth.GetEndpoint("http"));

var authJwksUrl = ReferenceExpression.Create($"{auth.GetEndpoint("http")}/api/auth/.well-known/jwks.json");
exam.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);
gamification.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);
course.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);
dictionary.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);
vocabulary.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);
writing.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);
speaking.WithEnvironment("JwtSettings__JwksUrl", authJwksUrl);

// ── attempt-service ──────────────────────────────────────────────────────
// EXAMSERVICE__INTERNAL__API__KEY is required (attempt-service throws on
// startup without it). Share the configured secret with exam-service.
var attempt = builder.AddProject("attempt-service", "../services/attempt-service/attempt-service.csproj")
    .WithReference(attemptDb)
    .WithReference(rabbitmq)
    .WithComposeEnvFile("attempt")
    .WithRabbitMqEnv(rabbitmq, rabbitUser, rabbitPass)
    .WithEnvironment("EXAMSERVICE__EXAM__ADDRESS", exam.GetEndpoint("http"))
    .WithEnvironment("ExamService__GrpcAddress", exam.GetEndpoint("grpc"))
    .WithEnvironment("EXAMSERVICE__INTERNAL__API__KEY", examInternalApiKey)
    .WithEnvironment("AI_SERVICE_URL", aiService.GetEndpoint("http"))
    .WithEnvironment("AI_INTERNAL_KEY", aiInternalKey)
    .WithEnvironment("JwtSettings__JwksUrl", authJwksUrl)
    .WaitFor(aiService)
    .WaitFor(attemptDb)
    .WaitFor(rabbitmq)
    .WaitFor(exam);

// AI URL + channel-isolated internal credentials for writing, speaking, and vocabulary
writing.WithEnvironment("AI_SERVICE_URL", aiService.GetEndpoint("http"))
    .WithEnvironment("AI_INTERNAL_KEY", aiInternalKey);
vocabulary.WithEnvironment("AI_SERVICE_URL", aiService.GetEndpoint("http"))
    .WithEnvironment("AI_INTERNAL_KEY", aiInternalKey);
speaking.WithEnvironment("AI_SERVICE_URL", aiService.GetEndpoint("http"))
    .WithEnvironment("AI_INTERNAL_KEY", aiInternalKey)
    .WithEnvironment("INTERNAL_SERVICE_BRIDGE_KEY", serviceBridgeKey)
    .WithEnvironment("ROLEPLAY_PROVENANCE_SECRET", roleplayProvenanceSecret)
    .WithEnvironment("Pronunciation__WorkerUrl", aiService.GetEndpoint("http"))
    .WithEnvironment("Pronunciation__ApiKey", pronunciationKey)
    .WithEnvironment("Minio__Endpoint", minio.GetEndpoint("http"))
    .WithEnvironment("Minio__AccessKey", minioUser)
    .WithEnvironment("Minio__SecretKey", minioPass)
    .WithEnvironment("Minio__Bucket", "langfens-audio")
    .WaitFor(minio);

// Inject downstream .NET service endpoints into ai-service so assistant exam guard,
// L3 LearnerMemoryFact (speaking-service), and assistant tools resolve via Aspire.
aiService
    .WithEnvironment("SPEAKING_SERVICE_URL", speaking.GetEndpoint("http"))
    .WithEnvironment("ATTEMPT_SERVICE_URL", attempt.GetEndpoint("http"))
    .WithEnvironment("WRITING_SERVICE_URL", writing.GetEndpoint("http"))
    .WithEnvironment("VOCABULARY_SERVICE_URL", vocabulary.GetEndpoint("http"))
    .WithEnvironment("DICTIONARY_SERVICE_URL", dictionary.GetEndpoint("http"));

// ── API Gateway ──────────────────────────────────────────────────────────
// Reference every downstream so service discovery works, and override every
// YARP cluster destination so we use Aspire-allocated endpoints instead of
// the compose hostnames baked into gateway/api-gateway/appsettings.json.
// Don't wait for downstreams: a failed service must not block unrelated routes.
var gateway = builder.AddProject("api-gateway", "../gateway/api-gateway/api-gateway.csproj")
    .WithHttpEndpoint(port: 5000, name: "http", env: "ASPNETCORE_HTTP_PORTS")
    .WithReference(exam)
    .WithReference(gamification)
    .WithReference(speaking)
    .WithReference(dictionary)
    .WithReference(vocabulary)
    .WithReference(writing)
    .WithReference(auth)
    .WithReference(attempt)
    .WithReference(course)
    .WithReference(email)
    .WithComposeEnvFile("gateway")
    .WithEnvironment("GATEWAY_INTERNAL_AUTH_SECRET", gatewayAuthSecret)
    .WithEnvironment("KB_ADMIN_KEY", kbAdminKey)
    .WithEnvironment("JwtSettings__JwksUrl", ReferenceExpression.Create($"{auth.GetEndpoint("http")}/api/auth/.well-known/jwks.json"))
    .WithEnvironment("ReverseProxy__Clusters__auth-cluster__Destinations__d1__Address", auth.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__exam-cluster__Destinations__d1__Address", exam.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__attempt-cluster__Destinations__d1__Address", attempt.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__vocabulary-cluster__Destinations__d1__Address", vocabulary.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__course-cluster__Destinations__d1__Address", course.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__speaking-cluster__Destinations__d1__Address", speaking.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__writing-cluster__Destinations__d1__Address", writing.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__email-cluster__Destinations__d1__Address", email.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__dictionary-cluster__Destinations__d1__Address", dictionary.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__gamification-cluster__Destinations__d1__Address", gamification.GetEndpoint("http"))
    .WithEnvironment("ReverseProxy__Clusters__ai-cluster__Destinations__d1__Address", aiService.GetEndpoint("http"));

if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("LangfensDemo:EnableGenerationHarness"))
{
    var generationMode = builder.Configuration["LangfensDemo:GenerationMode"] ?? "evidence";
    var generation = builder.AddExecutable("generation-local", "node", "../services/generation-harness", "scripts/server.mjs")
        .WithComposeEnvFile("gateway")
        .WithEnvironment("GENERATION_SERVER_MODE", generationMode)
        .WithEnvironment("GENERATION_HARNESS_OFFLINE", generationMode == "native" ? "0" : "1")
        .WithEnvironment("PORT", "5050")
        .WithHttpEndpoint(port: 5050, targetPort: 5050, name: "http", isProxied: false)
        .ExcludeFromManifest();
    if (generationMode == "native")
    {
        generation.WithEnvironment("GENERATION_SERVER_PROVIDER", builder.Configuration["LangfensDemo:GenerationProvider"]
                ?? throw new InvalidOperationException("Set LangfensDemo:GenerationProvider to the approved provider"))
            .WithEnvironment("GENERATION_SERVER_MODEL", builder.Configuration["LangfensDemo:GenerationModel"]
                ?? throw new InvalidOperationException("Set LangfensDemo:GenerationModel to the approved model"));
    }
    generation.WithEnvironment("JwtSettings__JwksUrl", ReferenceExpression.Create($"{auth.GetEndpoint("http")}/api/auth/.well-known/jwks.json"));
    gateway.WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
        .WithEnvironment("ReverseProxy__Clusters__generation-cluster__Destinations__d1__Address", generation.GetEndpoint("http"));
}

// ── Frontend ─────────────────────────────────────────────────────────────
// The Next.js dev server (langfens-fe-app) is run outside Aspire — start it
// manually with `npm run dev` and point NEXT_PUBLIC_GATEWAY_URL at the
// gateway endpoint Aspire allocates.

var app = builder.Build();
try
{
    app.Run();
}
finally
{
    app.Dispose();
}

// ── Helpers ──────────────────────────────────────────────────────────────
internal static class AppHostExtensions
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string EnvDir = Path.Combine(RepoRoot, "deploy", "envs");

    private static string FindRepoRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "deploy", "envs")))
                    return dir.FullName;
            }
        }
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    }

    private static IEnumerable<(string Key, string Value)> ReadEnvFile(string path)
    {
        if (!File.Exists(path))
            yield break;

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var idx = line.IndexOf('=');
            if (idx <= 0)
                continue;

            var key = line[..idx].Trim();
            var val = line[(idx + 1)..].Trim();

            // Strip optional surrounding quotes and unescape \n.
            if (val.Length >= 2 &&
                ((val.StartsWith('"') && val.EndsWith('"')) ||
                 (val.StartsWith('\'') && val.EndsWith('\''))))
            {
                val = val[1..^1];
            }
            yield return (key, val.Replace("\\n", "\n"));
        }
    }

    /// <summary>
    /// Populates unset configuration keys (such as Parameters:exam-internal-api-key)
    /// from AppHost/.env, .env, or deploy/envs/apphost.env, with a fallback to
    /// EXAMSERVICE__INTERNAL__API__KEY in deploy/envs/{exam,attempt}.env.
    /// </summary>
    public static IConfigurationBuilder AddAppHostEnvDefaults(this ConfigurationManager config)
    {
        var defaults = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        void ApplyFile(string path)
        {
            foreach (var (key, val) in ReadEnvFile(path))
            {
                var configKey = key.Replace("__", ":");
                if (string.IsNullOrWhiteSpace(config[configKey]) && !defaults.ContainsKey(configKey))
                {
                    defaults[configKey] = val;
                }
            }
        }

        ApplyFile(Path.Combine(RepoRoot, "AppHost", ".env"));
        ApplyFile(Path.Combine(RepoRoot, ".env"));
        ApplyFile(Path.Combine(EnvDir, "apphost.env"));

        const string examKeyParam = "Parameters:exam-internal-api-key";
        if (string.IsNullOrWhiteSpace(config[examKeyParam]) && !defaults.ContainsKey(examKeyParam))
        {
            var examKey = ReadEnvFile(Path.Combine(EnvDir, "exam.env"))
                .FirstOrDefault(kv => kv.Key == "EXAMSERVICE__INTERNAL__API__KEY").Value;
            var attemptKey = ReadEnvFile(Path.Combine(EnvDir, "attempt.env"))
                .FirstOrDefault(kv => kv.Key == "EXAMSERVICE__INTERNAL__API__KEY").Value;

            if (!string.IsNullOrWhiteSpace(examKey) && !string.IsNullOrWhiteSpace(attemptKey) && examKey != attemptKey)
            {
                throw new InvalidOperationException(
                    "EXAMSERVICE__INTERNAL__API__KEY differs between deploy/envs/exam.env and deploy/envs/attempt.env.");
            }

            var resolved = !string.IsNullOrWhiteSpace(examKey) ? examKey
                : !string.IsNullOrWhiteSpace(attemptKey) ? attemptKey
                : defaults.GetValueOrDefault("EXAMSERVICE:INTERNAL:API:KEY");

            if (!string.IsNullOrWhiteSpace(resolved))
            {
                defaults[examKeyParam] = resolved;
            }
        }

        if (defaults.Count > 0)
        {
            config.AddInMemoryCollection(defaults);
        }
        return config;
    }

    /// <summary>
    /// Loads deploy/envs/&lt;name&gt;.env and applies every key/value pair to the
    /// service via WithEnvironment. The same env files compose uses, so secrets
    /// (JwtSettings, SMTP, Azure OpenAI, Groq, etc.) reach the service without
    /// duplicating them in AppHost. Skips RABBITMQ__*, CONNECTIONSTRING__*,
    /// EXAMSERVICE__EXAM__ADDRESS and AI_SERVICE_URL because AppHost injects
    /// those with Aspire-allocated values.
    /// </summary>
    public static IResourceBuilder<T> WithComposeEnvFile<T>(
        this IResourceBuilder<T> service,
        string name)
        where T : IResourceWithEnvironment
    {
        var path = Path.GetFullPath(Path.Combine(EnvDir, $"{name}.env"));
        foreach (var (key, val) in ReadEnvFile(path))
        {
            // Don't override values AppHost injects from the live resource graph.
            if (key.StartsWith("RABBITMQ__") ||
                key.StartsWith("CONNECTIONSTRING__") ||
                key.StartsWith("ConnectionStrings__") ||
                key == "EXAMSERVICE__EXAM__ADDRESS" ||
                key == "EXAMSERVICE__INTERNAL__API__KEY" ||
                key is "Kestrel__HttpPort" or "Kestrel__GrpcPort" ||
                key == "AI_SERVICE_URL" ||
                key == "JwtSettings__JwksUrl" ||
                key is "GATEWAY_INTERNAL_AUTH_SECRET" or "Gateway__InternalAuthSecret" or "REQUIRE_GATEWAY_AUTH" ||
                key is "PRONUNCIATION_INTERNAL_KEY" or "Pronunciation__WorkerUrl" or "Pronunciation__ApiKey"
                    or "AI_INTERNAL_KEY" or "AiService__InternalKey"
                    or "KB_ADMIN_KEY" or "Gateway__KbInternalKey"
                    or "INTERNAL_SERVICE_BRIDGE_KEY" or "InternalAuth__ServiceBridgeKey"
                    or "ROLEPLAY_PROVENANCE_SECRET" or "Roleplay__ProvenanceSecret"
                    or "PRONUNCIATION_ENGINE" or "P2B_MODEL_DIR" or "ENS3_MODEL_DIR"
                    or "HF_HUB_OFFLINE" or "TRANSFORMERS_OFFLINE" ||
                key == "REDIS_HOST" ||
                key == "REDIS_PORT" ||
                key == "QDRANT_HOST" ||
                key == "QDRANT_PORT" ||
                key == "QDRANT_ENDPOINT" ||
                key == "QDRANT_API_KEY")
            {
                continue;
            }

            service.WithEnvironment(key, val);
        }
        return service;
    }

    /// <summary>
    /// Pushes RabbitMQ connection details to a service via the discrete
    /// RABBITMQ__* env vars that langfens services read (they don't read
    /// the standard ConnectionStrings__rabbitmq value injected by
    /// WithReference(rabbitmq)).
    /// </summary>
    public static IResourceBuilder<T> WithRabbitMqEnv<T>(
        this IResourceBuilder<T> service,
        IResourceBuilder<RabbitMQServerResource> rabbitmq,
        IResourceBuilder<ParameterResource> userName,
        IResourceBuilder<ParameterResource> password)
        where T : IResourceWithEnvironment
    {
        return service
            .WithEnvironment("RABBITMQ__HOST", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
            .WithEnvironment("RABBITMQ__PORT", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
            .WithEnvironment("RABBITMQ__USERNAME", userName)
            .WithEnvironment("RABBITMQ__PASSWORD", password)
            .WithEnvironment("RABBITMQ__VHOST", "/")
            .WithEnvironment("RABBITMQ__USESSL", "false");
    }
}

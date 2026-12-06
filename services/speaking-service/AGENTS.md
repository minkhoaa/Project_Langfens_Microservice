# Speaking service
Owns submissions/audio; Whisper.net transcribes locally and ai-service grades over HTTP.

- Upload, attempt RabbitMQ, and WebSocket finalization share `SpeakingAudioPipeline` for bounded WAV normalization, timed Whisper transcription, ENS3 and Speaking grading. Publish correlated attempt responses only after successful grading. A failed worker or inadequate coverage must stop grading.
- Startup may download Whisper weights; preserve runtime fallback CUDA → CPU → CPU-no-AVX.
- `Features/Services/User/CloudinaryService.cs` retains the legacy `ICloudinaryService` name for API compatibility while delegating to `ISpeakingObjectStorage` (24h private MinIO/S3 with local fallback); preserve stream disposal/cancellation and WebSocket routes.
- Kestrel uploads allow 50 MiB, unlike Python's 25 MiB speech limit; clients use `AI_SERVICE_URL` and `CLOUDINARY__*`.
- Mock audio/model/cloud/AI calls for verification; `README.md` contains historical manual probes, not current endpoint discovery.
- `Features/Pronunciation/` owns standalone analysis jobs and private, owner-scoped audio and reports (24 hours). Use `Pronunciation__WorkerUrl`/`Pronunciation__ApiKey` for the ai-service worker. Local storage requires a single speaking-service instance. Only apply migrations to an explicitly selected database. Run isolated tests with `dotnet test ../speaking-service.Tests/speaking-service.Tests.csproj`.
- `/ws/speaking/transcript` uses a JWT from the Authorization header or `access_token` query parameter. Send one continuous WAV/WebM stream, or use `format=pcm16` for 16 kHz mono PCM16 little-endian. Send a JSON `finalize` or `cancel` message to finish. Preview transcribes a recent window, and finalization evaluates the entire session. With no exam ID, `grade: true` requests a band without creating an exam submission.

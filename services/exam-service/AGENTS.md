# Exam service
PostgreSQL exam/question-bank authority with admin/public HTTP APIs and internal HTTP/gRPC delivery.

- `Features/Exams/` owns delivery/admin, `Features/QuestionBank/` bank operations, `Infrastructure/Persistence/ExamDbContext.cs` schema.
- Startup applies pending EF migrations. Preserve Npgsql dynamic JSON mapping.
- Public reads require `Published` status and omit answer keys; preserve admin authorization and `showAnswers` redaction in internal mappers.
- Internal HTTP/gRPC require the configured `EXAMSERVICE__INTERNAL__API__KEY` via `X-Internal-Key` header/metadata OR an authenticated Admin JWT, even with `showAnswers=false`. Key access fails closed when unconfigured. Question-bank practice requires authentication, Published-only content, and no private grading fields.
- Preserve paper-wide 1-based indices/group bounds across HTTP, proto and shared DTOs; question-type changes require attempt grader checks.
- `MatchPairs` values are `[gradingKey, displayText]`; completion keys are numeric 1-based strings. Schema changes alone warrant migrations.
- Exam delivery and normalization regressions live in `../attempt-service.Tests/`. Inspect isolation and cleanup before running any restored DB fixture. Legacy fixtures dropped schemas and used hardcoded targets.

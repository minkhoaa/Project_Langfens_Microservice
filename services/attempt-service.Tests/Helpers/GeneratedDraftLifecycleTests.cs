using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using attempt_service.Contracts.Attempt;
using attempt_service.Features.Attempt.AttemptEndpoint;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.RagExplainer;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.Grpc.ExamInternal;
using Shared.Security.Roles;
using Xunit;

namespace attempt_service.Tests.Helpers;

public class GeneratedDraftLifecycleTests
{
    private const string Admin = "/api/admin/exam";
    private const string Choice = "MULTIPLE_CHOICE";
    private const string Gap = "GAP_FILL";
    private const string Transform = "SENTENCE_TRANSFORMATION";
    private const string Error = "ERROR_CORRECTION";
    private const string PrivateExplanation = "PRIVATE explanation for grading, not delivery.";
    private static readonly string[] GrammarTypes = [Choice, Gap, Transform, Error, Choice, Gap, Transform, Error, Choice, Gap];

    private static async Task<HttpResponseMessage> ApproveCurrent(ExamServiceTestHost host, Guid id)
    {
        var review = await Json(await host.Http.GetAsync($"{Admin}/{id}/review-status"));
        var expectedRevisionSha256 = review.GetProperty("currentRevisionSha256").GetString();
        return await host.Http.PostAsJsonAsync($"{Admin}/{id}/approve", new { expectedRevisionSha256 });
    }

    [Theory]
    [InlineData("reading", 13)]
    [InlineData("grammar", 10)]
    public async Task Imports_atomically_and_deduplicates_even_when_the_optional_receipt_is_omitted(string domain, int count)
    {
        await using var host = await ExamServiceTestHost.Start();
        var artifact = Artifact(domain);
        var formatted = artifact.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var receipt = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(formatted)));
        var initialCount = await RowCounts(host);
        var input = new { artifact, domain, sourceRunId = "offline-generated-job", artifactSha256 = receipt };
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Http.PostAsJsonAsync($"{Admin}/import-draft", input)).StatusCode);
        host.Http.DefaultRequestHeaders.Authorization = new("Bearer", host.Jwt(Roles.User));
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Http.PostAsJsonAsync($"{Admin}/import-draft", input)).StatusCode);
        Login(host);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Http.PostAsJsonAsync($"{Admin}/import-draft",
            input with { artifactSha256 = new string('a', 64) })).StatusCode);
        Assert.Equal(initialCount, await RowCounts(host));

        var first = await Import(host, artifact, domain, receipt);
        Assert.False(first.GetProperty("alreadyImported").GetBoolean());
        var importedRevision = first.GetProperty("importedRevisionSha256").GetString();
        Assert.Matches("^[a-f0-9]{64}$", importedRevision!);
        var currentRevision = await Json(await host.Http.GetAsync($"{Admin}/{ExamId(first)}/review-status"));
        Assert.Equal(importedRevision, currentRevision.GetProperty("currentRevisionSha256").GetString());
        var duplicate = await Import(host, artifact, domain);
        Assert.Equal(JsonValueKind.Null, duplicate.GetProperty("importedRevisionSha256").ValueKind);
        Assert.True(duplicate.GetProperty("alreadyImported").GetBoolean());
        Assert.Equal(first.GetProperty("exam").GetRawText(), duplicate.GetProperty("exam").GetRawText());
        var exam = await Load(host, ExamId(first));
        Assert.Equal(ExamStatus.Draft, exam.Status);
        Assert.Equal("offline-generated-job", exam.SourceRunId);
        Assert.Matches("^[a-f0-9]{64}$", exam.ArtifactSha256!);
        Assert.Null(exam.ApprovedRevisionSha256);
        var section = Assert.Single(exam.Sections);
        Assert.Equal(Enumerable.Range(1, count), section.Questions.OrderBy(q => q.Idx).Select(q => q.Idx));
        Assert.All(section.Questions, q => Assert.Contains(section.QuestionGroups, group => group.Id == q.GroupId));
        Assert.All(section.QuestionGroups, group => Assert.Equal(Enumerable.Range(group.StartIdx, group.EndIdx - group.StartIdx + 1),
            section.Questions.Where(q => q.GroupId == group.Id).OrderBy(q => q.Idx).Select(q => q.Idx)));
        var afterImport = await RowCounts(host);
        Assert.Equal(initialCount.Exams + 1, afterImport.Exams);
        Assert.Equal(initialCount.Sections + 1, afterImport.Sections);
        Assert.Equal(initialCount.Questions + count, afterImport.Questions);

        artifact["title"] = "Rejected malformed paper";
        if (domain == "grammar") artifact["items"]!.AsArray()[^1]!["key"] = "";
        else artifact["sections"]![0]!["questionGroups"]!.AsArray()[^1]!["questions"]!.AsArray()[^1]!["type"] = "UNSUPPORTED";
        var invalid = await host.Http.PostAsJsonAsync($"{Admin}/import-draft", new { artifact, domain });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(afterImport, await RowCounts(host));
    }

    [Fact]
    public async Task Only_the_approved_revision_is_publishable_and_edits_invalidate_approval()
    {
        await using var host = await ExamServiceTestHost.Start();
        Login(host);
        var id = ExamId(await Import(host, Artifact("grammar"), "grammar"));
        async Task<string> Approve() => (await Json(await ApproveCurrent(host, id)))
            .GetProperty("approvedRevisionSha256").GetString()!;
        async Task CheckInvalidated(string previous)
        {
            var status = await Json(await host.Http.GetAsync($"{Admin}/{id}/review-status"));
            Assert.False(status.GetProperty("isApproved").GetBoolean());
            Assert.Equal(JsonValueKind.Null, status.GetProperty("approvedRevisionSha256").ValueKind);
            Assert.NotEqual(previous, status.GetProperty("currentRevisionSha256").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await Publish(host, await Load(host, id))).StatusCode);
        }
        var exam = await Load(host, id);
        Assert.Equal(HttpStatusCode.Conflict, (await Publish(host, exam)).StatusCode);
        var section = Assert.Single(exam.Sections);
        var question = section.Questions.Single(q => q.Idx == 1);
        var option = question.Options.Single(o => o.Idx == 1);

        var revision = await Approve();
        (await host.Http.PutAsJsonAsync($"/api/admin/section/update/{section.Id}", new DtoAdmin.AdminSectionUpdate(
            id, section.Idx, "Edited section", section.InstructionsMd, section.PassageMd, null, null))).EnsureSuccessStatusCode();
        await CheckInvalidated(revision);

        revision = await Approve();
        (await host.Http.PutAsJsonAsync($"/api/admin/question/update/{question.Id}", new DtoAdmin.AdminQuestionUpdate(
            section.Id, question.Idx, question.Type, question.Skill, question.Difficulty, "Edited question prompt", question.ExplanationMd,
            GroupId: question.GroupId))).EnsureSuccessStatusCode();
        await CheckInvalidated(revision);

        revision = await Approve();
        (await host.Http.PutAsJsonAsync($"/api/admin/option/update/{option.Id}", new DtoAdmin.AdminOptionUpdate(
            question.Id, option.Idx, "Edited option", option.IsCorrect))).EnsureSuccessStatusCode();
        await CheckInvalidated(revision);

        // The publish guard recomputes the hash even if an edit did not clear the marker.
        revision = await Approve();
        using (var scope = host.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
            var tracked = await db.ExamOptions.SingleAsync(o => o.Id == option.Id);
            tracked.IsCorrect = !tracked.IsCorrect;
            await db.SaveChangesAsync();
        }
        Assert.Equal(revision, (await Load(host, id)).ApprovedRevisionSha256);
        Assert.Equal(HttpStatusCode.Conflict, (await Publish(host, await Load(host, id))).StatusCode);
        var latest = await Approve();
        Assert.NotEqual(revision, latest);
        (await Publish(host, await Load(host, id))).EnsureSuccessStatusCode();
        Assert.Equal(ExamStatus.Published, (await Load(host, id)).Status);
        (await host.Http.PutAsJsonAsync($"/api/admin/option/update/{option.Id}", new DtoAdmin.AdminOptionUpdate(
            question.Id, option.Idx, "Resaved option", option.IsCorrect))).EnsureSuccessStatusCode();
        Assert.Equal(ExamStatus.Draft, (await Load(host, id)).Status);
        await CheckInvalidated(latest);
    }

    [Fact]
    public async Task Published_Grammar_grades_all_types_through_real_attempt_submission_without_delivering_keys()
    {
        await using var host = await ExamServiceTestHost.Start();
        Login(host);
        var imported = await Import(host, Artifact("grammar"), "grammar");
        var id = ExamId(imported);
        var exam = await Load(host, id);
        var publicUrl = $"/api/public/exam/getby/{exam.Slug}";
        var internalUrl = $"/api/internal/exams/{id}/delivery";
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.GetAsync(publicUrl)).StatusCode);
        Assert.DoesNotContain(exam.Slug, await host.Http.GetStringAsync("/api/public/exam/getall?page=1&pageSize=20"));
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.GetAsync($"{internalUrl}?showAnswers=false")).StatusCode);
        Assert.Contains(PrivateExplanation, await host.Http.GetStringAsync($"{internalUrl}?showAnswers=true"));

        host.Http.DefaultRequestHeaders.Authorization = null;
        host.Http.DefaultRequestHeaders.Add("X-Internal-Key", ExamServiceTestHost.Key);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.GetAsync($"{internalUrl}?showAnswers=true")).StatusCode);
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = host.App.GetTestServer().CreateHandler() });
        var client = new ExamInternal.ExamInternalClient(channel.Intercept(headers =>
        {
            headers.Add("x-internal-key", ExamServiceTestHost.Key);
            return headers;
        }));
        await using var attempts = new OfflineAttemptDbContext();
        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.UserId).Returns(Guid.NewGuid());
        var graders = new QuestionGraderFactory([
            new SingleChoiceGraderRegistration(new SingleChoiceGrader()),
            new CompletionGraderRegistration(new CompletionGrader()),
            new ShortAnswerGraderRegistration(new ShortAnswerGrader())
        ]);
        var service = new AttemptService(attempts, new ExamGateway(client), user.Object,
            new AnswerKeyBuilder(new AnswerValidator()), new IndexBuilder(), new AnswerValidator(), null!,
            Mock.Of<MassTransit.IPublishEndpoint>(), graders, Mock.Of<ISkillRagExplainer>(), new SectionContextLookup());
        var error = await Assert.ThrowsAsync<RpcException>(() => service.StartAttempt(new(id), default));
        Assert.Equal(StatusCode.NotFound, error.StatusCode);
        Assert.Empty(attempts.Attempts);
        Assert.DoesNotContain((await client.GetExamListAsync(new())).Exams, e => e.Id == id.ToString());

        Login(host);
        (await ApproveCurrent(host, id)).EnsureSuccessStatusCode();
        (await Publish(host, exam)).EnsureSuccessStatusCode();
        host.Http.DefaultRequestHeaders.Authorization = null;
        var publicJson = await host.Http.GetStringAsync(publicUrl);
        Assert.DoesNotContain("isCorrect", publicJson);
        Assert.DoesNotContain("AcceptText", publicJson);
        Assert.DoesNotContain(PrivateExplanation, publicJson);
        var section = Assert.Single(exam.Sections);
        var questions = section.Questions.OrderBy(q => q.Idx).ToArray();
        Assert.Equal(GrammarTypes.Select(t => t == Choice ? QuestionType.MultipleChoiceSingle
            : t == Gap ? QuestionType.SentenceCompletion : QuestionType.ShortAnswer), questions.Select(q => q.Type));
        for (var mode = 0; mode <= 2; mode++)
        {
            var start = ReadResult<AttemptStartResponse>(await service.StartAttempt(new(id), default));
            var studentPaper = start.Paper.GetRawText();
            Assert.DoesNotContain(PrivateExplanation, studentPaper);
            Assert.DoesNotContain("private-alt-", studentPaper);
            Assert.DoesNotContain("private-key-", studentPaper);
            Assert.DoesNotContain("isCorrect", studentPaper);
            var answers = questions.Select(q => GrammarTypes[q.Idx - 1] == Choice
                ? new AnswerItem(q.Id, section.Id, [q.Options.Single(o => o.Idx == (mode == 2 ? 1 : 2)).Id], null)
                : new AnswerItem(q.Id, section.Id, null, mode == 2 ? "incorrect" : $"private-{(mode == 1 ? "alt" : "key")}-{q.Idx}"))
                .ToList();
            var result = await service.Submit(start.AttemptId, new(answers), default);
            Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
            var submitted = JsonSerializer.SerializeToElement(ReadResult<object>(result));
            var expected = mode == 2 ? 0 : 10;
            Assert.Equal(expected, submitted.GetProperty("correctCount").GetInt32());
            Assert.Equal(10m, submitted.GetProperty("totalPoints").GetDecimal());
            Assert.Equal((decimal)expected, submitted.GetProperty("awardedTotal").GetDecimal());
            Assert.Equal(expected * 10m, (await attempts.Attempts.SingleAsync(a => a.Id == start.AttemptId)).ScaledScore);
            Assert.Equal(10, await attempts.AttemptAnswers.CountAsync(a => a.AttemptId == start.AttemptId && a.AwardedPoints == expected / 10));
        }
    }

    private static JsonNode Artifact(string domain)
    {
        if (domain == "reading") return JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "reading-13q.json")))!;
        var items = new JsonArray();
        for (var i = 0; i < GrammarTypes.Length; i++)
        {
            var type = GrammarTypes[i];
            var n = i + 1;
            var item = new JsonObject
            {
                ["id"] = $"q-{n}", ["type"] = type, ["rule"] = "Apply the grammar rule.",
                ["prompt"] = type == Gap ? $"Complete the sentence: This author ___ a source ({n})." : $"Complete practice prompt number {n}.",
                ["key"] = type == Choice ? (n == 1 ? "b" : "Second option") : $"private-key-{n}", ["explanation"] = PrivateExplanation
            };
            if (type == Choice) item["options"] = new JsonArray("First option", "Second option", "Third option", "Fourth option");
            else item["acceptableAlternatives"] = new JsonArray($"private-alt-{n}");
            items.Add(item);
        }
        return new JsonObject { ["version"] = "2.0.0", ["domain"] = "grammar", ["title"] = "Grammar practice",
            ["targetCEFR"] = "B2", ["theme"] = "Academic writing", ["instructions"] = "Complete all ten questions.",
            ["itemCount"] = 10, ["items"] = items };
    }

    private static void Login(ExamServiceTestHost host) => host.Http.DefaultRequestHeaders.Authorization = new("Bearer", host.Jwt(Roles.Admin));
    private static Guid ExamId(JsonElement imported) => imported.GetProperty("exam").GetProperty("id").GetGuid();
    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static async Task<JsonElement> Import(ExamServiceTestHost host, JsonNode artifact, string domain, string? artifactSha256 = null) =>
        await Json(await host.Http.PostAsJsonAsync($"{Admin}/import-draft", new { artifact, domain, artifactSha256, sourceRunId = "offline-generated-job" }));
    private static Task<HttpResponseMessage> Publish(ExamServiceTestHost host, Exam exam) => host.Http.PutAsJsonAsync($"{Admin}/update/{exam.Id}",
        new DtoAdmin.AdminExamUpdate(exam.Title, exam.DescriptionMd, exam.Category, exam.Level, exam.DurationMin, exam.ImageUrl, ExamStatus.Published));
    private static T ReadResult<T>(IResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<ApiResultDto>(Assert.IsAssignableFrom<IValueHttpResult>(result).Value).data);
    private static async Task<(int Exams, int Sections, int Groups, int Questions, int Options)> RowCounts(ExamServiceTestHost host)
    {
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();
        return (await db.Exams.CountAsync(), await db.ExamSections.CountAsync(), await db.ExamQuestionGroups.CountAsync(),
            await db.ExamQuestions.CountAsync(), await db.ExamOptions.CountAsync());
    }
    private static async Task<Exam> Load(ExamServiceTestHost host, Guid id)
    {
        using var scope = host.App.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ExamDbContext>().Exams.AsNoTracking()
            .Include(e => e.Sections).ThenInclude(s => s.QuestionGroups)
            .Include(e => e.Sections).ThenInclude(s => s.Questions).ThenInclude(q => q.Options).SingleAsync(e => e.Id == id);
    }

    private sealed record B09ManifestEntry(
        string Domain,
        string JobId,
        string ArtifactPath,
        string RawFileSha256,
        string ArtifactSha256,
        int ExpectedQuestionCount);

    [Fact]
    public async Task NativeHarnessArtifacts_ImportApprovePublishAttemptAndGrade_WithExactSha256()
    {
        var manifestPath = Environment.GetEnvironmentVariable("B09_NATIVE_MANIFEST_PATH");
        var outPath = Environment.GetEnvironmentVariable("B09_DOTNET_RESULT_OUT");

        List<B09ManifestEntry> entries;
        if (!string.IsNullOrWhiteSpace(manifestPath) && File.Exists(manifestPath))
        {
            entries = JsonSerializer.Deserialize<List<B09ManifestEntry>>(
                await File.ReadAllTextAsync(manifestPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            Assert.NotEmpty(entries);
        }
        else
        {
            // Standalone dotnet test fallback using pinned fixtures
            var readingPath = Path.Combine(AppContext.BaseDirectory, "reading-13q.json");
            var readingBytes = await File.ReadAllBytesAsync(readingPath);
            var readingSha = Convert.ToHexStringLower(SHA256.HashData(readingBytes));
            entries = [new B09ManifestEntry("reading", "offline-reading-fixture", readingPath, readingSha, readingSha, 13)];
        }

        await using var host = await ExamServiceTestHost.Start();
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = host.App.GetTestServer().CreateHandler() });
        var grpcClient = new ExamInternal.ExamInternalClient(channel.Intercept(headers =>
        {
            headers.Add("x-internal-key", ExamServiceTestHost.Key);
            return headers;
        }));
        await using var attempts = new OfflineAttemptDbContext();
        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.UserId).Returns(Guid.NewGuid());
        var graders = new QuestionGraderFactory([
            new SingleChoiceGraderRegistration(new SingleChoiceGrader()),
            new MultipleChoiceGraderRegistration(new MultipleChoiceGrader()),
            new CompletionGraderRegistration(new CompletionGrader()),
            new ShortAnswerGraderRegistration(new ShortAnswerGrader())
        ]);
        var attemptService = new AttemptService(attempts, new ExamGateway(grpcClient), user.Object,
            new AnswerKeyBuilder(new AnswerValidator()), new IndexBuilder(), new AnswerValidator(),
            Mock.Of<IPlacementWorkflow>(), Mock.Of<MassTransit.IPublishEndpoint>(), graders,
            Mock.Of<ISkillRagExplainer>(), new SectionContextLookup());

        var verified = new List<object>();

        foreach (var entry in entries)
        {
            var rawBytes = await File.ReadAllBytesAsync(entry.ArtifactPath);
            var computedRawSha = Convert.ToHexStringLower(SHA256.HashData(rawBytes));
            Assert.Equal(entry.RawFileSha256, computedRawSha);

            var artifactNode = JsonNode.Parse(rawBytes)!;
            Login(host);
            var importResp = await Json(await host.Http.PostAsJsonAsync($"{Admin}/import-draft", new
            {
                artifact = artifactNode,
                domain = entry.Domain,
                sourceRunId = entry.JobId,
                artifactSha256 = entry.ArtifactSha256,
            }));
            var examId = ExamId(importResp);
            var exam = await Load(host, examId);
            Assert.Equal(ExamStatus.Draft, exam.Status);
            Assert.Equal(entry.JobId, exam.SourceRunId);
            // AdminDraftImport validated entry.ArtifactSha256 against the raw artifact before storing canonical SHA-256.
            Assert.Matches("^[a-f0-9]{64}$", exam.ArtifactSha256!);

            // Approve -> records ApprovedRevisionSha256 -> Publish by ADMIN
            var approveJson = await Json(await ApproveCurrent(host, examId));
            var approvedRevSha = approveJson.GetProperty("approvedRevisionSha256").GetString()!;
            Assert.Matches("^[a-f0-9]{64}$", approvedRevSha);

            var pubResp = await Publish(host, exam);
            pubResp.EnsureSuccessStatusCode();
            var published = await Load(host, examId);
            Assert.Equal(ExamStatus.Published, published.Status);

            // Start attempt via real gRPC -> verify PaperJson delivery contains ZERO leaked keys
            var start = ReadResult<AttemptStartResponse>(await attemptService.StartAttempt(new(examId), default));
            var studentPaper = start.Paper.GetRawText();
            Assert.DoesNotContain("\"isCorrect\"", studentPaper);
            Assert.DoesNotContain("AcceptText", studentPaper);

            // Construct 100%-correct answers directly from the imported exam's stored answer keys
            var answers = BuildCorrectAnswers(published);
            Assert.Equal(entry.ExpectedQuestionCount, answers.Count);

            var submitRes = await attemptService.Submit(start.AttemptId, new(answers), default);
            Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(submitRes).StatusCode);
            var submitted = JsonSerializer.SerializeToElement(ReadResult<object>(submitRes));
            var correctCount = submitted.GetProperty("correctCount").GetInt32();
            var totalPoints = submitted.GetProperty("totalPoints").GetDecimal();
            Assert.Equal(entry.ExpectedQuestionCount, correctCount);
            Assert.Equal((decimal)entry.ExpectedQuestionCount, totalPoints);

            verified.Add(new
            {
                domain = entry.Domain,
                source_run_id = exam.SourceRunId,
                harness_job_id_matched = exam.SourceRunId == entry.JobId,
                raw_file_sha256 = computedRawSha,
                raw_file_sha256_matched = computedRawSha == entry.RawFileSha256,
                harness_receipt_artifact_sha256 = entry.ArtifactSha256,
                harness_receipt_sha256_accepted_by_import = true,
                exam_canonical_artifact_sha256 = exam.ArtifactSha256,
                exam_id = examId,
                approved_revision_sha256 = approvedRevSha,
                published_status = published.Status,
                attempt_id = start.AttemptId,
                graded_correct = correctCount,
                graded_total = entry.ExpectedQuestionCount,
            });
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(verified, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static List<AnswerItem> BuildCorrectAnswers(Exam exam)
    {
        var items = new List<AnswerItem>();
        foreach (var sec in exam.Sections.OrderBy(s => s.Idx))
        {
            foreach (var q in sec.Questions.OrderBy(x => x.Idx))
            {
                var correctOpts = q.Options.Where(o => o.IsCorrect).Select(o => o.Id).ToList();
                if (correctOpts.Count > 0)
                {
                    items.Add(new AnswerItem(q.Id, sec.Id, correctOpts, null));
                    continue;
                }

                string? textAnswer = null;
                if (q.BlankAcceptTexts is { Count: > 0 })
                {
                    var dict = q.BlankAcceptTexts.ToDictionary(
                        kv => kv.Key,
                        kv => kv.Value is { Length: > 0 } ? kv.Value[0] : "");
                    textAnswer = q.Type == QuestionType.SentenceCompletion && dict.Count == 1
                        ? dict.Values.First()
                        : JsonSerializer.Serialize(dict);
                }
                else if (q.ShortAnswerAcceptTexts is { Count: > 0 })
                {
                    textAnswer = q.ShortAnswerAcceptTexts[0];
                }
                else if (q.MatchPairs is { Count: > 0 })
                {
                    var dict = q.MatchPairs.ToDictionary(
                        kv => kv.Key,
                        kv => kv.Value is { Length: > 0 } ? kv.Value[0] : "");
                    textAnswer = JsonSerializer.Serialize(dict);
                }
                items.Add(new AnswerItem(q.Id, sec.Id, null, textAnswer ?? ""));
            }
        }
        return items;
    }
}

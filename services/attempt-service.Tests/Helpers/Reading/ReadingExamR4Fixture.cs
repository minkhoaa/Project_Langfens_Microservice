using System.Security.Cryptography;
using System.Text.Json;
using attempt_service.Contracts.Attempt;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using attempt_service.Features.Attempt.AttemptEndpoint;
using attempt_service.Features.Helpers;
using attempt_service.Features.Helpers.RagExplainer;
using exam_service.Application.Common;
using exam_service.Domains.Entities;
using Google.Protobuf;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Shared.Grpc.ExamInternal;
using Xunit;

namespace attempt_service.Tests.Helpers.Reading;

/// <summary>
/// Authoring to persisted identity mapping record.
/// Maps local authoring IDs to real persisted EF Core database GUIDs.
/// </summary>
public sealed record AuthoringToPersistedIdentityMap(
    Guid ExamId,
    Guid SectionId,
    Dictionary<string, Guid> GroupIdMap,
    Dictionary<string, Guid> QuestionIdMap,
    Dictionary<string, Guid> OptionIdMap,
    Dictionary<Guid, string> PersistedToAuthoringQuestionMap,
    Dictionary<Guid, string> PersistedToAuthoringOptionMap
);

/// <summary>
/// Disposable fixture that loads the actual r4 Reading exam JSON artifact,
/// asserts its SHA-256 hash, persists the entity graph to an isolated InMemory database,
/// constructs the real identity mapping, and prepares an Attempt and AttemptService.
/// </summary>
public sealed class ReadingExamR4Fixture : IAsyncDisposable
{
    public const string ExpectedArtifactSha256 = "4958e156c7e4b0183f55633dedccbab2807166d0fd4f322cdd424303079c6f54";

    internal OfflineExamDbContext ExamDb { get; }
    internal OfflineAttemptDbContext AttemptDb { get; }
    public AuthoringToPersistedIdentityMap IdentityMap { get; }
    public Exam PersistedExam { get; }
    public InternalDeliveryExam PrivateProtoSnapshot { get; }
    public InternalDeliveryExam StudentProtoSnapshot { get; }
    public Guid UserId { get; private set; }
    public Guid AttemptId { get; private set; }
    public AttemptService Service { get; }
    public Mock<ISkillRagExplainer> RagMock { get; } = new();

    private ReadingExamR4Fixture(
        OfflineExamDbContext examDb,
        OfflineAttemptDbContext attemptDb,
        Exam exam,
        AuthoringToPersistedIdentityMap identityMap,
        InternalDeliveryExam privateProto,
        InternalDeliveryExam studentProto,
        Guid userId,
        Guid attemptId)
    {
        ExamDb = examDb;
        AttemptDb = attemptDb;
        PersistedExam = exam;
        IdentityMap = identityMap;
        PrivateProtoSnapshot = privateProto;
        StudentProtoSnapshot = studentProto;
        UserId = userId;
        AttemptId = attemptId;

        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.UserId).Returns(UserId);

        var graderFactory = new QuestionGraderFactory([
            new SingleChoiceGraderRegistration(new SingleChoiceGrader()),
            new MultipleChoiceGraderRegistration(new MultipleChoiceGrader()),
            new CompletionGraderRegistration(new CompletionGrader()),
            new LabelGraderRegistration(new LabelGrader()),
            new MatchingHeadingGraderRegistration(new MatchingHeadingGrader()),
            new FlowChartGraderRegistration(new FlowChartGrader()),
            new ShortAnswerGraderRegistration(new ShortAnswerGrader())
        ]);

        RagMock.Setup(r => r.ExplainAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync((RagFeedbackEnvelopeDto?)null);

        var publisher = new Mock<MassTransit.IPublishEndpoint>();

        Service = new AttemptService(
            AttemptDb,
            null!,
            user.Object,
            new AnswerKeyBuilder(new AnswerValidator()),
            new IndexBuilder(),
            new AnswerValidator(),
            null!,
            publisher.Object,
            graderFactory,
            RagMock.Object,
            new SectionContextLookup());
    }

    public static string LocateArtifactPath()
    {
        var cur = AppContext.BaseDirectory;
        string? repoRoot = null;
        while (!string.IsNullOrEmpty(cur) && cur != Path.GetPathRoot(cur))
        {
            if (File.Exists(Path.Combine(cur, "Project_Langfens_Microservice.sln")))
            {
                repoRoot = cur;
                break;
            }
            cur = Path.GetDirectoryName(cur);
        }

        if (repoRoot == null)
            throw new FileNotFoundException("Could not locate repository root containing Project_Langfens_Microservice.sln");

        var path = Path.Combine(repoRoot,
            "services/generation-harness/.generation/reading/test/fixtures/r4/exam.r4.json");

        if (!File.Exists(path))
            throw new FileNotFoundException($"exam.r4.json not found at {path}");

        return path;
    }

    public static async Task<ReadingExamR4Fixture> CreateAsync()
    {
        var artifactPath = LocateArtifactPath();
        var bytes = await File.ReadAllBytesAsync(artifactPath);

        // Verify SHA-256 byte integrity
        using var sha256 = SHA256.Create();
        var actualHash = Convert.ToHexStringLower(sha256.ComputeHash(bytes));
        Assert.Equal(ExpectedArtifactSha256, actualHash);

        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;

        var examDb = new OfflineExamDbContext(OfflineExamDbContext.Options(Guid.NewGuid().ToString()));

        var examId = Guid.NewGuid();
        var exam = new Exam
        {
            Id = examId,
            Slug = root.GetProperty("slug").GetString()!,
            Title = root.GetProperty("title").GetString()!,
            Category = root.TryGetProperty("category", out var catProp) ? catProp.GetString()! : "IELTS",
            Level = root.TryGetProperty("level", out var lvlProp) ? lvlProp.GetString()! : "B1",
            DurationMin = root.TryGetProperty("durationMin", out var durProp) ? durProp.GetInt32() : 60,
            Status = "Published",
            CreatedAt = DateTime.UtcNow
        };

        var groupIdMap = new Dictionary<string, Guid>();
        var questionIdMap = new Dictionary<string, Guid>();
        var optionIdMap = new Dictionary<string, Guid>();
        var persistedToQuestionMap = new Dictionary<Guid, string>();
        var persistedToOptionMap = new Dictionary<Guid, string>();

        var secElem = root.GetProperty("sections")[0];
        var localSecId = secElem.GetProperty("id").GetString()!; // "section-1"
        var sectionId = Guid.NewGuid();

        var section = new ExamSection
        {
            Id = sectionId,
            ExamId = examId,
            Idx = secElem.GetProperty("idx").GetInt32(),
            Title = secElem.GetProperty("title").GetString()!,
            InstructionsMd = secElem.TryGetProperty("instructionsMd", out var instProp) ? instProp.GetString() : null,
            PassageMd = secElem.TryGetProperty("passageMd", out var passProp) ? passProp.GetString() : null
        };
        exam.Sections.Add(section);

        foreach (var grpElem in secElem.GetProperty("questionGroups").EnumerateArray())
        {
            var localGrpId = grpElem.GetProperty("id").GetString()!;
            var grpId = Guid.NewGuid();
            groupIdMap[localGrpId] = grpId;

            var group = new ExamQuestionGroup
            {
                Id = grpId,
                SectionId = sectionId,
                Idx = grpElem.GetProperty("idx").GetInt32(),
                StartIdx = grpElem.GetProperty("startIdx").GetInt32(),
                EndIdx = grpElem.GetProperty("endIdx").GetInt32(),
                InstructionMd = grpElem.GetProperty("instructionMd").GetString()!
            };
            section.QuestionGroups.Add(group);

            foreach (var qElem in grpElem.GetProperty("questions").EnumerateArray())
            {
                var localQId = qElem.GetProperty("id").GetString()!;
                var qId = Guid.NewGuid();
                questionIdMap[localQId] = qId;
                persistedToQuestionMap[qId] = localQId;

                var question = new ExamQuestion
                {
                    Id = qId,
                    SectionId = sectionId,
                    GroupId = grpId,
                    Idx = qElem.GetProperty("idx").GetInt32(),
                    Type = qElem.GetProperty("type").GetString()!,
                    Skill = qElem.GetProperty("skill").GetString()!,
                    Difficulty = qElem.TryGetProperty("difficulty", out var diffProp) ? diffProp.GetInt32() : 2,
                    PromptMd = qElem.GetProperty("promptMd").GetString()!,
                    ExplanationMd = qElem.TryGetProperty("explanationMd", out var expProp) ? expProp.GetString() : null
                };

                // Options for choice questions
                if (qElem.TryGetProperty("options", out var optsElem))
                {
                    foreach (var optElem in optsElem.EnumerateArray())
                    {
                        var localOptId = optElem.GetProperty("id").GetString()!;
                        var optId = Guid.NewGuid();
                        optionIdMap[localOptId] = optId;
                        persistedToOptionMap[optId] = localOptId;

                        var option = new ExamOption
                        {
                            Id = optId,
                            QuestionId = qId,
                            Idx = optElem.GetProperty("idx").GetInt32(),
                            ContentMd = optElem.GetProperty("contentMd").GetString()!,
                            IsCorrect = optElem.TryGetProperty("isCorrect", out var corrProp) && corrProp.GetBoolean()
                        };
                        question.Options.Add(option);
                    }
                }

                // ShortAnswerAcceptTexts
                if (qElem.TryGetProperty("shortAnswerAcceptTexts", out var saElem) && saElem.ValueKind == JsonValueKind.Array)
                {
                    question.ShortAnswerAcceptTexts = saElem.EnumerateArray()
                        .Select(x => x.GetString()!)
                        .Where(x => !string.IsNullOrEmpty(x))
                        .ToList();
                }

                // BlankAcceptTexts
                if (qElem.TryGetProperty("blankAcceptTexts", out var batElem) && batElem.ValueKind == JsonValueKind.Object)
                {
                    var map = new Dictionary<string, string[]?>();
                    foreach (var prop in batElem.EnumerateObject())
                    {
                        if (prop.Value.ValueKind == JsonValueKind.Array)
                        {
                            map[prop.Name] = prop.Value.EnumerateArray()
                                .Select(x => x.GetString())
                                .Where(x => x != null)
                                .Select(x => x!)
                                .ToArray();
                        }
                    }
                    question.BlankAcceptTexts = map;
                }

                group.Questions.Add(question);
                section.Questions.Add(question);
            }
        }

        examDb.Exams.Add(exam);
        await examDb.SaveChangesAsync();

        var identityMap = new AuthoringToPersistedIdentityMap(
            examId,
            sectionId,
            groupIdMap,
            questionIdMap,
            optionIdMap,
            persistedToQuestionMap,
            persistedToOptionMap);

        // Build Proto snapshots using production ProtoHelper
        var privateProto = ProtoHelper.MapToProto(exam, showAnswers: true);
        var studentProto = ProtoHelper.MapToProto(exam, showAnswers: false);

        var attemptDb = new OfflineAttemptDbContext();
        var paperJson = JsonDocument.Parse(JsonFormatter.Default.Format(privateProto));
        var attempt = new Attempt
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            ExamId = examId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            DurationSec = exam.DurationMin * 60,
            PaperJson = paperJson,
            Status = AttemptStatus.Started
        };
        attemptDb.Attempts.Add(attempt);
        await attemptDb.SaveChangesAsync();

        var fixture = new ReadingExamR4Fixture(
            examDb,
            attemptDb,
            exam,
            identityMap,
            privateProto,
            studentProto,
            attempt.UserId,
            attempt.Id);

        return fixture;
    }

    public Guid GetQuestionGuid(string localQId) => IdentityMap.QuestionIdMap[localQId];
    public Guid GetOptionGuid(string localOptId) => IdentityMap.OptionIdMap[localOptId];

    /// <summary>
    /// Constructs a canonical 13/13 correct SubmitRequest using verified persisted UUIDs.
    /// </summary>
    public SubmitRequest CreateAllCorrectSubmitRequest()
    {
        var answers = new List<AnswerItem>
        {
            // q01: TRUE_FALSE_NOT_GIVEN -> True (q01:option:1)
            new(GetQuestionGuid("q01"), IdentityMap.SectionId, [GetOptionGuid("q01:option:1")], null),
            // q02: TRUE_FALSE_NOT_GIVEN -> True (q02:option:1)
            new(GetQuestionGuid("q02"), IdentityMap.SectionId, [GetOptionGuid("q02:option:1")], null),
            // q03: TRUE_FALSE_NOT_GIVEN -> False (q03:option:2)
            new(GetQuestionGuid("q03"), IdentityMap.SectionId, [GetOptionGuid("q03:option:2")], null),
            // q04: TRUE_FALSE_NOT_GIVEN -> Not Given (q04:option:3)
            new(GetQuestionGuid("q04"), IdentityMap.SectionId, [GetOptionGuid("q04:option:3")], null),

            // q05: MULTIPLE_CHOICE_SINGLE -> Option 1 ("Conversion to shrimp and prawn ponds")
            new(GetQuestionGuid("q05"), IdentityMap.SectionId, [GetOptionGuid("q05:option:1")], null),
            // q06: MULTIPLE_CHOICE_SINGLE -> Option 1 ("Rhizophora")
            new(GetQuestionGuid("q06"), IdentityMap.SectionId, [GetOptionGuid("q06:option:1")], null),
            // q07: MULTIPLE_CHOICE_SINGLE -> Option 1 ("It lies on the Bangladesh-India border...")
            new(GetQuestionGuid("q07"), IdentityMap.SectionId, [GetOptionGuid("q07:option:1")], null),

            // q08: SHORT_ANSWER -> "2020"
            new(GetQuestionGuid("q08"), IdentityMap.SectionId, [], "2020"),
            // q09: SHORT_ANSWER -> "vivipary"
            new(GetQuestionGuid("q09"), IdentityMap.SectionId, [], "vivipary"),
            // q10: SHORT_ANSWER -> "Miocene"
            new(GetQuestionGuid("q10"), IdentityMap.SectionId, [], "Miocene"),

            // q11: SENTENCE_COMPLETION -> blank [1] = "leaves" (JSON or plain text)
            new(GetQuestionGuid("q11"), IdentityMap.SectionId, [], JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = "leaves" })),
            // q12: SENTENCE_COMPLETION -> blank [1] = "squeeze"
            new(GetQuestionGuid("q12"), IdentityMap.SectionId, [], JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = "squeeze" })),

            // q13: NOTE_COMPLETION -> blank [1] = "blue carbon"
            new(GetQuestionGuid("q13"), IdentityMap.SectionId, [], JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = "blue carbon" }))
        };

        return new SubmitRequest(answers);
    }

    public async ValueTask DisposeAsync()
    {
        await ExamDb.DisposeAsync();
        await AttemptDb.DisposeAsync();
    }
}

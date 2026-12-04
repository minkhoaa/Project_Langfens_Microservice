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
using Moq;
using Shared.Grpc.ExamInternal;
using Xunit;

namespace attempt_service.Tests.Helpers.Reading;

/// <summary>
/// Disposable test fixture for the complete 40-question IELTS Academic Reading examination.
/// Loads the exact 40-question artifact, verifies SHA-256 integrity, persists to in-memory EF Core database,
/// constructs gRPC proto snapshots, and initializes AttemptService with all question graders.
/// </summary>
public sealed class ReadingExam40QFixture : IAsyncDisposable
{
    public const string ExpectedArtifactSha256 = "6b1b70e6aca7e82d51de79609f757112ab548b329e9c4b71ef6b7c857152ca6c";

    internal OfflineExamDbContext ExamDb { get; }
    internal OfflineAttemptDbContext AttemptDb { get; }
    public Exam PersistedExam { get; }
    public InternalDeliveryExam PrivateProtoSnapshot { get; }
    public InternalDeliveryExam StudentProtoSnapshot { get; }
    public Guid UserId { get; }
    public Guid AttemptId { get; }
    public AttemptService Service { get; }
    public Dictionary<int, Guid> QuestionIndexToGuidMap { get; } = new();
    public Dictionary<Guid, Guid> QuestionToSectionMap { get; } = new();

    private ReadingExam40QFixture(
        OfflineExamDbContext examDb,
        OfflineAttemptDbContext attemptDb,
        Exam exam,
        InternalDeliveryExam privateProto,
        InternalDeliveryExam studentProto,
        Guid userId,
        Guid attemptId,
        Dictionary<int, Guid> qIndexMap,
        Dictionary<Guid, Guid> qSecMap)
    {
        ExamDb = examDb;
        AttemptDb = attemptDb;
        PersistedExam = exam;
        PrivateProtoSnapshot = privateProto;
        StudentProtoSnapshot = studentProto;
        UserId = userId;
        AttemptId = attemptId;
        QuestionIndexToGuidMap = qIndexMap;
        QuestionToSectionMap = qSecMap;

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

        var ragMock = new Mock<ISkillRagExplainer>();
        ragMock.Setup(r => r.ExplainAsync(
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
            ragMock.Object,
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
            "services/generation-harness/.generation/artifacts/ielts-academic-reading-complete-40q/exam.json");

        if (!File.Exists(path))
            throw new FileNotFoundException($"40-question exam artifact not found at {path}");

        return path;
    }

    public static async Task<ReadingExam40QFixture> CreateAsync()
    {
        var artifactPath = LocateArtifactPath();
        var bytes = await File.ReadAllBytesAsync(artifactPath);

        // Verify exact artifact integrity
        using (var sha256 = SHA256.Create())
        {
            var actualHash = Convert.ToHexStringLower(sha256.ComputeHash(bytes));
            Assert.Equal(ExpectedArtifactSha256, actualHash);
        }

        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;

        var examDb = new OfflineExamDbContext(OfflineExamDbContext.Options(Guid.NewGuid().ToString()));

        var examId = Guid.Parse(root.GetProperty("id").GetString()!);
        var exam = new Exam
        {
            Id = examId,
            Slug = root.GetProperty("slug").GetString()!,
            Title = root.GetProperty("title").GetString()!,
            Category = root.TryGetProperty("category", out var catProp) ? catProp.GetString()! : "IELTS_ACADEMIC_READING",
            Level = root.TryGetProperty("level", out var lvlProp) ? lvlProp.GetString()! : "ACADEMIC",
            DurationMin = root.TryGetProperty("durationMin", out var durProp) ? durProp.GetInt32() : 60,
            Status = "Published",
            CreatedAt = DateTime.UtcNow
        };

        var qIndexMap = new Dictionary<int, Guid>();
        var qSecMap = new Dictionary<Guid, Guid>();

        foreach (var secElem in root.GetProperty("sections").EnumerateArray())
        {
            var secId = Guid.Parse(secElem.GetProperty("id").GetString()!);
            var section = new ExamSection
            {
                Id = secId,
                ExamId = examId,
                Idx = secElem.GetProperty("idx").GetInt32(),
                Title = secElem.GetProperty("title").GetString()!,
                InstructionsMd = secElem.TryGetProperty("instructionsMd", out var instProp) ? instProp.GetString() : null,
                PassageMd = secElem.TryGetProperty("passageMd", out var passProp) ? passProp.GetString() : null
            };
            exam.Sections.Add(section);

            foreach (var grpElem in secElem.GetProperty("questionGroups").EnumerateArray())
            {
                var grpId = Guid.Parse(grpElem.GetProperty("id").GetString()!);
                var group = new ExamQuestionGroup
                {
                    Id = grpId,
                    SectionId = secId,
                    Idx = grpElem.GetProperty("idx").GetInt32(),
                    StartIdx = grpElem.GetProperty("startIdx").GetInt32(),
                    EndIdx = grpElem.GetProperty("endIdx").GetInt32(),
                    InstructionMd = grpElem.GetProperty("instructionMd").GetString()!
                };
                section.QuestionGroups.Add(group);

                foreach (var qElem in grpElem.GetProperty("questions").EnumerateArray())
                {
                    var qId = Guid.Parse(qElem.GetProperty("id").GetString()!);
                    var qIdx = qElem.GetProperty("idx").GetInt32();
                    qIndexMap[qIdx] = qId;
                    qSecMap[qId] = secId;

                    var question = new ExamQuestion
                    {
                        Id = qId,
                        SectionId = secId,
                        GroupId = grpId,
                        Idx = qIdx,
                        Type = qElem.GetProperty("type").GetString()!,
                        Skill = qElem.GetProperty("skill").GetString()!,
                        Difficulty = qElem.TryGetProperty("difficulty", out var diffProp) ? diffProp.GetInt32() : 2,
                        PromptMd = qElem.GetProperty("promptMd").GetString()!,
                        ExplanationMd = qElem.TryGetProperty("explanationMd", out var expProp) ? expProp.GetString() : null
                    };

                    if (qElem.TryGetProperty("options", out var optsElem))
                    {
                        foreach (var optElem in optsElem.EnumerateArray())
                        {
                            var optId = Guid.Parse(optElem.GetProperty("id").GetString()!);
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

                    if (qElem.TryGetProperty("shortAnswerAcceptTexts", out var saElem) && saElem.ValueKind == JsonValueKind.Array)
                    {
                        question.ShortAnswerAcceptTexts = saElem.EnumerateArray()
                            .Select(x => x.GetString()!)
                            .Where(x => !string.IsNullOrEmpty(x))
                            .ToList();
                    }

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
        }

        examDb.Exams.Add(exam);
        await examDb.SaveChangesAsync();

        var privateProto = ProtoHelper.MapToProto(exam, showAnswers: true);
        var studentProto = ProtoHelper.MapToProto(exam, showAnswers: false);

        var attemptDb = new OfflineAttemptDbContext();
        var paperJson = JsonDocument.Parse(JsonFormatter.Default.Format(privateProto));
        var userId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();

        var attempt = new Attempt
        {
            Id = attemptId,
            UserId = userId,
            ExamId = examId,
            StartedAt = DateTime.UtcNow.AddMinutes(-10),
            DurationSec = exam.DurationMin * 60,
            PaperJson = paperJson,
            Status = AttemptStatus.Started
        };
        attemptDb.Attempts.Add(attempt);
        await attemptDb.SaveChangesAsync();

        return new ReadingExam40QFixture(
            examDb,
            attemptDb,
            exam,
            privateProto,
            studentProto,
            userId,
            attemptId,
            qIndexMap,
            qSecMap);
    }

    public Guid GetQuestionGuid(int idx) => QuestionIndexToGuidMap[idx];
    public Guid GetSectionGuidForQuestion(Guid qId) => QuestionToSectionMap[qId];

    /// <summary>
    /// Constructs a full 40/40 correct SubmitRequest using verified answers from the fixture.
    /// </summary>
    public SubmitRequest CreateAllCorrectSubmitRequest()
    {
        var answers = new List<AnswerItem>
        {
            // Q1-Q6: TRUE_FALSE_NOT_GIVEN
            new(GetQuestionGuid(1), GetSectionGuidForQuestion(GetQuestionGuid(1)), [Guid.Parse("01928000-0000-7000-8000-000000000001")], null), // True
            new(GetQuestionGuid(2), GetSectionGuidForQuestion(GetQuestionGuid(2)), [Guid.Parse("01928000-0000-7000-8000-000000000006")], null), // Not Given
            new(GetQuestionGuid(3), GetSectionGuidForQuestion(GetQuestionGuid(3)), [Guid.Parse("01928000-0000-7000-8000-000000000008")], null), // False
            new(GetQuestionGuid(4), GetSectionGuidForQuestion(GetQuestionGuid(4)), [Guid.Parse("01928000-0000-7000-8000-000000000010")], null), // True
            new(GetQuestionGuid(5), GetSectionGuidForQuestion(GetQuestionGuid(5)), [Guid.Parse("01928000-0000-7000-8000-000000000014")], null), // False
            new(GetQuestionGuid(6), GetSectionGuidForQuestion(GetQuestionGuid(6)), [Guid.Parse("01928000-0000-7000-8000-000000000016")], null), // True

            // Q7-Q10: TABLE_COMPLETION (single blank)
            new(GetQuestionGuid(7), GetSectionGuidForQuestion(GetQuestionGuid(7)), [], "{\"1\":\"barrier\"}"),
            new(GetQuestionGuid(8), GetSectionGuidForQuestion(GetQuestionGuid(8)), [], "{\"1\":\"radiation\"}"),
            new(GetQuestionGuid(9), GetSectionGuidForQuestion(GetQuestionGuid(9)), [], "{\"1\":\"scaffolding\"}"),
            new(GetQuestionGuid(10), GetSectionGuidForQuestion(GetQuestionGuid(10)), [], "{\"1\":\"vented\"}"),

            // Q11-Q13: SHORT_ANSWER
            new(GetQuestionGuid(11), GetSectionGuidForQuestion(GetQuestionGuid(11)), [], "faludeh"),
            new(GetQuestionGuid(12), GetSectionGuidForQuestion(GetQuestionGuid(12)), [], "qanats"),
            new(GetQuestionGuid(13), GetSectionGuidForQuestion(GetQuestionGuid(13)), [], "refrigeration units"),

            // Q14-Q18: MULTIPLE_CHOICE_SINGLE (Matching Information projection)
            new(GetQuestionGuid(14), GetSectionGuidForQuestion(GetQuestionGuid(14)), [Guid.Parse("01928000-0000-7000-8000-000000000023")], null), // E
            new(GetQuestionGuid(15), GetSectionGuidForQuestion(GetQuestionGuid(15)), [Guid.Parse("01928000-0000-7000-8000-000000000028")], null), // D
            new(GetQuestionGuid(16), GetSectionGuidForQuestion(GetQuestionGuid(16)), [Guid.Parse("01928000-0000-7000-8000-000000000031")], null), // A
            new(GetQuestionGuid(17), GetSectionGuidForQuestion(GetQuestionGuid(17)), [Guid.Parse("01928000-0000-7000-8000-000000000042")], null), // F
            new(GetQuestionGuid(18), GetSectionGuidForQuestion(GetQuestionGuid(18)), [Guid.Parse("01928000-0000-7000-8000-000000000044")], null), // B

            // Q19-Q22: SENTENCE_COMPLETION (single blank)
            new(GetQuestionGuid(19), GetSectionGuidForQuestion(GetQuestionGuid(19)), [], "{\"1\":\"Sunlight\"}"),
            new(GetQuestionGuid(20), GetSectionGuidForQuestion(GetQuestionGuid(20)), [], "{\"1\":\"baleen\"}"),
            new(GetQuestionGuid(21), GetSectionGuidForQuestion(GetQuestionGuid(21)), [], "{\"1\":\"airguns\"}"),
            new(GetQuestionGuid(22), GetSectionGuidForQuestion(GetQuestionGuid(22)), [], "{\"1\":\"bubble curtains\"}"),

            // Q23-Q26: SUMMARY_COMPLETION (single blank)
            new(GetQuestionGuid(23), GetSectionGuidForQuestion(GetQuestionGuid(23)), [], "{\"1\":\"ascent\"}"),
            new(GetQuestionGuid(24), GetSectionGuidForQuestion(GetQuestionGuid(24)), [], "{\"1\":\"space\"}"),
            new(GetQuestionGuid(25), GetSectionGuidForQuestion(GetQuestionGuid(25)), [], "{\"1\":\"hormones\"}"),
            new(GetQuestionGuid(26), GetSectionGuidForQuestion(GetQuestionGuid(26)), [], "{\"1\":\"voluntary\"}"),

            // Q27-Q31: MULTIPLE_CHOICE_SINGLE
            new(GetQuestionGuid(27), GetSectionGuidForQuestion(GetQuestionGuid(27)), [Guid.Parse("01928000-0000-7000-8000-000000000050")], null), // B
            new(GetQuestionGuid(28), GetSectionGuidForQuestion(GetQuestionGuid(28)), [Guid.Parse("01928000-0000-7000-8000-000000000054")], null), // B
            new(GetQuestionGuid(29), GetSectionGuidForQuestion(GetQuestionGuid(29)), [Guid.Parse("01928000-0000-7000-8000-000000000058")], null), // B
            new(GetQuestionGuid(30), GetSectionGuidForQuestion(GetQuestionGuid(30)), [Guid.Parse("01928000-0000-7000-8000-000000000061")], null), // A
            new(GetQuestionGuid(31), GetSectionGuidForQuestion(GetQuestionGuid(31)), [Guid.Parse("01928000-0000-7000-8000-000000000066")], null), // B

            // Q32-Q36: YES_NO_NOT_GIVEN
            new(GetQuestionGuid(32), GetSectionGuidForQuestion(GetQuestionGuid(32)), [Guid.Parse("01928000-0000-7000-8000-000000000070")], null), // No
            new(GetQuestionGuid(33), GetSectionGuidForQuestion(GetQuestionGuid(33)), [Guid.Parse("01928000-0000-7000-8000-000000000074")], null), // Not Given
            new(GetQuestionGuid(34), GetSectionGuidForQuestion(GetQuestionGuid(34)), [Guid.Parse("01928000-0000-7000-8000-000000000075")], null), // Yes
            new(GetQuestionGuid(35), GetSectionGuidForQuestion(GetQuestionGuid(35)), [Guid.Parse("01928000-0000-7000-8000-000000000079")], null), // No
            new(GetQuestionGuid(36), GetSectionGuidForQuestion(GetQuestionGuid(36)), [Guid.Parse("01928000-0000-7000-8000-000000000081")], null), // Yes

            // Q37-Q40: MULTIPLE_CHOICE_SINGLE (Matching Features projection)
            new(GetQuestionGuid(37), GetSectionGuidForQuestion(GetQuestionGuid(37)), [Guid.Parse("01928000-0000-7000-8000-000000000086")], null), // C
            new(GetQuestionGuid(38), GetSectionGuidForQuestion(GetQuestionGuid(38)), [Guid.Parse("01928000-0000-7000-8000-000000000088")], null), // A
            new(GetQuestionGuid(39), GetSectionGuidForQuestion(GetQuestionGuid(39)), [Guid.Parse("01928000-0000-7000-8000-000000000095")], null), // D
            new(GetQuestionGuid(40), GetSectionGuidForQuestion(GetQuestionGuid(40)), [Guid.Parse("01928000-0000-7000-8000-000000000097")], null)  // B
        };

        return new SubmitRequest(answers);
    }

    public async ValueTask DisposeAsync()
    {
        await ExamDb.DisposeAsync();
        await AttemptDb.DisposeAsync();
    }
}

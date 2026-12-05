using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Domain.Enums;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shared.ExamDto.Contracts.Exam.Enums;
using Shared.Security.Roles;
using Xunit;

namespace attempt_service.Tests.Helpers;

public class PublicExamCatalogContractTests
{
    [Fact]
    public async Task Public_exam_list_enriches_metadata_resolves_covers_and_preserves_explicit_images_without_private_leaks()
    {
        await using var host = await ExamServiceTestHost.Start();
        using (var scope = host.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ExamDbContext>();

            // 1. Single Academic Reading passage without ImageUrl (ecology topic, difficulty 2)
            var singleReading = BuildExam(
                slug: "ielts-reading-mycorrhizal-networks-forest",
                title: "Mycorrhizal Networks and Forest Ecology",
                description: "An academic reading passage on underground forest fungi.",
                level: "B2",
                durationMin: 20,
                imageUrl: null,
                sectionCount: 1,
                questionsPerSection: 13,
                skill: QuestionSkill.Reading,
                difficulty: 2,
                types: [QuestionType.TrueFalseNotGiven, QuestionType.SummaryCompletion, QuestionType.MultipleChoiceSingle]);

            // 2. Full 3-passage Academic Reading exam with explicit custom ImageUrl
            var fullReading = BuildExam(
                slug: "cambridge-18-reading-full-test-1",
                title: "Cambridge IELTS 18 Reading Full Test 1",
                description: "Complete 40-question Academic Reading test.",
                level: "ACADEMIC",
                durationMin: 60,
                imageUrl: "https://res.cloudinary.com/example/image/upload/cambridge-18.png",
                sectionCount: 3,
                questionsPerSection: 13,
                skill: QuestionSkill.Reading,
                difficulty: 3,
                types: [QuestionType.MatchingHeading, QuestionType.YesNoNotGiven]);

            // 3. Single Listening section with AudioUrl
            var listening = BuildExam(
                slug: "mini-ielts-listening-section-2-campus-tour",
                title: "Campus Library Orientation",
                description: "Listening practice from mini-ielts.",
                level: "B1",
                durationMin: 10,
                imageUrl: null,
                sectionCount: 1,
                questionsPerSection: 10,
                skill: QuestionSkill.Listening,
                difficulty: 2,
                types: [QuestionType.NoteCompletion, QuestionType.MultipleChoiceSingle],
                audioUrl: "https://example.invalid/audio.mp3");

            db.Exams.AddRange(singleReading, fullReading, listening);
            await db.SaveChangesAsync();
        }

        // Anonymous public catalog listing
        var allRes = await host.Http.GetAsync("/api/public/exam/getall?page=1&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, allRes.StatusCode);
        var rawJson = await allRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-", rawJson);
        Assert.DoesNotContain("Draft", rawJson);
        Assert.DoesNotContain("Archived", rawJson);

        using var doc = JsonDocument.Parse(rawJson);
        var items = doc.RootElement.GetProperty("data").EnumerateArray().ToList();

        var single = items.Single(i => i.GetProperty("slug").GetString() == "ielts-reading-mycorrhizal-networks-forest");
        Assert.Equal("READING", single.GetProperty("skill").GetString());
        Assert.Equal("SINGLE", single.GetProperty("examMode").GetString());
        Assert.Equal(1, single.GetProperty("partNumber").GetInt32());
        Assert.Equal("Passage 1", single.GetProperty("unitLabel").GetString());
        Assert.Equal("ACADEMIC", single.GetProperty("track").GetString());
        Assert.Equal("Langfens Original", single.GetProperty("sourceName").GetString());
        Assert.Equal(1, single.GetProperty("sectionCount").GetInt32());
        Assert.Equal(13, single.GetProperty("questionCount").GetInt32());
        Assert.Equal("/uploads/exam-covers/ecology-forest.svg", single.GetProperty("imageUrl").GetString());
        Assert.Contains("True / False / Not Given",
            single.GetProperty("questionTypeLabels").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("Ecology & Forestry",
            single.GetProperty("tags").EnumerateArray().Select(x => x.GetString()));

        var full = items.Single(i => i.GetProperty("slug").GetString() == "cambridge-18-reading-full-test-1");
        Assert.Equal("FULL", full.GetProperty("examMode").GetString());
        Assert.Equal(JsonValueKind.Null, full.GetProperty("partNumber").ValueKind);
        Assert.Equal("Full Test", full.GetProperty("unitLabel").GetString());
        Assert.Equal("Cambridge IELTS", full.GetProperty("sourceName").GetString());
        Assert.Equal(3, full.GetProperty("sectionCount").GetInt32());
        Assert.Equal(39, full.GetProperty("questionCount").GetInt32());
        Assert.Equal("https://res.cloudinary.com/example/image/upload/cambridge-18.png",
            full.GetProperty("imageUrl").GetString());

        var listen = items.Single(i => i.GetProperty("slug").GetString() == "mini-ielts-listening-section-2-campus-tour");
        Assert.Equal("LISTENING", listen.GetProperty("skill").GetString());
        Assert.Equal("SINGLE", listen.GetProperty("examMode").GetString());
        Assert.Equal(2, listen.GetProperty("partNumber").GetInt32());
        Assert.Equal("Section 2", listen.GetProperty("unitLabel").GetString());
        Assert.Equal("Mini IELTS", listen.GetProperty("sourceName").GetString());
        Assert.Equal("/uploads/exam-covers/listening-campus.svg", listen.GetProperty("imageUrl").GetString());

        // Filter query parameters: skill, examMode, source, search, comma-separated questionTypes
        var filteredFull = await host.Http.GetAsync(
            "/api/public/exam/getall?page=1&pageSize=20&skill=READING&examMode=FULL&source=cambridge-ielts");
        filteredFull.EnsureSuccessStatusCode();
        using var fullDoc = JsonDocument.Parse(await filteredFull.Content.ReadAsStringAsync());
        var onlyFull = Assert.Single(fullDoc.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal("cambridge-18-reading-full-test-1", onlyFull.GetProperty("slug").GetString());

        var filteredSearch = await host.Http.GetAsync(
            "/api/public/exam/getall?page=1&pageSize=20&skill=LISTENING&partNumber=2&search=orientation");
        filteredSearch.EnsureSuccessStatusCode();
        using var searchDoc = JsonDocument.Parse(await filteredSearch.Content.ReadAsStringAsync());
        var onlyListen = Assert.Single(searchDoc.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal("mini-ielts-listening-section-2-campus-tour", onlyListen.GetProperty("slug").GetString());

        // Question-bank types (label + examCount) & multi-type comma-separated exams lookup
        host.Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Jwt(Roles.User));
        var typesRes = await host.Http.GetAsync("/api/question-bank/types?skill=READING");
        typesRes.EnsureSuccessStatusCode();
        using var typesDoc = JsonDocument.Parse(await typesRes.Content.ReadAsStringAsync());
        var tfng = typesDoc.RootElement.GetProperty("data").EnumerateArray()
            .Single(t => t.GetProperty("type").GetString() == QuestionType.TrueFalseNotGiven);
        Assert.Equal("True / False / Not Given", tfng.GetProperty("label").GetString());
        Assert.Equal(1, tfng.GetProperty("examCount").GetInt32());
        Assert.True(tfng.GetProperty("count").GetInt32() > 0);

        var multiTypeRes = await host.Http.GetAsync(
            $"/api/question-bank/exams?type={QuestionType.MatchingHeading},{QuestionType.NoteCompletion}&page=1&pageSize=20");
        multiTypeRes.EnsureSuccessStatusCode();
        using var multiDoc = JsonDocument.Parse(await multiTypeRes.Content.ReadAsStringAsync());
        var slugs = multiDoc.RootElement.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("slug").GetString())
            .ToHashSet();
        Assert.Contains("cambridge-18-reading-full-test-1", slugs);
        Assert.Contains("mini-ielts-listening-section-2-campus-tour", slugs);
    }

    [Fact]
    public async Task Attempt_public_exam_stats_aggregates_counts_per_exam_without_user_data()
    {
        await using var fixture = await AttemptAnswerFixture.Create(seedAnswer: false);
        var examA = Guid.NewGuid();
        var examB = Guid.NewGuid();
        var otherUser = Guid.NewGuid();

        fixture.Db.Attempts.AddRange(
            new Attempt { Id = Guid.NewGuid(), UserId = otherUser, ExamId = examA, Status = AttemptStatus.Graded, SubmittedAt = DateTime.UtcNow },
            new Attempt { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), ExamId = examA, Status = AttemptStatus.Started },
            new Attempt { Id = Guid.NewGuid(), UserId = otherUser, ExamId = examB, Status = AttemptStatus.Submitted, SubmittedAt = DateTime.UtcNow });
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Service.GetPublicExamStats(default);
        Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);

        var payloadJson = JsonSerializer.Serialize(Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        Assert.DoesNotContain(otherUser.ToString(), payloadJson);
        Assert.DoesNotContain("UserId", payloadJson, StringComparison.OrdinalIgnoreCase);

        using var doc = JsonDocument.Parse(payloadJson);
        var stats = doc.RootElement.GetProperty("data").EnumerateArray().ToList();
        var statA = stats.Single(s => s.GetProperty("ExamId").GetGuid() == examA);
        Assert.Equal(2, statA.GetProperty("AttemptCount").GetInt32());
        Assert.Equal(1, statA.GetProperty("CompletedCount").GetInt32());

        var statB = stats.Single(s => s.GetProperty("ExamId").GetGuid() == examB);
        Assert.Equal(1, statB.GetProperty("AttemptCount").GetInt32());
        Assert.Equal(1, statB.GetProperty("CompletedCount").GetInt32());
    }

    private static Exam BuildExam(
        string slug,
        string title,
        string description,
        string level,
        int durationMin,
        string? imageUrl,
        int sectionCount,
        int questionsPerSection,
        string skill,
        int difficulty,
        string[] types,
        string? audioUrl = null)
    {
        var exam = new Exam
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Title = title,
            DescriptionMd = description,
            Category = ExamCategory.IELTS,
            Level = level,
            Status = ExamStatus.Published,
            DurationMin = durationMin,
            ImageUrl = imageUrl,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        var qIdx = 1;
        for (var s = 1; s <= sectionCount; s++)
        {
            var section = new ExamSection
            {
                Id = Guid.NewGuid(),
                ExamId = exam.Id,
                Exam = exam,
                Idx = s,
                Title = $"{skill} Section {s}",
                AudioUrl = audioUrl,
            };
            for (var q = 0; q < questionsPerSection; q++)
            {
                var question = new ExamQuestion
                {
                    Id = Guid.NewGuid(),
                    SectionId = section.Id,
                    Section = section,
                    Idx = qIdx++,
                    Type = types[q % types.Length],
                    Skill = skill,
                    Difficulty = difficulty,
                    PromptMd = $"Question {q + 1}",
                    ExplanationMd = "private-explanation",
                };
                section.Questions.Add(question);
            }
            exam.Sections.Add(section);
        }

        return exam;
    }
}

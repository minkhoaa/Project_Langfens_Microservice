using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;

namespace exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;

internal static class ExamRevision
{
    public static bool IsImported(Exam exam) => exam.SourceRunId != null || exam.ArtifactSha256 != null;

    public static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static async Task<string?> ComputeExamRevisionHashAsync(ExamDbContext db, Guid examId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().AsSingleQuery()
            .Include(e => e.Sections).ThenInclude(s => s.QuestionGroups)
            .Include(e => e.Sections).ThenInclude(s => s.Questions).ThenInclude(q => q.Options)
            .SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam == null) return null;

        // Status and audit fields can change during approval/publication without changing the content.
        var revision = new
        {
            exam.Slug, exam.Title, exam.DescriptionMd, exam.Category, exam.Level, exam.DurationMin, exam.ImageUrl,
            Sections = exam.Sections.OrderBy(s => s.Idx).ThenBy(s => s.Id).Select(s => new
            {
                s.Idx, s.Title, s.InstructionsMd, s.PassageMd, s.AudioUrl, s.TranscriptMd,
                Groups = s.QuestionGroups.OrderBy(g => g.Idx).ThenBy(g => g.Id).Select(g => new
                {
                    g.Id, g.Idx, g.StartIdx, g.EndIdx, g.InstructionMd
                }),
                Questions = s.Questions.OrderBy(q => q.Idx).ThenBy(q => q.Id).Select(q => new
                {
                    q.Id, q.GroupId, q.Idx, q.Type, q.Skill, q.Difficulty, q.PromptMd, q.ExplanationMd, q.ImageUrl,
                    BlankAcceptTexts = Ordered(q.BlankAcceptTexts), BlankAcceptRegex = Ordered(q.BlankAcceptRegex),
                    MatchPairs = Ordered(q.MatchPairs), q.OrderCorrects, q.ShortAnswerAcceptTexts, q.ShortAnswerAcceptRegex,
                    q.ModelAnswers, q.WordList, q.KcTag, q.EvidenceJson,
                    Options = q.Options.OrderBy(o => o.Idx).ThenBy(o => o.Id).Select(o => new
                    {
                        o.Id, o.Idx, o.ContentMd, o.IsCorrect, o.ImageUrl, o.AltText
                    })
                })
            })
        };
        return Digest(JsonSerializer.SerializeToUtf8Bytes(revision));
    }

    private static object? Ordered(Dictionary<string, string[]?>? values) =>
        values?.OrderBy(pair => pair.Key, StringComparer.Ordinal);

    public static async Task InvalidateAsync(ExamDbContext db, CancellationToken ct, params Guid[] examIds)
    {
        var exams = await db.Exams.Where(e => examIds.Contains(e.Id)).ToListAsync(ct);
        foreach (var exam in exams)
        {
            if (IsImported(exam) && exam.Status == ExamStatus.Published) exam.Status = ExamStatus.Draft;
            if (IsImported(exam) || exam.ApprovedRevisionSha256 != null) exam.UpdatedAt = DateTime.UtcNow;
            exam.ApprovedRevisionSha256 = null;
        }
    }

    // Approval, publication and edits read and write the same exam revision in one transaction.
    public static async Task<IResult> WriteAsync(ExamDbContext db, Func<Task<IResult>> action, CancellationToken ct)
    {
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = db.Database.IsRelational()
                    ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                    : null;
                try
                {
                    var result = await action();
                    if (transaction != null) await transaction.CommitAsync(ct);
                    return result;
                }
                catch
                {
                    db.ChangeTracker.Clear();
                    throw;
                }
            });
        }
        catch (Exception ex) when (ex.GetBaseException() is PostgresException
            { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
        {
            return Results.Conflict(new ApiResultDto(false, "The exam changed concurrently. Reload and retry.", null!));
        }
    }
}

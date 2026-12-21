using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Features.Analytics;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace attempt_service.Features.Bookmarks;

public class BookmarkService(AttemptDbContext db)
{
    public async Task<IResult> CreateOrUpdateBookmark(
        Guid userId,
        CreateBookmarkRequest req,
        CancellationToken ct)
    {
        var existing = await db.QuestionBookmarks
            .FirstOrDefaultAsync(b => b.UserId == userId && b.QuestionId == req.QuestionId, ct);

        if (existing != null)
        {
            existing.Note = req.Note;
            existing.AttemptId = req.AttemptId ?? existing.AttemptId;
            existing.QuestionContent = req.QuestionContent ?? existing.QuestionContent;
            existing.Skill = req.Skill ?? existing.Skill;
            existing.QuestionType = req.QuestionType ?? existing.QuestionType;
            existing.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            var bookmark = new QuestionBookmark
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                QuestionId = req.QuestionId,
                AttemptId = req.AttemptId,
                QuestionContent = req.QuestionContent,
                Skill = req.Skill,
                QuestionType = req.QuestionType,
                Note = req.Note,
                CreatedAt = DateTime.UtcNow
            };
            db.QuestionBookmarks.Add(bookmark);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new ApiResultDto(true, "Bookmark saved", null!));
    }

    public async Task<IResult> GetBookmarks(
        Guid userId,
        string? skill = null,
        string? questionType = null,
        bool? hasNote = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.QuestionBookmarks
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(skill))
        {
            var normalizedSkill = skill.Trim().ToUpperInvariant();
            query = query.Where(b => b.Skill != null && b.Skill.ToUpper() == normalizedSkill);
        }

        if (!string.IsNullOrWhiteSpace(questionType))
        {
            var normalizedType = questionType.Trim().ToUpperInvariant();
            query = query.Where(b => b.QuestionType != null && b.QuestionType.ToUpper() == normalizedType);
        }

        if (hasNote == true)
        {
            query = query.Where(b => b.Note != null && b.Note != "");
        }
        else if (hasNote == false)
        {
            query = query.Where(b => b.Note == null || b.Note == "");
        }

        var total = await query.CountAsync(ct);

        var rawBookmarks = await query
            .AsNoTracking()
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var attemptIds = rawBookmarks
            .Where(b => b.AttemptId.HasValue)
            .Select(b => b.AttemptId!.Value)
            .Distinct()
            .ToList();

        var attemptMeta = new Dictionary<Guid, (string? Status, string? ExamTitle, string? Skill)>();
        if (attemptIds.Count > 0)
        {
            var attempts = await db.Attempts
                .AsNoTracking()
                .Where(a => a.UserId == userId && attemptIds.Contains(a.Id))
                .Select(a => new { a.Id, a.Status, a.PaperJson })
                .ToListAsync(ct);

            foreach (var a in attempts)
            {
                attemptMeta[a.Id] = (
                    string.IsNullOrWhiteSpace(a.Status) ? null : a.Status.Trim().ToUpperInvariant(),
                    ExtractExamTitle(a.PaperJson),
                    AnalyticsService.ExtractAttemptSkill(a.PaperJson)
                );
            }
        }

        var bookmarks = rawBookmarks.Select(b =>
        {
            (string? Status, string? ExamTitle, string? Skill) meta = default;
            if (b.AttemptId.HasValue)
                attemptMeta.TryGetValue(b.AttemptId.Value, out meta);

            return new BookmarkDto(
                b.Id,
                b.QuestionId,
                b.AttemptId,
                b.QuestionContent,
                b.QuestionType,
                meta.Skill ?? b.Skill,
                b.Note,
                b.CreatedAt,
                b.UpdatedAt,
                meta.Status,
                meta.ExamTitle
            );
        }).ToList();

        var result = new BookmarkListResponse(bookmarks, total, page, pageSize);
        return Results.Ok(new ApiResultDto(true, "Bookmarks fetched", result));
    }

    private static string? ExtractExamTitle(JsonDocument? paperJson)
    {
        if (paperJson == null) return null;
        try
        {
            var root = paperJson.RootElement;
            if ((root.TryGetProperty("title", out var titleEl) || root.TryGetProperty("Title", out titleEl))
                && titleEl.ValueKind == JsonValueKind.String)
            {
                var title = titleEl.GetString()?.Trim();
                return string.IsNullOrEmpty(title) ? null : title;
            }
        }
        catch { }
        return null;
    }

    public async Task<IResult> DeleteBookmark(
        Guid userId,
        Guid questionId,
        CancellationToken ct)
    {
        var bookmark = await db.QuestionBookmarks
            .FirstOrDefaultAsync(b => b.UserId == userId && b.QuestionId == questionId, ct);

        if (bookmark == null)
        {
            return Results.NotFound(new ApiResultDto(false, "Bookmark not found", null!));
        }

        db.QuestionBookmarks.Remove(bookmark);
        await db.SaveChangesAsync(ct);
        
        return Results.Ok(new ApiResultDto(true, "Bookmark deleted", null!));
    }

    public async Task<bool> IsBookmarked(
        Guid userId,
        Guid questionId,
        CancellationToken ct)
    {
        return await db.QuestionBookmarks
            .AnyAsync(b => b.UserId == userId && b.QuestionId == questionId, ct);
    }
}

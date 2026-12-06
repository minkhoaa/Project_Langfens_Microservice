using System.Text.Json;
using attempt_service.Domain.Entities;
using attempt_service.Features.Analytics;
using attempt_service.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;

namespace attempt_service.Features.Notes;

public class NoteService(AttemptDbContext db)
{
    public async Task<IResult> CreateNote(
        Guid userId,
        CreateNoteRequest req,
        CancellationToken ct)
    {
        var note = new Note
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            AttemptId = req.AttemptId,
            SectionId = req.SectionId,
            SelectedText = req.SelectedText,
            Content = req.Content,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        
        db.Notes.Add(note);
        await db.SaveChangesAsync(ct);

        var enriched = (await EnrichNotesAsync(userId, [note], ct))[0];
        return Results.Ok(new ApiResultDto(true, "Note created", enriched));
    }

    public async Task<IResult> GetNotes(
        Guid userId,
        Guid? attemptId = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Notes
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .AsQueryable();

        if (attemptId.HasValue)
        {
            query = query.Where(n => n.AttemptId == attemptId.Value);
        }

        var total = await query.CountAsync(ct);

        var rawNotes = await query
            .AsNoTracking()
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var notes = await EnrichNotesAsync(userId, rawNotes, ct);

        var result = new NoteListResponse(notes, total, page, pageSize);
        return Results.Ok(new ApiResultDto(true, "Notes fetched", result));
    }

    public async Task<IResult> GetNoteById(
        Guid userId,
        Guid noteId,
        CancellationToken ct)
    {
        var note = await db.Notes
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);

        if (note == null)
        {
            return Results.NotFound(new ApiResultDto(false, "Note not found", null!));
        }

        var enriched = (await EnrichNotesAsync(userId, [note], ct))[0];
        return Results.Ok(new ApiResultDto(true, "Note fetched", enriched));
    }

    public async Task<IResult> UpdateNote(
        Guid userId,
        Guid noteId,
        UpdateNoteRequest req,
        CancellationToken ct)
    {
        var note = await db.Notes
            .FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);

        if (note == null)
        {
            return Results.NotFound(new ApiResultDto(false, "Note not found", null!));
        }

        note.Content = req.Content;
        note.UpdatedAt = DateTime.UtcNow;
        
        await db.SaveChangesAsync(ct);

        var enriched = (await EnrichNotesAsync(userId, [note], ct))[0];
        return Results.Ok(new ApiResultDto(true, "Note updated", enriched));
    }

    public async Task<IResult> DeleteNote(
        Guid userId,
        Guid noteId,
        CancellationToken ct)
    {
        var note = await db.Notes
            .FirstOrDefaultAsync(n => n.UserId == userId && n.Id == noteId, ct);

        if (note == null)
        {
            return Results.NotFound(new ApiResultDto(false, "Note not found", null!));
        }

        db.Notes.Remove(note);
        await db.SaveChangesAsync(ct);
        
        return Results.Ok(new ApiResultDto(true, "Note deleted", null!));
    }

    private async Task<List<NoteDto>> EnrichNotesAsync(
        Guid userId,
        IReadOnlyList<Note> notes,
        CancellationToken ct)
    {
        var attemptIds = notes
            .Where(n => n.AttemptId.HasValue)
            .Select(n => n.AttemptId!.Value)
            .Distinct()
            .ToList();

        var attemptMeta = new Dictionary<Guid, AttemptNoteMeta>();
        if (attemptIds.Count > 0)
        {
            var attempts = await db.Attempts
                .AsNoTracking()
                .Where(a => a.UserId == userId && attemptIds.Contains(a.Id))
                .Select(a => new { a.Id, a.Status, a.PaperJson })
                .ToListAsync(ct);

            foreach (var a in attempts)
            {
                attemptMeta[a.Id] = new AttemptNoteMeta(
                    ExtractExamTitle(a.PaperJson),
                    ExtractSectionTitles(a.PaperJson),
                    AnalyticsService.ExtractAttemptSkill(a.PaperJson),
                    string.IsNullOrWhiteSpace(a.Status) ? null : a.Status.Trim().ToUpperInvariant()
                );
            }
        }

        return notes.Select(n =>
        {
            AttemptNoteMeta? meta = null;
            if (n.AttemptId.HasValue)
                attemptMeta.TryGetValue(n.AttemptId.Value, out meta);

            string? sectionTitle = null;
            if (meta != null && n.SectionId.HasValue)
                meta.SectionTitles.TryGetValue(n.SectionId.Value, out sectionTitle);

            return new NoteDto(
                n.Id,
                n.AttemptId,
                n.SectionId,
                n.SelectedText,
                n.Content,
                n.CreatedAt,
                n.UpdatedAt,
                meta?.ExamTitle,
                sectionTitle,
                meta?.Skill,
                meta?.AttemptStatus
            );
        }).ToList();
    }

    private sealed record AttemptNoteMeta(
        string? ExamTitle,
        Dictionary<Guid, string> SectionTitles,
        string? Skill,
        string? AttemptStatus
    );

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

    private static Dictionary<Guid, string> ExtractSectionTitles(JsonDocument? paperJson)
    {
        var titles = new Dictionary<Guid, string>();
        if (paperJson == null) return titles;
        try
        {
            var root = paperJson.RootElement;
            if ((root.TryGetProperty("sections", out var sectionsEl) || root.TryGetProperty("Sections", out sectionsEl))
                && sectionsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var section in sectionsEl.EnumerateArray())
                {
                    if ((section.TryGetProperty("id", out var idEl) || section.TryGetProperty("Id", out idEl))
                        && idEl.ValueKind == JsonValueKind.String
                        && Guid.TryParse(idEl.GetString(), out var sectionId)
                        && (section.TryGetProperty("title", out var titleEl) || section.TryGetProperty("Title", out titleEl))
                        && titleEl.ValueKind == JsonValueKind.String)
                    {
                        var title = titleEl.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(title))
                            titles[sectionId] = title;
                    }
                }
            }
        }
        catch { }
        return titles;
    }
}

// DTOs
public record CreateNoteRequest(
    Guid? AttemptId,
    Guid? SectionId,
    string? SelectedText,
    string Content
);

public record UpdateNoteRequest(string Content);

public record NoteDto(
    Guid Id,
    Guid? AttemptId,
    Guid? SectionId,
    string? SelectedText,
    string Content,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? ExamTitle = null,
    string? SectionTitle = null,
    string? Skill = null,
    string? AttemptStatus = null
);

public record NoteListResponse(
    List<NoteDto> Items,
    int Total,
    int Page,
    int PageSize
);

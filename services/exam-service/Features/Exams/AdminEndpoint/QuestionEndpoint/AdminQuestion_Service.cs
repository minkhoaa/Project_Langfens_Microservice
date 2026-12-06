using exam_service.Features.Exams.AdminEndpoint.ExamEndpoint;
using System;
using exam_service.Contracts.Exams;
using exam_service.Domains.Entities;
using exam_service.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.ExamDto.Contracts;
using Shared.ExamDto.Contracts.Exam.Enums;
using System.Collections.Generic;

namespace exam_service.Features.Exams.AdminEndpoint.QuestionEndpoint;

public interface IAdminQuestionService
{
    public Task<IResult> AddAsync(
        CancellationToken token,
        [FromBody] DtoAdmin.AdminQuestionUpsert dto
    );

    public Task<IResult> UpdateAsync(
        CancellationToken token,
        [FromBody] DtoAdmin.AdminQuestionUpdate dto,
        [FromRoute] Guid id
    );

    public Task<IResult> DeleteAsync(
        CancellationToken token,
        [FromRoute] Guid id);

    Task<IResult> GetBySectionIdAsync(Guid sectionId, CancellationToken token);
}

public class AdminQuestionService : IAdminQuestionService
{
    private readonly ExamDbContext _context;
    private readonly IConfiguration _config;
    public AdminQuestionService(ExamDbContext context, IConfiguration config)
    {
        _context = context;
        _config = config;
    }
    /// <summary>
    /// Sprint 7 Phase 10: prompt-format contract enforcement.
    /// Returns null if all BlankAcceptTexts keys are present as [N] markers
    /// in PromptMd. Returns a 400 IResult otherwise.
    /// Public for unit testing (InternalsVisibleTo("exam-service.Tests")).
    /// </summary>
    public static IResult? ValidatePayload(
        string type,
        string? promptMd,
        Dictionary<string, string[]?>? blankAcceptTexts,
        Dictionary<string, string[]?>? matchPairs,
        IEnumerable<string>? orderCorrects,
        IEnumerable<string>? shortAnswerAcceptTexts,
        IConfiguration? config = null,
        Dictionary<string, string[]?>? blankAcceptRegex = null,
        IEnumerable<string>? shortAnswerAcceptRegex = null)
    {
        bool HasText(IEnumerable<string?>? seq) => seq?.Any(x => !string.IsNullOrWhiteSpace(x)) ?? false;
        bool DictNonEmpty(Dictionary<string, string[]?>? d) =>
            d != null && d.Count > 0 && d.Values.Any(v => v != null && v.Length > 0 && v.Any(s => !string.IsNullOrWhiteSpace(s)));

        IResult? Reject(string msg) => Results.BadRequest(new ApiResultDto(false, msg, null!));

        switch (type)
        {
            case QuestionType.MultipleChoiceSingle:
            case QuestionType.MultipleChoiceSingleImage:
            case QuestionType.MultipleChoiceMultiple:
            case QuestionType.TrueFalseNotGiven:
            case QuestionType.YesNoNotGiven:
                if (DictNonEmpty(blankAcceptTexts) || DictNonEmpty(blankAcceptRegex)) return Reject($"{type}: BlankAcceptTexts/Regex must be empty.");
                if (DictNonEmpty(matchPairs))       return Reject($"{type}: MatchPairs must be empty.");
                if (HasText(orderCorrects))         return Reject($"{type}: OrderCorrects must be empty.");
                if (HasText(shortAnswerAcceptTexts) || HasText(shortAnswerAcceptRegex)) return Reject($"{type}: ShortAnswerAcceptTexts/Regex must be empty.");
                break;

            case QuestionType.SummaryCompletion:
            case QuestionType.TableCompletion:
            case QuestionType.NoteCompletion:
            case QuestionType.FormCompletion:
            case QuestionType.SentenceCompletion:
            case QuestionType.DiagramLabel:
            case QuestionType.MapLabel:
                if (!DictNonEmpty(blankAcceptTexts) && !DictNonEmpty(blankAcceptRegex))
                    return Reject($"{type}: BlankAcceptTexts or BlankAcceptRegex is required (non-empty dict).");
                if (DictNonEmpty(matchPairs))        return Reject($"{type}: MatchPairs must be empty.");
                if (HasText(orderCorrects))          return Reject($"{type}: OrderCorrects must be empty.");
                if (HasText(shortAnswerAcceptTexts) || HasText(shortAnswerAcceptRegex)) return Reject($"{type}: ShortAnswerAcceptTexts/Regex must be empty.");
                // Sprint 7 Phase 10: enforce [N] ↔ BlankAcceptTexts/Regex parity.
                // Skip DIAGRAM/MAP word-bank markers (handled separately).
                var allBlankKeys = (blankAcceptTexts?.Keys ?? Enumerable.Empty<string>())
                    .Union(blankAcceptRegex?.Keys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (allBlankKeys.Count > 0 && !string.IsNullOrEmpty(promptMd) &&
                    !((type == QuestionType.DiagramLabel || type == QuestionType.MapLabel) &&
                      System.Text.RegularExpressions.Regex.IsMatch(promptMd, @"\[(Diagram|Map):\s*[^\]]+\]")))
                {
                    var inPrompt = new HashSet<string>();
                    foreach (System.Text.RegularExpressions.Match m in
                             System.Text.RegularExpressions.Regex.Matches(promptMd, @"\[(\d+)\]"))
                    {
                        inPrompt.Add(m.Groups[1].Value);
                    }
                    var missing = allBlankKeys.Where(k => !inPrompt.Contains(k)).ToList();
                    if (missing.Count > 0)
                    {
                        var enforce = config?.GetValue<bool>("Langfens:PromptFormatEnforce") ?? true;
                        var msg = $"{type}: PromptMd is missing [N] markers for BlankAcceptTexts keys [{string.Join(",", missing)}]. Use [1], [2], … format.";
                        if (enforce) return Reject(msg);
                        Console.WriteLine($"[PROMPT-FORMAT-VIOLATION] {msg}");
                    }
                }
                break;

            case QuestionType.ShortAnswer:
                if (!HasText(shortAnswerAcceptTexts) && !HasText(shortAnswerAcceptRegex))
                    return Reject($"{type}: ShortAnswerAcceptTexts or ShortAnswerAcceptRegex is required (non-empty list).");
                if (DictNonEmpty(blankAcceptTexts) || DictNonEmpty(blankAcceptRegex)) return Reject($"{type}: BlankAcceptTexts/Regex must be empty.");
                if (DictNonEmpty(matchPairs))         return Reject($"{type}: MatchPairs must be empty.");
                if (HasText(orderCorrects))           return Reject($"{type}: OrderCorrects must be empty.");
                break;

            case QuestionType.MatchingHeading:
            case QuestionType.MatchingInformation:
            case QuestionType.MatchingFeatures:
            case QuestionType.MatchingEndings:
            case QuestionType.Classification:
                if (!DictNonEmpty(matchPairs))        return Reject($"{type}: MatchPairs is required (non-empty dict).");
                if (matchPairs != null)
                    foreach (var kv in matchPairs)
                        if (kv.Value == null || kv.Value.Length < 1 || string.IsNullOrWhiteSpace(kv.Value[0]))
                            return Reject($"{type}: MatchPairs[{kv.Key}] must have a non-empty accepted key.");
                if (DictNonEmpty(blankAcceptTexts) || DictNonEmpty(blankAcceptRegex)) return Reject($"{type}: BlankAcceptTexts/Regex must be empty.");
                if (HasText(orderCorrects))           return Reject($"{type}: OrderCorrects must be empty.");
                if (HasText(shortAnswerAcceptTexts) || HasText(shortAnswerAcceptRegex)) return Reject($"{type}: ShortAnswerAcceptTexts/Regex must be empty.");
                break;

            case QuestionType.FlowChart:
                var validOrderKeys = (orderCorrects ?? Enumerable.Empty<string>())
                    .Where(k => !string.IsNullOrWhiteSpace(k))
                    .ToList();
                if (validOrderKeys.Count < 2)
                    return Reject($"{type}: OrderCorrects requires at least 2 distinct step keys.");
                if (validOrderKeys.Distinct(StringComparer.Ordinal).Count() != validOrderKeys.Count)
                    return Reject($"{type}: OrderCorrects must not contain duplicate step keys.");
                foreach (var k in validOrderKeys)
                    if (!System.Text.RegularExpressions.Regex.IsMatch(k, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
                        return Reject($"{type}: OrderCorrects key '{k}' must match ^[a-z0-9]+(?:-[a-z0-9]+)*$.");
                if (DictNonEmpty(blankAcceptTexts) || DictNonEmpty(blankAcceptRegex)) return Reject($"{type}: BlankAcceptTexts/Regex must be empty.");
                if (DictNonEmpty(matchPairs))         return Reject($"{type}: MatchPairs must be empty.");
                if (HasText(shortAnswerAcceptTexts) || HasText(shortAnswerAcceptRegex)) return Reject($"{type}: ShortAnswerAcceptTexts/Regex must be empty.");
                break;

            default:
                return Reject($"Unsupported question type: '{type}'.");
        }
        return null; // OK
    }
    public Task<IResult> AddAsync(
        CancellationToken token,
        [FromBody] DtoAdmin.AdminQuestionUpsert dto
    )
        => ExamRevision.WriteAsync(_context, async () =>
        {
            var existedSection = await _context.ExamSections.AsNoTracking()
                .FirstOrDefaultAsync(section => section.Id == dto.SectionId, token);
            if (existedSection == null) return Results.BadRequest(new ApiResultDto(false, "Not found section", null!));
            if (!await ValidGroup(dto.SectionId, dto.GroupId, token))
                return Results.BadRequest(new ApiResultDto(false, "Group must belong to the question section", null!));
            var requiresAudio = string.Equals(dto.Skill, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase);
            if (requiresAudio && string.IsNullOrWhiteSpace(existedSection.AudioUrl))
                return Results.BadRequest(new ApiResultDto(false, "Listening section is missing audioUrl", null!));

            var validationError = ValidatePayload(
                dto.Type, dto.PromptMd, dto.BlankAcceptTexts, dto.MatchPairs,
                dto.OrderCorrects, dto.ShortAnswerAcceptTexts, _config,
                dto.BlankAcceptRegex, dto.ShortAnswerAcceptRegex);
            if (validationError != null) return validationError;

            var orderCorrects = dto.OrderCorrects?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var shortTexts = dto.ShortAnswerAcceptTexts?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var shortRegex = dto.ShortAnswerAcceptRegex?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var maxIdx = await _context.ExamQuestions.AsNoTracking()
                .Where(question => question.SectionId == dto.SectionId)
                .Select(a => (int?)a.Idx).MaxAsync(token) ?? 0;
            var desired = dto.Idx ?? maxIdx + 1;
            if (desired < 1) desired = 1;
            if (desired > maxIdx + 1) desired = maxIdx + 1;
            if (desired <= maxIdx)
            {
                var shifted = await _context.ExamQuestions
                    .Where(x => x.SectionId == dto.SectionId && x.Idx >= desired).ToListAsync(token);
                foreach (var question in shifted) question.Idx++;
            }
            var ques = new ExamQuestion
            {
                Difficulty = dto.Difficulty,
                ExplanationMd = dto.ExplanationMd,
                Idx = desired,
                SectionId = dto.SectionId,
                GroupId = dto.GroupId,
                WordList = dto.WordList,
                Type = dto.Type,
                Skill = dto.Skill,
                PromptMd = dto.PromptMd,
                ImageUrl = dto.ImageUrl,
                BlankAcceptTexts = dto.BlankAcceptTexts,
                BlankAcceptRegex = dto.BlankAcceptRegex,
                MatchPairs = dto.MatchPairs,
                OrderCorrects = orderCorrects,
                ShortAnswerAcceptTexts = shortTexts,
                ShortAnswerAcceptRegex = shortRegex,
                ModelAnswers = dto.ModelAnswers,
                KcTag = dto.KcTag,
                EvidenceJson = dto.EvidenceJson
            };
            _context.ExamQuestions.Add(ques);

            await ExamRevision.InvalidateAsync(_context, token, existedSection.ExamId);
            await _context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Created question successfully", ques));
        }, token);

    public Task<IResult> UpdateAsync(
        CancellationToken token,
        [FromBody] DtoAdmin.AdminQuestionUpdate dto,
        [FromRoute] Guid id
    )
        => ExamRevision.WriteAsync(_context, async () =>
        {
            var section = await _context.ExamSections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.SectionId, token);
            if (section == null) return Results.BadRequest(new ApiResultDto(false, "Not found section", null!));
            if (!await ValidGroup(dto.SectionId, dto.GroupId, token))
                return Results.BadRequest(new ApiResultDto(false, "Group must belong to the question section", null!));
            var requiresAudio = string.Equals(dto.Skill, QuestionSkill.Listening, StringComparison.OrdinalIgnoreCase);
            if (requiresAudio && string.IsNullOrWhiteSpace(section.AudioUrl))
                return Results.BadRequest(new ApiResultDto(false, "Listening section is missing audioUrl", null!));

            var validationError = ValidatePayload(
                dto.Type, dto.PromptMd, dto.BlankAcceptTexts, dto.MatchPairs,
                dto.OrderCorrects, dto.ShortAnswerAcceptTexts, _config,
                dto.BlankAcceptRegex, dto.ShortAnswerAcceptRegex);
            if (validationError != null) return validationError;

            var orderCorrects = dto.OrderCorrects?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var shortTexts = dto.ShortAnswerAcceptTexts?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var shortRegex = dto.ShortAnswerAcceptRegex?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var question = await _context.ExamQuestions.FirstOrDefaultAsync(x => x.Id == id, token);
            var affectedRow = 0;
            if (question != null)
            {
                var previousExam = await _context.ExamSections.Where(s => s.Id == question.SectionId)
                    .Select(s => s.ExamId).SingleAsync(token);
                question.SectionId = dto.SectionId;
                question.GroupId = dto.GroupId;
                question.WordList = dto.WordList;
                question.ModelAnswers = dto.ModelAnswers ?? question.ModelAnswers;
                question.KcTag = dto.KcTag ?? question.KcTag;
                question.EvidenceJson = dto.EvidenceJson ?? question.EvidenceJson;
                question.Idx = dto.Idx ?? question.Idx;
                question.Type = dto.Type;
                question.Skill = dto.Skill;
                question.Difficulty = dto.Difficulty;
                question.PromptMd = dto.PromptMd;
                question.ExplanationMd = dto.ExplanationMd;
                question.ImageUrl = dto.ImageUrl;
                question.BlankAcceptTexts = dto.BlankAcceptTexts;
                question.BlankAcceptRegex = dto.BlankAcceptRegex;
                question.MatchPairs = dto.MatchPairs;
                question.OrderCorrects = orderCorrects;
                question.ShortAnswerAcceptTexts = shortTexts;
                question.ShortAnswerAcceptRegex = shortRegex;
                await ExamRevision.InvalidateAsync(_context, token, previousExam, section.ExamId);
                await _context.SaveChangesAsync(token);
                affectedRow = 1;
            }
            return Results.Ok(new ApiResultDto(true, $"Updated {affectedRow} row", null!));
        }, token);

    private Task<bool> ValidGroup(Guid sectionId, Guid? groupId, CancellationToken token) =>
        groupId == null ? Task.FromResult(true) : _context.ExamQuestionGroups.AsNoTracking()
            .AnyAsync(g => g.Id == groupId && g.SectionId == sectionId, token);

    public Task<IResult> DeleteAsync(CancellationToken token, Guid id) =>
        ExamRevision.WriteAsync(_context, async () =>
        {
            var question = await _context.ExamQuestions.SingleOrDefaultAsync(x => x.Id == id, token);
            if (question == null) return Results.Ok(new ApiResultDto(true, "Deleted 0", null!));
            var examId = await _context.ExamSections.Where(s => s.Id == question.SectionId)
                .Select(s => s.ExamId).SingleAsync(token);
            _context.ExamQuestions.Remove(question);
            await ExamRevision.InvalidateAsync(_context, token, examId);
            await _context.SaveChangesAsync(token);
            return Results.Ok(new ApiResultDto(true, "Deleted 1", null!));
        }, token);

    public async Task<IResult> GetBySectionIdAsync(Guid sectionId, CancellationToken token)
    {
        var questions = await _context.ExamQuestions.AsNoTracking()
            .Where(q => q.SectionId == sectionId)
            .OrderBy(q => q.Idx)
            .Select(q => new
            {
                q.Id,
                q.SectionId,
                q.Idx,
                q.Type,
                q.Skill,
                q.Difficulty,
                q.PromptMd,
                q.ExplanationMd,
                q.ImageUrl,
                q.GroupId,
                q.ModelAnswers,
                q.WordList,
                q.KcTag,
                q.EvidenceJson,
                q.OrderCorrects,
                q.ShortAnswerAcceptTexts,
                q.ShortAnswerAcceptRegex,
                q.BlankAcceptTexts,
                q.BlankAcceptRegex,
                q.MatchPairs,
                Options = q.Options
                    .OrderBy(o => o.Idx)
                    .Select(o => new
                    {
                        o.Id,
                        o.QuestionId,
                        o.Idx,
                        o.ContentMd,
                        o.IsCorrect,
                        o.ImageUrl,
                        o.AltText
                    })
                    .ToList()
            })
            .ToListAsync(token);

        return Results.Ok(new ApiResultDto(true, "Success", questions));
    }
}

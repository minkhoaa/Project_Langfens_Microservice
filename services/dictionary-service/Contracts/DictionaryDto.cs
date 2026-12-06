using System;
using System.Collections.Generic;
using System.Text.Json;

namespace dictionary_service.Contracts
{
    public sealed record DictionaryDetailsDto(
        long Id,
        string Word,
        string Pos,
        string WordNorm,
        DateTimeOffset ImportedAt,
        IReadOnlyList<PronunciationDto> Pronunciations,
        IReadOnlyList<FormDto> Forms,
        IReadOnlyList<SenseDto> Senses,
        IReadOnlyList<string> VietnameseTerms // Fallback entry-level Vietnamese terms
    );

    public sealed record PronunciationDto(string? Region, string? Ipa, string? Mp3Url);
    public sealed record FormDto(string Form, IReadOnlyList<string> Tags);

    public sealed record SenseDto(
        string Id,
        string DefinitionEn,
        string? DefinitionVi,                  // Vietnamese translation of DefinitionEn
        IReadOnlyList<string> Labels,          // Tags and qualifiers
        IReadOnlyList<string> VietnameseTerms, // Short Vietnamese equivalent terms/phrases
        IReadOnlyList<string> Examples
    );

    public sealed record AdminWordUpsertRequest(
        string Word,
        string Pos,
        string? Ipa = null,
        string? Mp3Url = null,
        string? DefinitionEn = null,
        List<string>? VietnameseTerms = null,
        List<string>? Examples = null,
        JsonElement? RawData = null
    );

    public sealed record AdminWordSummaryDto(
        long Id,
        string Word,
        string WordNorm,
        string Pos,
        DateTimeOffset ImportedAt
    );

    public sealed record AdminWordsPageDto(
        IReadOnlyList<AdminWordSummaryDto> Items,
        int Total,
        int Page,
        int PageSize
    );

    public sealed record DictionaryImportJobDto(
        Guid Id,
        string FileName,
        string Status,
        long TotalRead,
        long ImportedCount,
        long SkippedCount,
        string? ErrorMessage,
        string? CreatedByUserId,
        DateTimeOffset StartedAt,
        DateTimeOffset? CompletedAt
    );

    public sealed record AdminImportJobsPageDto(
        IReadOnlyList<DictionaryImportJobDto> Items,
        int Total,
        int Page,
        int PageSize
    );
}

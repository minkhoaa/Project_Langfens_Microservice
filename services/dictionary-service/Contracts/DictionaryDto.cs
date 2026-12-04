using System;
using System.Collections.Generic;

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
}

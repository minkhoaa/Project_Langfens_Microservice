namespace exam_service.Contracts.Exams;

public class Dto_Public
{
    public record PublicExamRecord(
        Guid Id,
        string Slug,
        string Title,
        string Category,
        string Level,
        int DurationMin,
        DateTime? updateAt,
        string ImageUrl,
        List<string>? QuestionTypes,
        string? DescriptionMd = null,
        string Skill = "READING",
        string ExamMode = "SINGLE",
        int? PartNumber = null,
        string UnitLabel = "Reading Practice",
        string Track = "ACADEMIC",
        string SourceName = "Langfens Original",
        int SectionCount = 0,
        int QuestionCount = 0,
        List<string>? QuestionTypeLabels = null,
        List<string>? Tags = null
        );

    public record PubLicExamDetailRecord(
        Guid Id,
        string Slug,
        string Title,
        string? DescriptionMd,
        string Category,
        string Level,
        int DurationMin,
        string ImageUrl,
        IReadOnlyList<PublicSectionRecord> sections);

    public record PublicSectionRecord(
        int idx,
        string Title,
        string? InstructionMd,
        string? PassageMd,
        string? AudioUrl,
        string? TranscriptMd,
        List<PublicQuestionRecord> Questions,
        List<PublicQuestionGroupRecord>? QuestionGroups);

    public record PublicQuestionGroupRecord(
        Guid Id,
        int Idx,
        int StartIdx,
        int EndIdx,
        string InstructionMd,
        List<PublicQuestionRecord> Questions);

    public record PublicQuestionRecord(
        Guid Id,
        int Idx,
        string Type,
        string Skill,
        int Difficulty,
        string? PromptMd,
        string? ImageUrl = null,
        IReadOnlyList<PublicOptionRecord>? Options = null,
        List<string>? WordList = null,
        IReadOnlyList<PublicFlowChartNode>? FlowChartNodes = null);

    public record PublicFlowChartNode(string Key, string Label);

    public record PublicOptionRecord(int idx, string ContentMd, string? ImageUrl = null, string? AltText = null);
}


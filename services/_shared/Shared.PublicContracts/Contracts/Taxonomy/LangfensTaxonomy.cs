namespace Shared.PublicContracts.Contracts.Taxonomy;

public static class LangfensTaxonomy
{
    public const string GrammarPrefix = "gram.";
    public const string PhonologyPrefix = "phon.";
    public const string QuestionTypePrefix = "qtype.";
    public const string LexicalPrefix = "lex.";
    public const string RubricPrefix = "rubric.";
    public const string CoachingRoleplayPrefix = "coaching.roleplay.";

    public static bool IsCanonicalKnowledgeComponent(string? kcTag) =>
        !string.IsNullOrWhiteSpace(kcTag) && (
            kcTag.StartsWith(GrammarPrefix, StringComparison.Ordinal) ||
            kcTag.StartsWith(PhonologyPrefix, StringComparison.Ordinal) ||
            kcTag.StartsWith(QuestionTypePrefix, StringComparison.Ordinal) ||
            kcTag.StartsWith(LexicalPrefix, StringComparison.Ordinal));

    public static bool IsRubric(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) &&
        tag.StartsWith(RubricPrefix, StringComparison.Ordinal);

    public static bool IsCoachingRoleplay(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) &&
        tag.StartsWith(CoachingRoleplayPrefix, StringComparison.Ordinal);

    public static string ClassifyTag(string? tag)
    {
        if (IsCanonicalKnowledgeComponent(tag)) return "kc";
        if (IsRubric(tag)) return "rubric";
        if (IsCoachingRoleplay(tag)) return "coaching.roleplay";
        return "unknown";
    }
}

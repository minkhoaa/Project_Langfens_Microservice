namespace Shared.PublicContracts.Contracts.Taxonomy;

public static class EvidenceSource
{
    public const string ObjectiveGrader = "objective_grader";
    public const string Ens3Acoustic = "ens3_acoustic";
    public const string LlmVerifiedSpan = "llm_verified_span";
    public const string LlmRubric = "llm_rubric";
    public const string Sm2Recall = "sm2_recall";
    public const string RoleplayHeuristic = "roleplay_heuristic";
    public const string AsrTextAlignment = "asr_text_alignment";

    public static double EvidenceWeight(string? source) => source switch
    {
        ObjectiveGrader => 1.0,
        Ens3Acoustic => 1.0,
        LlmVerifiedSpan => 0.85,
        LlmRubric => 0.85,
        Sm2Recall => 0.35,
        RoleplayHeuristic => 0.0,
        AsrTextAlignment => 0.0,
        _ => 0.0,
    };
}

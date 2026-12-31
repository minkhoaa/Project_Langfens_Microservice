from typing import TYPE_CHECKING, List, Literal, Optional

from pydantic import BaseModel, Field, StrictInt

from app.schemas.rag_feedback import Evidence

if TYPE_CHECKING:
    from app.schemas.rag_feedback import RagFeedbackEnvelope
else:
    # Resolve at runtime so Pydantic v2 can validate the forward ref used by
    # WritingGradeResponse.envelope. Without this, instantiating the response
    # raises `PydanticUserError: WritingGradeResponse is not fully defined`
    # and FastAPI aborts the response mid-stream (`ResponseEnded` on the
    # .NET HttpClient side).
    from app.schemas.rag_feedback import RagFeedbackEnvelope  # noqa: F401


class SearchRequest(BaseModel):
    query: str = Field(..., min_length=1, description="Text to search for similar documents")
    top_k: int = Field(default=5, ge=1, le=20, description="Number of results to return")
    filters: dict = Field(default_factory=dict, description="Metadata filters (e.g. {'task_type': 'TASK_2', 'band_overall': 8.0})")


class SearchResult(BaseModel):
    id: str
    text: str
    score: float
    metadata: dict


class ReassembledEssay(BaseModel):
    parent_id: str
    text: str
    score: float
    metadata: dict
    chunk_scores: dict[str, float] = {}


class SearchResponse(BaseModel):
    results: list[SearchResult]
    query: str
    collection: str


class RoleplayScenario(BaseModel):
    id: str
    slug: str
    title: str
    difficulty: Literal["BEGINNER", "INTERMEDIATE", "ADVANCED"]
    ielts_part: Literal["PART_1", "PART_2", "PART_3", "SITUATIONAL"]
    context: str
    user_role: str
    agent_role: str
    opening_prompt: str
    target_vocabulary: list[str]
    target_grammar: list[str] = []
    suggested_topics: list[str] = []
    duration_min: int
    turn_count_target: int = 8


class RoleplayScenariosResponse(BaseModel):
    scenarios: list[RoleplayScenario]
    total: int


class RoleplayTurnMessage(BaseModel):
    speaker: Literal["user", "agent"]
    text: str
    turn_index: int = Field(..., ge=1)
    timestamp: str


class RoleplayStartRequest(BaseModel):
    user_id: str = Field(..., min_length=1, max_length=128)
    scenario_slug: str = Field(..., min_length=1, max_length=120)


class RoleplayStartResponse(BaseModel):
    session_id: str
    user_id: str
    scenario: RoleplayScenario
    agent_message: RoleplayTurnMessage


class RoleplayTurnRequest(BaseModel):
    session_id: str = Field(..., min_length=1)
    user_id: str = Field(..., min_length=1, max_length=128)
    utterance: str = Field(..., min_length=1, max_length=1000)


class RoleplayTurnResponse(BaseModel):
    session_id: str
    scenario_slug: str
    user_message: RoleplayTurnMessage
    agent_message: RoleplayTurnMessage
    turn_count: int = Field(..., ge=1)


# ---------------------------------------------------------------------------
# Speech-aware turn schemas (for /turn-with-speech)
# ---------------------------------------------------------------------------

class WordErrorItem(BaseModel):
    """Legacy ASR/reference difference, not a verified acoustic error."""
    word: str = Field(..., description="Word involved in an ASR/reference difference")
    type: Literal["missing", "incorrect"] = Field(
        ..., description="Legacy labels for text alignment; neither proves a pronunciation error"
    )
    source: Literal["asr_text_alignment"] = "asr_text_alignment"


class RoleplayTurnWithSpeechRequest(BaseModel):
    """Request body for POST /turn-with-speech."""
    session_id: str = Field(..., min_length=1)
    user_id: str = Field(..., min_length=1, max_length=128)
    # The spoken text (already transcribed by /api/v1/speech/evaluate)
    text: str = Field(..., min_length=1, max_length=1000, description="Transcribed user utterance")
    # Pronunciation metadata from the speech evaluator (both optional so
    # callers that skip /evaluate can still use this endpoint)
    errors: Optional[List[WordErrorItem]] = Field(
        default=None,
        description="Word-level pronunciation errors from the speech evaluator (only for target-based tasks)",
    )
    score: Optional[float] = Field(
        default=None,
        ge=0.0,
        le=1.0,
        description="Overall pronunciation score from the speech evaluator (only for target-based tasks)",
    )


class FeedbackDetails(BaseModel):
    content: str = Field(default="")
    grammar: str = Field(default="")
    lexical: str = Field(default="")
    fluency: str = Field(default="")
    pronunciation: str = Field(default="")


class RoleplayTurnWithSpeechResponse(BaseModel):
    """Response from POST /turn-with-speech."""
    session_id: str
    scenario_slug: str
    user_message: RoleplayTurnMessage
    agent_message: RoleplayTurnMessage
    turn_count: int = Field(..., ge=1)
    # Detailed feedback
    feedback: FeedbackDetails = Field(
        default_factory=FeedbackDetails,
        description="Field-specific feedback",
    )
    # --- Pronunciation scoring ---
    pronunciation_score: Optional[float] = Field(
        default=None, ge=0.0, le=1.0,
        description=(
            "Optional global acoustic estimate from server-side audio scoring, not a phoneme diagnosis. "
            "Null when no acoustic result is available; text quality is not substituted."
        )
    )
    pronunciation_mode: Optional[Literal["acoustic", "heuristic", "none"]] = Field(
        default=None,
        description=(
            "'acoustic' = global audio model estimate, not WER or an identified sound error. "
            "'heuristic' is a legacy wire value, no longer emitted for missing audio evidence. "
            "'none' = no pronunciation data available."
        ),
    )
    # --- IELTS evaluation signals (LLM-generated) ---
    content_score: Optional[float] = Field(default=None, ge=0.0, le=1.0, description="Content relevance and task completion [0.0–1.0]")
    grammar_score: Optional[float] = Field(default=None, ge=0.0, le=1.0, description="Grammatical range and accuracy [0.0–1.0]")
    fluency_score: Optional[float] = Field(default=None, ge=0.0, le=1.0, description="Fluency and coherence [0.0–1.0]")
    lexical_score: Optional[float] = Field(default=None, ge=0.0, le=1.0, description="Lexical resource [0.0–1.0]")
    off_topic: Optional[bool] = Field(default=None, description="True if the user’s response was off-topic for the scenario")
    # --- Estimated overall band ---
    overall_speaking_band: Optional[float] = Field(
        default=None, ge=0.0, le=9.0,
        description=(
            "Estimated IELTS-style speaking band (0.0–9.0, 0.5 increments). "
            "Derived from content, grammar, lexical, fluency, and heuristic pronunciation scores. "
            "This is an approximation, not an official IELTS band."
        ),
    )
    score_provenance_sig: Optional[str] = Field(
        default=None,
        description="HMAC-SHA256 attestation over server-originated coaching scores for speaking-service verification.",
    )
    metric_kind: str = Field(
        default="coaching_metrics_only",
        description="Explicitly marks roleplay turn metrics as coaching-only, not official IELTS bands.",
    )


class RoleplayTurnAudioResponse(RoleplayTurnWithSpeechResponse):
    """
    Response from POST /turn-audio.

    Extends RoleplayTurnWithSpeechResponse with the Whisper transcript so the
    client knows exactly what the model heard — no separate /speech/evaluate
    call required.
    """
    transcript: str = Field(
        ...,
        description="Whisper ASR transcript of the uploaded audio",
    )
    word_errors: Optional[List[WordErrorItem]] = Field(
        default=None,
        description="Per-word pronunciation errors detected against the last agent prompt (None in free-form mode)",
    )



class CompareRequest(BaseModel):
    essay_text: str = Field(..., min_length=50, max_length=5000)
    topic: str = Field(..., min_length=5, max_length=2000)
    task_type: Literal["TASK_1", "TASK_2"] = "TASK_2"
    student_band: float = Field(..., ge=0.0, le=9.0)


class CriterionItem(BaseModel):
    """Single criterion band + comment, matching LlmWritingScoreCompact.CriterionArray."""
    b: float = Field(..., ge=0.0, le=9.0, description="Band score")
    c: str = Field(default="", description="Comment")


class SentenceComparison(BaseModel):
    original: str
    improved: str
    explanation: str
    category: Literal["vocabulary", "grammar", "coherence", "structure"]
    severity: Optional[Literal["low", "medium", "high"]] = None


class ReferenceEssay(BaseModel):
    id: str
    text: str
    band: float
    similarity_score: float


class CompareResponse(BaseModel):
    overall_analysis: str
    vocabulary_feedback: str = ""
    coherence_feedback: str = ""
    grammar_feedback: str = ""
    task_response_feedback: str = ""
    student_band: float = 0.0
    step_up_band: float = 0.0
    target_band: float = 0.0
    step_up_analysis: str = ""
    target_analysis: str = ""
    key_improvements: list[str] = []
    no_references_found: bool = False
    sentence_comparisons: list[SentenceComparison] = []
    references: list[ReferenceEssay] = []
    validation_warnings: list[str] = Field(
        default_factory=list,
        description=(
            "Internal warnings about the LLM response shape (e.g. missing "
            "sentence_comparisons). NOT shown to the student — kept for "
            "operator visibility only."
        ),
    )


class WritingGradeRequest(BaseModel):
    task: str = Field(..., min_length=5, max_length=2000, description="Task/prompt text")
    answer: str = Field(..., min_length=50, max_length=5000, description="Essay text")
    word_count: int = Field(..., ge=0, description="Pre-computed word count")
    min_word_count: Optional[StrictInt] = Field(default=None, ge=1, le=1000)
    chart_description: Optional[str] = Field(default=None, description="Human-written description of the chart/graph for Task 1")
    task_type: Literal["TASK_1", "TASK_2"] = Field(default="TASK_2", description="Task type for prompt selection and RAG filtering")


class WritingGradeResponse(BaseModel):
    """Writing grade result, JSON shape matches LlmWritingScoreCompact fields."""
    ob: float = Field(..., ge=0.0, le=9.0, description="Overall band score")
    ta: CriterionItem = Field(..., description="Task achievement band + comment")
    cc: CriterionItem = Field(..., description="Coherence and cohesion band + comment")
    lr: CriterionItem = Field(..., description="Lexical resource band + comment")
    gr: CriterionItem = Field(..., description="Grammatical range and accuracy band + comment")
    s: list[str] = Field(default_factory=list, description="Suggestions for improvement")
    p: str = Field(default="", description="Improved paragraph")
    raw_llm_json: str = Field(default="", description="Raw LLM JSON response for debugging")
    grammar_rules: list[dict] = Field(
        default_factory=list,
        description="Top-N grammar rules retrieved from the grammar_knowledge Qdrant collection to ground the gr criterion.",
    )
    grammar_errors: list[dict] = Field(
        default_factory=list,
        description="User-essay-specific grammar errors found by the LLM grader. Each item: {quote, fix, reason, category}.",
    )
    envelope: Optional["RagFeedbackEnvelope"] = Field(
        default=None,
        description="Shared RAG feedback envelope. None when generation is degraded.",
    )


# Grammar Explainer Schemas
class GrammarExplainRequest(BaseModel):
    error_text: str = Field(..., description="The erroneous sentence/phrase")
    context: str = Field(..., description="Surrounding context for the error")
    correct_form: str = Field(..., description="What the correct form should be")
    language: Literal["en-GB", "en-US"] = "en-GB"
    edit_id: str | None = None


GrammarEvidenceStatus = Literal["grounded", "insufficient_evidence", "kb_unavailable"]


class GrammarExplainResponse(BaseModel):
    explanation: str
    rule_description: str
    correct_form: str
    examples: list[str]
    category: Literal["tense", "subject-verb", "word-order", "article", "preposition", "pronoun", "collocation", "other"]
    citations: list[Evidence] = Field(default_factory=list)
    evidence_status: GrammarEvidenceStatus = "insufficient_evidence"


class GrammarBatchExplainRequest(BaseModel):
    errors: list[GrammarExplainRequest]
    max_concurrent: int = Field(default=8, ge=1, le=10)


class GrammarBatchItemResult(BaseModel):
    edit_id: str
    error_text: str
    status: Literal["ok", "failed"]
    result: GrammarExplainResponse | None = None
    error: str | None = None


class GrammarBatchExplainResponse(BaseModel):
    results: list[GrammarExplainResponse]
    failed_count: int
    total_count: int
    items: list[GrammarBatchItemResult] = Field(default_factory=list)


# Grammar Detect Schemas (extracts errors from raw essay)
class GrammarErrorItem(BaseModel):
    error_text: str = Field(..., description="The exact erroneous phrase, verbatim from the essay")
    context: str = Field(..., description="The full sentence containing the error")
    correct_form: str = Field(..., description="The corrected version of error_text")
    edit_id: str = ""
    span_start: int | None = Field(default=None, description="Zero-based character offset in the essay")
    span_end: int | None = Field(default=None, description="Exclusive character end offset in the essay")


class GrammarDetectRequest(BaseModel):
    essay: str = Field(..., min_length=1, max_length=10000, description="Raw essay text to analyse")
    task: Optional[str] = Field(default=None, description="Optional task prompt — gives the LLM context so it can distinguish real grammar errors from style/intent issues")
    max_errors: int = Field(default=20, ge=1, le=50, description="Maximum number of errors to return")


class GrammarDetectResponse(BaseModel):
    errors: list[GrammarErrorItem]


class GrammarBatchDetectItem(BaseModel):
    case_id: str | None = None
    essay: str = Field(..., min_length=1, max_length=10000, description="Raw essay text to analyse")
    task: Optional[str] = Field(default=None, description="Optional task prompt for context")
    max_errors: int = Field(default=20, ge=1, le=50, description="Maximum number of errors to return")


class GrammarBatchDetectRequest(BaseModel):
    items: list[GrammarBatchDetectItem] = Field(..., min_length=1, max_length=50)
    chunk_size: int = Field(default=6, ge=1, le=10)


class GrammarBatchDetectItemResult(BaseModel):
    case_id: str
    status: Literal["ok", "failed"]
    errors: list[GrammarErrorItem] = Field(default_factory=list)
    error: str | None = None
    http_status: int | None = None


class GrammarBatchDetectResponse(BaseModel):
    items: list[GrammarBatchDetectItemResult] = Field(default_factory=list)
    failed_count: int
    total_count: int


# ---------------------------------------------------------------------------
# Speaking Grading Schemas
# ---------------------------------------------------------------------------

class SpeakingGradeRequest(BaseModel):
    task: str = Field(..., min_length=5, max_length=2000, description="Question/prompt text")
    transcript: str = Field(..., min_length=1, max_length=6000, description="Whisper-transcribed answer")
    word_count: int = Field(..., ge=0, description="Pre-computed word count")
    pronunciation_analysis: dict | None = None


class SpeakingCriterionResult(BaseModel):
    b: float = Field(..., ge=0.0, le=9.0, description="Band score")
    c: str = Field(..., description="Analysis comment")


class SpeakingGradeResponse(BaseModel):
    ob: float = Field(..., ge=0.0, le=9.0, description="Overall band")
    fc: SpeakingCriterionResult = Field(..., description="Fluency and Coherence")
    lr: SpeakingCriterionResult = Field(..., description="Lexical Resource")
    gr: SpeakingCriterionResult = Field(..., description="Grammatical Range and Accuracy")
    pr: SpeakingCriterionResult = Field(..., description="Pronunciation")
    s: list[str] = Field(default_factory=list, description="3-5 improvement suggestions")
    p: str = Field(default="", description="Improved answer example")
    raw_llm_json: str | None = Field(default=None, description="Raw LLM JSON for debugging")
    model: str | None = None
    model_provider: str | None = None
# ---------------------------------------------------------------------------
# Internal / Orchestration Schemas
# ---------------------------------------------------------------------------
class RoleplayLLMOutput(BaseModel):
    agent_reply: str = Field(..., description="The conversational reply from the agent.")
    feedback: FeedbackDetails = Field(default_factory=FeedbackDetails, description="Field-specific feedback.")
    content_score: Optional[float] = Field(default=None, description="Relevance and task completion score [0.0, 1.0].")
    grammar_score: Optional[float] = Field(default=None, description="Grammatical range and accuracy score [0.0, 1.0].")
    fluency_score: Optional[float] = Field(default=None, description="Fluency and coherence score [0.0, 1.0].")
    lexical_score: Optional[float] = Field(default=None, description="Lexical resource score [0.0, 1.0].")
    off_topic: bool = Field(default=False, description="True if the learner's response was completely off-topic.")

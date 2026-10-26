"""Additional pinned policy and request wire contract regressions."""
import json
from uuid import uuid4

import pytest
from pydantic import ValidationError

from app.reading_models import PipelineRequest, RunContext, SourceInput
from app.reading_policy import PinnedExecutionPolicy


def test_historical_policy_wire_without_execution_profile_keeps_its_original_hash():
    policy = PinnedExecutionPolicy(provider="mock")
    historical_wire = policy.to_wire_dict()
    assert "executionProfile" not in historical_wire
    restored = PinnedExecutionPolicy.model_validate(historical_wire)
    assert restored.hash == "8ae1f9606597824727d4d4c033ba559e7b79ecabc98353eee38397a478f719a9"
    assert "executionProfile" not in restored.model_dump(mode="json", by_alias=True)


def test_camel_case_policy_and_hash_are_stable():
    policy = PinnedExecutionPolicy(provider="mock")
    wire = policy.to_wire_dict()
    assert wire["sections"][1]["startNumber"] == 14
    assert "providerCallSeconds" in wire
    assert "provider_call_seconds" not in wire
    assert PinnedExecutionPolicy.model_validate(wire).hash == policy.hash
    assert PinnedExecutionPolicy.model_validate_json(json.dumps(wire, indent=3)).hash == policy.hash
    assert policy.sections[1].group_numbers(1) == tuple(range(20, 27))


@pytest.mark.parametrize("field,value", [
    ("run_wall_seconds", float("inf")), ("run_wall_seconds", float("nan")),
    ("max_candidates", 21), ("max_repairs", 11),
    ("max_evaluations_per_artifact", 0), ("max_dependency_depth", 0),
    ("max_recovery_attempts", -1), ("require_blind_solver", False),
    ("is_unlimited", True), ("skip_validation", True), ("provider", "  "),
])
def test_policy_has_no_unbounded_or_bypass_representation(field, value):
    with pytest.raises(ValidationError):
        PinnedExecutionPolicy(provider="mock", **{field: value}) if field != "provider" else PinnedExecutionPolicy(provider=value)


def test_remaining_budget_is_clamped_by_both_ancestors():
    policy = PinnedExecutionPolicy(provider="mock", run_token_cap=110, run_wall_seconds=50)
    budget = policy.remaining_budget(2, section_tokens_used=99_900, run_tokens_used=100,
                                    section_wall_seconds_used=899, run_wall_seconds_used=49.5)
    assert budget.tokens_available == 10
    assert budget.provider_call_seconds_available == 0.5
    exhausted = policy.remaining_budget(2, run_tokens_used=110)
    assert not exhausted.can_dispatch


def test_quality_first_profile_is_explicit_and_scoped_to_exact_acceptance_section():
    from app.reading_policy import GroupConfig, SectionConfig
    from app.contracts.blueprint import DifficultyLevel, QuestionType

    section = SectionConfig(index=1, startNumber=1, groups=(
        GroupConfig(questionType=QuestionType.TRUE_FALSE_NOT_GIVEN, count=5),
        GroupConfig(questionType=QuestionType.TABLE_COMPLETION, count=4),
        GroupConfig(questionType=QuestionType.FLOW_CHART, count=4),
    ), difficulty=DifficultyLevel.FOUNDATION, editorialObjective="Quality-first profile")
    policy = PinnedExecutionPolicy(provider="mock", blueprintMode="acceptance_5_4_4_v1",
        executionProfile="quality_first_13q_v1", sectionTokenCap=1_000_000,
        runTokenCap=1_000_000, sectionWallSeconds=14_400, runWallSeconds=14_400,
        maxCandidates=8, maxRepairs=8, maxEvaluationsPerArtifact=32, maxRecoveryAttempts=8,
        sections=(section,))
    assert policy.execution_profile == "quality_first_13q_v1"
    assert policy.section_call_cap == 1000
    assert policy.to_wire_dict()["executionProfile"] == "quality_first_13q_v1"


def test_quality_first_policy_reserves_five_conservative_passage_children():
    from app.loop.policy import LoopPolicy
    from app.reading_policy import GroupConfig, SectionConfig
    from app.contracts.blueprint import DifficultyLevel, QuestionType
    section = SectionConfig(index=1, startNumber=1, groups=(
        GroupConfig(questionType=QuestionType.TRUE_FALSE_NOT_GIVEN, count=5),
        GroupConfig(questionType=QuestionType.TABLE_COMPLETION, count=4),
        GroupConfig(questionType=QuestionType.FLOW_CHART, count=4),
    ), difficulty=DifficultyLevel.FOUNDATION, editorialObjective="Quality-first profile")
    policy = PinnedExecutionPolicy(provider="mock", blueprintMode="acceptance_5_4_4_v1",
        executionProfile="quality_first_13q_v1", sectionTokenCap=1_000_000,
        runTokenCap=1_000_000, sectionWallSeconds=14_400, runWallSeconds=14_400,
        maxCandidates=8, maxRepairs=8, maxEvaluationsPerArtifact=32, maxRecoveryAttempts=8,
        sections=(section,))
    loop = LoopPolicy.from_pinned_execution_policy(policy, scope="PASSAGE",
        generate_reservation_cap="passageGenerateTokenReservation")
    assert loop.max_total_tokens == 1_000_000
    assert loop.generate_token_reservation == 1_000_000
    assert loop.max_wall_time_seconds == 14_400
    assert loop.evaluator_semantic_timeout_seconds == 360
    assert loop.evaluator_stage_timeout_seconds == 360
    assert loop.repair_timeout_seconds == 360
    assert loop.max_versions == 10 and loop.max_generated_versions == 10
    assert loop.cap_profile_source == loop.cap_profile_snapshot["profileSource"]
    assert loop.cap_profile_snapshot["caps"]["passageGenerateMaxTokens"] == 2500
    assert loop.cap_profile_sha256
    restored_loop = LoopPolicy.from_cap_snapshot(loop.cap_profile_snapshot,
        generate_reservation_cap="passageGenerateTokenReservation")
    assert restored_loop.max_versions == loop.max_versions
    assert restored_loop.max_total_tokens == loop.max_total_tokens
    assert restored_loop.cap_profile_sha256 == loop.cap_profile_sha256

    from app.contracts.artifact import ArtifactType
    from app.contracts.issue import IssueScope
    from app.loop.runtime import BoundedLoopRuntime
    from app.loop.context import BudgetTracker
    from types import SimpleNamespace
    runtime = object.__new__(BoundedLoopRuntime)
    runtime.policy = loop
    runtime._operations = {}
    runtime.context = SimpleNamespace(run_id="quality-run", target_artifact_id="art_passage_s1",
        target_artifact_type=ArtifactType.PASSAGE, scope=IssueScope.PASSAGE, budget_tracker=BudgetTracker())
    passage = runtime._intent("GENERATE", 1, loop.generate_token_reservation, "quality", {})
    assert passage.token_reservation == 1_000_000
    assert passage.wall_time_reservation_seconds == 900
    repair = runtime._intent("REPAIR", 1, loop.repair_token_reservation, "quality", {})
    evaluate = runtime._intent("EVALUATE", 1, loop.evaluate_token_reservation, "quality", {})
    assert repair.wall_time_reservation_seconds == 360
    assert evaluate.wall_time_reservation_seconds == 360


def test_quality_first_profile_cannot_be_selected_for_another_scope():
    from app.reading_policy import SectionConfig
    from app.contracts.blueprint import DifficultyLevel
    with pytest.raises(ValidationError):
        PinnedExecutionPolicy(provider="mock", blueprintMode="acceptance_5_4_4_v1",
            executionProfile="quality_first_13q_v1", sectionTokenCap=1_000_000,
            runTokenCap=1_000_000, sections=(SectionConfig(index=2, startNumber=1,
                groups=(dict(questionType="TRUE_FALSE_NOT_GIVEN", count=5),),
                difficulty=DifficultyLevel.FOUNDATION, editorialObjective="wrong scope"),))


def test_pipeline_request_roundtrip_and_authority_context():
    policy = PinnedExecutionPolicy(provider="mock")
    request = PipelineRequest(runId="run-contract", jobId=uuid4(), epoch=1, leaseOwner=uuid4(),
        topic="Science", sectionIndices=(2,), policy=policy,
        sources=(SourceInput(sectionIndex=2, pmcid="PMC123", title="Study", url="https://example.test",
                             license="CC-BY", content="Verified source"),))
    restored = PipelineRequest.model_validate_json(request.model_dump_json(by_alias=True))
    assert restored == request
    assert RunContext.from_request(request).policy_hash == policy.hash
    with pytest.raises(ValidationError):
        PipelineRequest.model_validate({**request.model_dump(), "section_indices": (1,)})

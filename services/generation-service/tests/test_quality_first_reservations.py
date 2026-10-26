"""Admission regressions for the live 15,000 < 16,891 passage failure."""
import json
from uuid import uuid4

import pytest

from app.config import Settings, cap_snapshot_json, cap_snapshot_sha256
from app.contracts.artifact import ArtifactType
from app.contracts.evaluation import EvaluationResult, EvaluationStatus
from app.persistence.client import CheckpointApiError
from app.persistence.models import OperationGrantRequest, OperationReconcileRequest
from app.reading_policy import PinnedExecutionPolicy
from app.stage_executor import StageExecutor
from tests.test_hybrid_production_integration import FencedTestCheckpointClient, make_production_run_context


def test_quality_parent_envelopes_use_shared_remaining_budget_without_a_stage_subcap():
    from pathlib import Path
    from app.loop.policy import LoopPolicy
    from tests.test_passage_parent_wall_reservation import _make_passage_runtime, MockDurableStore

    settings = Settings(_env_file=Path(__file__).resolve().parents[3] / "deploy/envs/loop-caps-quality-first-13q.env")
    policy = LoopPolicy.from_cap_snapshot(settings.loop_caps_snapshot(),
        generate_reservation_cap="passageGenerateTokenReservation")
    store = MockDurableStore("run_test_passage_wall", artifact_wall_cap=14_400)
    runtime = _make_passage_runtime(policy, store)
    runtime.context.target_artifact_id = "art_passage_s1"
    runtime.context.section_id = 1
    initial = runtime._intent("GENERATE", 1, policy.generate_token_reservation, "initial", {})
    store.grant_operation(OperationGrantRequest(runId=runtime.context.run_id, epoch=1,
        leaseOwner=runtime.context.authority.lease_owner, operationId=initial.operation_id,
        operationType="GENERATE", requestHash="large-legal-parent", tokenReservation=initial.token_reservation,
        wallTimeReservationSeconds=initial.wall_time_reservation_seconds))
    # A conservative allocation above the old 250k artificial stage cap is legal under 1M.
    store.grant_operation(OperationGrantRequest(runId=runtime.context.run_id, epoch=1,
        leaseOwner=runtime.context.authority.lease_owner, operationId="large-child", operationType="PROVIDER_CALL",
        parentOperationId=initial.operation_id, requestHash="large-legal-child", tokenReservation=400_000,
        wallTimeReservationSeconds=1))
    runtime.context.budget_tracker.tokens_used = 900_000
    from app.persistence.models import OperationResumeInfo
    runtime._operations[initial.operation_id] = OperationResumeInfo(operationId=initial.operation_id,
        operationType="GENERATE", status="RESERVED", requestHash=initial.request_hash,
        tokenReservation=initial.token_reservation, tokensUsed=0,
        wallTimeReservationSeconds=initial.wall_time_reservation_seconds, wallTimeUsedSeconds=0)
    assert runtime._intent("GENERATE", 1, policy.generate_token_reservation, "initial", {}).token_reservation == 1_000_000
    for kind, reservation in (("GENERATE", policy.generate_token_reservation),
                              ("REPAIR", policy.repair_token_reservation),
                              ("EVALUATE", policy.evaluate_token_reservation)):
        assert runtime._intent(kind, 2, reservation, "remaining", {}).token_reservation == 100_000


@pytest.mark.parametrize("status,accounting,expected", [
    ("COMPLETED", "REPORTED", 0), ("RESERVED", "UNKNOWN", 1_000_000),
    ("COMPLETED", "UNKNOWN", 1_000_000), ("COMPLETED", "ESTIMATED", 1_000_000),
    ("COMPLETED", "", 1_000_000),
])
def test_quality_reconciles_known_deterministic_wrappers_but_never_unknown_usage(status, accounting, expected):
    from pathlib import Path
    from app.loop.policy import LoopPolicy
    from app.persistence.models import OperationResumeInfo
    from tests.test_passage_parent_wall_reservation import _make_passage_runtime
    settings = Settings(_env_file=Path(__file__).resolve().parents[3] / "deploy/envs/loop-caps-quality-first-13q.env")
    policy = LoopPolicy.from_cap_snapshot(settings.loop_caps_snapshot())
    client = FencedTestCheckpointClient("run_known_zero", 1, uuid4())
    runtime = _make_passage_runtime(policy, client)
    runtime.context.target_artifact_id = "section:run_known_zero:1"
    runtime.context.budget_tracker.tokens_used = 1_000_000
    client.operations["wrapper"] = OperationResumeInfo(operationId="wrapper", operationType="GENERATE",
        artifactId=runtime.context.target_artifact_id, status=status, requestHash="known-zero",
        tokenReservation=1_000_000, tokensUsed=0, wallTimeReservationSeconds=60,
        wallTimeUsedSeconds=0.01, accountingType=accounting)
    runtime._refresh_provider_token_accounting(client.resume_state(client.run_id))
    assert runtime.context.budget_tracker.tokens_used == expected


@pytest.mark.asyncio
async def test_passage_stage_selects_saved_passage_cap_and_admits_original_16891_child():
    class Store(FencedTestCheckpointClient):
        def resume_state(self, run_id):
            state = super().resume_state(run_id)
            profile = Settings().loop_caps_snapshot()
            # Distinct values are essential: raising both caps would mask a wrong selector.
            profile["caps"]["generateTokenReservation"] = 15_000
            profile["caps"]["passageGenerateTokenReservation"] = 18_000
            return state.model_copy(update={"budgetProfileJson": cap_snapshot_json(profile),
                "budgetProfileSha256": cap_snapshot_sha256(profile),
                "budgetProfileVersion": profile["profileVersion"], "budgetProfileSource": profile["profileSource"]})

        def grant_operation(self, request):
            if request.parentOperationId:
                parent = next(g for g in self.grants if g.operationId == request.parentOperationId)
                if request.tokenReservation > parent.tokenReservation:
                    raise CheckpointApiError(422, "Parent operation reservation exceeded")
            result = super().grant_operation(request)
            self.operations[request.operationId] = self.operations[request.operationId].model_copy(update={
                "parentOperationId": request.parentOperationId, "sectionId": request.sectionId})
            return result

    store = Store("run_passage_reservation_regression", 1, uuid4())
    context, _ = make_production_run_context(store.run_id, 1, store.active_lease_owner, store)
    executor = StageExecutor(store, context, PinnedExecutionPolicy(provider="minimax"),
        required_evaluator_ids=("offline",))

    async def generate(version, *, operation_context):
        child = operation_context.parent_operation_id + ":provider"
        await store.grant_operation_async(OperationGrantRequest(runId=store.run_id, epoch=1,
            leaseOwner=store.active_lease_owner, operationId=child, operationType="PROVIDER_CALL",
            parentOperationId=operation_context.parent_operation_id, requestHash="original-live-allocation",
            tokenReservation=16_891, wallTimeReservationSeconds=1, sectionId="1",
            artifactId=f"passage:{store.run_id}:1"))
        await store.reconcile_operation_async(OperationReconcileRequest(runId=store.run_id, epoch=1,
            leaseOwner=store.active_lease_owner, operationId=child, tokensUsed=1000,
            wallTimeUsedSeconds=0.01, accountingType="REPORTED", resultRefJson=json.dumps({"offline": True})))
        return {"passage": "A budget-only regression, not a content-quality fixture."}

    async def evaluate(artifact, *, evaluator_id, operation_context):
        return [EvaluationResult(evaluationId="offline-budget-check", evaluatorId=evaluator_id,
            evaluatorVersion="1.0.0", targetRef=artifact.to_ref(), inputDependencyRefs=[],
            status=EvaluationStatus.PASS, score=1.0)]

    accepted = await executor.execute(f"passage:{store.run_id}:1", ArtifactType.PASSAGE,
        (), generate, evaluate, section_id=1)
    assert accepted.version == 1
    parent = next(g for g in store.grants if g.operationType == "GENERATE")
    assert parent.tokenReservation == 18_000
    assert next(g for g in store.grants if g.operationType == "PROVIDER_CALL").tokenReservation == 16_891

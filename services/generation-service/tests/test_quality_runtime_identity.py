import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT))
import scripts.run_hybrid_single_section_live as runner


def test_runtime_identity_rejects_stale_image_even_when_environment_claims_current_sha():
    expected = "a" * 40
    assert not runner.quality_runtime_identity_matches(expected, expected, "b" * 40, True)


def test_runtime_identity_requires_clean_tracked_runtime_sources_and_image_revision():
    expected = "a" * 40
    assert runner.quality_runtime_identity_matches(expected, expected, expected, True)
    assert not runner.quality_runtime_identity_matches(expected, expected, expected, False)
    assert not runner.quality_runtime_identity_matches(expected, "b" * 40, expected, True)

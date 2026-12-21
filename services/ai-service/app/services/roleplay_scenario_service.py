import json
import logging
from pathlib import Path

import httpx

from app.config import settings
from app.schemas import RoleplayScenario

logger = logging.getLogger(__name__)
_FALLBACK_SCENARIOS_DIR = Path(__file__).resolve().parents[1] / "data" / "scenarios"


def _load_file_scenarios() -> list[RoleplayScenario]:
    scenarios_dir = Path(settings.roleplay_scenarios_dir)
    if not scenarios_dir.exists():
        scenarios_dir = _FALLBACK_SCENARIOS_DIR
    if not scenarios_dir.exists():
        return []

    scenarios: list[RoleplayScenario] = []
    for scenario_path in sorted(scenarios_dir.glob("*.json")):
        try:
            payload = json.loads(scenario_path.read_text(encoding="utf-8"))
            scenarios.append(RoleplayScenario.model_validate(payload))
        except Exception as exc:
            logger.warning("Skipping invalid scenario file %s: %s", scenario_path, exc)

    scenarios.sort(key=lambda scenario: (scenario.difficulty, scenario.title.lower(), scenario.slug))
    return scenarios


def load_scenarios() -> list[RoleplayScenario]:
    return _load_file_scenarios()


async def load_scenarios_with_cms() -> list[RoleplayScenario]:
    """Load file-based scenarios merged with active CMS scenarios from speaking-service."""
    by_slug: dict[str, RoleplayScenario] = {s.slug.lower(): s for s in _load_file_scenarios()}

    speaking_url = (getattr(settings, "speaking_service_url", "") or "").rstrip("/")
    if speaking_url:
        try:
            async with httpx.AsyncClient(timeout=2.0) as client:
                resp = await client.get(f"{speaking_url}/api/speaking/roleplay/scenarios")
                if resp.status_code == 200:
                    payload = resp.json()
                    for item in payload.get("scenarios", []):
                        try:
                            scenario = RoleplayScenario.model_validate(item)
                            by_slug[scenario.slug.lower()] = scenario
                        except Exception as exc:
                            logger.debug("Skipping invalid CMS scenario: %s", exc)
        except Exception as exc:
            logger.debug("CMS scenario fetch skipped (speaking-service unreachable): %s", exc)

    scenarios = list(by_slug.values())
    scenarios.sort(key=lambda scenario: (scenario.difficulty, scenario.title.lower(), scenario.slug))
    return scenarios


def get_scenario_by_slug(slug: str) -> RoleplayScenario | None:
    normalized_slug = slug.strip().lower()
    for scenario in load_scenarios():
        if scenario.slug.lower() == normalized_slug:
            return scenario
    return None


async def get_scenario_by_slug_async(slug: str) -> RoleplayScenario | None:
    normalized_slug = slug.strip().lower()
    for scenario in await load_scenarios_with_cms():
        if scenario.slug.lower() == normalized_slug:
            return scenario
    return None

"""Immutable pins from research/pronunciation-rq1/evidence/p2b_koel0_18k_v2."""

from dataclasses import dataclass
from hashlib import file_digest
from pathlib import Path

REPOSITORY = "minkhoaa/langfens-mdd-koel0-18k-v2"
REVISION = "3763ecfae34e38ec8b84ac23f91f14f919882f8d"


@dataclass(frozen=True)
class Checkpoint:
    path: str
    sha256: str
    tau_t: float
    tau_g: float
    gap_temp: float
    gap_bias: float

    @property
    def name(self) -> str:
        return Path(self.path).stem


CHECKPOINTS = {
    "p2b_e2e_u16": Checkpoint(
        "checkpoints/e2e/langfens-mdd-koel0-e2e-u16-18k-fp32.pt",
        "bdf4d7db9d9385425bf88fadbdc89927e59a7867c3cca5d538d7c227b2c95e34",
        0.40,
        0.41,
        1.58227,
        -3.635426,
    ),
    "p2b_prod_conformer": Checkpoint(
        "checkpoints/prod_heads/langfens-mdd-koel0-head-conformer-d384-18k-fp32.pt",
        "309fb048416c3d3def94d574b0189408d19ebb62ee36e63cbc9f9dd94dbb4c35",
        0.38,
        0.26,
        1.054914,
        -2.231482,
    ),
}


def verify_stream(handle, expected: str) -> None:
    if file_digest(handle, "sha256").hexdigest() != expected:
        raise RuntimeError(f"P2-B artifact digest mismatch: {Path(handle.name).name}")


def verify(path: Path, expected: str) -> None:
    try:
        with path.open("rb") as handle:
            verify_stream(handle, expected)
    except OSError as exc:
        raise RuntimeError(f"Missing or unreadable P2-B artifact: {path.name}") from exc

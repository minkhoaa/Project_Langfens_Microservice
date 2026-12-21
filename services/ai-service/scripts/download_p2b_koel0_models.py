"""Online bootstrap only. The worker never contacts Hugging Face."""

import argparse
import shutil
import sys
from pathlib import Path
from tempfile import NamedTemporaryFile
from urllib.request import urlopen

SERVICE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVICE))

from app.services.p2b_runtime.artifacts import CHECKPOINTS, REPOSITORY, REVISION, verify


def install(engine: str, root: Path, verify_only: bool) -> None:
    artifact = CHECKPOINTS[engine]
    dest = root / artifact.path
    if dest.exists() or verify_only:
        verify(dest, artifact.sha256)
    else:
        dest.parent.mkdir(parents=True, exist_ok=True)
        url = f"https://huggingface.co/{REPOSITORY}/resolve/{REVISION}/{artifact.path}"
        with NamedTemporaryFile(dir=dest.parent, delete=False) as tmp:
            tmp_path = Path(tmp.name)
        try:
            with urlopen(url, timeout=120) as response, tmp_path.open("wb") as out:
                shutil.copyfileobj(response, out, length=1024 * 1024)
            verify(tmp_path, artifact.sha256)
            tmp_path.chmod(0o644)  # public weights, readable from a non-root :ro mount
            tmp_path.replace(dest)
        finally:
            tmp_path.unlink(missing_ok=True)
    print(f"{engine}: verified {artifact.sha256}  {dest}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-dir", type=Path, default=SERVICE / "models" / "koel0-18k-v2")
    parser.add_argument("--engine", choices=CHECKPOINTS, help="default: both pinned checkpoints")
    parser.add_argument("--verify-only", action="store_true", help="never access the network")
    args = parser.parse_args()
    for engine in [args.engine] if args.engine else CHECKPOINTS:
        install(engine, args.model_dir, args.verify_only)


if __name__ == "__main__":
    main()

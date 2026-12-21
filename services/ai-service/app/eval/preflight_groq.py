"""Check the Groq preflight report offline, or opt in to one live completion."""
import argparse
import json
import sys
from collections.abc import Sequence
from pathlib import Path
from time import perf_counter

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from openai import APIConnectionError, APIStatusError, APITimeoutError

from app.services.groq_service import groq_service


def _live_check() -> dict:
    start = perf_counter()
    status = None
    try:
        model = groq_service.probe()
    except APIStatusError as exc:
        status = exc.status_code
        reason = {401: "authentication_failed", 403: "forbidden", 429: "rate_limited"}.get(status, "upstream_http_error")
    except APITimeoutError:
        reason = "timeout"
    except APIConnectionError:
        reason = "connection_failed"
    except RuntimeError as exc:
        reason = "no_groq_key_available" if str(exc) == "no_groq_key_available" else "probe_failed"
    except Exception:
        reason = "probe_failed"
    else:
        return {"ok": True, "model": model, "latency_ms": round((perf_counter() - start) * 1000, 2)}
    return {"ok": False, "status": status, "reason": reason}


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mode", choices=("mock", "live"), default="mock")
    parser.add_argument("--out-dir", type=Path)
    args = parser.parse_args(argv)
    report = _live_check() if args.mode == "live" else {"ok": True, "mode": "mock", "model": "simulated"}
    output = json.dumps(report)
    if args.out_dir is not None:
        args.out_dir.mkdir(parents=True, exist_ok=True)
        (args.out_dir / "groq_preflight.json").write_text(output + "\n", encoding="utf-8")
    print(output)
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    raise SystemExit(main())

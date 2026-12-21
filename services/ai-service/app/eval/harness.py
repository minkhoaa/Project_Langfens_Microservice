#!/usr/bin/env python3
"""Delegate to the production writing evaluator."""

import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from app.eval.eval_writing import main

if __name__ == "__main__":
    raise SystemExit(main())

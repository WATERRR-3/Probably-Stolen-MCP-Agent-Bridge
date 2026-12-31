"""Convenience launcher allowing `python auto_player/run_auto_player.py ...` from any CWD."""

from __future__ import annotations

import sys
from pathlib import Path

ROOT_DIR = Path(__file__).resolve().parent.parent
if str(ROOT_DIR) not in sys.path:
    sys.path.insert(0, str(ROOT_DIR))

from auto_player.runner import main  # noqa: E402

if __name__ == "__main__":
    raise SystemExit(main())

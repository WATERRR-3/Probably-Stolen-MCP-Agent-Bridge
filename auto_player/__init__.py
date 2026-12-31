"""Full autonomous AI player package for Probably Stolen (深空当铺)."""

from __future__ import annotations

from typing import Any

from .bridge_client import BridgeClient, BridgeError
from .llm_policy import LLMPolicy, parse_llm_decision, resolve_llm_config
from .memory import RunMemory
from .models import ActionSpec, Decision, WatchdogStatus
from .rule_policy import HybridFastPath, RulePolicy
from .watchdog import StuckWatchdog, compute_state_hash

__all__ = [
    "ActionSpec",
    "AutoPlayerRunner",
    "BridgeClient",
    "BridgeError",
    "Decision",
    "HybridFastPath",
    "LLMPolicy",
    "RunMemory",
    "RunStats",
    "RunnerConfig",
    "RulePolicy",
    "StuckWatchdog",
    "WatchdogStatus",
    "compute_state_hash",
    "parse_llm_decision",
    "resolve_llm_config",
]


def __getattr__(name: str) -> Any:
    if name in {"AutoPlayerRunner", "RunnerConfig", "RunStats"}:
        from . import runner

        return getattr(runner, name)
    raise AttributeError(f"module {__name__!r} has no attribute {name!r}")

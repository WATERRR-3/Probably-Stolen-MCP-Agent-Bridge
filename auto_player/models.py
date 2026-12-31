"""Shared data models for the Probably Stolen autonomous AI player."""

from __future__ import annotations

from dataclasses import dataclass, field
from typing import Any


@dataclass(slots=True)
class ActionSpec:
    """A single bridge action invocation."""

    action: str
    params: dict[str, Any] = field(default_factory=dict)

    def to_payload(self) -> dict[str, Any]:
        payload: dict[str, Any] = {"action": self.action}
        if self.params:
            payload["params"] = dict(self.params)
        return payload

    def short_str(self) -> str:
        if not self.params:
            return self.action
        parts = ", ".join(f"{k}={v!r}" for k, v in self.params.items())
        return f"{self.action}({parts})"


@dataclass(slots=True)
class Decision:
    """Policy output representing one or more sequential actions to execute."""

    actions: list[ActionSpec]
    thought: str = ""
    plan_note: str = ""
    build_plan: str = ""
    source: str = "rule"  # "rule" | "hybrid-fast" | "llm" | "watchdog"

    @classmethod
    def single(
        cls,
        action: str,
        params: dict[str, Any] | None = None,
        *,
        thought: str = "",
        plan_note: str = "",
        build_plan: str = "",
        source: str = "rule",
    ) -> "Decision":
        return cls(
            actions=[ActionSpec(action=action, params=dict(params or {}))],
            thought=thought,
            plan_note=plan_note,
            build_plan=build_plan,
            source=source,
        )

    @property
    def primary_action(self) -> ActionSpec | None:
        return self.actions[0] if self.actions else None


@dataclass(slots=True)
class WatchdogStatus:
    """Anti-stuck inspection result for the current tick."""

    state_hash: str
    same_state_count: int
    consecutive_failures: int
    repeated_action_count: int
    is_stuck: bool
    hint: str = ""
    fallback_decision: Decision | None = None

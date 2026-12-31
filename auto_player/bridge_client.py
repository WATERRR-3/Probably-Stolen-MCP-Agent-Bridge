"""HTTP client for the Probably Stolen in-game native mod bridge (v1.1.0)."""

from __future__ import annotations

import time
from contextlib import contextmanager
from typing import Any, Iterator

import httpx

DEFAULT_BRIDGE_URL = "http://127.0.0.1:19876"
MAX_TIME_SCALE = 8.0


class BridgeError(RuntimeError):
    """Raised when the local HTTP bridge cannot be reached or returns invalid data."""


class BridgeClient:
    """Clean HTTP client talking to http://127.0.0.1:19876 with v1.1 endpoints, auto-pause & retry."""

    def __init__(
        self,
        base_url: str = DEFAULT_BRIDGE_URL,
        *,
        timeout: float = 5.0,
        max_retries: int = 2,
        retry_delay: float = 0.25,
        transport: httpx.BaseTransport | None = None,
    ) -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout = timeout
        self.max_retries = max(0, int(max_retries))
        self.retry_delay = max(0.0, float(retry_delay))
        self._client = httpx.Client(
            base_url=self.base_url,
            timeout=self.timeout,
            trust_env=False,
            transport=transport,
        )

    def __enter__(self) -> "BridgeClient":
        return self

    def __exit__(self, exc_type: Any, exc: Any, tb: Any) -> None:
        self.close()

    def close(self) -> None:
        self._client.close()

    def _request(
        self,
        method: str,
        path: str,
        *,
        params: dict[str, Any] | None = None,
        json_body: dict[str, Any] | None = None,
        retries: int | None = None,
    ) -> dict[str, Any]:
        attempts = (self.max_retries if retries is None else max(0, retries)) + 1
        last_error = ""

        for attempt in range(attempts):
            try:
                resp = self._client.request(method, path, params=params, json=json_body)
                try:
                    data = resp.json()
                except ValueError:
                    data = {"ok": False, "error": resp.text or f"HTTP {resp.status_code}"}

                if resp.status_code >= 400:
                    err_msg = (
                        data.get("error", resp.text)
                        if isinstance(data, dict)
                        else str(resp.text)
                    )
                    return {
                        "ok": False,
                        "status": resp.status_code,
                        "error": err_msg,
                    }

                if isinstance(data, dict):
                    return data
                return {"ok": True, "data": data}
            except (httpx.ConnectError, httpx.TimeoutException, httpx.RemoteProtocolError) as exc:
                last_error = f"{type(exc).__name__}: {exc}"
                if attempt + 1 < attempts:
                    if self.retry_delay > 0:
                        time.sleep(self.retry_delay)
                    continue
                return {
                    "ok": False,
                    "error": (
                        f"Cannot reach Probably Stolen bridge at {self.base_url}{path} ({last_error})"
                    ),
                }
            except Exception as exc:  # pragma: no cover - defensive fallback
                return {"ok": False, "error": f"Bridge request error: {exc}"}

        return {"ok": False, "error": last_error or "Unknown bridge error"}

    def health(self) -> dict[str, Any]:
        """GET /health."""
        return self._request("GET", "/health")

    def get_state(
        self,
        *,
        inventories: bool = True,
        dialogue: bool = True,
        extended: bool = True,
        container: str = "all",
        compact: bool = False,
        sections: str | None = None,
        include_nested_summary: bool = False,
        include_appraisal_truth: bool = False,
        include_descriptions: bool = False,
    ) -> dict[str, Any]:
        """GET /state with optional query flags matching v1.1.0 bridge API."""
        params: dict[str, str] = {
            "inventories": "1" if inventories else "0",
            "dialogue": "1" if dialogue else "0",
            "extended": "1" if extended else "0",
        }
        if container and container != "all":
            params["container"] = container
        if compact:
            params["compact"] = "1"
        if sections:
            params["sections"] = sections
        if include_nested_summary:
            params["includeNestedSummary"] = "1"
        if include_appraisal_truth:
            params["includeAppraisalTruth"] = "1"
        if include_descriptions:
            params["includeDescriptions"] = "1"
        return self._request("GET", "/state", params=params)

    def get_descriptions(self, ids: list[int]) -> dict[str, Any]:
        """GET /descriptions?ids=12,21,157 for on-demand native tooltip/description lookup."""
        clean_ids = [str(int(x)) for x in ids]
        if not clean_ids:
            return {"ok": False, "error": "ids must not be empty"}
        return self._request("GET", "/descriptions", params={"ids": ",".join(clean_ids)})

    def get_nested_containers(
        self,
        *,
        root: str = "all",
        only_containers: bool = False,
    ) -> dict[str, Any]:
        """GET /containers/nested."""
        return self._request(
            "GET",
            "/containers/nested",
            params={
                "root": root,
                "onlyContainers": "1" if only_containers else "0",
            },
        )

    def get_catalog(
        self,
        *,
        scope: str = "all",
        include_descriptions: bool = False,
    ) -> dict[str, Any]:
        """GET /catalog?scope=..."""
        params: dict[str, str] = {"scope": scope}
        if include_descriptions:
            params["includeDescriptions"] = "1"
        return self._request("GET", "/catalog", params=params)

    def get_logs(
        self,
        *,
        dialog_limit: int = 30,
        include_news: bool = True,
        include_sec_record: bool = True,
    ) -> dict[str, Any]:
        """GET /logs."""
        return self._request(
            "GET",
            "/logs",
            params={
                "dialogLimit": str(max(1, int(dialog_limit))),
                "includeNews": "1" if include_news else "0",
                "includeSecRecord": "1" if include_sec_record else "0",
            },
        )

    def execute_action(
        self,
        action: str,
        params: dict[str, Any] | None = None,
    ) -> dict[str, Any]:
        """POST /action for a single in-game action."""
        body: dict[str, Any] = {"action": action}
        if params:
            body["params"] = params
        return self._request("POST", "/action", json_body=body, retries=1)

    def drain_dialogue(self, max_steps: int = 25) -> dict[str, Any]:
        """Invoke standalone drain_dialogue action returning drainedTexts and choice status."""
        return self.execute_action("drain_dialogue", {"maxSteps": max(1, int(max_steps))})

    def execute_actions(
        self,
        actions: list[dict[str, Any]],
        *,
        stop_on_error: bool = True,
        include_state: bool = False,
        compact: bool = True,
        sections: str | None = None,
        drain_dialogue: bool = False,
    ) -> dict[str, Any]:
        """POST /actions for batch execution, surfacing drainedTexts and falling back to /action on 404."""
        if not actions:
            return {"ok": True, "executed": 0, "total": 0, "results": [], "drainedTexts": []}

        if len(actions) == 1 and not include_state and not drain_dialogue:
            spec = actions[0]
            single_res = self.execute_action(spec["action"], spec.get("params"))
            return {
                "ok": bool(single_res.get("ok")),
                "executed": 1,
                "total": 1,
                "results": [single_res],
                "drainedTexts": list((single_res.get("data") or {}).get("drainedTexts") or []),
                "error": single_res.get("error"),
            }

        body: dict[str, Any] = {
            "actions": actions,
            "stopOnError": stop_on_error,
            "includeState": include_state,
            "compact": compact,
            "drainDialogue": drain_dialogue,
        }
        if sections:
            body["sections"] = sections

        res = self._request("POST", "/actions", json_body=body, retries=0)
        if not res.get("ok") and res.get("status") == 404:
            results: list[dict[str, Any]] = []
            overall_ok = True
            first_error: str | None = None
            for spec in actions:
                r = self.execute_action(spec["action"], spec.get("params"))
                results.append(r)
                if not r.get("ok"):
                    overall_ok = False
                    if first_error is None:
                        first_error = str(r.get("error", "action failed"))
                    if stop_on_error:
                        break
            out: dict[str, Any] = {
                "ok": overall_ok,
                "executed": len(results),
                "total": len(actions),
                "results": results,
                "drainedTexts": [],
            }
            if first_error:
                out["error"] = first_error
            return out

        return res

    def set_time_scale(self, scale: float) -> dict[str, Any]:
        """Clamp and set Unity Time.timeScale via set_time_scale (up to 8.0 in v1.1.0)."""
        clamped = max(0.0, min(MAX_TIME_SCALE, float(scale)))
        return self.execute_action("set_time_scale", {"scale": clamped})

    @contextmanager
    def pause_while_thinking(
        self,
        *,
        enabled: bool = True,
        resume_speed: float = 1.0,
    ) -> Iterator[None]:
        """Pause the game (timeScale=0) while the LLM thinks, always restoring speed afterwards."""
        if not enabled:
            yield
            return

        paused = False
        try:
            res = self.set_time_scale(0.0)
            paused = bool(res.get("ok"))
            yield
        finally:
            if paused:
                try:
                    self.set_time_scale(resume_speed)
                except Exception:
                    pass

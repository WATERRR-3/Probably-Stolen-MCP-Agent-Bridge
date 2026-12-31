"""Main CLI runner for the Probably Stolen (深空当铺) Full Autonomous AI Player."""

from __future__ import annotations

import argparse
import os
import sys
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Sequence

from .bridge_client import BridgeClient, DEFAULT_BRIDGE_URL, MAX_TIME_SCALE
from .llm_policy import LLMPolicy, resolve_llm_config
from .memory import RunMemory, _extract_day_number
from .models import Decision
from .rule_policy import HybridFastPath, RulePolicy
from .watchdog import StuckWatchdog


def _configure_utf8_stdio() -> None:
    for stream in (sys.stdout, sys.stderr):
        reconfigure = getattr(stream, "reconfigure", None)
        if callable(reconfigure):
            try:
                reconfigure(encoding="utf-8", errors="replace")
            except Exception:
                pass


@dataclass
class RunnerConfig:
    mode: str = "auto"  # "auto" | "hybrid" | "llm" | "rule"
    bridge_url: str = DEFAULT_BRIDGE_URL
    base_url: str | None = None
    model: str | None = None
    api_key: str | None = None
    speed: float = 1.0
    pause_on_think: bool = True
    max_steps: int = 0
    max_days: int = 0
    step_delay: float = 0.15
    dry_run: bool = False
    db_path: str = "auto_player/data/run_memory.db"
    log_dir: str = "auto_player/logs"
    stuck_threshold: int = 5
    fail_threshold: int = 3
    wait_for_bridge: float = 0.0
    quiet: bool = False


@dataclass
class RunStats:
    steps: int = 0
    days_seen: int = 0
    actions_executed: int = 0
    llm_calls: int = 0
    rule_calls: int = 0
    watchdog_recoveries: int = 0
    errors: int = 0
    stopped_reason: str = ""


class AutoPlayerRunner:
    """Orchestrates bridge polling, memory, watchdog, rule/hybrid/LLM policies, and clean shutdown."""

    def __init__(
        self,
        config: RunnerConfig,
        *,
        bridge: BridgeClient | None = None,
        memory: RunMemory | None = None,
        llm_policy: LLMPolicy | None = None,
        rule_policy: RulePolicy | None = None,
        watchdog: StuckWatchdog | None = None,
    ) -> None:
        self.config = config
        self._owns_bridge = bridge is None
        self.bridge = bridge or BridgeClient(config.bridge_url)

        self._owns_memory = memory is None
        self.memory = memory or RunMemory(
            db_path=config.db_path,
            log_dir=config.log_dir,
            enable_jsonl=True,
        )

        self.rule_policy = rule_policy or RulePolicy()
        self.hybrid_fast = HybridFastPath()
        self.watchdog = watchdog or StuckWatchdog(
            stuck_threshold=config.stuck_threshold,
            fail_threshold=config.fail_threshold,
        )

        # Resolve effective mode
        resolved_base, resolved_key, resolved_model = resolve_llm_config(
            base_url=config.base_url,
            api_key=config.api_key,
            model=config.model,
        )
        effective_mode = config.mode.lower()
        if effective_mode == "auto":
            effective_mode = "hybrid" if (llm_policy is not None or bool(resolved_key)) else "rule"
        self.effective_mode = effective_mode

        self._owns_llm = False
        self.llm_policy: LLMPolicy | None = llm_policy
        if self.effective_mode in {"hybrid", "llm"} and self.llm_policy is None:
            if not resolved_key:
                raise ValueError(
                    f"模式 '{self.effective_mode}' 需要 API Key（请设置 --api-key 或环境变量 OPENAI_API_KEY / LLM_API_KEY / DEEPSEEK_API_KEY），"
                    "或者使用 --mode rule 进行零成本离线自动游玩。"
                )
            self.llm_policy = LLMPolicy(
                base_url=resolved_base,
                api_key=resolved_key,
                model=resolved_model,
                bridge_client=self.bridge,
            )
            self._owns_llm = True
        elif self.llm_policy is not None and self.llm_policy.bridge_client is None:
            self.llm_policy.bridge_client = self.bridge

        self._speed = max(0.1, min(MAX_TIME_SCALE, float(config.speed)))
        self._morning_llm_done_day: int | None = None
        self._night_llm_done_day: int | None = None
        self._last_drained_texts: list[str] = []

    def _log(self, msg: str) -> None:
        if not self.config.quiet:
            print(msg, flush=True)

    def _wait_until_bridge_ready(self) -> dict[str, Any]:
        deadline = time.monotonic() + max(0.0, float(self.config.wait_for_bridge))
        while True:
            health = self.bridge.health()
            if health.get("ok"):
                return health
            if time.monotonic() >= deadline:
                return health
            self._log(f"[等待桥接] 暂未连接到 {self.bridge.base_url}，1 秒后重试...")
            time.sleep(1.0)

    def _format_prefix(self, state: dict[str, Any]) -> str:
        scene = str(state.get("scene") or "other")
        store = state.get("store") or {}
        client = state.get("client")
        day_index, day_label = _extract_day_number(state)
        cash = store.get("cash")
        rent = store.get("rentValue")
        rent_days = store.get("dayUntilRent")
        store_state = store.get("storeState") or ""

        if scene == "store":
            day_str = day_label if day_index > 0 else "Day ?"
            cash_str = f"{cash:.0f}" if isinstance(cash, (int, float)) else "?"
            rent_str = f"{rent:.0f}(剩{rent_days}天)" if rent is not None else "?"
            att = (store.get("attractiveness") or {}).get("current") if isinstance(store.get("attractiveness"), dict) else None
            att_str = f" | 吸引 {att}" if att is not None else ""
            who = f"顾客:{client.get('displayName')}" if isinstance(client, dict) and client.get("displayName") else "无顾客"
            return f"[{day_str} | 现金 {cash_str}{att_str} | 租金 {rent_str}] {scene}/{store_state} · {who}"
        return f"[场景: {scene}]"

    def _record_trades_from_result(
        self,
        pre_state: dict[str, Any],
        action_specs: list[dict[str, Any]],
        results: list[dict[str, Any]],
    ) -> None:
        day_index, _ = _extract_day_number(pre_state)
        nego = pre_state.get("negotiation") or {}
        offers = {
            int(o["uniqueId"]): o
            for o in (nego.get("counterItemOffers") or [])
            if isinstance(o, dict) and o.get("uniqueId") is not None
        }
        invs = pre_state.get("inventories") or {}
        all_items: dict[int, dict[str, Any]] = {}
        for items in invs.values():
            if isinstance(items, list):
                for it in items:
                    if isinstance(it, dict) and it.get("uniqueId") is not None:
                        all_items[int(it["uniqueId"])] = it

        selected_id = nego.get("currentNegotiatedItemId")

        for spec, res in zip(action_specs, results):
            if not res.get("ok"):
                continue
            act = spec.get("action")
            if act == "select_item":
                params = spec.get("params") or {}
                if params.get("uniqueId") is not None:
                    selected_id = int(params["uniqueId"])
            elif act == "buy_item" and selected_id is not None:
                uid = int(selected_id)
                it = all_items.get(uid) or {}
                off = offers.get(uid) or {}
                price = float(off.get("finalOfferValue") or it.get("negotiatedValue") or it.get("unitValue") or 0)
                self.memory.record_trade(
                    "buy",
                    identifier=str(it.get("identifier") or it.get("name") or f"item_{uid}"),
                    name=str(it.get("name") or f"#{uid}"),
                    price=price,
                    unique_id=uid,
                    day_index=day_index,
                )
            elif act == "buy_all":
                for uid, off in offers.items():
                    it = all_items.get(uid)
                    if it and not it.get("isOwned"):
                        price = float(off.get("finalOfferValue") or it.get("unitValue") or 0)
                        self.memory.record_trade(
                            "buy",
                            identifier=str(it.get("identifier") or it.get("name") or f"item_{uid}"),
                            name=str(it.get("name") or f"#{uid}"),
                            price=price,
                            unique_id=uid,
                            day_index=day_index,
                        )
            elif act == "sell_item" and selected_id is not None:
                uid = int(selected_id)
                it = all_items.get(uid) or {}
                off = offers.get(uid) or {}
                price = float(off.get("finalOfferValue") or it.get("negotiatedValue") or it.get("unitValue") or 0)
                self.memory.record_trade(
                    "sell",
                    identifier=str(it.get("identifier") or it.get("name") or f"item_{uid}"),
                    name=str(it.get("name") or f"#{uid}"),
                    price=price,
                    unique_id=uid,
                    day_index=day_index,
                )
            elif act == "sell_all":
                for uid, off in offers.items():
                    it = all_items.get(uid)
                    if it and it.get("isOwned") and not off.get("notBuyingReason"):
                        price = float(off.get("finalOfferValue") or 0)
                        if price > 0:
                            self.memory.record_trade(
                                "sell",
                                identifier=str(it.get("identifier") or it.get("name") or f"item_{uid}"),
                                name=str(it.get("name") or f"#{uid}"),
                                price=price,
                                unique_id=uid,
                                day_index=day_index,
                            )

    def _detect_hybrid_strategy_window(self, state: dict[str, Any]) -> str | None:
        """Grant the LLM one dedicated Morning Prep and one Night Strategy window per day in hybrid mode."""
        if state.get("scene") != "store":
            return None
        store = state.get("store") or {}
        ui = store.get("uiStates") or {}
        active_modals = set(state.get("activeModals") or [])
        dialogue = state.get("dialogue") or {}
        if (
            dialogue.get("isActive")
            or ui.get("startOfDayOpen")
            or ui.get("endOfDayOpen")
            or (active_modals & {"start_of_day", "end_of_day", "tutorial", "escape_menu", "run_summary"})
        ):
            return None

        day_idx, _ = _extract_day_number(state)
        if day_idx <= 0:
            return None

        store_state = str(store.get("storeState") or "").upper()
        if store_state == "MORNING" and self._morning_llm_done_day != day_idx:
            self._morning_llm_done_day = day_idx
            return (
                "MORNING_PREP：每日一次清晨自由规划窗口（开门前）。"
                "可自由部署暗灯/机器/走私舱、开箱子、补展示柜、查机会清单或更新 build_plan；准备就绪时执行 open_shutter。"
            )
        if store_state == "CLOSED" and self._night_llm_done_day != day_idx:
            self._night_llm_done_day = day_idx
            return (
                "NIGHT_STRATEGY：每日一次夜间自由规划窗口（打烊后、入睡前）。"
                "可自由购买 Wild 升级、操作机器/交易所/小卖部/夜间外出、开关夜间保洁与保险，并更新 build_plan；准备结束当天时执行 sleep。"
            )
        return None

    def _choose_decision(self, state: dict[str, Any], wd_status: Any) -> Decision:
        if self.effective_mode == "rule":
            return self.rule_policy.decide(state, self.memory, wd_status)

        strategy_window: str | None = None
        if self.effective_mode == "hybrid":
            strategy_window = self._detect_hybrid_strategy_window(state)
            if strategy_window is None:
                fast = self.hybrid_fast.decide_if_trivial(state, wd_status)
                if fast is not None:
                    return fast

        # LLM decision (in hybrid strategy window / non-trivial or full llm mode)
        if wd_status.is_stuck and wd_status.fallback_decision is not None and wd_status.same_state_count >= self.config.stuck_threshold + 2:
            return wd_status.fallback_decision

        assert self.llm_policy is not None
        pause_enabled = self.config.pause_on_think and not self.config.dry_run
        with self.bridge.pause_while_thinking(enabled=pause_enabled, resume_speed=self._speed):
            return self.llm_policy.decide(
                state,
                self.memory,
                wd_status,
                drained_texts=list(self._last_drained_texts) if self._last_drained_texts else None,
                strategy_window=strategy_window,
            )

    def run(self) -> RunStats:
        stats = RunStats()
        seen_days: set[int] = set()
        last_action_name: str | None = None
        last_action_params: dict[str, Any] | None = None
        last_ok: bool | None = None

        health = self._wait_until_bridge_ready()
        if not health.get("ok"):
            stats.errors += 1
            stats.stopped_reason = f"bridge_unreachable: {health.get('error')}"
            self._log(f"[错误] 无法连接到游戏桥接：{health.get('error')}")
            return stats

        model_info = f" | 模型: {self.llm_policy.model}" if self.llm_policy else ""
        self._log(
            f"[启动] 深空当铺全自动 AI 掌柜上线 | 模式: {self.effective_mode}{model_info} | "
            f"速度: {self._speed}x | 游戏版本: {health.get('gameVersion', '?')}"
        )
        if self.memory.log_path:
            self._log(f"[日志] 回放记录写入: {self.memory.log_path}")

        try:
            if not self.config.dry_run and abs(self._speed - 1.0) > 1e-3:
                self.bridge.set_time_scale(self._speed)

            while True:
                if self.config.max_steps > 0 and stats.steps >= self.config.max_steps:
                    stats.stopped_reason = "max_steps_reached"
                    break

                state = self.bridge.get_state(inventories=True, dialogue=True, extended=True)
                if not state.get("ok"):
                    stats.errors += 1
                    self._log(f"[错误] 读取游戏状态失败：{state.get('error')}")
                    if stats.errors >= 5:
                        stats.stopped_reason = "too_many_state_errors"
                        break
                    if self.config.step_delay > 0:
                        time.sleep(self.config.step_delay)
                    continue

                self.memory.observe_state(state)

                day_index, _ = _extract_day_number(state)
                if day_index > 0:
                    seen_days.add(day_index)
                    stats.days_seen = len(seen_days)
                    if self.config.max_days > 0 and len(seen_days) > self.config.max_days:
                        stats.stopped_reason = "max_days_reached"
                        self._log(f"[完成] 已达到设定天数上限（{self.config.max_days} 天），自动停止。")
                        break

                wd_status = self.watchdog.observe(
                    state,
                    last_action=last_action_name,
                    last_params=last_action_params,
                    last_ok=last_ok,
                )

                try:
                    decision = self._choose_decision(state, wd_status)
                except Exception as exc:
                    stats.errors += 1
                    self._log(f"[警告] LLM 决策异常（{exc}），回退到规则策略兜底")
                    decision = self.rule_policy.decide(state, self.memory, wd_status)

                if decision.source == "llm":
                    stats.llm_calls += 1
                elif decision.source == "watchdog":
                    stats.watchdog_recoveries += 1
                else:
                    stats.rule_calls += 1

                if decision.build_plan:
                    self.memory.set_build_plan(decision.build_plan)

                action_payloads = [a.to_payload() for a in decision.actions]
                action_text = " -> ".join(a.short_str() for a in decision.actions)

                if self.config.dry_run:
                    results = [{"ok": True, "message": "dry-run"} for _ in action_payloads]
                    drained_texts: list[str] = []
                else:
                    batch_res = self.bridge.execute_actions(
                        action_payloads,
                        stop_on_error=True,
                        drain_dialogue=True,
                    )
                    results = batch_res.get("results") or [batch_res]
                    drained_texts = list(batch_res.get("drainedTexts") or [])
                    if drained_texts:
                        self._last_drained_texts = drained_texts[-12:]
                    else:
                        self._last_drained_texts = []
                    stats.actions_executed += len(results)
                    self._record_trades_from_result(state, action_payloads, results)

                all_ok = all(bool(r.get("ok")) for r in results)
                last_ok = all_ok
                if decision.actions:
                    last_action_name = decision.actions[-1].action
                    last_action_params = decision.actions[-1].params

                res_summary = "; ".join(
                    ("OK" if r.get("ok") else "ERR")
                    + (f"({r.get('message') or r.get('error')})" if (r.get("message") or r.get("error")) else "")
                    for r in results
                )

                prefix = self._format_prefix(state)
                self._log(
                    f"{prefix} -> [{decision.source}] {decision.thought or '(无思考)'} "
                    f"-> 执行: {action_text} -> {res_summary}"
                )

                stats.steps += 1
                self.memory.record_tick(
                    step=stats.steps,
                    state=state,
                    source=decision.source,
                    thought=decision.thought,
                    plan_note=decision.plan_note,
                    actions=action_payloads,
                    results=results,
                    state_hash=wd_status.state_hash,
                )

                if self.config.step_delay > 0:
                    time.sleep(self.config.step_delay)

        except KeyboardInterrupt:
            stats.stopped_reason = "keyboard_interrupt"
            self._log("\n[停止] 收到 Ctrl+C，正在恢复游戏时间流速并保存记忆...")
        finally:
            if not self.config.dry_run:
                try:
                    self.bridge.set_time_scale(1.0)
                except Exception:
                    pass
            if self._owns_llm and self.llm_policy is not None:
                self.llm_policy.close()
            if self._owns_memory:
                self.memory.close()
            if self._owns_bridge:
                self.bridge.close()

        self._log(
            f"[汇总] 结束原因={stats.stopped_reason or 'completed'} | "
            f"步数={stats.steps} | 天数={stats.days_seen} | "
            f"LLM={stats.llm_calls} | 规则={stats.rule_calls} | 恢复={stats.watchdog_recoveries}"
        )
        return stats


def build_arg_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="probably-stolen-auto",
        description="深空当铺（Probably Stolen）全自动 AI 掌柜",
    )
    parser.add_argument(
        "--mode",
        choices=("auto", "hybrid", "llm", "rule"),
        default="auto",
        help="运行模式：auto(有API Key自动选hybrid否则rule) / hybrid(机械步规则+决策LLM) / llm(全步LLM) / rule(零成本纯规则)",
    )
    parser.add_argument(
        "--bridge-url",
        default=os.environ.get("PROBABLY_STOLEN_BRIDGE_URL", DEFAULT_BRIDGE_URL),
        help=f"游戏内 HTTP 桥接地址（默认 {DEFAULT_BRIDGE_URL}）",
    )
    parser.add_argument(
        "--base-url",
        default=None,
        help="OpenAI 兼容接口 Base URL（例如 https://api.deepseek.com/v1 或 http://127.0.0.1:11434/v1）",
    )
    parser.add_argument(
        "--model",
        default=None,
        help="LLM 模型名称（例如 deepseek-chat / gpt-4o-mini / gemini-2.5-flash / qwen2.5:14b）",
    )
    parser.add_argument(
        "--api-key",
        default=None,
        help="LLM API Key（默认读取 LLM_API_KEY / OPENAI_API_KEY / DEEPSEEK_API_KEY 等环境变量）",
    )
    parser.add_argument(
        "--speed",
        type=float,
        default=1.0,
        help="游戏倍速 Time.timeScale（0.1~8.0，默认 1.0）",
    )
    parser.add_argument(
        "--pause-on-think",
        action=argparse.BooleanOptionalAction,
        default=True,
        help="LLM 思考时是否自动将 Time.timeScale 设为 0 暂停游戏（默认开启，可用 --no-pause-on-think 关闭）",
    )
    parser.add_argument(
        "--max-steps",
        type=int,
        default=0,
        help="最大执行步数（0 表示不限制）",
    )
    parser.add_argument(
        "--max-days",
        type=int,
        default=0,
        help="最大游玩天数（0 表示不限制）",
    )
    parser.add_argument(
        "--step-delay",
        type=float,
        default=0.15,
        help="每步之间的轮询等待秒数（默认 0.15）",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="演练模式：只打印思考与计划动作，不向游戏发送操作",
    )
    parser.add_argument(
        "--db-path",
        default=str(Path(__file__).resolve().parent / "data" / "run_memory.db"),
        help="SQLite 长期记忆数据库路径",
    )
    parser.add_argument(
        "--log-dir",
        default=str(Path(__file__).resolve().parent / "logs"),
        help="JSONL 回放日志输出目录",
    )
    parser.add_argument(
        "--wait-for-bridge",
        type=float,
        default=0.0,
        help="启动时等待游戏桥接上线的最大秒数（默认 0 立即检查）",
    )
    return parser


def main(argv: Sequence[str] | None = None) -> int:
    _configure_utf8_stdio()
    parser = build_arg_parser()
    args = parser.parse_args(argv)
    config = RunnerConfig(
        mode=args.mode,
        bridge_url=args.bridge_url,
        base_url=args.base_url,
        model=args.model,
        api_key=args.api_key,
        speed=args.speed,
        pause_on_think=args.pause_on_think,
        max_steps=args.max_steps,
        max_days=args.max_days,
        step_delay=args.step_delay,
        dry_run=args.dry_run,
        db_path=args.db_path,
        log_dir=args.log_dir,
        wait_for_bridge=args.wait_for_bridge,
    )
    try:
        runner = AutoPlayerRunner(config)
        stats = runner.run()
        return 0 if not stats.stopped_reason.startswith("bridge_unreachable") else 1
    except ValueError as exc:
        print(f"[配置错误] {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())

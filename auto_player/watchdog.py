"""Anti-stuck watchdog that fingerprints game state and triggers safe escalating recoveries."""

from __future__ import annotations

import hashlib
import json
from typing import Any

from .models import Decision, WatchdogStatus


def _first_interactable_choice(dialogue: dict[str, Any]) -> int | None:
    choices = dialogue.get("choices") or []
    for ch in choices:
        if isinstance(ch, dict) and ch.get("interactable", True):
            idx = ch.get("index")
            if idx is not None:
                return int(idx)
    return None


def _has_owned_counter_items(state: dict[str, Any]) -> bool:
    invs = state.get("inventories") or {}
    for container in ("front_counter", "back_counter", "back_counter_extra"):
        for item in invs.get(container) or []:
            if isinstance(item, dict) and item.get("isOwned"):
                return True
    return False


def compute_state_hash(state: dict[str, Any]) -> str:
    """Compute a stable short SHA-1 fingerprint over meaningful game state fields."""
    scene = state.get("scene")
    store = state.get("store") or {}
    client = state.get("client") or {}
    nego = state.get("negotiation") or {}
    bargain = state.get("bargain") or {}
    dialogue = state.get("dialogue") or {}
    invs = state.get("inventories") or {}

    inv_summary: list[tuple[str, int, list[int]]] = []
    if isinstance(invs, dict):
        for name in sorted(invs.keys()):
            items = invs.get(name) or []
            if isinstance(items, list):
                ids = sorted(int(it.get("uniqueId", 0) or 0) for it in items if isinstance(it, dict))
                inv_summary.append((name, len(ids), ids))

    offers_summary = [
        (
            o.get("container"),
            o.get("uniqueId"),
            o.get("finalOfferValue"),
            o.get("notBuyingReason"),
        )
        for o in (nego.get("counterItemOffers") or [])
        if isinstance(o, dict)
    ]

    choices_summary = [
        (c.get("index"), c.get("text"), c.get("interactable"))
        for c in (dialogue.get("choices") or [])
        if isinstance(c, dict)
    ]

    extra: dict[str, Any] = {}
    for key in (
        "activeModals",
        "modals",
        "inspection",
        "security",
        "commissary",
        "loan",
        "exchange",
        "phone",
        "afterhour",
        "machines",
        "wildNetwork",
        "world",
        "requests",
        "vending",
        "appraisal",
        "opportunities",
    ):
        if key in state and state[key] is not None:
            extra[key] = state[key]

    fingerprint = {
        "scene": scene,
        "mainMenu": state.get("mainMenu"),
        "store": {
            "day": store.get("day"),
            "date": store.get("date"),
            "storeState": store.get("storeState"),
            "cash": store.get("cash"),
            "wildFavor": store.get("wildFavor"),
            "loanValue": store.get("loanValue"),
            "garbageLevel": store.get("garbageLevel"),
            "isVandalized": store.get("isVandalized"),
            "services": [
                (s.get("id"), s.get("isUsing"))
                for s in (store.get("services") or [])
                if isinstance(s, dict)
            ],
            "canStartDay": store.get("canStartDay"),
            "canEndDay": store.get("canEndDay"),
            "canNextClient": store.get("canNextClient"),
            "isClientPresent": store.get("isClientPresent"),
            "canDismissClient": store.get("canDismissClient"),
            "uiStates": store.get("uiStates"),
        },
        "client": {
            "displayName": client.get("displayName"),
            "identifier": client.get("identifier"),
            "isBuying": client.get("isBuying"),
            "isSelling": client.get("isSelling"),
            "budget": client.get("budget"),
            "isBusinessComplete": client.get("isBusinessComplete"),
        }
        if isinstance(client, dict) and client
        else None,
        "negotiation": {
            "isOpen": nego.get("isOpen"),
            "currentNegotiatedItemId": nego.get("currentNegotiatedItemId"),
            "isTradeLocked": nego.get("isTradeLocked"),
            "canClientAfford": nego.get("canClientAfford"),
            "multiSellValue": nego.get("multiSellValue"),
            "stockPage": nego.get("stockPage"),
            "offers": offers_summary,
        },
        "bargain": {
            "isOpen": bargain.get("isOpen"),
            "discountOffered": bargain.get("discountOffered"),
            "markupOffered": bargain.get("markupOffered"),
            "blackmailOffered": bargain.get("blackmailOffered"),
            "buyingMarkupOffered": bargain.get("buyingMarkupOffered"),
            "buyingDiscountOffered": bargain.get("buyingDiscountOffered"),
            "threatenOffered": bargain.get("threatenOffered"),
        },
        "dialogue": {
            "isActive": dialogue.get("isActive"),
            "isWaitingForAdvance": dialogue.get("isWaitingForAdvance"),
            "isChoice": dialogue.get("isChoice"),
            "plainText": dialogue.get("plainText"),
            "clientText": dialogue.get("clientText"),
            "choices": choices_summary,
        },
        "inventories": inv_summary,
        "extra": extra,
    }

    raw = json.dumps(fingerprint, sort_keys=True, ensure_ascii=False, default=str)
    return hashlib.sha1(raw.encode("utf-8")).hexdigest()[:12]


class StuckWatchdog:
    """Detects stagnant states or repeated failures and proposes escalating safe recoveries."""

    def __init__(self, *, stuck_threshold: int = 5, fail_threshold: int = 3) -> None:
        self.stuck_threshold = max(2, int(stuck_threshold))
        self.fail_threshold = max(2, int(fail_threshold))
        self._last_hash: str | None = None
        self._same_state_count: int = 0
        self._consecutive_failures: int = 0
        self._last_action_sig: str | None = None
        self._repeated_action_count: int = 0
        self._recovery_attempt: int = 0

    def reset(self) -> None:
        self._last_hash = None
        self._same_state_count = 0
        self._consecutive_failures = 0
        self._last_action_sig = None
        self._repeated_action_count = 0
        self._recovery_attempt = 0

    def observe(
        self,
        state: dict[str, Any],
        *,
        last_action: str | None = None,
        last_params: dict[str, Any] | None = None,
        last_ok: bool | None = None,
    ) -> WatchdogStatus:
        state_hash = compute_state_hash(state)

        if state_hash == self._last_hash:
            self._same_state_count += 1
        else:
            self._last_hash = state_hash
            self._same_state_count = 1
            self._recovery_attempt = 0

        if last_ok is False:
            self._consecutive_failures += 1
        elif last_ok is True:
            self._consecutive_failures = 0

        if last_action:
            sig = f"{last_action}:{json.dumps(last_params or {}, sort_keys=True, default=str)}"
            if sig == self._last_action_sig:
                self._repeated_action_count += 1
            else:
                self._last_action_sig = sig
                self._repeated_action_count = 1

        is_stuck = (
            self._same_state_count >= self.stuck_threshold
            or self._consecutive_failures >= self.fail_threshold
            or self._repeated_action_count >= self.stuck_threshold
        )

        hint = ""
        fallback: Decision | None = None

        if is_stuck:
            hint = (
                f"检测到可能卡住（同状态连续 {self._same_state_count} 步，"
                f"连续失败 {self._consecutive_failures} 次，重复动作 {self._repeated_action_count} 次）。"
                "请勿重复无效动作，优先关闭活跃弹窗/推进对话、收回柜台己方物品、送走顾客或睡觉进入下一天。"
            )
            fallback = self._build_fallback(state)
            self._recovery_attempt += 1
        elif self._same_state_count >= max(2, self.stuck_threshold - 2):
            hint = f"提示：状态已连续 {self._same_state_count} 步无明显变化，注意更换策略避免死循环。"
        elif self._consecutive_failures >= 1:
            hint = f"提示：上一步动作执行失败（连续失败 {self._consecutive_failures} 次），请检查前置条件后选择其他合法动作。"

        return WatchdogStatus(
            state_hash=state_hash,
            same_state_count=self._same_state_count,
            consecutive_failures=self._consecutive_failures,
            repeated_action_count=self._repeated_action_count,
            is_stuck=is_stuck,
            hint=hint,
            fallback_decision=fallback,
        )

    def _build_fallback(self, state: dict[str, Any]) -> Decision | None:
        scene = state.get("scene")
        if scene == "main_menu":
            menu = state.get("mainMenu") or {}
            if menu.get("hasPreviousSave"):
                return Decision.single(
                    "continue_game",
                    thought="看门狗恢复：主菜单停滞，尝试继续存档",
                    source="watchdog",
                )
            return None

        store = state.get("store") or {}
        ui = store.get("uiStates") or {}
        dialogue = state.get("dialogue") or {}
        active_modals = set(state.get("activeModals") or [])
        modals = state.get("modals") or {}
        phone = state.get("phone") or {}
        afterhour = state.get("afterhour") or {}
        avail = set(state.get("availableActions") or [])
        candidates: list[Decision] = []

        # 1. High-priority anti-softlock modals (v0.2.0)
        if "game_over" in active_modals:
            can_cont = bool((modals.get("game_over") or {}).get("canContinue"))
            if can_cont:
                candidates.append(
                    Decision.single("game_over_continue", thought="看门狗恢复：GameOver 界面继续游玩", source="watchdog")
                )
            candidates.append(
                Decision.single("game_over_main_menu", thought="看门狗恢复：GameOver 返回主菜单", source="watchdog")
            )
        if "tutorial" in active_modals:
            candidates.append(
                Decision.single("dismiss_tutorials", thought="看门狗恢复：关闭卡住的教程提示", source="watchdog")
            )
        if "news" in active_modals:
            candidates.append(Decision.single("close_news", thought="看门狗恢复：关闭新闻弹窗", source="watchdog"))
        if "escape_menu" in active_modals:
            candidates.append(
                Decision.single("close_escape_menu", thought="看门狗恢复：关闭 ESC 菜单", source="watchdog")
            )
        if "run_summary" in active_modals:
            candidates.append(
                Decision.single("close_run_summary", thought="看门狗恢复：关闭结算摘要窗口", source="watchdog")
            )
        if "close_shutter_confirm" in active_modals:
            candidates.append(
                Decision.single(
                    "confirm_close_shutter",
                    {"confirm": self._recovery_attempt % 2 == 0},
                    thought="看门狗恢复：处理关门确认弹窗",
                    source="watchdog",
                )
            )
        if "go_outside_confirm" in active_modals:
            candidates.append(
                Decision.single(
                    "go_outside",
                    {"confirm": False},
                    thought="看门狗恢复：取消外出确认弹窗",
                    source="watchdog",
                )
            )
        if "generic_confirm" in active_modals:
            candidates.append(
                Decision.single(
                    "generic_confirm",
                    {"confirm": self._recovery_attempt % 2 == 1},
                    thought="看门狗恢复：处理通用确认弹窗",
                    source="watchdog",
                )
            )
        if "response_window" in active_modals:
            choices = (modals.get("response_window") or {}).get("choices") or []
            if choices:
                candidates.append(
                    Decision.single(
                        "select_response_choice",
                        {"index": int(choices[0].get("index", 0))},
                        thought="看门狗恢复：选择响应窗口首个选项",
                        source="watchdog",
                    )
                )
            candidates.append(
                Decision.single("close_response_window", thought="看门狗恢复：关闭响应窗口", source="watchdog")
            )
        if "phone_dialogue" in active_modals:
            pdlg = phone.get("dialogue") or {}
            if pdlg.get("isChoice"):
                idx = _first_interactable_choice(pdlg)
                if idx is not None:
                    candidates.append(
                        Decision.single(
                            "select_phone_choice",
                            {"index": idx},
                            thought=f"看门狗恢复：选择电话对话选项 {idx}",
                            source="watchdog",
                        )
                    )
            candidates.append(
                Decision.single("advance_phone_dialogue", thought="看门狗恢复：推进电话对话", source="watchdog")
            )
            candidates.append(
                Decision.single("phone_hangup", thought="看门狗恢复：挂断卡住的电话", source="watchdog")
            )

        # Specialist panels that can block progression
        blocking_panels = active_modals & {
            "game_options",
            "wild_network",
            "transit",
            "inspection",
            "water_scanner",
            "chem_scanner",
            "plant_analyser",
            "chem_finisher",
            "labeler",
            "labeler_blue",
            "scratcher",
            "pc",
            "notebook",
            "record",
            "recorder",
            "calendar",
            "commissary",
            "loan_panel",
            "exchange",
            "phone",
            "map",
        }
        if blocking_panels:
            candidates.append(
                Decision.single(
                    "dismiss_modal",
                    {"modal": "auto", "confirm": False},
                    thought=f"看门狗恢复：自动关闭阻塞面板 {sorted(blocking_panels)}",
                    source="watchdog",
                )
            )

        # 2. Built-in day / confirm panels
        if ui.get("startOfDayOpen") or "start_of_day" in active_modals:
            candidates.append(
                Decision.single("start_day", thought="看门狗恢复：确认开始新的一天", source="watchdog")
            )
        if ui.get("endOfDayOpen") or "end_of_day" in active_modals:
            candidates.append(
                Decision.single("end_day", thought="看门狗恢复：确认结束当天", source="watchdog")
            )
        if ui.get("confirmPanelOpen") or "confirm_panel" in active_modals:
            if self._recovery_attempt % 2 == 0:
                candidates.append(
                    Decision.single("confirm_no", thought="看门狗恢复：关闭确认框（取消）", source="watchdog")
                )
                candidates.append(
                    Decision.single("confirm_yes", thought="看门狗恢复：关闭确认框（确认）", source="watchdog")
                )
            else:
                candidates.append(
                    Decision.single("confirm_yes", thought="看门狗恢复：关闭确认框（确认）", source="watchdog")
                )
                candidates.append(
                    Decision.single("confirm_no", thought="看门狗恢复：关闭确认框（取消）", source="watchdog")
                )

        # 3. Store dialogue active
        if dialogue.get("isActive"):
            if dialogue.get("isChoice"):
                idx = _first_interactable_choice(dialogue)
                if idx is not None:
                    candidates.append(
                        Decision.single(
                            "select_choice",
                            {"index": idx},
                            thought=f"看门狗恢复：对话选择卡住，选首个可用选项 {idx}",
                            source="watchdog",
                        )
                    )
            candidates.append(
                Decision.single(
                    "advance_dialogue",
                    thought="看门狗恢复：推进卡住的对话",
                    source="watchdog",
                )
            )

        # 4. Afterhour outside store
        if afterhour.get("isOutside"):
            sub = afterhour.get("subPanels") or {}
            if any(sub.values()):
                candidates.append(
                    Decision.single(
                        "afterhour_leave_panel",
                        {"panel": "all"},
                        thought="看门狗恢复：离开夜间子界面",
                        source="watchdog",
                    )
                )
            candidates.append(
                Decision.single(
                    "map_return",
                    {"immediate": True},
                    thought="看门狗恢复：夜间外出卡住，立即返回店铺",
                    source="watchdog",
                )
            )

        # 5. Return owned items left on counter
        if _has_owned_counter_items(state):
            candidates.append(
                Decision.single(
                    "transfer_owned_to_storage",
                    thought="看门狗恢复：收回柜台己方物品到仓库",
                    source="watchdog",
                )
            )

        # 6. Dismiss stuck client
        if store.get("isClientPresent") and store.get("canDismissClient", True):
            candidates.append(
                Decision.single(
                    "dismiss_client",
                    {"callNext": True},
                    thought="看门狗恢复：送走卡住的当前顾客",
                    source="watchdog",
                )
            )

        # 7. Store phase transitions
        store_state = str(store.get("storeState") or "").upper()
        if store_state == "OPEN":
            if store.get("canNextClient"):
                candidates.append(
                    Decision.single(
                        "call_next_client",
                        thought="看门狗恢复：呼叫下一位顾客",
                        source="watchdog",
                    )
                )
            else:
                candidates.append(
                    Decision.single(
                        "close_shutter",
                        thought="看门狗恢复：已无待客，尝试关门打烊",
                        source="watchdog",
                    )
                )
        elif store_state == "MORNING":
            candidates.append(
                Decision.single(
                    "open_shutter",
                    thought="看门狗恢复：早晨阶段尝试开门营业",
                    source="watchdog",
                )
            )
        elif store_state == "CLOSED":
            if "open_shutter" in avail:
                candidates.append(
                    Decision.single("open_shutter", thought="看门狗恢复：尝试开门营业", source="watchdog")
                )
            else:
                candidates.append(
                    Decision.single(
                        "sleep",
                        {"confirm": True},
                        thought="看门狗恢复：夜间打烊阶段睡觉进入次日",
                        source="watchdog",
                    )
                )

        if active_modals:
            candidates.append(
                Decision.single("close_all_ui", thought="看门狗恢复：关闭全部商店 UI", source="watchdog")
            )

        if not candidates:
            return None
        return candidates[self._recovery_attempt % len(candidates)]

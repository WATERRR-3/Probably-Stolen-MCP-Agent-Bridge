"""Deterministic autopilot (rule mode) and mechanical fast-path (hybrid mode) for bridge v1.0.0."""

from __future__ import annotations

from typing import Any

from .memory import RunMemory
from .models import Decision, WatchdogStatus

_POSITIVE_CHOICE_KEYWORDS = (
    "deal",
    "accept",
    "agree",
    "buy",
    "sell",
    "trade",
    "look",
    "show",
    "yes",
    "sure",
    "okay",
    "ok",
    "continue",
    "help",
    "take",
    "成交",
    "接受",
    "同意",
    "看看",
    "交易",
    "好的",
    "可以",
    "收下",
    "继续",
    "是的",
)

_NEGATIVE_CHOICE_KEYWORDS = (
    "refuse",
    "reject",
    "leave",
    "kick",
    "never",
    "no thanks",
    "get out",
    "拒绝",
    "离开",
    "滚",
    "不要",
    "算了",
    "赶走",
)

_SAFE_CONFIRM_KEYWORDS = (
    "close",
    "shutter",
    "end",
    "day",
    "sleep",
    "continue",
    "关门",
    "打烊",
    "结束",
    "睡觉",
    "确认",
    "继续",
)

_SMUGGLER_BAY_IDS = {"smuggler_bay", "smuggler_bay_mod", "smuggler_bay_mini"}

_WILD_ROI_ORDER = (
    "SHOWCASE_I",
    "BUY_REFERAL",
    "UNDERGROUND_EXCHANGE_ACCESS",
    "POWER_HIJACK",
    "RENOVATION1",
    "INSPECTION_INFORMANT",
    "WILD_FIXER",
    "SHOWCASE_II",
    "RENOVATION2",
    "SELL_REFERAL",
)

_CLEANING_SERVICE_IDS = {"JANITORIAL_SERVICE", "CLEANING_SERVICE"}


def _counter_items(state: dict[str, Any], *, owned: bool) -> list[dict[str, Any]]:
    invs = state.get("inventories") or {}
    out: list[dict[str, Any]] = []
    for container in ("front_counter", "back_counter", "back_counter_extra"):
        for item in invs.get(container) or []:
            if isinstance(item, dict) and bool(item.get("isOwned")) == owned:
                out.append(item)
    return out


def _offers_by_id(state: dict[str, Any]) -> dict[int, dict[str, Any]]:
    nego = state.get("negotiation") or {}
    out: dict[int, dict[str, Any]] = {}
    for offer in nego.get("counterItemOffers") or []:
        if isinstance(offer, dict) and offer.get("uniqueId") is not None:
            out[int(offer["uniqueId"])] = offer
    return out


def _estimate_item_value(item: dict[str, Any], memory: RunMemory | None) -> float:
    # Prefer v1.0 trueValue (GetCurrentValue(useFake=False)) when available to avoid hidden-flaw traps
    true_val = item.get("trueValue")
    if isinstance(true_val, (int, float)) and float(true_val) > 0:
        est = float(true_val)
    else:
        base = float(item.get("unitValue") or item.get("unitBaseValue") or 0)
        unit_count = max(1, int(item.get("unitCount") or 1))
        est = base * unit_count

        features = item.get("features") or []
        neg_penalty = 0.0
        for feat in features:
            if not isinstance(feat, dict):
                continue
            is_known = feat.get("isExposed") or feat.get("isDiscovered") or feat.get("discovered")
            if is_known:
                mod = float(feat.get("currentValueMod") or feat.get("valueMod") or 0)
                if mod < 0:
                    neg_penalty += abs(mod)
        if neg_penalty > 0 and est > 0:
            est = max(1.0, est * max(0.5, 1.0 - min(0.4, neg_penalty * 0.25)))

    if memory is not None:
        ident = str(item.get("identifier") or "")
        if ident:
            stat = memory.get_item_stat(ident)
            if stat and int(stat.get("times_sold", 0)) > 0 and float(stat.get("avg_sell_price", 0)) > 0:
                learned = float(stat["avg_sell_price"])
                est = est * 0.5 + learned * 0.5 if est > 0 else learned
    return est


def _item_cost_basis(item: dict[str, Any], memory: RunMemory | None) -> float:
    bought = float(item.get("boughtPrice") or 0)
    if bought > 0:
        return bought
    if memory is not None and item.get("uniqueId") is not None:
        recorded = memory.get_cost_basis(int(item["uniqueId"]))
        if recorded and recorded > 0:
            return recorded
    return 0.0


def _pick_bargain_percent(
    bargain: dict[str, Any],
    kind: str,
    *,
    min_success: float = 0.70,
    max_leave: float = 0.15,
) -> int | None:
    chances = (bargain.get("chances") or {}).get(kind)
    if not isinstance(chances, list):
        return None
    best_pct: int | None = None
    for entry in chances:
        if not isinstance(entry, dict):
            continue
        pct = int(entry.get("percent", 0) or 0)
        succ = float(entry.get("successChance", 0) or 0)
        leave = float(entry.get("leaveChance", 1) or 1)
        if succ > 1.0 or leave > 1.0:
            succ = succ / 100.0
            leave = leave / 100.0
        if pct > 0 and succ >= min_success and leave <= max_leave:
            if best_pct is None or pct > best_pct:
                best_pct = pct
    return best_pct


def _score_dialogue_choice(text: str) -> int:
    lower = (text or "").strip().lower()
    score = 0
    for kw in _POSITIVE_CHOICE_KEYWORDS:
        if kw in lower:
            score += 3
    for kw in _NEGATIVE_CHOICE_KEYWORDS:
        if kw in lower:
            score -= 3
    return score


def _select_best_choice(dialogue: dict[str, Any]) -> tuple[int, str] | None:
    choices = dialogue.get("choices") or []
    best: tuple[int, int, str] | None = None
    best_idx: int | None = None
    for ch in choices:
        if not isinstance(ch, dict) or not ch.get("interactable", True):
            continue
        idx = ch.get("index")
        if idx is None:
            continue
        text = str(ch.get("text") or "")
        score = _score_dialogue_choice(text)
        key = (score, -int(idx), text)
        if best is None or key > best:
            best = key
            best_idx = int(idx)
    if best_idx is None or best is None:
        return None
    return best_idx, best[2]


def _is_contraband_item(item: dict[str, Any]) -> bool:
    if item.get("isContraband"):
        return True
    tags = {str(t).upper() for t in (item.get("itemTypes") or [])}
    return "CONTRABAND" in tags


def _is_service_gun(item: dict[str, Any]) -> bool:
    tags = {str(t).upper() for t in (item.get("itemTypes") or [])}
    return "SERVICE_GUN_TAG" in tags or bool(item.get("isServiceGun"))


def _compute_rent_reserve(store: dict[str, Any]) -> float:
    rent = float(store.get("rentValue") or 0) + float(store.get("temporaryRent") or 0)
    days_left = int(store.get("dayUntilRent") or 99)
    if days_left <= 2:
        reserve = rent
    elif days_left <= 4:
        reserve = rent * 0.5
    else:
        reserve = 0.0

    # Reserve for Day 24 business permit starting Day 19 if not yet bought
    day_num = int(store.get("day") or (store.get("date") or {}).get("day") or 0)
    if day_num >= 19 and not store.get("hasBusinessPermit", True):
        permit_price = float(store.get("businessPermitPrice") or 0)
        if permit_price > 0:
            reserve = max(reserve, permit_price if day_num >= 22 else permit_price * 0.5)
    return reserve


class RulePolicy:
    """Zero-API-key deterministic autopilot implementing the v1.0 6-Phase Daily SOP."""

    def __init__(self) -> None:
        self._client_key: str | None = None
        self._skipped_buy_ids: set[int] = set()
        self._skipped_sell_ids: set[int] = set()
        self._confronted_item_ids: set[int] = set()
        self._inspected_counter_client_key: str | None = None
        self._attempted_hide_ids: set[int] = set()
        self._attempted_showcase_day: int | None = None
        self._attempted_wild_ids: set[str] = set()

    def _sync_client_tracking(self, client: dict[str, Any] | None) -> None:
        if not isinstance(client, dict) or not client:
            self._client_key = None
            self._skipped_buy_ids.clear()
            self._skipped_sell_ids.clear()
            self._confronted_item_ids.clear()
            return
        key = f"{client.get('identifier')}|{client.get('displayName')}|{client.get('isBuying')}|{client.get('isSelling')}"
        if key != self._client_key:
            self._client_key = key
            self._skipped_buy_ids.clear()
            self._skipped_sell_ids.clear()
            self._confronted_item_ids.clear()

    def _maybe_adjust_nightly_services(self, store: dict[str, Any]) -> Decision | None:
        """Auto-enable Cleaning & Insurance when affordable, or trim optional services if broke."""
        services = store.get("services")
        if not isinstance(services, list) or not services:
            return None

        cash = float(store.get("cash") or 0)
        garbage = int(store.get("garbageLevel") or 0)
        vandalized = bool(store.get("isVandalized"))
        active_cost = sum(
            float(s.get("cost") or 0)
            for s in services
            if isinstance(s, dict) and s.get("unlocked") and s.get("isUsing")
        )

        # 1. If we cannot afford active services, disable optional ones so end_day isn't locked!
        if active_cost > cash:
            disable_order = ("SELL_REFERAL", "BUY_REFERAL", "CRIMINEL_NETWORK", "INSURANCE_SERVICE", "JANITORIAL_SERVICE", "CLEANING_SERVICE")
            by_id = {str(s.get("id")): s for s in services if isinstance(s, dict)}
            for sid in disable_order:
                s = by_id.get(sid)
                if s and s.get("unlocked") and s.get("isUsing") and not s.get("isMandatory"):
                    return Decision.single(
                        "set_nightly_service",
                        {"id": sid, "enabled": False},
                        thought=f"现金 {cash:.0f} 不足以支付夜间服务总额 {active_cost:.0f}，暂时关闭 {sid}",
                        source="rule",
                    )

        # 2. Ensure Cleaning (JANITORIAL_SERVICE / CLEANING_SERVICE) is ON when unlocked & needed/affordable
        for s in services:
            if not isinstance(s, dict):
                continue
            sid = str(s.get("id") or "")
            if sid in _CLEANING_SERVICE_IDS:
                cost = float(s.get("cost") or 0)
                if (
                    s.get("unlocked")
                    and not s.get("isUsing")
                    and not s.get("isMandatory")
                    and not s.get("onCooldown")
                    and (garbage >= 2 or vandalized or cash >= active_cost + cost + 15)
                    and cash >= active_cost + cost
                ):
                    return Decision.single(
                        "set_nightly_service",
                        {"id": sid, "enabled": True},
                        thought=f"开启夜间保洁 {sid}（费用 {cost:.0f}，垃圾={garbage}，涂鸦={vandalized}）",
                        source="rule",
                    )

        # 3. Ensure Insurance is ON when unlocked & affordable
        for s in services:
            if not isinstance(s, dict):
                continue
            sid = str(s.get("id") or "")
            if sid == "INSURANCE_SERVICE":
                cost = float(s.get("cost") or 0)
                if (
                    s.get("unlocked")
                    and not s.get("isUsing")
                    and not s.get("isMandatory")
                    and not s.get("onCooldown")
                    and cash >= active_cost + cost + 10
                ):
                    return Decision.single(
                        "set_nightly_service",
                        {"id": sid, "enabled": True},
                        thought=f"开启夜间保险 INSURANCE_SERVICE（费用 {cost:.0f}，避免盗窃并返还 Favor）",
                        source="rule",
                    )

        return None

    def _maybe_buy_wild_upgrade(self, state: dict[str, Any], store: dict[str, Any]) -> Decision | None:
        wild = state.get("wildNetwork")
        if not isinstance(wild, dict):
            return None

        cash = float(store.get("cash") or 0)
        favor = float(store.get("wildFavor") or 0)
        reserve = _compute_rent_reserve(store)
        budget_for_wild = favor + max(0.0, cash - reserve)

        # Support C# v1.0 `affordableReady` ([{id, title, cost}]) AND full `upgrades` list
        candidates_by_id: dict[str, dict[str, Any]] = {}
        upgrades = wild.get("upgrades")
        if isinstance(upgrades, list):
            for u in upgrades:
                if isinstance(u, dict) and u.get("isReady") and not u.get("isUnlocked"):
                    candidates_by_id[str(u.get("id"))] = u

        affordable_ready = wild.get("affordableReady")
        if isinstance(affordable_ready, list):
            for u in affordable_ready:
                if isinstance(u, dict) and u.get("id"):
                    candidates_by_id.setdefault(str(u["id"]), u)

        if candidates_by_id:
            for uid in _WILD_ROI_ORDER:
                u = candidates_by_id.get(uid)
                if u is None or uid in self._attempted_wild_ids:
                    continue
                cost = float(u.get("cost") or 0)
                if cost <= budget_for_wild:
                    self._attempted_wild_ids.add(uid)
                    return Decision.single(
                        "buy_wild_upgrade",
                        {"id": uid},
                        thought=f"购买高回报荒野网络升级 {uid}（费用 {cost:.0f}，Favor={favor:.0f} + 现金={cash:.0f}）",
                        source="rule",
                    )
        return None

    def _maybe_prepare_morning_security_and_showcase(
        self,
        state: dict[str, Any],
        store: dict[str, Any],
    ) -> Decision | None:
        invs = state.get("inventories") or {}
        storage = invs.get("storage") or []
        showcase = invs.get("showcase") or []
        security = state.get("security") or {}
        showcase_meta = store.get("showcase") or {}

        # 1. Close hidden stash poster if left pulled open!
        if security.get("posterPulled") or store.get("posterPulled"):
            return Decision.single(
                "poster_toggle",
                {"pulled": False},
                thought="合上海报以隐藏墙后暗格，防止安检暴露",
                source="rule",
            )

        # 2. Remove any contraband from showcase immediately!
        for it in showcase:
            if isinstance(it, dict) and _is_contraband_item(it) and it.get("uniqueId") is not None:
                return Decision.single(
                    "move_item",
                    {"uniqueId": int(it["uniqueId"]), "target": "storage"},
                    thought=f"展示柜含违禁品「{it.get('name')}」，移回仓库避免触发即刻搜查",
                    source="rule",
                )

        # 3. Hide exposed contraband in storage into an owned smuggler_bay*!
        smuggler_bay = next(
            (
                it
                for it in storage
                if isinstance(it, dict) and str(it.get("identifier") or "") in _SMUGGLER_BAY_IDS
            ),
            None,
        )
        if smuggler_bay is not None and smuggler_bay.get("uniqueId") is not None:
            bay_uid = int(smuggler_bay["uniqueId"])
            for it in storage:
                if not isinstance(it, dict):
                    continue
                uid = int(it.get("uniqueId", 0) or 0)
                if (
                    uid > 0
                    and uid != bay_uid
                    and uid not in self._attempted_hide_ids
                    and _is_contraband_item(it)
                    and not it.get("isConcealed")
                ):
                    self._attempted_hide_ids.add(uid)
                    return Decision.single(
                        "move_item_nested",
                        {"itemId": uid, "targetContainerId": bay_uid, "subInvIndex": 0},
                        thought=f"开门前将违禁品「{it.get('name', uid)}」藏入走私舱 #{bay_uid}",
                        source="rule",
                    )

        # 4. Restock showcase if empty (prefer v1.1 macro auto_stock_showcase when available!)
        day_num = int(store.get("day") or (store.get("date") or {}).get("day") or 0)
        avail = set(state.get("availableActions") or [])
        opps_alerts = set(((state.get("opportunities") or {}).get("storeAlerts")) or [])
        needs_merch = (
            "showcase_empty" in opps_alerts
            or showcase_meta.get("hasMerchandise") is False
            or (len(showcase) == 0 and len(storage) > 0)
        )
        if needs_merch and self._attempted_showcase_day != day_num:
            safe_candidates = [
                it
                for it in storage
                if isinstance(it, dict)
                and it.get("isOwned")
                and int(it.get("uniqueId", 0) or 0) > 0
                and not _is_contraband_item(it)
                and not _is_service_gun(it)
                and str(it.get("identifier") or "") not in _SMUGGLER_BAY_IDS
            ]
            if safe_candidates:
                self._attempted_showcase_day = day_num
                if "auto_stock_showcase" in avail:
                    return Decision.single(
                        "auto_stock_showcase",
                        {"maxItems": 6, "includeBlackLamp": False},
                        thought="展示柜缺货，使用一键宏自动补齐高价值合法商品",
                        source="rule",
                    )
                best = max(safe_candidates, key=lambda x: float(x.get("unitValue") or 0))
                return Decision.single(
                    "move_item",
                    {"uniqueId": int(best["uniqueId"]), "target": "showcase"},
                    thought=f"展示柜缺货，上架高价值合法商品「{best.get('name')}」吸引客流",
                    source="rule",
                )

        return None

    def decide(
        self,
        state: dict[str, Any],
        memory: RunMemory | None = None,
        watchdog: WatchdogStatus | None = None,
    ) -> Decision:
        if watchdog is not None and watchdog.is_stuck and watchdog.fallback_decision is not None:
            return watchdog.fallback_decision

        scene = str(state.get("scene") or "other")
        if scene == "main_menu":
            menu = state.get("mainMenu") or {}
            if menu.get("hasPreviousSave"):
                return Decision.single(
                    "continue_game",
                    thought="主菜单检测到已有存档，继续游戏",
                    source="rule",
                )
            return Decision.single("continue_game", thought="尝试从主菜单进入游戏", source="rule")

        if scene != "store":
            return Decision.single("advance_dialogue", thought=f"当前场景 {scene}，尝试推进画面", source="rule")

        store = state.get("store") or {}
        ui = store.get("uiStates") or {}
        dialogue = state.get("dialogue") or {}
        client = state.get("client")
        nego = state.get("negotiation") or {}
        bargain = state.get("bargain") or {}
        active_modals = set(state.get("activeModals") or [])
        modals = state.get("modals") or {}
        inspection = state.get("inspection") or {}
        security = state.get("security") or {}
        phone = state.get("phone") or {}
        afterhour = state.get("afterhour") or {}
        avail = set(state.get("availableActions") or [])

        # 1. High-priority anti-softlock modals
        if "game_over" in active_modals:
            go_info = modals.get("game_over") or {}
            if go_info.get("canContinue"):
                return Decision.single("game_over_continue", thought="GameOver 允许继续，点击继续游玩", source="rule")
            return Decision.single("game_over_main_menu", thought="GameOver 返回主菜单", source="rule")

        if "run_summary" in active_modals:
            return Decision.single("close_run_summary", thought="关闭游玩总结弹窗", source="rule")

        if "escape_menu" in active_modals:
            return Decision.single("close_escape_menu", thought="关闭 ESC 暂停菜单", source="rule")

        if "game_options" in active_modals:
            return Decision.single(
                "dismiss_modal",
                {"modal": "game_options", "confirm": False},
                thought="关闭游戏设置界面",
                source="rule",
            )

        if "tutorial" in active_modals:
            return Decision.single("dismiss_tutorials", thought="自动关闭新手教程提示", source="rule")

        if "news" in active_modals:
            return Decision.single("close_news", thought="浏览完新闻，关闭新闻面板", source="rule")

        if "close_shutter_confirm" in active_modals:
            should_close = not store.get("canNextClient", False) and store.get("canEndDay", True)
            return Decision.single(
                "confirm_close_shutter",
                {"confirm": should_close},
                thought="确认拉下卷帘门结束当天" if should_close else "仍有顾客等待，取消关门",
                source="rule",
            )

        if "go_outside_confirm" in active_modals:
            return Decision.single(
                "go_outside",
                {"confirm": False},
                thought="规则模式不主动夜间外出，取消外出确认",
                source="rule",
            )

        if "generic_confirm" in active_modals:
            body = str((modals.get("generic_confirm") or {}).get("body") or "").lower()
            confirm = any(k in body for k in _SAFE_CONFIRM_KEYWORDS)
            return Decision.single(
                "generic_confirm",
                {"confirm": confirm},
                thought=f"处理通用确认框（confirm={confirm}）：{body[:40]}",
                source="rule",
            )

        # 2. Day lifecycle & EndOfDay nightly service checks
        if ui.get("startOfDayOpen") or "start_of_day" in active_modals:
            self._attempted_hide_ids.clear()
            return Decision.single("start_day", thought="确认开始新的一天", source="rule")

        if ui.get("endOfDayOpen") or "end_of_day" in active_modals:
            svc_dec = self._maybe_adjust_nightly_services(store)
            if svc_dec is not None:
                return svc_dec
            return Decision.single("end_day", thought="夜间服务核验完成，确认每日结算并进入下一天", source="rule")

        if ui.get("confirmPanelOpen") or "confirm_panel" in active_modals:
            text = str(ui.get("confirmText") or (modals.get("confirm_panel") or {}).get("body") or "").lower()
            if any(k in text for k in _SAFE_CONFIRM_KEYWORDS):
                return Decision.single("confirm_yes", thought=f"确认弹窗：{text[:40]}", source="rule")
            return Decision.single("confirm_no", thought=f"保守取消未知确认弹窗：{text[:40]}", source="rule")

        # 3. Response window choices
        if "response_window" in active_modals:
            choices = (modals.get("response_window") or {}).get("choices") or []
            for ch in choices:
                if isinstance(ch, dict) and ch.get("hasAction"):
                    return Decision.single(
                        "select_response_choice",
                        {"index": int(ch.get("index", 0))},
                        thought=f"选择响应选项 #{ch.get('index')} ({ch.get('itemName')})",
                        source="rule",
                    )
            return Decision.single("close_response_window", thought="关闭无可选操作的响应窗口", source="rule")

        # 4. Phone dialogue & store dialogue
        if "phone_dialogue" in active_modals:
            pdlg = phone.get("dialogue") or {}
            if pdlg.get("isChoice"):
                picked = _select_best_choice(pdlg)
                if picked is not None:
                    idx, text = picked
                    return Decision.single(
                        "select_phone_choice",
                        {"index": idx},
                        thought=f"选择电话对话选项 [{idx}] {text[:32]}",
                        source="rule",
                    )
            return Decision.single("advance_phone_dialogue", thought="推进电话对话", source="rule")

        if dialogue.get("isActive"):
            if dialogue.get("isChoice"):
                picked = _select_best_choice(dialogue)
                if picked is not None:
                    idx, text = picked
                    return Decision.single(
                        "select_choice",
                        {"index": idx},
                        thought=f"选择对话选项 [{idx}] {text[:32]}",
                        source="rule",
                    )
            return Decision.single("advance_dialogue", thought="推进当前对话", source="rule")

        # 5. Open inspection / scanner panels (single-toggle confront!)
        water = inspection.get("waterScanner") or {}
        if "water_scanner" in active_modals or water.get("isOpen"):
            if water.get("canConfront"):
                return Decision.single(
                    "water_scanner_action", {"op": "confront"}, thought="水质检测不符，质问顾客", source="rule"
                )
            if water.get("canMatch"):
                return Decision.single(
                    "water_scanner_action", {"op": "match"}, thought="水质检测匹配，确认标签", source="rule"
                )
            return Decision.single("water_scanner_action", {"op": "close"}, thought="关闭水质扫描仪", source="rule")

        chem = inspection.get("chemScanner") or {}
        if "chem_scanner" in active_modals or chem.get("isOpen"):
            if chem.get("canConfront"):
                return Decision.single(
                    "chem_scanner_action", {"op": "confront"}, thought="化学扫描成分不符，质问顾客", source="rule"
                )
            if chem.get("canMatch"):
                return Decision.single(
                    "chem_scanner_action", {"op": "match"}, thought="化学扫描匹配，确认成分", source="rule"
                )
            return Decision.single("chem_scanner_action", {"op": "close"}, thought="关闭化学扫描仪", source="rule")

        if "inspection" in active_modals or inspection.get("isOpen"):
            analysis = inspection.get("itemAnalysis") or {}
            cur_id = inspection.get("currentItemId")
            issues = analysis.get("issueToggles") or []
            if (
                not inspection.get("isConfrontLocked")
                and cur_id is not None
                and int(cur_id) not in self._confronted_item_ids
                and issues
            ):
                self._confronted_item_ids.add(int(cur_id))
                # Always pass a SINGLE toggle index (game code overwrites local reason variable!)
                return Decision.single(
                    "confront_item",
                    {"uniqueId": int(cur_id), "toggles": [int(issues[0])]},
                    thought=f"鉴宝发现商品 #{cur_id} 缺陷 toggle={issues[0]}，单项勾选质问",
                    source="rule",
                )
            return Decision.single("close_inspection", thought="关闭鉴宝面板", source="rule")

        # 6. Close stray secondary panels in rule mode
        for modal_key, close_act in (
            ("commissary", "close_commissary"),
            ("loan_panel", "close_loan_panel"),
            ("exchange", "close_exchange"),
            ("phone", "close_phone"),
            ("map", "close_map"),
            ("pc", "close_pc"),
            ("calendar", "close_calendar"),
            ("notebook", "close_notebook"),
            ("record", "close_record"),
            ("recorder", "close_recorder"),
            ("plant_analyser", "close_plant_analyser"),
            ("chem_finisher", "chem_finisher_close"),
            ("labeler", "labeler_close"),
            ("labeler_blue", "labeler_close"),
        ):
            if modal_key in active_modals:
                return Decision.single(close_act, thought=f"关闭面板 {modal_key}", source="rule")

        if active_modals & {"wild_network", "transit", "scratcher"}:
            return Decision.single(
                "dismiss_modal",
                {"modal": "auto", "confirm": False},
                thought="关闭辅助界面",
                source="rule",
            )

        # 7. Afterhour outside store -> return home to sleep
        if afterhour.get("isOutside"):
            sub = afterhour.get("subPanels") or {}
            if any(sub.values()):
                return Decision.single(
                    "afterhour_leave_panel",
                    {"panel": "all"},
                    thought="离开夜间场所子界面",
                    source="rule",
                )
            return Decision.single(
                "map_return",
                {"immediate": False},
                thought="夜间外出完毕，返回当铺准备休息",
                source="rule",
            )

        # 8. Store phase handling (MORNING / CLOSED / OPEN)
        store_state = str(store.get("storeState") or "").upper()
        owned_on_counter = _counter_items(state, owned=True)

        if store_state == "MORNING":
            prep = self._maybe_prepare_morning_security_and_showcase(state, store)
            if prep is not None:
                return prep
            wild_dec = self._maybe_buy_wild_upgrade(state, store)
            if wild_dec is not None:
                return wild_dec
            return Decision.single("open_shutter", thought="早晨筹备完毕，拉起卷帘门开始营业", source="rule")

        if store_state == "CLOSED":
            if owned_on_counter:
                return Decision.single(
                    "transfer_owned_to_storage",
                    thought="打烊后先收回柜台残留己方物品",
                    source="rule",
                )
            wild_dec = self._maybe_buy_wild_upgrade(state, store)
            if wild_dec is not None:
                return wild_dec
            svc_dec = self._maybe_adjust_nightly_services(store)
            if svc_dec is not None:
                return svc_dec
            if "sleep" in avail or ("open_shutter" not in avail and not store.get("canStartDay")):
                return Decision.single(
                    "sleep",
                    {"confirm": True},
                    thought="今日营业已结束且夜间服务已确认，睡觉进入下一天",
                    source="rule",
                )
            return Decision.single("open_shutter", thought="拉起卷帘门开始营业", source="rule")

        # 9. Store OPEN: Aug/Wanted security, serve clients, or close shutter
        self._sync_client_tracking(client if isinstance(client, dict) else None)

        if not store.get("isClientPresent") or not isinstance(client, dict):
            if owned_on_counter:
                return Decision.single(
                    "transfer_owned_to_storage",
                    thought="柜台残留己方物品，收回仓库",
                    source="rule",
                )
            if store.get("canNextClient"):
                return Decision.single("call_next_client", thought="呼叫下一位顾客", source="rule")
            if store.get("canEndDay", True):
                return Decision.single("close_shutter", thought="今日无更多顾客，拉下卷帘门打烊", source="rule")
            return Decision.single("call_next_client", thought="队列仍有强制顾客，继续叫号", source="rule")

        # 9a. Confirmed Aug handling -> Shoot (NEVER report_client on Aug!)
        aug_tell = str(client.get("augIdleTell") or "")
        confirmed_aug = bool(client.get("isAug")) and (
            bool(client.get("isAugScanned")) or aug_tell in {"Freeze", "Seizure"}
        )
        if confirmed_aug and security.get("isShootingUnlocked") and security.get("canShoot"):
            if not security.get("isShootingMode"):
                return Decision.single(
                    "shooting_mode",
                    {"enter": True},
                    thought=f"确认顾客 {client.get('displayName', '')} 为义体人（Aug），进入射击模式（严禁按警铃）",
                    source="rule",
                )
            return Decision.single(
                "shoot_client",
                {"confirm": True},
                thought=f"击毙确认的义体人 {client.get('displayName', '')} 获取赏金",
                source="rule",
            )

        # 9b. Report wanted / contraband / stolen non-Aug clients safely!
        if (
            not client.get("isAug")
            and security.get("canReportClient")
            and security.get("isClientArrestable")
            and not security.get("isClientBeingArrested")
            and not security.get("isHandlingShootout")
            and (
                security.get("isClientWanted")
                or security.get("isClientSellingContraband")
                or security.get("isClientSellingStolen")
            )
        ):
            reason = (
                "通缉犯"
                if security.get("isClientWanted")
                else ("违禁品" if security.get("isClientSellingContraband") else "赃物")
            )
            return Decision.single(
                "report_client",
                {"force": False},
                thought=f"安全检测发现非义体顾客涉及{reason}，立即报警获取赏金",
                source="rule",
            )

        # Client business complete
        if client.get("isBusinessComplete"):
            if owned_on_counter:
                return Decision.single(
                    "transfer_owned_to_storage",
                    thought="交易完成，收回柜台剩余己方物品",
                    source="rule",
                )
            if store.get("canDismissClient", True):
                return Decision.single(
                    "dismiss_client",
                    {"callNext": True},
                    thought=f"顾客 {client.get('displayName', '')} 业务已完成，送客并呼叫下一位",
                    source="rule",
                )

        # One-shot macro inspect_and_confront_all for selling clients when advertised, else single-toggle confront
        if (
            client.get("isSelling")
            and not inspection.get("isConfrontLocked")
            and "inspect_and_confront_all" in avail
            and self._client_key != self._inspected_counter_client_key
            and _counter_items(state, owned=False)
        ):
            self._inspected_counter_client_key = self._client_key
            return Decision.single(
                "inspect_and_confront_all",
                thought="使用 v1.1 一键宏检验并质问柜台全部待售商品",
                source="rule",
            )

        analysis = inspection.get("itemAnalysis") or {}
        issues = analysis.get("issueToggles") or []
        if (
            client.get("isSelling")
            and not inspection.get("isConfrontLocked")
            and analysis.get("itemId") is not None
            and int(analysis["itemId"]) not in self._confronted_item_ids
            and issues
        ):
            uid = int(analysis["itemId"])
            self._confronted_item_ids.add(uid)
            return Decision.single(
                "confront_item",
                {"uniqueId": uid, "toggles": [int(issues[0])]},
                thought=f"检测到卖家商品 #{uid} 存在缺陷 toggle={issues[0]}，单项勾选质问压价",
                source="rule",
            )

        if client.get("isBuying"):
            return self._handle_buying_client(state, client, owned_on_counter, nego, bargain, store, memory)

        if client.get("isSelling"):
            return self._handle_selling_client(state, client, nego, bargain, store, memory)

        if "take_reward" in avail:
            return Decision.single("take_reward", thought="领取顾客奖励", source="rule")
        if "accept_offer" in avail:
            return Decision.single("accept_offer", thought="接受顾客特殊提议", source="rule")
        if owned_on_counter:
            return Decision.single("transfer_owned_to_storage", thought="收回柜台己方物品", source="rule")
        return Decision.single(
            "dismiss_client",
            {"callNext": True},
            thought=f"特殊顾客 {client.get('displayName', '')} 无可执行买卖，送客",
            source="rule",
        )

    def _handle_buying_client(
        self,
        state: dict[str, Any],
        client: dict[str, Any],
        owned_on_counter: list[dict[str, Any]],
        nego: dict[str, Any],
        bargain: dict[str, Any],
        store: dict[str, Any],
        memory: RunMemory | None,
    ) -> Decision:
        offers = _offers_by_id(state)
        cash = float(store.get("cash") or 0)
        rent = float(store.get("rentValue") or 0)
        days_left = int(store.get("dayUntilRent") or 99)
        urgent_rent = days_left <= 2 and cash < rent
        min_margin = 0.85 if urgent_rent else 1.05

        if owned_on_counter:
            valid_offers: list[tuple[dict[str, Any], dict[str, Any]]] = []
            for item in owned_on_counter:
                uid = int(item.get("uniqueId", 0) or 0)
                offer = offers.get(uid)
                if offer and not offer.get("notBuyingReason") and float(offer.get("finalOfferValue") or 0) > 0:
                    valid_offers.append((item, offer))

            if not valid_offers:
                for item in owned_on_counter:
                    self._skipped_sell_ids.add(int(item.get("uniqueId", 0) or 0))
                return Decision.single(
                    "transfer_owned_to_storage",
                    thought="柜台物品顾客不收，先退回仓库",
                    source="rule",
                )

            total_offer = sum(float(o.get("finalOfferValue") or 0) for _, o in valid_offers)
            total_cost = sum(_item_cost_basis(it, memory) for it, _ in valid_offers)

            if bargain.get("canOfferMarkup") and not bargain.get("markupOffered"):
                pct = _pick_bargain_percent(bargain, "markup", min_success=0.75, max_leave=0.15)
                if pct is not None:
                    return Decision.single(
                        "bargain",
                        {"type": "markup", "percent": pct},
                        thought=f"顾客收购报价 {total_offer:.0f}，高成功率尝试加价 {pct}%",
                        source="rule",
                    )

            profitable = total_cost <= 0 or total_offer >= total_cost * min_margin
            can_afford = nego.get("canClientAfford", True)

            if not can_afford:
                if bargain.get("canOfferDiscount") and not bargain.get("discountOffered"):
                    return Decision.single(
                        "bargain",
                        {"type": "discount", "percent": 10},
                        thought="顾客预算不足，提供 10% 折扣（必成且+20%顾客预算）促成交易",
                        source="rule",
                    )
                for item, _ in valid_offers:
                    self._skipped_sell_ids.add(int(item.get("uniqueId", 0) or 0))
                return Decision.single(
                    "transfer_owned_to_storage",
                    thought="顾客预算仍不足，收回柜台物品",
                    source="rule",
                )

            if profitable:
                multi_val = float(nego.get("multiSellValue") or 0)
                if multi_val > 0 or len(valid_offers) > 1:
                    return Decision.single(
                        "sell_all",
                        thought=f"向 {client.get('displayName', '顾客')} 出售柜台物品，报价 {total_offer:.0f}（成本 {total_cost:.0f}）",
                        source="rule",
                    )
                target_uid = int(valid_offers[0][0].get("uniqueId", 0) or 0)
                if nego.get("currentNegotiatedItemId") != target_uid:
                    return Decision.single(
                        "select_item",
                        {"uniqueId": target_uid},
                        thought=f"选中待售物品 #{target_uid}",
                        source="rule",
                    )
                return Decision.single(
                    "sell_item",
                    thought=f"出售物品 #{target_uid}，报价 {total_offer:.0f}（成本 {total_cost:.0f}）",
                    source="rule",
                )

            for item, _ in valid_offers:
                self._skipped_sell_ids.add(int(item.get("uniqueId", 0) or 0))
            return Decision.single(
                "transfer_owned_to_storage",
                thought=f"报价 {total_offer:.0f} 低于成本门槛（成本 {total_cost:.0f}），收回不卖",
                source="rule",
            )

        candidate = self._find_best_item_to_sell(state, client, memory)
        if candidate is not None:
            uid = int(candidate["uniqueId"])
            # Place on back_counter to enable retail markup (IsApplyMarkUp requires backInv) or front_counter
            return Decision.single(
                "move_item",
                {"uniqueId": uid, "target": "front_counter"},
                thought=f"将匹配库存物品「{candidate.get('name', uid)}」放到柜台报价",
                source="rule",
            )

        return Decision.single(
            "dismiss_client",
            {"callNext": True},
            thought=f"仓库中无匹配顾客 {client.get('displayName', '')} 需求的物品，送客",
            source="rule",
        )

    def _find_best_item_to_sell(
        self,
        state: dict[str, Any],
        client: dict[str, Any],
        memory: RunMemory | None,
    ) -> dict[str, Any] | None:
        invs = state.get("inventories") or {}
        buying_ids = {str(x).lower() for x in (client.get("buyingIds") or [])}
        buying_tags = {str(x).lower() for x in (client.get("buyingTags") or [])}
        blacklist = {str(x).lower() for x in (client.get("blacklistTags") or [])}
        use_budget = bool(client.get("useBudget"))
        budget = float(client.get("budget") or 0)
        no_contraband = bool(client.get("noAcceptingContraband"))

        # Variety-aware filtering: skip identifiers already sold to this client!
        require_variety = bool(client.get("isRequireVariety"))
        sold_variety_ids = {
            str(x).lower()
            for x in (client.get("varietyBoughtIds") or client.get("varietyTrackingList") or [])
        }

        best_item: dict[str, Any] | None = None
        best_score = float("-inf")

        for container_priority, container in enumerate(("storage", "showcase")):
            for item in invs.get(container) or []:
                if not isinstance(item, dict) or not item.get("isOwned"):
                    continue
                uid = int(item.get("uniqueId", 0) or 0)
                if uid <= 0 or uid in self._skipped_sell_ids:
                    continue
                if _is_service_gun(item):
                    continue
                if no_contraband and _is_contraband_item(item):
                    continue

                ident = str(item.get("identifier") or "").lower()
                if ident in _SMUGGLER_BAY_IDS:
                    continue
                if require_variety and ident in sold_variety_ids:
                    continue

                tags = {str(t).lower() for t in (item.get("itemTypes") or [])}
                if blacklist and (tags & blacklist):
                    continue
                if buying_ids or buying_tags:
                    if (
                        "all_type" not in buying_tags
                        and "all_type_except_contraband" not in buying_tags
                        and ident not in buying_ids
                        and not (tags & buying_tags)
                    ):
                        continue

                est_val = _estimate_item_value(item, memory)
                if use_budget and budget > 0 and est_val > budget * 1.35:
                    continue

                cost = _item_cost_basis(item, memory)
                expected_profit = est_val - cost
                score = expected_profit - (container_priority * 5.0)
                if score > best_score:
                    best_score = score
                    best_item = item

        return best_item

    def _handle_selling_client(
        self,
        state: dict[str, Any],
        client: dict[str, Any],
        nego: dict[str, Any],
        bargain: dict[str, Any],
        store: dict[str, Any],
        memory: RunMemory | None,
    ) -> Decision:
        unowned_items = _counter_items(state, owned=False)
        offers = _offers_by_id(state)

        cash = float(store.get("cash") or 0)
        reserve = _compute_rent_reserve(store)
        spendable = max(0.0, cash - reserve)

        best_candidate: tuple[float, dict[str, Any], float, float] | None = None
        for item in unowned_items:
            uid = int(item.get("uniqueId", 0) or 0)
            if uid <= 0 or uid in self._skipped_buy_ids:
                continue
            offer = offers.get(uid) or {}
            price = float(
                offer.get("finalOfferValue")
                or item.get("negotiatedValue")
                or item.get("unitValue")
                or 0
            )
            if price <= 0 or price > spendable:
                continue
            est_val = _estimate_item_value(item, memory)
            if est_val <= 0:
                continue
            ratio = price / est_val
            max_ratio = (
                0.92
                if (bargain.get("canDemandBuyingDiscount") and not bargain.get("buyingDiscountOffered"))
                else 0.85
            )
            if ratio <= max_ratio:
                margin = est_val - price
                if best_candidate is None or margin > best_candidate[0]:
                    best_candidate = (margin, item, price, est_val)

        if best_candidate is not None:
            _, item, price, est_val = best_candidate
            uid = int(item["uniqueId"])

            if nego.get("currentNegotiatedItemId") != uid:
                return Decision.single(
                    "select_item",
                    {"uniqueId": uid},
                    thought=f"选中顾客出售的「{item.get('name', uid)}」（开价 {price:.0f} / 估值 {est_val:.0f}）",
                    source="rule",
                )

            if bargain.get("canDemandBuyingDiscount") and not bargain.get("buyingDiscountOffered"):
                pct = _pick_bargain_percent(bargain, "buying_discount", min_success=0.70, max_leave=0.15)
                if pct is not None:
                    return Decision.single(
                        "bargain",
                        {"type": "buying_discount", "percent": pct},
                        thought=f"尝试向卖家砍价 {pct}%（当前开价 {price:.0f}）",
                        source="rule",
                    )

            if price <= est_val * 0.88 and price <= spendable:
                return Decision.single(
                    "buy_item",
                    thought=f"收购「{item.get('name', uid)}」，价格 {price:.0f} <= 估值 {est_val:.0f}（预留 {reserve:.0f}）",
                    source="rule",
                )

            self._skipped_buy_ids.add(uid)

        page = int(nego.get("stockPage") or 0)
        page_count = int(nego.get("stockPageCount") or 0)
        if page_count > 1 and page + 1 < page_count:
            return Decision.single("stock_next", thought="翻到卖家下一页商品查看", source="rule")

        return Decision.single(
            "dismiss_client",
            {"callNext": True},
            thought=f"无合适高性价比商品可收购（可用现金 {spendable:.0f}，预留 {reserve:.0f}），送走卖家",
            source="rule",
        )


class HybridFastPath:
    """Handles only zero-strategy mechanical steps, delegating all real decisions to LLM."""

    def decide_if_trivial(
        self,
        state: dict[str, Any],
        watchdog: WatchdogStatus | None = None,
    ) -> Decision | None:
        if watchdog is not None and watchdog.is_stuck and watchdog.fallback_decision is not None:
            return watchdog.fallback_decision

        scene = str(state.get("scene") or "other")
        if scene == "main_menu":
            menu = state.get("mainMenu") or {}
            if menu.get("hasPreviousSave"):
                return Decision.single(
                    "continue_game",
                    thought="[快速路径] 主菜单自动继续存档",
                    source="hybrid-fast",
                )
            return None

        if scene != "store":
            return None

        store = state.get("store") or {}
        ui = store.get("uiStates") or {}
        dialogue = state.get("dialogue") or {}
        client = state.get("client")
        active_modals = set(state.get("activeModals") or [])
        phone = state.get("phone") or {}

        if "tutorial" in active_modals:
            return Decision.single("dismiss_tutorials", thought="[快速路径] 关闭教程提示", source="hybrid-fast")
        if "escape_menu" in active_modals:
            return Decision.single("close_escape_menu", thought="[快速路径] 关闭 ESC 菜单", source="hybrid-fast")
        if "run_summary" in active_modals:
            return Decision.single("close_run_summary", thought="[快速路径] 关闭结算摘要", source="hybrid-fast")

        if ui.get("startOfDayOpen") or "start_of_day" in active_modals:
            return Decision.single("start_day", thought="[快速路径] 开始新的一天", source="hybrid-fast")

        # Note: On end_of_day, delegate to LLM if services exist so LLM can choose Cleaning/Insurance!
        if (ui.get("endOfDayOpen") or "end_of_day" in active_modals) and not store.get("services"):
            return Decision.single("end_day", thought="[快速路径] 确认日终结算", source="hybrid-fast")

        if "phone_dialogue" in active_modals:
            pdlg = phone.get("dialogue") or {}
            if pdlg.get("isChoice"):
                return None
            return Decision.single(
                "advance_phone_dialogue",
                thought="[快速路径] 推进非选择电话对话",
                source="hybrid-fast",
            )

        if dialogue.get("isActive"):
            if dialogue.get("isChoice"):
                return None
            return Decision.single("advance_dialogue", thought="[快速路径] 推进非选择对话", source="hybrid-fast")

        if ui.get("confirmPanelOpen") or active_modals:
            return None

        store_state = str(store.get("storeState") or "").upper()
        owned_on_counter = _counter_items(state, owned=True)

        if store_state == "OPEN":
            if not store.get("isClientPresent") or not isinstance(client, dict):
                if owned_on_counter:
                    return Decision.single(
                        "transfer_owned_to_storage",
                        thought="[快速路径] 空闲时收回柜台己方物品",
                        source="hybrid-fast",
                    )
                if store.get("canNextClient"):
                    return Decision.single(
                        "call_next_client",
                        thought="[快速路径] 自动呼叫下一位顾客",
                        source="hybrid-fast",
                    )
                return None

            if isinstance(client, dict) and client.get("isBusinessComplete"):
                if owned_on_counter:
                    return Decision.single(
                        "transfer_owned_to_storage",
                        thought="[快速路径] 业务完成，收回柜台剩余己方物品",
                        source="hybrid-fast",
                    )
                if store.get("canDismissClient", True):
                    return Decision.single(
                        "dismiss_client",
                        {"callNext": True},
                        thought="[快速路径] 当前顾客交易结束，送客并呼叫下一位",
                        source="hybrid-fast",
                    )

        return None

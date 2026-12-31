"""OpenAI-compatible LLM policy v1.1.0: objective mechanics prompt, tooltip discovery, build_plan, and wiki_query."""

from __future__ import annotations

import json
import os
import re
from typing import Any

import httpx

from .memory import RunMemory
from .models import ActionSpec, Decision, WatchdogStatus
from .wiki import search_wiki

DEFAULT_BASE_URL = "https://api.openai.com/v1"
DEFAULT_MODEL = "gpt-4o-mini"

# Concise, objective, non-prescriptive system prompt (~250 tokens, prompt-cache friendly)
SYSTEM_PROMPT = """你是《深空当铺（Probably Stolen）》的自主 AI 掌柜（Bridge v1.1.1）。

【客观游戏机制】
- 生存红线：定期交房租/贷款，第 24 天起需营业许可，现金清零或违法证据满 100 / 声望跌破 -100 将导致失败；买断店铺即获胜。
- 自由组合玩法：你不受任何固定流派限制！请根据当前物品的 `newItemDescriptions`（游戏原生说明）、`opportunities`（可激活箱子/未部署特殊道具/暗灯档位/机器提醒/地下交易/可买荒野升级/店铺状态）与市场事件，自由探索并跨系统组合任意盈利路线（如水培、水产、净水、化学精炼、自动售货/售水机、暗灯/展示柜、走私舱、拆解机、料斗管线、改枪、电脑订单、夜生活拾荒、以物易物等），并用 `build_plan` 持续维护你自己的跨天计划。
- 关键规则：
  1) 议价真实档位为 10/25/50/75；对买家让利 `discount(10%)` 必成且给对方预算 +20%。
  2) `confront_item` 只判最后勾选的 1 个 Toggle（或直接用宏 `inspect_and_confront_all` 一次检验并质问柜台全部物品）。
  3) 通缉犯/违禁品/赃物与义体人：对 `isAug == true` 义体人严禁按警铃（会当场逃跑），确认后必须用 `shooting_mode` + `shoot_client`；对于非义体的通缉犯、违禁品或赃物卖家，举报（`report_client`）可获赏金与治安声望，而放行/继续交易则能保留其派系声望并可能解锁后续剧情线或长期联络人——请结合对话与局势自由权衡。
  4) 违禁品放展示柜会立刻招来搜查；藏进 `smuggler_bay*`（`move_to_nested`）或合上海报后的暗格（`poster_toggle(pulled=false)`）可躲过安检。
  5) 打烊后用 `set_nightly_service` 管理保洁/保险，避免垃圾压低吸引力或无保险被盗；用 `buy_wild_upgrade` 可优先 1:1 消耗 `wildFavor`。

【输出格式（严格 JSON，勿输出多余文字）】
1) 执行动作（单条或批量）：
{"thought":"简短中文思考","plan_note":"可选短期笔记","build_plan":"可选：更新你的跨天自由流派与经营计划","action":"动作名","params":{}}
或 {"thought":"...","plan_note":"","build_plan":"","actions":[{"action":"...","params":{}}]}
2) 若不熟悉某物品/机器/系统规则，可先查一次本地百科（每步最多 1 次）：
{"thought":"查规则","wiki_query":"关键词（如 暗灯 / 扒手 / 屠宰 / 料斗 / 水培 / 化学 / 售货机 / 改枪 / 交易所）"}
"""


def resolve_llm_config(
    *,
    base_url: str | None = None,
    api_key: str | None = None,
    model: str | None = None,
) -> tuple[str, str, str]:
    """Resolve OpenAI-compatible (base_url, api_key, model) from args and common env vars."""
    resolved_base = (
        base_url
        or os.environ.get("LLM_BASE_URL")
        or os.environ.get("OPENAI_BASE_URL")
        or ""
    ).strip()

    resolved_key = (
        api_key
        or os.environ.get("LLM_API_KEY")
        or os.environ.get("OPENAI_API_KEY")
        or os.environ.get("DEEPSEEK_API_KEY")
        or os.environ.get("OPENROUTER_API_KEY")
        or os.environ.get("GEMINI_API_KEY")
        or ""
    ).strip()

    resolved_model = (
        model
        or os.environ.get("LLM_MODEL")
        or os.environ.get("OPENAI_MODEL")
        or ""
    ).strip()

    if not resolved_base:
        if os.environ.get("DEEPSEEK_API_KEY") and not os.environ.get("OPENAI_API_KEY"):
            resolved_base = "https://api.deepseek.com/v1"
        elif os.environ.get("OPENROUTER_API_KEY") and not os.environ.get("OPENAI_API_KEY"):
            resolved_base = "https://openrouter.ai/api/v1"
        elif os.environ.get("GEMINI_API_KEY") and not os.environ.get("OPENAI_API_KEY"):
            resolved_base = "https://generativelanguage.googleapis.com/v1beta/openai"
        else:
            resolved_base = DEFAULT_BASE_URL

    if not resolved_model:
        if "deepseek" in resolved_base.lower():
            resolved_model = "deepseek-chat"
        elif "generativelanguage.googleapis.com" in resolved_base.lower():
            resolved_model = "gemini-2.5-flash"
        else:
            resolved_model = DEFAULT_MODEL

    if not resolved_key and any(h in resolved_base.lower() for h in ("127.0.0.1", "localhost", "0.0.0.0")):
        resolved_key = "local-no-key"

    return resolved_base.rstrip("/"), resolved_key, resolved_model


def compact_state_for_llm(state: dict[str, Any]) -> dict[str, Any]:
    """Compress raw bridge state into a high-signal, token-efficient dictionary for the LLM."""
    compact: dict[str, Any] = {
        "scene": state.get("scene"),
        "gameVersion": state.get("gameVersion"),
    }

    if state.get("mainMenu"):
        compact["mainMenu"] = state["mainMenu"]

    if state.get("availableActions"):
        compact["availableActions"] = state["availableActions"]

    if state.get("activeModals"):
        compact["activeModals"] = state["activeModals"]

    if state.get("modals"):
        compact["modals"] = state["modals"]

    if state.get("opportunities"):
        compact["opportunities"] = state["opportunities"]

    store = state.get("store")
    if isinstance(store, dict):
        s_out: dict[str, Any] = {
            "day": store.get("day"),
            "weekdayName": store.get("weekdayName"),
            "date": store.get("date"),
            "storeState": store.get("storeState"),
            "cash": store.get("cash"),
            "wildFavor": store.get("wildFavor"),
            "rentValue": store.get("rentValue"),
            "temporaryRent": store.get("temporaryRent"),
            "dayUntilRent": store.get("dayUntilRent"),
            "canPayRent": store.get("canPayRent"),
            "hasBusinessPermit": store.get("hasBusinessPermit"),
            "businessPermitPrice": store.get("businessPermitPrice"),
            "loanValue": store.get("loanValue"),
            "dayUntilLoan": store.get("dayUntilLoan"),
            "isPowerOn": store.get("isPowerOn"),
            "garbageLevel": store.get("garbageLevel"),
            "isVandalized": store.get("isVandalized"),
            "dayWithoutInsurance": store.get("dayWithoutInsurance"),
            "inventoryHash": store.get("inventoryHash"),
            "canStartDay": store.get("canStartDay"),
            "canEndDay": store.get("canEndDay"),
            "canNextClient": store.get("canNextClient"),
            "isClientPresent": store.get("isClientPresent"),
            "canDismissClient": store.get("canDismissClient"),
            "uiStates": store.get("uiStates"),
        }
        for opt_k in (
            "attractiveness",
            "showcase",
            "services",
            "servicesTotalActiveCost",
            "canAffordActiveServices",
            "reputations",
        ):
            if store.get(opt_k) is not None:
                s_out[opt_k] = store[opt_k]
        compact["store"] = {k: v for k, v in s_out.items() if v is not None}

    client = state.get("client")
    if isinstance(client, dict) and client:
        compact["client"] = client

    nego = state.get("negotiation")
    if isinstance(nego, dict) and (nego.get("isOpen") or nego.get("counterItemOffers")):
        compact["negotiation"] = nego

    bargain = state.get("bargain")
    if isinstance(bargain, dict) and bargain.get("isOpen"):
        compact["bargain"] = bargain

    dialogue = state.get("dialogue")
    if isinstance(dialogue, dict) and dialogue.get("isActive"):
        compact["dialogue"] = dialogue

    inventories = state.get("inventories")
    if isinstance(inventories, dict):
        comp_inv: dict[str, list[dict[str, Any]]] = {}
        for container, items in inventories.items():
            if not isinstance(items, list) or not items:
                continue
            comp_items: list[dict[str, Any]] = []
            for it in items[:25]:
                if not isinstance(it, dict):
                    continue
                entry: dict[str, Any] = {
                    "id": it.get("uniqueId"),
                    "ident": it.get("identifier"),
                    "name": it.get("name"),
                    "owned": it.get("isOwned"),
                    "val": it.get("unitValue"),
                }
                if it.get("trueValue") is not None:
                    entry["trueVal"] = it["trueValue"]
                if it.get("boughtPrice"):
                    entry["bought"] = it["boughtPrice"]
                if it.get("negotiatedValue"):
                    entry["negoVal"] = it["negotiatedValue"]
                if it.get("isContraband"):
                    entry["contraband"] = it.get("contrabandLevel", True)
                if it.get("isConcealed"):
                    entry["concealed"] = True
                if it.get("isMislabelled"):
                    entry["mislabelled"] = True
                if it.get("canActivate"):
                    entry["canActivate"] = True
                if it.get("canToggle"):
                    entry["canToggle"] = True
                if it.get("canConfigure"):
                    entry["canConfigure"] = True
                if it.get("blackLamp"):
                    entry["blackLamp"] = it["blackLamp"]
                if it.get("itemTypes"):
                    entry["types"] = it["itemTypes"]
                feats = []
                for f in it.get("features") or []:
                    if not isinstance(f, dict):
                        continue
                    known = f.get("isExposed") or f.get("isDiscovered") or f.get("discovered")
                    if known:
                        feats.append(
                            {
                                "name": f.get("actualDisplay") or f.get("display") or f.get("publicDisplay"),
                                "mod": f.get("currentValueMod") if "currentValueMod" in f else f.get("valueMod"),
                            }
                        )
                if feats:
                    entry["features"] = feats
                comp_items.append(entry)
            comp_inv[container] = comp_items
        if comp_inv:
            compact["inventories"] = comp_inv

    for key in (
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
        "expedition",
    ):
        val = state.get(key)
        if not val:
            continue
        if isinstance(val, dict):
            if key == "security":
                interesting = any(
                    val.get(k)
                    for k in (
                        "isClientWanted",
                        "isClientSellingContraband",
                        "isClientSellingStolen",
                        "isClientBeingArrested",
                        "isHandlingShootout",
                        "isSecurityAlarmActive",
                        "canShoot",
                        "posterPulled",
                    )
                ) or (val.get("dayUntilInspection") is not None and int(val.get("dayUntilInspection", 99)) <= 2)
                if interesting:
                    compact[key] = val
            elif key == "commissary" and not val.get("isOpen") and not val.get("redeemedCredit"):
                continue
            elif key == "exchange" and not val.get("isOpen") and not val.get("bufferCount"):
                continue
            elif key == "phone" and not val.get("isOpen") and not val.get("dialogue"):
                continue
            elif key == "machines" and not val.get("count"):
                continue
            else:
                compact[key] = val
        else:
            compact[key] = val

    return compact


def _extract_json_object(raw_text: str) -> dict[str, Any]:
    text = (raw_text or "").strip()
    if not text:
        raise ValueError("Empty LLM response")

    fenced = re.search(r"```(?:json)?\s*(\{.*?\})\s*```", text, flags=re.DOTALL | re.IGNORECASE)
    if fenced:
        text = fenced.group(1)

    try:
        parsed = json.loads(text)
    except json.JSONDecodeError:
        start = text.find("{")
        end = text.rfind("}")
        if start < 0 or end <= start:
            raise
        parsed = json.loads(text[start : end + 1])

    if not isinstance(parsed, dict):
        raise ValueError("LLM JSON output must be an object")
    return parsed


def parse_llm_decision(raw_text: str) -> Decision:
    """Parse strict JSON output from LLM into a validated Decision."""
    obj = _extract_json_object(raw_text)
    thought = str(obj.get("thought") or "").strip()
    plan_note = str(obj.get("plan_note") or obj.get("planNote") or "").strip()
    build_plan = str(obj.get("build_plan") or obj.get("buildPlan") or "").strip()

    actions: list[ActionSpec] = []
    raw_actions = obj.get("actions")
    if isinstance(raw_actions, list) and raw_actions:
        for item in raw_actions:
            if not isinstance(item, dict):
                continue
            act_name = str(item.get("action") or "").strip()
            if not act_name:
                continue
            params = item.get("params")
            actions.append(ActionSpec(action=act_name, params=dict(params) if isinstance(params, dict) else {}))
    else:
        act_name = str(obj.get("action") or "").strip()
        if act_name:
            params = obj.get("params")
            actions.append(ActionSpec(action=act_name, params=dict(params) if isinstance(params, dict) else {}))

    if not actions:
        raise ValueError(f"LLM output contained no valid action: {raw_text[:200]}")

    return Decision(
        actions=actions,
        thought=thought,
        plan_note=plan_note,
        build_plan=build_plan,
        source="llm",
    )


class LLMPolicy:
    """OpenAI-compatible Chat Completions policy with tooltip discovery and on-demand wiki lookup."""

    def __init__(
        self,
        *,
        base_url: str | None = None,
        api_key: str | None = None,
        model: str | None = None,
        timeout: float = 45.0,
        temperature: float = 0.2,
        system_prompt: str = SYSTEM_PROMPT,
        transport: httpx.BaseTransport | None = None,
        bridge_client: Any | None = None,
    ) -> None:
        self.base_url, self.api_key, self.model = resolve_llm_config(
            base_url=base_url,
            api_key=api_key,
            model=model,
        )
        self.timeout = timeout
        self.temperature = temperature
        self.system_prompt = system_prompt
        self.bridge_client = bridge_client
        self.seen_item_identifiers: set[str] = set()
        self._supports_json_mode = True
        self._client = httpx.Client(
            base_url=self.base_url,
            timeout=self.timeout,
            trust_env=False,
            transport=transport,
        )

    def close(self) -> None:
        self._client.close()

    def __enter__(self) -> "LLMPolicy":
        return self

    def __exit__(self, exc_type: Any, exc: Any, tb: Any) -> None:
        self.close()

    def _discover_new_item_descriptions(self, state: dict[str, Any]) -> dict[str, str]:
        """Attach native shortDescription ONCE per newly observed item identifier."""
        new_descs: dict[str, str] = {}
        ids_needing_fetch: list[tuple[int, str, str]] = []

        def inspect_entry(it: dict[str, Any]) -> None:
            ident = str(it.get("identifier") or "").strip()
            if not ident or ident in self.seen_item_identifiers:
                return
            self.seen_item_identifiers.add(ident)
            short_d = str(it.get("shortDescription") or "").strip()
            long_d = str(it.get("longDescription") or "").strip()
            if short_d or long_d:
                desc_text = f"{short_d} {long_d}".strip()
                new_descs[f"{it.get('name') or ident} ({ident})"] = desc_text[:240]
            else:
                uid = it.get("uniqueId")
                if uid is not None and int(uid) > 0:
                    ids_needing_fetch.append((int(uid), ident, str(it.get("name") or ident)))

        invs = state.get("inventories") or {}
        if isinstance(invs, dict):
            for items in invs.values():
                if isinstance(items, list):
                    for it in items:
                        if isinstance(it, dict):
                            inspect_entry(it)

        opps = state.get("opportunities") or {}
        if isinstance(opps, dict):
            for bucket in ("activatableItems", "undeployedSpecialItems"):
                for it in opps.get(bucket) or []:
                    if isinstance(it, dict):
                        inspect_entry(it)

        if ids_needing_fetch and self.bridge_client is not None:
            batch = ids_needing_fetch[:8]
            try:
                res = self.bridge_client.get_descriptions([x[0] for x in batch])
                if res.get("ok"):
                    raw_items = res.get("items") or res.get("descriptions") or []
                    by_id = {
                        int(entry["uniqueId"]): entry
                        for entry in raw_items
                        if isinstance(entry, dict) and entry.get("uniqueId") is not None
                    }
                    for uid, ident, name in batch:
                        entry = by_id.get(uid)
                        if not entry:
                            continue
                        sd = str(entry.get("shortDescription") or "").strip()
                        ld = str(entry.get("longDescription") or "").strip()
                        text = f"{sd} {ld}".strip()
                        if text:
                            new_descs[f"{name} ({ident})"] = text[:240]
            except Exception:
                pass

        return new_descs

    def build_user_prompt(
        self,
        state: dict[str, Any],
        memory: RunMemory | None = None,
        watchdog: WatchdogStatus | None = None,
        *,
        drained_texts: list[str] | None = None,
        strategy_window: str | None = None,
    ) -> str:
        payload: dict[str, Any] = {
            "state": compact_state_for_llm(state),
        }
        new_descs = self._discover_new_item_descriptions(state)
        if new_descs:
            payload["newItemDescriptions"] = new_descs
        if drained_texts:
            payload["drainedTexts"] = drained_texts[-12:]
        if strategy_window:
            payload["strategyWindow"] = strategy_window
        if memory is not None:
            payload["memory"] = memory.build_prompt_summary()
        if watchdog is not None and watchdog.hint:
            payload["watchdogHint"] = watchdog.hint
        return json.dumps(payload, ensure_ascii=False)

    def _call_chat_completions(self, messages: list[dict[str, str]]) -> str:
        headers = {"Content-Type": "application/json"}
        if self.api_key:
            headers["Authorization"] = f"Bearer {self.api_key}"

        body: dict[str, Any] = {
            "model": self.model,
            "messages": messages,
            "temperature": self.temperature,
        }
        if self._supports_json_mode:
            body["response_format"] = {"type": "json_object"}

        resp = self._client.post("/chat/completions", headers=headers, json=body)

        if resp.status_code == 400 and self._supports_json_mode:
            self._supports_json_mode = False
            body.pop("response_format", None)
            resp = self._client.post("/chat/completions", headers=headers, json=body)

        resp.raise_for_status()
        data = resp.json()
        choices = data.get("choices") or []
        if not choices:
            raise ValueError(f"LLM returned no choices: {data}")
        message = choices[0].get("message") or {}
        content = message.get("content")
        if isinstance(content, list):
            content = "".join(
                str(part.get("text", "")) for part in content if isinstance(part, dict)
            )
        return str(content or "")

    def decide(
        self,
        state: dict[str, Any],
        memory: RunMemory | None = None,
        watchdog: WatchdogStatus | None = None,
        *,
        drained_texts: list[str] | None = None,
        strategy_window: str | None = None,
    ) -> Decision:
        user_msg = self.build_user_prompt(
            state,
            memory,
            watchdog,
            drained_texts=drained_texts,
            strategy_window=strategy_window,
        )
        messages = [
            {"role": "system", "content": self.system_prompt},
            {"role": "user", "content": user_msg},
        ]

        wiki_used = False
        last_err: Exception | None = None
        for _attempt in range(3):
            try:
                raw = self._call_chat_completions(messages)
                obj = _extract_json_object(raw)

                # Support 1 automatic in-turn local wiki lookup + re-ask!
                wiki_q = str(obj.get("wiki_query") or obj.get("wikiQuery") or "").strip()
                has_action = bool(obj.get("action") or obj.get("actions"))
                if wiki_q and not has_action and not wiki_used:
                    wiki_used = True
                    wiki_res = search_wiki(wiki_q, max_chars=2200)
                    messages.append({"role": "assistant", "content": raw})
                    messages.append(
                        {
                            "role": "user",
                            "content": (
                                f"【本地百科查询结果：{wiki_q}】\n{wiki_res.get('text') or '未找到匹配条目'}\n\n"
                                "请结合以上客观规则，直接输出包含 `action`（或 `actions`）的严格 JSON 决策（本步不再查百科）。"
                            ),
                        }
                    )
                    continue

                return parse_llm_decision(raw)
            except Exception as exc:
                last_err = exc
                messages.append(
                    {
                        "role": "user",
                        "content": (
                            f"上一次输出解析失败（{exc}）。请严格只返回一个合法的 JSON 对象，"
                            '包含 "thought", "plan_note", "build_plan", "action", "params"（或 "actions"）。'
                        ),
                    }
                )
        raise RuntimeError(f"LLM decision failed after retry: {last_err}") from last_err

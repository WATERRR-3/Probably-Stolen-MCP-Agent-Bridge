"""Single-invocation CLI helper for live play of Probably Stolen (深空当铺) over HTTP bridge v1.0.0."""

from __future__ import annotations

import argparse
import json
import os
import sys
import time
from datetime import datetime
from pathlib import Path
from typing import Any, Sequence

ROOT_DIR = Path(__file__).resolve().parent
if str(ROOT_DIR) not in sys.path:
    sys.path.insert(0, str(ROOT_DIR))

from auto_player.bridge_client import BridgeClient, DEFAULT_BRIDGE_URL  # noqa: E402
from auto_player.wiki import search_wiki  # noqa: E402

JOURNAL_PATH = ROOT_DIR / "play_journal.md"


def _configure_utf8_stdio() -> None:
    for stream in (sys.stdout, sys.stderr):
        reconfigure = getattr(stream, "reconfigure", None)
        if callable(reconfigure):
            try:
                reconfigure(encoding="utf-8", errors="replace")
            except Exception:
                pass


def parse_scalar(raw: str) -> Any:
    """Convert CLI string value into bool, None, int list, int, float, or str."""
    val = raw.strip()
    low = val.lower()
    if low == "true":
        return True
    if low == "false":
        return False
    if low in {"null", "none"}:
        return None
    if "," in val:
        parts = [p.strip() for p in val.split(",") if p.strip() != ""]
        if parts:
            try:
                return [int(p) for p in parts]
            except ValueError:
                pass
    try:
        return int(val)
    except ValueError:
        pass
    try:
        return float(val)
    except ValueError:
        pass
    return val


def parse_kv_pairs(pairs: Sequence[str]) -> dict[str, Any]:
    params: dict[str, Any] = {}
    for item in pairs:
        if "=" not in item:
            raise ValueError(f"Expected key=val pair, got: {item!r}")
        k, v = item.split("=", 1)
        key = k.strip()
        if not key:
            raise ValueError(f"Empty parameter key in: {item!r}")
        params[key] = parse_scalar(v)
    return params


def parse_batch_spec(spec: str) -> tuple[str, dict[str, Any]]:
    """Parse 'action' or 'action:k=v,k2=v2' (supports comma-separated int lists like toggles=1,3)."""
    if ":" not in spec:
        return spec.strip(), {}
    action, raw_params = spec.split(":", 1)
    action = action.strip()
    if not raw_params.strip():
        return action, {}

    tokens = raw_params.split(",")
    merged: list[str] = []
    for tok in tokens:
        if "=" in tok or not merged:
            merged.append(tok)
        else:
            merged[-1] = merged[-1] + "," + tok
    return action, parse_kv_pairs(merged)


def _fmt_num(val: Any) -> str:
    if isinstance(val, float):
        return f"{val:.0f}" if val.is_integer() else f"{val:.2f}"
    return str(val)


def _fmt_prob(val: Any) -> str:
    try:
        f = float(val)
    except (TypeError, ValueError):
        return str(val)
    pct = f * 100.0 if f <= 1.0 else f
    return f"{pct:.0f}%"


def print_offers_and_bargain(state: dict[str, Any]) -> None:
    nego = state.get("negotiation") or {}
    offers = nego.get("counterItemOffers") or []
    if offers or nego.get("isOpen"):
        page = nego.get("stockPage", 0)
        page_cnt = nego.get("stockPageCount", 0)
        page_str = f" | page={page + 1}/{page_cnt}" if page_cnt and page_cnt > 1 else ""
        print(
            f"Negotiation: open={nego.get('isOpen')} sel=#{nego.get('currentNegotiatedItemId')} "
            f"afford={nego.get('canClientAfford')} multiSell={_fmt_num(nego.get('multiSellValue', 0))}"
            f"{page_str}"
        )
        for o in offers:
            if not isinstance(o, dict):
                continue
            reason = f" [NO: {o['notBuyingReason']}]" if o.get("notBuyingReason") else ""
            print(
                f"  - [{o.get('container')}] #{o.get('uniqueId')} {o.get('name')} => "
                f"offer={_fmt_num(o.get('finalOfferValue'))}{reason}"
            )

    bargain = state.get("bargain") or {}
    if bargain.get("isOpen"):
        chances = bargain.get("chances") or {}
        if chances:
            parts: list[str] = []
            for kind, data in chances.items():
                if isinstance(data, list):
                    tiers = "/".join(
                        f"{e.get('percent')}%({_fmt_prob(e.get('successChance'))}ok,{_fmt_prob(e.get('leaveChance'))}lv)"
                        for e in data
                        if isinstance(e, dict)
                    )
                    parts.append(f"{kind}:[{tiers}]")
                elif isinstance(data, dict):
                    parts.append(
                        f"{kind}:({_fmt_prob(data.get('successChance'))}ok,{_fmt_prob(data.get('leaveChance'))}lv)"
                    )
            print("Bargain: " + " | ".join(parts))
        else:
            print("Bargain: open (no available bargain options)")


def print_status(state: dict[str, Any]) -> None:
    if not state.get("ok"):
        print(f"[ERROR] {state.get('error', state)}")
        return

    scene = state.get("scene", "unknown")
    if scene == "main_menu":
        menu = state.get("mainMenu") or {}
        print(
            f"=== MAIN MENU | save={menu.get('hasPreviousSave')} | modPanel={menu.get('modPanelOpen')} | "
            f"avail={state.get('availableActions', [])} ==="
        )
        return

    store = state.get("store") or {}
    day_val = store.get("day")
    weekday = store.get("weekdayName")
    if day_val is not None:
        day_str = f"Day {day_val} ({weekday})" if weekday else f"Day {day_val}"
    else:
        date = store.get("date") or {}
        day_str = f"Day {date.get('day', '?')}"

    print(
        f"=== {day_str} | {scene}/{store.get('storeState')} | Cash={_fmt_num(store.get('cash', 0))} "
        f"| Favor={_fmt_num(store.get('wildFavor', 0))} | Rent={_fmt_num(store.get('rentValue', 0))}({store.get('dayUntilRent', '?')}d) "
        f"| Loan={_fmt_num(store.get('loanValue', 0))}({store.get('dayUntilLoan', '?')}d) "
        f"| NextClient={store.get('canNextClient')} ==="
    )

    att = store.get("attractiveness")
    if isinstance(att, dict) or store.get("garbageLevel") is not None:
        att_cur = att.get("current") if isinstance(att, dict) else "?"
        att_base = att.get("base") if isinstance(att, dict) else "?"
        norm_cnt = att.get("normalCustomerCount") if isinstance(att, dict) else "?"
        print(
            f"Shop: Att={att_cur}/{att_base} (normClients={norm_cnt}) | "
            f"Garbage={store.get('garbageLevel', '?')} | Vandalized={store.get('isVandalized', False)} | "
            f"UninsuredDays={store.get('dayWithoutInsurance', 0)} | Power={store.get('isPowerOn', True)}"
        )

    reps = store.get("reputations")
    if isinstance(reps, list) and reps:
        rep_parts = []
        for r in reps:
            if not isinstance(r, dict):
                continue
            val = r.get("reputation")
            if val is None:
                continue
            st_lbl = f"({r.get('status')})" if r.get("status") else ""
            rep_parts.append(f"{r.get('factionDisplay') or r.get('factionId')}={val}{st_lbl}")
        if rep_parts:
            print("Reputation: " + " | ".join(rep_parts))

    showcase_meta = store.get("showcase")
    if isinstance(showcase_meta, dict):
        preds_raw = showcase_meta.get("predictions") or []
        preds_fmt = [
            f"{p.get('label') or p.get('clientId')}({p.get('chance')}%)" if isinstance(p, dict) else str(p)
            for p in preds_raw
        ]
        print(
            f"Showcase: merch={showcase_meta.get('hasMerchandise')} "
            f"contraband={showcase_meta.get('seriousContraband')} "
            f"predictions={preds_fmt}"
        )

    services = store.get("services")
    if isinstance(services, list) and services:
        unlocked_svcs = [s for s in services if isinstance(s, dict) and s.get("unlocked")]
        if unlocked_svcs:
            s_parts = [
                f"{s.get('id')}={'ON' if s.get('isUsing') else 'off'}({_fmt_num(s.get('cost', 0))})"
                for s in unlocked_svcs
            ]
            print(
                f"Services (total={_fmt_num(store.get('servicesTotalActiveCost', 0))}, "
                f"afford={store.get('canAffordActiveServices', True)}): " + ", ".join(s_parts)
            )

    wild = state.get("wildNetwork")
    if isinstance(wild, dict):
        ready_items = wild.get("affordableReady") or []
        ready_fmt = [
            f"{u.get('id')}({u.get('cost')})" if isinstance(u, dict) else str(u)
            for u in ready_items[:8]
        ]
        if ready_fmt or wild.get("readyCount"):
            print(f"WildNetwork: ready={wild.get('readyCount', len(ready_fmt))} affordable={ready_fmt}")

    active_modals = state.get("activeModals") or []
    modals = state.get("modals") or {}
    if active_modals:
        print(f"Modals: {active_modals}")
        for m in active_modals:
            detail = modals.get(m)
            if isinstance(detail, dict):
                compact_detail = {k: v for k, v in detail.items() if k != "open" and v not in (None, "", [])}
                if compact_detail:
                    print(f"  modal[{m}]: {json.dumps(compact_detail, ensure_ascii=False)}")

    avail = state.get("availableActions") or []
    if avail:
        print(f"Available: {', '.join(str(a) for a in avail)}")

    client = state.get("client")
    if isinstance(client, dict) and client:
        mode = "BUYING" if client.get("isBuying") else ("SELLING" if client.get("isSelling") else "SPECIAL")
        budget_str = f" budget={_fmt_num(client.get('budget'))}" if client.get("useBudget") else ""
        ws_str = f" wholesale(-{_fmt_prob(client.get('wholesaleDiscount'))})" if client.get("isOfferWholesale") else ""
        var_str = " [VARIETY]" if client.get("isRequireVariety") else ""
        aug_str = f" [AUG tell={client.get('augIdleTell')}]" if client.get("isAug") else ""
        done_str = " [COMPLETE]" if client.get("isBusinessComplete") else ""
        print(
            f"Client: {client.get('displayName')} ({client.get('identifier')}, {client.get('faction')}) "
            f"[{mode}{budget_str}{ws_str}{var_str}{aug_str}{done_str}] dismissable={client.get('dismissable')}"
        )
        if client.get("buyingTags") or client.get("buyingIds") or client.get("blacklistTags"):
            print(
                f"  wants: tags={client.get('buyingTags', [])} ids={client.get('buyingIds', [])} "
                f"black={client.get('blacklistTags', [])}"
            )

    sec = state.get("security") or {}
    sec_flags = [
        k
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
        if sec.get(k)
    ]
    if sec_flags or sec.get("dayUntilInspection") is not None or sec.get("evidenceLevel"):
        print(
            f"Security: flags={sec_flags} | canReport={sec.get('canReportClient')} "
            f"reward={sec.get('reportReward')} inspIn={sec.get('dayUntilInspection')} "
            f"evidence={sec.get('evidenceLevel')} bribe={sec.get('bribeAmount')}"
        )

    for label, dlg in (("Dialogue", state.get("dialogue")), ("PhoneDialogue", (state.get("phone") or {}).get("dialogue"))):
        if isinstance(dlg, dict) and dlg.get("isActive"):
            speaker = dlg.get("speaker") or "?"
            text = dlg.get("clientText") or dlg.get("plainText") or dlg.get("secText") or dlg.get("playerText") or ""
            print(f"{label} [{speaker}]: {text.strip()}")
            for ch in dlg.get("choices") or []:
                if isinstance(ch, dict):
                    lock = "" if ch.get("interactable", True) else " [LOCKED]"
                    print(f"  choice[{ch.get('index')}]: {ch.get('text')}{lock}")

    print_offers_and_bargain(state)

    ins = state.get("inspection") or {}
    if ins.get("isOpen") or ins.get("itemAnalysis") or (ins.get("waterScanner") or {}).get("isOpen") or (ins.get("chemScanner") or {}).get("isOpen"):
        print(
            f"Inspection: open={ins.get('isOpen')} item=#{ins.get('currentItemId')} "
            f"confrontLocked={ins.get('isConfrontLocked')} appraisal={ins.get('appraisalPanelOpen')}"
        )
        if ins.get("itemAnalysis"):
            print(f"  analysis: {json.dumps(ins['itemAnalysis'], ensure_ascii=False)}")
        ws = ins.get("waterScanner") or {}
        if ws.get("isOpen"):
            print(f"  waterScanner: {json.dumps(ws, ensure_ascii=False)}")
        cs = ins.get("chemScanner") or {}
        if cs.get("isOpen"):
            print(f"  chemScanner: {json.dumps(cs, ensure_ascii=False)}")

    afterhour = state.get("afterhour") or {}
    if afterhour.get("isOutside") or afterhour.get("mapOpen") or (store.get("storeState") == "CLOSED" and afterhour.get("visitLeftTonight")):
        print(
            f"Afterhour: outside={afterhour.get('isOutside')} mapOpen={afterhour.get('mapOpen')} "
            f"loc={afterhour.get('currentLocation')} visitsLeft={afterhour.get('visitLeftTonight')}"
        )

    invs = state.get("inventories") or {}
    if isinstance(invs, dict):
        non_empty = [(k, v) for k, v in invs.items() if isinstance(v, list) and v]
        if non_empty:
            print("Inventories:")
            for cname, items in non_empty:
                print(f"  [{cname}] ({len(items)}):")
                for it in items:
                    if not isinstance(it, dict):
                        continue
                    owned_tag = "OWN" if it.get("isOwned") else "CLI"
                    extra_tags = []
                    if it.get("isContraband"):
                        extra_tags.append("CONTRABAND")
                    if it.get("isConcealed"):
                        extra_tags.append("HIDDEN")
                    if it.get("isMislabelled"):
                        extra_tags.append("MISLABEL")
                    extra_str = f" <{','.join(extra_tags)}>" if extra_tags else ""
                    feats_raw = it.get("features") or []
                    feats_str = ""
                    if feats_raw:
                        flist = []
                        for f in feats_raw:
                            if not isinstance(f, dict):
                                continue
                            disp = f.get("actualDisplay") or f.get("display") or f.get("publicDisplay") or f.get("identifier")
                            mod = f.get("currentValueMod") if "currentValueMod" in f else f.get("valueMod")
                            flist.append(f"{disp}({mod:+.2f})" if isinstance(mod, (int, float)) and abs(mod) > 1e-4 else str(disp))
                        if flist:
                            feats_str = " | feat=" + ", ".join(flist)
                    types = it.get("itemTypes") or []
                    types_str = f" | types={types}" if types else ""
                    qty = f" x{it.get('unitCount')}" if int(it.get("unitCount") or 1) > 1 else ""
                    true_val_str = f" true={_fmt_num(it['trueValue'])}" if it.get("trueValue") is not None else ""
                    print(
                        f"    #{it.get('uniqueId')} {it.get('name')}{qty} [{owned_tag}]{extra_str} "
                        f"val={_fmt_num(it.get('unitValue', 0))}{true_val_str} "
                        f"nego={_fmt_num(it.get('negotiatedValue', 0))} "
                        f"bought={_fmt_num(it.get('boughtPrice', 0))}{types_str}{feats_str}"
                    )

    if state.get("sectionErrors"):
        print(f"SectionErrors: {json.dumps(state['sectionErrors'], ensure_ascii=False)}")


def _active_dialogue_info(state: dict[str, Any]) -> tuple[str | None, dict[str, Any] | None]:
    active_modals = set(state.get("activeModals") or [])
    pdlg = (state.get("phone") or {}).get("dialogue")
    if "phone_dialogue" in active_modals or (isinstance(pdlg, dict) and pdlg.get("isActive")):
        return "phone", pdlg if isinstance(pdlg, dict) else {"isActive": True, "isChoice": False}
    dlg = state.get("dialogue")
    if isinstance(dlg, dict) and dlg.get("isActive"):
        return "store", dlg
    return None, None


def _drain_dialogue(bridge: BridgeClient, *, max_lines: int = 20, delay: float = 0.4) -> int:
    seen: set[tuple[str, str]] = set()
    advanced = 0
    for _ in range(max_lines):
        st = bridge.get_state(inventories=False, dialogue=True, extended=True, compact=True)
        if not st.get("ok"):
            break
        kind, dlg = _active_dialogue_info(st)
        if not kind or not dlg:
            break

        speaker = str(dlg.get("speaker") or kind)
        text = str(
            dlg.get("clientText")
            or dlg.get("plainText")
            or dlg.get("secText")
            or dlg.get("playerText")
            or ""
        ).strip()
        if text and (speaker, text) not in seen:
            seen.add((speaker, text))
            print(f"  [{speaker}] {text}")

        if dlg.get("isChoice"):
            print("  (Stopped at dialogue choice)")
            break

        act = "advance_phone_dialogue" if kind == "phone" else "advance_dialogue"
        res = bridge.execute_action(act)
        if not res.get("ok"):
            print(f"  [advance err] {res.get('error')}")
            break
        advanced += 1
        if delay > 0:
            time.sleep(delay)
    return advanced


def cmd_status(bridge: BridgeClient, args: argparse.Namespace) -> int:
    st = bridge.get_state(
        inventories=True,
        dialogue=True,
        extended=True,
        compact=not args.full,
        sections=args.sections,
    )
    print_status(st)
    return 0 if st.get("ok") else 1


def cmd_nested(bridge: BridgeClient, args: argparse.Namespace) -> int:
    res = bridge.get_nested_containers(root=args.root, only_containers=args.only_containers)
    print(json.dumps(res, ensure_ascii=False, indent=2))
    return 0 if res.get("ok") else 1


def cmd_catalog(bridge: BridgeClient, args: argparse.Namespace) -> int:
    res = bridge.get_catalog(scope=args.scope)
    print(json.dumps(res, ensure_ascii=False, indent=2))
    return 0 if res.get("ok") else 1


def cmd_logs(bridge: BridgeClient, args: argparse.Namespace) -> int:
    res = bridge.get_logs(
        dialog_limit=args.dialog_limit,
        include_news=not args.no_news,
        include_sec_record=not args.no_sec,
    )
    print(json.dumps(res, ensure_ascii=False, indent=2))
    return 0 if res.get("ok") else 1


def cmd_services(bridge: BridgeClient, args: argparse.Namespace) -> int:
    if args.service_id and args.state:
        enabled = args.state.lower() in {"on", "true", "1", "yes"}
        res = bridge.execute_action("set_nightly_service", {"id": args.service_id, "enabled": enabled})
        print(f"set_nightly_service({args.service_id}, {enabled}): ok={res.get('ok')} {res.get('message') or res.get('error', '')}")
        if not res.get("ok"):
            return 1
    st = bridge.get_state(inventories=False, dialogue=False, extended=True, compact=True)
    if not st.get("ok"):
        print_status(st)
        return 1
    store = st.get("store") or {}
    for s in store.get("services") or []:
        if not isinstance(s, dict):
            continue
        flag = "ON" if s.get("isUsing") else "off"
        lock = " [MANDATORY]" if s.get("isMandatory") else (" [COOLDOWN]" if s.get("onCooldown") else "")
        unlk = "" if s.get("unlocked") else " [LOCKED]"
        print(f"  {s.get('id')}: {flag} | cost={s.get('cost')} | {s.get('name', '')}{lock}{unlk}")
    print(f"Total active cost: {store.get('servicesTotalActiveCost')} | cash={store.get('cash')} | afford={store.get('canAffordActiveServices')}")
    return 0


def cmd_wild(bridge: BridgeClient, args: argparse.Namespace) -> int:
    if args.buy:
        res = bridge.execute_action("buy_wild_upgrade", {"id": args.buy})
        print(f"buy_wild_upgrade({args.buy}): ok={res.get('ok')} {res.get('message') or res.get('error', '')}")
        return 0 if res.get("ok") else 1
    res = bridge.get_catalog(scope="wild_upgrades")
    if not res.get("ok"):
        print(json.dumps(res, ensure_ascii=False))
        return 1
    upgrades = (
        (res.get("wildNetwork") or {}).get("upgrades")
        or res.get("wildUpgrades")
        or res.get("upgrades")
        or []
    )
    for u in upgrades:
        if not isinstance(u, dict):
            continue
        if args.ready_only and (not u.get("isReady") or u.get("isUnlocked")):
            continue
        tag = "UNLOCKED" if u.get("isUnlocked") else ("READY" if u.get("isReady") else "LOCKED")
        print(f"  [{tag}] {u.get('id')} ({u.get('cost')}cr) - {u.get('title', '')}: {u.get('description', '')}")
    return 0


def cmd_talk(bridge: BridgeClient, args: argparse.Namespace) -> int:
    _drain_dialogue(bridge, max_lines=args.max_lines, delay=args.delay)
    st = bridge.get_state(inventories=True, dialogue=True, extended=True, compact=True)
    print_status(st)
    return 0 if st.get("ok") else 1


def cmd_next(bridge: BridgeClient, _args: argparse.Namespace) -> int:
    st = bridge.get_state(inventories=False, dialogue=True, extended=True, compact=True)
    if not st.get("ok"):
        print_status(st)
        return 1

    store = st.get("store") or {}
    old_client = (st.get("client") or {}).get("displayName") if isinstance(st.get("client"), dict) else None

    if store.get("isClientPresent") and store.get("canDismissClient", True):
        res = bridge.execute_action("dismiss_client", {"callNext": True})
        print(f"Action dismiss_client(callNext=True): ok={res.get('ok')} {res.get('message') or res.get('error', '')}")
    elif store.get("canNextClient"):
        res = bridge.execute_action("call_next_client")
        print(f"Action call_next_client: ok={res.get('ok')} {res.get('message') or res.get('error', '')}")
    else:
        print("No client to dismiss and canNextClient=False.")

    deadline = time.monotonic() + 4.0
    while time.monotonic() < deadline:
        time.sleep(0.35)
        cur = bridge.get_state(inventories=False, dialogue=True, extended=True, compact=True)
        if not cur.get("ok"):
            break
        c_store = cur.get("store") or {}
        c_name = (cur.get("client") or {}).get("displayName") if isinstance(cur.get("client"), dict) else None
        kind, _ = _active_dialogue_info(cur)
        if kind is not None:
            break
        if c_store.get("isClientPresent") and (c_name != old_client or old_client is None):
            break
        if not c_store.get("isClientPresent") and not c_store.get("canNextClient"):
            break

    _drain_dialogue(bridge, max_lines=20, delay=0.4)
    final_st = bridge.get_state(inventories=True, dialogue=True, extended=True, compact=True)
    print_status(final_st)
    return 0 if final_st.get("ok") else 1


def cmd_act(bridge: BridgeClient, args: argparse.Namespace) -> int:
    try:
        params = parse_kv_pairs(args.params)
    except ValueError as exc:
        print(f"[PARAM ERROR] {exc}", file=sys.stderr)
        return 2

    res = bridge.execute_action(args.action_name, params or None)
    data_str = f" data={json.dumps(res['data'], ensure_ascii=False)}" if res.get("data") else ""
    print(
        f"Action {args.action_name}({params}): ok={res.get('ok')} "
        f"{res.get('message') or res.get('error', '')}{data_str}"
    )
    time.sleep(0.6)
    _drain_dialogue(bridge, max_lines=20, delay=0.4)
    st = bridge.get_state(inventories=True, dialogue=True, extended=True, compact=True)
    print_status(st)
    return 0 if res.get("ok") else 1


def cmd_move(bridge: BridgeClient, args: argparse.Namespace) -> int:
    overall_ok = True
    for uid in args.ids:
        res = bridge.execute_action("move_item", {"uniqueId": uid, "target": args.target})
        if not res.get("ok"):
            overall_ok = False
        print(
            f"Move #{uid} -> {args.target}: ok={res.get('ok')} "
            f"{res.get('message') or res.get('error', '')}"
        )
    time.sleep(0.4)
    st = bridge.get_state(inventories=True, dialogue=False, extended=False, compact=True)
    if st.get("ok"):
        print_offers_and_bargain(st)
    else:
        print_status(st)
    return 0 if overall_ok else 1


def cmd_inspect(bridge: BridgeClient, args: argparse.Namespace) -> int:
    overall_ok = True
    for uid in args.ids:
        res = bridge.execute_action("inspect_item", {"uniqueId": uid})
        if not res.get("ok"):
            overall_ok = False
            print(f"Inspect #{uid}: ERR {res.get('error')}")
            continue

        analysis = (res.get("data") or {}).get("analysis")
        if analysis is None:
            st_ins = bridge.get_state(inventories=False, dialogue=False, extended=True, compact=True)
            analysis = (st_ins.get("inspection") or {}).get("itemAnalysis")

        print(f"Inspect #{uid} analysis: {json.dumps(analysis, ensure_ascii=False)}")

        issue_toggles = [int(x) for x in ((analysis or {}).get("issueToggles") or [])]
        if args.confront and issue_toggles:
            # Always confront with a SINGLE toggle (game checks only the last-selected toggle!)
            cres = bridge.execute_action("confront_item", {"uniqueId": uid, "toggles": [issue_toggles[0]]})
            if not cres.get("ok"):
                overall_ok = False
            print(
                f"Confront #{uid} toggle={issue_toggles[0]}: ok={cres.get('ok')} "
                f"{cres.get('message') or cres.get('error', '')}"
            )
            time.sleep(0.4)
            _drain_dialogue(bridge, max_lines=20, delay=0.4)

        bridge.execute_action("close_inspection")
        time.sleep(0.25)

    st = bridge.get_state(inventories=True, dialogue=True, extended=True, compact=True)
    if st.get("ok"):
        print_offers_and_bargain(st)
    else:
        print_status(st)
    return 0 if overall_ok else 1


def cmd_batch(bridge: BridgeClient, args: argparse.Namespace) -> int:
    overall_ok = True
    for spec in args.specs:
        try:
            act_name, params = parse_batch_spec(spec)
        except ValueError as exc:
            print(f"[SPEC ERROR] {exc}", file=sys.stderr)
            return 2

        res = bridge.execute_action(act_name, params or None)
        ok = bool(res.get("ok"))
        if not ok:
            overall_ok = False
        print(f"Batch {act_name}({params}): ok={ok} {res.get('message') or res.get('error', '')}")
        time.sleep(0.4)

    _drain_dialogue(bridge, max_lines=10, delay=0.35)
    st = bridge.get_state(inventories=True, dialogue=True, extended=True, compact=True)
    print_status(st)
    return 0 if overall_ok else 1


def cmd_wiki(_bridge: BridgeClient | None, args: argparse.Namespace) -> int:
    q = " ".join(args.query).strip()
    res = search_wiki(q, max_chars=args.max_chars)
    if not res.get("ok"):
        print(f"[WIKI ERROR] {res.get('error')}", file=sys.stderr)
        return 1
    print(res.get("text") or "(No matches)")
    return 0


def cmd_opps(bridge: BridgeClient, _args: argparse.Namespace) -> int:
    st = bridge.get_state(compact=True, sections="core,opportunities", include_descriptions=True)
    if not st.get("ok"):
        print_status(st)
        return 1
    print(json.dumps(st.get("opportunities") or {}, ensure_ascii=False, indent=2))
    return 0


def cmd_desc(bridge: BridgeClient, args: argparse.Namespace) -> int:
    res = bridge.get_descriptions(args.ids)
    print(json.dumps(res, ensure_ascii=False, indent=2))
    return 0 if res.get("ok") else 1


def cmd_journal(_bridge: BridgeClient | None, args: argparse.Namespace) -> int:
    note = " ".join(args.note).strip()
    if not note:
        print("[ERROR] Journal note cannot be empty", file=sys.stderr)
        return 2
    stamp = datetime.now().strftime("%Y-%m-%d %H:%M")
    JOURNAL_PATH.parent.mkdir(parents=True, exist_ok=True)
    with JOURNAL_PATH.open("a", encoding="utf-8") as fh:
        fh.write(f"- [{stamp}] {note}\n")
    print(f"Appended to {JOURNAL_PATH.name}: [{stamp}] {note}")
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="play_cli.py",
        description="Lightweight single-invocation CLI for live Probably Stolen gameplay over HTTP bridge v1.0.0.",
    )
    parser.add_argument(
        "--bridge-url",
        default=os.environ.get("PROBABLY_STOLEN_BRIDGE_URL", DEFAULT_BRIDGE_URL),
        help=f"Local bridge URL (default: {DEFAULT_BRIDGE_URL})",
    )
    sub = parser.add_subparsers(dest="subcmd", required=True)

    p_status = sub.add_parser("status", help="Print compact high-signal game state summary")
    p_status.add_argument("--full", action="store_true", help="Disable compact=1")
    p_status.add_argument("--sections", default=None, help="Optional comma-separated sections filter")

    p_nested = sub.add_parser("nested", help="Inspect nested containers (smuggler bays, storage bays, gun slots, machines)")
    p_nested.add_argument("--root", default="all", help="Root container filter (default: all)")
    p_nested.add_argument("--only-containers", action="store_true", help="Only return container nodes")

    p_cat = sub.add_parser("catalog", help="Read semi-static catalog (wild_upgrades, commissary, services, new_game, difficulty)")
    p_cat.add_argument("scope", nargs="?", default="all", help="Catalog scope (default: all)")

    p_logs = sub.add_parser("logs", help="Read nightLogs, dialogue history, news, and criminal record")
    p_logs.add_argument("--dialog-limit", type=int, default=30, help="Max dialogue lines (default 30)")
    p_logs.add_argument("--no-news", action="store_true", help="Omit newspaper events")
    p_logs.add_argument("--no-sec", action="store_true", help="Omit criminal record")

    p_svc = sub.add_parser("services", help="List nightly services or toggle one (e.g. services JANITORIAL_SERVICE on)")
    p_svc.add_argument("service_id", nargs="?", default=None, help="Optional service ID to toggle")
    p_svc.add_argument("state", nargs="?", default=None, choices=("on", "off", "true", "false"), help="on or off")

    p_wild = sub.add_parser("wild", help="List Wild Network upgrades or buy one (--buy SHOWCASE_I)")
    p_wild.add_argument("--buy", default=None, help="Upgrade ID to purchase")
    p_wild.add_argument("--ready-only", action="store_true", help="Show only ready, not-yet-unlocked upgrades")

    p_talk = sub.add_parser("talk", help="Advance non-choice dialogue (up to 20 lines) and print status")
    p_talk.add_argument("--max-lines", type=int, default=20, help="Max dialogue lines to advance (default 20)")
    p_talk.add_argument("--delay", type=float, default=0.4, help="Seconds between dialogue advances (default 0.4)")

    sub.add_parser("next", help="Dismiss current client (or call next), wait for arrival, drain intro dialogue, print status")

    p_act = sub.add_parser("act", help="Execute a single bridge action with key=val params and print status")
    p_act.add_argument("action_name", help="Bridge action name (e.g. bargain, buy_item, sell_all, select_choice)")
    p_act.add_argument("params", nargs="*", help="Optional key=val params (e.g. type=markup percent=25 toggles=1)")

    p_move = sub.add_parser("move", help="Move one or more item uniqueIds to a target container")
    p_move.add_argument(
        "target",
        help="Target container (storage, showcase, front_counter, back_counter, back_counter_extra, hidden, trashcan, afterhour)",
    )
    p_move.add_argument("ids", nargs="+", type=int, help="One or more item uniqueIds")

    p_ins = sub.add_parser("inspect", help="Inspect item(s), optionally confront detected fakes, and print updated offers")
    p_ins.add_argument("--confront", action="store_true", help="Automatically confront using first detected issueToggle")
    p_ins.add_argument("ids", nargs="+", type=int, help="One or more item uniqueIds to inspect")

    p_batch = sub.add_parser("batch", help="Execute multiple action:k=v,k2=v2 steps sequentially and print status")
    p_batch.add_argument("specs", nargs="+", help="Action specs like select_item:uniqueId=202 buy_item")

    p_journal = sub.add_parser("journal", help="Append a timestamped entry to play_journal.md")
    p_journal.add_argument("note", nargs="+", help="Journal entry text")

    p_wiki = sub.add_parser("wiki", help="Search local objective game mechanics wiki (docs/rules_*.md)")
    p_wiki.add_argument("query", nargs="*", help="Chinese or English keywords (empty lists topic index)")
    p_wiki.add_argument("--max-chars", type=int, default=2500, help="Max output characters (default 2500)")

    sub.add_parser("opps", help="Show objective non-prescriptive opportunities section")

    p_desc = sub.add_parser("desc", help="Fetch native localized tooltips/descriptions for item uniqueIds")
    p_desc.add_argument("ids", nargs="+", type=int, help="One or more item uniqueIds")

    return parser


def main(argv: Sequence[str] | None = None) -> int:
    _configure_utf8_stdio()
    parser = build_parser()
    args = parser.parse_args(argv)

    if args.subcmd == "journal":
        return cmd_journal(None, args)
    if args.subcmd == "wiki":
        return cmd_wiki(None, args)

    dispatch = {
        "status": cmd_status,
        "nested": cmd_nested,
        "catalog": cmd_catalog,
        "logs": cmd_logs,
        "services": cmd_services,
        "wild": cmd_wild,
        "opps": cmd_opps,
        "desc": cmd_desc,
        "talk": cmd_talk,
        "next": cmd_next,
        "act": cmd_act,
        "move": cmd_move,
        "inspect": cmd_inspect,
        "batch": cmd_batch,
    }
    with BridgeClient(args.bridge_url) as bridge:
        return dispatch[args.subcmd](bridge, args)


if __name__ == "__main__":
    raise SystemExit(main())

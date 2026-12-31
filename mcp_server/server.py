"""MCP server bridging AI agents to Probably Stolen (深空当铺) local HTTP mod API (v1.0.0).

Supports two profiles controlled by `PROBABLY_STOLEN_MCP_PROFILE` or `--profile`:
- `lean` (default): Registers ONLY 2 tools (`read_game` with `readOnlyHint=True` and `play_actions`
  for atomic single/batch action execution) to minimize client permission prompts and token overhead.
- `legacy`: Registers `read_game` + `play_actions` PLUS all backward-compatible granular tools
  (original 22 tools + v1.0.0 subsystem tools), with `readOnlyHint=True` on all read tools.
"""

from __future__ import annotations

import argparse
import os
import sys
from pathlib import Path
from typing import Any, Literal, Sequence

import httpx
from mcp.server.mcpserver import MCPServer
from mcp.types import ToolAnnotations

ROOT_DIR = Path(__file__).resolve().parent.parent
if str(ROOT_DIR) not in sys.path:
    sys.path.insert(0, str(ROOT_DIR))

from auto_player.wiki import search_wiki  # noqa: E402

DEFAULT_BRIDGE_URL = "http://127.0.0.1:19876"
REQUEST_TIMEOUT_SECONDS = 5.0

READ_ONLY_ANNOTATIONS = ToolAnnotations(
    readOnlyHint=True,
    idempotentHint=True,
    openWorldHint=False,
)

ACTION_ANNOTATIONS = ToolAnnotations(
    readOnlyHint=False,
    destructiveHint=False,
    openWorldHint=False,
)

_CUSTOM_TRANSPORT: httpx.BaseTransport | None = None

ContainerName = Literal[
    "storage",
    "showcase",
    "front_counter",
    "back_counter",
    "back_counter_extra",
    "hidden",
    "trashcan",
    "afterhour",
]

InventoryQueryContainer = Literal[
    "all",
    "storage",
    "showcase",
    "front_counter",
    "back_counter",
    "back_counter_extra",
    "hidden",
    "trashcan",
    "afterhour",
]

ReadView = Literal[
    "state",
    "health",
    "nested",
    "catalog",
    "logs",
    "inventory",
    "client",
    "dialogue",
    "opportunities",
    "descriptions",
    "wiki",
]


def set_http_transport(transport: httpx.BaseTransport | None) -> None:
    """Optional hook for tests to inject an httpx.MockTransport without binding sockets."""
    global _CUSTOM_TRANSPORT
    _CUSTOM_TRANSPORT = transport


def _bridge_url() -> str:
    return os.environ.get("PROBABLY_STOLEN_BRIDGE_URL", DEFAULT_BRIDGE_URL).rstrip("/")


def _request(
    method: str,
    path: str,
    *,
    params: dict[str, Any] | None = None,
    json_body: dict[str, Any] | None = None,
) -> dict[str, Any]:
    url = f"{_bridge_url()}{path}"
    try:
        with httpx.Client(
            timeout=REQUEST_TIMEOUT_SECONDS,
            trust_env=False,
            transport=_CUSTOM_TRANSPORT,
        ) as client:
            resp = client.request(method, url, params=params, json=json_body)
            data = resp.json()
            if resp.status_code >= 400:
                return {
                    "ok": False,
                    "status": resp.status_code,
                    "error": data.get("error", resp.text) if isinstance(data, dict) else resp.text,
                }
            return data if isinstance(data, dict) else {"ok": True, "data": data}
    except httpx.ConnectError:
        return {
            "ok": False,
            "error": (
                f"Cannot connect to Probably Stolen bridge at {_bridge_url()}. "
                "Make sure the game is running and the 'Probably Stolen MCP Bridge' mod is enabled in the Mods menu."
            ),
        }
    except httpx.TimeoutException:
        return {
            "ok": False,
            "error": f"Request to {url} timed out after {REQUEST_TIMEOUT_SECONDS}s (is the game window frozen/loading?).",
        }
    except Exception as exc:
        return {"ok": False, "error": f"Bridge request failed: {exc}"}


def _action(action: str, params: dict[str, Any] | None = None) -> dict[str, Any]:
    body: dict[str, Any] = {"action": action}
    if params is not None:
        body["params"] = params
    return _request("POST", "/action", json_body=body)


# ==================== v1.0.0 Lean 2-Tool Core Functions ====================


def read_game(
    view: ReadView = "state",
    compact: bool = True,
    sections: str | None = None,
    container: InventoryQueryContainer = "all",
    root: str = "all",
    only_containers: bool = False,
    catalog_scope: str = "all",
    dialog_limit: int = 30,
    include_news: bool = True,
    include_sec_record: bool = True,
    include_appraisal_truth: bool = False,
    include_descriptions: bool = False,
    ids: list[int] | None = None,
    query: str = "",
    max_chars: int = 2500,
) -> dict[str, Any]:
    """Read structured game state or local objective wiki from Probably Stolen (read-only, zero side effects).

    Views:
    - "state": Core snapshot via GET /state (real day/weekday, cash, rent, loan, attractiveness,
      garbage, insurance, services, real faction reputations + perks, showcase predictions,
      client/negotiation/bargain[10/25/50/75], activeModals, availableActions, opportunities,
      inventoryHash, extended subsystems). Pass `include_descriptions=True` for native tooltips.
    - "opportunities": Objective non-prescriptive opportunities (`activatableItems`,
      `undeployedSpecialItems`, `machineAlerts`, `exchangeReady`, `wildAffordable`, `storeAlerts`).
    - "descriptions": On-demand native localized `shortDescription`/`longDescription`/`flavorText`
      for specific item `ids` via GET /descriptions?ids=...
    - "wiki": Local objective mechanics search over `docs/rules_*.md` (`query` supports Chinese & English).
    - "health": Bridge version, game version, supported endpoints, and autosave block status (GET /health).
    - "nested": Nested container tree (smuggler_bay*, storage_bay*, backpacks, dossier, gun 8 slots,
      machines, vending) and inspection concealment flags (GET /containers/nested).
    - "catalog": Semi-static catalogs (wild_upgrades, commissary, services, new_game, difficulty) via GET /catalog.
    - "logs": Morning/night logs, recent dialogue history, newspaper events, and criminal record (GET /logs).
    - "inventory": Items in one or all top-level containers (`container` param).
    - "client": Active customer profile, offers, bargain chances, security, and inspection state.
    - "dialogue": Current store dialogue and phone dialogue lines/choices.
    """
    if view == "wiki":
        return search_wiki(query, max_chars=max_chars)

    if view == "health":
        return _request("GET", "/health")

    if view == "descriptions":
        if not ids:
            return {"ok": False, "error": "ids list is required for view='descriptions'"}
        return _request("GET", "/descriptions", params={"ids": ",".join(str(int(x)) for x in ids)})

    if view == "opportunities":
        opp_params: dict[str, str] = {
            "compact": "1",
            "sections": "core,opportunities",
        }
        if include_descriptions:
            opp_params["includeDescriptions"] = "1"
        return _request("GET", "/state", params=opp_params)

    if view == "nested":
        return _request(
            "GET",
            "/containers/nested",
            params={
                "root": root,
                "onlyContainers": "1" if only_containers else "0",
            },
        )

    if view == "catalog":
        cat_params: dict[str, str] = {"scope": catalog_scope}
        if include_descriptions:
            cat_params["includeDescriptions"] = "1"
        return _request("GET", "/catalog", params=cat_params)

    if view == "logs":
        return _request(
            "GET",
            "/logs",
            params={
                "dialogLimit": str(max(1, int(dialog_limit))),
                "includeNews": "1" if include_news else "0",
                "includeSecRecord": "1" if include_sec_record else "0",
            },
        )

    if view == "inventory":
        inv_params: dict[str, str] = {
            "inventories": "1",
            "dialogue": "0",
            "extended": "0",
            "container": container,
            "compact": "1" if compact else "0",
        }
        if include_descriptions:
            inv_params["includeDescriptions"] = "1"
        snap = _request("GET", "/state", params=inv_params)
        if not snap.get("ok"):
            return snap
        return {
            "ok": True,
            "scene": snap.get("scene"),
            "container": container,
            "inventories": snap.get("inventories", {}),
        }

    if view == "client":
        params: dict[str, str] = {
            "inventories": "0",
            "dialogue": "0",
            "compact": "1" if compact else "0",
            "sections": sections or "core,client,trade,security,inspection,modals",
        }
        if include_appraisal_truth:
            params["includeAppraisalTruth"] = "1"
        if include_descriptions:
            params["includeDescriptions"] = "1"
        return _request("GET", "/state", params=params)

    if view == "dialogue":
        return _request(
            "GET",
            "/state",
            params={
                "inventories": "0",
                "dialogue": "1",
                "compact": "1" if compact else "0",
                "sections": sections or "core,dialogue,modals",
            },
        )

    # Default view == "state"
    state_params: dict[str, str] = {
        "compact": "1" if compact else "0",
        "inventories": "1",
        "dialogue": "1",
        "extended": "1",
    }
    if container and container != "all":
        state_params["container"] = container
    if sections:
        state_params["sections"] = sections
    if include_appraisal_truth:
        state_params["includeAppraisalTruth"] = "1"
    if include_descriptions:
        state_params["includeDescriptions"] = "1"
    return _request("GET", "/state", params=state_params)


def play_actions(
    actions: list[dict[str, Any]],
    stop_on_error: bool = True,
    include_state: bool = True,
    compact: bool = True,
    sections: str | None = None,
    drain_dialogue: bool = True,
) -> dict[str, Any]:
    """Execute one or more Probably Stolen game actions sequentially in a single round-trip.

    Each entry in `actions` is `{"action": "<name>", "params": {...}}` (`params` optional).
    Set `include_state=True` (default) to receive the updated game snapshot immediately.
    `drain_dialogue=True` (default in v1.1.0) automatically skips non-choice dialogue lines and
    returns `drainedTexts` so zero lore/plot text is lost while playing fast!

    Key action categories (v1.1.1 — see `availableActions` in `read_game` for live valid actions):
    - Speed, Macros & Dialogue Skip (v1.1.0+): set_time_scale({scale: 0.0..8.0}), finish_blackscreen,
      drain_dialogue({maxSteps?:25}), item_descriptions({ids?:int[],uniqueId?:int}),
      inspect_and_confront_all, auto_stock_showcase({maxItems?:6, includeBlackLamp?:false})
    - Black Lamp, Widgets, Hopper & Machine Specials (v1.1.1):
      set_black_lamp_target({uniqueId,target:"foodThief|pettyThief|thief"}),
      item_widgets({uniqueId}), machine_set_widget({uniqueId,kind:"radio_list|radio_button|slider|range_slider|tab",index?,value?,low?,high?,on?,tabIndex?}),
      item_configure({uniqueId}), hopper_action({op:"info|link|unlink|set_color|set_filter_list|run",uniqueId?,intakeId?,outletId?,color?,filterList?}),
      machine_special({uniqueId,op:"fridge_upgrade_storage|fridge_upgrade_power|bottle_printer_upgrade|deal_maker_activate|alarm_toggle_transmitter|turbo_boost|turbo_upgrade|turbo_feed|expand_module",targetMachineId?,upgradeItemId?})
    - Day & Main Menu: continue_game, start_day, open_shutter, close_shutter, end_day, confirm_yes,
      confirm_no, new_game|start_new_game({scenarioId,difficultyId?,perks?,skipIntro?,endlessMode?,disableTutorialHint?}),
      load_game, save_game, quit_to_menu, autosave_now
    - Economy, Services & Wild Network: set_nightly_service({id,enabled}), buy_wild_upgrade({id}),
      open_wild_network, close_wild_network, open_loan_panel, close_loan_panel, mortgage_action({op}),
      open_commissary, close_commissary, commissary_buy({identifier}), commissary_redeem_stamps,
      commissary_redeem_lottery, fill_request({id}), open_scratcher({uniqueId}), close_scratcher,
      scratch_all|scratch_ticket({uniqueId?,redeem?})
    - Clients, Dialogue & Trade: call_next_client, dismiss_client({callNext?}), advance_dialogue,
      select_choice({index}), select_item({uniqueId}), buy_item, buy_all, sell_item, sell_all,
      accept_offer, take_reward, wholesale, stock_next, stock_prev, barter_switch_page({offset}),
      bargain({type:"discount|markup|buying_markup|buying_discount|blackmail|threaten_aug", percent:10|25|50|75})
    - Inventory, Nested Containers & Item Interactions: move_item({uniqueId,target,amount?}),
      transfer_owned_to_storage, sort_inventory({target?}), move_to_nested|move_item_nested({itemId,targetContainerId,subInvIndex?,amount?}),
      take_from_nested|take_item_nested({containerId,itemId?,subInvIndex?,target?,amount?}), poster_toggle({pulled?}),
      item_target_item|item_target({sourceId,targetId}), item_activate({uniqueId}), item_toggle({uniqueId})
    - Inspection, Scanners, Appraisal & Security: inspect_item({uniqueId}), close_inspection,
      confront_item({uniqueId?,toggle?,toggles?,autoDetect?}), submit_appraisal({value}),
      appraisal_promote({accept?,permanent?}), appraisal_set_blacklist({itemTypeId,blocked?}),
      weigh_item({uniqueId?}), scan_water({uniqueId}), water_scanner_action({op}),
      scan_chem({uniqueId}), chem_scanner_action({op}), scan_plant({uniqueId}), close_plant_analyser,
      open_magnifier, close_magnifier, toggle_magnifier_zoom, magnifying_mode({op:"enter|exit|toggle_zoom"}),
      enter_shooting_mode, exit_shooting_mode, shooting_mode({enter}),
      shoot_client({confirm:true,allowInnocent?}), report_client({force?})
    - Modals & Fixtures: dismiss_modal({modal?,confirm?}), dismiss_tutorials, generic_confirm({confirm?}),
      close_news, close_escape_menu, confirm_close_shutter({confirm?}), game_over_continue,
      game_over_main_menu, close_run_summary, close_all_ui, select_response_choice({index}),
      close_response_window, open_pc, close_pc, open_news, open_notebook, close_notebook,
      open_calendar({tab?}), close_calendar, open_record, close_record, open_recorder, close_recorder,
      close_paper_ui, set_decoration({slotId?,decorationId?,layerId?,isOn?}), lamp_control({mode?})
    - Phone, Exchange & Afterhour: open_phone, close_phone, phone_call({number}), phone_hangup,
      advance_phone_dialogue, select_phone_choice({index}), open_exchange({uniqueId?}), close_exchange,
      exchange_accept({identifier,allowWildcard?}), exchange_transfer_buffer, sleep({confirm?}),
      open_map, close_map, go_outside({confirm?}), map_travel({locationId}), map_return({immediate?}),
      afterhour_scavenge, afterhour_leave_panel({panel?}), afterhour_commissary_trade
    - Machines, Gun Modding, Labeler & Vending: machine_toggle({uniqueId}), machine_activate({uniqueId}),
      machine_press_button({uniqueId,buttonIndex?|role?}), machine_move_to_slot({machineId,itemId,slotIndex?|role?}),
      machine_take_from_slot({machineId,itemId?,slotIndex?|role?,target?}), chem_finisher_open({machineId}),
      chem_finisher_craft({machineId?,recipeId}), chem_finisher_close, gun_mod_install({gunId,modItemId,slot}),
      gun_mod_remove({gunId,slot,target?}), gun_repair({gunId,materialId}), gun_disassemble({gunId,lossless?}),
      gun_frame_finish({frameId,partId}), labeler_rename({uniqueId,name}), labeler_open({uniqueId,blue?}),
      labeler_repeat, labeler_close, vending_collect_cash({fountain?}), vending_stock({itemId,fountainSlot?})
    """
    if not actions:
        return {"ok": False, "error": "actions list must not be empty"}

    if len(actions) == 1 and not include_state and not drain_dialogue:
        spec = actions[0]
        act_name = spec.get("action")
        if not act_name:
            return {"ok": False, "error": "Each action object must contain 'action'"}
        return _action(str(act_name), spec.get("params"))

    body: dict[str, Any] = {
        "actions": actions,
        "stopOnError": stop_on_error,
        "includeState": include_state,
        "compact": compact,
        "drainDialogue": drain_dialogue,
    }
    if sections:
        body["sections"] = sections

    res = _request("POST", "/actions", json_body=body)
    # Graceful fallback for older v0.1.0 builds without POST /actions
    if not res.get("ok") and res.get("status") == 404:
        results: list[dict[str, Any]] = []
        overall_ok = True
        for spec in actions:
            r = _action(str(spec.get("action", "")), spec.get("params"))
            results.append(r)
            if not r.get("ok"):
                overall_ok = False
                if stop_on_error:
                    break
        out: dict[str, Any] = {
            "ok": overall_ok,
            "executed": len(results),
            "total": len(actions),
            "results": results,
        }
        if include_state:
            out["state"] = read_game(view="state", compact=compact, sections=sections)
        return out
    return res


# ==================== Legacy Granular Tool Functions (Backward Compatible) ====================


def health_check() -> dict[str, Any]:
    """Check whether the Probably Stolen in-game MCP bridge mod is running and reachable."""
    return _request("GET", "/health")


def get_game_state(
    include_inventories: bool = True,
    include_dialogue: bool = True,
    include_extended: bool = True,
    compact: bool = False,
    sections: str | None = None,
    include_appraisal_truth: bool = False,
) -> dict[str, Any]:
    """Get a snapshot of the current game state (scene, store, cash, rent, reputations, client, negotiation, bargain, dialogue, inventories, activeModals, availableActions, and extended subsystems)."""
    params: dict[str, str] = {
        "inventories": "1" if include_inventories else "0",
        "dialogue": "1" if include_dialogue else "0",
    }
    if not include_extended:
        params["extended"] = "0"
    if compact:
        params["compact"] = "1"
    if sections:
        params["sections"] = sections
    if include_appraisal_truth:
        params["includeAppraisalTruth"] = "1"
    return _request("GET", "/state", params=params)


def get_inventory(container: InventoryQueryContainer = "all") -> dict[str, Any]:
    """Read items in one or all shop inventory containers (storage, showcase, counters, hidden, trashcan, afterhour)."""
    return read_game(view="inventory", compact=False, container=container)


def get_client_and_negotiation() -> dict[str, Any]:
    """Get the active customer profile, counter item offers, negotiation state, bargain chances, and security flags."""
    snap = _request("GET", "/state", params={"inventories": "0", "dialogue": "0"})
    if not snap.get("ok"):
        return snap
    out: dict[str, Any] = {
        "ok": True,
        "scene": snap.get("scene"),
        "storeState": (snap.get("store") or {}).get("storeState"),
        "cash": (snap.get("store") or {}).get("cash"),
        "client": snap.get("client"),
        "negotiation": snap.get("negotiation"),
        "bargain": snap.get("bargain"),
    }
    if "security" in snap:
        out["security"] = snap.get("security")
    if "activeModals" in snap:
        out["activeModals"] = snap.get("activeModals")
    return out


def get_dialogue() -> dict[str, Any]:
    """Read current dialogue speaker, text bubbles, advance state, selectable choices, and phone dialogue if active."""
    snap = _request("GET", "/state", params={"inventories": "0", "dialogue": "1"})
    if not snap.get("ok"):
        return snap
    out: dict[str, Any] = {
        "ok": True,
        "scene": snap.get("scene"),
        "dialogue": snap.get("dialogue"),
    }
    phone = snap.get("phone")
    if isinstance(phone, dict) and phone.get("dialogue"):
        out["phoneDialogue"] = phone["dialogue"]
    return out


def get_nested_containers(root: str = "all", only_containers: bool = False) -> dict[str, Any]:
    """Read nested container trees (smuggler bays, storage bays, backpacks, dossier, gun slots, vending, machines)."""
    return read_game(view="nested", root=root, only_containers=only_containers)


def get_catalog(scope: str = "all") -> dict[str, Any]:
    """Read semi-static catalogs (wild_upgrades, commissary, services, new_game, difficulty)."""
    return read_game(view="catalog", catalog_scope=scope)


def get_logs(dialog_limit: int = 30, include_news: bool = True, include_sec_record: bool = True) -> dict[str, Any]:
    """Read morning/night logs, recent dialogue history, newspaper headlines, and criminal record."""
    return read_game(
        view="logs",
        dialog_limit=dialog_limit,
        include_news=include_news,
        include_sec_record=include_sec_record,
    )


def day_action(
    action: Literal[
        "continue_game",
        "start_day",
        "open_shutter",
        "close_shutter",
        "end_day",
        "confirm_yes",
        "confirm_no",
    ],
) -> dict[str, Any]:
    """Run main menu, day-cycle, shutter, or confirmation-panel actions."""
    return _action(action)


def client_action(
    action: Literal["call_next_client", "dismiss_client"],
    call_next_after_dismiss: bool = True,
) -> dict[str, Any]:
    """Call the next customer or dismiss the current customer."""
    if action == "dismiss_client":
        return _action(action, {"callNext": call_next_after_dismiss})
    return _action(action)


def dialogue_action(
    action: Literal["advance_dialogue", "select_choice"],
    choice_index: int = 0,
) -> dict[str, Any]:
    """Advance the current dialogue line or select an active dialogue choice by index (auto-routes to phone dialogue when active)."""
    if action == "select_choice":
        return _action(action, {"index": choice_index})
    return _action(action)


def inventory_action(
    action: Literal["move_item", "transfer_owned_to_storage", "sort_inventory"],
    unique_id: int | None = None,
    target: ContainerName = "storage",
    amount: int | None = None,
) -> dict[str, Any]:
    """Move an item to a target container, return owned counter items to storage, or auto-sort a container."""
    if action == "move_item":
        if unique_id is None:
            return {"ok": False, "error": "unique_id is required for move_item"}
        params: dict[str, Any] = {"uniqueId": unique_id, "target": target}
        if amount is not None:
            params["amount"] = amount
        return _action(action, params)
    if action == "sort_inventory":
        return _action(action, {"target": target})
    return _action(action)


def trade_action(
    action: Literal[
        "select_item",
        "buy_item",
        "buy_all",
        "sell_item",
        "sell_all",
        "accept_offer",
        "take_reward",
        "wholesale",
        "stock_next",
        "stock_prev",
        "barter_switch_page",
    ],
    unique_id: int | None = None,
    offset: int = 1,
) -> dict[str, Any]:
    """Perform negotiation and trade actions (select item, buy/sell, accept offer, wholesale, flip stock/barter pages)."""
    if action == "select_item":
        if unique_id is None:
            return {"ok": False, "error": "unique_id is required for select_item"}
        return _action(action, {"uniqueId": unique_id})
    if action == "barter_switch_page":
        return _action(action, {"offset": offset})
    return _action(action)


def bargain_action(
    bargain_type: Literal[
        "discount",
        "markup",
        "buying_markup",
        "buying_discount",
        "blackmail",
        "threaten_aug",
    ],
    percent: int = 10,
) -> dict[str, Any]:
    """Execute a bargaining action with the current customer (percent tiers: 10, 25, 50, 75)."""
    return _action("bargain", {"type": bargain_type, "percent": percent})


def set_game_speed(time_scale: float = 1.0) -> dict[str, Any]:
    """Set Unity Time.timeScale (clamped to [0.0, 8.0]). Use 0.0 to pause while thinking."""
    return _action("set_time_scale", {"scale": time_scale})


def execute_batch_actions(
    actions: list[dict[str, Any]],
    stop_on_error: bool = True,
    include_state: bool = False,
    compact: bool = True,
    drain_dialogue: bool = False,
) -> dict[str, Any]:
    """Execute multiple bridge actions sequentially in one round-trip via POST /actions."""
    return play_actions(
        actions=actions,
        stop_on_error=stop_on_error,
        include_state=include_state,
        compact=compact,
        drain_dialogue=drain_dialogue,
    )


def modal_action(
    action: Literal[
        "dismiss_modal",
        "dismiss_tutorials",
        "generic_confirm",
        "close_news",
        "close_escape_menu",
        "save_game",
        "confirm_close_shutter",
        "game_over_continue",
        "game_over_main_menu",
        "close_run_summary",
        "close_all_ui",
        "select_response_choice",
        "close_response_window",
    ],
    modal: str = "auto",
    confirm: bool | None = None,
    index: int | None = None,
) -> dict[str, Any]:
    """Dismiss or interact with anti-softlock modals, tutorials, news, confirmations, game-over, and response windows."""
    if action == "dismiss_modal":
        params: dict[str, Any] = {"modal": modal}
        if confirm is not None:
            params["confirm"] = confirm
        return _action(action, params)
    if action in ("generic_confirm", "confirm_close_shutter"):
        return _action(action, {"confirm": True if confirm is None else confirm})
    if action == "select_response_choice":
        if index is None:
            return {"ok": False, "error": "index is required for select_response_choice"}
        return _action(action, {"index": index})
    return _action(action)


def inspection_action(
    action: Literal[
        "inspect_item",
        "close_inspection",
        "confront_item",
        "submit_appraisal",
        "appraisal_promote",
        "appraisal_set_blacklist",
        "weigh_item",
        "scan_water",
        "water_scanner_action",
        "scan_chem",
        "chem_scanner_action",
        "scan_plant",
        "close_plant_analyser",
        "magnifying_mode",
    ],
    unique_id: int | None = None,
    toggles: list[int] | None = None,
    auto_detect: bool = False,
    value: int | None = None,
    op: str = "close",
    accept: bool = True,
    permanent: bool = False,
    item_type_id: str | None = None,
    blocked: bool = True,
) -> dict[str, Any]:
    """Inspect items, confront counterfeits, submit appraisals, manage appraisal rank/blacklist, weigh, scan water/chem/plant, and toggle magnifier."""
    if action in ("inspect_item", "scan_water", "scan_chem", "scan_plant"):
        if unique_id is None:
            return {"ok": False, "error": f"unique_id is required for {action}"}
        return _action(action, {"uniqueId": unique_id})
    if action == "weigh_item":
        return _action(action, {"uniqueId": unique_id} if unique_id is not None else None)
    if action == "confront_item":
        params: dict[str, Any] = {"autoDetect": auto_detect}
        if unique_id is not None:
            params["uniqueId"] = unique_id
        if toggles is not None:
            params["toggles"] = toggles
        return _action(action, params)
    if action == "submit_appraisal":
        if value is None:
            return {"ok": False, "error": "value is required for submit_appraisal"}
        return _action(action, {"value": value})
    if action == "appraisal_promote":
        return _action(action, {"accept": accept, "permanent": permanent})
    if action == "appraisal_set_blacklist":
        if not item_type_id:
            return {"ok": False, "error": "item_type_id is required for appraisal_set_blacklist"}
        return _action(action, {"itemTypeId": item_type_id, "blocked": blocked})
    if action in ("water_scanner_action", "chem_scanner_action", "magnifying_mode"):
        return _action(action, {"op": op})
    return _action(action)


def security_action(
    action: Literal["report_client", "shoot_client", "shooting_mode", "poster_toggle"],
    force: bool = False,
    confirm: bool = False,
    allow_innocent: bool = False,
    enter: bool = True,
    pulled: bool = False,
) -> dict[str, Any]:
    """Report wanted/contraband/stolen customers, toggle shooting mode, fire during Aug/shootout, or pull/close the hidden stash poster."""
    if action == "report_client":
        return _action(action, {"force": force})
    if action == "shoot_client":
        return _action(action, {"confirm": confirm, "allowInnocent": allow_innocent})
    if action == "shooting_mode":
        return _action(action, {"enter": enter})
    return _action(action, {"pulled": pulled})


def commissary_action(
    action: Literal[
        "open_commissary",
        "close_commissary",
        "commissary_buy",
        "commissary_redeem_stamps",
        "commissary_redeem_lottery",
    ],
    identifier: str | None = None,
) -> dict[str, Any]:
    """Open/close commissary, buy stock items, redeem stamps, or redeem lottery tickets."""
    if action == "commissary_buy":
        if not identifier:
            return {"ok": False, "error": "identifier is required for commissary_buy"}
        return _action(action, {"identifier": identifier})
    return _action(action)


def loan_action(
    action: Literal["open_loan_panel", "close_loan_panel", "mortgage_action"],
    op: Literal["take", "pay_weekly", "pay_off", "buy_out"] | None = None,
) -> dict[str, Any]:
    """Open/close the loan panel or execute mortgage actions (take, pay_weekly, pay_off, buy_out)."""
    if action == "mortgage_action":
        if not op:
            return {"ok": False, "error": "op is required for mortgage_action"}
        return _action(action, {"op": op})
    return _action(action)


def exchange_action(
    action: Literal["open_exchange", "close_exchange", "exchange_accept", "exchange_transfer_buffer"],
    unique_id: int | None = None,
    identifier: str | None = None,
    allow_wildcard: bool = False,
) -> dict[str, Any]:
    """Open/close barter exchange, accept a barter offer, or transfer buffered exchange items."""
    if action == "open_exchange":
        return _action(action, {"uniqueId": unique_id} if unique_id is not None else None)
    if action == "exchange_accept":
        if not identifier:
            return {"ok": False, "error": "identifier is required for exchange_accept"}
        return _action(action, {"identifier": identifier, "allowWildcard": allow_wildcard})
    return _action(action)


def phone_action(
    action: Literal[
        "open_phone",
        "close_phone",
        "phone_call",
        "phone_hangup",
        "advance_phone_dialogue",
        "select_phone_choice",
    ],
    number: int | None = None,
    choice_index: int = 0,
) -> dict[str, Any]:
    """Operate the store phone (open/close, call a contact number, hang up, advance/select phone dialogue)."""
    if action == "phone_call":
        if number is None:
            return {"ok": False, "error": "number is required for phone_call"}
        return _action(action, {"number": number})
    if action == "select_phone_choice":
        return _action(action, {"index": choice_index})
    return _action(action)


def afterhour_action(
    action: Literal[
        "sleep",
        "open_map",
        "close_map",
        "go_outside",
        "map_travel",
        "map_return",
        "afterhour_scavenge",
        "afterhour_leave_panel",
        "afterhour_commissary_trade",
    ],
    confirm: bool | None = None,
    location_id: str | None = None,
    immediate: bool = False,
    panel: Literal["commissary", "upgrade", "scavenging", "all"] = "all",
) -> dict[str, Any]:
    """Control nighttime/afterhour activities: sleep to next day, open map, travel, scavenge, and return."""
    if action == "sleep":
        return _action(action, {"confirm": False if confirm is None else confirm})
    if action == "go_outside":
        return _action(action, {"confirm": True if confirm is None else confirm})
    if action == "map_travel":
        if not location_id:
            return {"ok": False, "error": "location_id is required for map_travel"}
        return _action(action, {"locationId": location_id})
    if action == "map_return":
        return _action(action, {"immediate": immediate})
    if action == "afterhour_leave_panel":
        return _action(action, {"panel": panel})
    return _action(action)


def machine_action(
    action: Literal[
        "machine_toggle",
        "machine_activate",
        "machine_press_button",
        "machine_move_to_slot",
        "machine_take_from_slot",
        "machine_craft",
        "chem_finisher_open",
        "chem_finisher_craft",
        "chem_finisher_close",
    ],
    unique_id: int | None = None,
    machine_id: int | None = None,
    item_id: int | None = None,
    button_index: int | None = None,
    slot_index: int | None = None,
    role: str | None = None,
    target: ContainerName = "storage",
    recipe_index: int = 0,
    recipe_id: str | None = None,
    input_slot_index: int | None = None,
    output_slot_index: int | None = None,
) -> dict[str, Any]:
    """Operate shop machines and ChemFinisher (toggle, activate, press buttons, move/take slot items, craft)."""
    if action in ("machine_toggle", "machine_activate"):
        uid = unique_id if unique_id is not None else machine_id
        if uid is None:
            return {"ok": False, "error": f"unique_id is required for {action}"}
        return _action(action, {"uniqueId": uid})
    if action == "machine_press_button":
        uid = unique_id if unique_id is not None else machine_id
        if uid is None:
            return {"ok": False, "error": "unique_id is required for machine_press_button"}
        params: dict[str, Any] = {"uniqueId": uid}
        if button_index is not None:
            params["buttonIndex"] = button_index
        if role is not None:
            params["role"] = role
        return _action(action, params)
    if action == "machine_move_to_slot":
        mid = machine_id if machine_id is not None else unique_id
        if mid is None or item_id is None:
            return {"ok": False, "error": "machine_id and item_id are required for machine_move_to_slot"}
        params = {"machineId": mid, "itemId": item_id}
        if slot_index is not None:
            params["slotIndex"] = slot_index
        if role is not None:
            params["role"] = role
        return _action(action, params)
    if action == "machine_take_from_slot":
        mid = machine_id if machine_id is not None else unique_id
        if mid is None:
            return {"ok": False, "error": "machine_id is required for machine_take_from_slot"}
        params = {"machineId": mid, "target": target}
        if item_id is not None:
            params["itemId"] = item_id
        if slot_index is not None:
            params["slotIndex"] = slot_index
        if role is not None:
            params["role"] = role
        return _action(action, params)
    if action == "machine_craft":
        mid = machine_id if machine_id is not None else unique_id
        if mid is None:
            return {"ok": False, "error": "machine_id is required for machine_craft"}
        params = {"machineId": mid, "recipeIndex": recipe_index}
        if input_slot_index is not None:
            params["inputSlotIndex"] = input_slot_index
        if output_slot_index is not None:
            params["outputSlotIndex"] = output_slot_index
        return _action(action, params)
    if action == "chem_finisher_open":
        mid = machine_id if machine_id is not None else unique_id
        if mid is None:
            return {"ok": False, "error": "machine_id is required for chem_finisher_open"}
        return _action(action, {"machineId": mid})
    if action == "chem_finisher_craft":
        mid = machine_id if machine_id is not None else unique_id
        if mid is None or not recipe_id:
            return {"ok": False, "error": "machine_id and recipe_id are required for chem_finisher_craft"}
        return _action(action, {"machineId": mid, "recipeId": recipe_id})
    return _action(action)


# ==================== v1.0.0 Legacy Extended Tools ====================


def economy_upgrade_action(
    action: Literal["set_nightly_service", "buy_wild_upgrade", "fill_request", "scratch_ticket"],
    id: str | None = None,
    enabled: bool = True,
    allow_mislabelled: bool = False,
    unique_id: int | None = None,
    redeem: bool = True,
) -> dict[str, Any]:
    """Toggle nightly services, buy Wild Network upgrades, fill PC marketplace requests, or scratch lottery tickets."""
    if action == "set_nightly_service":
        if not id:
            return {"ok": False, "error": "id is required for set_nightly_service"}
        return _action(action, {"id": id, "enabled": enabled})
    if action == "buy_wild_upgrade":
        if not id:
            return {"ok": False, "error": "id is required for buy_wild_upgrade"}
        return _action(action, {"id": id})
    if action == "fill_request":
        if not id:
            return {"ok": False, "error": "id is required for fill_request"}
        return _action(action, {"id": id})
    if unique_id is None:
        return {"ok": False, "error": "unique_id is required for scratch_ticket"}
    return _action(action, {"uniqueId": unique_id, "redeem": redeem})


def nested_container_action(
    action: Literal["move_item_nested", "take_item_nested"],
    container_id: int,
    item_id: int | None = None,
    sub_inv_index: int = 0,
    target: ContainerName = "storage",
    amount: int | None = None,
) -> dict[str, Any]:
    """Move an item into or take item(s) out of a nested container (smuggler_bay*, storage_bay*, backpack*, dossier)."""
    if action == "move_item_nested":
        if item_id is None:
            return {"ok": False, "error": "item_id is required for move_item_nested"}
        params: dict[str, Any] = {
            "itemId": item_id,
            "targetContainerId": container_id,
            "subInvIndex": sub_inv_index,
        }
        if amount is not None:
            params["amount"] = amount
        return _action(action, params)
    params = {
        "containerId": container_id,
        "subInvIndex": sub_inv_index,
        "target": target,
    }
    if item_id is not None:
        params["itemId"] = item_id
    if amount is not None:
        params["amount"] = amount
    return _action(action, params)


def item_interaction_action(
    action: Literal["item_target", "item_activate", "item_toggle"],
    source_id: int | None = None,
    target_id: int | None = None,
    unique_id: int | None = None,
) -> dict[str, Any]:
    """Invoke universal GameItemFunc interactions (drag source onto target, activate item, or toggle item)."""
    if action == "item_target":
        if source_id is None or target_id is None:
            return {"ok": False, "error": "source_id and target_id are required for item_target"}
        return _action(action, {"sourceId": source_id, "targetId": target_id})
    uid = unique_id if unique_id is not None else source_id
    if uid is None:
        return {"ok": False, "error": f"unique_id is required for {action}"}
    return _action(action, {"uniqueId": uid})


def gun_action(
    action: Literal["gun_mod_install", "gun_mod_remove", "gun_repair", "gun_disassemble", "gun_frame_finish"],
    gun_id: int | None = None,
    mod_item_id: int | None = None,
    slot: str | None = None,
    target: ContainerName = "storage",
    material_id: int | None = None,
    lossless: bool = False,
    frame_id: int | None = None,
    part_id: int | None = None,
    tool_id: int | None = None,
) -> dict[str, Any]:
    """Install/remove gun attachments across the 8 gun slots, repair/disassemble guns, or finish gun frames."""
    if action == "gun_mod_install":
        if gun_id is None or mod_item_id is None or not slot:
            return {"ok": False, "error": "gun_id, mod_item_id, and slot are required for gun_mod_install"}
        return _action(action, {"gunId": gun_id, "modItemId": mod_item_id, "slot": slot})
    if action == "gun_mod_remove":
        if gun_id is None or not slot:
            return {"ok": False, "error": "gun_id and slot are required for gun_mod_remove"}
        return _action(action, {"gunId": gun_id, "slot": slot, "target": target})
    if action == "gun_repair":
        if gun_id is None or material_id is None:
            return {"ok": False, "error": "gun_id and material_id are required for gun_repair"}
        return _action(action, {"gunId": gun_id, "materialId": material_id})
    if action == "gun_disassemble":
        if gun_id is None:
            return {"ok": False, "error": "gun_id is required for gun_disassemble"}
        return _action(action, {"gunId": gun_id, "lossless": lossless})
    resolved_part = part_id if part_id is not None else tool_id
    if frame_id is None or resolved_part is None:
        return {"ok": False, "error": "frame_id and part_id are required for gun_frame_finish"}
    return _action(action, {"frameId": frame_id, "partId": resolved_part})


def labeler_action(
    action: Literal["labeler_rename", "labeler_open", "labeler_repeat", "labeler_close"],
    unique_id: int | None = None,
    name: str = "",
    blue: bool = False,
) -> dict[str, Any]:
    """Rename items cleanly via blue labeler or operate red/blue labeler UI."""
    if action == "labeler_rename":
        if unique_id is None:
            return {"ok": False, "error": "unique_id is required for labeler_rename"}
        return _action(action, {"uniqueId": unique_id, "name": name})
    if action == "labeler_open":
        if unique_id is None:
            return {"ok": False, "error": "unique_id is required for labeler_open"}
        return _action(action, {"uniqueId": unique_id, "blue": blue})
    return _action(action)


def vending_action(
    action: Literal["vending_collect_cash", "vending_stock"],
    fountain: bool = False,
    item_id: int | None = None,
    fountain_slot: int | None = None,
) -> dict[str, Any]:
    """Collect cash from or stock items/water into StoreVendingMachine and StoreVendingFountain."""
    if action == "vending_collect_cash":
        return _action(action, {"fountain": fountain})
    if item_id is None:
        return {"ok": False, "error": "item_id is required for vending_stock"}
    params: dict[str, Any] = {"itemId": item_id}
    if fountain_slot is not None:
        params["fountainSlot"] = fountain_slot
    return _action(action, params)


def fixture_action(
    action: Literal[
        "open_pc",
        "close_pc",
        "open_news",
        "open_notebook",
        "open_calendar",
        "close_calendar",
        "open_record",
        "close_record",
        "set_decoration",
        "lamp_control",
    ],
    tab: str | None = None,
    slot_id: str | None = None,
    decoration_id: str | None = None,
    layer_id: str | None = None,
    is_on: bool | None = None,
    mode: str = "toggle",
) -> dict[str, Any]:
    """Operate store fixtures, UI panels, decorations, and lamp controls."""
    if action == "open_calendar" and tab:
        return _action(action, {"tab": tab})
    if action == "set_decoration":
        if not slot_id or not decoration_id:
            return {"ok": False, "error": "slot_id and decoration_id are required for set_decoration"}
        params: dict[str, Any] = {"slotId": slot_id, "decorationId": decoration_id}
        if layer_id is not None:
            params["layerId"] = layer_id
        if is_on is not None:
            params["isOn"] = is_on
        return _action(action, params)
    if action == "lamp_control":
        return _action(action, {"mode": mode})
    return _action(action)


def main_menu_action(
    action: Literal["start_new_game", "load_game", "autosave_now", "quit_to_menu"],
    scenario_id: str | None = None,
    difficulty_id: str = "normal",
    perks: list[str] | None = None,
    skip_intro: bool = False,
    endless_mode: bool = False,
    disable_tutorial_hint: bool = True,
    confirm: bool = False,
) -> dict[str, Any]:
    """Start a new run from the main menu, load a save, trigger manual autosave, or return to main menu."""
    if action == "start_new_game":
        if not scenario_id:
            return {"ok": False, "error": "scenario_id is required for start_new_game"}
        return _action(
            action,
            {
                "scenarioId": scenario_id,
                "difficultyId": difficulty_id,
                "perks": perks or [],
                "skipIntro": skip_intro,
                "endlessMode": endless_mode,
                "disableTutorialHint": disable_tutorial_hint,
            },
        )
    if action == "quit_to_menu":
        return _action(action)
    return _action(action)


# ==================== Server Factory ====================


def create_mcp_server(profile: str | None = None) -> MCPServer:
    """Create and configure the MCPServer for the requested profile ('lean' or 'legacy')."""
    selected = (profile or os.environ.get("PROBABLY_STOLEN_MCP_PROFILE", "lean")).strip().lower()
    srv = MCPServer("probably-stolen")

    # Always register the lean 2-tool facade
    srv.tool(annotations=READ_ONLY_ANNOTATIONS)(read_game)
    srv.tool(annotations=ACTION_ANNOTATIONS)(play_actions)

    if selected == "legacy":
        # Read-only legacy & v1.0 tools (all annotated readOnlyHint=True)
        for fn in (
            health_check,
            get_game_state,
            get_inventory,
            get_client_and_negotiation,
            get_dialogue,
            get_nested_containers,
            get_catalog,
            get_logs,
        ):
            srv.tool(annotations=READ_ONLY_ANNOTATIONS)(fn)

        # Write/action legacy & v1.0 granular tools
        for fn in (
            day_action,
            client_action,
            dialogue_action,
            inventory_action,
            trade_action,
            bargain_action,
            set_game_speed,
            execute_batch_actions,
            modal_action,
            inspection_action,
            security_action,
            commissary_action,
            loan_action,
            exchange_action,
            phone_action,
            afterhour_action,
            machine_action,
            economy_upgrade_action,
            nested_container_action,
            item_interaction_action,
            gun_action,
            labeler_action,
            vending_action,
            fixture_action,
            main_menu_action,
        ):
            srv.tool(annotations=ACTION_ANNOTATIONS)(fn)

    return srv


mcp = create_mcp_server()


def main(argv: Sequence[str] | None = None) -> None:
    parser = argparse.ArgumentParser(description="Probably Stolen (深空当铺) MCP Server v1.0.0")
    parser.add_argument(
        "--profile",
        choices=("lean", "legacy"),
        default=os.environ.get("PROBABLY_STOLEN_MCP_PROFILE", "lean"),
        help="Tool registration profile: 'lean' (default 2-tool facade) or 'legacy' (granular tools).",
    )
    args = parser.parse_args(argv)
    server_instance = create_mcp_server(profile=args.profile)
    server_instance.run()


if __name__ == "__main__":
    main()

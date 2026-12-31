"""End-to-end tests for Probably Stolen MCP Server v1.1.0 (lean & legacy profiles) using httpx.MockTransport."""

from __future__ import annotations

import json
import os
import sys
import unittest
from pathlib import Path
from typing import Any

import httpx

SERVER_DIR = Path(__file__).resolve().parent.parent
if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))

import server  # noqa: E402


class _MockBridgeV11:
    def __init__(self, *, offline: bool = False) -> None:
        self.offline = offline
        self.recorded_actions: list[dict[str, Any]] = []
        self.recorded_batches: list[dict[str, Any]] = []
        self.recorded_gets: list[tuple[str, dict[str, str]]] = []

    def handler(self, request: httpx.Request) -> httpx.Response:
        if self.offline:
            raise httpx.ConnectError("mock offline")

        path = request.url.path
        query = dict(request.url.params)

        if request.method == "GET":
            self.recorded_gets.append((path, query))

            if path == "/health":
                return httpx.Response(
                    200,
                    json={
                        "ok": True,
                        "mod": "ProbablyStolen.McpBridge",
                        "version": "1.1.1",
                        "gameVersion": "1.0.2.2",
                        "endpoints": [
                            "/health",
                            "/state",
                            "/descriptions",
                            "/containers/nested",
                            "/catalog",
                            "/logs",
                            "/action",
                            "/actions",
                        ],
                    },
                )

            if path == "/descriptions":
                ids = [int(x) for x in query.get("ids", "").split(",") if x.strip()]
                return httpx.Response(
                    200,
                    json={
                        "ok": True,
                        "items": [
                            {
                                "uniqueId": uid,
                                "identifier": f"item_{uid}",
                                "name": f"Item {uid}",
                                "shortDescription": f"Short tooltip for #{uid}",
                                "longDescription": f"Long tooltip for #{uid}",
                                "flavorText": "",
                            }
                            for uid in ids
                        ],
                        "notFound": [],
                    },
                )

            if path == "/containers/nested":
                return httpx.Response(
                    200,
                    json={
                        "ok": True,
                        "root": query.get("root", "all"),
                        "containers": [
                            {
                                "uniqueId": 701,
                                "identifier": "smuggler_bay",
                                "isSmugglerBay": True,
                                "subInventories": [
                                    {
                                        "subInvIndex": 0,
                                        "items": [{"uniqueId": 888, "name": "Hidden Drug", "isConcealed": True}],
                                    }
                                ],
                            }
                        ],
                    },
                )

            if path == "/catalog":
                inc_desc = query.get("includeDescriptions") == "1"
                upg = {"id": "SHOWCASE_I", "cost": 200, "isReady": True, "isUnlocked": False}
                if inc_desc:
                    upg["subtitle"] = "Store"
                    upg["description"] = "Expands display case to 8x6 and adds +1 visitor."
                return httpx.Response(
                    200,
                    json={
                        "ok": True,
                        "scope": query.get("scope", "all"),
                        "wildNetwork": {
                            "readyCount": 1,
                            "affordableReady": [{"id": "SHOWCASE_I", "title": "Display Case I", "cost": 200}],
                            "upgrades": [upg],
                        },
                    },
                )

            if path == "/logs":
                return httpx.Response(
                    200,
                    json={
                        "ok": True,
                        "nightLogs": ["Welcome to Day 8"],
                        "dialogHistory": ["Buyer: Hello!"],
                        "secRecord": {"evidenceLevel": 10, "totalCrimeValue": 0},
                    },
                )

            if path == "/state":
                container = query.get("container", "all")
                inc_desc = query.get("includeDescriptions") == "1"
                watch_item: dict[str, Any] = {"uniqueId": 101, "name": "Old Watch", "isOwned": True}
                if inc_desc:
                    watch_item["shortDescription"] = "An antique timepiece."
                all_inv = {
                    "storage": [watch_item],
                    "front_counter": [{"uniqueId": 202, "name": "Scrap Cell", "isOwned": False}],
                    "trashcan": [{"uniqueId": 303, "name": "Empty Can", "isOwned": True}],
                    "afterhour": [{"uniqueId": 404, "name": "Night Loot", "isOwned": True}],
                }
                if container != "all":
                    all_inv = {container: all_inv.get(container, [])}

                payload: dict[str, Any] = {
                    "ok": True,
                    "scene": "store",
                    "timeScale": 1.0,
                    "gameVersion": "1.0.2.2",
                    "compact": query.get("compact", "0") == "1",
                    "activeModals": ["news"],
                    "availableActions": [
                        "close_news",
                        "sell_all",
                        "inspect_and_confront_all",
                        "auto_stock_showcase",
                        "drain_dialogue",
                        "finish_blackscreen",
                    ],
                    "store": {
                        "day": 8,
                        "weekday": 1,
                        "weekdayName": "Monday",
                        "date": {"day": 8, "weekday": 1, "weekdayName": "Monday"},
                        "storeState": "OPEN",
                        "cash": 801,
                        "wildFavor": 133,
                        "rentValue": 250,
                        "dayUntilRent": 5,
                        "inventoryHash": "a1b2c3d4",
                        "reputations": [
                            {
                                "factionId": "FACTION_LOWER_LEVEL",
                                "reputation": 24,
                                "status": "established",
                                "unlockedPerks": ["LLREFERAL"],
                            }
                        ],
                    },
                    "opportunities": {
                        "activatableItems": [
                            {
                                "uniqueId": 501,
                                "identifier": "sec_box",
                                "name": "Security Crate",
                                "canActivate": True,
                                "canToggle": False,
                                "shortDescription": "Open to claim contraband or gear.",
                            }
                        ],
                        "undeployedSpecialItems": [
                            {
                                "uniqueId": 502,
                                "identifier": "black_lamp",
                                "name": "Black Lamp",
                                "shortDescription": "Special display item.",
                            }
                        ],
                        "machineAlerts": [],
                        "exchangeReady": [],
                        "wildAffordable": [{"id": "SHOWCASE_I", "title": "Display Case I", "subtitle": "Store", "cost": 200}],
                        "storeAlerts": ["showcase_empty"],
                    },
                    "client": {"displayName": "Test Customer", "isBuying": True, "budget": 300},
                    "negotiation": {"isOpen": True, "multiSellValue": 120},
                    "bargain": {"isOpen": True, "canOfferMarkup": True},
                }
                if query.get("inventories", "1") == "1":
                    payload["inventories"] = all_inv
                if query.get("dialogue", "1") == "1":
                    payload["dialogue"] = {
                        "isActive": True,
                        "isChoice": True,
                        "choices": [{"index": 0, "text": "Deal", "interactable": True}],
                    }
                if query.get("extended", "1") == "1":
                    payload["security"] = {"isClientWanted": False, "canReportClient": False}
                    payload["phone"] = {
                        "isOpen": False,
                        "dialogue": {"isActive": True, "isChoice": False, "plainText": "Hello?"},
                    }
                return httpx.Response(200, json=payload)

        if request.method == "POST" and path == "/action":
            body = json.loads(request.content.decode("utf-8"))
            self.recorded_actions.append(body)
            return httpx.Response(
                200,
                json={
                    "ok": True,
                    "action": body.get("action"),
                    "message": "mock ok",
                    "receivedParams": body.get("params"),
                },
            )

        if request.method == "POST" and path == "/actions":
            body = json.loads(request.content.decode("utf-8"))
            self.recorded_batches.append(body)
            actions = body.get("actions") or []
            drained_texts = ["Customer: Hey, take a look at this!"] if body.get("drainDialogue") else []
            resp_payload: dict[str, Any] = {
                "ok": True,
                "executed": len(actions),
                "total": len(actions),
                "stoppedOnError": False,
                "drainedDialogueLines": len(drained_texts),
                "drainedTexts": drained_texts,
                "results": [{"ok": True, "action": a.get("action")} for a in actions],
            }
            if body.get("includeState"):
                resp_payload["state"] = {"ok": True, "scene": "store", "store": {"day": 8, "cash": 801}}
            return httpx.Response(200, json=resp_payload)

        return httpx.Response(404, json={"ok": False, "error": "Not found"})


class TestMcpServerV11(unittest.TestCase):
    def setUp(self) -> None:
        self.mock = _MockBridgeV11()
        os.environ["PROBABLY_STOLEN_BRIDGE_URL"] = "http://127.0.0.1:19876"
        server.set_http_transport(httpx.MockTransport(self.mock.handler))

    def tearDown(self) -> None:
        server.set_http_transport(None)

    def test_lean_profile_registers_strictly_two_tools_with_readonly_hint(self) -> None:
        lean_srv = server.create_mcp_server("lean")
        tools = {t.name: t for t in lean_srv._tool_manager.list_tools()}
        self.assertEqual(sorted(tools.keys()), ["play_actions", "read_game"])

        read_tool = tools["read_game"]
        self.assertIsNotNone(read_tool.annotations)
        self.assertTrue(read_tool.annotations.read_only_hint)
        self.assertTrue(read_tool.annotations.idempotent_hint)
        self.assertFalse(read_tool.annotations.open_world_hint)
        wire = read_tool.annotations.model_dump(by_alias=True)
        self.assertTrue(wire["readOnlyHint"])

        play_tool = tools["play_actions"]
        self.assertIsNotNone(play_tool.annotations)
        self.assertFalse(play_tool.annotations.read_only_hint)

    def test_v11_read_game_wiki_opportunities_descriptions_and_include_descriptions(self) -> None:
        # Local wiki works offline without touching HTTP bridge!
        for q in ("暗灯", "扒手", "料斗", "屠宰", "水培", "化学", "smuggler"):
            w = server.read_game(view="wiki", query=q, max_chars=1400)
            self.assertTrue(w["ok"], f"wiki failed for {q}")
            self.assertGreater(w["matchCount"], 0, f"wiki empty for {q}")
            self.assertLessEqual(len(w["text"]), 1400)
        # Verify new v1.1.1 BlackLamp 3-mode rules & machine widget rules appear in wiki!
        lamp_wiki = server.read_game(view="wiki", query="暗灯", max_chars=2000)
        self.assertIn("foodThief", lamp_wiki["text"])
        self.assertIn("pettyThief", lamp_wiki["text"])
        butcher_wiki = server.read_game(view="wiki", query="屠宰", max_chars=2000)
        self.assertIn("machine_set_widget", butcher_wiki["text"])

        # Opportunities view
        opps = server.read_game(view="opportunities", include_descriptions=True)
        self.assertTrue(opps["ok"])
        self.assertEqual(opps["opportunities"]["storeAlerts"], ["showcase_empty"])
        self.assertEqual(self.mock.recorded_gets[-1][1].get("sections"), "core,opportunities")
        self.assertEqual(self.mock.recorded_gets[-1][1].get("includeDescriptions"), "1")

        # Descriptions view
        descs = server.read_game(view="descriptions", ids=[12, 21])
        self.assertTrue(descs["ok"])
        self.assertEqual(len(descs["items"]), 2)
        self.assertEqual(self.mock.recorded_gets[-1], ("/descriptions", {"ids": "12,21"}))
        self.assertFalse(server.read_game(view="descriptions", ids=[])["ok"])

        # includeDescriptions forwarded on /state & /catalog
        st = server.read_game(view="state", include_descriptions=True)
        self.assertEqual(st["inventories"]["storage"][0]["shortDescription"], "An antique timepiece.")
        self.assertEqual(self.mock.recorded_gets[-1][1].get("includeDescriptions"), "1")

        cat = server.read_game(view="catalog", catalog_scope="wild_upgrades", include_descriptions=True)
        self.assertIn("description", cat["wildNetwork"]["upgrades"][0])
        self.assertEqual(self.mock.recorded_gets[-1][1].get("includeDescriptions"), "1")

    def test_v11_play_actions_default_drain_dialogue_and_macros(self) -> None:
        # Default drain_dialogue is True -> returns drainedTexts
        res = server.play_actions(
            actions=[
                {"action": "set_time_scale", "params": {"scale": 5.0}},
                {"action": "inspect_and_confront_all"},
                {"action": "auto_stock_showcase", "params": {"maxItems": 6, "includeBlackLamp": True}},
                {"action": "finish_blackscreen"},
                {"action": "drain_dialogue", "params": {"maxSteps": 25}},
            ]
        )
        self.assertTrue(res["ok"])
        self.assertEqual(res["executed"], 5)
        self.assertTrue(self.mock.recorded_batches[-1]["drainDialogue"])
        self.assertEqual(res["drainedTexts"], ["Customer: Hey, take a look at this!"])
        self.assertIn("state", res)

    def test_v111_black_lamp_widgets_hopper_and_machine_specials(self) -> None:
        res = server.play_actions(
            actions=[
                {"action": "set_black_lamp_target", "params": {"uniqueId": 502, "target": "thief"}},
                {"action": "item_widgets", "params": {"uniqueId": 601}},
                {"action": "machine_set_widget", "params": {"uniqueId": 601, "kind": "range_slider", "index": 0, "low": 2.0, "high": 8.0}},
                {"action": "item_configure", "params": {"uniqueId": 602}},
                {"action": "hopper_action", "params": {"op": "link", "intakeId": 610, "outletId": 611}},
                {"action": "hopper_action", "params": {"op": "set_filter_list", "uniqueId": 610, "filterList": ["water_bottle"]}},
                {"action": "machine_special", "params": {"uniqueId": 620, "op": "fridge_upgrade_storage", "upgradeItemId": 621}},
                {"action": "machine_special", "params": {"uniqueId": 625, "op": "turbo_feed"}},
            ]
        )
        self.assertTrue(res["ok"])
        self.assertEqual(res["executed"], 8)
        sent = [a["action"] for a in self.mock.recorded_batches[-1]["actions"]]
        self.assertEqual(
            sent,
            [
                "set_black_lamp_target",
                "item_widgets",
                "machine_set_widget",
                "item_configure",
                "hopper_action",
                "hopper_action",
                "machine_special",
                "machine_special",
            ],
        )

    def test_legacy_profile_and_v1_actions_still_work(self) -> None:
        legacy_srv = server.create_mcp_server("legacy")
        tools = {t.name: t for t in legacy_srv._tool_manager.list_tools()}
        self.assertIn("read_game", tools)
        self.assertIn("play_actions", tools)
        self.assertIn("health_check", tools)
        self.assertIn("gun_action", tools)
        self.assertTrue(tools["health_check"].annotations.read_only_hint)

        self.assertEqual(server.read_game(view="health")["version"], "1.1.1")
        self.assertTrue(server.gun_action("gun_frame_finish", frame_id=13, part_id=14)["ok"])
        self.assertEqual(self.mock.recorded_actions[-1]["params"], {"frameId": 13, "partId": 14})


if __name__ == "__main__":
    unittest.main()

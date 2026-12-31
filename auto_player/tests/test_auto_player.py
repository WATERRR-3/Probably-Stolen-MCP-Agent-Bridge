"""Comprehensive unit & multi-day simulation tests for auto_player (v1.1.0) using httpx.MockTransport."""

from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path
from typing import Any

import httpx

ROOT_DIR = Path(__file__).resolve().parent.parent.parent
if str(ROOT_DIR) not in sys.path:
    sys.path.insert(0, str(ROOT_DIR))

from auto_player.bridge_client import BridgeClient  # noqa: E402
from auto_player.llm_policy import LLMPolicy, parse_llm_decision  # noqa: E402
from auto_player.memory import RunMemory  # noqa: E402
from auto_player.rule_policy import RulePolicy  # noqa: E402
from auto_player.runner import AutoPlayerRunner, RunnerConfig  # noqa: E402
from auto_player.watchdog import StuckWatchdog  # noqa: E402
from auto_player.wiki import search_wiki  # noqa: E402


class StatefulMockGameV11:
    """Stateful mock Probably Stolen v1.1.0 HTTP bridge simulating full multi-day gameplay + macros + descriptions."""

    def __init__(self, *, support_batch_actions: bool = True, enable_events: bool = True) -> None:
        self.support_batch_actions = support_batch_actions
        self.enable_events = enable_events
        self.scene = "main_menu"
        self.time_scale = 1.0
        self.time_scale_history: list[float] = []
        self.action_log: list[tuple[str, dict[str, Any] | None]] = []
        self.description_requests: list[str] = []

        self.day = 1
        self.cash = 550.0
        self.wild_favor = 150.0
        self.rent_value = 150.0
        self.day_until_rent = 5
        self.store_state = "MORNING"
        self.start_of_day_open = False
        self.end_of_day_open = False
        self.close_shutter_confirm_open = False
        self.tutorial_open = False
        self.news_open = False
        self.garbage_level = 4
        self.is_vandalized = False
        self.day_without_insurance = 2
        self.poster_pulled = True

        self.services: list[dict[str, Any]] = [
            {"id": "POWER_SERVICE", "name": "Power", "cost": 5, "unlocked": True, "isUsing": True, "isMandatory": False, "onCooldown": False},
            {"id": "JANITORIAL_SERVICE", "name": "Janitorial", "cost": 3, "unlocked": True, "isUsing": False, "isMandatory": False, "onCooldown": False},
            {"id": "INSURANCE_SERVICE", "name": "Insurance", "cost": 6, "unlocked": True, "isUsing": False, "isMandatory": False, "onCooldown": False},
        ]
        self.wild_upgrades: list[dict[str, Any]] = [
            {"id": "SHOWCASE_I", "title": "Display Case I", "subtitle": "Store", "cost": 200, "isReady": True, "isUnlocked": False},
            {"id": "POWER_HIJACK", "title": "Power Hijack", "subtitle": "Service", "cost": 300, "isReady": True, "isUnlocked": False},
        ]

        self.storage: list[dict[str, Any]] = [
            {
                "uniqueId": 101,
                "identifier": "vintage_watch",
                "name": "Vintage Watch",
                "unitCount": 1,
                "unitValue": 140,
                "trueValue": 140,
                "unitBaseValue": 140,
                "negotiatedValue": 140,
                "boughtPrice": 80,
                "isOwned": True,
                "isContraband": False,
                "isConcealed": False,
                "itemTypes": ["watch", "antique"],
                "features": [],
            },
            {
                "uniqueId": 701,
                "identifier": "smuggler_bay",
                "name": "Smuggler Bay",
                "unitCount": 1,
                "unitValue": 200,
                "trueValue": 200,
                "unitBaseValue": 200,
                "negotiatedValue": 200,
                "boughtPrice": 0,
                "isOwned": True,
                "isContraband": False,
                "isConcealed": False,
                "itemTypes": ["STORAGE"],
                "features": [],
            },
            {
                "uniqueId": 702,
                "identifier": "dream_dust",
                "name": "Dream Dust",
                "unitCount": 1,
                "unitValue": 180,
                "trueValue": 180,
                "unitBaseValue": 180,
                "negotiatedValue": 180,
                "boughtPrice": 90,
                "isOwned": True,
                "isContraband": True,
                "contrabandLevel": 2,
                "isConcealed": False,
                "itemTypes": ["CONTRABAND", "DRUG"],
                "features": [],
            },
        ]
        self.smuggler_bay_contents: list[dict[str, Any]] = []
        self.front_counter: list[dict[str, Any]] = []
        self.showcase: list[dict[str, Any]] = []

        self.client_queue: list[dict[str, Any]] = []
        self.client: dict[str, Any] | None = None
        self.selected_item_id: int | None = None
        self.markup_offered = False
        self.buying_discount_offered = False
        self.price_mult = 1.0
        self.item_confronted = False
        self.shooting_mode = False

        self.dialogue: dict[str, Any] = {
            "isActive": False,
            "isWaitingForAdvance": False,
            "isChoice": False,
            "speaker": None,
            "clientText": None,
            "plainText": None,
            "choices": [],
        }
        self._next_uid = 200

    def _setup_day_clients(self) -> None:
        seller_uid = self._next_uid
        self._next_uid += 1
        self.client_queue = [
            {
                "kind": "buyer",
                "displayName": f"Buyer_D{self.day}",
                "identifier": f"buyer_d{self.day}",
                "faction": "FACTION_LOWER_LEVEL",
                "isBuying": True,
                "isSelling": False,
                "budget": 320,
                "useBudget": True,
                "buyPriceModifier": 1.15,
                "sellPriceModifier": 1.0,
                "dismissable": True,
                "isBusinessComplete": False,
                "isRequireVariety": True,
                "varietyBoughtIds": [],
                "noAcceptingContraband": True,
                "isAug": False,
                "buyingTags": ["watch", "gadget", "antique"],
                "buyingIds": [],
                "blacklistTags": [],
                "intro_dialogue": True,
                "choice_dialogue": True,
            },
            {
                "kind": "seller",
                "displayName": f"Seller_D{self.day}",
                "identifier": f"seller_d{self.day}",
                "faction": "FACTION_LOWER_LEVEL",
                "isBuying": False,
                "isSelling": True,
                "budget": 0,
                "useBudget": False,
                "buyPriceModifier": 1.0,
                "sellPriceModifier": 0.70,
                "dismissable": True,
                "isBusinessComplete": False,
                "isAug": False,
                "buyingTags": [],
                "buyingIds": [],
                "blacklistTags": [],
                "has_fake_issue": self.enable_events and self.day == 1,
                "item": {
                    "uniqueId": seller_uid,
                    "identifier": "retro_gadget",
                    "name": f"Retro Gadget D{self.day}",
                    "unitCount": 1,
                    "unitValue": 160,
                    "trueValue": 160,
                    "unitBaseValue": 160,
                    "negotiatedValue": 100,
                    "boughtPrice": 0,
                    "isOwned": False,
                    "isContraband": False,
                    "itemTypes": ["gadget"],
                    "features": [],
                },
            },
        ]
        if self.enable_events and self.day == 2:
            self.client_queue.append(
                {
                    "kind": "wanted",
                    "displayName": "Wanted_Bandit",
                    "identifier": "wanted_bandit",
                    "faction": "FACTION_BLACK_MARKET",
                    "isBuying": False,
                    "isSelling": True,
                    "budget": 0,
                    "useBudget": False,
                    "dismissable": True,
                    "isBusinessComplete": False,
                    "isWanted": True,
                    "isAug": False,
                    "buyingTags": [],
                    "buyingIds": [],
                    "blacklistTags": [],
                }
            )
            self.client_queue.append(
                {
                    "kind": "aug",
                    "displayName": "Disguised_Aug",
                    "identifier": "aug_med",
                    "faction": "FACTION_LOWER_LEVEL",
                    "isBuying": True,
                    "isSelling": False,
                    "budget": 200,
                    "useBudget": True,
                    "dismissable": True,
                    "isBusinessComplete": False,
                    "isAug": True,
                    "isAugScanned": True,
                    "augIdleTell": "Freeze",
                    "buyingTags": ["watch"],
                    "buyingIds": [],
                    "blacklistTags": [],
                }
            )

    def _build_state(self) -> dict[str, Any]:
        if self.scene == "main_menu":
            return {
                "ok": True,
                "scene": "main_menu",
                "timeScale": self.time_scale,
                "gameVersion": "1.0.2.2",
                "activeModals": [],
                "availableActions": ["continue_game"],
                "mainMenu": {"hasPreviousSave": True, "modPanelOpen": False},
            }

        active_modals: list[str] = []
        modals: dict[str, Any] = {}
        avail: list[str] = []

        if self.tutorial_open:
            active_modals.append("tutorial")
            modals["tutorial"] = {"open": True, "activePanels": ["tutorialOpenShutterDoor"]}
            avail.append("dismiss_tutorials")
        if self.news_open:
            active_modals.append("news")
            modals["news"] = {"open": True, "headlines": [{"title": "Daily News", "text": "Watches in demand!"}]}
            avail.append("close_news")
        if self.start_of_day_open:
            active_modals.append("start_of_day")
            modals["start_of_day"] = {"open": True}
            avail.append("start_day")
        if self.end_of_day_open:
            active_modals.append("end_of_day")
            modals["end_of_day"] = {"open": True, "hasToggleableService": True}
            avail.extend(["set_nightly_service", "end_day"])
        if self.close_shutter_confirm_open:
            active_modals.append("close_shutter_confirm")
            modals["close_shutter_confirm"] = {"open": True}
            avail.append("confirm_close_shutter")

        offers: list[dict[str, Any]] = []
        for it in self.front_counter:
            if self.client and self.client["isBuying"] and it.get("isOwned"):
                val = round(float(it["unitValue"]) * 1.2 * self.price_mult)
                offers.append(
                    {
                        "container": "front_counter",
                        "uniqueId": it["uniqueId"],
                        "name": it["name"],
                        "finalOfferValue": val,
                        "notBuyingReason": None,
                    }
                )
            elif self.client and self.client["isSelling"] and not it.get("isOwned"):
                val = round(float(it["negotiatedValue"]) * self.price_mult)
                offers.append(
                    {
                        "container": "front_counter",
                        "uniqueId": it["uniqueId"],
                        "name": it["name"],
                        "finalOfferValue": val,
                        "notBuyingReason": None,
                    }
                )

        multi_sell = sum(o["finalOfferValue"] for o in offers if self.client and self.client["isBuying"])
        bargain = {
            "isOpen": self.client is not None and not self.client["isBusinessComplete"],
            "canOfferDiscount": False,
            "canOfferMarkup": bool(self.client and self.client["isBuying"] and not self.markup_offered and offers),
            "canBlackmail": False,
            "canOfferBuyingMarkup": False,
            "canDemandBuyingDiscount": bool(
                self.client and self.client["isSelling"] and not self.buying_discount_offered and offers
            ),
            "canThreatenAug": False,
            "discountOffered": False,
            "markupOffered": self.markup_offered,
            "blackmailOffered": False,
            "buyingMarkupOffered": False,
            "buyingDiscountOffered": self.buying_discount_offered,
            "threatenOffered": False,
            "chances": {
                "markup": [
                    {"percent": 10, "successChance": 0.85, "leaveChance": 0.05},
                    {"percent": 25, "successChance": 0.55, "leaveChance": 0.25},
                ],
                "buying_discount": [
                    {"percent": 10, "successChance": 0.80, "leaveChance": 0.05},
                    {"percent": 25, "successChance": 0.50, "leaveChance": 0.30},
                ],
            },
        }

        is_wanted = bool(self.client and self.client.get("isWanted"))
        is_aug = bool(self.client and self.client.get("isAug"))
        security = {
            "isClientArrestable": is_wanted or is_aug,
            "canReportClient": is_wanted or is_aug,
            "isClientWanted": is_wanted,
            "isClientSellingContraband": False,
            "isClientSellingStolen": False,
            "reportReward": 75 if is_wanted else 0,
            "isClientBeingArrested": False,
            "isHandlingShootout": False,
            "isSecurityAlarmActive": False,
            "isShootingUnlocked": True,
            "isShootingMode": self.shooting_mode,
            "canShoot": self.client is not None,
            "posterPulled": self.poster_pulled,
        }

        inspection: dict[str, Any] = {
            "isOpen": False,
            "currentItemId": None,
            "isConfrontLocked": self.item_confronted,
        }
        if self.client and self.client.get("has_fake_issue") and not self.item_confronted and self.front_counter:
            it = self.front_counter[0]
            inspection["itemAnalysis"] = {
                "itemId": it["uniqueId"],
                "category": "cigarette",
                "isClaimedGenuine": True,
                "isAppraisalItem": False,
                "issueToggles": [1, 3],
                "issueTags": ["lettering", "seal"],
                "hasFeatureMismatch": True,
            }

        active_svc_cost = sum(s["cost"] for s in self.services if s["unlocked"] and s["isUsing"])
        weekday_names = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"]
        weekday = self.day % 7
        affordable_wild = [
            {"id": u["id"], "title": u["title"], "subtitle": u["subtitle"], "cost": u["cost"]}
            for u in self.wild_upgrades
            if u["isReady"] and not u["isUnlocked"] and (self.cash + self.wild_favor) >= u["cost"]
        ]

        store_alerts: list[str] = []
        if not self.showcase:
            store_alerts.append("showcase_empty")
        if self.garbage_level >= 4:
            store_alerts.append("garbage_high")
        if self.day_without_insurance > 0:
            store_alerts.append("uninsured")

        if not active_modals:
            if self.store_state == "MORNING":
                avail.extend(["open_shutter", "auto_stock_showcase"])
            elif self.store_state == "OPEN":
                if self.client is None and self.client_queue:
                    avail.append("call_next_client")
                elif self.client is None:
                    avail.append("close_shutter")
                elif is_wanted:
                    avail.append("report_client")
                elif self.client.get("isSelling"):
                    avail.append("inspect_and_confront_all")
            elif self.store_state == "CLOSED":
                avail.append("sleep")

        return {
            "ok": True,
            "scene": "store",
            "timeScale": self.time_scale,
            "gameVersion": "1.0.2.2",
            "activeModals": active_modals,
            "modals": modals,
            "availableActions": avail,
            "store": {
                "day": self.day,
                "weekday": weekday,
                "weekdayName": weekday_names[weekday],
                "date": {"day": self.day, "weekday": weekday, "weekdayName": weekday_names[weekday]},
                "storeState": self.store_state,
                "cash": self.cash,
                "wildFavor": self.wild_favor,
                "rentValue": self.rent_value,
                "temporaryRent": 0,
                "dayUntilRent": self.day_until_rent,
                "canPayRent": self.cash >= self.rent_value,
                "hasBusinessPermit": False,
                "businessPermitPrice": 1500,
                "loanValue": 0,
                "dayUntilLoan": 0,
                "isPowerOn": True,
                "isPropertyPaid": False,
                "inventoryHash": f"h{self.day}{len(self.storage)}{len(self.showcase)}",
                "attractiveness": {"current": max(125, 250 - self.garbage_level * 12), "base": 250, "normalCustomerCount": 2},
                "garbageLevel": self.garbage_level,
                "isVandalized": self.is_vandalized,
                "dayWithoutInsurance": self.day_without_insurance,
                "canStartDay": self.start_of_day_open,
                "canEndDay": True,
                "canNextClient": self.store_state == "OPEN" and self.client is None and len(self.client_queue) > 0,
                "isClientPresent": self.client is not None,
                "canDismissClient": self.client is not None,
                "showcase": {
                    "hasMerchandise": len(self.showcase) > 0,
                    "seriousContraband": any(it.get("isContraband") for it in self.showcase),
                    "seriousStolen": False,
                    "predictions": [{"clientId": "buyer_watch", "chance": 50, "label": "Watch Buyer"}] if self.showcase else [],
                },
                "services": [dict(s) for s in self.services],
                "servicesTotalActiveCost": active_svc_cost,
                "canAffordActiveServices": self.cash >= active_svc_cost,
                "reputations": [
                    {
                        "factionId": "FACTION_LOWER_LEVEL",
                        "factionDisplay": "Lower Level",
                        "reputation": 25,
                        "reputationExact": 25.0,
                        "status": "established",
                        "unlockedPerks": ["LLREFERAL"],
                    }
                ],
                "uiStates": {
                    "startOfDayOpen": self.start_of_day_open,
                    "endOfDayOpen": self.end_of_day_open,
                    "confirmPanelOpen": False,
                    "confirmText": "",
                    "negotiationOpen": self.client is not None,
                    "bargainOpen": bargain["isOpen"],
                },
            },
            "opportunities": {
                "activatableItems": [],
                "undeployedSpecialItems": [
                    {"uniqueId": 701, "identifier": "smuggler_bay", "name": "Smuggler Bay", "shortDescription": "Hides contraband from security inspections."}
                ],
                "machineAlerts": [],
                "exchangeReady": [],
                "wildAffordable": affordable_wild,
                "storeAlerts": store_alerts,
            },
            "wildNetwork": {
                "readyCount": sum(1 for u in self.wild_upgrades if u["isReady"] and not u["isUnlocked"]),
                "affordableReady": affordable_wild,
                "upgrades": [dict(u) for u in self.wild_upgrades],
            },
            "inventories": {
                "storage": list(self.storage),
                "showcase": list(self.showcase),
                "front_counter": list(self.front_counter),
                "back_counter": [],
                "back_counter_extra": [],
                "hidden": [],
            },
            "client": (
                {
                    k: v
                    for k, v in self.client.items()
                    if k not in {"kind", "item", "intro_dialogue", "choice_dialogue", "has_fake_issue", "isWanted"}
                }
                if self.client
                else None
            ),
            "negotiation": {
                "isOpen": self.client is not None,
                "currentNegotiatedItemId": self.selected_item_id,
                "isTradeLocked": False,
                "canClientAfford": True,
                "multiSellValue": multi_sell,
                "stockPage": 0,
                "stockPageCount": 1,
                "counterItemOffers": offers,
            },
            "bargain": bargain,
            "dialogue": dict(self.dialogue),
            "security": security,
            "inspection": inspection,
            "afterhour": {"mapOpen": False, "isOutside": False, "visitLeftTonight": 0},
        }

    def _drain_non_choice(self) -> list[str]:
        texts: list[str] = []
        while self.dialogue.get("isActive") and not self.dialogue.get("isChoice"):
            txt = self.dialogue.get("clientText") or self.dialogue.get("plainText")
            if txt:
                texts.append(f"{self.dialogue.get('speaker')}: {txt}")
            self._exec_single("advance_dialogue", None)
        return texts

    def _exec_single(self, action: str, params: dict[str, Any] | None) -> dict[str, Any]:
        p = params or {}
        self.action_log.append((action, dict(p) if p else None))

        if action == "set_time_scale":
            scale = max(0.0, min(8.0, float(p.get("scale", 1.0))))
            self.time_scale = scale
            self.time_scale_history.append(scale)
            return {"ok": True, "action": action, "message": f"timeScale={scale}"}

        if action == "continue_game":
            self.scene = "store"
            self.store_state = "MORNING"
            self.start_of_day_open = True
            return {"ok": True, "action": action, "message": "Continued game"}

        if action == "start_day":
            self.start_of_day_open = False
            self.store_state = "MORNING"
            self._setup_day_clients()
            if self.enable_events and self.day == 1:
                self.tutorial_open = True
                self.news_open = True
            return {"ok": True, "action": action, "message": f"Started day {self.day}"}

        if action == "poster_toggle":
            self.poster_pulled = bool(p.get("pulled", False))
            return {"ok": True, "action": action, "message": f"posterPulled={self.poster_pulled}"}

        if action in {"move_item_nested", "move_to_nested"}:
            item_id = int(p.get("itemId", 0))
            target_cid = int(p.get("targetContainerId", 0))
            if target_cid != 701:
                return {"ok": False, "action": action, "error": "Unknown container"}
            for idx, it in enumerate(self.storage):
                if it["uniqueId"] == item_id:
                    moved_item = self.storage.pop(idx)
                    moved_item["isConcealed"] = True
                    self.smuggler_bay_contents.append(moved_item)
                    return {"ok": True, "action": action, "message": f"Moved #{item_id} into smuggler_bay"}
            return {"ok": False, "action": action, "error": f"Item {item_id} not found"}

        if action == "auto_stock_showcase":
            max_items = int(p.get("maxItems", 6))
            moved_ids: list[int] = []
            for it in list(self.storage):
                if len(moved_ids) >= max_items:
                    break
                if it.get("isContraband") or it.get("identifier") == "smuggler_bay":
                    continue
                self.storage.remove(it)
                self.showcase.append(it)
                moved_ids.append(it["uniqueId"])
            return {"ok": True, "action": action, "data": {"movedIds": moved_ids, "count": len(moved_ids)}}

        if action == "inspect_and_confront_all":
            confronted = 0
            items_out = []
            for it in self.front_counter:
                is_fake = bool(self.client and self.client.get("has_fake_issue") and not self.item_confronted)
                if is_fake:
                    self.item_confronted = True
                    self.price_mult *= 0.85
                    confronted += 1
                items_out.append({"uniqueId": it["uniqueId"], "name": it["name"], "isFake": is_fake, "confronted": is_fake})
            return {
                "ok": True,
                "action": action,
                "data": {"inspectedCount": len(items_out), "confrontedCount": confronted, "items": items_out, "drainedTexts": ["Seller: Fine, I'll lower the price!"]},
            }

        if action == "set_nightly_service":
            sid = str(p.get("id", ""))
            enabled = bool(p.get("enabled", True))
            for s in self.services:
                if s["id"] == sid or (sid == "CLEANING_SERVICE" and s["id"] == "JANITORIAL_SERVICE"):
                    s["isUsing"] = enabled
                    return {"ok": True, "action": action, "message": f"{s['id']}={enabled}"}
            return {"ok": False, "action": action, "error": f"Unknown service {sid}"}

        if action == "buy_wild_upgrade":
            uid = str(p.get("id", ""))
            for u in self.wild_upgrades:
                if u["id"] == uid and u["isReady"] and not u["isUnlocked"]:
                    cost = u["cost"]
                    if self.cash + self.wild_favor < cost:
                        return {"ok": False, "action": action, "error": "Insufficient funds"}
                    if self.wild_favor >= cost:
                        self.wild_favor -= cost
                    else:
                        rem = cost - self.wild_favor
                        self.wild_favor = 0
                        self.cash -= rem
                    u["isUnlocked"] = True
                    u["isReady"] = False
                    return {"ok": True, "action": action, "message": f"Unlocked {uid}"}
            return {"ok": False, "action": action, "error": f"Cannot buy {uid}"}

        if action == "dismiss_tutorials":
            self.tutorial_open = False
            return {"ok": True, "action": action, "message": "Dismissed tutorials"}

        if action == "close_news":
            self.news_open = False
            return {"ok": True, "action": action, "message": "Closed news"}

        if action == "open_shutter":
            self.store_state = "OPEN"
            return {"ok": True, "action": action, "message": "Opened shutter"}

        if action == "close_shutter":
            self.close_shutter_confirm_open = True
            return {"ok": True, "action": action, "message": "Opened close_shutter_confirm"}

        if action == "confirm_close_shutter":
            self.close_shutter_confirm_open = False
            if p.get("confirm", True):
                self.store_state = "CLOSED"
            return {"ok": True, "action": action, "message": "Closed shutter -> CLOSED"}

        if action == "sleep":
            if self.store_state != "CLOSED":
                return {"ok": False, "action": action, "error": f"Cannot sleep in {self.store_state}"}
            if p.get("confirm", False):
                return self._finish_night()
            self.end_of_day_open = True
            return {"ok": True, "action": action, "message": "Opened end_of_day"}

        if action == "end_day":
            self.end_of_day_open = False
            return self._finish_night()

        if action == "confront_item":
            toggles = p.get("toggles") or []
            if len(toggles) != 1:
                return {"ok": False, "action": action, "error": "Must confront with single toggle"}
            self.item_confronted = True
            self.price_mult *= 0.85
            return {"ok": True, "action": action, "message": f"Confronted toggle={toggles[0]}"}

        if action == "shooting_mode":
            self.shooting_mode = bool(p.get("enter", True))
            return {"ok": True, "action": action, "message": f"shootingMode={self.shooting_mode}"}

        if action == "shoot_client":
            if not p.get("confirm"):
                return {"ok": False, "action": action, "error": "confirm=true required"}
            if not (self.client and self.client.get("isAug")):
                return {"ok": False, "action": action, "error": "Refusing to shoot innocent"}
            self.cash += 120.0
            self.shooting_mode = False
            self.client = None
            return {"ok": True, "action": action, "message": "Shot Aug (+120)"}

        if action == "report_client":
            if self.client and self.client.get("isAug"):
                return {"ok": False, "action": action, "error": "Refusing to report Aug"}
            if not (self.client and self.client.get("isWanted")):
                return {"ok": False, "action": action, "error": "Client is not wanted"}
            self.cash += 75.0
            self.client = None
            self.front_counter = [it for it in self.front_counter if it.get("isOwned")]
            return {"ok": True, "action": action, "message": "Reported wanted client (+75)"}

        if action == "call_next_client":
            if not self.client_queue:
                return {"ok": False, "action": action, "error": "No clients left"}
            self.client = self.client_queue.pop(0)
            self.selected_item_id = None
            self.markup_offered = False
            self.buying_discount_offered = False
            self.item_confronted = False
            self.shooting_mode = False
            self.price_mult = 1.0
            self.front_counter = []
            if self.client.get("item"):
                self.front_counter.append(self.client["item"])
            if self.client.get("intro_dialogue"):
                self.dialogue = {
                    "isActive": True,
                    "isWaitingForAdvance": True,
                    "isChoice": False,
                    "speaker": self.client["displayName"],
                    "clientText": "Hello, looking for an antique watch!",
                    "plainText": "Hello, looking for an antique watch!",
                    "choices": [],
                }
            return {"ok": True, "action": action, "message": f"Called {self.client['displayName']}"}

        if action == "advance_dialogue":
            if self.client and self.client.get("choice_dialogue"):
                self.client["choice_dialogue"] = False
                self.dialogue = {
                    "isActive": True,
                    "isWaitingForAdvance": False,
                    "isChoice": True,
                    "speaker": self.client["displayName"],
                    "clientText": "Want to make a deal?",
                    "plainText": "Want to make a deal?",
                    "choices": [
                        {"index": 0, "text": "Sure, let's trade!", "interactable": True},
                        {"index": 1, "text": "Leave my shop.", "interactable": True},
                    ],
                }
            else:
                self.dialogue = {
                    "isActive": False,
                    "isWaitingForAdvance": False,
                    "isChoice": False,
                    "speaker": None,
                    "clientText": None,
                    "plainText": None,
                    "choices": [],
                }
            return {"ok": True, "action": action, "message": "Advanced dialogue"}

        if action == "select_choice":
            self.dialogue = {
                "isActive": False,
                "isWaitingForAdvance": False,
                "isChoice": False,
                "speaker": None,
                "clientText": None,
                "plainText": None,
                "choices": [],
            }
            return {"ok": True, "action": action, "message": f"Selected choice {p.get('index')}"}

        if action == "move_item":
            uid = int(p.get("uniqueId", 0))
            target = str(p.get("target", ""))
            found = None
            for src in (self.storage, self.showcase, self.front_counter):
                for idx, it in enumerate(src):
                    if it["uniqueId"] == uid:
                        found = src.pop(idx)
                        break
                if found:
                    break
            if not found:
                return {"ok": False, "action": action, "error": f"Item {uid} not found"}
            if target == "front_counter":
                self.front_counter.append(found)
            elif target == "showcase":
                self.showcase.append(found)
            else:
                self.storage.append(found)
            return {"ok": True, "action": action, "message": f"Moved {uid} to {target}", "data": {"moved": 1, "remaining": 0}}

        if action == "transfer_owned_to_storage":
            remaining = []
            for it in self.front_counter:
                if it.get("isOwned"):
                    self.storage.append(it)
                else:
                    remaining.append(it)
            self.front_counter = remaining
            return {"ok": True, "action": action, "message": "Returned owned items"}

        if action == "select_item":
            self.selected_item_id = int(p.get("uniqueId", 0))
            return {"ok": True, "action": action, "message": f"Selected {self.selected_item_id}"}

        if action == "bargain":
            btype = str(p.get("type", ""))
            pct = int(p.get("percent", 10))
            if btype == "markup":
                self.markup_offered = True
                self.price_mult *= 1.0 + pct / 100.0
                return {"ok": True, "action": action, "message": f"Markup +{pct}% accepted"}
            if btype == "buying_discount":
                self.buying_discount_offered = True
                self.price_mult *= 1.0 - pct / 100.0
                return {"ok": True, "action": action, "message": f"Discount -{pct}% accepted"}
            return {"ok": False, "action": action, "error": f"Unsupported bargain {btype}"}

        if action in {"sell_all", "sell_item"}:
            sold = [it for it in self.front_counter if it.get("isOwned")]
            if not sold:
                return {"ok": False, "action": action, "error": "No owned item on counter"}
            revenue = sum(round(float(it["unitValue"]) * 1.2 * self.price_mult) for it in sold)
            self.cash += revenue
            self.front_counter = [it for it in self.front_counter if not it.get("isOwned")]
            if self.client:
                self.client["isBusinessComplete"] = True
            return {"ok": True, "action": action, "message": f"Sold for {revenue}"}

        if action in {"buy_item", "buy_all"}:
            bought = [it for it in self.front_counter if not it.get("isOwned")]
            if not bought:
                return {"ok": False, "action": action, "error": "No seller item on counter"}
            target_items = (
                bought
                if action == "buy_all"
                else [it for it in bought if it["uniqueId"] == self.selected_item_id] or [bought[0]]
            )
            for it in target_items:
                cost = round(float(it["negotiatedValue"]) * self.price_mult)
                if self.cash < cost:
                    return {"ok": False, "action": action, "error": "Not enough cash"}
                self.cash -= cost
                it["isOwned"] = True
                it["boughtPrice"] = cost
                self.front_counter.remove(it)
                self.storage.append(it)
            if self.client:
                self.client["isBusinessComplete"] = True
            return {"ok": True, "action": action, "message": "Bought item"}

        if action == "dismiss_client":
            self.client = None
            self.front_counter = [it for it in self.front_counter if it.get("isOwned")]
            self.selected_item_id = None
            call_next = bool(p.get("callNext", True))
            if call_next and self.client_queue:
                return self._exec_single("call_next_client", None)
            return {"ok": True, "action": action, "message": "Dismissed client"}

        return {"ok": False, "action": action, "error": f"Unknown action: {action}"}

    def _finish_night(self) -> dict[str, Any]:
        for s in self.services:
            if s["unlocked"] and s["isUsing"]:
                self.cash -= s["cost"]
                if s["id"] == "JANITORIAL_SERVICE":
                    self.garbage_level = 0
                elif s["id"] == "INSURANCE_SERVICE":
                    self.day_without_insurance = 0
        self.day += 1
        self.day_until_rent = max(0, self.day_until_rent - 1)
        self.store_state = "MORNING"
        self.start_of_day_open = True
        return {"ok": True, "action": "sleep", "message": f"Slept to day {self.day}"}

    def handler(self, request: httpx.Request) -> httpx.Response:
        path = request.url.path
        if request.method == "GET" and path == "/health":
            return httpx.Response(
                200,
                json={
                    "ok": True,
                    "mod": "ProbablyStolen.McpBridge",
                    "version": "1.1.0",
                    "gameVersion": "1.0.2.2",
                    "endpoints": ["/health", "/state", "/descriptions", "/containers/nested", "/catalog", "/logs", "/action", "/actions"],
                },
            )
        if request.method == "GET" and path == "/descriptions":
            ids_str = request.url.params.get("ids", "")
            self.description_requests.append(ids_str)
            ids = [int(x) for x in ids_str.split(",") if x.strip()]
            return httpx.Response(
                200,
                json={
                    "ok": True,
                    "items": [
                        {
                            "uniqueId": uid,
                            "identifier": f"item_{uid}",
                            "name": f"Item {uid}",
                            "shortDescription": f"Native tooltip for #{uid}",
                            "longDescription": "",
                            "flavorText": "",
                        }
                        for uid in ids
                    ],
                    "notFound": [],
                },
            )
        if request.method == "GET" and path == "/state":
            return httpx.Response(200, json=self._build_state())
        if request.method == "POST" and path == "/action":
            body = json.loads(request.content.decode("utf-8"))
            return httpx.Response(200, json=self._exec_single(body["action"], body.get("params")))
        if request.method == "POST" and path == "/actions":
            if not self.support_batch_actions:
                return httpx.Response(404, json={"ok": False, "error": "Not found: POST /actions"})
            body = json.loads(request.content.decode("utf-8"))
            results = []
            stop_on_error = bool(body.get("stopOnError", True))
            overall_ok = True
            for spec in body.get("actions") or []:
                res = self._exec_single(spec["action"], spec.get("params"))
                results.append(res)
                if not res.get("ok"):
                    overall_ok = False
                    if stop_on_error:
                        break
            drained = self._drain_non_choice() if body.get("drainDialogue") else []
            return httpx.Response(
                200,
                json={
                    "ok": overall_ok,
                    "executed": len(results),
                    "total": len(body.get("actions") or []),
                    "drainedDialogueLines": len(drained),
                    "drainedTexts": drained,
                    "results": results,
                },
            )
        return httpx.Response(404, json={"ok": False, "error": f"Not found: {path}"})


def _make_mock_llm_transport(seen_windows: list[str], seen_drained: list[list[str]], trigger_wiki_once: bool = False) -> httpx.MockTransport:
    rule_oracle = RulePolicy()
    wiki_done = {"flag": False}

    def llm_handler(request: httpx.Request) -> httpx.Response:
        body = json.loads(request.content.decode("utf-8"))
        msgs = body["messages"]

        # If this is the follow-up turn after wiki lookup, verify wiki text arrived!
        if len(msgs) >= 4 and "本地百科查询结果" in msgs[-1]["content"]:
            payload = json.loads(msgs[1]["content"])
        else:
            payload = json.loads(msgs[-1]["content"])
            if payload.get("strategyWindow"):
                seen_windows.append(str(payload["strategyWindow"]))
            if payload.get("drainedTexts"):
                seen_drained.append(list(payload["drainedTexts"]))
            if trigger_wiki_once and not wiki_done["flag"]:
                wiki_done["flag"] = True
                return httpx.Response(
                    200,
                    json={
                        "id": "chatcmpl-wiki",
                        "choices": [
                            {
                                "index": 0,
                                "message": {
                                    "role": "assistant",
                                    "content": json.dumps({"thought": "先查一下暗灯和走私舱机制", "wiki_query": "暗灯"}, ensure_ascii=False),
                                },
                            }
                        ],
                    },
                )

        state = payload["state"]
        if "inventories" in state:
            rehydrated = {}
            for cname, items in state["inventories"].items():
                rehydrated[cname] = [
                    {
                        "uniqueId": it["id"],
                        "identifier": it.get("ident", ""),
                        "name": it.get("name", ""),
                        "isOwned": it.get("owned", False),
                        "unitValue": it.get("val", 0),
                        "trueValue": it.get("trueVal", it.get("val", 0)),
                        "boughtPrice": it.get("bought", 0),
                        "negotiatedValue": it.get("negoVal", 0),
                        "isContraband": bool(it.get("contraband")),
                        "isConcealed": bool(it.get("concealed")),
                        "itemTypes": it.get("types", []),
                        "features": [],
                    }
                    for it in items
                ]
            state["inventories"] = rehydrated

        dec = rule_oracle.decide(state)
        act = dec.actions[0]
        reply = {
            "thought": f"LLM决策：{dec.thought}",
            "plan_note": "灵活组合展示柜+走私舱" if act.action == "buy_item" else "",
            "build_plan": "Day 1-3: 混合走私舱+展柜+水培与地下交易路线" if payload.get("strategyWindow") else "",
            "action": act.action,
            "params": act.params,
        }
        return httpx.Response(
            200,
            json={
                "id": "chatcmpl-mock",
                "choices": [
                    {"index": 0, "message": {"role": "assistant", "content": json.dumps(reply, ensure_ascii=False)}}
                ],
            },
        )

    return httpx.MockTransport(llm_handler)


class TestAutoPlayerV11(unittest.TestCase):
    def test_rule_mode_v11_speed_5x_and_macros(self) -> None:
        game = StatefulMockGameV11(enable_events=True)
        with tempfile.TemporaryDirectory() as tmpdir:
            db_path = Path(tmpdir) / "memory.db"
            log_dir = Path(tmpdir) / "logs"
            bridge = BridgeClient(transport=httpx.MockTransport(game.handler))
            mem = RunMemory(db_path=db_path, log_dir=log_dir, enable_jsonl=True)
            cfg = RunnerConfig(
                mode="rule",
                speed=5.0,
                max_days=2,
                max_steps=140,
                step_delay=0.0,
                quiet=True,
            )
            runner = AutoPlayerRunner(cfg, bridge=bridge, memory=mem)
            stats = runner.run()

            self.assertEqual(stats.stopped_reason, "max_days_reached")
            self.assertGreaterEqual(game.day, 3)
            self.assertIn(5.0, game.time_scale_history)  # v1.1 supports speed up to 8.0!
            self.assertEqual(game.time_scale, 1.0)  # always restored on exit!
            self.assertEqual(game.garbage_level, 0)
            self.assertEqual(game.day_without_insurance, 0)

            action_names = [a for a, _ in game.action_log]
            self.assertIn("inspect_and_confront_all", action_names)
            self.assertIn("auto_stock_showcase", action_names)
            self.assertIn("buy_wild_upgrade", action_names)
            self.assertIn("set_nightly_service", action_names)
            self.assertIn("shooting_mode", action_names)
            self.assertIn("shoot_client", action_names)
            mem.close()
            bridge.close()

    def test_hybrid_mode_morning_night_windows_build_plan_wiki_tooltips_and_drained_texts(self) -> None:
        game = StatefulMockGameV11(enable_events=True)
        seen_windows: list[str] = []
        seen_drained: list[list[str]] = []
        with tempfile.TemporaryDirectory() as tmpdir:
            db_path = Path(tmpdir) / "hybrid.db"
            bridge = BridgeClient(transport=httpx.MockTransport(game.handler))
            mem = RunMemory(db_path=db_path, log_dir=None, enable_jsonl=False)
            llm = LLMPolicy(
                base_url="https://mock.llm/v1",
                api_key="test-key",
                model="mock-gpt",
                transport=_make_mock_llm_transport(seen_windows, seen_drained, trigger_wiki_once=True),
                bridge_client=bridge,
            )
            cfg = RunnerConfig(
                mode="hybrid",
                speed=5.0,
                pause_on_think=True,
                max_days=2,
                max_steps=150,
                step_delay=0.0,
                quiet=True,
            )
            runner = AutoPlayerRunner(cfg, bridge=bridge, memory=mem, llm_policy=llm)
            stats = runner.run()

            self.assertEqual(stats.stopped_reason, "max_days_reached")
            # Both Morning Prep and Night Strategy windows fired in hybrid mode!
            self.assertTrue(any("MORNING_PREP" in w for w in seen_windows))
            self.assertTrue(any("NIGHT_STRATEGY" in w for w in seen_windows))
            # Zero-loss drainedTexts reached LLM!
            self.assertGreater(len(seen_drained), 0)
            # Native descriptions fetched on-demand for unseen item identifiers!
            self.assertGreater(len(game.description_requests), 0)
            # Auto-pause toggled 0.0 and restored 5.0, then 1.0 on exit!
            self.assertIn(0.0, game.time_scale_history)
            self.assertIn(5.0, game.time_scale_history)
            self.assertEqual(game.time_scale, 1.0)

            # build_plan persisted in SQLite meta table across DB reopen!
            self.assertIn("混合走私舱", mem.get_build_plan())
            mem.close()
            mem2 = RunMemory(db_path=db_path, log_dir=None, enable_jsonl=False)
            self.assertIn("混合走私舱", mem2.get_build_plan())
            mem2.close()
            llm.close()
            bridge.close()

    def test_wiki_search_smoke_and_llm_decision_parsing(self) -> None:
        for kw in ("暗灯", "扒手", "料斗", "屠宰", "喂食", "冰箱", "谈价机", "水培", "化学", "售货机", "改枪", "交易所"):
            res = search_wiki(kw, max_chars=1500)
            self.assertTrue(res["ok"], f"wiki failed for {kw}")
            self.assertGreater(res["matchCount"], 0, f"wiki empty for {kw}")
        self.assertIn("foodThief", search_wiki("暗灯", max_chars=2000)["text"])
        self.assertIn("hopper_action", search_wiki("料斗", max_chars=2000)["text"])
        self.assertIn("machine_set_widget", search_wiki("屠宰", max_chars=2000)["text"])

        dec = parse_llm_decision(
            '{"thought":"t","plan_note":"n","build_plan":"bp","action":"buy_item","params":{}}'
        )
        self.assertEqual(dec.build_plan, "bp")
        self.assertEqual(dec.actions[0].action, "buy_item")

    def test_watchdog_and_batch_fallback(self) -> None:
        wd = StuckWatchdog(stuck_threshold=3, fail_threshold=2)
        modal_state = {
            "ok": True,
            "scene": "store",
            "activeModals": ["tutorial", "phone_dialogue"],
            "phone": {"dialogue": {"isActive": True, "isChoice": False}},
            "store": {"day": 1, "storeState": "OPEN", "cash": 500, "isClientPresent": True, "canDismissClient": True, "uiStates": {}},
            "client": {"displayName": "Stuck NPC", "isBuying": True, "isSelling": False, "isBusinessComplete": False},
            "inventories": {"front_counter": [], "storage": []},
            "dialogue": {"isActive": False},
        }
        self.assertFalse(wd.observe(modal_state, last_action="sell_all", last_ok=False).is_stuck)
        s2 = wd.observe(modal_state, last_action="sell_all", last_ok=False)
        self.assertTrue(s2.is_stuck)
        self.assertEqual(s2.fallback_decision.actions[0].action, "dismiss_tutorials")

        game_old = StatefulMockGameV11(support_batch_actions=False)
        bridge_old = BridgeClient(transport=httpx.MockTransport(game_old.handler))
        res_old = bridge_old.execute_actions([{"action": "continue_game"}, {"action": "start_day"}])
        self.assertTrue(res_old["ok"])
        self.assertEqual(len(res_old["results"]), 2)
        bridge_old.close()


if __name__ == "__main__":
    unittest.main()

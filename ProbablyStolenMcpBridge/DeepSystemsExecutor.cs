using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProbablyStolenMcpBridge
{
    public static class DeepSystemsExecutor
    {
        private static float _lastLampClickTime = -10f;

        public static JObject TryExecute(string key, JObject p)
        {
            switch (key)
            {
                // P0: Nightly Services & Wild Network
                case "set_nightly_service":
                    return DoSetNightlyService(key, p);
                case "buy_wild_upgrade":
                    return DoBuyWildUpgrade(key, p);
                case "open_wild_network":
                    return DoOpenWildNetwork(key);
                case "close_wild_network":
                    return DoCloseWildNetwork(key);

                // P0/P1: Nested containers & Universal Item Interactions (GameItemFunc)
                case "move_to_nested":
                case "move_item_nested":
                    return DoMoveToNested(key, p);
                case "take_from_nested":
                case "take_item_nested":
                    return DoTakeFromNested(key, p);
                case "item_target_item":
                case "item_target":
                    return DoItemTargetItem(key, p);
                case "item_activate":
                    return DoItemActivate(key, p);
                case "item_toggle":
                    return DoItemToggle(key, p);

                // P0/P1: Poster, Magnifier, Shooting, Appraisal, Plant Analyser, Barter
                case "poster_toggle":
                    return DoPosterToggle(key, p);
                case "open_magnifier":
                    return DoMagnifyingMode(key, "enter");
                case "close_magnifier":
                    return DoMagnifyingMode(key, "exit");
                case "toggle_magnifier_zoom":
                    return DoMagnifyingMode(key, "toggle_zoom");
                case "magnifying_mode":
                    return DoMagnifyingMode(key, ExtendedActionExecutor.GetStringParam(p, "op", "enter"));
                case "enter_shooting_mode":
                    return DoShootingMode(key, true);
                case "exit_shooting_mode":
                    return DoShootingMode(key, false);
                case "shooting_mode":
                    return DoShootingMode(key, ExtendedActionExecutor.GetBoolParam(p, "enter", true));
                case "appraisal_promote":
                    return DoAppraisalPromote(key, p);
                case "appraisal_set_blacklist":
                    return DoAppraisalSetBlacklist(key, p);
                case "scan_plant":
                    return DoScanPlant(key, p);
                case "close_plant_analyser":
                    return DoClosePlantAnalyser(key);
                case "barter_switch_page":
                    return DoBarterSwitchPage(key, p);

                // P1: Requests, Scratchers, Store Fixtures / UI Panels
                case "fill_request":
                    return DoFillRequest(key, p);
                case "open_scratcher":
                    return DoOpenScratcher(key, p);
                case "close_scratcher":
                    return DoCloseScratcher(key);
                case "scratch_all":
                case "scratch_ticket":
                    return DoScratchTicket(key, p);
                case "open_pc":
                    return DoOpenPC(key);
                case "close_pc":
                    return DoClosePC(key);
                case "open_news":
                    return DoOpenNews(key);
                case "open_notebook":
                    return DoOpenNotebook(key);
                case "close_notebook":
                    return DoCloseNotebook(key);
                case "open_calendar":
                    return DoOpenCalendar(key, p);
                case "close_calendar":
                    return DoCloseCalendar(key);
                case "open_record":
                    return DoOpenRecord(key);
                case "close_record":
                    return DoCloseRecord(key);
                case "open_recorder":
                    return DoOpenRecorder(key);
                case "close_recorder":
                    return DoCloseRecorder(key);
                case "close_paper_ui":
                    return DoClosePaperUI(key);

                // P2: ChemFinisher, Gun Modding, Labeler, Vending, Decorations, Lamp
                case "chem_finisher_open":
                    return DoChemFinisherOpen(key, p);
                case "chem_finisher_craft":
                    return DoChemFinisherCraft(key, p);
                case "chem_finisher_close":
                    return DoChemFinisherClose(key);
                case "gun_mod_install":
                    return DoGunModInstall(key, p);
                case "gun_mod_remove":
                    return DoGunModRemove(key, p);
                case "gun_repair":
                    return DoGunRepair(key, p);
                case "gun_disassemble":
                    return DoGunDisassemble(key, p);
                case "gun_frame_finish":
                    return DoGunFrameFinish(key, p);
                case "labeler_rename":
                    return DoLabelerRename(key, p);
                case "labeler_open":
                    return DoLabelerOpen(key, p);
                case "labeler_repeat":
                    return DoLabelerRepeat(key);
                case "labeler_close":
                    return DoLabelerClose(key);
                case "vending_collect_cash":
                    return DoVendingCollectCash(key, p);
                case "vending_stock":
                    return DoVendingStock(key, p);
                case "set_decoration":
                    return DoSetDecoration(key, p);
                case "lamp_control":
                    return DoLampControl(key, p);

                // v1.1.0 One-shot macro actions
                case "inspect_and_confront_all":
                    return DoInspectAndConfrontAll(key);
                case "auto_stock_showcase":
                    return DoAutoStockShowcase(key, p);

                // v1.1.1 BlackLamp, Universal Widgets, Configure, Hopper & Special Machine Upgrades
                case "set_black_lamp_target":
                    return DoSetBlackLampTarget(key, p);
                case "item_widgets":
                    return DoItemWidgets(key, p);
                case "machine_set_widget":
                    return DoMachineSetWidget(key, p);
                case "item_configure":
                    return DoItemConfigure(key, p);
                case "hopper_action":
                    return DoHopperAction(key, p);
                case "machine_special":
                    return DoMachineSpecial(key, p);

                default:
                    return null;
            }
        }

        // ==================== Nightly Services & Wild Network ====================

        private static JObject DoSetNightlyService(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            string rawId = ExtendedActionExecutor.GetStringParam(p, "id", null);
            if (string.IsNullOrWhiteSpace(rawId))
            {
                return Fail(action, "Missing param 'id'");
            }
            if (!ExtendedActionExecutor.HasParam(p, "enabled"))
            {
                return Fail(action, "Missing param 'enabled'");
            }
            bool enabled = ExtendedActionExecutor.GetBoolParam(p, "enabled", true);

            string serviceId = rawId.Trim();
            if (string.Equals(serviceId, "CLEANING_SERVICE", StringComparison.OrdinalIgnoreCase))
            {
                serviceId = StoreService.JANITORIAL_SERVICE;
            }

            StoreService svc = StoreService.FindServiceByID(serviceId);
            if (svc == null && PlayerStore.Instance.storeService != null)
            {
                for (int i = 0; i < PlayerStore.Instance.storeService.Count; i++)
                {
                    StoreService cand = PlayerStore.Instance.storeService[i];
                    if (cand != null && string.Equals(cand.id, serviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        svc = cand;
                        break;
                    }
                }
            }

            if (svc == null)
            {
                return Fail(action, "Unknown nightly service: " + rawId);
            }
            if (!svc.unlocked)
            {
                return Fail(action, "Nightly service is not unlocked: " + svc.id);
            }
            if (svc.isMandatory)
            {
                return Fail(action, "Nightly service is mandatory and cannot be toggled: " + svc.id);
            }
            if (svc.IsOnCooldown())
            {
                return Fail(action, "Nightly service is on cooldown (" + svc.currentCooldown + " days left): " + svc.id);
            }

            svc.UpdateCost();
            svc.isUsing = enabled;
            if (EndOfDayUIManager.Instance != null && EndOfDayUIManager.Instance.IsOpen)
            {
                EndOfDayUIManager.Instance.RefreshUI();
            }

            return Ok(action, (enabled ? "Enabled " : "Disabled ") + svc.id, new JObject
            {
                ["id"] = svc.id,
                ["isUsing"] = svc.isUsing,
                ["cost"] = svc.cost
            });
        }

        private static JObject DoBuyWildUpgrade(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.networkUpgrade == null)
            {
                return Fail(action, "PlayerStore or networkUpgrade not available");
            }
            string id = ExtendedActionExecutor.GetStringParam(p, "id", null);
            if (string.IsNullOrWhiteSpace(id))
            {
                return Fail(action, "Missing param 'id'");
            }

            PlayerStore ps = PlayerStore.Instance;
            if (!ps.networkUpgrade.TryGetValue(id, out NetworkUpgrade upg) || upg == null)
            {
                foreach (KeyValuePair<string, NetworkUpgrade> kv in ps.networkUpgrade)
                {
                    if (string.Equals(kv.Key, id, StringComparison.OrdinalIgnoreCase))
                    {
                        id = kv.Key;
                        upg = kv.Value;
                        break;
                    }
                }
            }
            if (upg == null)
            {
                return Fail(action, "Unknown Wild Network upgrade: " + id);
            }
            if (upg.IsUnlocked())
            {
                return Fail(action, "Upgrade already unlocked: " + id);
            }
            if (!upg.IsReady())
            {
                string missing = GameStateReader.Safe(() => upg.GetMissingPrerequisite(), null);
                return Fail(action, "Upgrade is not ready: " + id + (string.IsNullOrEmpty(missing) ? "" : " (missing: " + missing + ")"));
            }

            int cost = upg.GetCost();
            if (ps.playerCash + ps.wildFavor < cost)
            {
                return Fail(action, "Insufficient funds for " + id + " (cost " + cost + ", cash " + ps.playerCash + " + wildFavor " + ps.wildFavor + ")");
            }

            int favorSpent = 0;
            int cashSpent = 0;
            if (ps.wildFavor >= cost)
            {
                favorSpent = cost;
                ps.wildFavor -= cost;
            }
            else
            {
                favorSpent = ps.wildFavor;
                cashSpent = cost - ps.wildFavor;
                ps.wildFavor = 0;
                ps.playerCash -= cashSpent;
            }

            RunStats.OnWildUpgradeBought(cashSpent);
            upg.Unlock();
            if (WildNetworkUI.IsOpen)
            {
                WildNetworkUI.RefreshAll();
            }

            return Ok(action, "Purchased Wild Network upgrade " + id, new JObject
            {
                ["id"] = id,
                ["cost"] = cost,
                ["favorSpent"] = favorSpent,
                ["cashSpent"] = cashSpent,
                ["remainingCash"] = ps.playerCash,
                ["remainingWildFavor"] = ps.wildFavor
            });
        }

        private static JObject DoOpenWildNetwork(string action)
        {
            WildNetworkUI.Open(false);
            return Ok(action, "Opened WildNetworkUI");
        }

        private static JObject DoCloseWildNetwork(string action)
        {
            WildNetworkUI.Close();
            return Ok(action, "Closed WildNetworkUI");
        }

        // ==================== Nested Containers & Universal Item Interactions ====================

        private static JObject DoMoveToNested(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            if (!ExtendedActionExecutor.HasParam(p, "itemId") || !ExtendedActionExecutor.HasParam(p, "targetContainerId"))
            {
                return Fail(action, "Missing 'itemId' or 'targetContainerId'");
            }
            int itemId = ExtendedActionExecutor.GetIntParam(p, "itemId", 0);
            int targetContainerId = ExtendedActionExecutor.GetIntParam(p, "targetContainerId", 0);
            int subInvIndex = ExtendedActionExecutor.GetIntParam(p, "subInvIndex", 0);
            int amount = ExtendedActionExecutor.GetIntParam(p, "amount", -1);

            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(itemId);
            GameItem container = EmporiumEntry.Instance.FindItemByUniqueID(targetContainerId);
            if (item == null || container == null)
            {
                return Fail(action, "Item or target container not found");
            }

            List<GameInventory> subInvs = NestedContainerHelper.GetSubInventories(container);
            if (subInvIndex < 0 || subInvIndex >= subInvs.Count)
            {
                return Fail(action, "subInvIndex out of range (container has " + subInvs.Count + " sub-inventories)");
            }

            GameInventory dest = subInvs[subInvIndex];
            GameInventory prev = item.parentInventory;
            if (!NestedContainerHelper.SafeMoveWithRollback(prev, dest, item, amount, out int moved, out int remaining))
            {
                return Fail(action, "Target nested container could not accept item " + itemId + "; rolled back");
            }

            if (NegociationUIManager.Instance != null)
            {
                NegociationUIManager.Instance.RefreshUI();
            }

            return Ok(action, "Moved item into nested container", new JObject
            {
                ["itemId"] = itemId,
                ["targetContainerId"] = targetContainerId,
                ["subInvIndex"] = subInvIndex,
                ["moved"] = moved,
                ["remaining"] = remaining,
                ["isConcealed"] = GameStateReader.Safe(() => ContrabandHelper.IsConcealedFromInspection(item), false)
            });
        }

        private static JObject DoTakeFromNested(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "containerId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'containerId'");
            }
            int containerId = ExtendedActionExecutor.GetIntParam(p, "containerId", 0);
            int subInvIndex = ExtendedActionExecutor.GetIntParam(p, "subInvIndex", 0);
            string targetName = ExtendedActionExecutor.GetStringParam(p, "target", "storage");
            int amount = ExtendedActionExecutor.GetIntParam(p, "amount", -1);

            GameItem container = EmporiumEntry.Instance.FindItemByUniqueID(containerId);
            if (container == null)
            {
                return Fail(action, "Container not found: " + containerId);
            }
            GameGridInventory dest = GameStateReader.ResolveContainer(EmporiumEntry.Instance, targetName);
            if (dest == null)
            {
                return Fail(action, "Unknown target container: " + targetName);
            }

            List<GameInventory> subInvs = NestedContainerHelper.GetSubInventories(container);
            if (subInvIndex < 0 || subInvIndex >= subInvs.Count)
            {
                return Fail(action, "subInvIndex out of range (container has " + subInvs.Count + " sub-inventories)");
            }

            GameInventory src = subInvs[subInvIndex];
            if (src == null || src.childItems == null)
            {
                return Fail(action, "Nested sub-inventory has no items");
            }

            int? specificId = ExtendedActionExecutor.HasParam(p, "itemId")
                ? (int?)ExtendedActionExecutor.GetIntParam(p, "itemId", 0)
                : null;

            var toMove = new List<GameItem>();
            for (int i = 0; i < src.childItems.Count; i++)
            {
                GameItem child = src.childItems[i];
                if (child == null) continue;
                if (specificId == null || child.uniqueId == specificId.Value)
                {
                    toMove.Add(child);
                }
            }

            int movedItems = 0;
            int rolledBack = 0;
            for (int i = 0; i < toMove.Count; i++)
            {
                if (NestedContainerHelper.SafeMoveWithRollback(src, dest, toMove[i], amount, out int _, out int _))
                {
                    movedItems++;
                }
                else
                {
                    rolledBack++;
                }
            }

            if (NegociationUIManager.Instance != null)
            {
                NegociationUIManager.Instance.RefreshUI();
            }

            if (movedItems == 0 && rolledBack > 0)
            {
                return Fail(action, "Target container '" + targetName + "' could not accept items from nested container; rolled back");
            }

            return Ok(action, "Took items from nested container", new JObject
            {
                ["containerId"] = containerId,
                ["target"] = targetName,
                ["movedItems"] = movedItems,
                ["rolledBackItems"] = rolledBack
            });
        }

        private static JObject DoItemTargetItem(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "sourceId") || !ExtendedActionExecutor.HasParam(p, "targetId"))
            {
                return Fail(action, "Missing 'sourceId' or 'targetId'");
            }
            int sourceId = ExtendedActionExecutor.GetIntParam(p, "sourceId", 0);
            int targetId = ExtendedActionExecutor.GetIntParam(p, "targetId", 0);

            GameItem source = EmporiumEntry.Instance.FindItemByUniqueID(sourceId);
            GameItem target = EmporiumEntry.Instance.FindItemByUniqueID(targetId);
            if (source == null || target == null)
            {
                return Fail(action, "Source or target item not found");
            }
            if (!source.MayTarget(target) || !source.CanTarget(target))
            {
                return Fail(action, "Item " + sourceId + " cannot target item " + targetId);
            }

            source.Target(target);
            if (NegociationUIManager.Instance != null)
            {
                NegociationUIManager.Instance.RefreshUI();
            }
            return Ok(action, "Applied item " + sourceId + " onto item " + targetId, new JObject
            {
                ["sourceId"] = sourceId,
                ["targetId"] = targetId
            });
        }

        private static JObject DoItemActivate(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            if (!item.MayActivateSlotItem() || !item.CanActivateSlotItem())
            {
                return Fail(action, "Item cannot be activated: " + uid);
            }
            item.ActivateSlotItem();
            return Ok(action, "Activated item " + uid, new JObject { ["uniqueId"] = uid });
        }

        private static JObject DoItemToggle(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            if (!item.MayToggleSlotItem() || !item.CanToggleSlotItem())
            {
                return Fail(action, "Item cannot be toggled: " + uid);
            }
            item.ToggleSlotItem();
            return Ok(action, "Toggled item " + uid, new JObject { ["uniqueId"] = uid });
        }

        // ==================== Poster, Magnifier, Shooting, Appraisal, Plant, Barter ====================

        private static JObject DoPosterToggle(string action, JObject p)
        {
            if (StorePoster.Instance == null)
            {
                return Fail(action, "StorePoster not available");
            }
            bool targetPulled = ExtendedActionExecutor.HasParam(p, "pulled")
                ? ExtendedActionExecutor.GetBoolParam(p, "pulled", false)
                : !StorePoster.Instance.isPulled;

            if (targetPulled)
            {
                StorePoster.Instance.PullDown(false);
            }
            else
            {
                StorePoster.Instance.PullUp(false);
            }
            return Ok(action, targetPulled ? "Pulled poster down (hidden stash exposed)" : "Pulled poster up (hidden stash concealed)", new JObject
            {
                ["isPulled"] = StorePoster.Instance.isPulled
            });
        }

        private static JObject DoMagnifyingMode(string action, string op)
        {
            if (StoreUIManager.Instance == null)
            {
                return Fail(action, "StoreUIManager not available");
            }
            string mode = (op ?? "enter").Trim().ToLowerInvariant();
            switch (mode)
            {
                case "enter":
                    StoreUIManager.Instance.EnterMagnifyingMode();
                    return Ok(action, "Entered magnifying mode", new JObject { ["isMagnifyingMode"] = StoreUIManager.Instance.isMagnifyingMode });
                case "exit":
                    StoreUIManager.Instance.ExitMagnifyingMode();
                    return Ok(action, "Exited magnifying mode", new JObject { ["isMagnifyingMode"] = StoreUIManager.Instance.isMagnifyingMode });
                case "toggle_zoom":
                    StoreUIManager.Instance.ToggleMagnifyZoom();
                    return Ok(action, "Toggled magnifying zoom");
                default:
                    return Fail(action, "Unknown magnifying_mode op: " + op);
            }
        }

        private static JObject DoShootingMode(string action, bool enter)
        {
            if (StoreUIManager.Instance == null)
            {
                return Fail(action, "StoreUIManager not available");
            }
            if (enter)
            {
                if (PlayerStore.HasInstance && PlayerStore.Instance != null && !PlayerStore.Instance.isShootingUnlocked)
                {
                    return Fail(action, "Shooting mode is not unlocked");
                }
                StoreUIManager.Instance.EnterShootingMode();
                return Ok(action, "Entered shooting mode", new JObject { ["isShootingMode"] = StoreUIManager.Instance.isShootingMode });
            }
            StoreUIManager.Instance.ExitShootingMode();
            return Ok(action, "Exited shooting mode", new JObject { ["isShootingMode"] = StoreUIManager.Instance.isShootingMode });
        }

        private static JObject DoAppraisalPromote(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            bool accept = ExtendedActionExecutor.GetBoolParam(p, "accept", true);
            bool permanent = ExtendedActionExecutor.GetBoolParam(p, "permanent", false);

            if (!accept)
            {
                if (permanent)
                {
                    AppraisalRankHelper.DeclinePromotionForGood();
                    return Ok(action, "Permanently declined appraisal promotion");
                }
                AppraisalRankHelper.DeclinePromotionForNow();
                return Ok(action, "Declined appraisal promotion for now");
            }

            if (!AppraisalRankHelper.IsPromotionReady())
            {
                return Fail(action, "Appraisal promotion is not ready");
            }
            int currentRank = AppraisalRankHelper.GetRank();
            int cost = AppraisalRankHelper.GetPromotionCost(currentRank + 1);
            PlayerStore ps = PlayerStore.Instance;
            if (ps.playerCash < cost)
            {
                return Fail(action, "Insufficient cash for appraisal promotion (need " + cost + ", have " + ps.playerCash + ")");
            }

            ps.playerCash -= cost;
            AppraisalRankHelper.Promote();
            return Ok(action, "Promoted appraiser rank", new JObject
            {
                ["newRank"] = AppraisalRankHelper.GetRank(),
                ["costPaid"] = cost,
                ["remainingCash"] = ps.playerCash
            });
        }

        private static JObject DoAppraisalSetBlacklist(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            string typeId = ExtendedActionExecutor.GetStringParam(p, "itemTypeId", null);
            if (string.IsNullOrWhiteSpace(typeId))
            {
                return Fail(action, "Missing param 'itemTypeId'");
            }
            bool blocked = ExtendedActionExecutor.GetBoolParam(p, "blocked", true);

            AppraisalItemType itemType = AppraisalItemRegistry.Get(typeId);
            if (itemType == null)
            {
                return Fail(action, "Unknown appraisal itemTypeId: " + typeId);
            }

            PlayerStore ps = PlayerStore.Instance;
            if (ps.appraisalBlacklist == null)
            {
                ps.appraisalBlacklist = new List<string>();
            }
            int rank = AppraisalRankHelper.GetRank();

            if (blocked)
            {
                if (!AppraisalItemRegistry.CanBlock(itemType, rank))
                {
                    return Fail(action, "Cannot block appraisal itemTypeId '" + typeId + "' at rank " + rank);
                }
                if (AppraisalItemRegistry.IsLastAllowed(itemType, rank))
                {
                    return Fail(action, "Cannot block last remaining allowed appraisal item type: " + typeId);
                }
                if (!ps.appraisalBlacklist.Contains(itemType.id))
                {
                    ps.appraisalBlacklist.Add(itemType.id);
                }
            }
            else
            {
                ps.appraisalBlacklist.Remove(itemType.id);
            }

            return Ok(action, (blocked ? "Blocked " : "Unblocked ") + itemType.id, new JObject
            {
                ["itemTypeId"] = itemType.id,
                ["blocked"] = AppraisalItemRegistry.IsBlocked(itemType, rank)
            });
        }

        private static JObject DoScanPlant(string action, JObject p)
        {
            if (PlantAnalyserUIManager.Instance == null || EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "PlantAnalyserUIManager unavailable or missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Seed item not found: " + uid);
            }
            PlantAnalyserUIManager.Instance.OpenUI(item);
            return Ok(action, "Opened plant analyser for " + uid, new JObject
            {
                ["uniqueId"] = uid,
                ["contaminantSensitivity"] = GameStateReader.Safe(() => PlantAnalyserUIManager.Instance.GetContaminantSentitivity(item), null)
            });
        }

        private static JObject DoClosePlantAnalyser(string action)
        {
            if (PlantAnalyserUIManager.Instance == null)
            {
                return Fail(action, "PlantAnalyserUIManager not available");
            }
            PlantAnalyserUIManager.Instance.HideUI();
            return Ok(action, "Closed plant analyser");
        }

        private static JObject DoBarterSwitchPage(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.currentClientInstance == null)
            {
                return Fail(action, "No active client");
            }
            StoreClient client = PlayerStore.Instance.currentClientInstance.GetClientBlueprint();
            if (client == null || client.barterOffer == null || !client.barterOffer.UseOfferSets())
            {
                return Fail(action, "Current client has no multi-page barter offer");
            }
            int offset = ExtendedActionExecutor.GetIntParam(p, "offset", 1);
            client.barterOffer.ShowSetByOffset(offset);
            return Ok(action, "Switched barter offer page", new JObject
            {
                ["currentSetIndex"] = client.barterOffer.currentSetIndex,
                ["offerSetCount"] = client.barterOffer.OfferSetCount()
            });
        }

        // ==================== Requests, Scratchers, Fixtures ====================

        private static JObject DoFillRequest(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.storeRequests == null)
            {
                return Fail(action, "PlayerStore or storeRequests not available");
            }
            string id = ExtendedActionExecutor.GetStringParam(p, "id", null);
            if (string.IsNullOrWhiteSpace(id))
            {
                return Fail(action, "Missing param 'id'");
            }
            StoreRequest matched = null;
            for (int i = 0; i < PlayerStore.Instance.storeRequests.Count; i++)
            {
                StoreRequest r = PlayerStore.Instance.storeRequests[i];
                if (r != null && string.Equals(r.id, id, StringComparison.OrdinalIgnoreCase))
                {
                    matched = r;
                    break;
                }
            }
            if (matched == null)
            {
                return Fail(action, "StoreRequest not found: " + id);
            }
            if (!matched.CanFillRequest())
            {
                return Fail(action, "Cannot fill request '" + id + "' (missing required items)");
            }
            matched.FillRequest();
            return Ok(action, "Filled request " + id, new JObject
            {
                ["id"] = id,
                ["creditReward"] = matched.creditReward,
                ["reputationReward"] = matched.reputationReward
            });
        }

        private static JObject DoOpenScratcher(string action, JObject p)
        {
            if (ScratcherUIManager.Instance == null || EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "ScratcherUIManager unavailable or missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null || !item.IsTag(ScratcherHelper.SCRATCHER_TAG))
            {
                return Fail(action, "Scratcher item not found: " + uid);
            }
            ScratcherUIManager.Instance.OpenUI(item);
            return Ok(action, "Opened scratcher UI", new JObject { ["uniqueId"] = uid });
        }

        private static JObject DoCloseScratcher(string action)
        {
            if (ScratcherUIManager.Instance == null)
            {
                return Fail(action, "ScratcherUIManager not available");
            }
            ScratcherUIManager.Instance.CloseUI();
            return Ok(action, "Closed scratcher UI");
        }

        private static JObject DoScratchTicket(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            GameItem item = null;
            if (ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                item = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0));
            }
            else if (ScratcherUIManager.Instance != null)
            {
                item = ScratcherUIManager.Instance.currentActiveScratcherItem;
            }
            if (item == null || !item.IsTag(ScratcherHelper.SCRATCHER_TAG))
            {
                return Fail(action, "No valid scratcher item found");
            }

            ScratcherHelper.TryRerollForBetterLuck(item);
            for (int i = 0; i < 3; i++)
            {
                ScratcherHelper.MarkSymbolScratched(item, i);
            }
            int prizeValue = ScratcherHelper.UpdateValue(item);
            bool redeem = ExtendedActionExecutor.GetBoolParam(p, "redeem", true);
            bool redeemed = false;
            if (redeem && ScratcherHelper.CanRedeemPrize(item))
            {
                redeemed = ScratcherHelper.TryRedeemPrize(item);
            }
            if (ScratcherUIManager.Instance != null && ScratcherUIManager.Instance.ui != null && ScratcherUIManager.Instance.ui.activeInHierarchy)
            {
                ScratcherUIManager.Instance.CloseUI();
            }

            return Ok(action, "Scratched ticket", new JObject
            {
                ["uniqueId"] = item.uniqueId,
                ["prizeValue"] = prizeValue,
                ["redeemed"] = redeemed
            });
        }

        private static JObject DoOpenPC(string action)
        {
            if (PCUIManager.Instance == null) return Fail(action, "PCUIManager not available");
            PCUIManager.Instance.OpenUI();
            return Ok(action, "Opened PC UI");
        }

        private static JObject DoClosePC(string action)
        {
            if (PCUIManager.Instance == null) return Fail(action, "PCUIManager not available");
            PCUIManager.Instance.HideUI();
            return Ok(action, "Closed PC UI");
        }

        private static JObject DoOpenNews(string action)
        {
            if (NewsUIManager.Instance == null) return Fail(action, "NewsUIManager not available");
            NewsUIManager.Instance.PopulateUI();
            if (NewsUIManager.Instance.uiGameObject != null && !NewsUIManager.Instance.uiGameObject.activeInHierarchy)
            {
                NewsUIManager.Instance.ToggleUI();
            }
            return Ok(action, "Opened newspaper UI");
        }

        private static JObject DoOpenNotebook(string action)
        {
            if (NotebookUIManager.Instance == null) return Fail(action, "NotebookUIManager not available");
            NotebookUIManager.Instance.OpenUI();
            return Ok(action, "Opened notebook UI");
        }

        private static JObject DoCloseNotebook(string action)
        {
            if (NotebookUIManager.Instance == null) return Fail(action, "NotebookUIManager not available");
            NotebookUIManager.Instance.CloseUI();
            return Ok(action, "Closed notebook UI");
        }

        private static JObject DoOpenCalendar(string action, JObject p)
        {
            if (AdvCalendarUIManager.Instance == null) return Fail(action, "AdvCalendarUIManager not available");
            AdvCalendarUIManager.Instance.OpenUI();
            string tab = ExtendedActionExecutor.GetStringParam(p, "tab", null);
            if (!string.IsNullOrEmpty(tab))
            {
                switch (tab.Trim().ToLowerInvariant())
                {
                    case "calendar":
                        AdvCalendarUIManager.Instance.OnCalendarButtonClicked();
                        break;
                    case "nightly":
                    case "report":
                        AdvCalendarUIManager.Instance.OnNightlyReportButtonClicked();
                        break;
                    case "status":
                        AdvCalendarUIManager.Instance.OnStatusButtonClicked();
                        break;
                }
            }
            return Ok(action, "Opened calendar UI");
        }

        private static JObject DoCloseCalendar(string action)
        {
            if (AdvCalendarUIManager.Instance == null) return Fail(action, "AdvCalendarUIManager not available");
            AdvCalendarUIManager.Instance.CloseUI();
            return Ok(action, "Closed calendar UI");
        }

        private static JObject DoOpenRecord(string action)
        {
            if (RecordUIManager.Instance == null) return Fail(action, "RecordUIManager not available");
            RecordUIManager.Instance.OpenUI();
            return Ok(action, "Opened security record UI");
        }

        private static JObject DoCloseRecord(string action)
        {
            if (RecordUIManager.Instance == null) return Fail(action, "RecordUIManager not available");
            RecordUIManager.Instance.CloseUI();
            return Ok(action, "Closed security record UI");
        }

        private static JObject DoOpenRecorder(string action)
        {
            if (RecorderUIManager.Instance == null) return Fail(action, "RecorderUIManager not available");
            RecorderUIManager.Instance.OpenUI();
            return Ok(action, "Opened dialogue recorder UI");
        }

        private static JObject DoCloseRecorder(string action)
        {
            if (RecorderUIManager.Instance == null) return Fail(action, "RecorderUIManager not available");
            RecorderUIManager.Instance.CloseUI();
            return Ok(action, "Closed dialogue recorder UI");
        }

        private static JObject DoClosePaperUI(string action)
        {
            if (PaperUIManager.Instance == null) return Fail(action, "PaperUIManager not available");
            PaperUIManager.Instance.CloseAllPaperUI();
            return Ok(action, "Closed all paper UI");
        }

        // ==================== ChemFinisher, Gun Modding, Labeler, Vending, Decorations, Lamp ====================

        private static JObject DoChemFinisherOpen(string action, JObject p)
        {
            if (ChemFinisherUIManager.Instance == null || EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "machineId"))
            {
                return Fail(action, "ChemFinisherUIManager unavailable or missing 'machineId'");
            }
            int mid = ExtendedActionExecutor.GetIntParam(p, "machineId", 0);
            GameItem machine = EmporiumEntry.Instance.FindItemByUniqueID(mid);
            if (machine == null) return Fail(action, "ChemFinisher machine not found: " + mid);
            ChemFinisherUIManager.Instance.OpenUI(machine);
            return Ok(action, "Opened ChemFinisher UI", new JObject { ["machineId"] = mid });
        }

        private static JObject DoChemFinisherCraft(string action, JObject p)
        {
            if (ChemFinisherUIManager.Instance == null)
            {
                return Fail(action, "ChemFinisherUIManager not available");
            }
            string recipeId = ExtendedActionExecutor.GetStringParam(p, "recipeId", null);
            if (string.IsNullOrWhiteSpace(recipeId))
            {
                return Fail(action, "Missing param 'recipeId'");
            }
            if (ExtendedActionExecutor.HasParam(p, "machineId") && EmporiumEntry.Instance != null)
            {
                GameItem machine = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "machineId", 0));
                if (machine != null)
                {
                    ChemFinisherUIManager.Instance.OpenUI(machine);
                }
            }
            ChemFinisherUIManager.Instance.OnChemRecipeSelected(recipeId);
            return Ok(action, "Selected ChemFinisher recipe " + recipeId, new JObject { ["recipeId"] = recipeId });
        }

        private static JObject DoChemFinisherClose(string action)
        {
            if (ChemFinisherUIManager.Instance == null) return Fail(action, "ChemFinisherUIManager not available");
            ChemFinisherUIManager.Instance.HideUI();
            return Ok(action, "Closed ChemFinisher UI");
        }

        private static JObject DoGunModInstall(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null
                || !ExtendedActionExecutor.HasParam(p, "gunId")
                || !ExtendedActionExecutor.HasParam(p, "modItemId")
                || !ExtendedActionExecutor.HasParam(p, "slot"))
            {
                return Fail(action, "Missing 'gunId', 'modItemId', or 'slot'");
            }
            int gunId = ExtendedActionExecutor.GetIntParam(p, "gunId", 0);
            int modItemId = ExtendedActionExecutor.GetIntParam(p, "modItemId", 0);
            int slotIdx = NestedContainerHelper.ResolveGunSlotIndex(ExtendedActionExecutor.GetStringParam(p, "slot", null));
            if (slotIdx < 0)
            {
                return Fail(action, "Invalid gun slot (expected stock|rail|magazine|underbarrel|barrel|special1|special2|special3 or 0..7)");
            }

            GameItem gun = EmporiumEntry.Instance.FindItemByUniqueID(gunId);
            GameItem mod = EmporiumEntry.Instance.FindItemByUniqueID(modItemId);
            if (gun == null || mod == null) return Fail(action, "Gun or mod item not found");

            List<GameSlotInventory> slots = NestedContainerHelper.GetGunSlots(gun);
            if (slotIdx >= slots.Count) return Fail(action, "Gun does not have slot index " + slotIdx);

            if (!NestedContainerHelper.SafeMoveWithRollback(mod.parentInventory, slots[slotIdx], mod, 1, out int moved, out int _))
            {
                return Fail(action, "Gun slot could not accept mod item " + modItemId + "; rolled back");
            }
            GunHelper.UpdateCurrentGunStats(gun);
            return Ok(action, "Installed gun mod", new JObject
            {
                ["gunId"] = gunId,
                ["modItemId"] = modItemId,
                ["slot"] = NestedContainerHelper.GunSlotNames[slotIdx],
                ["moved"] = moved
            });
        }

        private static JObject DoGunModRemove(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "gunId") || !ExtendedActionExecutor.HasParam(p, "slot"))
            {
                return Fail(action, "Missing 'gunId' or 'slot'");
            }
            int gunId = ExtendedActionExecutor.GetIntParam(p, "gunId", 0);
            int slotIdx = NestedContainerHelper.ResolveGunSlotIndex(ExtendedActionExecutor.GetStringParam(p, "slot", null));
            string targetName = ExtendedActionExecutor.GetStringParam(p, "target", "storage");
            if (slotIdx < 0) return Fail(action, "Invalid gun slot");

            GameItem gun = EmporiumEntry.Instance.FindItemByUniqueID(gunId);
            if (gun == null) return Fail(action, "Gun not found: " + gunId);
            GameGridInventory dest = GameStateReader.ResolveContainer(EmporiumEntry.Instance, targetName);
            if (dest == null) return Fail(action, "Unknown target container: " + targetName);

            List<GameSlotInventory> slots = NestedContainerHelper.GetGunSlots(gun);
            if (slotIdx >= slots.Count || slots[slotIdx].childItem == null)
            {
                return Fail(action, "Gun slot is empty");
            }

            GameItem mod = slots[slotIdx].childItem;
            if (!NestedContainerHelper.SafeMoveWithRollback(slots[slotIdx], dest, mod, -1, out int moved, out int _))
            {
                return Fail(action, "Could not move gun mod to '" + targetName + "'; rolled back");
            }
            GunHelper.UpdateCurrentGunStats(gun);
            return Ok(action, "Removed gun mod", new JObject
            {
                ["gunId"] = gunId,
                ["modItemId"] = mod.uniqueId,
                ["slot"] = NestedContainerHelper.GunSlotNames[slotIdx],
                ["moved"] = moved
            });
        }

        private static JObject DoGunRepair(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "gunId") || !ExtendedActionExecutor.HasParam(p, "materialId"))
            {
                return Fail(action, "Missing 'gunId' or 'materialId'");
            }
            GameItem gun = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "gunId", 0));
            GameItem mat = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "materialId", 0));
            if (gun == null || mat == null) return Fail(action, "Gun or repair material not found");
            if (!GunHelper.CanRepair(gun)) return Fail(action, "Gun cannot be repaired");
            GunHelper.TryRepairGun(gun, mat);
            return Ok(action, "Attempted gun repair", new JObject { ["gunId"] = gun.uniqueId });
        }

        private static JObject DoGunDisassemble(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "gunId"))
            {
                return Fail(action, "Missing 'gunId'");
            }
            GameItem gun = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "gunId", 0));
            if (gun == null) return Fail(action, "Gun not found");
            if (GunHelper.IsServiceGun(gun))
            {
                return Fail(action, "Refusing to disassemble customer SERVICE_GUN_TAG weapon");
            }
            bool lossless = ExtendedActionExecutor.GetBoolParam(p, "lossless", false);
            if (lossless) GunHelper.DisassembleWeaponLossless(gun);
            else GunHelper.DisassembleWeapon(gun);
            return Ok(action, "Disassembled gun", new JObject { ["gunId"] = gun.uniqueId, ["lossless"] = lossless });
        }

        private static JObject DoGunFrameFinish(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "frameId") || !ExtendedActionExecutor.HasParam(p, "partId"))
            {
                return Fail(action, "Missing 'frameId' or 'partId'");
            }
            GameItem frame = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "frameId", 0));
            GameItem part = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "partId", 0));
            if (frame == null || part == null) return Fail(action, "Gun frame or part not found");
            if (!GunFrameHelper.CanFinish(frame, part)) return Fail(action, "Cannot finish gun frame with provided item");
            GunFrameHelper.Finish(frame, part);
            return Ok(action, "Finished gun frame", new JObject { ["frameId"] = frame.uniqueId });
        }

        private static JObject DoLabelerRename(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null) return Fail(action, "Item not found: " + uid);

            string name = ExtendedActionExecutor.GetStringParam(p, "name", string.Empty);
            if (string.IsNullOrWhiteSpace(name))
            {
                GeneralHelper.RemoveCustomName(item);
                return Ok(action, "Cleared custom item name", new JObject { ["uniqueId"] = uid });
            }
            GeneralHelper.SetCustomName(item, name.Trim());
            return Ok(action, "Renamed item", new JObject { ["uniqueId"] = uid, ["name"] = name.Trim() });
        }

        private static JObject DoLabelerOpen(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing 'uniqueId'");
            }
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0));
            if (item == null) return Fail(action, "Item not found");

            bool blue = ExtendedActionExecutor.GetBoolParam(p, "blue", false);
            if (blue)
            {
                if (LabelerBlueUIManager.Instance == null) return Fail(action, "LabelerBlueUIManager not available");
                LabelerBlueUIManager.Instance.OpenUI(item);
                return Ok(action, "Opened blue labeler UI");
            }
            if (LabelerUIManager.Instance == null) return Fail(action, "LabelerUIManager not available");
            LabelerUIManager.Instance.OpenUI(item);
            return Ok(action, "Opened red labeler UI");
        }

        private static JObject DoLabelerRepeat(string action)
        {
            if (LabelerUIManager.Instance == null) return Fail(action, "LabelerUIManager not available");
            if (!LabelerUIManager.Instance.CanRepeat()) return Fail(action, "Red labeler cannot repeat last labels right now");
            LabelerUIManager.Instance.Repeat();
            return Ok(action, "Repeated red labeler settings");
        }

        private static JObject DoLabelerClose(string action)
        {
            if (LabelerUIManager.Instance != null && LabelerUIManager.Instance.panel != null && LabelerUIManager.Instance.panel.activeInHierarchy)
            {
                LabelerUIManager.Instance.CloseUI();
            }
            if (LabelerBlueUIManager.Instance != null && LabelerBlueUIManager.Instance.panel != null && LabelerBlueUIManager.Instance.panel.activeInHierarchy)
            {
                LabelerBlueUIManager.Instance.CloseUI();
            }
            return Ok(action, "Closed labeler UI");
        }

        private static JObject DoVendingCollectCash(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null) return Fail(action, "EmporiumEntry not available");
            bool fountain = ExtendedActionExecutor.GetBoolParam(p, "fountain", false);
            GameItem machine = fountain
                ? (EmporiumEntry.Instance.vendingFountainElement != null ? EmporiumEntry.Instance.vendingFountainElement.childItem : null)
                : (EmporiumEntry.Instance.vendingMachineElement != null ? EmporiumEntry.Instance.vendingMachineElement.childItem : null);
            if (machine == null) return Fail(action, fountain ? "Vending fountain not unlocked" : "Vending machine not unlocked");

            int cashBefore = GameStateReader.Safe(() => machine.ReadTagInt(VendingMachineHelper.VENDING_CASH), 0);
            VendingMachineHelper.TransferCashToPlayer(machine);
            return Ok(action, "Collected vending cash", new JObject
            {
                ["fountain"] = fountain,
                ["collected"] = cashBefore
            });
        }

        private static JObject DoVendingStock(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "itemId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'itemId'");
            }
            int itemId = ExtendedActionExecutor.GetIntParam(p, "itemId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(itemId);
            if (item == null) return Fail(action, "Item not found: " + itemId);

            if (ExtendedActionExecutor.HasParam(p, "fountainSlot"))
            {
                int slotIdx = ExtendedActionExecutor.GetIntParam(p, "fountainSlot", 0);
                GameItem vf = EmporiumEntry.Instance.vendingFountainElement != null ? EmporiumEntry.Instance.vendingFountainElement.childItem : null;
                if (vf == null) return Fail(action, "Vending fountain not unlocked");

                List<GameInventory> subInvs = NestedContainerHelper.GetSubInventories(vf);
                var waterSlots = new List<GameSlotInventory>();
                for (int i = 0; i < subInvs.Count; i++)
                {
                    if (subInvs[i] is GameSlotInventory sl) waterSlots.Add(sl);
                }
                if (slotIdx < 0 || slotIdx >= waterSlots.Count) return Fail(action, "fountainSlot out of range");

                if (!NestedContainerHelper.SafeMoveWithRollback(item.parentInventory, waterSlots[slotIdx], item, -1, out int moved, out int remaining))
                {
                    return Fail(action, "Vending fountain slot could not accept item " + itemId + "; rolled back");
                }
                return Ok(action, "Stocked vending fountain slot " + slotIdx, new JObject { ["itemId"] = itemId, ["moved"] = moved, ["remaining"] = remaining });
            }
            else
            {
                GameItem vm = EmporiumEntry.Instance.vendingMachineElement != null ? EmporiumEntry.Instance.vendingMachineElement.childItem : null;
                if (vm == null) return Fail(action, "Vending machine not unlocked");
                GameGridInventory vInv = VendingMachineHelper.GetVendingInventory(vm);
                if (vInv == null) return Fail(action, "Vending machine inventory not available");

                if (!NestedContainerHelper.SafeMoveWithRollback(item.parentInventory, vInv, item, -1, out int moved, out int remaining))
                {
                    return Fail(action, "Vending machine could not accept item " + itemId + "; rolled back");
                }
                return Ok(action, "Stocked vending machine", new JObject { ["itemId"] = itemId, ["moved"] = moved, ["remaining"] = remaining });
            }
        }

        private static JObject DoSetDecoration(string action, JObject p)
        {
            string slotId = ExtendedActionExecutor.GetStringParam(p, "slotId", null);
            string decorationId = ExtendedActionExecutor.GetStringParam(p, "decorationId", null);
            string layerId = ExtendedActionExecutor.GetStringParam(p, "layerId", null);

            if (!string.IsNullOrWhiteSpace(layerId) && !string.IsNullOrWhiteSpace(decorationId))
            {
                bool isOn = ExtendedActionExecutor.GetBoolParam(p, "isOn", true);
                bool ok = StoreDecorationHelper.SetLayer(decorationId, layerId, isOn);
                return ok
                    ? Ok(action, "Updated decoration layer", new JObject { ["decorationId"] = decorationId, ["layerId"] = layerId, ["isOn"] = isOn })
                    : Fail(action, "Failed to update decoration layer");
            }
            if (string.IsNullOrWhiteSpace(slotId))
            {
                return Fail(action, "Missing param 'slotId'");
            }
            bool applied = StoreDecorationHelper.SetActive(slotId, decorationId);
            return applied
                ? Ok(action, "Updated slot decoration", new JObject { ["slotId"] = slotId, ["decorationId"] = decorationId })
                : Fail(action, "Failed to set decoration on slot " + slotId);
        }

        private static JObject DoLampControl(string action, JObject p)
        {
            StoreLamp lamp = UnityEngine.Object.FindObjectOfType<StoreLamp>();
            if (lamp == null) return Fail(action, "StoreLamp not found in scene");

            string mode = ExtendedActionExecutor.GetStringParam(p, "mode", "toggle").Trim().ToLowerInvariant();
            if (mode == "off")
            {
                lamp.TurnOffLamp();
                return Ok(action, "Turned off store lamp");
            }
            // Guard against rapid clicking which calls BreakLamp()!
            if (Time.unscaledTime - _lastLampClickTime < 1.5f)
            {
                return Fail(action, "Lamp toggle rate-limited (1.5s cooldown) to prevent BreakLamp()");
            }
            _lastLampClickTime = Time.unscaledTime;
            lamp.OnClick();
            return Ok(action, "Toggled store lamp");
        }

        // ==================== v1.1.0 One-Shot Macro Actions ====================

        private static JObject DoInspectAndConfrontAll(string action)
        {
            if (EmporiumEntry.Instance == null || InspectionUIManager.Instance == null)
            {
                return Fail(action, "EmporiumEntry or InspectionUIManager not available");
            }

            GameGridInventory front = EmporiumEntry.Instance.frontInvinvElement;
            if (front == null || front.childItems == null || front.childItems.Count == 0)
            {
                return Ok(action, "No items on front_counter to inspect", new JObject
                {
                    ["inspectedCount"] = 0,
                    ["confrontedCount"] = 0,
                    ["items"] = new JArray(),
                    ["drainedTexts"] = new JArray()
                });
            }

            InspectionUIManager ins = InspectionUIManager.Instance;
            string[] beforeHistory = GameActionExecutor.SnapshotDialogHistory();

            // Copy list first because confronting/dialogue may alter counter items
            var snapshot = new List<GameItem>(front.childItems);
            var reportItems = new JArray();
            int inspectedCount = 0;
            int confrontedCount = 0;

            for (int i = 0; i < snapshot.Count; i++)
            {
                GameItem item = snapshot[i];
                if (item == null) continue;

                JObject analysis = ExtendedStateReader.AnalyzeInspectableItem(item, false);
                string category = analysis != null ? analysis.Value<string>("category") : "other";
                bool isAppraisal = analysis != null && analysis.Value<bool>("isAppraisalItem");
                if (category == "other" && !isAppraisal)
                {
                    continue;
                }

                ins.OnInspectItem(item);
                inspectedCount++;

                bool claimedGenuine = analysis.Value<bool>("isClaimedGenuine");
                JArray issueToggles = analysis["issueToggles"] as JArray ?? new JArray();
                JArray issueTags = analysis["issueTags"] as JArray ?? new JArray();

                bool isFake = false;
                int chosenToggle = -1;
                if (category == "cigarette" || category == "food_stamp" || category == "injector")
                {
                    if (claimedGenuine && issueToggles.Count > 0)
                    {
                        isFake = true;
                        chosenToggle = issueToggles[0].Value<int>();
                    }
                    else if (!claimedGenuine && issueToggles.Count == 0)
                    {
                        isFake = true;
                        chosenToggle = 1;
                    }
                }
                else if (category == "ribwich")
                {
                    isFake = GameStateReader.Safe(() => RibwichHelper.IsCounterfeit(item), false);
                }

                bool confronted = false;
                if (isFake
                    && chosenToggle >= 1 && chosenToggle <= 5
                    && !GameStateReader.Safe(() => InspectionUIManager.IsConfrontLocked(), false)
                    && !item.IsTag("ALREADY_CONFRONTED_TAG")
                    && !GameStateReader.Safe(() => GeneralHelper.IsItemOwned(item), false))
                {
                    ins.ResetAllConfrontToggle();
                    UnityEngine.UI.Toggle[] arr = { ins.toggle1, ins.toggle2, ins.toggle3, ins.toggle4, ins.toggle5 };
                    UnityEngine.UI.Toggle tog = arr[chosenToggle - 1];
                    if (tog != null)
                    {
                        tog.isOn = true;
                        ins.OnConfront();
                        confronted = true;
                        confrontedCount++;
                        GameActionExecutor.DrainNonChoiceDialogueWithTexts(15, out int _, out JArray _, out bool _, out JArray _);
                    }
                }

                reportItems.Add(new JObject
                {
                    ["uniqueId"] = item.uniqueId,
                    ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                    ["category"] = category,
                    ["isFake"] = isFake,
                    ["confronted"] = confronted,
                    ["issueTags"] = issueTags
                });
            }

            if (ins.panel != null && ins.panel.activeInHierarchy)
            {
                ins.CloseUI();
            }
            if (NegociationUIManager.Instance != null)
            {
                NegociationUIManager.Instance.RefreshUI();
            }

            string[] afterHistory = GameActionExecutor.SnapshotDialogHistory();
            JArray drainedTexts = GameActionExecutor.ComputeDialogHistoryDelta(beforeHistory, afterHistory);

            return Ok(action, "Inspected " + inspectedCount + " item(s), confronted " + confrontedCount, new JObject
            {
                ["inspectedCount"] = inspectedCount,
                ["confrontedCount"] = confrontedCount,
                ["items"] = reportItems,
                ["drainedTexts"] = drainedTexts
            });
        }

        private static JObject DoAutoStockShowcase(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            GameGridInventory storage = EmporiumEntry.Instance.invElement;
            GameGridInventory showcase = EmporiumEntry.Instance.showcaseElement;
            if (storage == null || showcase == null)
            {
                return Fail(action, "storage or showcase inventory not available");
            }

            int maxItems = ExtendedActionExecutor.GetIntParam(p, "maxItems", 6);
            if (maxItems < 1) maxItems = 1;
            if (maxItems > 30) maxItems = 30;
            bool includeBlackLamp = ExtendedActionExecutor.GetBoolParam(p, "includeBlackLamp", false);

            var candidates = new List<(bool priority, long val, GameItem item)>();
            if (storage.childItems != null)
            {
                for (int i = 0; i < storage.childItems.Count; i++)
                {
                    GameItem item = storage.childItems[i];
                    if (item == null) continue;
                    if (!GameStateReader.Safe(() => GeneralHelper.IsItemOwned(item), false)) continue;

                    bool isBlackLamp = string.Equals(item.identifier, "black_lamp", StringComparison.OrdinalIgnoreCase);
                    if (isBlackLamp)
                    {
                        if (!includeBlackLamp) continue;
                        candidates.Add((true, long.MaxValue / 2, item));
                        continue;
                    }

                    if (GameStateReader.Safe(() => ContrabandHelper.IsContraband(item), false)) continue;
                    if (GameStateReader.Safe(() => StolenHelper.IsStolenItem(item), false)) continue;
                    if (ExtendedStateReader.IsMachineItem(item)) continue;
                    if (GameStateReader.Safe(() => ContrabandHelper.IsSmugglerBay(item), false)) continue;
                    if (item.contentWindow != null) continue;
                    if (GameStateReader.Safe(() => item.IsGameItemType("DOCUMENT") || item.IsGameItemType("TOOL"), false)) continue;
                    if (item.IsTag("NOT_FOR_RESALE")) continue;
                    if (GameStateReader.Safe(() => GunHelper.IsServiceGun(item), false)) continue;

                    long val = GameStateReader.Safe(() => item.GetCurrentValue(true, true, true, false, 0), item.unitValue);
                    if (val <= 0) continue;
                    candidates.Add((false, val, item));
                }
            }

            candidates.Sort((a, b) =>
            {
                if (a.priority != b.priority) return a.priority ? -1 : 1;
                return b.val.CompareTo(a.val);
            });

            var movedIds = new JArray();
            for (int i = 0; i < candidates.Count && movedIds.Count < maxItems; i++)
            {
                GameItem item = candidates[i].item;
                if (NestedContainerHelper.SafeTryMove(showcase, item, item.unitCount, out int _, out int _))
                {
                    movedIds.Add(item.uniqueId);
                }
            }

            return Ok(action, "Auto-stocked " + movedIds.Count + " item(s) into showcase", new JObject
            {
                ["movedIds"] = movedIds,
                ["count"] = movedIds.Count
            });
        }

        // ==================== v1.1.1 BlackLamp, Widgets, Configure, Hopper & Special Machine Upgrades ====================

        private static JObject DoSetBlackLampTarget(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            string rawTarget = ExtendedActionExecutor.GetStringParam(p, "target", null);
            if (string.IsNullOrWhiteSpace(rawTarget))
            {
                return Fail(action, "Missing param 'target' (expected foodThief|pettyThief|thief)");
            }

            string canonical;
            switch (rawTarget.Trim().ToLowerInvariant())
            {
                case "foodthief":
                case "food":
                case "food_thief":
                    canonical = "foodThief";
                    break;
                case "pettythief":
                case "petty":
                case "pickpocket":
                case "petty_thief":
                    canonical = "pettyThief";
                    break;
                case "thief":
                case "crate":
                case "burglar":
                    canonical = "thief";
                    break;
                default:
                    return Fail(action, "Unknown black lamp target: " + rawTarget + " (expected foodThief|pettyThief|thief)");
            }

            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            if (!string.Equals(item.identifier, BlackLampHelper.BLACK_LAMP_ID, StringComparison.OrdinalIgnoreCase))
            {
                return Fail(action, "Item " + uid + " is not a black_lamp (identifier=" + item.identifier + ")");
            }

            for (int step = 0; step < 4; step++)
            {
                string cur = BlackLampHelper.GetTarget(item);
                if (string.Equals(cur, canonical, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                BlackLampHelper.CycleTarget(item);
            }

            string finalTarget = BlackLampHelper.GetTarget(item);
            if (!string.Equals(finalTarget, canonical, StringComparison.OrdinalIgnoreCase))
            {
                return Fail(action, "Failed to reach target '" + canonical + "' (current='" + finalTarget + "')");
            }

            return Ok(action, "Set black lamp target to " + finalTarget, new JObject
            {
                ["uniqueId"] = uid,
                ["target"] = finalTarget,
                ["activeChance"] = BlackLampHelper.GetChanceForTarget(finalTarget),
                ["lampCount"] = BlackLampHelper.GetLampCountForTarget(finalTarget)
            });
        }

        private static JObject DoItemWidgets(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            JObject widgets = ExtendedStateReader.SerializeItemWidgets(item, true);
            return Ok(action, "Read item widgets", new JObject
            {
                ["uniqueId"] = uid,
                ["identifier"] = item.identifier,
                ["widgets"] = widgets
            });
        }

        private static JObject DoMachineSetWidget(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            string kind = ExtendedActionExecutor.GetStringParam(p, "kind", null);
            if (string.IsNullOrWhiteSpace(kind))
            {
                return Fail(action, "Missing param 'kind' (radio_list|radio_button|slider|range_slider|tab)");
            }

            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }

            int index = ExtendedActionExecutor.GetIntParam(p, "index", 0);
            ExtendedStateReader.ItemWidgetCollection col = ExtendedStateReader.CollectItemWidgets(item);

            switch (kind.Trim().ToLowerInvariant())
            {
                case "radio_list":
                {
                    if (index < 0 || index >= col.RadioLists.Count)
                        return Fail(action, "radio_list index out of range (" + col.RadioLists.Count + " available)");
                    if (!ExtendedActionExecutor.HasParam(p, "value"))
                        return Fail(action, "Missing param 'value' (int option index)");
                    int val = ExtendedActionExecutor.GetIntParam(p, "value", 0);
                    col.RadioLists[index].Select(val, true);
                    break;
                }
                case "radio_button":
                {
                    if (index < 0 || index >= col.RadioButtons.Count)
                        return Fail(action, "radio_button index out of range (" + col.RadioButtons.Count + " available)");
                    bool on = ExtendedActionExecutor.HasParam(p, "on")
                        ? ExtendedActionExecutor.GetBoolParam(p, "on", true)
                        : !col.RadioButtons[index].isOn;
                    col.RadioButtons[index].SetOn(on, true);
                    break;
                }
                case "slider":
                {
                    if (index < 0 || index >= col.Sliders.Count)
                        return Fail(action, "slider index out of range (" + col.Sliders.Count + " available)");
                    if (!ExtendedActionExecutor.HasParam(p, "value"))
                        return Fail(action, "Missing param 'value' (float)");
                    float val = p["value"].Value<float>();
                    col.Sliders[index].SetValue(val, true);
                    break;
                }
                case "range_slider":
                {
                    if (index < 0 || index >= col.RangeSliders.Count)
                        return Fail(action, "range_slider index out of range (" + col.RangeSliders.Count + " available)");
                    MachineryRangeSlider rs = col.RangeSliders[index];
                    float low = ExtendedActionExecutor.HasParam(p, "low") ? p["low"].Value<float>() : rs.low;
                    float high = ExtendedActionExecutor.HasParam(p, "high") ? p["high"].Value<float>() : rs.high;
                    rs.SetValues(low, high, true);
                    break;
                }
                case "tab":
                {
                    if (index < 0 || index >= col.Tabs.Count)
                        return Fail(action, "tab widget index out of range (" + col.Tabs.Count + " available)");
                    int tabIdx = ExtendedActionExecutor.HasParam(p, "tabIndex")
                        ? ExtendedActionExecutor.GetIntParam(p, "tabIndex", 0)
                        : ExtendedActionExecutor.GetIntParam(p, "value", 0);
                    if (tabIdx < 0 || tabIdx >= col.Tabs[index].count)
                        return Fail(action, "tabIndex out of range (" + col.Tabs[index].count + " tabs)");
                    col.Tabs[index].Select(tabIdx, true);
                    break;
                }
                default:
                    return Fail(action, "Unknown widget kind: " + kind);
            }

            return Ok(action, "Updated widget " + kind + "[" + index + "]", new JObject
            {
                ["uniqueId"] = uid,
                ["kind"] = kind,
                ["index"] = index,
                ["widgets"] = ExtendedStateReader.SerializeItemWidgets(item, true)
            });
        }

        private static JObject DoItemConfigure(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            if (!item.MayConfigureSlotItem() || !item.CanConfigureSlotItem())
            {
                return Fail(action, "Item cannot be configured: " + uid);
            }
            item.ConfigureSlotItem();
            return Ok(action, "Configured item " + uid, new JObject { ["uniqueId"] = uid });
        }

        private static JObject DoHopperAction(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            string op = ExtendedActionExecutor.GetStringParam(p, "op", null);
            if (string.IsNullOrWhiteSpace(op))
            {
                return Fail(action, "Missing param 'op' (info|link|unlink|set_color|set_filter_list|run)");
            }

            switch (op.Trim().ToLowerInvariant())
            {
                case "info":
                {
                    if (!ExtendedActionExecutor.HasParam(p, "uniqueId"))
                        return Fail(action, "Missing 'uniqueId' for hopper info");
                    int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null) return Fail(action, "Item not found: " + uid);

                    bool isIntake = HopperHelper.IsIntake(item);
                    bool isOutlet = HopperHelper.IsOutlet(item);
                    GameItem linkedOutlet = isIntake ? GameStateReader.Safe(() => HopperHelper.FindOutlet(item), null) : null;
                    var linkedIntakes = new JArray();
                    if (isOutlet)
                    {
                        List<GameItem> intakes = GameStateReader.Safe(() => HopperHelper.FindIntakesOf(item), null);
                        if (intakes != null)
                        {
                            for (int i = 0; i < intakes.Count; i++)
                            {
                                if (intakes[i] != null) linkedIntakes.Add(intakes[i].uniqueId);
                            }
                        }
                    }
                    var filterArr = new JArray();
                    if (isIntake)
                    {
                        List<string> fl = GameStateReader.Safe(() => HopperHelper.GetFilterList(item), null);
                        if (fl != null)
                        {
                            for (int i = 0; i < fl.Count; i++) filterArr.Add(fl[i]);
                        }
                    }
                    return Ok(action, "Read hopper info", new JObject
                    {
                        ["uniqueId"] = uid,
                        ["isIntake"] = isIntake,
                        ["isOutlet"] = isOutlet,
                        ["color"] = GameStateReader.Safe(() => HopperHelper.GetColor(item), 0),
                        ["linkedOutletId"] = linkedOutlet != null ? (JToken)linkedOutlet.uniqueId : JValue.CreateNull(),
                        ["linkedIntakeIds"] = linkedIntakes,
                        ["filterMode"] = isIntake ? GameStateReader.Safe(() => HopperHelper.GetFilterMode(item), 0) : 0,
                        ["filterList"] = filterArr
                    });
                }
                case "link":
                {
                    if (!ExtendedActionExecutor.HasParam(p, "intakeId") || !ExtendedActionExecutor.HasParam(p, "outletId"))
                        return Fail(action, "Missing 'intakeId' or 'outletId'");
                    int intakeId = ExtendedActionExecutor.GetIntParam(p, "intakeId", 0);
                    int outletId = ExtendedActionExecutor.GetIntParam(p, "outletId", 0);
                    GameItem intake = EmporiumEntry.Instance.FindItemByUniqueID(intakeId);
                    GameItem outlet = EmporiumEntry.Instance.FindItemByUniqueID(outletId);
                    if (intake == null || outlet == null) return Fail(action, "Intake or outlet not found");
                    if (!HopperHelper.CanLink(intake, outlet)) return Fail(action, "Cannot link hopper intake " + intakeId + " to outlet " + outletId);
                    HopperHelper.Link(intake, outlet);
                    return Ok(action, "Linked hopper intake to outlet", new JObject { ["intakeId"] = intakeId, ["outletId"] = outletId });
                }
                case "unlink":
                {
                    int uid = ExtendedActionExecutor.HasParam(p, "uniqueId")
                        ? ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0)
                        : ExtendedActionExecutor.GetIntParam(p, "intakeId", 0);
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null) return Fail(action, "Hopper item not found: " + uid);
                    HopperHelper.Unlink(item);
                    return Ok(action, "Unlinked hopper " + uid, new JObject { ["uniqueId"] = uid });
                }
                case "set_color":
                {
                    if (!ExtendedActionExecutor.HasParam(p, "uniqueId") || !ExtendedActionExecutor.HasParam(p, "color"))
                        return Fail(action, "Missing 'uniqueId' or 'color' (int index)");
                    int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
                    int colorIdx = ExtendedActionExecutor.GetIntParam(p, "color", 0);
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null) return Fail(action, "Hopper item not found: " + uid);
                    HopperHelper.SetColor(item, colorIdx);
                    return Ok(action, "Set hopper color", new JObject { ["uniqueId"] = uid, ["color"] = HopperHelper.GetColor(item) });
                }
                case "set_filter_list":
                {
                    if (!ExtendedActionExecutor.HasParam(p, "uniqueId"))
                        return Fail(action, "Missing 'uniqueId'");
                    int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null || !HopperHelper.IsIntake(item)) return Fail(action, "Hopper intake not found: " + uid);
                    var ids = new List<string>();
                    JArray fl = p["filterList"] as JArray;
                    if (fl != null)
                    {
                        for (int i = 0; i < fl.Count; i++)
                        {
                            if (fl[i] != null && fl[i].Type != JTokenType.Null)
                                ids.Add(fl[i].Value<string>());
                        }
                    }
                    HopperHelper.SetFilterList(item, ids);
                    return Ok(action, "Updated hopper filter list", new JObject { ["uniqueId"] = uid, ["count"] = ids.Count });
                }
                case "run":
                {
                    int uid = ExtendedActionExecutor.HasParam(p, "uniqueId")
                        ? ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0)
                        : ExtendedActionExecutor.GetIntParam(p, "intakeId", 0);
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null || !HopperHelper.IsIntake(item)) return Fail(action, "Hopper intake not found: " + uid);
                    int moved = HopperHelper.RunAndRecord(item);
                    return Ok(action, "Ran hopper intake " + uid, new JObject { ["uniqueId"] = uid, ["moved"] = moved });
                }
                default:
                    return Fail(action, "Unknown hopper_action op: " + op);
            }
        }

        private static JObject DoMachineSpecial(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            string op = ExtendedActionExecutor.GetStringParam(p, "op", null);
            if (string.IsNullOrWhiteSpace(op))
            {
                return Fail(action, "Missing param 'op'");
            }

            int uid = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Machine/item not found: " + uid);
            }

            GameItem upgradeItem = null;
            if (ExtendedActionExecutor.HasParam(p, "upgradeItemId"))
            {
                upgradeItem = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "upgradeItemId", 0));
            }

            switch (op.Trim().ToLowerInvariant())
            {
                case "fridge_upgrade_storage":
                {
                    if (!MachineFridge.CanUpgradeStorage(item))
                        return Fail(action, "Fridge storage cannot be upgraded right now");
                    MachineFridge.UpgradeStorage(item, upgradeItem);
                    return Ok(action, "Upgraded fridge storage", new JObject { ["uniqueId"] = uid });
                }
                case "fridge_upgrade_power":
                {
                    if (!MachineFridge.CanUpgradePowerEfficiency(item))
                        return Fail(action, "Fridge power efficiency cannot be upgraded right now");
                    MachineFridge.UpgradePowerEfficiency(item, upgradeItem);
                    return Ok(action, "Upgraded fridge power efficiency", new JObject { ["uniqueId"] = uid });
                }
                case "bottle_printer_upgrade":
                {
                    if (!MachineBottlePrinter.CanUpgradePrinter(item))
                        return Fail(action, "Bottle printer cannot be upgraded right now");
                    MachineBottlePrinter.UpgradePrinter(item, upgradeItem);
                    return Ok(action, "Upgraded bottle printer", new JObject
                    {
                        ["uniqueId"] = uid,
                        ["upgradeCount"] = MachineBottlePrinter.GetUpgradeCount(item)
                    });
                }
                case "deal_maker_activate":
                {
                    GameSlotInventory powerInv = MachineHelper.GetBatterySlot(item);
                    if (!MachineDealMaker.CanActivate(item, powerInv))
                        return Fail(action, "DealMaker cannot be activated right now (check battery/power)");
                    MachineDealMaker.TryActivate(item, powerInv);
                    return Ok(action, "Activated DealMaker", new JObject { ["uniqueId"] = uid });
                }
                case "alarm_toggle_transmitter":
                {
                    GameItem transmitter = item;
                    if (!item.IsTag(MachineAlarm.TRANSMITTER_TARGET_TAG))
                    {
                        List<GameItem> mods = MachineHelper.GetModules(item);
                        transmitter = null;
                        if (mods != null)
                        {
                            for (int i = 0; i < mods.Count; i++)
                            {
                                if (mods[i] != null && mods[i].IsTag(MachineAlarm.TRANSMITTER_TARGET_TAG))
                                {
                                    transmitter = mods[i];
                                    break;
                                }
                            }
                        }
                    }
                    if (transmitter == null)
                        return Fail(action, "No alarm transmitter module found");
                    MachineAlarm.ToggleTransmitter(transmitter);
                    return Ok(action, "Toggled alarm transmitter", new JObject { ["transmitterId"] = transmitter.uniqueId });
                }
                case "turbo_boost":
                {
                    GameItem target = item;
                    if (ExtendedActionExecutor.HasParam(p, "targetMachineId"))
                    {
                        target = EmporiumEntry.Instance.FindItemByUniqueID(ExtendedActionExecutor.GetIntParam(p, "targetMachineId", 0));
                        if (target == null) return Fail(action, "targetMachineId not found");
                    }
                    if (!MachineTurboBoosterAdv.CanBoostNow(target))
                        return Fail(action, "Target machine cannot be turbo-boosted right now");
                    MachineTurboBoosterAdv.BoostMachine(target);
                    return Ok(action, "Turbo-boosted machine " + target.uniqueId, new JObject { ["targetMachineId"] = target.uniqueId });
                }
                case "turbo_upgrade":
                {
                    if (!MachineTurboBoosterAdv.CanUpgradeHypertech(item))
                        return Fail(action, "Turbo booster hypertech cannot be upgraded right now");
                    MachineTurboBoosterAdv.UpgradeHypertech(item);
                    return Ok(action, "Upgraded hypertech turbo booster", new JObject
                    {
                        ["uniqueId"] = uid,
                        ["hypertechLevel"] = MachineTurboBoosterAdv.GetHypertechLevel(item)
                    });
                }
                case "turbo_feed":
                {
                    if (!MachineTurboBoosterAdv.CanFeedHypertech(item))
                        return Fail(action, "Hypertech turbo booster cannot be fed right now");
                    MachineTurboBoosterAdv.FeedHypertech(item);
                    return Ok(action, "Fed hypertech turbo booster", new JObject { ["uniqueId"] = uid });
                }
                case "expand_module":
                {
                    if (!MachineHelper.CanExpand(item))
                        return Fail(action, "Machine module bay cannot be expanded right now");
                    if (upgradeItem != null && upgradeItem.MayTarget(item) && upgradeItem.CanTarget(item))
                    {
                        upgradeItem.Target(item);
                        return Ok(action, "Expanded machine module bay via kit", new JObject { ["uniqueId"] = uid });
                    }
                    GameGridInventory modGrid = MachineHelper.GetModuleInv(item);
                    if (modGrid == null)
                        return Fail(action, "Machine has no module grid");
                    MachineHelper.ExpandModule(modGrid, item);
                    return Ok(action, "Expanded machine module bay", new JObject { ["uniqueId"] = uid });
                }
                default:
                    return Fail(action, "Unknown machine_special op: " + op);
            }
        }

        private static JObject Ok(string action, string message, JObject data = null)
        {
            var res = new JObject
            {
                ["ok"] = true,
                ["action"] = action,
                ["message"] = message
            };
            if (data != null) res["data"] = data;
            return res;
        }

        private static JObject Fail(string action, string error)
        {
            return new JObject
            {
                ["ok"] = false,
                ["action"] = action,
                ["error"] = error
            };
        }
    }
}

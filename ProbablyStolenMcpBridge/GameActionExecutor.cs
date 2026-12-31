using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProbablyStolenMcpBridge
{
    public static class GameActionExecutor
    {
        public static JObject Execute(JObject request)
        {
            string action = request.Value<string>("action");
            if (string.IsNullOrWhiteSpace(action))
            {
                return Fail(null, "Missing 'action' field");
            }

            JObject p = request["params"] as JObject ?? new JObject();
            string key = action.Trim().ToLowerInvariant();

            try
            {
                switch (key)
                {
                    case "continue_game":
                        return DoContinueGame(key);
                    case "start_day":
                        return DoStartDay(key);
                    case "open_shutter":
                        return DoOpenShutter(key);
                    case "close_shutter":
                        return DoCloseShutter(key);
                    case "end_day":
                        return DoEndDay(key);
                    case "confirm_yes":
                        return DoConfirmYes(key);
                    case "confirm_no":
                        return DoConfirmNo(key);
                    case "call_next_client":
                        return DoCallNextClient(key);
                    case "dismiss_client":
                        return DoDismissClient(key, p);
                    case "advance_dialogue":
                        return DoAdvanceDialogue(key);
                    case "select_choice":
                        return DoSelectChoice(key, p);
                    case "move_item":
                        return DoMoveItem(key, p);
                    case "transfer_owned_to_storage":
                        return DoTransferOwnedToStorage(key);
                    case "sort_inventory":
                        return DoSortInventory(key, p);
                    case "select_item":
                        return DoSelectItem(key, p);
                    case "buy_item":
                        return DoBuyItem(key);
                    case "buy_all":
                        return DoBuyAll(key);
                    case "sell_item":
                        return DoSellItem(key);
                    case "sell_all":
                        return DoSellAll(key);
                    case "accept_offer":
                        return DoAcceptOffer(key);
                    case "take_reward":
                        return DoTakeReward(key);
                    case "wholesale":
                        return DoWholesale(key);
                    case "stock_next":
                        return DoStockNext(key);
                    case "stock_prev":
                        return DoStockPrev(key);
                    case "bargain":
                        return DoBargain(key, p);
                    case "set_time_scale":
                        return DoSetTimeScale(key, p);
                    case "finish_blackscreen":
                        return DoFinishBlackscreen(key);
                    case "drain_dialogue":
                        return DoDrainDialogue(key, p);
                    case "item_descriptions":
                        return DoItemDescriptions(key, p);
                    default:
                    {
                        JObject extended = ExtendedActionExecutor.TryExecute(key, p);
                        if (extended != null)
                        {
                            return extended;
                        }
                        JObject deep = DeepSystemsExecutor.TryExecute(key, p);
                        if (deep != null)
                        {
                            return deep;
                        }
                        JObject menu = MainMenuExecutor.TryExecute(key, p);
                        if (menu != null)
                        {
                            return menu;
                        }
                        return Fail(key, "Unknown action: " + action);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[McpBridge] Action '" + key + "' threw exception: " + ex);
                return Fail(key, ex.Message);
            }
        }

        private static JObject DoContinueGame(string action)
        {
            if (MainMenuUIController.Instance == null)
            {
                return Fail(action, "MainMenuUIController not available");
            }
            if (!MainMenuUIController.Instance.IsPreviousSaveExist())
            {
                return Fail(action, "No previous save exists");
            }
            MainMenuUIController.Instance.OnContinueClick();
            return Ok(action, "Continued game");
        }

        private static JObject DoStartDay(string action)
        {
            if (StartOfDayUIManager.Instance == null)
            {
                return Fail(action, "StartOfDayUIManager not available");
            }
            StartOfDayUIManager.Instance.OnStartDayButtonClicked();
            return Ok(action, "Started day");
        }

        private static JObject DoOpenShutter(string action)
        {
            if (StoreShutterButton.Instance != null)
            {
                StoreShutterButton.Instance.OpenShutter();
                return Ok(action, "Opened shutter via StoreShutterButton");
            }
            if (PlayerStore.HasInstance && PlayerStore.Instance != null)
            {
                PlayerStore.Instance.OpenShutter();
                return Ok(action, "Opened shutter via PlayerStore");
            }
            return Fail(action, "Neither StoreShutterButton nor PlayerStore is available");
        }

        private static JObject DoCloseShutter(string action)
        {
            if (StoreShutterButton.Instance != null)
            {
                StoreShutterButton.Instance.OnClick();
                return Ok(action, "Clicked shutter button");
            }
            if (EndOfDayUIManager.Instance != null)
            {
                EndOfDayUIManager.Instance.OpenUI();
                return Ok(action, "Opened end-of-day UI");
            }
            return Fail(action, "Neither StoreShutterButton nor EndOfDayUIManager is available");
        }

        private static JObject DoEndDay(string action)
        {
            if (EndOfDayUIManager.Instance == null)
            {
                return Fail(action, "EndOfDayUIManager not available");
            }
            EndOfDayUIManager.Instance.OnEndDayButtonClick();
            return Ok(action, "Triggered end of day");
        }

        private static JObject DoConfirmYes(string action)
        {
            ConfirmPanelUIManager confirm = StoreUIManager.Instance != null
                ? StoreUIManager.Instance.confirmPanelUIManager
                : null;
            if (confirm == null)
            {
                return Fail(action, "ConfirmPanelUIManager not available");
            }
            confirm.OnYesClick();
            return Ok(action, "Confirmed yes");
        }

        private static JObject DoConfirmNo(string action)
        {
            ConfirmPanelUIManager confirm = StoreUIManager.Instance != null
                ? StoreUIManager.Instance.confirmPanelUIManager
                : null;
            if (confirm == null)
            {
                return Fail(action, "ConfirmPanelUIManager not available");
            }
            confirm.OnNoClick();
            return Ok(action, "Confirmed no");
        }

        private static JObject DoCallNextClient(string action)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            PlayerStore.Instance.TryCallNextClient();
            return Ok(action, "Called next client");
        }

        private static JObject DoDismissClient(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            bool callNext = ExtendedActionExecutor.GetBoolParam(p, "callNext", true);
            PlayerStore.Instance.TryPlayerDismissCurrentClient(callNext);
            return Ok(action, "Dismissed current client", new JObject { ["callNext"] = callNext });
        }

        private static JObject DoAdvanceDialogue(string action)
        {
            if (ExtendedStateReader.IsPhoneDialogueActive())
            {
                return ExtendedActionExecutor.DoAdvancePhoneDialogue(action);
            }
            if (DialogUIManager.Instance == null)
            {
                return Fail(action, "DialogUIManager not available");
            }
            DialogUIManager dialog = DialogUIManager.Instance;
            dialog.OnAdvancePressed();
            if (dialog.isWaitingForManualAdvance)
            {
                dialog.ResumeIfWaitingForAdvance();
            }
            return Ok(action, "Advanced dialogue");
        }

        private static JObject DoSelectChoice(string action, JObject p)
        {
            if (ExtendedStateReader.IsPhoneDialogueActive())
            {
                return ExtendedActionExecutor.DoSelectPhoneChoice(action, p);
            }
            if (DialogUIManager.Instance == null)
            {
                return Fail(action, "DialogUIManager not available");
            }
            if (!ExtendedActionExecutor.HasParam(p, "index"))
            {
                return Fail(action, "Missing param 'index'");
            }
            int index = ExtendedActionExecutor.GetIntParam(p, "index", 0);
            DialogUIManager dialog = DialogUIManager.Instance;

            DialogChoiceBubble matched = null;
            if (dialog.dialogChoiceBubbles != null)
            {
                for (int i = 0; i < dialog.dialogChoiceBubbles.Count; i++)
                {
                    DialogChoiceBubble b = dialog.dialogChoiceBubbles[i];
                    if (b != null && b.gameObject.activeInHierarchy && b.index == index)
                    {
                        matched = b;
                        break;
                    }
                }
            }

            if (matched == null)
            {
                return Fail(action, "No active dialogue choice with index " + index);
            }
            if (!matched.IsInteractable())
            {
                return Fail(action, "Dialogue choice " + index + " is not interactable");
            }

            dialog.SelectChoice(index);
            return Ok(action, "Selected dialogue choice " + index, new JObject { ["index"] = index });
        }

        private static JObject DoMoveItem(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            if (!ExtendedActionExecutor.HasParam(p, "uniqueId") || !ExtendedActionExecutor.HasParam(p, "target"))
            {
                return Fail(action, "Missing param 'uniqueId' or 'target'");
            }

            int uniqueId = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            string target = ExtendedActionExecutor.GetStringParam(p, "target", string.Empty);
            EmporiumEntry emporium = EmporiumEntry.Instance;

            GameItem item = emporium.FindItemByUniqueID(uniqueId);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uniqueId);
            }

            GameGridInventory targetInv = GameStateReader.ResolveContainer(emporium, target);
            if (targetInv == null)
            {
                return Fail(action, "Unknown target container: " + target);
            }

            int amount = ExtendedActionExecutor.GetIntParam(p, "amount", -1);
            bool ok = NestedContainerHelper.SafeTryMove(targetInv, item, amount, out int moved, out int remaining);
            if (NegociationUIManager.Instance != null)
            {
                NegociationUIManager.Instance.RefreshUI();
            }

            if (!ok)
            {
                return Fail(action, "Target container '" + target + "' could not accept item " + uniqueId + " (full or incompatible)");
            }

            return Ok(action, "Moved item", new JObject
            {
                ["uniqueId"] = uniqueId,
                ["target"] = target,
                ["moved"] = moved,
                ["remaining"] = remaining,
                ["fullyMoved"] = remaining == 0
            });
        }

        private static JObject DoTransferOwnedToStorage(string action)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            EmporiumEntry.Instance.TransferOwnedItemFrontToInv();
            EmporiumEntry.Instance.TransferOwnedItemBackToInv();
            if (NegociationUIManager.Instance != null)
            {
                NegociationUIManager.Instance.RefreshUI();
            }
            return Ok(action, "Transferred owned items from counters to storage");
        }

        private static JObject DoSortInventory(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            string target = ExtendedActionExecutor.GetStringParam(p, "target", "storage");
            GameGridInventory targetInv = GameStateReader.ResolveContainer(EmporiumEntry.Instance, target);
            if (targetInv == null)
            {
                return Fail(action, "Unknown target container: " + target);
            }

            bool sorted = InventorySortHelper.Sort(targetInv, true, false);
            return Ok(action, sorted ? "Sorted inventory" : "Sort returned false", new JObject
            {
                ["target"] = target,
                ["sorted"] = sorted
            });
        }

        private static JObject DoSelectItem(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || NegociationUIManager.Instance == null)
            {
                return Fail(action, "EmporiumEntry or NegociationUIManager not available");
            }
            if (!ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing param 'uniqueId'");
            }
            int uniqueId = ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uniqueId);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uniqueId);
            }
            NegociationUIManager.Instance.UpdateUI(item);
            return Ok(action, "Selected item for negotiation", new JObject { ["uniqueId"] = uniqueId });
        }

        private static JObject DoBuyItem(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.BuyItem();
            return Ok(action, "Executed buy_item");
        }

        private static JObject DoBuyAll(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnBuyAllClick();
            return Ok(action, "Executed buy_all");
        }

        private static JObject DoSellItem(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.TrySellItem();
            return Ok(action, "Executed sell_item");
        }

        private static JObject DoSellAll(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnSellAllClick();
            return Ok(action, "Executed sell_all");
        }

        private static JObject DoAcceptOffer(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnOfferAcceptClick();
            return Ok(action, "Executed accept_offer");
        }

        private static JObject DoTakeReward(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnRewardTakeClick();
            return Ok(action, "Executed take_reward");
        }

        private static JObject DoWholesale(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnWholesaleClick();
            return Ok(action, "Executed wholesale");
        }

        private static JObject DoStockNext(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnStockPageNextClick();
            return Ok(action, "Switched to next stock page");
        }

        private static JObject DoStockPrev(string action)
        {
            if (NegociationUIManager.Instance == null)
            {
                return Fail(action, "NegociationUIManager not available");
            }
            NegociationUIManager.Instance.OnStockPagePrevClick();
            return Ok(action, "Switched to previous stock page");
        }

        private static JObject DoBargain(string action, JObject p)
        {
            if (BargainUIManager.Instance == null)
            {
                return Fail(action, "BargainUIManager not available");
            }
            string type = ExtendedActionExecutor.GetStringParam(p, "type", null);
            if (string.IsNullOrWhiteSpace(type))
            {
                return Fail(action, "Missing param 'type'");
            }
            int percent = ExtendedActionExecutor.GetIntParam(p, "percent", 10);
            BargainUIManager bargain = BargainUIManager.Instance;

            switch (type.Trim().ToLowerInvariant())
            {
                case "discount":
                    if (!bargain.CanOfferDiscount())
                    {
                        return Fail(action, "Cannot offer discount right now");
                    }
                    bargain.OfferDiscount(percent);
                    return Ok(action, "Offered discount", new JObject { ["type"] = "discount", ["percent"] = percent });
                case "markup":
                    if (!bargain.CanOfferMarkup())
                    {
                        return Fail(action, "Cannot offer markup right now");
                    }
                    bargain.OfferMarkup(percent);
                    return Ok(action, "Offered markup", new JObject { ["type"] = "markup", ["percent"] = percent });
                case "buying_markup":
                    if (!bargain.CanOfferBuyingMarkup())
                    {
                        return Fail(action, "Cannot offer buying_markup right now");
                    }
                    bargain.OfferBuyingMarkup(percent);
                    return Ok(action, "Offered buying markup", new JObject { ["type"] = "buying_markup", ["percent"] = percent });
                case "buying_discount":
                    if (!bargain.CanDemandBuyingDiscount())
                    {
                        return Fail(action, "Cannot demand buying_discount right now");
                    }
                    bargain.DemandBuyingDiscount(percent);
                    return Ok(action, "Demanded buying discount", new JObject { ["type"] = "buying_discount", ["percent"] = percent });
                case "blackmail":
                    if (!bargain.CanBlackmail())
                    {
                        return Fail(action, "Cannot blackmail right now");
                    }
                    bargain.Blackmail();
                    return Ok(action, "Executed blackmail", new JObject { ["type"] = "blackmail" });
                case "threaten_aug":
                    if (!bargain.CanThreatenAug())
                    {
                        return Fail(action, "Cannot threaten_aug right now");
                    }
                    bargain.ThreatenAug();
                    return Ok(action, "Executed threaten_aug", new JObject { ["type"] = "threaten_aug" });
                default:
                    return Fail(action, "Unknown bargain type: " + type);
            }
        }

        private static JObject DoSetTimeScale(string action, JObject p)
        {
            if (!ExtendedActionExecutor.HasParam(p, "scale"))
            {
                return Fail(action, "Missing param 'scale'");
            }
            float raw = p["scale"].Value<float>();
            float clamped = Mathf.Clamp(raw, 0f, 8f);
            Time.timeScale = clamped;
            return Ok(action, "Updated timeScale", new JObject { ["timeScale"] = clamped });
        }

        private static JObject DoFinishBlackscreen(string action)
        {
            if (StoreUIManager.Instance == null)
            {
                return Fail(action, "StoreUIManager not available");
            }
            StoreUIManager.Instance.FinishBlackscreenSequence(true);
            return Ok(action, "Finished blackscreen sequence");
        }

        private static JObject DoDrainDialogue(string action, JObject p)
        {
            int maxSteps = ExtendedActionExecutor.GetIntParam(p, "maxSteps", 25);
            if (maxSteps < 1) maxSteps = 1;
            if (maxSteps > 100) maxSteps = 100;

            DrainNonChoiceDialogueWithTexts(
                maxSteps,
                out int drainedLines,
                out JArray drainedTexts,
                out bool stoppedAtChoice,
                out JArray choices);

            return Ok(action, "Drained " + drainedLines + " dialogue line(s)", new JObject
            {
                ["drainedLines"] = drainedLines,
                ["drainedTexts"] = drainedTexts,
                ["stoppedAtChoice"] = stoppedAtChoice,
                ["choices"] = choices
            });
        }

        private static JObject DoItemDescriptions(string action, JObject p)
        {
            var ids = new System.Collections.Generic.List<int>();
            JArray arr = p["ids"] as JArray;
            if (arr != null)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i] != null && arr[i].Type != JTokenType.Null)
                    {
                        ids.Add(arr[i].Value<int>());
                    }
                }
            }
            else if (ExtendedActionExecutor.HasParam(p, "uniqueId"))
            {
                ids.Add(ExtendedActionExecutor.GetIntParam(p, "uniqueId", 0));
            }
            JObject data = WorldAndCatalogReader.ReadItemDescriptions(ids);
            if (data["ok"] != null && !data.Value<bool>("ok"))
            {
                return Fail(action, data.Value<string>("error"));
            }
            return Ok(action, "Fetched item descriptions", data);
        }

        public static string[] SnapshotDialogHistory()
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.dialogHistory == null)
            {
                return new string[0];
            }
            return PlayerStore.Instance.dialogHistory.ToArray();
        }

        public static JArray ComputeDialogHistoryDelta(string[] before, string[] after)
        {
            var delta = new JArray();
            if (after == null || after.Length == 0)
            {
                return delta;
            }
            if (before == null || before.Length == 0)
            {
                for (int i = 0; i < after.Length; i++) delta.Add(after[i]);
                return delta;
            }

            int maxOverlap = Math.Min(before.Length, after.Length);
            int overlap = 0;
            for (int len = maxOverlap; len >= 1; len--)
            {
                bool match = true;
                int bStart = before.Length - len;
                for (int k = 0; k < len; k++)
                {
                    if (!string.Equals(before[bStart + k], after[k], StringComparison.Ordinal))
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    overlap = len;
                    break;
                }
            }

            for (int i = overlap; i < after.Length; i++)
            {
                delta.Add(after[i]);
            }
            return delta;
        }

        public static void DrainNonChoiceDialogueWithTexts(
            int maxSteps,
            out int drainedLines,
            out JArray drainedTexts,
            out bool stoppedAtChoice,
            out JArray choices)
        {
            drainedLines = 0;
            stoppedAtChoice = false;
            choices = new JArray();

            string[] beforeHistory = SnapshotDialogHistory();

            for (int i = 0; i < maxSteps; i++)
            {
                if (ExtendedStateReader.IsPhoneDialogueActive())
                {
                    DialoguePhoneUIManager pd = DialoguePhoneUIManager.Instance;
                    if (pd == null) break;
                    if (GameStateReader.Safe(() => pd.IsChoice(), false))
                    {
                        stoppedAtChoice = true;
                        JObject pObj = ExtendedStateReader.ReadPhoneDialogue(pd);
                        choices = pObj["choices"] as JArray ?? new JArray();
                        break;
                    }
                    pd.OnAdvancePressed();
                    if (pd.isWaitingForManualAdvance)
                    {
                        pd.ResumeIfWaitingForAdvance();
                    }
                    drainedLines++;
                    continue;
                }

                DialogUIManager dlg = DialogUIManager.Instance;
                if (dlg == null || (dlg.isConversationActiveFlag <= 0 && dlg.currentDialog == null))
                {
                    break;
                }
                if (GameStateReader.Safe(() => dlg.IsChoice(), false))
                {
                    stoppedAtChoice = true;
                    choices = ReadActiveChoices(dlg);
                    break;
                }
                dlg.OnAdvancePressed();
                if (dlg.isWaitingForManualAdvance)
                {
                    dlg.ResumeIfWaitingForAdvance();
                }
                drainedLines++;
            }

            if (!stoppedAtChoice)
            {
                if (ExtendedStateReader.IsPhoneDialogueActive() && DialoguePhoneUIManager.Instance != null && GameStateReader.Safe(() => DialoguePhoneUIManager.Instance.IsChoice(), false))
                {
                    stoppedAtChoice = true;
                    JObject pObj = ExtendedStateReader.ReadPhoneDialogue(DialoguePhoneUIManager.Instance);
                    choices = pObj["choices"] as JArray ?? new JArray();
                }
                else if (DialogUIManager.Instance != null
                    && (DialogUIManager.Instance.isConversationActiveFlag > 0 || DialogUIManager.Instance.currentDialog != null)
                    && GameStateReader.Safe(() => DialogUIManager.Instance.IsChoice(), false))
                {
                    stoppedAtChoice = true;
                    choices = ReadActiveChoices(DialogUIManager.Instance);
                }
            }

            string[] afterHistory = SnapshotDialogHistory();
            drainedTexts = ComputeDialogHistoryDelta(beforeHistory, afterHistory);
        }

        private static JArray ReadActiveChoices(DialogUIManager dialog)
        {
            var arr = new JArray();
            if (dialog == null || dialog.dialogChoiceBubbles == null) return arr;
            for (int i = 0; i < dialog.dialogChoiceBubbles.Count; i++)
            {
                DialogChoiceBubble bubble = dialog.dialogChoiceBubbles[i];
                if (bubble == null || !bubble.gameObject.activeInHierarchy) continue;
                arr.Add(new JObject
                {
                    ["index"] = bubble.index,
                    ["text"] = bubble.TMP != null ? bubble.TMP.text : string.Empty,
                    ["interactable"] = GameStateReader.Safe(() => bubble.IsInteractable(), false)
                });
            }
            return arr;
        }

        private static JObject Ok(string action, string message, JObject data = null)
        {
            var res = new JObject
            {
                ["ok"] = true,
                ["action"] = action,
                ["message"] = message
            };
            if (data != null)
            {
                res["data"] = data;
            }
            return res;
        }

        private static JObject Fail(string action, string error)
        {
            var res = new JObject
            {
                ["ok"] = false,
                ["error"] = error
            };
            if (!string.IsNullOrEmpty(action))
            {
                res["action"] = action;
            }
            return res;
        }
    }
}

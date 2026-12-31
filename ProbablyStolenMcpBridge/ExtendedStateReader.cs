using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenMcpBridge
{
    public static class ExtendedStateReader
    {
        public static bool IsGoOutsideConfirmOpen()
        {
            return MapUIManager.Instance != null
                && MapUIManager.Instance.confirmationPanel != null
                && MapUIManager.Instance.confirmationPanel.activeSelf;
        }

        public static void CollectModals(PlayerStore ps, JArray activeModals, JObject modals, bool compact)
        {
            if (StartOfDayUIManager.Instance != null
                && StartOfDayUIManager.Instance.UIPanel != null
                && StartOfDayUIManager.Instance.UIPanel.activeInHierarchy)
            {
                activeModals.Add("start_of_day");
                modals["start_of_day"] = new JObject { ["open"] = true };
            }

            if (EndOfDayUIManager.Instance != null
                && EndOfDayUIManager.Instance.UI != null
                && EndOfDayUIManager.Instance.UI.activeInHierarchy)
            {
                activeModals.Add("end_of_day");
                modals["end_of_day"] = new JObject
                {
                    ["open"] = true,
                    ["hasToggleableService"] = GameStateReader.Safe(() => EndOfDayUIManager.Instance.HasToggleableService, false)
                };
            }

            ConfirmPanelUIManager confirm = StoreUIManager.Instance != null
                ? StoreUIManager.Instance.confirmPanelUIManager
                : null;
            if (confirm != null && confirm.panel != null && confirm.panel.activeInHierarchy)
            {
                activeModals.Add("confirm_panel");
                modals["confirm_panel"] = new JObject
                {
                    ["open"] = true,
                    ["body"] = confirm.bodyTMP != null ? confirm.bodyTMP.text : null
                };
            }

            if (GenericConfirmationUIManager.Instance != null
                && GenericConfirmationUIManager.Instance.panel != null
                && GenericConfirmationUIManager.Instance.panel.activeInHierarchy)
            {
                GenericConfirmationUIManager gc = GenericConfirmationUIManager.Instance;
                activeModals.Add("generic_confirm");
                modals["generic_confirm"] = new JObject
                {
                    ["open"] = true,
                    ["body"] = gc.bodyTMP != null ? gc.bodyTMP.text : null,
                    ["confirmText"] = gc.confirmButtonTMP != null ? gc.confirmButtonTMP.text : null,
                    ["cancelText"] = gc.cancelButtonTMP != null ? gc.cancelButtonTMP.text : null
                };
            }

            if (StoreUIManager.Instance != null
                && StoreUIManager.Instance.closeShutterConfirmationPanel != null
                && StoreUIManager.Instance.closeShutterConfirmationPanel.activeInHierarchy)
            {
                activeModals.Add("close_shutter_confirm");
                modals["close_shutter_confirm"] = new JObject { ["open"] = true };
            }

            if (IsGoOutsideConfirmOpen())
            {
                activeModals.Add("go_outside_confirm");
                modals["go_outside_confirm"] = new JObject { ["open"] = true };
            }

            if (GameOverUIManager.Instance != null && GameStateReader.Safe(() => GameOverUIManager.Instance.IsShowing, false))
            {
                GameOverUIManager go = GameOverUIManager.Instance;
                activeModals.Add("game_over");
                modals["game_over"] = new JObject
                {
                    ["open"] = true,
                    ["reason"] = go.reason != null ? go.reason.text : null,
                    ["description"] = go.description != null ? go.description.text : null,
                    ["canContinue"] = go.continuePlayButton != null && go.continuePlayButton.activeInHierarchy
                };
            }

            if (GameStateReader.Safe(() => RunSummaryUI.IsOpen, false))
            {
                activeModals.Add("run_summary");
                modals["run_summary"] = new JObject { ["open"] = true };
            }

            if (NewsUIManager.Instance != null
                && NewsUIManager.Instance.uiGameObject != null
                && NewsUIManager.Instance.uiGameObject.activeInHierarchy)
            {
                activeModals.Add("news");
                var headlines = new JArray();
                if (NewsUIManager.Instance.allElements != null)
                {
                    for (int i = 0; i < NewsUIManager.Instance.allElements.Count; i++)
                    {
                        NewsUIElement el = NewsUIManager.Instance.allElements[i];
                        if (el == null || !el.gameObject.activeInHierarchy) continue;
                        string title = el.title != null ? el.title.text : null;
                        string body = el.textContent != null ? el.textContent.text : null;
                        if (!string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(body))
                        {
                            headlines.Add(new JObject
                            {
                                ["title"] = title,
                                ["text"] = compact && body != null && body.Length > 140 ? body.Substring(0, 140) : body
                            });
                        }
                    }
                }
                modals["news"] = new JObject
                {
                    ["open"] = true,
                    ["headlines"] = headlines
                };
            }

            if (StoreUIManager.Instance != null
                && StoreUIManager.Instance.escapeUIManager != null
                && StoreUIManager.Instance.escapeUIManager.menuPanel != null
                && StoreUIManager.Instance.escapeUIManager.menuPanel.activeInHierarchy)
            {
                activeModals.Add("escape_menu");
                modals["escape_menu"] = new JObject { ["open"] = true };
            }

            GameOptionUIManager opt = GameOptionUIManager.Instance != null
                ? GameOptionUIManager.Instance
                : (StoreUIManager.Instance != null ? StoreUIManager.Instance.gameOptionUIManager : null);
            if (opt != null && GameStateReader.Safe(() => opt.IsOpen, false))
            {
                activeModals.Add("game_options");
                modals["game_options"] = new JObject { ["open"] = true };
            }

            if (GameStateReader.Safe(() => WildNetworkUI.IsOpen, false))
            {
                activeModals.Add("wild_network");
                modals["wild_network"] = new JObject { ["open"] = true };
            }

            if (GameStateReader.Safe(() => TransitUI.IsOpen, false))
            {
                activeModals.Add("transit");
                modals["transit"] = new JObject { ["open"] = true };
            }

            JArray activeTutorials = GetActiveTutorialNames();
            if (activeTutorials.Count > 0)
            {
                activeModals.Add("tutorial");
                modals["tutorial"] = new JObject
                {
                    ["open"] = true,
                    ["activePanels"] = activeTutorials
                };
            }

            if (IsResponseWindowOpen())
            {
                activeModals.Add("response_window");
                modals["response_window"] = new JObject
                {
                    ["open"] = true,
                    ["choices"] = ReadResponseChoices()
                };
            }

            if (IsPhoneDialogueActive())
            {
                activeModals.Add("phone_dialogue");
                modals["phone_dialogue"] = new JObject { ["open"] = true };
            }

            if (InspectionUIManager.Instance != null && InspectionUIManager.Instance.panel != null && InspectionUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("inspection");
            if (WaterScannerUIManager.Instance != null && WaterScannerUIManager.Instance.panel != null && WaterScannerUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("water_scanner");
            if (ChemScannerUIManager.Instance != null && ChemScannerUIManager.Instance.panel != null && ChemScannerUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("chem_scanner");
            if (PlantAnalyserUIManager.Instance != null && PlantAnalyserUIManager.Instance.UIPanel != null && PlantAnalyserUIManager.Instance.UIPanel.activeInHierarchy)
                activeModals.Add("plant_analyser");
            if (ChemFinisherUIManager.Instance != null && ChemFinisherUIManager.Instance.UIPanel != null && ChemFinisherUIManager.Instance.UIPanel.activeInHierarchy)
                activeModals.Add("chem_finisher");
            if (LabelerUIManager.Instance != null && LabelerUIManager.Instance.panel != null && LabelerUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("labeler");
            if (LabelerBlueUIManager.Instance != null && LabelerBlueUIManager.Instance.panel != null && LabelerBlueUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("labeler_blue");
            if (ScratcherUIManager.Instance != null && ScratcherUIManager.Instance.ui != null && ScratcherUIManager.Instance.ui.activeInHierarchy)
                activeModals.Add("scratcher");
            if (CommissaryUIManager.Instance != null && CommissaryUIManager.Instance.panel != null && CommissaryUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("commissary");
            if (LoanPanelUIManager.Instance != null && LoanPanelUIManager.Instance.panel != null && LoanPanelUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("loan_panel");
            if (ExchangeUIManager.Instance != null && ExchangeUIManager.Instance.panel != null && ExchangeUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("exchange");
            if (PhoneUIManager.Instance != null && PhoneUIManager.Instance.phonePanel != null && PhoneUIManager.Instance.phonePanel.activeInHierarchy)
                activeModals.Add("phone");
            if (MapUIManager.Instance != null && MapUIManager.Instance.mapPanel != null && MapUIManager.Instance.mapPanel.activeInHierarchy)
                activeModals.Add("map");
            if (PCUIManager.Instance != null && PCUIManager.Instance.panel != null && PCUIManager.Instance.panel.activeInHierarchy)
                activeModals.Add("pc");
            if (AdvCalendarUIManager.Instance != null && AdvCalendarUIManager.Instance.UIPanel != null && AdvCalendarUIManager.Instance.UIPanel.activeInHierarchy)
                activeModals.Add("calendar");
            if (NotebookUIManager.Instance != null && NotebookUIManager.Instance.panelObject != null && NotebookUIManager.Instance.panelObject.activeInHierarchy)
                activeModals.Add("notebook");
            if (RecordUIManager.Instance != null && RecordUIManager.Instance.UIPanel != null && RecordUIManager.Instance.UIPanel.activeInHierarchy)
                activeModals.Add("record");
            if (RecorderUIManager.Instance != null && RecorderUIManager.Instance.UIPanel != null && RecorderUIManager.Instance.UIPanel.activeInHierarchy)
                activeModals.Add("recorder");
        }

        public static JArray GetActiveTutorialNames()
        {
            var names = new JArray();
            TutorialUIManager tut = TutorialUIManager.Instance;
            if (tut == null) return names;

            HashSet<string> seen = new HashSet<string>();
            Transform root = tut.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child != null && child.gameObject.activeInHierarchy && seen.Add(child.name))
                {
                    names.Add(child.name);
                }
            }

            if (tut.tutorialBargain != null && tut.tutorialBargain.activeInHierarchy && seen.Add(tut.tutorialBargain.name))
                names.Add(tut.tutorialBargain.name);
            if (tut.tutorialBargain2 != null && tut.tutorialBargain2.activeInHierarchy && seen.Add(tut.tutorialBargain2.name))
                names.Add(tut.tutorialBargain2.name);
            return names;
        }

        public static bool IsResponseWindowOpen()
        {
            EmporiumEntry emp = EmporiumEntry.Instance;
            if (emp == null) return false;
            bool w1 = emp.responseWindow != null && emp.responseWindow.IsVisible();
            bool w2 = emp.responseWindowClosable != null && emp.responseWindowClosable.IsVisible();
            return w1 || w2;
        }

        public static JArray ReadResponseChoices()
        {
            var arr = new JArray();
            EmporiumEntry emp = EmporiumEntry.Instance;
            if (emp == null || emp.choices == null) return arr;
            for (int i = 0; i < emp.choices.Count; i++)
            {
                GameItem item = emp.choices[i].Item1;
                arr.Add(new JObject
                {
                    ["index"] = i,
                    ["itemId"] = item != null ? (JToken)item.uniqueId : JValue.CreateNull(),
                    ["itemName"] = item != null ? GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier) : null,
                    ["hasAction"] = emp.choices[i].Item2 != null
                });
            }
            return arr;
        }

        public static bool IsPhoneDialogueActive()
        {
            DialoguePhoneUIManager dlg = DialoguePhoneUIManager.Instance;
            return dlg != null && (dlg.isConversationActiveFlag > 0 || dlg.currentDialog != null);
        }

        public static JObject ReadInspection(EmporiumEntry emporium, bool compact, bool includeAppraisalTruth)
        {
            InspectionUIManager ins = InspectionUIManager.Instance;
            bool insOpen = ins != null && ins.panel != null && ins.panel.activeInHierarchy;
            GameItem inspectedItem = ins != null ? ins.currentInspectingItem : null;
            GameItem targetItem = inspectedItem;
            if (targetItem == null && NegociationUIManager.Instance != null)
            {
                targetItem = NegociationUIManager.Instance.currentNegociatedItem;
            }

            WaterScannerUIManager water = WaterScannerUIManager.Instance;
            bool waterOpen = water != null && water.panel != null && water.panel.activeInHierarchy;

            ChemScannerUIManager chem = ChemScannerUIManager.Instance;
            bool chemOpen = chem != null && chem.panel != null && chem.panel.activeInHierarchy;

            PlantAnalyserUIManager plant = PlantAnalyserUIManager.Instance;
            bool plantOpen = plant != null && plant.UIPanel != null && plant.UIPanel.activeInHierarchy;

            JObject detected = targetItem != null ? AnalyzeInspectableItem(targetItem, includeAppraisalTruth) : null;
            bool hasInterestingItem = detected != null
                && (detected.Value<string>("category") != "other" || detected.Value<bool>("isAppraisalItem"));

            if (compact && !insOpen && !waterOpen && !chemOpen && !plantOpen && !hasInterestingItem)
            {
                return null;
            }

            var obj = new JObject
            {
                ["isOpen"] = insOpen,
                ["currentItemId"] = inspectedItem != null ? (JToken)inspectedItem.uniqueId : JValue.CreateNull(),
                ["currentItemName"] = inspectedItem != null ? GameStateReader.Safe(() => inspectedItem.GetDisplayName(true), inspectedItem.identifier) : null,
                ["confrontPanelOpen"] = ins != null && ins.confrontPanel != null && ins.confrontPanel.activeInHierarchy,
                ["confrontTitle"] = ins != null && ins.confrontTitleTMP != null ? ins.confrontTitleTMP.text : null,
                ["isConfrontLocked"] = GameStateReader.Safe(() => InspectionUIManager.IsConfrontLocked(), false),
                ["appraisalPanelOpen"] = ins != null && ins.appraisalPanel != null && ins.appraisalPanel.activeInHierarchy
            };

            if (ins != null && insOpen)
            {
                var toggles = new JArray();
                Toggle[] arr = { ins.toggle1, ins.toggle2, ins.toggle3, ins.toggle4, ins.toggle5 };
                for (int i = 0; i < arr.Length; i++)
                {
                    if (arr[i] != null && arr[i].gameObject.activeInHierarchy)
                    {
                        toggles.Add(new JObject
                        {
                            ["index"] = i + 1,
                            ["isOn"] = arr[i].isOn,
                            ["interactable"] = arr[i].interactable
                        });
                    }
                }
                obj["toggles"] = toggles;
            }

            if (detected != null)
            {
                obj["itemAnalysis"] = detected;
            }

            if (StoreScale.Instance != null)
            {
                var scaleObj = new JObject
                {
                    ["weightText"] = StoreScale.Instance.weightTMP != null ? StoreScale.Instance.weightTMP.text : null
                };
                if (emporium != null && emporium.backInvinvElement != null && emporium.backInvinvElement.childItems != null)
                {
                    int cnt = emporium.backInvinvElement.childItems.Count;
                    scaleObj["backCounterCount"] = cnt;
                    if (cnt == 1 && emporium.backInvinvElement.childItems[0] != null)
                    {
                        GameItem backItem = emporium.backInvinvElement.childItems[0];
                        int grams = GameStateReader.Safe(() => GeneralHelper.GetWeight(backItem), 0);
                        scaleObj["itemId"] = backItem.uniqueId;
                        scaleObj["weightGrams"] = grams;
                        scaleObj["weightFormatted"] = GameStateReader.Safe(() => StoreScale.ConvertGramToKilo(grams), null);
                    }
                }
                obj["scale"] = scaleObj;
            }

            if (water != null && (!compact || waterOpen))
            {
                GameItem wItem = water.currentWaterContainer;
                obj["waterScanner"] = new JObject
                {
                    ["isOpen"] = waterOpen,
                    ["itemId"] = wItem != null ? (JToken)wItem.uniqueId : JValue.CreateNull(),
                    ["tested"] = water.testedTMP != null ? water.testedTMP.text : (wItem != null ? GameStateReader.Safe(() => WaterScannerUIManager.GetTestedString(wItem), null) : null),
                    ["labeled"] = water.labelTMP != null ? water.labelTMP.text : (wItem != null ? GameStateReader.Safe(() => WaterScannerUIManager.GetLabeledString(wItem), null) : null),
                    ["contaminant"] = water.contaminantTMP != null ? water.contaminantTMP.text : null,
                    ["canConfront"] = wItem != null && GameStateReader.Safe(() => WaterScannerUIManager.CanConfront(wItem), false),
                    ["canMatch"] = wItem != null && GameStateReader.Safe(() => WaterScannerUIManager.CanMatch(wItem), false)
                };
            }

            if (chem != null && (!compact || chemOpen))
            {
                GameItem cItem = chem.currentScannedItem;
                var chemObj = new JObject
                {
                    ["isOpen"] = chemOpen,
                    ["itemId"] = cItem != null ? (JToken)cItem.uniqueId : JValue.CreateNull(),
                    ["productName"] = chem.productNameTMP != null ? chem.productNameTMP.text : null,
                    ["tested"] = chem.testedTMP != null ? chem.testedTMP.text : null,
                    ["labeled"] = chem.labelTMP != null ? chem.labelTMP.text : null,
                    ["contaminant"] = chem.contaminantTMP != null ? chem.contaminantTMP.text : null,
                    ["totalVolume"] = chem.totalVolumeTMP != null ? chem.totalVolumeTMP.text : null,
                    ["canConfront"] = cItem != null && GameStateReader.Safe(() => ChemScannerUIManager.CanConfrontChem(cItem), false),
                    ["canMatch"] = cItem != null && GameStateReader.Safe(() => chem.CanMatchChem(cItem), false)
                };
                if (chemOpen)
                {
                    chemObj["effects"] = new JObject
                    {
                        ["euphoria"] = chem.euphoriaEffect != null && chem.euphoriaEffect.effectTMP != null ? chem.euphoriaEffect.effectTMP.text : null,
                        ["toxicity"] = chem.toxicityEffect != null && chem.toxicityEffect.effectTMP != null ? chem.toxicityEffect.effectTMP.text : null,
                        ["synaprest"] = chem.synaprestEffect != null && chem.synaprestEffect.effectTMP != null ? chem.synaprestEffect.effectTMP.text : null,
                        ["birthControl"] = chem.birthControlEffect != null && chem.birthControlEffect.effectTMP != null ? chem.birthControlEffect.effectTMP.text : null
                    };
                }
                obj["chemScanner"] = chemObj;
            }

            if (plant != null && (!compact || plantOpen))
            {
                obj["plantAnalyser"] = new JObject
                {
                    ["isOpen"] = plantOpen,
                    ["itemId"] = plant.currentItem != null ? (JToken)plant.currentItem.uniqueId : JValue.CreateNull(),
                    ["title"] = plant.titleTMP != null ? plant.titleTMP.text : null,
                    ["nutrimentRange"] = plant.nutrimentRangeTMP != null ? plant.nutrimentRangeTMP.text : null,
                    ["nutrientUse"] = plant.nutrientUseTMP != null ? plant.nutrientUseTMP.text : null,
                    ["contaminantSensitivity"] = plant.contaminantSensitivityTMP != null ? plant.contaminantSensitivityTMP.text : null,
                    ["waterUsage"] = plant.waterUsageTMP != null ? plant.waterUsageTMP.text : null
                };
            }

            return obj;
        }

        public static JObject ReadAppraisal(PlayerStore ps, bool compact)
        {
            int rank = GameStateReader.Safe(() => AppraisalRankHelper.GetRank(), 0);
            bool promoReady = GameStateReader.Safe(() => AppraisalRankHelper.IsPromotionReady(), false);
            int progressPct = GameStateReader.Safe(() => AppraisalRankHelper.GetProgressPercent(), 0);

            if (compact && rank == 0 && !promoReady && progressPct == 0)
            {
                return null;
            }

            var unlockedTypes = new JArray();
            List<AppraisalItemType> unlocked = GameStateReader.Safe(() => AppraisalItemRegistry.GetUnlocked(rank), null);
            if (unlocked != null)
            {
                for (int i = 0; i < unlocked.Count; i++)
                {
                    AppraisalItemType t = unlocked[i];
                    if (t == null) continue;
                    unlockedTypes.Add(new JObject
                    {
                        ["id"] = t.id,
                        ["name"] = GameStateReader.Safe(() => t.GetDisplayName(), t.id),
                        ["unlockRank"] = t.unlockRank,
                        ["isBlocked"] = GameStateReader.Safe(() => AppraisalItemRegistry.IsBlocked(t, rank), false),
                        ["canBlock"] = GameStateReader.Safe(() => AppraisalItemRegistry.CanBlock(t, rank), false)
                    });
                }
            }

            return new JObject
            {
                ["rank"] = rank,
                ["rankName"] = GameStateReader.Safe(() => AppraisalRankHelper.GetRankName(rank), null),
                ["progressPercent"] = progressPct,
                ["isPromotionReady"] = promoReady,
                ["nextPromotionCost"] = rank < 3 ? GameStateReader.Safe(() => AppraisalRankHelper.GetPromotionCost(rank + 1), 0) : 0,
                ["baseFee"] = GameStateReader.Safe(() => AppraisalRankHelper.GetBaseFee(), 0),
                ["unlockedTypes"] = unlockedTypes
            };
        }

        public static JObject AnalyzeInspectableItem(GameItem item, bool includeAppraisalTruth = false)
        {
            if (item == null) return null;

            string category = "other";
            bool isClaimedGenuine = false;
            var issueToggles = new JArray();
            var issueTags = new JArray();
            var details = new JObject();

            if (item.IsTag(InsCigaretteHelper.CIGARETTE_TAG))
            {
                category = "cigarette";
                isClaimedGenuine = IsFeatureClaimedGenuine(item, "CATEGORY_GENUINE_CIGARETTE", "genuineCigarette");
                CheckIssueTag(item, 1, InsCigaretteHelper.CIGARETTE_LETTERING_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 2, InsCigaretteHelper.CIGARETTE_COLOR_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 3, InsCigaretteHelper.CIGARETTE_SEAL_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 4, InsCigaretteHelper.CIGARETTE_LOGO_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 5, InsCigaretteHelper.CIGARETTE_BOX_ISSUE, issueToggles, issueTags);
            }
            else if (item.IsTag(InsStampHelper.FOOD_STAMP_TAG))
            {
                category = "food_stamp";
                isClaimedGenuine = IsFeatureClaimedGenuine(item, "CATEGORY_GENUINE_STAMP", "genuineStamp");
                CheckIssueTag(item, 1, InsStampHelper.STAMP_LETTERING_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 2, InsStampHelper.STAMP_LOGO_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 3, InsStampHelper.STAMP_SEAL_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 4, InsStampHelper.STAMP_AMOUNT_ISSUE, issueToggles, issueTags);
                CheckIssueTag(item, 5, InsStampHelper.STAMP_CHIP_ISSUE, issueToggles, issueTags);
            }
            else if (item.IsTag(InsInjectorHelper.INS_INJECTOR_TAG))
            {
                category = "injector";
                isClaimedGenuine = IsFeatureClaimedGenuine(item, "CATEGORY_GENUINE_INJECTOR", "genuineInjector");
                CheckIssueTag(item, 1, InsInjectorHelper.ISSUE_INDICATOR, issueToggles, issueTags);
                CheckIssueTag(item, 2, InsInjectorHelper.ISSUE_LABEL, issueToggles, issueTags);
                CheckIssueTag(item, 3, InsInjectorHelper.ISSUE_SERIAL, issueToggles, issueTags);
                CheckIssueTag(item, 4, InsInjectorHelper.ISSUE_BODY, issueToggles, issueTags);
                CheckIssueTag(item, 5, InsInjectorHelper.ISSUE_COLOR, issueToggles, issueTags);
                details["isOnlyIssueRecalled"] = GameStateReader.Safe(() => InsInjectorHelper.IsOnlyIssueRecalled(item), false);
            }
            else if (item.IsTag("HAND_TAG"))
            {
                category = "hand";
                details["material"] = ReadStringTag(item, "HAND_MATERIAL");
                details["interface"] = ReadStringTag(item, "HAND_INTERFACE");
                details["condition"] = ReadStringTag(item, "HAND_CONDITION");
                details["armored"] = ReadStringTag(item, "HAND_ADDON_ARMORED");
                details["bladed"] = ReadStringTag(item, "HAND_ADDON_BLADED");
            }
            else if (item.IsTag("RIBWICH_TAG"))
            {
                category = "ribwich";
                details["isOpened"] = GameStateReader.Safe(() => RibwichHelper.IsOpened(item), false);
                details["isCounterfeit"] = GameStateReader.Safe(() => RibwichHelper.IsCounterfeit(item), false);
            }
            else if (item.IsTag("PLASMA_CELL_TAG"))
            {
                category = "plasma_fuel";
                details["color"] = ReadStringTag(item, "PLASMA_COLOR");
                details["seal"] = ReadStringTag(item, "PLASMA_SEAL");
                details["wear"] = ReadStringTag(item, "PLASMA_CASING_CONDITION_WEAR");
                details["crack"] = ReadStringTag(item, "PLASMA_CASING_CONDITION_CRACK");
                details["uncovered"] = ReadStringTag(item, "PLASMA_CASING_CONDITION_UNCOVERED");
                details["reinforced"] = ReadStringTag(item, "PLASMA_CASING_CONDITION_REINFORCED");
            }
            else if (item.IsTag("BERRY_TAG"))
            {
                category = "berry";
                details["berryCondition"] = GameStateReader.Safe(() => item.ReadTagInt("BERRY_CONDITION_INT"), 0);
            }

            bool isAppraisal = item.IsTag("APPRAISAL_ITEM");
            bool hasFeatureMismatch = false;
            if (item.itemFeatures != null)
            {
                for (int i = 0; i < item.itemFeatures.Count; i++)
                {
                    ItemFeature f = item.itemFeatures[i];
                    if (f != null && !f.IsFeatureMatch())
                    {
                        hasFeatureMismatch = true;
                        break;
                    }
                }
            }

            var res = new JObject
            {
                ["itemId"] = item.uniqueId,
                ["category"] = category,
                ["isClaimedGenuine"] = isClaimedGenuine,
                ["isAppraisalItem"] = isAppraisal,
                ["issueToggles"] = issueToggles,
                ["issueTags"] = issueTags,
                ["hasFeatureMismatch"] = hasFeatureMismatch
            };

            if (details.Count > 0)
            {
                res["details"] = details;
            }
            if (includeAppraisalTruth && isAppraisal)
            {
                res["correctBaseValue"] = GameStateReader.Safe(() => AppraisalHelper.GetCorrectBaseValue(item), 0);
            }
            return res;
        }

        private static string ReadStringTag(GameItem item, string tag)
        {
            return GameStateReader.Safe(() =>
            {
                TagState st = item.GetTagReadonly(tag);
                return st != null ? st.GetString() : null;
            }, null);
        }

        private static bool IsFeatureClaimedGenuine(GameItem item, string featureCategory, string genuineId)
        {
            ItemFeature feat = item.FindItemFeatureByCategory(featureCategory);
            if (feat == null) return true;
            if (feat.fakeCondition != null && !string.IsNullOrEmpty(feat.fakeCondition.identifier))
            {
                return string.Equals(feat.fakeCondition.identifier, genuineId, StringComparison.OrdinalIgnoreCase);
            }
            return string.Equals(feat.identifier, genuineId, StringComparison.OrdinalIgnoreCase);
        }

        private static void CheckIssueTag(GameItem item, int toggleIndex, string tag, JArray toggles, JArray tags)
        {
            if (!string.IsNullOrEmpty(tag) && item.IsTag(tag))
            {
                toggles.Add(toggleIndex);
                tags.Add(tag);
            }
        }

        public static JObject ReadSecData(SecData sec)
        {
            if (sec == null) return null;
            var crimes = new JObject();
            if (sec.crimeTypes != null && sec.crimeAmount != null)
            {
                int n = Math.Min(sec.crimeTypes.Count, sec.crimeAmount.Count);
                for (int i = 0; i < n; i++)
                {
                    if (sec.crimeAmount[i] > 0)
                    {
                        crimes[sec.crimeTypes[i]] = sec.crimeAmount[i];
                    }
                }
            }
            return new JObject
            {
                ["evidenceLevel"] = sec.evidenceLevel,
                ["evidenceDisplay"] = GameStateReader.Safe(() => sec.GetEvidenceLevelDisplay(), null),
                ["totalCrimeValue"] = GameStateReader.Safe(() => sec.GetTotalCrimeValue(), 0),
                ["traffickingCrimes"] = GameStateReader.Safe(() => sec.GetTotalTraffickingCrimes(), 0),
                ["contrabandCrimes"] = GameStateReader.Safe(() => sec.GetContrabandTotalCrimeValue(), 0),
                ["projectedSentence"] = GameStateReader.Safe(() => sec.GetProjectedSentence(), null),
                ["isStringOperation"] = GameStateReader.Safe(() => sec.IsStringOperation(), false),
                ["isOfficerPending"] = GameStateReader.Safe(() => sec.IsOfficerPending(), false),
                ["inspectorPersonality"] = GameStateReader.Safe(() => sec.GetInspectorPersonality(), 1),
                ["fineValue"] = GameStateReader.Safe(() => sec.GetFineValue(), 0),
                ["crimes"] = crimes
            };
        }

        public static JObject ReadSecurity(PlayerStore ps, StoreClient activeClient, bool compact)
        {
            bool secArrestable = StoreSecButton.Instance != null && GameStateReader.Safe(() => StoreSecButton.Instance.IsClientArrestable(), false);
            bool clientWanted = activeClient != null && GameStateReader.Safe(() => activeClient.IsWanted(), false);
            bool clientContraband = activeClient != null && GameStateReader.Safe(() => activeClient.IsSellingContraband(), false);
            bool clientStolen = activeClient != null && GameStateReader.Safe(() => activeClient.IsSellingStolen(), false);
            bool clientIsAug = activeClient != null && activeClient.isAug;
            bool canReport = GameStateReader.Safe(() => ps.IsClientPresent(), false)
                && !ps.isClientBeingArrested
                && !ps.isHandlingShootout
                && secArrestable
                && activeClient != null
                && GameStateReader.Safe(() => activeClient.CanReport(), false);
            bool canShoot = StoreUIManager.Instance != null && GameStateReader.Safe(() => StoreUIManager.Instance.CanShoot(), false);
            bool isShootingMode = StoreUIManager.Instance != null && StoreUIManager.Instance.isShootingMode;
            bool isMagnifyingMode = StoreUIManager.Instance != null && StoreUIManager.Instance.isMagnifyingMode;
            int dayUntilInspection = ps.storeClientManager != null ? ps.storeClientManager.dayUntilInspection : -1;
            int totalCrime = ps.secData != null ? GameStateReader.Safe(() => ps.secData.GetTotalCrimeValue(), 0) : 0;

            bool isUrgent = clientWanted || clientContraband || clientStolen || clientIsAug
                || ps.isClientBeingArrested || ps.isHandlingShootout || ps.isSecurityAlarmActive
                || isShootingMode || isMagnifyingMode || totalCrime > 0 || dayUntilInspection == 1;

            if (compact && !isUrgent && !canReport)
            {
                return null;
            }

            var obj = new JObject
            {
                ["isClientArrestable"] = secArrestable,
                ["canReportClient"] = canReport,
                ["isClientWanted"] = clientWanted,
                ["isClientSellingContraband"] = clientContraband,
                ["isClientSellingStolen"] = clientStolen,
                ["isClientAug"] = clientIsAug,
                ["wantedPosterId"] = activeClient != null ? activeClient.wantedPosterId : null,
                ["reportReward"] = activeClient != null ? activeClient.reportReward : 0,
                ["isClientBeingArrested"] = ps.isClientBeingArrested,
                ["isHandlingShootout"] = ps.isHandlingShootout,
                ["isSecurityAlarmActive"] = ps.isSecurityAlarmActive,
                ["wantedPersonVisitedToday"] = ps.wantedPersonVisitedToday,
                ["wantedPersonVisitedName"] = ps.wantedPersonVisitedName,
                ["correctReportFileToday"] = ps.correctReportFileToday,
                ["wrongfulReportCount"] = ps.wrongfulReportCount,
                ["wrongfulReportMax"] = ps.wrongfulReportMax,
                ["isShootingUnlocked"] = ps.isShootingUnlocked,
                ["isShootingMode"] = isShootingMode,
                ["isMagnifyingMode"] = isMagnifyingMode,
                ["canShoot"] = canShoot,
                ["dayUntilInspection"] = dayUntilInspection,
                ["bribeAmount"] = GameStateReader.Safe(() => ContrabandHelper.GetBribeAmount(), 0),
                ["posterPulled"] = StorePoster.Instance != null && StorePoster.Instance.isPulled,
                ["isAugIntroduced"] = ps.isAugIntroduced,
                ["isAugEnded"] = ps.isAugEnded,
                ["augPresence"] = ps.augPresence
            };

            if (ps.secData != null)
            {
                obj["secData"] = ReadSecData(ps.secData);
            }

            if (activeClient != null)
            {
                obj["clientSecurityFlags"] = new JObject
                {
                    ["isSecurity"] = activeClient.isSecurity,
                    ["isAug"] = activeClient.isAug,
                    ["augIdleTell"] = activeClient.augIdleTell.ToString(),
                    ["isStealthWanted"] = activeClient.isStealthWanted,
                    ["reported"] = activeClient.reported,
                    ["arrestable"] = activeClient.arrestable,
                    ["nonDismissableArrestable"] = activeClient.nonDismissableArrestable,
                    ["nonShootable"] = activeClient.nonShootable,
                    ["forceShootable"] = activeClient.forceShootable,
                    ["survivesShot"] = activeClient.survivesShot
                };
            }

            return obj;
        }

        public static JObject ReadCommissary(PlayerStore ps, bool compact)
        {
            CommissaryData data = ps.commissaryData;
            CommissaryUIManager ui = CommissaryUIManager.Instance;
            bool isOpen = ui != null && ui.panel != null && ui.panel.activeInHierarchy;

            if (data == null && !isOpen) return null;
            if (compact && !isOpen && (data == null || data.redeemedCredit <= 0)) return null;

            var items = new JArray();
            if (data != null && data.commissaryItemDatas != null)
            {
                for (int i = 0; i < data.commissaryItemDatas.Count; i++)
                {
                    CommissaryItemData item = data.commissaryItemDatas[i];
                    if (item == null) continue;
                    if (compact && !isOpen && item.StockCount <= 0) continue;
                    items.Add(new JObject
                    {
                        ["identifier"] = item.identifier,
                        ["stockCount"] = item.StockCount,
                        ["price"] = item.price,
                        ["maxStock"] = item.maxStock,
                        ["restockPerDay"] = item.restockPerDay,
                        ["mainType"] = item.mainType,
                        ["canBuy"] = GameStateReader.Safe(() => CommissaryUIManager.CanBuy(item.identifier), false)
                    });
                }
            }

            return new JObject
            {
                ["isOpen"] = isOpen,
                ["redeemedCredit"] = data != null ? data.redeemedCredit : 0,
                ["items"] = items
            };
        }

        public static JObject ReadLoan(PlayerStore ps, bool compact)
        {
            LoanPanelUIManager ui = LoanPanelUIManager.Instance;
            bool panelOpen = ui != null && ui.panel != null && ui.panel.activeInHierarchy;
            bool canMortgage = GameStateReader.Safe(() => ps.CanBeOfferedMortgage(), false);
            bool canBuyOut = GameStateReader.Safe(() => ps.CanBuyOutStore(), false);

            if (compact && !panelOpen && ps.loanValue <= 0 && !ps.isPayingMortgage && !canMortgage && !canBuyOut)
            {
                return null;
            }

            return new JObject
            {
                ["panelOpen"] = panelOpen,
                ["panelText"] = panelOpen && ui.body != null ? ui.body.text : null,
                ["loanValue"] = ps.loanValue,
                ["dayUntilLoan"] = GameStateReader.Safe(() => ps.GetLoanDayCounter(), 0),
                ["isPropertyPaid"] = GameStateReader.Safe(() => ps.IsPropertyPaid, false),
                ["isPayingRent"] = GameStateReader.Safe(() => ps.IsPayingRent(), false),
                ["isPayingMortgage"] = ps.isPayingMortgage,
                ["mortgageWeekLeft"] = ps.mortgageWeekLeft,
                ["mortgageWeeklyPayment"] = ps.mortgageWeeklyPayment,
                ["mortgageTotalWeeks"] = ps.mortgageTotalWeeks,
                ["mortgageDownPayment"] = GameStateReader.Safe(() => ps.GetMortgageDownPayment(), 0),
                ["mortgageWeeklyPaymentPreview"] = GameStateReader.Safe(() => ps.GetMortgageWeeklyPaymentPreview(), 0),
                ["mortgagePayoffAmount"] = GameStateReader.Safe(() => ps.GetMortgagePayoffAmount(), 0),
                ["storeBuyPrice"] = GameStateReader.Safe(() => ps.GetStoreBuyPrice(false), 0),
                ["storeBuyPriceAfterDownPayment"] = GameStateReader.Safe(() => ps.GetStoreBuyPrice(true), 0),
                ["canBeOfferedMortgage"] = canMortgage,
                ["canBuyOutStore"] = canBuyOut
            };
        }

        public static JObject ReadExchange(PlayerStore ps, bool compact)
        {
            ExchangeManager mgr = ps.exchangeManager;
            ExchangeUIManager ui = ExchangeUIManager.Instance;
            bool isOpen = ui != null && ui.panel != null && ui.panel.activeInHierarchy;

            if (mgr == null && !isOpen) return null;
            if (compact && !isOpen && (mgr == null || (!mgr.isExchangeUnlocked && (mgr.itemsBuffer == null || mgr.itemsBuffer.Count == 0))))
                return null;

            return new JObject
            {
                ["isOpen"] = isOpen,
                ["isUnlocked"] = mgr != null && mgr.isExchangeUnlocked,
                ["bufferCount"] = mgr != null && mgr.itemsBuffer != null ? mgr.itemsBuffer.Count : 0,
                ["activeBarters"] = ReadBarters(mgr != null ? mgr.activeBarter : null, false),
                ["promotionalBarters"] = ReadBarters(mgr != null ? mgr.promotionalBarter : null, true)
            };
        }

        private static JArray ReadBarters(List<ExchangeBarter> list, bool promoFlag)
        {
            var arr = new JArray();
            if (list == null) return arr;
            for (int i = 0; i < list.Count; i++)
            {
                ExchangeBarter b = list[i];
                if (b == null) continue;
                var conds = new JArray();
                if (b.conditions != null)
                {
                    for (int c = 0; c < b.conditions.Count; c++)
                    {
                        BarterCondition cond = b.conditions[c];
                        if (cond == null) continue;
                        conds.Add(new JObject
                        {
                            ["requiredItemId"] = cond.requiredItemId,
                            ["requiredItemTag"] = cond.requiredItemTag,
                            ["requiredDisplay"] = cond.requiredDisplay,
                            ["offeredDisplay"] = cond.offeredDisplay
                        });
                    }
                }
                arr.Add(new JObject
                {
                    ["identifier"] = b.identifier,
                    ["isPromotional"] = promoFlag || b.isPromotional,
                    ["remaining"] = Math.Max(0, b.barterCounterPerNight - b.currentBarterCounter),
                    ["canAccept"] = GameStateReader.Safe(() => b.CanAccept(), false),
                    ["canPay"] = GameStateReader.Safe(() => b.CanPay(false), false),
                    ["conditions"] = conds
                });
            }
            return arr;
        }

        public static JObject ReadPhone(PlayerStore ps, bool compact)
        {
            PhoneUIManager phone = PhoneUIManager.Instance;
            bool isOpen = phone != null && phone.phonePanel != null && phone.phonePanel.activeInHierarchy;
            bool dlgActive = IsPhoneDialogueActive();

            if (compact && !isOpen && !dlgActive) return null;

            var contacts = new JArray();
            if (ps.PhoneClientDict != null)
            {
                foreach (KeyValuePair<long, StorePhoneClient> kv in ps.PhoneClientDict)
                {
                    StorePhoneClient c = kv.Value;
                    if (c == null) continue;
                    if (compact && !GameStateReader.Safe(() => c.ShownInPhoneBook(), false) && !isOpen) continue;
                    contacts.Add(new JObject
                    {
                        ["number"] = kv.Key,
                        ["displayName"] = GameStateReader.Safe(() => c.GetLocalizedDisplayName(), c.displayName),
                        ["state"] = c.phoneState.ToString(),
                        ["clientType"] = c.phoneClientType.ToString(),
                        ["shownInPhoneBook"] = GameStateReader.Safe(() => c.ShownInPhoneBook(), false),
                        ["willAnswer"] = GameStateReader.Safe(() => PhoneUIManager.WillAnswerCall(kv.Key), false),
                        ["atStore"] = GameStateReader.Safe(() => StorePhoneClient.IsPhoneClientAtStore(kv.Key), false),
                        ["currentCooldown"] = c.currentCooldown,
                        ["dialedBefore"] = c.dialedBefore
                    });
                }
            }

            var obj = new JObject
            {
                ["isOpen"] = isOpen,
                ["isPhoneBookShown"] = phone != null && GameStateReader.Safe(() => phone.IsPhoneBookShown(), false),
                ["numberDisplay"] = phone != null && phone.numberDisplay != null ? phone.numberDisplay.text : null,
                ["statusDisplay"] = phone != null && phone.statusDisplay != null ? phone.statusDisplay.text : null,
                ["currentContact"] = phone != null && phone.currentPhoneClient != null ? GameStateReader.Safe(() => phone.currentPhoneClient.GetLocalizedDisplayName(), null) : null,
                ["contacts"] = contacts
            };

            if (DialoguePhoneUIManager.Instance != null)
            {
                obj["dialogue"] = ReadPhoneDialogue(DialoguePhoneUIManager.Instance);
            }
            return obj;
        }

        public static JObject ReadPhoneDialogue(DialoguePhoneUIManager dialog)
        {
            var choices = new JArray();
            if (dialog.dialogChoiceBubbles != null)
            {
                for (int i = 0; i < dialog.dialogChoiceBubbles.Count; i++)
                {
                    DialogChoiceBubble bubble = dialog.dialogChoiceBubbles[i];
                    if (bubble == null || !bubble.gameObject.activeInHierarchy) continue;
                    choices.Add(new JObject
                    {
                        ["index"] = bubble.index,
                        ["text"] = bubble.TMP != null ? bubble.TMP.text : string.Empty,
                        ["interactable"] = GameStateReader.Safe(() => bubble.IsInteractable(), false)
                    });
                }
            }

            return new JObject
            {
                ["isActive"] = dialog.isConversationActiveFlag > 0 || dialog.currentDialog != null,
                ["isWaitingForAdvance"] = dialog.isWaitingForManualAdvance,
                ["isChoice"] = GameStateReader.Safe(() => dialog.IsChoice(), false),
                ["speaker"] = dialog.clientNameTMP != null ? dialog.clientNameTMP.text : null,
                ["clientText"] = dialog.clientBubble != null && dialog.clientBubble.textfield != null ? dialog.clientBubble.textfield.text : null,
                ["playerText"] = dialog.playerBubble != null && dialog.playerBubble.textfield != null ? dialog.playerBubble.textfield.text : null,
                ["plainText"] = dialog.currentDialog != null ? dialog.currentDialog.plainText : null,
                ["choices"] = choices
            };
        }

        public static JObject ReadAfterhour(PlayerStore ps, bool compact)
        {
            MapUIManager map = MapUIManager.Instance;
            bool mapOpen = map != null && map.mapPanel != null && map.mapPanel.activeInHierarchy;
            bool isOutside = map != null && GameStateReader.Safe(() => map.IsOutside, false);
            bool goOutsideConfirm = IsGoOutsideConfirmOpen();
            bool isClosed = ps.storeState == PlayerStore.StoreState.CLOSED;
            bool responseOpen = IsResponseWindowOpen();

            if (compact && !mapOpen && !isOutside && !goOutsideConfirm && !isClosed && !responseOpen)
            {
                return null;
            }

            var locations = new JArray();
            List<AfterhourLocation> locList = GameStateReader.Safe(() => compact ? AfterhourLocation.GetDiscovered() : AfterhourLocation.GetAll(), null);
            if (locList != null)
            {
                for (int i = 0; i < locList.Count; i++)
                {
                    AfterhourLocation loc = locList[i];
                    if (loc == null) continue;
                    var eventsArr = new JArray();
                    List<AfterhourEventDefinition> activeEvs = loc.ActiveEvents;
                    if (activeEvs != null)
                    {
                        for (int e = 0; e < activeEvs.Count; e++)
                        {
                            AfterhourEventDefinition def = activeEvs[e];
                            if (def == null) continue;
                            var evObj = new JObject
                            {
                                ["eventId"] = def.id,
                                ["daysLeft"] = GameStateReader.Safe(() => AfterhourEvents.GetDaysLeft(def.id), 0),
                                ["title"] = GameStateReader.Safe(() => def.GetTitle(), def.id),
                                ["tone"] = GameStateReader.Safe(() => def.GetTone().ToString(), null),
                                ["closesLocation"] = def.closesLocation
                            };
                            if (!compact)
                            {
                                evObj["description"] = GameStateReader.Safe(() => def.GetDescription(), null);
                                List<string> eff = GameStateReader.Safe(() => def.GetEffectTexts(), null);
                                var effArr = new JArray();
                                if (eff != null)
                                {
                                    for (int k = 0; k < eff.Count; k++) effArr.Add(eff[k]);
                                }
                                evObj["effects"] = effArr;
                            }
                            eventsArr.Add(evObj);
                        }
                    }

                    locations.Add(new JObject
                    {
                        ["id"] = loc.Id,
                        ["title"] = GameStateReader.Safe(() => loc.GetTitle(), loc.Id),
                        ["discovered"] = GameStateReader.Safe(() => loc.IsDiscovered(), false),
                        ["available"] = GameStateReader.Safe(() => loc.IsAvailable(), false),
                        ["closedByEvent"] = GameStateReader.Safe(() => loc.IsClosedByEvent(), false),
                        ["visits"] = loc.State != null ? loc.State.visits : 0,
                        ["lastVisitDay"] = loc.State != null ? loc.State.lastVisitDay : -1,
                        ["activeEvents"] = eventsArr
                    });
                }
            }

            var obj = new JObject
            {
                ["mapOpen"] = mapOpen,
                ["isOutside"] = isOutside,
                ["isInTransit"] = map != null && GameStateReader.Safe(() => map.IsInTransit, false),
                ["currentLocation"] = map != null && map.Current != null ? map.Current.Id : null,
                ["lastVisitedTonightId"] = map != null ? map.LastVisitedTonightId : null,
                ["visitLeftTonight"] = ps.visitLeftTonight,
                ["isAfterhoursIntroduced"] = ps.isAfterhoursIntroduced,
                ["goOutsideConfirmOpen"] = goOutsideConfirm,
                ["subPanels"] = new JObject
                {
                    ["commissaryOpen"] = map != null && map.UICommissaryPanel != null && map.UICommissaryPanel.activeInHierarchy,
                    ["upgradeMerchantOpen"] = map != null && map.UIUpgradeMerchantPanel != null && map.UIUpgradeMerchantPanel.activeInHierarchy,
                    ["scavengingOpen"] = map != null && map.UIScavengingPanel != null && map.UIScavengingPanel.activeInHierarchy
                },
                ["scavenging"] = new JObject
                {
                    ["canScavenge"] = GameStateReader.Safe(() => ScavHelper.CanScavenge(), false),
                    ["attemptsLeft"] = ps.scavengingAttempts,
                    ["maxAttempts"] = GameStateReader.Safe(() => ScavHelper.GetMaxScavAttempts(), 0),
                    ["timeLeft"] = GameStateReader.Safe(() => ScavHelper.GetScavTimeLeft(), 0),
                    ["minorWoundChance"] = GameStateReader.Safe(() => ScavHelper.GetMinorWoundChance(), 0f),
                    ["majorWoundChance"] = GameStateReader.Safe(() => ScavHelper.GetMajorWoundChance(), 0f)
                },
                ["locations"] = locations
            };

            if (responseOpen)
            {
                obj["responseChoices"] = ReadResponseChoices();
            }
            return obj;
        }

        public static JObject ReadMachines(EmporiumEntry emporium, bool compact)
        {
            if (emporium == null) return null;

            List<GameItem> owned = GameStateReader.Safe(() => emporium.GetAllOwnedItems(false, false), null);
            var machines = new JArray();

            if (owned != null)
            {
                for (int i = 0; i < owned.Count; i++)
                {
                    GameItem item = owned[i];
                    if (item == null || !IsMachineItem(item)) continue;
                    machines.Add(ReadSingleMachine(item, compact));
                }
            }

            GameItem coord = GameStateReader.Safe(() => MachineStorageCoordinator.FindCoordinatorInReach(), null);
            if (compact && machines.Count == 0 && coord == null)
            {
                return null;
            }

            return new JObject
            {
                ["count"] = machines.Count,
                ["coordinatorBusy"] = GameStateReader.Safe(() => MachineStorageCoordinator.IsBusy, false),
                ["coordinatorItemId"] = coord != null ? (JToken)coord.uniqueId : JValue.CreateNull(),
                ["machines"] = machines
            };
        }

        public static bool IsMachineItem(GameItem item)
        {
            if (item == null) return false;
            return GameStateReader.Safe(() =>
                item.IsTag(MachineryHelper.MACHINERY_TAG)
                || item.IsTag(MachineHelper.STANDARD_MACHINE_TAG)
                || item.IsTag(MachineProgressHelper.PROGRESS_TYPE_MACHINE_TAG)
                || item.IsTag(MachineBrokenHelper.BROKEN_MACHINE_TAG)
                || item.IsGameItemType("MACHINE"), false);
        }

        private static JObject ReadSingleMachine(GameItem item, bool compact)
        {
            bool isBroken = item.IsTag(MachineBrokenHelper.BROKEN_MACHINE_TAG);
            bool isProgressType = item.IsTag(MachineProgressHelper.PROGRESS_TYPE_MACHINE_TAG);

            int progressCur = GameStateReader.Safe(() => item.ReadTagInt(MachineryHelper.PROCESSING_CURRENT_PROGRESS_INT), 0);
            int progressMax = GameStateReader.Safe(() => item.ReadTagInt(MachineryHelper.PROCESSING_MAX_PROGRESS_INT), 0);
            string machineState = null;
            bool isFinished = false;

            if (isProgressType)
            {
                var prog = GameStateReader.Safe(() => MachineProgressHelper.GetProgress(item), (0, 0));
                progressCur = prog.Item1;
                progressMax = prog.Item2;
                machineState = GameStateReader.Safe(() => MachineProgressHelper.GetMachineState(item), null);
                isFinished = GameStateReader.Safe(() => MachineProgressHelper.IsProgressTypeMachineFinished(item), false);
            }

            var obj = new JObject
            {
                ["uniqueId"] = item.uniqueId,
                ["identifier"] = item.identifier,
                ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                ["isToggleOn"] = GameStateReader.Safe(() => MachineryHelper.IsMachineryToggleOn(item), false),
                ["isProcessing"] = GameStateReader.Safe(() => MachineryHelper.IsProcessingActive(item), false),
                ["canPower"] = GameStateReader.Safe(() => MachineHelper.CanPower(item), false),
                ["hasBattery"] = GameStateReader.Safe(() => MachineHelper.HasBattery(item), false),
                ["powerUsage"] = GameStateReader.Safe(() => MachineryHelper.GetMachinePowerUsage(item), 0),
                ["isLowPower"] = GameStateReader.Safe(() => MachineryHelper.IsLowPowerMode(item), false),
                ["canOutput"] = GameStateReader.Safe(() => MachineryHelper.CanMachineOutput(item), false),
                ["perfBonus"] = GameStateReader.Safe(() => MachineryHelper.GetCurrentPerformanceBonus(item), 0),
                ["qualityBonus"] = GameStateReader.Safe(() => MachineryHelper.GetCurrentQualityBonus(item), 0),
                ["progressCurrent"] = progressCur,
                ["progressMax"] = progressMax,
                ["machineState"] = machineState,
                ["isFinished"] = isFinished,
                ["isBroken"] = isBroken,
                ["canToggleSlot"] = GameStateReader.Safe(() => item.MayToggleSlotItem() && item.CanToggleSlotItem(), false),
                ["canActivateSlot"] = GameStateReader.Safe(() => item.MayActivateSlotItem() && item.CanActivateSlotItem(), false)
            };

            if (isBroken)
            {
                obj["brokenParts"] = new JObject
                {
                    ["wire"] = GameStateReader.Safe(() => item.ReadTagInt(MachineBrokenHelper.BROKEN_MACHINE_WIRE_COUNT), 0),
                    ["screw"] = GameStateReader.Safe(() => item.ReadTagInt(MachineBrokenHelper.BROKEN_MACHINE_SCREW_COUNT), 0),
                    ["weld"] = GameStateReader.Safe(() => item.ReadTagInt(MachineBrokenHelper.BROKEN_MACHINE_WELD_COUNT), 0)
                };
            }

            List<MachineSlotInfo> slotInfos = CollectMachineSlots(item);
            var slotsArr = new JArray();
            for (int i = 0; i < slotInfos.Count; i++)
            {
                MachineSlotInfo s = slotInfos[i];
                var itemsArr = new JArray();
                if (s.Inventory != null && s.Inventory.childItems != null)
                {
                    for (int k = 0; k < s.Inventory.childItems.Count; k++)
                    {
                        GameItem child = s.Inventory.childItems[k];
                        if (child == null) continue;
                        itemsArr.Add(new JObject
                        {
                            ["uniqueId"] = child.uniqueId,
                            ["identifier"] = child.identifier,
                            ["name"] = GameStateReader.Safe(() => child.GetDisplayName(true), child.identifier),
                            ["unitCount"] = child.unitCount
                        });
                    }
                }
                slotsArr.Add(new JObject
                {
                    ["slotIndex"] = i,
                    ["role"] = s.Role,
                    ["label"] = s.Label,
                    ["hidden"] = s.Hidden,
                    ["items"] = itemsArr
                });
            }
            obj["slots"] = slotsArr;

            List<MachineButtonInfo> btnInfos = CollectMachineButtons(item);
            if (btnInfos.Count > 0)
            {
                var btnsArr = new JArray();
                for (int i = 0; i < btnInfos.Count; i++)
                {
                    MachineButtonInfo b = btnInfos[i];
                    if (compact && b.Hidden) continue;
                    btnsArr.Add(new JObject
                    {
                        ["buttonIndex"] = i,
                        ["role"] = b.Role,
                        ["label"] = b.Label,
                        ["disabled"] = b.Disabled,
                        ["hidden"] = b.Hidden
                    });
                }
                obj["buttons"] = btnsArr;
            }

            JObject widgetsObj = SerializeItemWidgets(item);
            if (widgetsObj != null)
            {
                obj["widgets"] = widgetsObj;
            }

            return obj;
        }

        public sealed class MachineSlotInfo
        {
            public string Role;
            public string Label;
            public bool Hidden;
            public GameInventory Inventory;
            public GraphNodeStorage Storage;
        }

        public sealed class MachineButtonInfo
        {
            public string Role;
            public string Label;
            public bool Disabled;
            public bool Hidden;
            public MachineryButton MachButton;
            public ButtonElement PlainButton;
        }

        public static List<MachineSlotInfo> CollectMachineSlots(GameItem machine)
        {
            var result = new List<MachineSlotInfo>();
            if (machine == null || machine.contentWindow == null || machine.contentWindow.childElement == null)
            {
                return result;
            }

            PixelElement root = machine.contentWindow.childElement;
            MachineryPanelRow row = root as MachineryPanelRow;
            if (row != null && row.Panels != null)
            {
                for (int i = 0; i < row.Panels.Count; i++)
                {
                    MachineryPanel panel = row.Panels[i];
                    if (panel == null) continue;
                    List<GraphNodeStorage> storages = MachineryContainerUtils.Collect(panel.content);
                    if (storages == null) continue;
                    string panelLabel = panel.label != null ? panel.label.GetText() : null;
                    for (int s = 0; s < storages.Count; s++)
                    {
                        GraphNodeStorage st = storages[s];
                        if (st == null) continue;
                        result.Add(new MachineSlotInfo
                        {
                            Role = panel.role,
                            Label = panelLabel,
                            Hidden = panel.isHidden,
                            Inventory = st as GameInventory,
                            Storage = st
                        });
                    }
                }
                return result;
            }

            List<GraphNodeStorage> fallback = MachineryContainerUtils.Collect(root);
            if (fallback != null)
            {
                for (int i = 0; i < fallback.Count; i++)
                {
                    GraphNodeStorage st = fallback[i];
                    if (st == null) continue;
                    result.Add(new MachineSlotInfo
                    {
                        Role = null,
                        Label = null,
                        Hidden = false,
                        Inventory = st as GameInventory,
                        Storage = st
                    });
                }
            }
            return result;
        }

        public static List<MachineButtonInfo> CollectMachineButtons(GameItem machine)
        {
            var result = new List<MachineButtonInfo>();
            if (machine == null || machine.contentWindow == null || machine.contentWindow.childElement == null)
            {
                return result;
            }
            TraverseForButtons(machine.contentWindow.childElement, null, false, result, 0);
            return result;
        }

        private static void TraverseForButtons(
            PixelElement elem,
            string currentRole,
            bool parentHidden,
            List<MachineButtonInfo> output,
            int depth)
        {
            if (elem == null || depth > 12) return;

            MachineryButton mb = elem as MachineryButton;
            if (mb != null)
            {
                output.Add(new MachineButtonInfo
                {
                    Role = currentRole,
                    Label = !string.IsNullOrEmpty(mb.text) ? mb.text : mb.description,
                    Disabled = mb.isDisabled,
                    Hidden = parentHidden || mb.isHidden,
                    MachButton = mb
                });
                return;
            }

            ButtonElement be = elem as ButtonElement;
            if (be != null)
            {
                output.Add(new MachineButtonInfo
                {
                    Role = currentRole,
                    Label = !string.IsNullOrEmpty(be.text) ? be.text : be.description,
                    Disabled = be.isDisabled,
                    Hidden = parentHidden || be.isHidden,
                    PlainButton = be
                });
                return;
            }

            MachineryPanelRow row = elem as MachineryPanelRow;
            if (row != null && row.Panels != null)
            {
                for (int i = 0; i < row.Panels.Count; i++)
                    TraverseForButtons(row.Panels[i], currentRole, parentHidden, output, depth + 1);
                return;
            }

            MachineryPanel panel = elem as MachineryPanel;
            if (panel != null)
            {
                string nextRole = !string.IsNullOrEmpty(panel.role) ? panel.role : currentRole;
                TraverseForButtons(panel.content, nextRole, parentHidden || panel.isHidden, output, depth + 1);
                return;
            }

            MachineryStack stack = elem as MachineryStack;
            if (stack != null && stack.elements != null)
            {
                for (int i = 0; i < stack.elements.Count; i++)
                    TraverseForButtons(stack.elements[i], currentRole, parentHidden, output, depth + 1);
                return;
            }

            MachineryIntake intake = elem as MachineryIntake;
            if (intake != null)
            {
                TraverseForButtons(intake.content, currentRole, parentHidden, output, depth + 1);
                return;
            }

            MachineryTabs tabs = elem as MachineryTabs;
            if (tabs != null)
            {
                for (int i = 0; i < tabs.count; i++)
                    TraverseForButtons(tabs.GetPage(i), currentRole, parentHidden, output, depth + 1);
            }
        }

        public sealed class ItemWidgetCollection
        {
            public List<MachineryRadioList> RadioLists = new List<MachineryRadioList>();
            public List<MachineryRadioButton> RadioButtons = new List<MachineryRadioButton>();
            public List<MachinerySlider> Sliders = new List<MachinerySlider>();
            public List<MachineryRangeSlider> RangeSliders = new List<MachineryRangeSlider>();
            public List<MachineryTabs> Tabs = new List<MachineryTabs>();
        }

        public static ItemWidgetCollection CollectItemWidgets(GameItem item)
        {
            var col = new ItemWidgetCollection();
            if (item == null || item.contentWindow == null || item.contentWindow.childElement == null)
            {
                return col;
            }
            var groupedButtons = new HashSet<MachineryRadioButton>();
            TraverseForWidgets(item.contentWindow.childElement, col, groupedButtons, 0);
            // Filter out any radio buttons that belong to a collected MachineryRadioList
            for (int i = col.RadioButtons.Count - 1; i >= 0; i--)
            {
                if (groupedButtons.Contains(col.RadioButtons[i]))
                {
                    col.RadioButtons.RemoveAt(i);
                }
            }
            return col;
        }

        private static void TraverseForWidgets(
            PixelElement elem,
            ItemWidgetCollection col,
            HashSet<MachineryRadioButton> groupedButtons,
            int depth)
        {
            if (elem == null || depth > 14) return;

            if (elem is MachineryRadioList rl)
            {
                col.RadioLists.Add(rl);
                if (rl.group != null && rl.group.buttons != null)
                {
                    for (int i = 0; i < rl.group.buttons.Count; i++)
                    {
                        if (rl.group.buttons[i] != null)
                        {
                            groupedButtons.Add(rl.group.buttons[i]);
                        }
                    }
                }
                return;
            }

            if (elem is MachineryRadioButton rb)
            {
                col.RadioButtons.Add(rb);
                return;
            }

            if (elem is MachinerySlider sl)
            {
                col.Sliders.Add(sl);
                return;
            }

            if (elem is MachineryRangeSlider rs)
            {
                col.RangeSliders.Add(rs);
                return;
            }

            if (elem is MachineryTabs tabs)
            {
                col.Tabs.Add(tabs);
                for (int i = 0; i < tabs.count; i++)
                {
                    TraverseForWidgets(tabs.GetPage(i), col, groupedButtons, depth + 1);
                }
                return;
            }

            if (elem is MachineryPanelRow row && row.Panels != null)
            {
                for (int i = 0; i < row.Panels.Count; i++)
                    TraverseForWidgets(row.Panels[i], col, groupedButtons, depth + 1);
                return;
            }

            if (elem is MachineryPanel panel)
            {
                TraverseForWidgets(panel.content, col, groupedButtons, depth + 1);
                return;
            }

            if (elem is MachineryStack stack && stack.elements != null)
            {
                for (int i = 0; i < stack.elements.Count; i++)
                    TraverseForWidgets(stack.elements[i], col, groupedButtons, depth + 1);
                return;
            }

            if (elem is MachineryIntake intake)
            {
                TraverseForWidgets(intake.content, col, groupedButtons, depth + 1);
            }
        }

        public static JObject SerializeItemWidgets(GameItem item, bool returnEmptyObject = false)
        {
            ItemWidgetCollection col = CollectItemWidgets(item);
            bool hasAny = col.RadioLists.Count > 0
                || col.RadioButtons.Count > 0
                || col.Sliders.Count > 0
                || col.RangeSliders.Count > 0
                || col.Tabs.Count > 0;

            if (!hasAny && !returnEmptyObject)
            {
                return null;
            }

            var radioLists = new JArray();
            for (int i = 0; i < col.RadioLists.Count; i++)
            {
                MachineryRadioList rl = col.RadioLists[i];
                var opts = new JArray();
                if (rl.group != null && rl.group.buttons != null)
                {
                    for (int b = 0; b < rl.group.buttons.Count; b++)
                    {
                        MachineryRadioButton btn = rl.group.buttons[b];
                        if (btn == null) continue;
                        opts.Add(new JObject
                        {
                            ["index"] = b,
                            ["text"] = btn.text,
                            ["isOn"] = btn.isOn
                        });
                    }
                }
                radioLists.Add(new JObject
                {
                    ["index"] = i,
                    ["selected"] = rl.selected,
                    ["options"] = opts
                });
            }

            var radioButtons = new JArray();
            for (int i = 0; i < col.RadioButtons.Count; i++)
            {
                MachineryRadioButton rb = col.RadioButtons[i];
                radioButtons.Add(new JObject
                {
                    ["index"] = i,
                    ["text"] = rb.text,
                    ["isOn"] = rb.isOn,
                    ["description"] = rb.description
                });
            }

            var sliders = new JArray();
            for (int i = 0; i < col.Sliders.Count; i++)
            {
                MachinerySlider sl = col.Sliders[i];
                sliders.Add(new JObject
                {
                    ["index"] = i,
                    ["value"] = sl.value,
                    ["min"] = sl.min,
                    ["max"] = sl.max,
                    ["step"] = sl.step,
                    ["isDisabled"] = sl.isDisabled,
                    ["description"] = sl.description
                });
            }

            var rangeSliders = new JArray();
            for (int i = 0; i < col.RangeSliders.Count; i++)
            {
                MachineryRangeSlider rs = col.RangeSliders[i];
                rangeSliders.Add(new JObject
                {
                    ["index"] = i,
                    ["low"] = rs.low,
                    ["high"] = rs.high,
                    ["min"] = rs.min,
                    ["max"] = rs.max,
                    ["step"] = rs.step,
                    ["isDisabled"] = rs.isDisabled,
                    ["description"] = rs.description
                });
            }

            var tabs = new JArray();
            for (int i = 0; i < col.Tabs.Count; i++)
            {
                MachineryTabs tb = col.Tabs[i];
                var caps = new JArray();
                for (int c = 0; c < tb.count; c++)
                {
                    caps.Add(GameStateReader.Safe(() => tb.GetCaption(c), null));
                }
                tabs.Add(new JObject
                {
                    ["index"] = i,
                    ["selected"] = tb.selected,
                    ["count"] = tb.count,
                    ["captions"] = caps
                });
            }

            return new JObject
            {
                ["radioLists"] = radioLists,
                ["radioButtons"] = radioButtons,
                ["sliders"] = sliders,
                ["rangeSliders"] = rangeSliders,
                ["tabs"] = tabs
            };
        }

        public static GraphNodeStorage FindSlotByRole(List<MachineSlotInfo> slots, string role)
        {
            if (slots == null) return null;
            for (int i = 0; i < slots.Count; i++)
            {
                if (string.Equals(slots[i].Role, role, StringComparison.OrdinalIgnoreCase) && slots[i].Storage != null)
                {
                    return slots[i].Storage;
                }
            }
            return slots.Count > 0 ? slots[0].Storage : null;
        }
    }
}

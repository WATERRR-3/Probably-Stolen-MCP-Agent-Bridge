using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenMcpBridge
{
    public static class ExtendedActionExecutor
    {
        public static bool HasParam(JObject p, string key)
        {
            if (p == null) return false;
            JToken tok = p[key];
            return tok != null && tok.Type != JTokenType.Null;
        }

        public static bool GetBoolParam(JObject p, string key, bool defaultValue)
        {
            if (!HasParam(p, key)) return defaultValue;
            return p[key].Value<bool>();
        }

        public static int GetIntParam(JObject p, string key, int defaultValue)
        {
            if (!HasParam(p, key)) return defaultValue;
            return p[key].Value<int>();
        }

        public static long GetLongParam(JObject p, string key, long defaultValue)
        {
            if (!HasParam(p, key)) return defaultValue;
            return p[key].Value<long>();
        }

        public static string GetStringParam(JObject p, string key, string defaultValue)
        {
            if (!HasParam(p, key)) return defaultValue;
            string s = p[key].Value<string>();
            return s != null ? s : defaultValue;
        }

        public static JObject TryExecute(string key, JObject p)
        {
            switch (key)
            {
                // Modals & anti-softlock
                case "dismiss_modal":
                    return DoDismissModal(key, p);
                case "dismiss_tutorials":
                    return DoDismissTutorials(key);
                case "generic_confirm":
                    return DoGenericConfirm(key, p);
                case "close_news":
                    return DoCloseNews(key);
                case "close_escape_menu":
                    return DoCloseEscapeMenu(key);
                case "save_game":
                    return DoSaveGame(key);
                case "confirm_close_shutter":
                    return DoConfirmCloseShutter(key, p);
                case "game_over_continue":
                    return DoGameOverContinue(key);
                case "game_over_main_menu":
                    return DoGameOverMainMenu(key);
                case "close_run_summary":
                    return DoCloseRunSummary(key);
                case "close_all_ui":
                    return DoCloseAllUI(key);
                case "select_response_choice":
                    return DoSelectResponseChoice(key, p);
                case "close_response_window":
                    return DoCloseResponseWindow(key);

                // Inspection, weighing, scanners & security
                case "inspect_item":
                    return DoInspectItem(key, p);
                case "close_inspection":
                    return DoCloseInspection(key);
                case "confront_item":
                    return DoConfrontItem(key, p);
                case "submit_appraisal":
                    return DoSubmitAppraisal(key, p);
                case "weigh_item":
                    return DoWeighItem(key, p);
                case "scan_water":
                    return DoScanWater(key, p);
                case "water_scanner_action":
                    return DoWaterScannerAction(key, p);
                case "scan_chem":
                    return DoScanChem(key, p);
                case "chem_scanner_action":
                    return DoChemScannerAction(key, p);
                case "report_client":
                    return DoReportClient(key, p);
                case "shoot_client":
                    return DoShootClient(key, p);

                // Commissary, Loan/Mortgage, Exchange, Phone
                case "open_commissary":
                    return DoOpenCommissary(key);
                case "close_commissary":
                    return DoCloseCommissary(key);
                case "commissary_buy":
                    return DoCommissaryBuy(key, p);
                case "commissary_redeem_stamps":
                    return DoCommissaryRedeemStamps(key);
                case "commissary_redeem_lottery":
                    return DoCommissaryRedeemLottery(key);
                case "open_loan_panel":
                    return DoOpenLoanPanel(key);
                case "close_loan_panel":
                    return DoCloseLoanPanel(key);
                case "mortgage_action":
                    return DoMortgageAction(key, p);
                case "open_exchange":
                    return DoOpenExchange(key, p);
                case "close_exchange":
                    return DoCloseExchange(key);
                case "exchange_accept":
                    return DoExchangeAccept(key, p);
                case "exchange_transfer_buffer":
                    return DoExchangeTransferBuffer(key);
                case "open_phone":
                    return DoOpenPhone(key);
                case "close_phone":
                    return DoClosePhone(key);
                case "phone_call":
                    return DoPhoneCall(key, p);
                case "phone_hangup":
                    return DoPhoneHangup(key);
                case "advance_phone_dialogue":
                    return DoAdvancePhoneDialogue(key);
                case "select_phone_choice":
                    return DoSelectPhoneChoice(key, p);

                // Nighttime / Afterhour / Map / Sleep
                case "sleep":
                    return DoSleep(key, p);
                case "open_map":
                    return DoOpenMap(key);
                case "close_map":
                    return DoCloseMap(key);
                case "go_outside":
                    return DoGoOutside(key, p);
                case "map_travel":
                    return DoMapTravel(key, p);
                case "map_return":
                    return DoMapReturn(key, p);
                case "afterhour_scavenge":
                    return DoAfterhourScavenge(key);
                case "afterhour_leave_panel":
                    return DoAfterhourLeavePanel(key, p);
                case "afterhour_commissary_trade":
                    return DoAfterhourCommissaryTrade(key);

                // Machines & Crafting
                case "machine_toggle":
                    return DoMachineToggle(key, p);
                case "machine_activate":
                    return DoMachineActivate(key, p);
                case "machine_press_button":
                    return DoMachinePressButton(key, p);
                case "machine_move_to_slot":
                    return DoMachineMoveToSlot(key, p);
                case "machine_take_from_slot":
                    return DoMachineTakeFromSlot(key, p);
                case "machine_craft":
                    return DoMachineCraft(key, p);

                default:
                    return null;
            }
        }

        // ==================== Modals & Anti-Softlock ====================

        private static JObject DoDismissModal(string action, JObject p)
        {
            string target = GetStringParam(p, "modal", "auto").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(target)) target = "auto";
            bool confirm = GetBoolParam(p, "confirm", false);

            if (target == "tutorial") return DoDismissTutorials(action);
            if (target == "news") return DoCloseNews(action);
            if (target == "generic_confirm") return DoGenericConfirm(action, new JObject { ["confirm"] = confirm });
            if (target == "confirm_panel")
            {
                ConfirmPanelUIManager cp = StoreUIManager.Instance != null ? StoreUIManager.Instance.confirmPanelUIManager : null;
                if (cp == null) return Fail(action, "ConfirmPanelUIManager not available");
                if (confirm) cp.OnYesClick(); else cp.OnNoClick();
                return Ok(action, confirm ? "Confirmed confirm_panel" : "Cancelled confirm_panel", new JObject { ["modal"] = "confirm_panel" });
            }
            if (target == "close_shutter_confirm") return DoConfirmCloseShutter(action, new JObject { ["confirm"] = confirm });
            if (target == "go_outside_confirm") return DoGoOutside(action, new JObject { ["confirm"] = confirm });
            if (target == "escape_menu") return DoCloseEscapeMenu(action);
            if (target == "game_options")
            {
                GameOptionUIManager opt = GameOptionUIManager.Instance != null
                    ? GameOptionUIManager.Instance
                    : (StoreUIManager.Instance != null ? StoreUIManager.Instance.gameOptionUIManager : null);
                if (opt == null) return Fail(action, "GameOptionUIManager not available");
                opt.CloseUI();
                return Ok(action, "Closed game_options", new JObject { ["modal"] = "game_options" });
            }
            if (target == "run_summary") return DoCloseRunSummary(action);
            if (target == "wild_network")
            {
                WildNetworkUI.Close();
                return Ok(action, "Closed wild_network", new JObject { ["modal"] = "wild_network" });
            }
            if (target == "transit")
            {
                TransitUI.Close();
                return Ok(action, "Closed transit", new JObject { ["modal"] = "transit" });
            }
            if (target == "response_window") return DoCloseResponseWindow(action);
            if (target == "inspection") return DoCloseInspection(action);
            if (target == "water_scanner") return DoWaterScannerAction(action, new JObject { ["op"] = "close" });
            if (target == "chem_scanner") return DoChemScannerAction(action, new JObject { ["op"] = "close" });
            if (target == "commissary") return DoCloseCommissary(action);
            if (target == "loan_panel") return DoCloseLoanPanel(action);
            if (target == "exchange") return DoCloseExchange(action);
            if (target == "phone") return DoClosePhone(action);
            if (target == "map") return DoCloseMap(action);
            if (target == "plant_analyser") return DeepSystemsExecutor.TryExecute("close_plant_analyser", p);
            if (target == "chem_finisher") return DeepSystemsExecutor.TryExecute("chem_finisher_close", p);
            if (target == "labeler" || target == "labeler_blue") return DeepSystemsExecutor.TryExecute("labeler_close", p);
            if (target == "scratcher") return DeepSystemsExecutor.TryExecute("close_scratcher", p);
            if (target == "pc") return DeepSystemsExecutor.TryExecute("close_pc", p);
            if (target == "calendar") return DeepSystemsExecutor.TryExecute("close_calendar", p);
            if (target == "notebook") return DeepSystemsExecutor.TryExecute("close_notebook", p);
            if (target == "record") return DeepSystemsExecutor.TryExecute("close_record", p);
            if (target == "recorder") return DeepSystemsExecutor.TryExecute("close_recorder", p);
            if (target == "paper")
            {
                if (PaperUIManager.Instance != null) PaperUIManager.Instance.CloseAllPaperUI();
                return Ok(action, "Closed all paper UI", new JObject { ["modal"] = "paper" });
            }

            // Auto priority order (safe non-destructive dismissals first)
            if (RunSummaryUI.IsOpen)
            {
                RunSummaryUI.Close();
                return Ok(action, "Closed run_summary", new JObject { ["modal"] = "run_summary" });
            }
            GameOptionUIManager optAuto = GameOptionUIManager.Instance != null
                ? GameOptionUIManager.Instance
                : (StoreUIManager.Instance != null ? StoreUIManager.Instance.gameOptionUIManager : null);
            if (optAuto != null && optAuto.IsOpen)
            {
                optAuto.CloseUI();
                return Ok(action, "Closed game_options", new JObject { ["modal"] = "game_options" });
            }
            if (StoreUIManager.Instance != null
                && StoreUIManager.Instance.escapeUIManager != null
                && StoreUIManager.Instance.escapeUIManager.menuPanel != null
                && StoreUIManager.Instance.escapeUIManager.menuPanel.activeInHierarchy)
            {
                return DoCloseEscapeMenu(action);
            }
            if (ExtendedStateReader.GetActiveTutorialNames().Count > 0)
            {
                return DoDismissTutorials(action);
            }
            if (NewsUIManager.Instance != null
                && NewsUIManager.Instance.uiGameObject != null
                && NewsUIManager.Instance.uiGameObject.activeInHierarchy)
            {
                return DoCloseNews(action);
            }
            if (GenericConfirmationUIManager.Instance != null
                && GenericConfirmationUIManager.Instance.panel != null
                && GenericConfirmationUIManager.Instance.panel.activeInHierarchy)
            {
                return DoGenericConfirm(action, new JObject { ["confirm"] = confirm });
            }
            ConfirmPanelUIManager cpAuto = StoreUIManager.Instance != null ? StoreUIManager.Instance.confirmPanelUIManager : null;
            if (cpAuto != null && cpAuto.panel != null && cpAuto.panel.activeInHierarchy)
            {
                if (confirm) cpAuto.OnYesClick(); else cpAuto.OnNoClick();
                return Ok(action, confirm ? "Confirmed confirm_panel" : "Cancelled confirm_panel", new JObject { ["modal"] = "confirm_panel" });
            }
            if (StoreUIManager.Instance != null
                && StoreUIManager.Instance.closeShutterConfirmationPanel != null
                && StoreUIManager.Instance.closeShutterConfirmationPanel.activeInHierarchy)
            {
                return DoConfirmCloseShutter(action, new JObject { ["confirm"] = confirm });
            }
            if (ExtendedStateReader.IsGoOutsideConfirmOpen())
            {
                return DoGoOutside(action, new JObject { ["confirm"] = confirm });
            }
            if (WildNetworkUI.IsOpen)
            {
                WildNetworkUI.Close();
                return Ok(action, "Closed wild_network", new JObject { ["modal"] = "wild_network" });
            }
            if (TransitUI.IsOpen)
            {
                TransitUI.Close();
                return Ok(action, "Closed transit", new JObject { ["modal"] = "transit" });
            }
            if (InspectionUIManager.Instance != null
                && InspectionUIManager.Instance.panel != null
                && InspectionUIManager.Instance.panel.activeInHierarchy)
            {
                return DoCloseInspection(action);
            }
            if (WaterScannerUIManager.Instance != null
                && WaterScannerUIManager.Instance.panel != null
                && WaterScannerUIManager.Instance.panel.activeInHierarchy)
            {
                return DoWaterScannerAction(action, new JObject { ["op"] = "close" });
            }
            if (ChemScannerUIManager.Instance != null
                && ChemScannerUIManager.Instance.panel != null
                && ChemScannerUIManager.Instance.panel.activeInHierarchy)
            {
                return DoChemScannerAction(action, new JObject { ["op"] = "close" });
            }
            if (PlantAnalyserUIManager.Instance != null
                && PlantAnalyserUIManager.Instance.UIPanel != null
                && PlantAnalyserUIManager.Instance.UIPanel.activeInHierarchy)
            {
                PlantAnalyserUIManager.Instance.HideUI();
                return Ok(action, "Closed plant_analyser", new JObject { ["modal"] = "plant_analyser" });
            }
            if (ChemFinisherUIManager.Instance != null
                && ChemFinisherUIManager.Instance.UIPanel != null
                && ChemFinisherUIManager.Instance.UIPanel.activeInHierarchy)
            {
                ChemFinisherUIManager.Instance.HideUI();
                return Ok(action, "Closed chem_finisher", new JObject { ["modal"] = "chem_finisher" });
            }
            if (LabelerUIManager.Instance != null
                && LabelerUIManager.Instance.panel != null
                && LabelerUIManager.Instance.panel.activeInHierarchy)
            {
                LabelerUIManager.Instance.CloseUI();
                return Ok(action, "Closed labeler", new JObject { ["modal"] = "labeler" });
            }
            if (LabelerBlueUIManager.Instance != null
                && LabelerBlueUIManager.Instance.panel != null
                && LabelerBlueUIManager.Instance.panel.activeInHierarchy)
            {
                LabelerBlueUIManager.Instance.CloseUI();
                return Ok(action, "Closed labeler_blue", new JObject { ["modal"] = "labeler_blue" });
            }
            if (ScratcherUIManager.Instance != null
                && ScratcherUIManager.Instance.ui != null
                && ScratcherUIManager.Instance.ui.activeInHierarchy)
            {
                ScratcherUIManager.Instance.CloseUI();
                return Ok(action, "Closed scratcher", new JObject { ["modal"] = "scratcher" });
            }
            if (PCUIManager.Instance != null
                && PCUIManager.Instance.panel != null
                && PCUIManager.Instance.panel.activeInHierarchy)
            {
                PCUIManager.Instance.HideUI();
                return Ok(action, "Closed pc", new JObject { ["modal"] = "pc" });
            }
            if (AdvCalendarUIManager.Instance != null
                && AdvCalendarUIManager.Instance.UIPanel != null
                && AdvCalendarUIManager.Instance.UIPanel.activeInHierarchy)
            {
                AdvCalendarUIManager.Instance.CloseUI();
                return Ok(action, "Closed calendar", new JObject { ["modal"] = "calendar" });
            }
            if (NotebookUIManager.Instance != null
                && NotebookUIManager.Instance.panelObject != null
                && NotebookUIManager.Instance.panelObject.activeInHierarchy)
            {
                NotebookUIManager.Instance.CloseUI();
                return Ok(action, "Closed notebook", new JObject { ["modal"] = "notebook" });
            }
            if (RecordUIManager.Instance != null
                && RecordUIManager.Instance.UIPanel != null
                && RecordUIManager.Instance.UIPanel.activeInHierarchy)
            {
                RecordUIManager.Instance.CloseUI();
                return Ok(action, "Closed record", new JObject { ["modal"] = "record" });
            }
            if (RecorderUIManager.Instance != null
                && RecorderUIManager.Instance.UIPanel != null
                && RecorderUIManager.Instance.UIPanel.activeInHierarchy)
            {
                RecorderUIManager.Instance.CloseUI();
                return Ok(action, "Closed recorder", new JObject { ["modal"] = "recorder" });
            }
            if (LoanPanelUIManager.Instance != null
                && LoanPanelUIManager.Instance.panel != null
                && LoanPanelUIManager.Instance.panel.activeInHierarchy)
            {
                return DoCloseLoanPanel(action);
            }
            if (CommissaryUIManager.Instance != null
                && CommissaryUIManager.Instance.panel != null
                && CommissaryUIManager.Instance.panel.activeInHierarchy)
            {
                return DoCloseCommissary(action);
            }
            if (ExchangeUIManager.Instance != null
                && ExchangeUIManager.Instance.panel != null
                && ExchangeUIManager.Instance.panel.activeInHierarchy)
            {
                return DoCloseExchange(action);
            }
            if (PhoneUIManager.Instance != null
                && PhoneUIManager.Instance.phonePanel != null
                && PhoneUIManager.Instance.phonePanel.activeInHierarchy)
            {
                return DoClosePhone(action);
            }
            if (MapUIManager.Instance != null
                && MapUIManager.Instance.mapPanel != null
                && MapUIManager.Instance.mapPanel.activeInHierarchy)
            {
                return DoCloseMap(action);
            }
            if (ExtendedStateReader.IsResponseWindowOpen())
            {
                return DoCloseResponseWindow(action);
            }

            return Ok(action, "No dismissible modal was open", new JObject { ["dismissed"] = false });
        }

        private static JObject DoDismissTutorials(string action)
        {
            TutorialUIManager tut = TutorialUIManager.Instance;
            if (tut == null)
            {
                return Fail(action, "TutorialUIManager not available");
            }
            tut.CloseAllTutorial();
            tut.DismissAdvanceDialogHint();
            tut.CloseBarterTutorial();
            tut.DisableNightlyServiceTutorial();
            tut.OnHintClosed();
            if (tut.tutorialSortMenu != null)
            {
                tut.tutorialSortMenu.SetActive(false);
            }
            if (tut.tutorialBargain != null)
            {
                tut.tutorialBargain.SetActive(false);
            }
            if (tut.tutorialBargain2 != null)
            {
                tut.tutorialBargain2.SetActive(false);
            }
            return Ok(action, "Dismissed tutorials");
        }

        private static JObject DoGenericConfirm(string action, JObject p)
        {
            GenericConfirmationUIManager gc = GenericConfirmationUIManager.Instance;
            if (gc == null || gc.panel == null || !gc.panel.activeInHierarchy)
            {
                return Fail(action, "GenericConfirmationUIManager is not open");
            }
            bool confirm = GetBoolParam(p, "confirm", true);
            if (confirm)
            {
                gc.ConfirmButtonPressed();
            }
            else
            {
                gc.CancelButtonPressed();
            }
            return Ok(action, confirm ? "Confirmed generic modal" : "Cancelled generic modal", new JObject { ["confirm"] = confirm });
        }

        private static JObject DoCloseNews(string action)
        {
            if (NewsUIManager.Instance == null)
            {
                return Fail(action, "NewsUIManager not available");
            }
            NewsUIManager.Instance.CloseUI();
            return Ok(action, "Closed news UI");
        }

        private static JObject DoCloseEscapeMenu(string action)
        {
            EscapeUIManager esc = StoreUIManager.Instance != null ? StoreUIManager.Instance.escapeUIManager : null;
            if (esc == null)
            {
                return Fail(action, "EscapeUIManager not available");
            }
            esc.CancelLeaveConfirmation();
            esc.CloseEscapeMenu();
            return Ok(action, "Closed escape menu");
        }

        private static JObject DoSaveGame(string action)
        {
            EscapeUIManager esc = StoreUIManager.Instance != null ? StoreUIManager.Instance.escapeUIManager : null;
            if (esc == null)
            {
                return Fail(action, "EscapeUIManager not available");
            }
            esc.OnSaveGame();
            return Ok(action, "Saved game");
        }

        private static JObject DoConfirmCloseShutter(string action, JObject p)
        {
            bool confirm = GetBoolParam(p, "confirm", true);
            if (confirm)
            {
                if (StoreShutterButton.Instance == null)
                {
                    return Fail(action, "StoreShutterButton not available");
                }
                StoreShutterButton.Instance.EndAndClose();
                return Ok(action, "Confirmed close shutter and ended day");
            }
            if (StoreUIManager.Instance != null && StoreUIManager.Instance.closeShutterConfirmationPanel != null)
            {
                StoreUIManager.Instance.closeShutterConfirmationPanel.SetActive(false);
                return Ok(action, "Cancelled close shutter confirmation");
            }
            return Fail(action, "closeShutterConfirmationPanel not available");
        }

        private static JObject DoGameOverContinue(string action)
        {
            if (GameOverUIManager.Instance == null || !GameOverUIManager.Instance.IsShowing)
            {
                return Fail(action, "GameOverUIManager is not showing");
            }
            GameOverUIManager.Instance.ContinuePlayClick();
            return Ok(action, "Clicked Continue on GameOver screen");
        }

        private static JObject DoGameOverMainMenu(string action)
        {
            if (GameOverUIManager.Instance == null || !GameOverUIManager.Instance.IsShowing)
            {
                return Fail(action, "GameOverUIManager is not showing");
            }
            GameOverUIManager.Instance.GoToMainMenu();
            return Ok(action, "Returned to main menu from GameOver");
        }

        private static JObject DoCloseRunSummary(string action)
        {
            RunSummaryUI.Close();
            return Ok(action, "Closed RunSummaryUI");
        }

        private static JObject DoCloseAllUI(string action)
        {
            if (StoreUIManager.Instance != null)
            {
                StoreUIManager.Instance.CloseAllUI();
            }
            if (PaperUIManager.Instance != null)
            {
                PaperUIManager.Instance.CloseAllPaperUI();
            }
            return Ok(action, "Closed all store and paper UIs");
        }

        private static JObject DoSelectResponseChoice(string action, JObject p)
        {
            EmporiumEntry emp = EmporiumEntry.Instance;
            if (emp == null || emp.choices == null || emp.choices.Count == 0)
            {
                return Fail(action, "No active response choices");
            }
            if (!HasParam(p, "index"))
            {
                return Fail(action, "Missing param 'index'");
            }
            int idx = GetIntParam(p, "index", -1);
            if (idx < 0 || idx >= emp.choices.Count)
            {
                return Fail(action, "Response choice index out of range: " + idx);
            }
            Action cb = emp.choices[idx].Item2;
            if (cb == null)
            {
                return Fail(action, "Response choice " + idx + " has no callback");
            }
            cb.Invoke();
            return Ok(action, "Selected response choice " + idx, new JObject { ["index"] = idx });
        }

        private static JObject DoCloseResponseWindow(string action)
        {
            if (EmporiumEntry.Instance == null)
            {
                return Fail(action, "EmporiumEntry not available");
            }
            EmporiumEntry.Instance.HideResponseWindow();
            return Ok(action, "Closed response window");
        }

        // ==================== Inspection, Weighing, Scanners & Security ====================

        private static JObject DoInspectItem(string action, JObject p)
        {
            if (InspectionUIManager.Instance == null || EmporiumEntry.Instance == null)
            {
                return Fail(action, "InspectionUIManager or EmporiumEntry not available");
            }
            if (!HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing param 'uniqueId'");
            }
            int uniqueId = GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uniqueId);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uniqueId);
            }
            InspectionUIManager.Instance.OnInspectItem(item);
            return Ok(action, "Opened inspection for item " + uniqueId, new JObject
            {
                ["uniqueId"] = uniqueId,
                ["analysis"] = ExtendedStateReader.AnalyzeInspectableItem(item)
            });
        }

        private static JObject DoCloseInspection(string action)
        {
            if (InspectionUIManager.Instance == null)
            {
                return Fail(action, "InspectionUIManager not available");
            }
            InspectionUIManager.Instance.CloseUI();
            return Ok(action, "Closed inspection UI");
        }

        private static JObject DoConfrontItem(string action, JObject p)
        {
            InspectionUIManager ins = InspectionUIManager.Instance;
            if (ins == null)
            {
                return Fail(action, "InspectionUIManager not available");
            }
            if (InspectionUIManager.IsConfrontLocked())
            {
                return Fail(action, "Confront is currently locked");
            }

            if (HasParam(p, "uniqueId") && EmporiumEntry.Instance != null)
            {
                int uid = GetIntParam(p, "uniqueId", 0);
                if (ins.currentInspectingItem == null || ins.currentInspectingItem.uniqueId != uid)
                {
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null)
                    {
                        return Fail(action, "Item not found: " + uid);
                    }
                    ins.OnInspectItem(item);
                }
            }

            GameItem current = ins.currentInspectingItem;
            if (current == null)
            {
                return Fail(action, "No item is currently being inspected");
            }

            bool autoDetect = GetBoolParam(p, "autoDetect", false);
            JArray toggleIndices = p["toggles"] as JArray;

            ins.ResetAllConfrontToggle();
            Toggle[] arr = { ins.toggle1, ins.toggle2, ins.toggle3, ins.toggle4, ins.toggle5 };

            // InspectionUIManager checks only the LAST checked toggle (toggle1..5 overwrite a local `reason`).
            // Always select exactly 1 valid toggle.
            var selected = new JArray();
            int chosenToggle = -1;

            if (autoDetect)
            {
                JObject analysis = ExtendedStateReader.AnalyzeInspectableItem(current, false);
                bool claimedGenuine = analysis.Value<bool>("isClaimedGenuine");
                JArray detected = analysis["issueToggles"] as JArray;

                if (!claimedGenuine)
                {
                    if (detected == null || detected.Count == 0)
                    {
                        chosenToggle = 1;
                    }
                }
                else if (detected != null && detected.Count > 0)
                {
                    chosenToggle = detected[0].Value<int>();
                }
            }
            else if (HasParam(p, "toggle"))
            {
                chosenToggle = GetIntParam(p, "toggle", -1);
            }
            else if (toggleIndices != null)
            {
                for (int i = 0; i < toggleIndices.Count; i++)
                {
                    if (toggleIndices[i] != null && toggleIndices[i].Type != JTokenType.Null)
                    {
                        chosenToggle = toggleIndices[i].Value<int>();
                        break;
                    }
                }
            }

            if (chosenToggle >= 1 && chosenToggle <= 5)
            {
                SetToggle(arr, chosenToggle, true, selected);
            }

            if (selected.Count == 0 && !ins.IsAtLeastOneIssueSelected())
            {
                return Fail(action, "No issue toggle selected to confront");
            }

            ins.OnConfront();
            return Ok(action, "Confronted item", new JObject
            {
                ["uniqueId"] = current.uniqueId,
                ["selectedToggles"] = selected
            });
        }

        private static void SetToggle(Toggle[] arr, int oneBasedIndex, bool value, JArray selectedOut)
        {
            int idx = oneBasedIndex - 1;
            if (idx >= 0 && idx < arr.Length && arr[idx] != null)
            {
                arr[idx].isOn = value;
                if (value)
                {
                    selectedOut.Add(oneBasedIndex);
                }
            }
        }

        private static JObject DoSubmitAppraisal(string action, JObject p)
        {
            InspectionUIManager ins = InspectionUIManager.Instance;
            if (ins == null)
            {
                return Fail(action, "InspectionUIManager not available");
            }
            if (!HasParam(p, "value"))
            {
                return Fail(action, "Missing param 'value'");
            }
            int val = GetIntParam(p, "value", 0);
            if (ins.apprisalServiceInputField == null)
            {
                return Fail(action, "Appraisal input field not available");
            }
            ins.apprisalServiceInputField.text = val.ToString();
            ins.OnAppraisalServiceEstimated();
            return Ok(action, "Submitted appraisal estimate " + val, new JObject { ["value"] = val });
        }

        private static JObject DoWeighItem(string action, JObject p)
        {
            if (StoreScale.Instance == null || EmporiumEntry.Instance == null)
            {
                return Fail(action, "StoreScale or EmporiumEntry not available");
            }
            EmporiumEntry emp = EmporiumEntry.Instance;
            GameGridInventory back = emp.backInvinvElement;
            if (back == null)
            {
                return Fail(action, "back_counter inventory not available");
            }

            if (HasParam(p, "uniqueId"))
            {
                int uid = GetIntParam(p, "uniqueId", 0);
                GameItem item = emp.FindItemByUniqueID(uid);
                if (item == null)
                {
                    return Fail(action, "Item not found: " + uid);
                }
                bool alreadyOnBack = back.childItems != null && back.childItems.Contains(item);
                if (!alreadyOnBack)
                {
                    if (back.childItems != null && back.childItems.Count > 0)
                    {
                        return Fail(action, "back_counter already contains another item; clear it before weighing");
                    }
                    if (!NestedContainerHelper.SafeTryMove(back, item, item.unitCount, out int _, out int _))
                    {
                        return Fail(action, "Could not move item " + uid + " to back_counter for weighing");
                    }
                }
                if (NegociationUIManager.Instance != null)
                {
                    NegociationUIManager.Instance.UpdateUI(item);
                }
            }

            if (back.childItems == null || back.childItems.Count != 1)
            {
                return Fail(action, "StoreScale requires exactly 1 item on back_counter");
            }

            GameItem weighed = back.childItems[0];
            StoreScale.Instance.UpdateScaleDisplay();
            StoreScale.Instance.OnClick();
            int grams = GeneralHelper.GetWeight(weighed);

            return Ok(action, "Weighed item", new JObject
            {
                ["uniqueId"] = weighed.uniqueId,
                ["weightGrams"] = grams,
                ["weightFormatted"] = StoreScale.ConvertGramToKilo(grams),
                ["scaleText"] = StoreScale.Instance.weightTMP != null ? StoreScale.Instance.weightTMP.text : null
            });
        }

        private static JObject DoScanWater(string action, JObject p)
        {
            if (WaterScannerUIManager.Instance == null || EmporiumEntry.Instance == null)
            {
                return Fail(action, "WaterScannerUIManager or EmporiumEntry not available");
            }
            if (!HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing param 'uniqueId'");
            }
            int uid = GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            WaterScannerUIManager.Instance.Open(null, item);
            WaterScannerUIManager.Instance.RefreshUI();
            return Ok(action, "Opened water scanner", new JObject
            {
                ["uniqueId"] = uid,
                ["tested"] = WaterScannerUIManager.GetTestedString(item),
                ["labeled"] = WaterScannerUIManager.GetLabeledString(item),
                ["canConfront"] = WaterScannerUIManager.CanConfront(item),
                ["canMatch"] = WaterScannerUIManager.CanMatch(item)
            });
        }

        private static JObject DoWaterScannerAction(string action, JObject p)
        {
            WaterScannerUIManager ws = WaterScannerUIManager.Instance;
            if (ws == null)
            {
                return Fail(action, "WaterScannerUIManager not available");
            }
            string op = GetStringParam(p, "op", "close").Trim().ToLowerInvariant();
            switch (op)
            {
                case "confront":
                    ws.OnConfront();
                    return Ok(action, "Confronted water scan");
                case "match":
                    ws.OnMatch();
                    return Ok(action, "Matched water scan");
                case "close":
                    ws.Close();
                    return Ok(action, "Closed water scanner");
                default:
                    return Fail(action, "Unknown water_scanner_action op: " + op);
            }
        }

        private static JObject DoScanChem(string action, JObject p)
        {
            if (ChemScannerUIManager.Instance == null || EmporiumEntry.Instance == null)
            {
                return Fail(action, "ChemScannerUIManager or EmporiumEntry not available");
            }
            if (!HasParam(p, "uniqueId"))
            {
                return Fail(action, "Missing param 'uniqueId'");
            }
            int uid = GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Item not found: " + uid);
            }
            ChemScannerUIManager.Instance.Open(null, item);
            ChemScannerUIManager.Instance.RefreshUI();
            return Ok(action, "Opened chem scanner", new JObject
            {
                ["uniqueId"] = uid,
                ["canConfront"] = ChemScannerUIManager.CanConfrontChem(item),
                ["canMatch"] = ChemScannerUIManager.Instance.CanMatchChem(item)
            });
        }

        private static JObject DoChemScannerAction(string action, JObject p)
        {
            ChemScannerUIManager cs = ChemScannerUIManager.Instance;
            if (cs == null)
            {
                return Fail(action, "ChemScannerUIManager not available");
            }
            string op = GetStringParam(p, "op", "close").Trim().ToLowerInvariant();
            switch (op)
            {
                case "confront":
                    cs.OnConfront();
                    return Ok(action, "Confronted chem scan");
                case "match":
                    cs.OnMatch();
                    return Ok(action, "Matched chem scan");
                case "close":
                    cs.Close();
                    return Ok(action, "Closed chem scanner");
                default:
                    return Fail(action, "Unknown chem_scanner_action op: " + op);
            }
        }

        private static JObject DoReportClient(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || StoreSecButton.Instance == null)
            {
                return Fail(action, "PlayerStore or StoreSecButton not available");
            }
            PlayerStore ps = PlayerStore.Instance;
            if (!ps.IsClientPresent() || ps.currentClientInstance == null)
            {
                return Fail(action, "No client present");
            }
            if (ps.isClientBeingArrested || ps.isHandlingShootout)
            {
                return Fail(action, "Security event already in progress");
            }
            StoreClient client = ps.currentClientInstance.GetClientBlueprint();
            if (client == null || !StoreSecButton.Instance.IsClientArrestable() || !client.CanReport())
            {
                return Fail(action, "Current client cannot be reported");
            }
            bool force = GetBoolParam(p, "force", false);
            if (!force && client.isAug)
            {
                return Fail(action, "Client is an Aug — reporting makes Aug flee! Use enter_shooting_mode + shoot_client instead (or pass force=true)");
            }
            bool validReason = client.IsWanted() || client.IsSellingContraband() || client.IsSellingStolen();
            if (!force && !validReason)
            {
                return Fail(action, "Refusing to report innocent client (pass force=true to override)");
            }

            StoreSecButton.Instance.OnClick();
            return Ok(action, "Reported current client to security", new JObject
            {
                ["clientName"] = client.displayName,
                ["isWanted"] = client.IsWanted(),
                ["isSellingContraband"] = client.IsSellingContraband(),
                ["isSellingStolen"] = client.IsSellingStolen()
            });
        }

        private static JObject DoShootClient(string action, JObject p)
        {
            if (StoreUIManager.Instance == null)
            {
                return Fail(action, "StoreUIManager not available");
            }
            if (!GetBoolParam(p, "confirm", false))
            {
                return Fail(action, "Pass confirm=true to execute shoot_client");
            }
            bool allowInnocent = GetBoolParam(p, "allowInnocent", false);
            if (!allowInnocent && PlayerStore.HasInstance && PlayerStore.Instance != null && PlayerStore.Instance.currentClientInstance != null)
            {
                StoreClient client = PlayerStore.Instance.currentClientInstance.GetClientBlueprint();
                if (client != null && !client.isAug && !client.IsWanted() && !client.forceShootable)
                {
                    return Fail(action, "Refusing to shoot non-Aug non-wanted client (risk of MANSLAUGHTER). Pass allowInnocent=true to override.");
                }
            }
            StoreUIManager ui = StoreUIManager.Instance;
            if (!ui.CanShoot())
            {
                return Fail(action, "Cannot shoot right now");
            }
            if (!ui.isShootingMode)
            {
                ui.EnterShootingMode();
            }
            ui.Shoot();
            return Ok(action, "Fired shot");
        }

        // ==================== Commissary, Loan/Mortgage, Exchange, Phone ====================

        private static JObject DoOpenCommissary(string action)
        {
            if (CommissaryUIManager.Instance == null)
            {
                return Fail(action, "CommissaryUIManager not available");
            }
            CommissaryUIManager.Instance.OpenUI();
            return Ok(action, "Opened commissary UI");
        }

        private static JObject DoCloseCommissary(string action)
        {
            if (CommissaryUIManager.Instance == null)
            {
                return Fail(action, "CommissaryUIManager not available");
            }
            CommissaryUIManager.Instance.CloseUI();
            return Ok(action, "Closed commissary UI");
        }

        private static JObject DoCommissaryBuy(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.commissaryData == null)
            {
                return Fail(action, "CommissaryData not available");
            }
            string id = GetStringParam(p, "identifier", null);
            if (string.IsNullOrWhiteSpace(id))
            {
                return Fail(action, "Missing param 'identifier'");
            }
            if (!CommissaryUIManager.CanBuy(id))
            {
                return Fail(action, "Cannot buy commissary item '" + id + "' (insufficient credit or out of stock)");
            }
            PlayerStore.Instance.commissaryData.BuyItem(id);
            if (CommissaryUIManager.Instance != null)
            {
                CommissaryUIManager.Instance.RefreshUI();
            }
            return Ok(action, "Purchased commissary item " + id, new JObject
            {
                ["identifier"] = id,
                ["remainingCredit"] = PlayerStore.Instance.commissaryData.redeemedCredit,
                ["remainingStock"] = PlayerStore.Instance.commissaryData.GetStock(id)
            });
        }

        private static JObject DoCommissaryRedeemStamps(string action)
        {
            if (CommissaryUIManager.Instance != null)
            {
                CommissaryUIManager.Instance.OnRedeemAllButtonClick();
            }
            else
            {
                CommissaryData.RedeemAllStampInInventory();
            }
            int credit = PlayerStore.HasInstance && PlayerStore.Instance != null && PlayerStore.Instance.commissaryData != null
                ? PlayerStore.Instance.commissaryData.redeemedCredit
                : 0;
            return Ok(action, "Redeemed all stamps", new JObject { ["redeemedCredit"] = credit });
        }

        private static JObject DoCommissaryRedeemLottery(string action)
        {
            if (CommissaryUIManager.Instance == null)
            {
                return Fail(action, "CommissaryUIManager not available");
            }
            CommissaryUIManager.Instance.OnRedeemAllLottery();
            return Ok(action, "Redeemed all lottery tickets");
        }

        private static JObject DoOpenLoanPanel(string action)
        {
            if (LoanPanelUIManager.Instance == null)
            {
                return Fail(action, "LoanPanelUIManager not available");
            }
            LoanPanelUIManager.Instance.OpenUI();
            return Ok(action, "Opened loan panel");
        }

        private static JObject DoCloseLoanPanel(string action)
        {
            if (LoanPanelUIManager.Instance == null)
            {
                return Fail(action, "LoanPanelUIManager not available");
            }
            LoanPanelUIManager.Instance.CloseUI();
            return Ok(action, "Closed loan panel");
        }

        private static JObject DoMortgageAction(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            PlayerStore ps = PlayerStore.Instance;
            string op = GetStringParam(p, "op", string.Empty).Trim().ToLowerInvariant();

            switch (op)
            {
                case "take":
                    if (!ps.CanBeOfferedMortgage())
                    {
                        return Fail(action, "Mortgage is not currently available");
                    }
                    ps.TakeMortgage();
                    return Ok(action, "Took mortgage", new JObject { ["cash"] = ps.playerCash, ["weeksLeft"] = ps.mortgageWeekLeft });
                case "pay_weekly":
                    if (!ps.isPayingMortgage)
                    {
                        return Fail(action, "Not currently paying a mortgage");
                    }
                    ps.PayWeeklyMortgage();
                    return Ok(action, "Paid weekly mortgage", new JObject { ["cash"] = ps.playerCash, ["weeksLeft"] = ps.mortgageWeekLeft });
                case "pay_off":
                    if (!ps.isPayingMortgage)
                    {
                        return Fail(action, "Not currently paying a mortgage");
                    }
                    if (ps.playerCash < ps.GetMortgagePayoffAmount())
                    {
                        return Fail(action, "Insufficient cash to pay off mortgage");
                    }
                    ps.PayOffMortgage();
                    return Ok(action, "Paid off mortgage", new JObject { ["cash"] = ps.playerCash, ["isPropertyPaid"] = ps.IsPropertyPaid });
                case "buy_out":
                    if (!ps.CanBuyOutStore())
                    {
                        return Fail(action, "Cannot buy out store right now");
                    }
                    ps.BuyOutStore();
                    return Ok(action, "Bought out store", new JObject { ["cash"] = ps.playerCash, ["isPropertyPaid"] = ps.IsPropertyPaid });
                default:
                    return Fail(action, "Unknown mortgage_action op (expected take|pay_weekly|pay_off|buy_out): " + op);
            }
        }

        private static JObject DoOpenExchange(string action, JObject p)
        {
            if (ExchangeUIManager.Instance == null)
            {
                return Fail(action, "ExchangeUIManager not available");
            }
            GameItem item = null;
            if (HasParam(p, "uniqueId") && EmporiumEntry.Instance != null)
            {
                item = EmporiumEntry.Instance.FindItemByUniqueID(GetIntParam(p, "uniqueId", 0));
            }
            ExchangeUIManager.Instance.OpenPanel(item);
            return Ok(action, "Opened exchange panel");
        }

        private static JObject DoCloseExchange(string action)
        {
            if (ExchangeUIManager.Instance == null)
            {
                return Fail(action, "ExchangeUIManager not available");
            }
            ExchangeUIManager.Instance.ClosePanel();
            return Ok(action, "Closed exchange panel");
        }

        private static JObject DoExchangeAccept(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.exchangeManager == null)
            {
                return Fail(action, "ExchangeManager not available");
            }
            string id = GetStringParam(p, "identifier", null);
            if (string.IsNullOrWhiteSpace(id))
            {
                return Fail(action, "Missing param 'identifier'");
            }
            bool allowWildcard = GetBoolParam(p, "allowWildcard", false);
            ExchangeManager mgr = PlayerStore.Instance.exchangeManager;
            ExchangeBarter matched = FindBarter(mgr.activeBarter, id) ?? FindBarter(mgr.promotionalBarter, id);
            if (matched == null)
            {
                return Fail(action, "Barter not found: " + id);
            }
            if (!matched.CanAccept())
            {
                return Fail(action, "Barter cannot be accepted right now: " + id);
            }
            if (!matched.CanPay(allowWildcard))
            {
                return Fail(action, "Required payment item not found in trashcan for barter: " + id);
            }
            bool ok = matched.TryAccept(allowWildcard);
            if (!ok)
            {
                return Fail(action, "TryAccept returned false for barter: " + id);
            }
            mgr.TransferBuffer();
            return Ok(action, "Accepted exchange barter " + id, new JObject
            {
                ["identifier"] = id,
                ["bufferCount"] = mgr.itemsBuffer != null ? mgr.itemsBuffer.Count : 0
            });
        }

        private static ExchangeBarter FindBarter(List<ExchangeBarter> list, string id)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].identifier, id, StringComparison.OrdinalIgnoreCase))
                {
                    return list[i];
                }
            }
            return null;
        }

        private static JObject DoExchangeTransferBuffer(string action)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.exchangeManager == null)
            {
                return Fail(action, "ExchangeManager not available");
            }
            PlayerStore.Instance.exchangeManager.TransferBuffer();
            return Ok(action, "Transferred exchange items buffer");
        }

        private static JObject DoOpenPhone(string action)
        {
            if (PhoneUIManager.Instance == null)
            {
                return Fail(action, "PhoneUIManager not available");
            }
            PhoneUIManager.Instance.OpenUI();
            return Ok(action, "Opened phone UI");
        }

        private static JObject DoClosePhone(string action)
        {
            if (PhoneUIManager.Instance == null)
            {
                return Fail(action, "PhoneUIManager not available");
            }
            PhoneUIManager.Instance.CloseUI();
            return Ok(action, "Closed phone UI");
        }

        private static JObject DoPhoneCall(string action, JObject p)
        {
            if (PhoneUIManager.Instance == null)
            {
                return Fail(action, "PhoneUIManager not available");
            }
            if (!HasParam(p, "number"))
            {
                return Fail(action, "Missing param 'number'");
            }
            long number = GetLongParam(p, "number", 0);
            bool willAnswer = PhoneUIManager.WillAnswerCall(number);
            PhoneUIManager.Instance.AutoCall(number);
            return Ok(action, "Called number " + number, new JObject
            {
                ["number"] = number,
                ["willAnswer"] = willAnswer
            });
        }

        private static JObject DoPhoneHangup(string action)
        {
            if (PhoneUIManager.Instance != null)
            {
                PhoneUIManager.Instance.StopCall();
            }
            if (DialoguePhoneUIManager.Instance != null)
            {
                DialoguePhoneUIManager.Instance.EndConversation();
            }
            return Ok(action, "Hung up phone call");
        }

        public static JObject DoAdvancePhoneDialogue(string action)
        {
            DialoguePhoneUIManager dialog = DialoguePhoneUIManager.Instance;
            if (dialog == null)
            {
                return Fail(action, "DialoguePhoneUIManager not available");
            }
            dialog.OnAdvancePressed();
            if (dialog.isWaitingForManualAdvance)
            {
                dialog.ResumeIfWaitingForAdvance();
            }
            return Ok(action, "Advanced phone dialogue");
        }

        public static JObject DoSelectPhoneChoice(string action, JObject p)
        {
            DialoguePhoneUIManager dialog = DialoguePhoneUIManager.Instance;
            if (dialog == null)
            {
                return Fail(action, "DialoguePhoneUIManager not available");
            }
            if (!HasParam(p, "index"))
            {
                return Fail(action, "Missing param 'index'");
            }
            int index = GetIntParam(p, "index", 0);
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
                return Fail(action, "No active phone dialogue choice with index " + index);
            }
            if (!matched.IsInteractable())
            {
                return Fail(action, "Phone dialogue choice " + index + " is not interactable");
            }
            dialog.SelectChoice(index);
            return Ok(action, "Selected phone dialogue choice " + index, new JObject { ["index"] = index });
        }

        // ==================== Nighttime / Afterhour / Map / Sleep ====================

        private static JObject DoSleep(string action, JObject p)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance == null)
            {
                return Fail(action, "PlayerStore not available");
            }
            if (PlayerStore.Instance.storeState != PlayerStore.StoreState.CLOSED)
            {
                return Fail(action, "Cannot sleep while storeState is " + PlayerStore.Instance.storeState);
            }
            bool confirm = GetBoolParam(p, "confirm", false);
            bool eodAlreadyOpen = EndOfDayUIManager.Instance != null
                && EndOfDayUIManager.Instance.UI != null
                && EndOfDayUIManager.Instance.UI.activeInHierarchy;

            if (!eodAlreadyOpen)
            {
                if (PaperUIManager.Instance != null)
                {
                    PaperUIManager.Instance.CloseAllPaperUIForSleep();
                }
                if (MapUIManager.Instance != null)
                {
                    MapUIManager.Instance.Sleep();
                }
                else if (EndOfDayUIManager.Instance != null)
                {
                    EndOfDayUIManager.Instance.OpenUI();
                }
                else
                {
                    return Fail(action, "Neither MapUIManager nor EndOfDayUIManager is available");
                }
            }

            if (confirm && EndOfDayUIManager.Instance != null)
            {
                EndOfDayUIManager.Instance.OnEndDayButtonClick();
                return Ok(action, "Slept and confirmed end of day");
            }
            return Ok(action, "Opened sleep / end-of-day screen");
        }

        private static JObject DoOpenMap(string action)
        {
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            MapUIManager.Instance.OpenUI();
            return Ok(action, "Opened map UI");
        }

        private static JObject DoCloseMap(string action)
        {
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            MapUIManager.Instance.CloseUI(true);
            return Ok(action, "Closed map UI");
        }

        private static JObject DoGoOutside(string action, JObject p)
        {
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            bool confirm = GetBoolParam(p, "confirm", true);
            if (confirm)
            {
                if (!ExtendedStateReader.IsGoOutsideConfirmOpen())
                {
                    MapUIManager.Instance.OpenGoOutsideConfirm();
                }
                MapUIManager.Instance.OnGoOutsideConfirm();
                return Ok(action, "Confirmed going outside");
            }
            if (MapUIManager.Instance.confirmationPanel != null)
            {
                MapUIManager.Instance.confirmationPanel.SetActive(false);
            }
            return Ok(action, "Cancelled go outside confirmation");
        }

        private static JObject DoMapTravel(string action, JObject p)
        {
            string locationId = GetStringParam(p, "locationId", null);
            if (string.IsNullOrWhiteSpace(locationId))
            {
                return Fail(action, "Missing param 'locationId'");
            }
            AfterhourLocation loc = AfterhourLocation.Get(locationId);
            if (loc == null)
            {
                return Fail(action, "Unknown afterhour location: " + locationId);
            }
            if (!loc.IsDiscovered() || !loc.IsAvailable() || loc.IsClosedByEvent())
            {
                return Fail(action, "Location is not available: " + locationId);
            }
            if (TransitUI.IsOpen)
            {
                TransitUI.Select(loc);
                return Ok(action, "Selected transit location " + locationId, new JObject { ["locationId"] = locationId });
            }
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            MapUIManager.Instance.Travel(loc);
            return Ok(action, "Traveling to " + locationId, new JObject { ["locationId"] = locationId });
        }

        private static JObject DoMapReturn(string action, JObject p)
        {
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            bool immediate = GetBoolParam(p, "immediate", false);
            if (immediate)
            {
                MapUIManager.Instance.ReturnNow();
            }
            else
            {
                MapUIManager.Instance.Return();
            }
            return Ok(action, "Returned from afterhour location");
        }

        private static JObject DoAfterhourScavenge(string action)
        {
            if (!ScavHelper.CanScavenge())
            {
                return Fail(action, "Cannot scavenge right now");
            }
            if (MapUIManager.Instance != null)
            {
                MapUIManager.Instance.ScavengeButtonClick();
            }
            else
            {
                ScavHelper.ScavengeDumpingGrounds();
            }
            return Ok(action, "Executed scavenge");
        }

        private static JObject DoAfterhourLeavePanel(string action, JObject p)
        {
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            string panel = GetStringParam(p, "panel", "all").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(panel)) panel = "all";
            if (panel == "commissary" || panel == "all")
            {
                if (MapUIManager.Instance.UICommissaryPanel != null && MapUIManager.Instance.UICommissaryPanel.activeInHierarchy)
                {
                    MapUIManager.Instance.LeaveCommissary();
                }
            }
            if (panel == "upgrade" || panel == "all")
            {
                if (MapUIManager.Instance.UIUpgradeMerchantPanel != null && MapUIManager.Instance.UIUpgradeMerchantPanel.activeInHierarchy)
                {
                    MapUIManager.Instance.LeaveUpgradeMerchant();
                }
            }
            if (panel == "scavenging" || panel == "all")
            {
                if (MapUIManager.Instance.UIScavengingPanel != null && MapUIManager.Instance.UIScavengingPanel.activeInHierarchy)
                {
                    MapUIManager.Instance.LeaveScavenging();
                }
            }
            return Ok(action, "Left afterhour panel: " + panel);
        }

        private static JObject DoAfterhourCommissaryTrade(string action)
        {
            if (MapUIManager.Instance == null)
            {
                return Fail(action, "MapUIManager not available");
            }
            MapUIManager.Instance.CommissaryTradeButton();
            return Ok(action, "Opened afterhour commissary trade");
        }

        // ==================== Machines & Crafting ====================

        private static JObject DoMachineToggle(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            int uid = GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Machine item not found: " + uid);
            }
            if (!item.CanToggleSlotItem())
            {
                return Fail(action, "Item cannot be toggled: " + uid);
            }
            item.ToggleSlotItem();
            return Ok(action, "Toggled machine " + uid, new JObject
            {
                ["uniqueId"] = uid,
                ["isToggleOn"] = MachineryHelper.IsMachineryToggleOn(item)
            });
        }

        private static JObject DoMachineActivate(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            int uid = GetIntParam(p, "uniqueId", 0);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (item == null)
            {
                return Fail(action, "Machine item not found: " + uid);
            }
            if (!item.CanActivateSlotItem())
            {
                return Fail(action, "Item cannot be activated: " + uid);
            }
            item.ActivateSlotItem();
            return Ok(action, "Activated machine " + uid, new JObject { ["uniqueId"] = uid });
        }

        private static JObject DoMachinePressButton(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !HasParam(p, "uniqueId"))
            {
                return Fail(action, "EmporiumEntry unavailable or missing 'uniqueId'");
            }
            int uid = GetIntParam(p, "uniqueId", 0);
            GameItem machine = EmporiumEntry.Instance.FindItemByUniqueID(uid);
            if (machine == null)
            {
                return Fail(action, "Machine not found: " + uid);
            }

            List<ExtendedStateReader.MachineButtonInfo> buttons = ExtendedStateReader.CollectMachineButtons(machine);
            if (buttons.Count == 0)
            {
                return Fail(action, "Machine has no buttons: " + uid);
            }

            ExtendedStateReader.MachineButtonInfo target = null;
            if (HasParam(p, "buttonIndex"))
            {
                int idx = GetIntParam(p, "buttonIndex", -1);
                if (idx >= 0 && idx < buttons.Count)
                {
                    target = buttons[idx];
                }
            }
            else if (HasParam(p, "role"))
            {
                string role = GetStringParam(p, "role", string.Empty);
                for (int i = 0; i < buttons.Count; i++)
                {
                    if (string.Equals(buttons[i].Role, role, StringComparison.OrdinalIgnoreCase)
                        && !buttons[i].Hidden && !buttons[i].Disabled)
                    {
                        target = buttons[i];
                        break;
                    }
                }
            }

            if (target == null)
            {
                return Fail(action, "Target machine button not found");
            }
            if (target.Hidden || target.Disabled)
            {
                return Fail(action, "Machine button is hidden or disabled");
            }

            if (target.MachButton != null)
            {
                target.MachButton.Select();
            }
            else if (target.PlainButton != null)
            {
                target.PlainButton.Select();
            }
            return Ok(action, "Pressed machine button", new JObject
            {
                ["uniqueId"] = uid,
                ["label"] = target.Label,
                ["role"] = target.Role
            });
        }

        private static JObject DoMachineMoveToSlot(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !HasParam(p, "machineId") || !HasParam(p, "itemId"))
            {
                return Fail(action, "Missing 'machineId' or 'itemId'");
            }
            int machineId = GetIntParam(p, "machineId", 0);
            int itemId = GetIntParam(p, "itemId", 0);

            GameItem machine = EmporiumEntry.Instance.FindItemByUniqueID(machineId);
            GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(itemId);
            if (machine == null || item == null)
            {
                return Fail(action, "Machine or item not found");
            }

            List<ExtendedStateReader.MachineSlotInfo> slots = ExtendedStateReader.CollectMachineSlots(machine);
            GraphNodeStorage targetSlot = ResolveMachineSlot(slots, p, "input");
            if (targetSlot == null)
            {
                return Fail(action, "Target machine slot not found");
            }

            GameInventory prevInv = item.parentInventory;
            int amount = GetIntParam(p, "amount", -1);
            if (!NestedContainerHelper.SafeMoveWithRollback(prevInv, targetSlot, item, amount, out int moved, out int remaining))
            {
                return Fail(action, "Machine slot could not accept item " + itemId + "; rolled back to previous container");
            }
            return Ok(action, "Moved item into machine slot", new JObject
            {
                ["machineId"] = machineId,
                ["itemId"] = itemId,
                ["moved"] = moved,
                ["remaining"] = remaining
            });
        }

        private static JObject DoMachineTakeFromSlot(string action, JObject p)
        {
            if (EmporiumEntry.Instance == null || !HasParam(p, "machineId"))
            {
                return Fail(action, "Missing 'machineId'");
            }
            int machineId = GetIntParam(p, "machineId", 0);
            string targetContainerName = GetStringParam(p, "target", "storage");

            GameItem machine = EmporiumEntry.Instance.FindItemByUniqueID(machineId);
            if (machine == null)
            {
                return Fail(action, "Machine not found: " + machineId);
            }
            GameGridInventory dest = GameStateReader.ResolveContainer(EmporiumEntry.Instance, targetContainerName);
            if (dest == null)
            {
                return Fail(action, "Unknown target container: " + targetContainerName);
            }

            List<ExtendedStateReader.MachineSlotInfo> slots = ExtendedStateReader.CollectMachineSlots(machine);
            GraphNodeStorage slotStorage = ResolveMachineSlot(slots, p, "output");
            GameInventory slotInv = slotStorage as GameInventory;
            if (slotInv == null || slotInv.childItems == null)
            {
                return Fail(action, "Machine slot inventory not found");
            }

            int? specificItemId = HasParam(p, "itemId") ? (int?)GetIntParam(p, "itemId", 0) : null;
            var toMove = new List<GameItem>();
            for (int i = 0; i < slotInv.childItems.Count; i++)
            {
                GameItem child = slotInv.childItems[i];
                if (child == null) continue;
                if (specificItemId == null || child.uniqueId == specificItemId.Value)
                {
                    toMove.Add(child);
                }
            }

            int movedCount = 0;
            int rolledBackCount = 0;
            for (int i = 0; i < toMove.Count; i++)
            {
                GameItem child = toMove[i];
                if (NestedContainerHelper.SafeMoveWithRollback(slotInv, dest, child, -1, out int _, out int _))
                {
                    movedCount++;
                }
                else
                {
                    rolledBackCount++;
                }
            }

            if (movedCount == 0 && rolledBackCount > 0)
            {
                return Fail(action, "Target container '" + targetContainerName + "' could not accept items from machine slot; rolled back");
            }

            return Ok(action, "Took items from machine slot", new JObject
            {
                ["machineId"] = machineId,
                ["target"] = targetContainerName,
                ["movedItems"] = movedCount,
                ["rolledBackItems"] = rolledBackCount
            });
        }

        private static JObject DoMachineCraft(string action, JObject p)
        {
            return Fail(action, "Legacy CraftingRecipeManager is unused in Probably Stolen. Use chem_finisher_craft (for ChemFinisher), machine_press_button, or item_target_item instead.");
        }

        private static GraphNodeStorage ResolveMachineSlot(List<ExtendedStateReader.MachineSlotInfo> slots, JObject p, string defaultRole)
        {
            if (slots == null || slots.Count == 0)
            {
                return null;
            }
            if (HasParam(p, "slotIndex"))
            {
                return GetSlotAt(slots, GetIntParam(p, "slotIndex", 0));
            }
            string role = GetStringParam(p, "role", defaultRole);
            return ExtendedStateReader.FindSlotByRole(slots, role);
        }

        private static GraphNodeStorage GetSlotAt(List<ExtendedStateReader.MachineSlotInfo> slots, int idx)
        {
            if (slots != null && idx >= 0 && idx < slots.Count)
            {
                return slots[idx].Storage;
            }
            return null;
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
                ["action"] = action,
                ["error"] = error
            };
            return res;
        }
    }
}

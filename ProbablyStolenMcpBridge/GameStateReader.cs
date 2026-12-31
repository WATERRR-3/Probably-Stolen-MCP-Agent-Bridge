using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProbablyStolenMcpBridge
{
    public static class GameStateReader
    {
        private static readonly string[] WeekdayNames =
        {
            "Sunday",
            "Monday",
            "Tuesday",
            "Wednesday",
            "Thursday",
            "Friday",
            "Saturday"
        };

        public static T Safe<T>(Func<T> getter, T fallback = default(T))
        {
            if (getter == null)
            {
                return fallback;
            }
            try
            {
                return getter();
            }
            catch
            {
                return fallback;
            }
        }

        public static JObject BuildSnapshot(Dictionary<string, string> query)
        {
            bool compact = GetBoolQuery(query, "compact", false);
            bool includeInventories = GetBoolQuery(query, "inventories", true);
            bool includeDialogue = GetBoolQuery(query, "dialogue", true);
            bool includeExtended = GetBoolQuery(query, "extended", true);
            bool includeAppraisalTruth = GetBoolQuery(query, "includeAppraisalTruth", false);
            bool includeDescriptions = GetBoolQuery(query, "includeDescriptions", false);
            string containerFilter = GetStringQuery(query, "container", "all").ToLowerInvariant();
            HashSet<string> sections = ParseSections(GetStringQuery(query, "sections", "all"));

            bool Want(string name)
            {
                return sections == null || sections.Contains(name);
            }

            bool hasMainMenu = MainMenuUIController.Instance != null;
            bool hasStore = Safe(() => PlayerStore.HasInstance && PlayerStore.Instance != null, false);
            bool hasEmporium = EmporiumEntry.Instance != null;

            string scene = "other";
            if (hasMainMenu && !hasStore)
            {
                scene = "main_menu";
            }
            else if (hasStore && hasEmporium)
            {
                scene = "store";
            }

            var root = new JObject
            {
                ["ok"] = true,
                ["scene"] = scene,
                ["timeScale"] = Time.timeScale,
                ["gameVersion"] = PlayerStore.GAME_VERSION,
                ["compact"] = compact
            };

            var activeModals = new JArray();
            var modals = new JObject();
            var sectionErrors = new JObject();

            if (scene == "main_menu")
            {
                try
                {
                    MainMenuUIController menu = MainMenuUIController.Instance;
                    bool hasSave = Safe(() => menu.IsPreviousSaveExist(), false);
                    bool modPanelOpen = menu.modPanel != null && menu.modPanel.activeInHierarchy;
                    root["mainMenu"] = new JObject
                    {
                        ["hasPreviousSave"] = hasSave,
                        ["modPanelOpen"] = modPanelOpen,
                        ["newGamePanelOpen"] = menu.newGamePanel != null && menu.newGamePanel.activeInHierarchy
                    };
                    if (modPanelOpen)
                    {
                        activeModals.Add("mod_panel");
                    }
                    var menuActions = new JArray();
                    if (hasSave)
                    {
                        menuActions.Add("continue_game");
                    }
                    menuActions.Add("new_game");
                    root["availableActions"] = menuActions;
                }
                catch (Exception ex)
                {
                    sectionErrors["mainMenu"] = FormatError(ex);
                    root["availableActions"] = new JArray();
                }

                root["activeModals"] = activeModals;
                root["modals"] = modals;
                if (sectionErrors.Count > 0)
                {
                    root["sectionErrors"] = sectionErrors;
                }
                return root;
            }

            if (!hasStore)
            {
                root["activeModals"] = activeModals;
                root["modals"] = modals;
                root["availableActions"] = new JArray();
                return root;
            }

            PlayerStore ps = PlayerStore.Instance;

            if (Want("core"))
            {
                try
                {
                    root["store"] = ReadStore(ps, compact);
                }
                catch (Exception ex)
                {
                    sectionErrors["store"] = FormatError(ex);
                }
            }

            if (Want("modals") || Want("core"))
            {
                try
                {
                    ExtendedStateReader.CollectModals(ps, activeModals, modals, compact);
                }
                catch (Exception ex)
                {
                    sectionErrors["modals"] = FormatError(ex);
                }
                root["activeModals"] = activeModals;
                root["modals"] = modals;
            }

            HashSet<int> ownedIds = new HashSet<int>();
            if (hasEmporium && includeInventories && (Want("inventory") || Want("core")))
            {
                try
                {
                    List<GameItem> owned = EmporiumEntry.Instance.GetAllOwnedItems(false, false);
                    if (owned != null)
                    {
                        for (int i = 0; i < owned.Count; i++)
                        {
                            if (owned[i] != null)
                            {
                                ownedIds.Add(owned[i].uniqueId);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    sectionErrors["ownedIds"] = FormatError(ex);
                }

                try
                {
                    root["inventories"] = ReadInventories(EmporiumEntry.Instance, ownedIds, containerFilter, compact, includeDescriptions);
                }
                catch (Exception ex)
                {
                    sectionErrors["inventories"] = FormatError(ex);
                }
            }

            StoreClient activeClient = null;
            try
            {
                if (ps.currentClientInstance != null)
                {
                    activeClient = ps.currentClientInstance.GetClientBlueprint();
                }

                if (Want("client") || Want("trade") || Want("core"))
                {
                    root["client"] = activeClient != null ? ReadClient(activeClient) : (JToken)JValue.CreateNull();
                }
            }
            catch (Exception ex)
            {
                sectionErrors["client"] = FormatError(ex);
                root["client"] = JValue.CreateNull();
            }

            if ((Want("trade") || Want("client") || Want("core")) && NegociationUIManager.Instance != null)
            {
                try
                {
                    JObject negoObj = ReadNegotiation(NegociationUIManager.Instance, EmporiumEntry.Instance, activeClient);
                    bool hasOffers = negoObj["counterItemOffers"] is JArray offersArr && offersArr.Count > 0;
                    if (!compact || Safe(() => NegociationUIManager.Instance.IsOpen, false) || hasOffers)
                    {
                        root["negotiation"] = negoObj;
                    }
                }
                catch (Exception ex)
                {
                    sectionErrors["negotiation"] = FormatError(ex);
                }
            }

            if ((Want("trade") || Want("client") || Want("core")) && BargainUIManager.Instance != null)
            {
                try
                {
                    if (!compact || Safe(() => BargainUIManager.Instance.IsOpen, false))
                    {
                        root["bargain"] = ReadBargain(BargainUIManager.Instance, ps);
                    }
                }
                catch (Exception ex)
                {
                    sectionErrors["bargain"] = FormatError(ex);
                }
            }

            if (includeDialogue && (Want("dialogue") || Want("core")) && DialogUIManager.Instance != null)
            {
                try
                {
                    JObject dlgObj = ReadDialogue(DialogUIManager.Instance);
                    bool dlgActive = dlgObj.Value<bool>("isActive");
                    if (!compact || dlgActive)
                    {
                        root["dialogue"] = dlgObj;
                    }
                }
                catch (Exception ex)
                {
                    sectionErrors["dialogue"] = FormatError(ex);
                }
            }

            if (includeExtended)
            {
                if (Want("inspection") || Want("trade"))
                    ReadExtendedSection(root, sectionErrors, "inspection", () => ExtendedStateReader.ReadInspection(EmporiumEntry.Instance, compact, includeAppraisalTruth));
                if (Want("appraisal") || Want("inspection") || Want("economy"))
                    ReadExtendedSection(root, sectionErrors, "appraisal", () => ExtendedStateReader.ReadAppraisal(ps, compact));
                if (Want("security") || Want("client"))
                    ReadExtendedSection(root, sectionErrors, "security", () => ExtendedStateReader.ReadSecurity(ps, activeClient, compact));
                if (Want("economy") || Want("commissary"))
                    ReadExtendedSection(root, sectionErrors, "commissary", () => ExtendedStateReader.ReadCommissary(ps, compact));
                if (Want("economy") || Want("loan"))
                    ReadExtendedSection(root, sectionErrors, "loan", () => ExtendedStateReader.ReadLoan(ps, compact));
                if (Want("economy") || Want("exchange"))
                    ReadExtendedSection(root, sectionErrors, "exchange", () => ExtendedStateReader.ReadExchange(ps, compact));
                if (Want("phone") || Want("dialogue"))
                    ReadExtendedSection(root, sectionErrors, "phone", () => ExtendedStateReader.ReadPhone(ps, compact));
                if (Want("afterhour"))
                    ReadExtendedSection(root, sectionErrors, "afterhour", () => ExtendedStateReader.ReadAfterhour(ps, compact));
                if (Want("machines"))
                    ReadExtendedSection(root, sectionErrors, "machines", () => ExtendedStateReader.ReadMachines(EmporiumEntry.Instance, compact));
                if (Want("world"))
                    ReadExtendedSection(root, sectionErrors, "world", () => WorldAndCatalogReader.ReadWorld(ps, compact));
                if (Want("requests") || Want("economy"))
                    ReadExtendedSection(root, sectionErrors, "requests", () => WorldAndCatalogReader.ReadRequests(ps, compact));
                if (Want("wild") || Want("economy"))
                    ReadExtendedSection(root, sectionErrors, "wildNetwork", () => WorldAndCatalogReader.ReadWildNetwork(ps, compact, includeDescriptions));
                if (Want("vending") || Want("economy"))
                    ReadExtendedSection(root, sectionErrors, "vending", () => WorldAndCatalogReader.ReadVending(EmporiumEntry.Instance, compact));
                if (Want("expedition") || Want("afterhour"))
                    ReadExtendedSection(root, sectionErrors, "expedition", () => WorldAndCatalogReader.ReadExpedition(ps, compact));
                if (Want("opportunities"))
                    ReadExtendedSection(root, sectionErrors, "opportunities", () => WorldAndCatalogReader.ReadOpportunities(ps, EmporiumEntry.Instance));
            }

            try
            {
                root["availableActions"] = BuildAvailableActions(ps, EmporiumEntry.Instance, activeClient, activeModals);
            }
            catch (Exception ex)
            {
                sectionErrors["availableActions"] = FormatError(ex);
                root["availableActions"] = new JArray();
            }

            if (sectionErrors.Count > 0)
            {
                root["sectionErrors"] = sectionErrors;
            }

            return root;
        }

        private static HashSet<string> ParseSections(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || string.Equals(raw.Trim(), "all", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (!string.IsNullOrEmpty(p))
                {
                    set.Add(p);
                }
            }
            return set.Count > 0 ? set : null;
        }

        private static void ReadExtendedSection(JObject root, JObject sectionErrors, string key, Func<JObject> reader)
        {
            try
            {
                JObject val = reader();
                if (val != null)
                {
                    root[key] = val;
                }
            }
            catch (Exception ex)
            {
                sectionErrors[key] = FormatError(ex);
            }
        }

        private static string FormatError(Exception ex)
        {
            if (ex == null) return "Unknown error";
            return ex.GetType().Name + ": " + ex.Message;
        }

        public static GameGridInventory ResolveContainer(EmporiumEntry emporium, string name)
        {
            if (emporium == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            switch (name.ToLowerInvariant())
            {
                case "storage":
                    return emporium.invElement;
                case "showcase":
                    return emporium.showcaseElement;
                case "front_counter":
                    return emporium.frontInvinvElement;
                case "back_counter":
                    return emporium.backInvinvElement;
                case "back_counter_extra":
                    return emporium.backInvinvElementCounter;
                case "hidden":
                    return emporium.hiddenElement;
                case "trashcan":
                    return emporium.trashcanInvElement;
                case "afterhour":
                    return emporium.afterhourInventory;
                default:
                    return null;
            }
        }

        public static JArray ReadServices(PlayerStore ps)
        {
            var services = new JArray();
            if (ps == null || ps.storeService == null)
            {
                return services;
            }
            for (int i = 0; i < ps.storeService.Count; i++)
            {
                StoreService s = ps.storeService[i];
                if (s == null) continue;
                services.Add(new JObject
                {
                    ["id"] = s.id,
                    ["name"] = s.displayName,
                    ["cost"] = s.cost,
                    ["unlocked"] = s.unlocked,
                    ["introduced"] = s.introduced,
                    ["isUsing"] = s.isUsing,
                    ["isMandatory"] = s.isMandatory,
                    ["onCooldown"] = Safe(() => s.IsOnCooldown(), false),
                    ["currentCooldown"] = s.currentCooldown,
                    ["totalCooldown"] = s.totalCooldown
                });
            }
            return services;
        }

        public static int EstimateBurglaryChance(PlayerStore ps)
        {
            StoreService ins = Safe(() => StoreService.GetInsuranceService(), null);
            if (ins == null || !ins.unlocked || ins.isUsing)
            {
                return 0;
            }
            StoreService cartel = Safe(() => StoreService.GetCartelProtectionService(), null);
            if (cartel != null && Safe(() => cartel.IsActive(), false))
            {
                return 0;
            }
            if (Safe(() => StartingPerk.IsAlert(), false) || Safe(() => StoreReputation.IsPerkUnlocked("SEC_VIP"), false))
            {
                return 0;
            }
            int chance = 33;
            if (Safe(() => StoreReputation.IsPerkUnlocked("LLTARGET"), false)) chance += 33;
            if (Safe(() => StoreReputation.IsPerkUnlocked("SEC_PROTECTION"), false)) chance -= 16;
            chance += ps.dayWithoutInsurance * 5;
            return Mathf.Clamp(chance, 0, 100);
        }

        private static JArray BuildAvailableActions(
            PlayerStore ps,
            EmporiumEntry emporium,
            StoreClient activeClient,
            JArray activeModals)
        {
            var actions = new JArray();
            var seen = new HashSet<string>();

            void Add(string name)
            {
                if (seen.Add(name))
                {
                    actions.Add(name);
                }
            }

            HashSet<string> modalSet = new HashSet<string>();
            for (int i = 0; i < activeModals.Count; i++)
            {
                modalSet.Add(activeModals[i].Value<string>());
            }

            if (modalSet.Contains("game_over"))
            {
                if (GameOverUIManager.Instance != null
                    && GameOverUIManager.Instance.continuePlayButton != null
                    && GameOverUIManager.Instance.continuePlayButton.activeInHierarchy)
                {
                    Add("game_over_continue");
                }
                Add("game_over_main_menu");
                return actions;
            }

            if (modalSet.Contains("run_summary")) Add("close_run_summary");
            if (modalSet.Contains("escape_menu")) Add("close_escape_menu");
            if (modalSet.Contains("game_options")) Add("dismiss_modal");
            if (modalSet.Contains("tutorial")) Add("dismiss_tutorials");
            if (modalSet.Contains("news")) Add("close_news");
            if (modalSet.Contains("generic_confirm")) Add("generic_confirm");
            if (modalSet.Contains("confirm_panel")) { Add("confirm_yes"); Add("confirm_no"); }
            if (modalSet.Contains("close_shutter_confirm")) Add("confirm_close_shutter");
            if (modalSet.Contains("go_outside_confirm")) Add("go_outside");
            if (modalSet.Contains("response_window")) { Add("select_response_choice"); Add("close_response_window"); }

            if (modalSet.Contains("start_of_day"))
            {
                Add("start_day");
                return actions;
            }
            if (modalSet.Contains("end_of_day"))
            {
                Add("set_nightly_service");
                Add("end_day");
                return actions;
            }

            if (Safe(() => ExtendedStateReader.IsPhoneDialogueActive(), false))
            {
                DialoguePhoneUIManager pdlg = DialoguePhoneUIManager.Instance;
                if (Safe(() => pdlg != null && pdlg.IsChoice(), false))
                {
                    Add("select_phone_choice");
                    Add("select_choice");
                }
                else
                {
                    Add("advance_phone_dialogue");
                    Add("advance_dialogue");
                }
                Add("phone_hangup");
            }

            if (DialogUIManager.Instance != null
                && (DialogUIManager.Instance.isConversationActiveFlag > 0 || DialogUIManager.Instance.currentDialog != null))
            {
                if (Safe(() => DialogUIManager.Instance.IsChoice(), false))
                {
                    Add("select_choice");
                }
                else
                {
                    Add("advance_dialogue");
                }
            }

            if (modalSet.Contains("inspection"))
            {
                if (InspectionUIManager.Instance != null
                    && InspectionUIManager.Instance.appraisalPanel != null
                    && InspectionUIManager.Instance.appraisalPanel.activeInHierarchy)
                {
                    Add("submit_appraisal");
                }
                else if (!Safe(() => InspectionUIManager.IsConfrontLocked(), false))
                {
                    Add("confront_item");
                }
                Add("close_inspection");
            }
            if (modalSet.Contains("water_scanner")) Add("water_scanner_action");
            if (modalSet.Contains("chem_scanner")) Add("chem_scanner_action");
            if (modalSet.Contains("plant_analyser")) Add("close_plant_analyser");
            if (modalSet.Contains("chem_finisher")) { Add("chem_finisher_craft"); Add("chem_finisher_close"); }
            if (modalSet.Contains("labeler") || modalSet.Contains("labeler_blue")) { Add("labeler_repeat"); Add("labeler_close"); }
            if (modalSet.Contains("scratcher")) { Add("scratch_all"); Add("close_scratcher"); }
            if (modalSet.Contains("commissary"))
            {
                Add("commissary_buy");
                Add("commissary_redeem_stamps");
                Add("commissary_redeem_lottery");
                Add("close_commissary");
            }
            if (modalSet.Contains("exchange"))
            {
                Add("exchange_accept");
                Add("exchange_transfer_buffer");
                Add("close_exchange");
            }
            if (modalSet.Contains("phone"))
            {
                Add("phone_call");
                Add("close_phone");
            }
            if (modalSet.Contains("loan_panel")) Add("close_loan_panel");
            if (modalSet.Contains("wild_network")) { Add("buy_wild_upgrade"); Add("close_wild_network"); }
            if (modalSet.Contains("map") || modalSet.Contains("transit"))
            {
                Add("map_travel");
                Add("close_map");
            }

            if (MapUIManager.Instance != null && Safe(() => MapUIManager.Instance.IsOutside, false))
            {
                if (Safe(() => ScavHelper.CanScavenge(), false)) Add("afterhour_scavenge");
                if (MapUIManager.Instance.UICommissaryPanel != null && MapUIManager.Instance.UICommissaryPanel.activeInHierarchy)
                {
                    Add("afterhour_commissary_trade");
                    Add("afterhour_leave_panel");
                }
                if (MapUIManager.Instance.UIUpgradeMerchantPanel != null && MapUIManager.Instance.UIUpgradeMerchantPanel.activeInHierarchy)
                {
                    Add("afterhour_leave_panel");
                }
                if (MapUIManager.Instance.UIScavengingPanel != null && MapUIManager.Instance.UIScavengingPanel.activeInHierarchy)
                {
                    Add("afterhour_leave_panel");
                }
                Add("map_return");
            }

            bool isClientPresent = Safe(() => ps.IsClientPresent(), false);

            if (ps.storeState == PlayerStore.StoreState.MORNING)
            {
                Add("open_shutter");
                Add("move_item");
                Add("move_to_nested");
                Add("take_from_nested");
                Add("sort_inventory");
                Add("buy_wild_upgrade");
                Add("set_nightly_service");
                if (ps.storeRequests != null && ps.storeRequests.Count > 0) Add("fill_request");
                if (Safe(() => ps.CanBeOfferedMortgage(), false) || ps.isPayingMortgage || Safe(() => ps.CanBuyOutStore(), false))
                {
                    Add("mortgage_action");
                }
                Add("open_phone");
            }
            else if (ps.storeState == PlayerStore.StoreState.OPEN)
            {
                if (Safe(() => ps.CanNextClient(), false) && !isClientPresent)
                {
                    Add("call_next_client");
                }
                if (isClientPresent && activeClient != null)
                {
                    if (activeClient.isAug && ps.isShootingUnlocked)
                    {
                        Add("enter_shooting_mode");
                        Add("shoot_client");
                    }
                    else if (!ps.isClientBeingArrested
                        && !ps.isHandlingShootout
                        && StoreSecButton.Instance != null
                        && Safe(() => StoreSecButton.Instance.IsClientArrestable(), false)
                        && Safe(() => activeClient.CanReport(), false)
                        && (Safe(() => activeClient.IsWanted(), false)
                            || Safe(() => activeClient.IsSellingContraband(), false)
                            || Safe(() => activeClient.IsSellingStolen(), false)))
                    {
                        Add("report_client");
                    }

                    if (NegociationUIManager.Instance != null && Safe(() => NegociationUIManager.Instance.IsOpen, false))
                    {
                        if (Safe(() => activeClient.IsClientSelling(), false))
                        {
                            Add("select_item");
                            Add("buy_item");
                            Add("buy_all");
                            Add("inspect_item");
                            Add("weigh_item");
                            if (activeClient.isOfferWholesale) Add("wholesale");
                        }
                        if (Safe(() => activeClient.IsClientBuying(), false))
                        {
                            Add("move_item");
                            Add("select_item");
                            Add("sell_item");
                            Add("sell_all");
                            Add("accept_offer");
                        }
                        Add("take_reward");
                        if (Safe(() => StockPageHelper.GetPageCount(activeClient), 0) > 1)
                        {
                            Add("stock_next");
                            Add("stock_prev");
                        }
                    }

                    if (activeClient.barterOffer != null && Safe(() => activeClient.barterOffer.UseOfferSets(), false))
                    {
                        Add("barter_switch_page");
                    }

                    if (BargainUIManager.Instance != null && Safe(() => BargainUIManager.Instance.IsOpen, false))
                    {
                        Add("bargain");
                    }

                    if (Safe(() => ps.currentClientInstance != null && ps.CanDismissCurrentClient(), false))
                    {
                        Add("dismiss_client");
                    }
                }
                Add("transfer_owned_to_storage");
                if (Safe(() => ps.CanEndDay(), true))
                {
                    Add("close_shutter");
                }
            }
            else if (ps.storeState == PlayerStore.StoreState.CLOSED)
            {
                Add("set_nightly_service");
                Add("buy_wild_upgrade");
                Add("sleep");
                if (ps.visitLeftTonight > 0 && ps.isAfterhoursIntroduced)
                {
                    Add("open_map");
                    Add("go_outside");
                }
                if (ps.exchangeManager != null && ps.exchangeManager.isExchangeUnlocked)
                {
                    Add("open_exchange");
                }
                if (ps.storeRequests != null && ps.storeRequests.Count > 0) Add("fill_request");
                Add("transfer_owned_to_storage");
                Add("move_item");
                Add("move_to_nested");
                Add("take_from_nested");
                Add("sort_inventory");
            }

            if (StoreUIManager.Instance != null && StoreUIManager.Instance.isShootingMode && Safe(() => StoreUIManager.Instance.CanShoot(), false))
            {
                Add("shoot_client");
                Add("exit_shooting_mode");
            }

            return actions;
        }

        private static JObject ReadStore(PlayerStore ps, bool compact)
        {
            int day = StoreStation.Instance != null
                ? Safe(() => StoreStation.GetDayCounter(), StoreStation.Instance.dayCounter)
                : 0;
            int weekday = day >= 0 ? (day % 7) : 0;
            string weekdayName = WeekdayNames[weekday];

            var dateObj = new JObject
            {
                ["day"] = day,
                ["weekday"] = weekday,
                ["weekdayName"] = weekdayName
            };

            ConfirmPanelUIManager confirm = StoreUIManager.Instance != null
                ? StoreUIManager.Instance.confirmPanelUIManager
                : null;

            var uiStates = new JObject
            {
                ["startOfDayOpen"] = StartOfDayUIManager.Instance != null
                    && StartOfDayUIManager.Instance.UIPanel != null
                    && StartOfDayUIManager.Instance.UIPanel.activeInHierarchy,
                ["endOfDayOpen"] = EndOfDayUIManager.Instance != null
                    && EndOfDayUIManager.Instance.UI != null
                    && EndOfDayUIManager.Instance.UI.activeInHierarchy,
                ["confirmPanelOpen"] = confirm != null
                    && confirm.panel != null
                    && confirm.panel.activeInHierarchy,
                ["confirmText"] = confirm != null && confirm.bodyTMP != null
                    ? confirm.bodyTMP.text
                    : null,
                ["negotiationOpen"] = Safe(() => NegociationUIManager.Instance != null && NegociationUIManager.Instance.IsOpen, false),
                ["bargainOpen"] = Safe(() => BargainUIManager.Instance != null && BargainUIManager.Instance.IsOpen, false)
            };

            var reps = new JArray();
            if (ps.storeReputations != null)
            {
                for (int i = 0; i < ps.storeReputations.Count; i++)
                {
                    StoreReputation rep = ps.storeReputations[i];
                    if (rep == null)
                    {
                        continue;
                    }
                    int repVal = Safe(() => rep.GetReputation(), 0);
                    double repExact = Safe(() => rep.GetReputationExact(), 0.0);
                    string status = Safe(() => StoreReputation.GetReputationStatus(repVal), "neutral");

                    var unlockedPerks = new JArray();
                    JObject nextPosPerk = null;
                    int nextPosThresh = int.MaxValue;
                    if (rep.perks != null)
                    {
                        for (int pIdx = 0; pIdx < rep.perks.Count; pIdx++)
                        {
                            StoreReputationPerk pk = rep.perks[pIdx];
                            if (pk == null) continue;
                            if (pk.isUnlocked)
                            {
                                unlockedPerks.Add(pk.perkId);
                            }
                            else if (pk.perkThreshold > 0 && pk.perkThreshold < nextPosThresh)
                            {
                                nextPosThresh = pk.perkThreshold;
                                nextPosPerk = new JObject
                                {
                                    ["perkId"] = pk.perkId,
                                    ["threshold"] = pk.perkThreshold
                                };
                            }
                        }
                    }

                    var repObj = new JObject
                    {
                        ["factionId"] = rep.factionId,
                        ["factionDisplay"] = rep.factionDisplay,
                        ["reputation"] = repVal,
                        ["reputationExact"] = Math.Round(repExact, 2),
                        ["status"] = status,
                        ["unlockedPerks"] = unlockedPerks
                    };
                    if (!compact && nextPosPerk != null)
                    {
                        repObj["nextPositivePerk"] = nextPosPerk;
                    }
                    reps.Add(repObj);
                }
            }

            JArray services = ReadServices(ps);
            int totalActiveServiceCost = 0;
            if (ps.storeService != null)
            {
                for (int i = 0; i < ps.storeService.Count; i++)
                {
                    StoreService s = ps.storeService[i];
                    if (s != null && s.unlocked && s.isUsing)
                    {
                        totalActiveServiceCost += s.cost;
                    }
                }
            }

            var showcasePredictions = new JArray();
            List<(string, int, string)> predList = Safe(() => ShowcaseHelper.GetDisplayCasePrediction(), null);
            if (predList != null)
            {
                for (int i = 0; i < predList.Count; i++)
                {
                    var pred = predList[i];
                    showcasePredictions.Add(new JObject
                    {
                        ["clientId"] = pred.Item1,
                        ["chance"] = pred.Item2,
                        ["label"] = pred.Item3
                    });
                }
            }

            int remainingClients = ps.storeClientManager != null && ps.storeClientManager.clientStack != null
                ? ps.storeClientManager.clientStack.Count
                : 0;

            return new JObject
            {
                ["day"] = day,
                ["weekday"] = weekday,
                ["weekdayName"] = weekdayName,
                ["date"] = dateObj,
                ["storeState"] = ps.storeState.ToString(),
                ["cash"] = ps.playerCash,
                ["wildFavor"] = ps.wildFavor,
                ["rentValue"] = Safe(() => ps.GetRentValue(), 0),
                ["temporaryRent"] = ps.temporaryRent,
                ["dayUntilRent"] = Safe(() => ps.GetRentDayCounter(), 0),
                ["canPayRent"] = Safe(() => ps.CanPayRent(), false),
                ["hasBusinessPermit"] = ps.hasBusinessPermit,
                ["businessPermitPrice"] = Safe(() => PlayerStore.GetBusinessPermitPrice(), 0),
                ["loanValue"] = ps.loanValue,
                ["dayUntilLoan"] = Safe(() => ps.GetLoanDayCounter(), 0),
                ["isPowerOn"] = ps.isPowerOn,
                ["isPropertyPaid"] = Safe(() => ps.IsPropertyPaid, false),
                ["attractiveness"] = new JObject
                {
                    ["current"] = Safe(() => ps.GetCurrentStoreAttractiveness(), ps.baseStoreAttractiveness),
                    ["base"] = ps.baseStoreAttractiveness,
                    ["trashPenalty"] = Safe(() => ps.GetTrashAttPenalty(), 0),
                    ["projectorBonus"] = ps.projectorAttractivenessBonus,
                    ["tier"] = Safe(() => StoreClientManager.GetAttractivenessTier(), 0),
                    ["normalCustomerCount"] = ps.storeClientManager != null ? Safe(() => ps.storeClientManager.GetNormalCustomerCount(), 0) : 0,
                    ["showcaseVisitorCount"] = Safe(() => ps.GetShowcaseTypeVisitorCount(), 1)
                },
                ["garbageLevel"] = ps.garbageLevel,
                ["isVandalized"] = ps.isVandalized,
                ["dayWithoutInsurance"] = ps.dayWithoutInsurance,
                ["estimatedBurglaryChance"] = EstimateBurglaryChance(ps),
                ["isStationOnLockdown"] = StoreStation.Instance != null && Safe(() => StoreStation.Instance.IsStationOnLockdown(), false),
                ["remainingClientsToday"] = remainingClients,
                ["nightLogsCount"] = ps.nightLogs != null ? ps.nightLogs.Count : 0,
                ["inventoryHash"] = ComputeInventoryHash(EmporiumEntry.Instance),
                ["canStartDay"] = Safe(() => ps.CanStartDay(), false),
                ["canEndDay"] = Safe(() => ps.CanEndDay(), true),
                ["canNextClient"] = Safe(() => ps.CanNextClient(), false),
                ["isClientPresent"] = Safe(() => ps.IsClientPresent(), false),
                ["canDismissClient"] = Safe(() => ps.currentClientInstance != null && ps.CanDismissCurrentClient(), false),
                ["showcase"] = new JObject
                {
                    ["hasMerchandise"] = Safe(() => ShowcaseHelper.HasMerchandise(), false),
                    ["seriousContraband"] = Safe(() => ShowcaseHelper.IsShowCaseContainSeriousContraband(), false),
                    ["seriousStolen"] = Safe(() => ShowcaseHelper.IsShowCaseContainSeriousStolen(), false),
                    ["predictions"] = showcasePredictions,
                    ["blackLampSummary"] = ReadBlackLampSummary()
                },
                ["services"] = services,
                ["servicesTotalActiveCost"] = totalActiveServiceCost,
                ["canAffordActiveServices"] = totalActiveServiceCost <= 0 || ps.playerCash >= totalActiveServiceCost,
                ["uiStates"] = uiStates,
                ["reputations"] = reps
            };
        }

        public static JArray ReadBlackLampSummary()
        {
            var arr = new JArray();
            string[] targets = Safe(() => BlackLampHelper.TARGETS, null);
            if (targets == null)
            {
                targets = new[] { "foodThief", "pettyThief", "thief" };
            }
            for (int i = 0; i < targets.Length; i++)
            {
                string t = targets[i];
                if (string.IsNullOrEmpty(t)) continue;
                arr.Add(new JObject
                {
                    ["target"] = t,
                    ["baseChance"] = Safe(() => BlackLampHelper.GetBaseChance(t), 0),
                    ["lampCount"] = Safe(() => BlackLampHelper.GetLampCountForTarget(t), 0),
                    ["chance"] = Safe(() => BlackLampHelper.GetChanceForTarget(t), 0)
                });
            }
            return arr;
        }

        private static string ComputeInventoryHash(EmporiumEntry emporium)
        {
            if (emporium == null) return "00000000";
            uint hash = 2166136261u;
            string[] names =
            {
                "storage",
                "showcase",
                "front_counter",
                "back_counter",
                "back_counter_extra",
                "hidden",
                "trashcan",
                "afterhour"
            };
            for (int c = 0; c < names.Length; c++)
            {
                string cname = names[c];
                for (int k = 0; k < cname.Length; k++)
                {
                    hash ^= cname[k];
                    hash *= 16777619u;
                }
                hash ^= (uint)':';
                hash *= 16777619u;

                GameGridInventory grid = ResolveContainer(emporium, cname);
                if (grid != null && grid.childItems != null)
                {
                    for (int i = 0; i < grid.childItems.Count; i++)
                    {
                        GameItem it = grid.childItems[i];
                        if (it == null) continue;
                        hash ^= (uint)it.uniqueId;
                        hash *= 16777619u;
                        hash ^= (uint)it.unitCount;
                        hash *= 16777619u;
                    }
                }
            }
            return hash.ToString("x8");
        }

        private static JObject ReadInventories(EmporiumEntry emporium, HashSet<int> ownedIds, string filter, bool compact, bool includeDescriptions)
        {
            var invObj = new JObject();
            string[] names =
            {
                "storage",
                "showcase",
                "front_counter",
                "back_counter",
                "back_counter_extra",
                "hidden",
                "trashcan",
                "afterhour"
            };

            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                if (filter != "all" && filter != name)
                {
                    continue;
                }

                GameGridInventory grid = ResolveContainer(emporium, name);
                JArray items = ReadInventoryItems(grid, ownedIds, compact, includeDescriptions);
                if (compact && filter == "all" && (name == "back_counter_extra" || name == "hidden" || name == "trashcan" || name == "afterhour") && items.Count == 0)
                {
                    continue;
                }
                invObj[name] = items;
            }

            return invObj;
        }

        private static JArray ReadInventoryItems(GameGridInventory grid, HashSet<int> ownedIds, bool compact, bool includeDescriptions)
        {
            var arr = new JArray();
            if (grid == null || grid.childItems == null)
            {
                return arr;
            }

            for (int i = 0; i < grid.childItems.Count; i++)
            {
                GameItem item = grid.childItems[i];
                if (item == null)
                {
                    continue;
                }

                var types = new JArray();
                if (item.itemTypes != null)
                {
                    for (int t = 0; t < item.itemTypes.Count; t++)
                    {
                        types.Add(item.itemTypes[t]);
                    }
                }

                var features = new JArray();
                if (item.itemFeatures != null)
                {
                    for (int f = 0; f < item.itemFeatures.Count; f++)
                    {
                        ItemFeature feat = item.itemFeatures[f];
                        if (feat == null)
                        {
                            continue;
                        }
                        bool exposed = Safe(() => feat.IsExposed(), false);
                        bool discovered = Safe(() => feat.IsFeatureDiscovered(), false);
                        if (compact)
                        {
                            var cf = new JObject
                            {
                                ["identifier"] = feat.identifier,
                                ["category"] = feat.category,
                                ["discovered"] = exposed || discovered,
                                ["display"] = Safe(() => (exposed || discovered) ? feat.GetActualDisplay() : feat.GetPublicDisplay(), null)
                            };
                            float mod = Safe(() => feat.GetCurrentValueMod(), 0f);
                            if (Math.Abs(mod) > 0.0001f)
                            {
                                cf["valueMod"] = mod;
                            }
                            features.Add(cf);
                        }
                        else
                        {
                            features.Add(new JObject
                            {
                                ["identifier"] = feat.identifier,
                                ["category"] = feat.category,
                                ["isExposed"] = exposed,
                                ["isDiscovered"] = discovered,
                                ["publicDisplay"] = Safe(() => feat.GetPublicDisplay(), null),
                                ["actualDisplay"] = (exposed || discovered) ? Safe(() => feat.GetActualDisplay(), null) : null,
                                ["currentValueMod"] = Safe(() => feat.GetCurrentValueMod(), 0f)
                            });
                        }
                    }
                }

                bool isContraband = Safe(() => ContrabandHelper.IsContraband(item), false);
                bool isStolen = Safe(() => StolenHelper.IsStolenItem(item), false);
                bool isMislabelled = Safe(() => VendingMachineHelper.IsMislabelled(item), false);
                bool isConcealed = Safe(() => ContrabandHelper.IsConcealedFromInspection(item), false);
                bool hasNested = item.contentWindow != null;

                var itemObj = new JObject
                {
                    ["uniqueId"] = item.uniqueId,
                    ["identifier"] = item.identifier,
                    ["name"] = Safe(() => item.GetDisplayName(true), item.identifier),
                    ["unitCount"] = item.unitCount,
                    ["unitValue"] = item.unitValue,
                    ["unitBaseValue"] = item.unitBaseValue,
                    ["apparentValue"] = Safe(() => item.GetCurrentValue(true, true, true, false, 0), item.unitValue),
                    ["trueValue"] = Safe(() => item.GetCurrentValue(false, true, true, false, 0), item.unitValue),
                    ["negotiatedValue"] = Safe(() => item.GetNegociatedValue(), item.unitValue),
                    ["boughtPrice"] = Safe(() => item.ReadTagInt(PlayerStore.BOUGHT_PRICE_TAG), 0),
                    ["isOwned"] = ownedIds.Contains(item.uniqueId),
                    ["itemTypes"] = types
                };

                if (!compact || isContraband)
                {
                    itemObj["isContraband"] = isContraband;
                    if (isContraband)
                    {
                        itemObj["contrabandLevel"] = Safe(() => ContrabandHelper.GetContrabandLevel(item).ToString(), null);
                    }
                }
                if (!compact || isStolen) itemObj["isStolen"] = isStolen;
                if (!compact || isMislabelled) itemObj["isMislabelled"] = isMislabelled;
                if (!compact || isConcealed) itemObj["isConcealed"] = isConcealed;
                if (!compact || hasNested) itemObj["hasNested"] = hasNested;

                bool canConfigure = Safe(() => item.MayConfigureSlotItem() && item.CanConfigureSlotItem(), false);
                if (!compact)
                {
                    itemObj["canActivate"] = Safe(() => item.MayActivateSlotItem() && item.CanActivateSlotItem(), false);
                    itemObj["canToggle"] = Safe(() => item.MayToggleSlotItem() && item.CanToggleSlotItem(), false);
                    itemObj["canConfigure"] = canConfigure;
                }
                else if (canConfigure)
                {
                    itemObj["canConfigure"] = true;
                }

                if (string.Equals(item.identifier, BlackLampHelper.BLACK_LAMP_ID, StringComparison.OrdinalIgnoreCase))
                {
                    string lampTarget = Safe(() => BlackLampHelper.GetTarget(item), null);
                    itemObj["blackLamp"] = new JObject
                    {
                        ["target"] = lampTarget,
                        ["activeChance"] = !string.IsNullOrEmpty(lampTarget) ? Safe(() => BlackLampHelper.GetChanceForTarget(lampTarget), 0) : 0,
                        ["lampCount"] = !string.IsNullOrEmpty(lampTarget) ? Safe(() => BlackLampHelper.GetLampCountForTarget(lampTarget), 0) : 0
                    };
                }

                if (!compact || features.Count > 0)
                {
                    itemObj["features"] = features;
                }

                if (includeDescriptions)
                {
                    string sd = Safe(() => item.shortDescription, null);
                    string ld = Safe(() => item.longDescription, null);
                    if (!string.IsNullOrEmpty(sd)) itemObj["shortDescription"] = sd;
                    if (!string.IsNullOrEmpty(ld)) itemObj["longDescription"] = ld;
                }

                arr.Add(itemObj);
            }

            return arr;
        }

        private static JObject ReadClient(StoreClient client)
        {
            var obj = new JObject
            {
                ["displayName"] = client.displayName,
                ["identifier"] = client.identifier,
                ["faction"] = client.clientFaction,
                ["intent"] = client.clientIntent.ToString(),
                ["isBuying"] = Safe(() => client.IsClientBuying(), false),
                ["isSelling"] = Safe(() => client.IsClientSelling(), false),
                ["budget"] = Safe(() => client.GetBudget(), 0),
                ["useBudget"] = client.useClientBudget,
                ["buyPriceModifier"] = client.buyPriceModifier,
                ["sellPriceModifier"] = client.sellPriceModifier,
                ["dismissable"] = client.dismissable,
                ["isBusinessComplete"] = client.isBusinessComplete,
                ["isOfferWholesale"] = client.isOfferWholesale,
                ["wholesaleDiscount"] = client.wholesaleDiscount,
                ["isRequireVariety"] = client.isRequireVariety,
                ["varietyBoughtIds"] = ToJArray(client.varietyTrackingList),
                ["noAcceptingContraband"] = client.noAcceptingContraband,
                ["buyingTags"] = ToJArray(client.clientBuyingTagList),
                ["buyingIds"] = ToJArray(client.clientBuyingIdList),
                ["blacklistTags"] = ToJArray(client.clientBlackTagList),
                ["isAug"] = client.isAug,
                ["augTier"] = client.augTier,
                ["augIdleTell"] = client.augIdleTell.ToString(),
                ["isAugScanned"] = client.isAugScanned
            };

            if (client.barterOffer != null)
            {
                obj["barterOffer"] = new JObject
                {
                    ["isFreeReward"] = client.barterOffer.isFreeReward,
                    ["useOfferSets"] = Safe(() => client.barterOffer.UseOfferSets(), false),
                    ["offerSetCount"] = Safe(() => client.barterOffer.OfferSetCount(), 0),
                    ["currentSetIndex"] = client.barterOffer.currentSetIndex,
                    ["isAcceptable"] = Safe(() => client.barterOffer.IsBarterAcceptable(), false)
                };
            }

            if (client.gunOrderData != null)
            {
                GunOrderData go = client.gunOrderData;
                GameItem svcGun = Safe(() => go.GetPlacedServiceGun(), null);
                obj["gunOrder"] = new JObject
                {
                    ["tier"] = go.tier,
                    ["baseReward"] = go.baseReward,
                    ["isBestOrder"] = go.isBestOrder,
                    ["isServiceOrder"] = go.isServiceOrder,
                    ["isItemReward"] = go.isItemReward,
                    ["factionId"] = go.factionId,
                    ["rewardDisplay"] = Safe(() => go.GetTotalRewardDisplay(), null),
                    ["serviceGunId"] = svcGun != null ? (JToken)svcGun.uniqueId : JValue.CreateNull()
                };
            }

            return obj;
        }

        private static JObject ReadNegotiation(NegociationUIManager nego, EmporiumEntry emporium, StoreClient client)
        {
            var obj = new JObject
            {
                ["isOpen"] = Safe(() => nego.IsOpen, false),
                ["currentNegotiatedItemId"] = nego.currentNegociatedItem != null
                    ? (JToken)nego.currentNegociatedItem.uniqueId
                    : JValue.CreateNull(),
                ["isTradeLocked"] = Safe(() => NegociationUIManager.IsTradeLocked(), false),
                ["canClientAfford"] = Safe(() => nego.IsClientHaveEnoughToBuy(), false),
                ["multiSellValue"] = Safe(() => nego.GetMultiSellValue(), 0),
                ["stockPage"] = client != null ? Safe(() => StockPageHelper.GetCurrentPage(client), 0) : 0,
                ["stockPageCount"] = client != null ? Safe(() => StockPageHelper.GetPageCount(client), 0) : 0
            };

            var offers = new JArray();
            if (emporium != null)
            {
                string[] counters = { "front_counter", "back_counter", "back_counter_extra" };
                for (int c = 0; c < counters.Length; c++)
                {
                    GameGridInventory grid = ResolveContainer(emporium, counters[c]);
                    if (grid == null || grid.childItems == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < grid.childItems.Count; i++)
                    {
                        GameItem item = grid.childItems[i];
                        if (item == null)
                        {
                            continue;
                        }
                        offers.Add(new JObject
                        {
                            ["container"] = counters[c],
                            ["uniqueId"] = item.uniqueId,
                            ["name"] = Safe(() => item.GetDisplayName(true), item.identifier),
                            ["finalOfferValue"] = Safe(() => nego.GetFinalOfferValue(item), 0),
                            ["notBuyingReason"] = Safe(() => nego.GetNotBuyingReason(item), null)
                        });
                    }
                }
            }

            obj["counterItemOffers"] = offers;
            return obj;
        }

        private static JObject ReadBargain(BargainUIManager bargain, PlayerStore ps)
        {
            var chances = new JObject();
            int[] percents = { 10, 25, 50, 75 };

            bool canDiscount = Safe(() => bargain.CanOfferDiscount(), false);
            bool canMarkup = Safe(() => bargain.CanOfferMarkup(), false);
            bool canBlackmail = Safe(() => bargain.CanBlackmail(), false);
            bool canBuyingMarkup = Safe(() => bargain.CanOfferBuyingMarkup(), false);
            bool canBuyingDiscount = Safe(() => bargain.CanDemandBuyingDiscount(), false);
            bool canThreaten = Safe(() => bargain.CanThreatenAug(), false);

            if (canDiscount)
            {
                chances["discount"] = ReadPercentChances(bargain, BargainType.Discount, percents);
            }
            if (canMarkup)
            {
                chances["markup"] = ReadPercentChances(bargain, BargainType.Markup, percents);
            }
            if (canBuyingMarkup)
            {
                chances["buying_markup"] = ReadPercentChances(bargain, BargainType.BuyingMarkup, percents);
            }
            if (canBuyingDiscount)
            {
                chances["buying_discount"] = ReadPercentChances(bargain, BargainType.BuyingDiscount, percents);
            }
            if (canBlackmail)
            {
                chances["blackmail"] = new JObject
                {
                    ["successChance"] = Safe(() => bargain.GetBargainSuccessChance(BargainType.Blackmail, 0), 0f),
                    ["leaveChance"] = Safe(() => bargain.GetBargainLeaveChance(BargainType.Blackmail, 0), 0f)
                };
            }
            if (canThreaten)
            {
                chances["threaten_aug"] = new JObject
                {
                    ["successChance"] = Safe(() => bargain.GetBargainSuccessChance(BargainType.Threaten, 0), 0f),
                    ["leaveChance"] = Safe(() => bargain.GetBargainLeaveChance(BargainType.Threaten, 0), 0f)
                };
            }

            return new JObject
            {
                ["isOpen"] = Safe(() => bargain.IsOpen, false),
                ["isCriminal"] = Safe(() => bargain.IsCriminal(), false),
                ["isCoerced"] = Safe(() => bargain.IsCurrentClientCoerced(), false),
                ["dealMakerBonus"] = ps != null ? ps.dealMakerBargainBonus : 0,
                ["canOfferDiscount"] = canDiscount,
                ["canOfferMarkup"] = canMarkup,
                ["canBlackmail"] = canBlackmail,
                ["canOfferBuyingMarkup"] = canBuyingMarkup,
                ["canDemandBuyingDiscount"] = canBuyingDiscount,
                ["canThreatenAug"] = canThreaten,
                ["discountOffered"] = Safe(() => bargain.DiscountOffered, false),
                ["markupOffered"] = Safe(() => bargain.MarkupOffered, false),
                ["blackmailOffered"] = Safe(() => bargain.BlackmailOffered, false),
                ["buyingMarkupOffered"] = Safe(() => bargain.BuyingMarkupOffered, false),
                ["buyingDiscountOffered"] = Safe(() => bargain.BuyingDiscountOffered, false),
                ["threatenOffered"] = Safe(() => bargain.ThreatenOffered, false),
                ["chances"] = chances
            };
        }

        private static JArray ReadPercentChances(BargainUIManager bargain, BargainType type, int[] percents)
        {
            var arr = new JArray();
            for (int i = 0; i < percents.Length; i++)
            {
                int pct = percents[i];
                arr.Add(new JObject
                {
                    ["percent"] = pct,
                    ["successChance"] = Safe(() => bargain.GetBargainSuccessChance(type, pct), 0f),
                    ["leaveChance"] = Safe(() => bargain.GetBargainLeaveChance(type, pct), 0f)
                });
            }
            return arr;
        }

        private static JObject ReadDialogue(DialogUIManager dialog)
        {
            var choices = new JArray();
            if (dialog.dialogChoiceBubbles != null)
            {
                for (int i = 0; i < dialog.dialogChoiceBubbles.Count; i++)
                {
                    DialogChoiceBubble bubble = dialog.dialogChoiceBubbles[i];
                    if (bubble == null || !bubble.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    choices.Add(new JObject
                    {
                        ["index"] = bubble.index,
                        ["text"] = bubble.TMP != null ? bubble.TMP.text : string.Empty,
                        ["interactable"] = Safe(() => bubble.IsInteractable(), false)
                    });
                }
            }

            return new JObject
            {
                ["isActive"] = dialog.isConversationActiveFlag > 0 || dialog.currentDialog != null,
                ["isWaitingForAdvance"] = dialog.isWaitingForManualAdvance,
                ["isChoice"] = Safe(() => dialog.IsChoice(), false),
                ["speaker"] = dialog.clientNameTMP != null ? dialog.clientNameTMP.text : null,
                ["clientText"] = dialog.clientBubble != null && dialog.clientBubble.textfield != null
                    ? dialog.clientBubble.textfield.text
                    : null,
                ["playerText"] = dialog.playerBubble != null && dialog.playerBubble.textfield != null
                    ? dialog.playerBubble.textfield.text
                    : null,
                ["secText"] = dialog.secBubble != null && dialog.secBubble.textfield != null
                    ? dialog.secBubble.textfield.text
                    : null,
                ["plainText"] = dialog.currentDialog != null ? dialog.currentDialog.plainText : null,
                ["choices"] = choices
            };
        }

        private static JArray ToJArray(List<string> list)
        {
            var arr = new JArray();
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    arr.Add(list[i]);
                }
            }
            return arr;
        }

        private static bool GetBoolQuery(Dictionary<string, string> query, string key, bool defaultValue)
        {
            if (query == null || !query.TryGetValue(key, out string value) || string.IsNullOrEmpty(value))
            {
                return defaultValue;
            }
            if (value == "0" || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return defaultValue;
        }

        private static string GetStringQuery(Dictionary<string, string> query, string key, string defaultValue)
        {
            if (query == null || !query.TryGetValue(key, out string value) || string.IsNullOrEmpty(value))
            {
                return defaultValue;
            }
            return value;
        }
    }
}

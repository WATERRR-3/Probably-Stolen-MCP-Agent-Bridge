using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ProbablyStolenMcpBridge
{
    public static class WorldAndCatalogReader
    {
        public static JObject ReadWorld(PlayerStore ps, bool compact)
        {
            if (StoreStation.Instance == null)
            {
                return null;
            }

            StoreStation st = StoreStation.Instance;
            StoreEventManager em = st.storeEventManager;
            StoreOperationManager om = st.storeOperationManager;

            var activeEvents = new JArray();
            if (em != null)
            {
                List<StoreEvent> list = GameStateReader.Safe(() => em.GetActiveEvents(), null);
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        StoreEvent ev = list[i];
                        if (ev == null) continue;
                        if (compact && ev.eventType == StoreEvent.EventType.COSMETIC) continue;
                        var evObj = new JObject
                        {
                            ["identifier"] = ev.identifier,
                            ["name"] = GameStateReader.Safe(() => ev.GetDisplayName(), ev.newsName),
                            ["eventType"] = ev.eventType.ToString(),
                            ["eventArea"] = ev.eventArea.ToString(),
                            ["duration"] = ev.duration,
                            ["currentDay"] = ev.currentDay,
                            ["isFactionOperation"] = ev.isFactionOperation,
                            ["sourceFaction"] = ev.sourceFaction
                        };
                        if (!compact)
                        {
                            evObj["newsName"] = ev.newsName;
                            evObj["newsDescription"] = ev.newsDescription;
                            evObj["isHiddenFromNewspaper"] = ev.isHiddenFromNewsPaper;
                        }
                        activeEvents.Add(evObj);
                    }
                }
            }

            var knownFutureEvents = new JArray();
            if (em != null && em.futurEvents != null)
            {
                for (int i = 0; i < em.futurEvents.Count; i++)
                {
                    StoreEvent fe = em.futurEvents[i];
                    if (fe == null || !fe.IsKnown) continue;
                    int daysUntil = (em.futurEventsDay != null && i < em.futurEventsDay.Count) ? em.futurEventsDay[i] : -1;
                    knownFutureEvents.Add(new JObject
                    {
                        ["identifier"] = fe.identifier,
                        ["name"] = GameStateReader.Safe(() => fe.GetDisplayName(), fe.newsName),
                        ["daysUntil"] = daysUntil,
                        ["isFactionOperation"] = fe.isFactionOperation,
                        ["sourceFaction"] = fe.sourceFaction
                    });
                }
            }

            var shortages = new JObject();
            string[] trackedTypes = { "FOOD", "WATER", "MEDICAL", "MATERIAL", "HOUSEHOLD", "WEAPON", "CONTRABAND" };
            for (int i = 0; i < trackedTypes.Length; i++)
            {
                string t = trackedTypes[i];
                int level = GameStateReader.Safe(() => StoreEventManager.GetShortageType(t), 0);
                if (!compact || level != 0)
                {
                    shortages[t] = level;
                }
            }

            bool isBlackout = em != null && GameStateReader.Safe(() => em.IsBlackoutEventActive(), false);
            bool affectedByBlackout = em != null && GameStateReader.Safe(() => em.IsPlayerAffectedByBlackout(), false);

            var obj = new JObject
            {
                ["day"] = GameStateReader.Safe(() => StoreStation.GetDayCounter(), st.dayCounter),
                ["isStationOnLockdown"] = GameStateReader.Safe(() => st.IsStationOnLockdown(), false),
                ["isBlackoutActive"] = isBlackout,
                ["isAffectedByBlackout"] = affectedByBlackout,
                ["activeEvents"] = activeEvents,
                ["knownFutureEvents"] = knownFutureEvents,
                ["marketShortages"] = shortages
            };

            if (om != null && (!compact || activeEvents.Count > 0))
            {
                obj["factionMetrics"] = new JObject
                {
                    ["lowerLevelUnrest"] = om.lowerLevelUnrest,
                    ["upperLevelFriendliness"] = om.upperLevelFriendliness,
                    ["revPower"] = om.revPower,
                    ["secPower"] = om.secPower,
                    ["blackMarketPower"] = om.blackMarketPower
                };
            }

            return obj;
        }

        public static JObject ReadRequests(PlayerStore ps, bool compact)
        {
            if (ps == null || ps.storeRequests == null)
            {
                return null;
            }
            if (compact && ps.storeRequests.Count == 0)
            {
                return null;
            }

            var list = new JArray();
            for (int i = 0; i < ps.storeRequests.Count; i++)
            {
                StoreRequest r = ps.storeRequests[i];
                if (r == null) continue;
                list.Add(new JObject
                {
                    ["id"] = r.id,
                    ["title"] = r.title,
                    ["description"] = compact ? null : r.description,
                    ["factionId"] = r.factionId,
                    ["requesterName"] = r.requesterName,
                    ["requiredItem"] = r.requiredItem,
                    ["requiredItemCount"] = r.requiredItemCount,
                    ["creditReward"] = r.creditReward,
                    ["reputationReward"] = r.reputationReward,
                    ["duration"] = r.duration,
                    ["canFill"] = GameStateReader.Safe(() => r.CanFillRequest(), false)
                });
            }

            return new JObject
            {
                ["count"] = list.Count,
                ["requests"] = list
            };
        }

        public static JObject ReadWildNetwork(PlayerStore ps, bool compact, bool includeDescriptions = false)
        {
            if (ps == null || ps.networkUpgrade == null)
            {
                return null;
            }

            int unlockedCount = 0;
            int readyCount = 0;
            var affordableReady = new JArray();
            var allUpgrades = new JArray();
            int totalFunds = ps.playerCash + ps.wildFavor;

            foreach (KeyValuePair<string, NetworkUpgrade> kv in ps.networkUpgrade)
            {
                NetworkUpgrade u = kv.Value;
                if (u == null) continue;
                if (GameStateReader.Safe(() => NetworkUpgrade.IsHiddenForRun(kv.Key), false))
                {
                    continue;
                }

                bool isUnlocked = GameStateReader.Safe(() => u.IsUnlocked(), false);
                bool isReady = GameStateReader.Safe(() => u.IsReady(), false);
                int cost = GameStateReader.Safe(() => u.GetCost(), u.cost);
                bool canAfford = totalFunds >= cost;

                if (isUnlocked) unlockedCount++;
                if (isReady && !isUnlocked)
                {
                    readyCount++;
                    if (canAfford)
                    {
                        var affObj = new JObject
                        {
                            ["id"] = kv.Key,
                            ["title"] = GameStateReader.Safe(() => u.GetLocalizedTitle(), kv.Key),
                            ["cost"] = cost
                        };
                        if (includeDescriptions)
                        {
                            affObj["subtitle"] = GameStateReader.Safe(() => u.GetLocalizedSubtitle(), null);
                            affObj["description"] = GameStateReader.Safe(() => u.GetLocalizedDescription(), null);
                        }
                        affordableReady.Add(affObj);
                    }
                }

                if (!compact)
                {
                    var upgObj = new JObject
                    {
                        ["id"] = kv.Key,
                        ["title"] = GameStateReader.Safe(() => u.GetLocalizedTitle(), kv.Key),
                        ["subtitle"] = GameStateReader.Safe(() => u.GetLocalizedSubtitle(), null),
                        ["cost"] = cost,
                        ["isUnlocked"] = isUnlocked,
                        ["isReady"] = isReady,
                        ["canAfford"] = canAfford,
                        ["missingPrerequisite"] = GameStateReader.Safe(() => u.GetMissingPrerequisite(), null),
                        ["cooldownCurrent"] = u.cooldownCurrent,
                        ["cooldownDuration"] = u.cooldownDuration
                    };
                    if (includeDescriptions)
                    {
                        upgObj["description"] = GameStateReader.Safe(() => u.GetLocalizedDescription(), null);
                    }
                    allUpgrades.Add(upgObj);
                }
            }

            var obj = new JObject
            {
                ["isOpen"] = GameStateReader.Safe(() => WildNetworkUI.IsOpen, false),
                ["wildFavor"] = ps.wildFavor,
                ["totalSpendable"] = totalFunds,
                ["unlockedCount"] = unlockedCount,
                ["readyCount"] = readyCount,
                ["affordableReady"] = affordableReady
            };

            if (!compact)
            {
                obj["upgrades"] = allUpgrades;
            }
            return obj;
        }

        public static JObject ReadVending(EmporiumEntry emporium, bool compact)
        {
            if (emporium == null)
            {
                return null;
            }

            GameItem vm = emporium.vendingMachineElement != null ? emporium.vendingMachineElement.childItem : null;
            GameItem vf = emporium.vendingFountainElement != null ? emporium.vendingFountainElement.childItem : null;

            if (vm == null && vf == null)
            {
                return null;
            }

            var obj = new JObject();
            if (vm != null)
            {
                int att = GameStateReader.Safe(() => vm.ReadTagInt(VendingMachineHelper.VENDING_ATTRACTIVENESS), 0);
                int cash = GameStateReader.Safe(() => vm.ReadTagInt(VendingMachineHelper.VENDING_CASH), 0);
                GameGridInventory vInv = GameStateReader.Safe(() => VendingMachineHelper.GetVendingInventory(vm), null);
                var stock = new JArray();
                int mislabelledCount = 0;
                if (vInv != null && vInv.childItems != null)
                {
                    for (int i = 0; i < vInv.childItems.Count; i++)
                    {
                        GameItem it = vInv.childItems[i];
                        if (it == null) continue;
                        int price = GameStateReader.Safe(() => VendingMachineHelper.GetVendingPrice(it), (int)it.unitValue);
                        bool mis = GameStateReader.Safe(() => VendingMachineHelper.IsMislabelled(it), false);
                        if (mis) mislabelledCount++;
                        stock.Add(new JObject
                        {
                            ["uniqueId"] = it.uniqueId,
                            ["identifier"] = it.identifier,
                            ["name"] = GameStateReader.Safe(() => it.GetDisplayName(true), it.identifier),
                            ["price"] = price,
                            ["saleChance"] = GameStateReader.Safe(() => VendingMachineHelper.GetSaleChance(att, it, price), 0f),
                            ["isMislabelled"] = mis
                        });
                    }
                }
                obj["machine"] = new JObject
                {
                    ["uniqueId"] = vm.uniqueId,
                    ["attractiveness"] = att,
                    ["cash"] = cash,
                    ["capacityUpgrades"] = GameStateReader.Safe(() => VendingMachineHelper.GetCapacityUpgradeCount(vm), 0),
                    ["attractivenessUpgrades"] = GameStateReader.Safe(() => VendingMachineHelper.GetAttractivenessUpgradeCount(vm), 0),
                    ["guaranteedSales"] = GameStateReader.Safe(() => VendingMachineHelper.GetGuaranteedSaleCount(att), 0),
                    ["mislabelledCount"] = mislabelledCount,
                    ["stockCount"] = stock.Count,
                    ["stock"] = stock
                };
            }

            if (vf != null)
            {
                int att = GameStateReader.Safe(() => vf.ReadTagInt(VendingMachineHelper.VENDING_ATTRACTIVENESS), 0);
                int cash = GameStateReader.Safe(() => vf.ReadTagInt(VendingMachineHelper.VENDING_CASH), 0);
                var waterSlots = new JArray();
                List<GameInventory> subInvs = NestedContainerHelper.GetSubInventories(vf);
                int slotIdx = 0;
                for (int i = 0; i < subInvs.Count; i++)
                {
                    GameSlotInventory slot = subInvs[i] as GameSlotInventory;
                    if (slot == null) continue;
                    GameItem src = GameStateReader.Safe(() => VendingFountainHelper.GetWaterSource(slot), slot.childItem);
                    waterSlots.Add(new JObject
                    {
                        ["slotIndex"] = slotIdx++,
                        ["subInvIndex"] = i,
                        ["empty"] = GameStateReader.Safe(() => VendingFountainHelper.IsSourceEmpty(slot), src == null),
                        ["itemId"] = src != null ? (JToken)src.uniqueId : JValue.CreateNull(),
                        ["itemName"] = src != null ? GameStateReader.Safe(() => src.GetDisplayName(true), src.identifier) : null,
                        ["waterPurity"] = src != null ? GameStateReader.Safe(() => WaterHelper.GetWaterPurity(src), 0) : 0
                    });
                }

                obj["fountain"] = new JObject
                {
                    ["uniqueId"] = vf.uniqueId,
                    ["attractiveness"] = att,
                    ["cash"] = cash,
                    ["capacityPercent"] = GameStateReader.Safe(() => VendingFountainHelper.GetTotalCapacityPercentage(vf), 0),
                    ["slots"] = waterSlots
                };
            }

            return obj;
        }

        public static JObject ReadExpedition(PlayerStore ps, bool compact)
        {
            if (ps == null || ps.expeditionData == null)
            {
                return null;
            }
            ExpeditionData ed = ps.expeditionData;
            if (compact && !ed.isExpeditionUnlocked && (ed.hirelings == null || ed.hirelings.Count == 0))
            {
                return null;
            }

            var hirelings = new JArray();
            if (ed.hirelings != null)
            {
                for (int i = 0; i < ed.hirelings.Count; i++)
                {
                    Hireling h = ed.hirelings[i];
                    if (h == null) continue;
                    hirelings.Add(new JObject
                    {
                        ["id"] = h.id,
                        ["displayName"] = h.displayName,
                        ["faction"] = h.faction,
                        ["health"] = h.health,
                        ["maxHealth"] = h.maxHealth,
                        ["feePerDay"] = h.feePerDay,
                        ["playerSharePercent"] = h.playerSharePercent,
                        ["status"] = h.status.ToString()
                    });
                }
            }

            var runs = new JArray();
            if (ed.runs != null)
            {
                for (int i = 0; i < ed.runs.Count; i++)
                {
                    ExpeditionRun r = ed.runs[i];
                    if (r == null) continue;
                    runs.Add(new JObject
                    {
                        ["hirelingId"] = r.hirelingId,
                        ["locationId"] = r.locationId,
                        ["daysPlanned"] = r.daysPlanned,
                        ["daysDone"] = r.daysDone,
                        ["startDay"] = r.startDay,
                        ["payment"] = r.payment.ToString(),
                        ["outcome"] = r.outcome.ToString()
                    });
                }
            }

            return new JObject
            {
                ["isUnlocked"] = ed.isExpeditionUnlocked,
                ["hirelings"] = hirelings,
                ["runs"] = runs
            };
        }

        public static JObject BuildCatalog(Dictionary<string, string> query)
        {
            string scope = "all";
            if (query != null && query.TryGetValue("scope", out string sc) && !string.IsNullOrEmpty(sc))
            {
                scope = sc.Trim().ToLowerInvariant();
            }
            bool includeDescriptions = query != null
                && query.TryGetValue("includeDescriptions", out string idesc)
                && (idesc == "1" || string.Equals(idesc, "true", StringComparison.OrdinalIgnoreCase));

            var root = new JObject
            {
                ["ok"] = true,
                ["scope"] = scope
            };

            PlayerStore ps = GameStateReader.Safe(() => PlayerStore.HasInstance ? PlayerStore.Instance : null, null);

            if ((scope == "all" || scope == "wild_upgrades") && ps != null)
            {
                root["wildNetwork"] = GameStateReader.Safe(() => ReadWildNetwork(ps, false, includeDescriptions), null);
            }

            if ((scope == "all" || scope == "commissary") && ps != null)
            {
                root["commissary"] = GameStateReader.Safe(() => ExtendedStateReader.ReadCommissary(ps, false), null);
            }

            if ((scope == "all" || scope == "services") && ps != null)
            {
                root["services"] = GameStateReader.Safe(() => GameStateReader.ReadServices(ps), new JArray());
            }

            if (scope == "all" || scope == "difficulty")
            {
                Difficulty cur = GameStateReader.Safe(() => Difficulty.Current, null);
                DifficultyRules rules = GameStateReader.Safe(() => Difficulty.Rules, null);
                var diffList = new JArray();
                List<Difficulty> allDiffs = GameStateReader.Safe(() => Difficulty.GetAll(), null);
                if (allDiffs != null)
                {
                    for (int i = 0; i < allDiffs.Count; i++)
                    {
                        Difficulty d = allDiffs[i];
                        if (d == null) continue;
                        diffList.Add(new JObject
                        {
                            ["id"] = d.id,
                            ["title"] = GameStateReader.Safe(() => d.GetTitle(), d.id),
                            ["subtitle"] = GameStateReader.Safe(() => d.GetSubtitle(), null)
                        });
                    }
                }
                root["difficulty"] = new JObject
                {
                    ["currentId"] = cur != null ? cur.id : null,
                    ["retailMarkup"] = rules != null ? rules.retailMarkup : 0,
                    ["startingRent"] = rules != null ? rules.startingRent : 0,
                    ["vendorPermitFee"] = rules != null ? rules.vendorPermitFee : 0,
                    ["propertyBasePrice"] = rules != null ? rules.propertyBasePrice : 0,
                    ["available"] = diffList
                };
            }

            if (scope == "all" || scope == "new_game")
            {
                var scenarios = new JArray();
                List<StartingScenario> vis = GameStateReader.Safe(() => StartingScenario.GetVisible(), null);
                if (vis != null)
                {
                    for (int i = 0; i < vis.Count; i++)
                    {
                        StartingScenario s = vis[i];
                        if (s == null) continue;
                        scenarios.Add(new JObject
                        {
                            ["id"] = s.id,
                            ["startType"] = s.startType.ToString(),
                            ["title"] = GameStateReader.Safe(() => s.GetTitle(), s.id),
                            ["canStart"] = GameStateReader.Safe(() => s.CanStart(), false),
                            ["comingSoon"] = s.comingSoon,
                            ["skipIntro"] = s.skipIntro
                        });
                    }
                }

                var perks = new JArray();
                List<StartingPerk> allPerks = GameStateReader.Safe(() => StartingPerkList.AllPerkDefinitionsWithMods(), null);
                if (allPerks != null)
                {
                    for (int i = 0; i < allPerks.Count; i++)
                    {
                        StartingPerk p = allPerks[i];
                        if (p == null) continue;
                        perks.Add(new JObject
                        {
                            ["id"] = p.id,
                            ["name"] = GameStateReader.Safe(() => p.GetLocalizedDisplayName(), p.id),
                            ["type"] = p.type.ToString(),
                            ["cost"] = p.cost
                        });
                    }
                }

                root["newGame"] = new JObject
                {
                    ["scenarios"] = scenarios,
                    ["perks"] = perks
                };
            }

            return root;
        }

        public static JObject BuildLogs(Dictionary<string, string> query)
        {
            int dialogLimit = 30;
            if (query != null && query.TryGetValue("dialogLimit", out string dl) && int.TryParse(dl, out int parsed) && parsed >= 0)
            {
                dialogLimit = Math.Min(parsed, 100);
            }
            bool includeNews = !(query != null && query.TryGetValue("includeNews", out string inews) && inews == "0");
            bool includeSecRecord = !(query != null && query.TryGetValue("includeSecRecord", out string isec) && isec == "0");

            PlayerStore ps = GameStateReader.Safe(() => PlayerStore.HasInstance ? PlayerStore.Instance : null, null);
            if (ps == null)
            {
                return new JObject
                {
                    ["ok"] = false,
                    ["error"] = "PlayerStore not available"
                };
            }

            var nightLogs = new JArray();
            if (ps.nightLogs != null)
            {
                for (int i = 0; i < ps.nightLogs.Count; i++)
                {
                    nightLogs.Add(ps.nightLogs[i]);
                }
            }

            var shownNightLogs = new JArray();
            if (ps.shownNightLogs != null)
            {
                for (int i = 0; i < ps.shownNightLogs.Count; i++)
                {
                    shownNightLogs.Add(ps.shownNightLogs[i]);
                }
            }

            var dialogHistory = new JArray();
            if (ps.dialogHistory != null && dialogLimit > 0)
            {
                string[] allLines = ps.dialogHistory.ToArray();
                int start = Math.Max(0, allLines.Length - dialogLimit);
                for (int i = start; i < allLines.Length; i++)
                {
                    dialogHistory.Add(allLines[i]);
                }
            }

            var root = new JObject
            {
                ["ok"] = true,
                ["day"] = StoreStation.Instance != null ? GameStateReader.Safe(() => StoreStation.GetDayCounter(), StoreStation.Instance.dayCounter) : 0,
                ["nightLogs"] = nightLogs,
                ["shownNightLogs"] = shownNightLogs,
                ["dialogHistory"] = dialogHistory
            };

            if (includeNews && StoreStation.Instance != null && StoreStation.Instance.storeEventManager != null)
            {
                var newsArr = new JArray();
                List<StoreEvent> evs = GameStateReader.Safe(() => StoreStation.Instance.storeEventManager.GetActiveEvents(), null);
                if (evs != null)
                {
                    for (int i = 0; i < evs.Count; i++)
                    {
                        StoreEvent ev = evs[i];
                        if (ev == null || ev.isHiddenFromNewsPaper) continue;
                        newsArr.Add(new JObject
                        {
                            ["identifier"] = ev.identifier,
                            ["title"] = !string.IsNullOrEmpty(ev.newsName) ? ev.newsName : GameStateReader.Safe(() => ev.GetDisplayName(), ev.identifier),
                            ["description"] = ev.newsDescription,
                            ["eventType"] = ev.eventType.ToString()
                        });
                    }
                }
                root["news"] = newsArr;
            }

            if (includeSecRecord && ps.secData != null)
            {
                root["secRecord"] = ExtendedStateReader.ReadSecData(ps.secData);
            }

            return root;
        }

        public static JObject BuildDescriptions(Dictionary<string, string> query)
        {
            var ids = new List<int>();
            if (query != null && query.TryGetValue("ids", out string raw) && !string.IsNullOrWhiteSpace(raw))
            {
                string[] parts = raw.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (int.TryParse(parts[i].Trim(), out int parsed))
                    {
                        ids.Add(parsed);
                    }
                }
            }
            return ReadItemDescriptions(ids);
        }

        public static JObject ReadItemDescriptions(List<int> ids)
        {
            if (EmporiumEntry.Instance == null)
            {
                return new JObject
                {
                    ["ok"] = false,
                    ["error"] = "EmporiumEntry not available"
                };
            }

            var itemsArr = new JArray();
            var notFound = new JArray();
            var seen = new HashSet<int>();

            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    int uid = ids[i];
                    if (!seen.Add(uid)) continue;
                    GameItem item = EmporiumEntry.Instance.FindItemByUniqueID(uid);
                    if (item == null)
                    {
                        notFound.Add(uid);
                        continue;
                    }
                    itemsArr.Add(new JObject
                    {
                        ["uniqueId"] = item.uniqueId,
                        ["identifier"] = item.identifier,
                        ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                        ["shortDescription"] = GameStateReader.Safe(() => item.shortDescription, null),
                        ["longDescription"] = GameStateReader.Safe(() => item.longDescription, null),
                        ["flavorText"] = GameStateReader.Safe(() => item.flavorText, null)
                    });
                }
            }

            return new JObject
            {
                ["ok"] = true,
                ["items"] = itemsArr,
                ["notFound"] = notFound
            };
        }

        public static JObject ReadOpportunities(PlayerStore ps, EmporiumEntry emporium)
        {
            var activatable = new JArray();
            var undeployedSpecial = new JArray();
            var machineAlerts = new JArray();
            var exchangeReady = new JArray();
            var wildAffordable = new JArray();
            var storeAlerts = new JArray();

            if (emporium != null)
            {
                List<GameItem> owned = GameStateReader.Safe(() => emporium.GetAllOwnedItems(false, false), null);
                var seenActivatable = new HashSet<int>();

                if (owned != null)
                {
                    for (int i = 0; i < owned.Count; i++)
                    {
                        GameItem item = owned[i];
                        if (item == null) continue;

                        bool canAct = GameStateReader.Safe(() => item.MayActivateSlotItem() && item.CanActivateSlotItem(), false);
                        bool canTog = GameStateReader.Safe(() => item.MayToggleSlotItem() && item.CanToggleSlotItem(), false);
                        if ((canAct || canTog) && seenActivatable.Add(item.uniqueId) && activatable.Count < 25)
                        {
                            activatable.Add(new JObject
                            {
                                ["uniqueId"] = item.uniqueId,
                                ["identifier"] = item.identifier,
                                ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                                ["canActivate"] = canAct,
                                ["canToggle"] = canTog,
                                ["shortDescription"] = GameStateReader.Safe(() => item.shortDescription, null)
                            });
                        }

                        if (ExtendedStateReader.IsMachineItem(item))
                        {
                            bool isBroken = item.IsTag(MachineBrokenHelper.BROKEN_MACHINE_TAG);
                            bool isProgressType = item.IsTag(MachineProgressHelper.PROGRESS_TYPE_MACHINE_TAG);
                            bool isFinished = isProgressType && GameStateReader.Safe(() => MachineProgressHelper.IsProgressTypeMachineFinished(item), false);
                            bool canOutput = GameStateReader.Safe(() => MachineryHelper.CanMachineOutput(item), false);
                            bool readyToCollect = isFinished || canOutput;
                            bool canPower = GameStateReader.Safe(() => MachineHelper.CanPower(item), false);
                            bool hasBattery = GameStateReader.Safe(() => MachineHelper.HasBattery(item), false);
                            bool isToggleOn = GameStateReader.Safe(() => MachineryHelper.IsMachineryToggleOn(item), false);
                            bool needsPower = canPower && !hasBattery && !isToggleOn;

                            if (readyToCollect || needsPower || isBroken)
                            {
                                machineAlerts.Add(new JObject
                                {
                                    ["uniqueId"] = item.uniqueId,
                                    ["identifier"] = item.identifier,
                                    ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                                    ["readyToCollect"] = readyToCollect,
                                    ["needsPower"] = needsPower,
                                    ["isBroken"] = isBroken
                                });
                            }
                        }
                    }
                }

                if (emporium.invElement != null && emporium.invElement.childItems != null)
                {
                    for (int i = 0; i < emporium.invElement.childItems.Count; i++)
                    {
                        GameItem item = emporium.invElement.childItems[i];
                        if (item == null) continue;
                        bool isSpecial = ExtendedStateReader.IsMachineItem(item)
                            || GameStateReader.Safe(() => ContrabandHelper.IsSmugglerBay(item), false)
                            || string.Equals(item.identifier, "black_lamp", StringComparison.OrdinalIgnoreCase)
                            || item.contentWindow != null;
                        if (isSpecial && undeployedSpecial.Count < 25)
                        {
                            undeployedSpecial.Add(new JObject
                            {
                                ["uniqueId"] = item.uniqueId,
                                ["identifier"] = item.identifier,
                                ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                                ["shortDescription"] = GameStateReader.Safe(() => item.shortDescription, null)
                            });
                        }
                    }
                }
            }

            if (ps != null && ps.exchangeManager != null && ps.exchangeManager.isExchangeUnlocked)
            {
                CollectReadyBarters(ps.exchangeManager.activeBarter, false, exchangeReady);
                CollectReadyBarters(ps.exchangeManager.promotionalBarter, true, exchangeReady);
            }

            if (ps != null && ps.networkUpgrade != null)
            {
                int totalFunds = ps.playerCash + ps.wildFavor;
                var candidates = new List<(int cost, JObject obj)>();
                foreach (KeyValuePair<string, NetworkUpgrade> kv in ps.networkUpgrade)
                {
                    NetworkUpgrade u = kv.Value;
                    if (u == null) continue;
                    if (GameStateReader.Safe(() => NetworkUpgrade.IsHiddenForRun(kv.Key), false)) continue;
                    if (GameStateReader.Safe(() => u.IsUnlocked(), false)) continue;
                    if (!GameStateReader.Safe(() => u.IsReady(), false)) continue;
                    int cost = GameStateReader.Safe(() => u.GetCost(), u.cost);
                    if (totalFunds < cost) continue;
                    candidates.Add((cost, new JObject
                    {
                        ["id"] = kv.Key,
                        ["title"] = GameStateReader.Safe(() => u.GetLocalizedTitle(), kv.Key),
                        ["subtitle"] = GameStateReader.Safe(() => u.GetLocalizedSubtitle(), null),
                        ["cost"] = cost
                    }));
                }
                candidates.Sort((a, b) => a.cost.CompareTo(b.cost));
                int cap = Math.Min(10, candidates.Count);
                for (int i = 0; i < cap; i++)
                {
                    wildAffordable.Add(candidates[i].obj);
                }
            }

            if (ps != null)
            {
                if (!GameStateReader.Safe(() => ShowcaseHelper.HasMerchandise(), true))
                    storeAlerts.Add("showcase_empty");
                if (GameStateReader.Safe(() => ShowcaseHelper.IsShowCaseContainSeriousContraband(), false))
                    storeAlerts.Add("showcase_serious_contraband");
                if (GameStateReader.Safe(() => ShowcaseHelper.IsShowCaseContainSeriousStolen(), false))
                    storeAlerts.Add("showcase_serious_stolen");
                if (ps.garbageLevel >= 4)
                    storeAlerts.Add("garbage_high");
                if (GameStateReader.EstimateBurglaryChance(ps) > 0)
                    storeAlerts.Add("uninsured");
                if (ps.isVandalized)
                    storeAlerts.Add("vandalized");
                int day = StoreStation.Instance != null
                    ? GameStateReader.Safe(() => StoreStation.GetDayCounter(), StoreStation.Instance.dayCounter)
                    : 0;
                if (!ps.hasBusinessPermit && day >= 24)
                    storeAlerts.Add("permit_due");
                if (ps.storeClientManager != null && ps.storeClientManager.dayUntilInspection == 1)
                    storeAlerts.Add("inspection_imminent");
            }

            var showcaseBlackLamps = new JArray();
            if (emporium != null && emporium.showcaseElement != null && emporium.showcaseElement.childItems != null)
            {
                for (int i = 0; i < emporium.showcaseElement.childItems.Count; i++)
                {
                    GameItem item = emporium.showcaseElement.childItems[i];
                    if (item == null) continue;
                    if (string.Equals(item.identifier, BlackLampHelper.BLACK_LAMP_ID, StringComparison.OrdinalIgnoreCase))
                    {
                        string t = GameStateReader.Safe(() => BlackLampHelper.GetTarget(item), null);
                        showcaseBlackLamps.Add(new JObject
                        {
                            ["uniqueId"] = item.uniqueId,
                            ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                            ["target"] = t,
                            ["activeChance"] = !string.IsNullOrEmpty(t) ? GameStateReader.Safe(() => BlackLampHelper.GetChanceForTarget(t), 0) : 0,
                            ["lampCount"] = !string.IsNullOrEmpty(t) ? GameStateReader.Safe(() => BlackLampHelper.GetLampCountForTarget(t), 0) : 0
                        });
                    }
                }
            }

            return new JObject
            {
                ["activatableItems"] = activatable,
                ["undeployedSpecialItems"] = undeployedSpecial,
                ["machineAlerts"] = machineAlerts,
                ["exchangeReady"] = exchangeReady,
                ["wildAffordable"] = wildAffordable,
                ["storeAlerts"] = storeAlerts,
                ["blackLampSummary"] = GameStateReader.ReadBlackLampSummary(),
                ["showcaseBlackLamps"] = showcaseBlackLamps
            };
        }

        private static void CollectReadyBarters(List<ExchangeBarter> list, bool isPromo, JArray dest)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                ExchangeBarter b = list[i];
                if (b == null) continue;
                if (GameStateReader.Safe(() => b.CanAccept(), false))
                {
                    dest.Add(new JObject
                    {
                        ["identifier"] = b.identifier,
                        ["isPromotional"] = isPromo || b.isPromotional,
                        ["canPay"] = GameStateReader.Safe(() => b.CanPay(false), false)
                    });
                }
            }
        }
    }
}

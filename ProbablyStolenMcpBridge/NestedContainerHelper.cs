using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ProbablyStolenMcpBridge
{
    public static class NestedContainerHelper
    {
        public static readonly string[] GunSlotNames =
        {
            "stock",
            "rail",
            "magazine",
            "underbarrel",
            "barrel",
            "special1",
            "special2",
            "special3"
        };

        /// <summary>
        /// Safe wrapper around GraphUtils.TryAcceptAll, which returns REMAINING unaccepted units
        /// (0 on full transfer OR null inputs!). Always null-checks first and computes moved = req - remaining.
        /// </summary>
        public static bool SafeTryMove(
            GraphNodeStorage dest,
            GameItem item,
            int amount,
            out int moved,
            out int remaining)
        {
            moved = 0;
            remaining = 0;
            if (dest == null || item == null)
            {
                return false;
            }

            int req = amount < 0 ? item.unitCount : Math.Min(amount, item.unitCount);
            if (req <= 0)
            {
                return false;
            }

            remaining = GraphUtils.TryAcceptAll(dest, item, req);
            moved = req - remaining;
            if (moved < 0)
            {
                moved = 0;
            }
            return moved > 0;
        }

        /// <summary>
        /// Expels item from prevInv and moves into dest, rolling back to prevInv ONLY when moved == 0.
        /// </summary>
        public static bool SafeMoveWithRollback(
            GameInventory prevInv,
            GraphNodeStorage dest,
            GameItem item,
            int amount,
            out int moved,
            out int remaining)
        {
            moved = 0;
            remaining = 0;
            if (dest == null || item == null)
            {
                return false;
            }

            int req = amount < 0 ? item.unitCount : Math.Min(amount, item.unitCount);
            if (req <= 0)
            {
                return false;
            }

            bool fullStack = req >= item.unitCount;
            if (fullStack && prevInv != null)
            {
                prevInv.Expel(item);
            }

            remaining = GraphUtils.TryAcceptAll(dest, item, req);
            moved = req - remaining;
            if (moved <= 0)
            {
                moved = 0;
                if (fullStack && prevInv != null)
                {
                    GraphUtils.TryAcceptAll(prevInv, item, item.unitCount);
                }
                return false;
            }
            return true;
        }

        public static List<GameInventory> GetSubInventories(GameItem container)
        {
            if (container == null || container.contentWindow == null)
            {
                return new List<GameInventory>();
            }
            List<GameInventory> list = GraphUtils.FindChildrenType<GameInventory>(container.contentWindow);
            return list ?? new List<GameInventory>();
        }

        public static List<GameSlotInventory> GetGunSlots(GameItem gun)
        {
            if (gun == null || gun.contentWindow == null)
            {
                return new List<GameSlotInventory>();
            }
            List<GameSlotInventory> slots = GraphUtils.FindChildrenType<GameSlotInventory>(gun.contentWindow);
            return slots ?? new List<GameSlotInventory>();
        }

        public static int ResolveGunSlotIndex(string slotNameOrIndex)
        {
            if (string.IsNullOrWhiteSpace(slotNameOrIndex))
            {
                return -1;
            }
            string s = slotNameOrIndex.Trim().ToLowerInvariant();
            if (int.TryParse(s, out int idx))
            {
                return idx >= 0 && idx < GunSlotNames.Length ? idx : -1;
            }
            for (int i = 0; i < GunSlotNames.Length; i++)
            {
                if (GunSlotNames[i] == s)
                {
                    return i;
                }
            }
            return -1;
        }

        public static JObject BuildNestedSnapshot(Dictionary<string, string> query)
        {
            if (EmporiumEntry.Instance == null)
            {
                return new JObject
                {
                    ["ok"] = false,
                    ["error"] = "EmporiumEntry not available"
                };
            }

            string rootFilter = "all";
            if (query != null && query.TryGetValue("root", out string rf) && !string.IsNullOrEmpty(rf))
            {
                rootFilter = rf.Trim().ToLowerInvariant();
            }
            bool onlyContainers = false;
            if (query != null && query.TryGetValue("onlyContainers", out string oc)
                && (oc == "1" || string.Equals(oc, "true", StringComparison.OrdinalIgnoreCase)))
            {
                onlyContainers = true;
            }

            EmporiumEntry emp = EmporiumEntry.Instance;
            var containers = new JArray();
            var visited = new HashSet<int>();

            AddRootGrid(containers, visited, "storage", emp.invElement, rootFilter, onlyContainers);
            AddRootGrid(containers, visited, "showcase", emp.showcaseElement, rootFilter, onlyContainers);
            AddRootGrid(containers, visited, "front_counter", emp.frontInvinvElement, rootFilter, onlyContainers);
            AddRootGrid(containers, visited, "back_counter", emp.backInvinvElement, rootFilter, onlyContainers);
            AddRootGrid(containers, visited, "back_counter_extra", emp.backInvinvElementCounter, rootFilter, onlyContainers);
            AddRootGrid(containers, visited, "hidden", emp.hiddenElement, rootFilter, onlyContainers);
            AddRootGrid(containers, visited, "afterhour", emp.afterhourInventory, rootFilter, onlyContainers);

            AddRootFixture(containers, visited, "dossier", emp.dossier, rootFilter, onlyContainers);
            AddRootFixture(containers, visited, "trashcan", emp.trashcan, rootFilter, onlyContainers);
            AddRootFixture(containers, visited, "vending_machine", emp.vendingMachineElement != null ? emp.vendingMachineElement.childItem : null, rootFilter, onlyContainers);
            AddRootFixture(containers, visited, "vending_fountain", emp.vendingFountainElement != null ? emp.vendingFountainElement.childItem : null, rootFilter, onlyContainers);

            return new JObject
            {
                ["ok"] = true,
                ["root"] = rootFilter,
                ["posterPulled"] = StorePoster.Instance != null && StorePoster.Instance.isPulled,
                ["count"] = containers.Count,
                ["containers"] = containers
            };
        }

        private static bool MatchesRoot(string rootName, string filter)
        {
            if (filter == "all") return true;
            if (filter == "counters")
            {
                return rootName == "front_counter" || rootName == "back_counter" || rootName == "back_counter_extra";
            }
            if (filter == "vending")
            {
                return rootName == "vending_machine" || rootName == "vending_fountain";
            }
            return string.Equals(rootName, filter, StringComparison.OrdinalIgnoreCase);
        }

        private static void AddRootGrid(
            JArray output,
            HashSet<int> visited,
            string rootName,
            GameGridInventory grid,
            string rootFilter,
            bool onlyContainers)
        {
            if (grid == null || grid.childItems == null || !MatchesRoot(rootName, rootFilter))
            {
                return;
            }
            for (int i = 0; i < grid.childItems.Count; i++)
            {
                InspectNestedItem(output, visited, rootName, grid.childItems[i], onlyContainers, 0);
            }
        }

        private static void AddRootFixture(
            JArray output,
            HashSet<int> visited,
            string rootName,
            GameItem fixtureItem,
            string rootFilter,
            bool onlyContainers)
        {
            if (fixtureItem == null || !MatchesRoot(rootName, rootFilter))
            {
                return;
            }
            InspectNestedItem(output, visited, rootName, fixtureItem, onlyContainers, 0);
        }

        private static void InspectNestedItem(
            JArray output,
            HashSet<int> visited,
            string rootName,
            GameItem item,
            bool onlyContainers,
            int depth)
        {
            if (item == null || depth > 5 || !visited.Add(item.uniqueId))
            {
                return;
            }

            List<GameInventory> subInvs = GetSubInventories(item);
            if (subInvs.Count == 0)
            {
                return;
            }

            bool isSmugglerBay = GameStateReader.Safe(() => ContrabandHelper.IsSmugglerBay(item), false);
            bool isBlocksInspection = GameStateReader.Safe(() => ContrabandHelper.IsBlockSearchContainer(item), false);
            bool isGun = GameStateReader.Safe(() => item.IsGameItemType("WEAPON") || item.IsTag("ADV_GUN_TAG"), false);
            bool isServiceGun = GameStateReader.Safe(() => GunHelper.IsServiceGun(item), false);

            var subInvArray = new JArray();
            for (int s = 0; s < subInvs.Count; s++)
            {
                GameInventory sub = subInvs[s];
                if (sub == null)
                {
                    continue;
                }

                string kind = sub is GameSlotInventory ? "slot" : "grid";
                string slotLabel = null;
                if (isGun && sub is GameSlotInventory && s < GunSlotNames.Length)
                {
                    slotLabel = GunSlotNames[s];
                }

                var itemsArr = new JArray();
                if (!onlyContainers && sub.childItems != null)
                {
                    for (int k = 0; k < sub.childItems.Count; k++)
                    {
                        GameItem child = sub.childItems[k];
                        if (child == null)
                        {
                            continue;
                        }
                        itemsArr.Add(new JObject
                        {
                            ["uniqueId"] = child.uniqueId,
                            ["identifier"] = child.identifier,
                            ["name"] = GameStateReader.Safe(() => child.GetDisplayName(true), child.identifier),
                            ["unitCount"] = child.unitCount,
                            ["apparentValue"] = GameStateReader.Safe(() => child.GetCurrentValue(true, true, true, false, 0), child.unitValue),
                            ["trueValue"] = GameStateReader.Safe(() => child.GetCurrentValue(false, true, true, false, 0), child.unitValue),
                            ["isContraband"] = GameStateReader.Safe(() => ContrabandHelper.IsContraband(child), false),
                            ["isStolen"] = GameStateReader.Safe(() => StolenHelper.IsStolenItem(child), false),
                            ["isConcealed"] = GameStateReader.Safe(() => ContrabandHelper.IsConcealedFromInspection(child), false),
                            ["hasNested"] = child.contentWindow != null
                        });

                        if (child.contentWindow != null)
                        {
                            InspectNestedItem(output, visited, rootName, child, onlyContainers, depth + 1);
                        }
                    }
                }
                else if (sub.childItems != null)
                {
                    for (int k = 0; k < sub.childItems.Count; k++)
                    {
                        GameItem child = sub.childItems[k];
                        if (child != null && child.contentWindow != null)
                        {
                            InspectNestedItem(output, visited, rootName, child, onlyContainers, depth + 1);
                        }
                    }
                }

                var subObj = new JObject
                {
                    ["subInvIndex"] = s,
                    ["kind"] = kind,
                    ["itemCount"] = sub.childItems != null ? sub.childItems.Count : 0
                };
                if (slotLabel != null)
                {
                    subObj["gunSlot"] = slotLabel;
                }
                if (!onlyContainers)
                {
                    subObj["items"] = itemsArr;
                }
                subInvArray.Add(subObj);
            }

            output.Add(new JObject
            {
                ["root"] = rootName,
                ["depth"] = depth,
                ["uniqueId"] = item.uniqueId,
                ["identifier"] = item.identifier,
                ["name"] = GameStateReader.Safe(() => item.GetDisplayName(true), item.identifier),
                ["isSmugglerBay"] = isSmugglerBay,
                ["blocksInspection"] = isBlocksInspection,
                ["isGun"] = isGun,
                ["isServiceGun"] = isServiceGun,
                ["isMachine"] = ExtendedStateReader.IsMachineItem(item),
                ["subInventories"] = subInvArray
            });
        }
    }
}

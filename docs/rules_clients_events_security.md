# 《深空当铺 / Probably Stolen》顾客、对话、鉴宝、安保、事件与夜生活技术规范

> **来源**：只读反编译 `Assembly-CSharp.dll`（Unity `2021.3.45f2` Mono，`GAME_VERSION = 1.0.2.2` / `VERSION 102-Rev2`，`ModScanner.VERSION = 6`）。  
> **覆盖范围**：顾客队列、对话与响应窗口、视觉检验/赝品/估价/扫描仪/称重、安保/通缉/搜查/贿赂/枪战/义体人、派系行动与世界事件、电话/订单/配给站/黑市交易/刮刮卡/夜生活/拾荒/远征/文档阅读器。  
> **ModScanner 零反射原则**：`ModScanner`（v6）严禁外部反射、禁止触碰 `GuardTypeNames`、禁止 Harmony `Transpiler`/`TargetMethod` 重定向，v1.0 桥接 Mod 仅允许 `network` 权限与**纯 PUBLIC C# API 访问**。下文所有系统均明确标注 **PUBLIC 安全路径** 与 **PRIVATE 禁区 / 常见坑点**。

---

## 目录

1. [顾客与队列系统（Customer & Queue）](#1-顾客与队列系统customer--queue)
2. [对话与响应窗口系统（Dialogue & Response Window）](#2-对话与响应窗口系统dialogue--response-window)
3. [检验、赝品、估价、扫描仪与称重（Inspection, Appraisal & Scanners）](#3-检验赝品估价扫描仪与称重inspection-appraisal--scanners)
4. [安保、通缉、搜查、贿赂、枪战与义体人（Security, Wanted & Shootout）](#4-安保通缉搜查贿赂枪战与义体人security-wanted--shootout)
5. [派系行动、世界事件、报纸与破坏（Factions, Operations & Events）](#5-派系行动世界事件报纸与破坏factions-operations--events)
6. [电话、订单、配给站、交易、刮刮卡、夜生活与文档 UI](#6-电话订单配给站交易刮刮卡夜生活与文档-ui)
7. [ModScanner 约束与跨系统 PRIVATE 禁区速查表](#7-modscanner-约束与跨系统-private-禁区速查表)

---

## 1. 顾客与队列系统（Customer & Queue）

### 1.1 `StoreClientManager`：每日顾客生成流水线与冷却机制

每日开店（`PlayerStore.BeginDay` -> `StoreClientManager.GenerateClient()`）按**严格固定顺序**向 `clientStack`（`public List<StoreClient>`）压入当日顾客：

1. 重置 `isAugSpawnHandledToday = false`，调用 `StorylineSchedule.Resolve(dayCounter)`、`StoreClientData.MigrateEleanorBail(dayCounter)`。
2. `HandleDebugClient()` -> `ModHook.FireOnGenerateCustomerVeryEarly`。
3. `HandleShowCaseSecurity()`：若展示柜含严重违禁品（`Mid/High/Critical`）或严重赃物，**立刻**插队一名 `CreateInspectionClient(personality: 0, fromShowcase: true)`。
4. `HandleImportantScriptedClient()` -> `HandleWildBailout()` -> `HandleCartelClient()` -> `HandleEleanorEarlyClient()`。
5. `HandleShowcaseClient()`：需 `skipIntro || dayCounter != 1` 且 `GetCurrentStoreAttractiveness() >= 100`（`MINIMUM_ATT_DISPLAY_CASE`），调用 `ShowcaseHelper.HandleDisplayCase()`。
6. `HandleChemicalFeedbackClient()` -> `HandleSkipClient()` -> `HandleAlwayClient()` -> `HandleClientFromEvent()` -> `HandleClientFromIntro()`。
7. `HandleInspectionClient()`（详见 4.3）。
8. `ModHook.FireOnGenerateCustomerEarly` -> `HandleSupplierClient()`（第 7 天固定生成 `CreateSupplierIntro`，此后每逢 `dayCounter % 7 == 0` 生成 `CreateSupplier`）。
9. `HandleContentUnlockClient()` -> `HandleCharacterLine()` -> `HandleExpeditionClient()` -> `HandleInformationClient()` -> `HandleInventorClient()` -> `HandleMinorClient()` -> `HandleXmasClient()`。
10. `ModHook.FireOnGenerateCustomerNormal`。
11. `HandleAugClient(isEarlyCall: true)`（50% 概率跳过早插，留待第 14 步后插）-> `HandleWantedClient()` -> `HandleNormalClient()` -> `HandleAugClient(isEarlyCall: false)`。
12. `ModHook.FireOnGenerateCustomerLate` -> `HandlePerkClient()` -> `HandleMarketClient()` -> `HandleServiceClient()` -> `HandleSawyerCrewClient()` -> `HandleEleanorUncleClient()` -> `CheckRentDay()` -> `ClientGenCheck()` -> `HandleJohnSmithVandalVisit()` -> `LouBombHelper.QueueVisit` -> `LouOperativeHelper.QueueVisits` -> `ModHook.FireOnGenerateCustomerVeryLate`。

#### 核心常量与门槛

| 常量名 | 值 | 作用 |
|---|---:|---|
| `DAY_UNTIL_NORMALE_CLIENT_SPAWN` | `13` | 非 `skipIntro` 时，第 1~13 天不生成普通随机顾客（只走展示柜预测 + 剧情） |
| `DAY_UNTIL_INTEL_CLIENT_SPAWN` | `13` | 情报贩子（`shadyCustomerInformation`）第 14 天起刷；`>=7` 天必出，`>=4` 天每日 25% 概率 |
| `DAY_UNTIL_MINOR_CLIENT_SPAWN` | `8` | 非无尽模式下，支线小角色在有效天数 `d = day - (skipIntro ? 0 : 8)`：`3..7` 必出 1 人，`8..15` 50%，`16..25` 25%，`>25` 10% |
| `MINIMUM_ATT_DISPLAY_CASE` | `100` | 展示柜招客最低吸引力 |
| `ONE/TWO/THREE_NORMAL_ATT_THRESHOLD` | `200 / 250 / 500` | 普通顾客数量 +1 / +2 / +3 门槛 |
| `RICH_CUSTOMER_400/650_THRESHOLD` | `400 / 650` | `GetAttractivenessTier()` 档位（`0: <400`，`1: 400..649`，`2: >=650`） |
| `EXTRA_BUDGET_10..100_THRESHOLD` | `300/450/600/750/900` | 顾客预算额外加成 `+10%/+25%/+50%/+75%/+100%` |
| `WANTED_BASE_CHANCE / PER_DAY / GUARANTEED` | `4 / 2 / 16` | 通缉犯日刷新率公式 |
| `WILD_BAILOUT_DECLINE/TOLERANCE/WINDOW` | `5 / 2 / 7` | 资金连续下滑救助触发窗口（非 RockBottom 且 Wild 电话 `Regular`） |

#### 吸引力 -> 顾客数 / 富客档位 / 预算精确公式

1. **普通顾客名额 `GetNormalCustomerCount()`**：
   ```csharp
   int count = 0;
   if (IsPerkUnlocked("LLPOORREVIEWS")) count -= 1; // 100% 触发
   if (IsPerkUnlocked("LLREFERAL"))     count += 1; // 100% 触发
   if (!isVandalized) {
       if (att >= 200) count += 1;
       if (att >= 250) count += 1;
       if (att >= 500) count += 1;
   }
   if (StartingPerk.IsPrimeRealEstate()) count += 1;
   if (healthData.wentToAfterhoursLastNight && !StartingPerk.IsShortSleeper()) count -= 1;
   return Mathf.Clamp(count, 0, 6);
   ```
   > **关键规则**：店铺处于涂鸦破坏状态（`PlayerStore.isVandalized == true`）时，**吸引力带来的全部 +3 名额直接归零**！`HandleNormalClient()` 先按 `ShowcaseHelper.GetDisplayCasePrediction()` 掷骰占用名额（上限 `count`），剩余名额若当日已排入通缉犯（`isTodayWantedQueued`）再减 1，最后调用 `PickClient()` 补齐随机顾客。

2. **随机顾客派系抽选 `ComputeClientType()`**：遍历 `StoreClientList.factionPools`（`RandomClientPool`），依次调用 `RollChance()`，全部未命中则回落至 `"FACTION_LOWER_LEVEL"`。各派系概率公式：
   - **黑市（`GetBlackMarketClientChance`）**：基础 `10%`；`rep < 0` 减 3；`rep < 25` 再减 3（即 `<0` 为 `4%`，`0..24` 为 `7%`）；`rep >= 25` 加 4（`14%`）；`rep >= 50` 再加 3（`17%`）。
   - **上层（`GetUpperLevelClientChance`）**：基础 `8%`；解锁 `UL_TOURISTTRAP` 减 3；`rep >= 25` 加 4；`rep >= 50` 再加 3。
   - **革命军（`GetRevolutionClientChance`）**：若解锁 `REV_BLACKLISTED` 直接返回 `0%`；否则 `rep >= 50` 为 `9%`，`>= 25` 为 `6%`，`>= 0` 为 `3%`，`< 0` 为 `2%`。
   - 命中派系后调用 `StoreClientList.GetRandomClientPool(faction).Pick(GetAttractivenessTier())`，每个 `RandomClientPool.Entry` 含 `tierWeights[3]`，对应吸引力 `<400 / 400..649 / >=650` 三档权重（高吸引力显著提高高预算/富客权重）。`PickClient()` 最多重试 50 次寻找 `IsClientValid` 顾客，若非下层仍无合法顾客则回退至全派系池重试 50 次。

3. **顾客预算加成 `StoreClient.ApplyBudgetModifier()`**（全项基于初始 `baseBudget` **加法叠加**，非连乘）：
   - `UL_TOP_REVIEW` 声望特权：`+25%`
   - `SEC_RELIABLE_VENDOR` 声望特权：`+50%`
   - 开局特质 `Sycophant` 且为 `FACTION_UPPER_LEVEL`：`+10%`
   - Wild Network 背书等级 `NetworkUpgrade.GetEndorsementTier() * 25%`
   - 吸引力档位（互斥取最高）：`>=900: +100%`；`>=750: +75%`；`>=600: +50%`；`>=450: +25%`；`>=300: +10%`。

#### 冷却与准入过滤

- **`clientTracker`**（`Dictionary<string, int>`）：记录每个 `identifier` 剩余冷却天数。
  - 若 `storeClient.cooldownStartsOnArrival == false`（默认）：在 `AddClient`/`PickClient` 调用 `TrackClient` 时立即写入 `cooldown`。
  - 若 `cooldownStartsOnArrival == true`：延迟到顾客实际到店 `TrackClientVisit` 时写入（同时累加 `permanentClientTracker[id]` 历史来访次数）。
  - 每日 `HandleNormalClient()` 开头执行 `UpdateTracker()` 将所有 `> 0` 的冷却值减 1。
- **`IsClientValid(StoreClient)`** 过滤顺序：
  1. `IsClientBlockedByBannedCommissary`（开局特质禁用配给站时屏蔽 `scavStamp`）
  2. `IsClientBlockedByPopCulture`（选项关闭流行文化彩蛋时屏蔽 `POP_CULTURE_CLIENT_IDS`；`AddClient` 中还会调用 `HoldBackPopCultureClient` 将其暂存进 `futurStoreClientIdQueue`）
  3. `IsClientBlockedBySpecialist`（专精模式屏蔽不相关顾客）
  4. `OutOfStockSignHelper.IsRandomClientTurnedAway(id)`（缺货牌劝退）
  5. `IsClientOnCooldown(storeClient)`（`clientTracker[id] > 0`）
  - 此外 `AddClient` 还额外拦截 `IsClientBlockedByKnownSnitch`。

---

### 1.2 `StoreClient`、`StoreClientInstance` 与多类型顾客行为

#### 17 种顾客意图（`StoreClient.ClientIntent`）

| 枚举值 | 名称 | 典型行为与 `IsClientBusinessDone` 判定 |
|---:|---|---|
| 0 | `UNDEFINED` | 默认未分类，返回 `false` |
| 1 | `BUY` | 买家：`useClientBudget && GetBudget() <= 0` 时视为完成 |
| 2 | `SELL` | 卖家：`!IsCurrentClientStillHaveThingToSell()`（检查 `StockPageHelper.HasHeldStock`、前柜台与后柜台是否还有非玩家拥有物品）时视为完成 |
| 3 | `SELLNBUY` | 先卖后买/双向交易：始终返回 `false`（可手动送客） |
| 4 | `INSPECTION` | 安保搜查官 |
| 5 | `DIALOGUE` | 纯对话/剧情/宣判官 |
| 6 | `BARTER` | 以物易物（详见 `BarterOffer`），`IsClientBusinessDone` 返回 `true`（靠对话/成交按钮推进） |
| 7 | `RENT` | 房东收租 / 买断谈判 |
| 8 | `LOAN_SHARK` | 高利贷讨债 |
| 9 | `SPECIAL` | 特殊事件访客 |
| 10 | `INFORMATION_DEALER` | 情报贩子（`StoreClientListInformation`），返回 `true` |
| 11 / 12 | `PROCUREMENT_OFFER` / `PROCUREMENT_COLLECT` | 采购下单 / 采购收货（`ProcurementData`），返回 `true` |
| 13 | `WHOLESALE` | 批发商（`isOfferWholesale`, `wholesaleDiscount`） |
| 14 | `APPRAISAL_SERVICE` | 鉴宝估价顾客（`AppraisalServiceHelper`） |
| 15 | `GUNSMITH` | 定制枪械订单顾客（`GunOrderData`），返回 `true` |
| 16 | `EXPEDITION` | 远征/雇佣兵相关，返回 `true` |

#### 买家收货校验与多样性规则（`IsClientRefusingItem` & `IsClientBuyingThisItem`）

玩家把商品放到柜台卖给买家时，`StoreClient.IsClientRefusingItem(item, ignoreContents)` 按以下 **10 条硬规则**逐一拒收：
1. 物品含 `NOT_FOR_RESALE` 标签；
2. `clientBlackIdList.Contains(item.identifier)`；
3. 物品任一 `GameItemType` 命中 `clientBlackTagList`；
4. `noAcceptingContraband && ContrabandHelper.IsContraband(item)`；
   - 注：`CompleteClientCreation` 中自动设定：`isSecurity` 强制 `true`；含 `SCAV` 标签按 `GetScavNoAcceptContrabandChance()` 掷骰；含 `LOWER_LEVEL_CITIZEN` 标签 35% 概率 `true`；非 `BUY`/`SELLNBUY` 清为 `false`；若 `AcceptingContrabandOverride == true` 则强制覆盖为 `false`。
5. **`isRequireVariety && IsItemInVarietyList(item)`**：只要玩家卖过同 `identifier` 的物品，`TrackItemVariety` 会将该 `identifier` 记入 `varietyTrackingList`，后续再放同 ID 物品**直接拒收**！（这就是实盘中 `sell_all` 把同类重复食物留在柜台上的精确原因）。同时 `SetVariety()` 会在物品放上柜台时附加 `VarietyBuyerBonus` 特性，拿走时移除。
6. 含化学纯度（`ChemicalProductHelper.HasChemicalPurity`）但不满足 `WillAcceptNarcotic(item, acceptedChemicalProductGrade)`；
7. 危险废物（`GeneralHelper.IsHazardousWaste`）；
8. `refusesHazardousWaterLabel && WaterFeatureHelper.IsLabelledHazardousWater(item)`；
9. `IsRefusingLuxuryItem(item)`：若物品带 `LUXURY_ITEM` 标签，且顾客买单列表含 `"WATER"` 但派系**既不是** `FACTION_TOURIST` 也**不是** `FACTION_UPPER_LEVEL`，则拒收并触发 `"dialogue_no_luxury"`；
10. **容器递归校验**：若 `!ignoreContents && !LockHelper.IsCurrentlyLocked(item) && item.contentWindow != null && !item.IsTag("ADV_GUN_TAG")`，容器内**每一件子物品**都必须通过 `IsClientBuyingThisItem(child)`，否则整件拒收。

通过拒收检查后，满足以下任一即愿买：`clientBuyingTagList` 含 `"ALL_TYPE"`；`clientBuyingIdList` 含 `identifier`；`clientBuyingTagList` 含 `"ALL_TYPE_EXCEPT_CONTRABAND"` 且不带 `"CONTRABAND"` 标签；匹配 `clientBuyingTagList` 任一标签；或 `willAcceptItemPreference(item) == true`。预算检查 `HasBudgetLeftToBuy(item)` 校验 `!useClientBudget || item.GetNegociatedValue() <= clientBudget`。

#### 顾客拆穿物品缺陷（`CanClientExposeAnyFeatureDeep`）

- `CompleteClientCreation` 为不同派系绑定不同拆穿能力函数（`ClientCanExposeFunc`：`Scav` / `LL`+`BM` / `Tourist` / `Sec` / `UL` / `Basic`）。
- 物品放上称重台或成交前（`PlayerStore.TryReinspectBeforeSale`）执行 `CanClientExposeAnyFeatureDeep`，检查本体及 `GetInspectableChildren` 全部子物品的未揭露特性和弹药盒校验（`AmmoBoxHelper`），触发则执行 `InspectItemDeep` 并更新报价。

#### 以物易物与采购单数据结构

- **`BarterOffer`**：含 `List<BarterCondition> conditions`、`List<Action> offerSets`（多组可选方案，支持 `ShowSetByOffset(offset)` 翻页）、`isFreeReward`、`IsConditionAcceptabled()`、`IsBarterAcceptable()`、`OnBarterAccepted()`。每条 `BarterCondition` 按 `requiredItemId` / `requiredItemTag` 及 `blacklistedConditionId` 校验。
- **`ProcurementData`**：含 `initialReward`（定金）、`finalReward`（尾款）、`day`（剩余天数）、`clientName`、`descriptionOffer`/`descriptionCollect`。`CreateSlip()` 生成带 `PROCUREMENT_HEADER` / `PROCUREMENT_CLIENT_NAME` / `PROCUREMENT_ORDER_BODY` / `PROCUREMENT_FINAL_REWARD` / `PROCUREMENT_DAY` 标签的订单凭条（由 `PaperUIManager.OpenSlipUI` 展示）。

---

### 1.3 全量 27 个 `StoreClientList*` 分类目录

| 类别 | 类名 | 公有静态构造数 | 职责说明 |
|---|---|---:|---|
| 字典/池 | `StoreClientListDict`, `StoreClientList`, `StoreClientUniqueList` | 3 / 72 / — | ID->构造器工厂与名称缓存；通用随机池 `GetRandomClientPool`、房东/高利贷/巡检/基础买卖家；唯一剧情角色 |
| 分级通用 | `StoreClientListTier`, `StoreClientListTierSubstance`, `StoreClientListTierWeapon` | 31 / 3 / 6 | T1~T3 水/食物/医疗/材料/日用/违禁药品/武器买家 |
| 交易特化 | `StoreClientListBarter`, `StoreClientListProcurement`, `StoreClientListSupplier`, `StoreClientListWater`, `StoreClientListGun`, `StoreClientListAppraisal` | 8 / 2 / 29 / 6 / 27 / 3 | 易物、护士/技师采购、啤酒/采矿/化工/医药供应商、水商、枪械定制、鉴宝顾客与晋升官 |
| 市场事件 | `StoreClientListEvent`, `StoreClientListShortage`, `StoreClientListSurplus`, `StoreClientListInformation`, `StoreClientListInformationDialog` | 15 / 5 / 5 / 4 / 7 | 特定事件顾客、五大类紧缺/过剩顾客、情报贩子与 7 类谣言对话 |
| 派系势力 | `StoreClientListCartel`, `StoreClientListChurch`, `StoreClientListRev`, `StoreClientListSecurity`, `StoreClientListMorning` | 9 / 10 / 4 / 4 / 4 | 卡特尔供货/线人/伤兵、教会、革命军、安保宣判/吊销许可/义体清零官、晨间四大派系头目 |
| 剧情支线 | `StoreClientListStory`, `StoreClientListSpec`, `StoreClientListMinor`, `StoreClientListWanted` | 48 / 25 / 25 / 26 | 主线/导师/Sawyer/Georgio/Lun/Eleanor/Nellis/Serpico、专家/打折/模块商、支线小人物、通缉犯（含 Butcher/Lou 支线） |
| 废弃/空 | `StoreClientListUnused`, `StoreClientListCommand` | 17 / 0 | 预告片/测试/废弃客户（Billy1~3、DebugClient）及空壳类 |

- **主线锚点（`StoreClientData` 常量）**：`GEORGIO=6`，`LUN=11`，`NELLIS=21`，`ELEANOR=23`，`SERPICO=40`。另含 Butcher（狩猎开销 `500`、破坏延迟 `7` 天）、Lou（诱导现金 `75`、截止 `14` 天、勒索最低 `500`、特工预付/赏金 `750/750`、陷阱价值 `500`）、Eleanor（保释金 `500` 或安保声望 `>=40` 担保、侦探费 `800`、U 盘赏金 `300`）等全套持久化字段。

---

### 1.4 顾客系统 PUBLIC API 与 PRIVATE 禁区

- **PUBLIC 安全读取/调用路径**：
  - `PlayerStore.Instance.storeClientManager` -> `clientStack`（当日剩余队列）、`clientTracker`（冷却字典）、`permanentClientTracker`（历史次数）、`dayUntilInspection`、`daySinceWantedWasQueued`、`isTodayWantedQueued`、`GetNormalCustomerCount()`、`GetAttractivenessTier()`、`IsClientOnCooldown(id)`、`GetBlackMarketClientChance()`/`GetUpperLevelClientChance()`/`GetRevolutionClientChance()`。
  - `PlayerStore.Instance.currentClientInstance` -> `GetClientBlueprint()`（返回 `StoreClient`）、`StoreClientInstance.IsClientBusinessDone(inst)`、`StoreClientInstance.IsCurrentClientStillHaveThingToSell()`。
  - `StoreClient` 几乎全部核心状态均为 `public`：`identifier`、`displayName`、`clientFaction`、`clientIntent`、`GetBudget()`（用此方法读预算！）、`useClientBudget`、`dismissable`、`arrestable`、`nonDismissableArrestable`、`nonShootable`、`forceShootable`、`survivesShot`、`isWanted`、`isStealthWanted`、`wantedPosterId`、`isSecurity`、`isAug`、`augTier`、`isAugScanned`、`augIdleTell`、`isRequireVariety`、`varietyTrackingList`、`noAcceptingContraband`、`clientBuyingTagList`/`clientBuyingIdList`/`clientBlackTagList`/`clientBlackIdList`、`barterOffer`、`procurementData`、`gunOrderData`、`CanReport()`、`IsClientBuyingThisItem(item)`、`IsClientRefusingItem(item, false)`、`HasBudgetLeftToBuy(item)`。
  - `StoreClientMono.Instance` -> `IsMoving()`；`ClienteleUIManager.Instance` -> `panel`、`OpenUI()`/`CloseUI()`/`RefreshUI()`。
- **PRIVATE 禁区（禁止反射）**：
  - `StoreClient.clientBudget`（`private int`，必须用 `public int GetBudget()`！）
  - `StoreClient.willAcceptItemPreference`（`private Func<GameItem, bool>`，有 `public willAcceptItem` 属性代理）
  - `StoreClientInstance.storeClient` / `gridInv`（`private`，用 `GetClientBlueprint()`）
  - `StoreClientMono.idleSuppressed` / `idleShakeHorizontal` / `walkingIn` / `fadeMode`（`private`，判定移动只用 `IsMoving()`，判定 Aug 动作破绽读取 `StoreClient.augIdleTell` 即可，注：`Default` 时 25% Freeze / 5% Seizure 是仅存 `StoreClientMono` 私有字段的视觉表现）
  - `StoreClientManager.AUG_DISGUISE_CHANCE`（`private const = 80`）、`ComputeInspectionCooldownRange` / `IsClientQueued` / `AddAugClient`（`private`）

---

## 2. 对话与响应窗口系统（Dialogue & Response Window）

### 2.1 `DialogUIManager` 与 `Dialogue` 状态机

#### 优先级与抢占规则

`Dialogue` 定义 3 档默认常量（也可手工设为 7，如逮捕/枪战宣读）：
- `IMPORTANT_PRIORITY = 6`
- `DEFAULT_PRIORITY = 5`
- `REACTION_PRIORITY = 4`

`StartDialogue(Dialogue dialogue, bool forcedStart)` 抢占判定：
1. 若当前无对话，直接启动。
2. 若当前有对话：仅当 `dialogue.priority > currentDialog.priority`，**或** `forcedStart == true`，**或**（`isWaitingForManualAdvance == true && !HasPendingChainConsequence(currentDialog)`）时才允许覆盖，否则返回 `false` 拒绝启动。
3. 每次启动递增 `conversationEpoch`（使旧协程自动失效），若 `startAction != null` 立即执行，按 `dialogue.title` 分发到：
   - `"PLAYER"` -> `DisplayerPlayerText`
   - `"SEC"` -> `DisplaySecText`
   - 其他 -> `DisplayClientText`（并用 `StoreClient.bubbleColor` 染色）
4. 所有展示文本经 `RemoveTag()`（保留 `<b>/<u>/<i>`，剥离其他富文本标签）存入 `PlayerStore.Instance.dialogHistory`（**最大 100 条**的 `Queue<string>`），并刷新 `RecorderUIManager`。

#### 推进与选项流转（`OnAdvancePressed` -> `OnCurrentTextDisplayed` -> `ContinueConversation`）

- **打字机播放中**（`IsAnyBubbleTyping()`）：调用 `OnAdvancePressed()` 会设置 `isSkipCurrentDialog = true`（非选项行）并调用 `SkipTypewriters()` 立刻显示全文。
- **文本显示完毕**（`OnCurrentTextDisplayed()`）：
  - 若 `endAction != null`，启动延时 `endActionDelay` 的协程并登记进 `scheduledEndActionLines`（执行 `ExecuteEndAction()`，内部防重入 `isEndActionExecuted`）。
  - 若 `IsChoice()`（`currentDialog.choices.Count > 0`）：延迟 `ScaleByDialogSpeed(0.85f) + GetTypewriterDelay()` 后调用 `DisplayChoice()` 激活 `dialogChoiceBubbles`。
  - 若 `IsCurrentDialogEnd()`：进入结束挂起状态（`isEndPending = true`），自动推进或再次按 `OnAdvancePressed()` 时触发 `FinishConversationNow()`（`EndConversation()` + 执行 `endAction` + `CheckOwned()`）。
  - 若有 `nextDialogue`：按 `EmporiumOption.autoNextDialog` 决定自动推进（`ScheduleAutoAdvance`）或等待手动推进（`isWaitingForManualAdvance = true`）。
- **选择分支**：点击选项气泡（`DialogChoiceBubble.OnDialogChoiceClick()`，每 `0.2s` 轮询 `IsChoiceEnabledAt` 刷新 `interactable`）-> 调用 `DialogUIManager.Instance.SelectChoice(index)`。
- **挂起与恢复**：枪战/掏枪等场景可调用 `PauseConversation()` 暂存当前对话，收枪且 `holsterResumesDialogue == true` 时调用 `ResumeConversation()` 恢复（`HasPausedConversation` 为 public 属性）。

### 2.2 `EmporiumEntry.responseWindow` 与 `StoreResponse`（物品网格选项窗）

某些非对话选项（如夜生活离开选择 `StoreResponse.ShowAfterhourResponse()`、补给箱开启 `StoreResponse.ShowSupplyCrateResponse(crate)`）不走 `DialogChoiceBubble`，而是使用 `EmporiumEntry` 的**网格选项窗**：
- 存在两套独立窗口（由 `StoreResponse.closable` 决定）：
  - 不可关闭：`responseWindow` + `responseInventory`（`24x12` 网格）
  - 可关闭：`responseWindowClosable` + `responseInventoryClosable`（`24x12` 网格，关闭回调自动调用 `HideResponseWindow()`）
- 选项通过 `EmporiumEntry.PrepChoice(...)` 构造为 `(GameItem choiceItem, Action choiceAction)` 二元组存入 `EmporiumEntry.Instance.choices`，通过 `GraphUtils.TryAcceptAll` 放入对应网格；点击/激活某选项物品时，回调 `FindChoiceAction(item)?.Invoke()`。
- **关键副作用**：`ShowResponseWindow` 会将 **`Interactable.isPaused = true` 且 `TooltipContainer.isPaused = true`**！`HideResponseWindow()` 会销毁选项物品、清空 `choices` 并恢复两个 `isPaused = false`。若未正确关闭会导致全场景交互暂停。

### 2.3 `DialoguePhoneUIManager`

电话对话完全独立于前台 `DialogUIManager`，使用 `DialoguePhoneUIManager.Instance`（无 `secBubble`、无 `PauseConversation`、无优先级抢占）。核心公开方法相同：`StartDialogue(Dialogue)`、`OnAdvancePressed()`、`SelectChoice(int)`、`IsChoice()`、`ContinueConversation()`、`EndConversation()`、`InterruptDialog()`、`GetCurrentDialog()`。

### 2.4 对话系统 PUBLIC API 与 PRIVATE 禁区

- **PUBLIC 安全路径**：
  - `DialogUIManager.Instance`：`currentDialog`、`dialogChoiceBubbles`、`isWaitingForManualAdvance`、`isSecMonologuePlaying`、`HasPausedConversation`、`IsChoice()`、`IsCurrentDialogEnd()`、`OnAdvancePressed()`、`SelectChoice(index)`、`ContinueConversation()`、`EndConversation()`、`InterruptDialog()`、`FlushScheduledEndActions()`、`ResumeConversation()`。
  - `Dialogue`：`title`、`plainText`、`priority`、`choices`、`nextDialogue`、`isEndActionExecuted`、`IsChoiceEnabledAt(index)`、`IsDisabled()`、`IsHidden()`。
  - `DialogChoiceBubble`：`index`、`TMP`、`IsInteractable()`、`OnDialogChoiceClick()`。
  - `EmporiumEntry.Instance`：`responseWindow`、`responseInventory`、`responseWindowClosable`、`responseInventoryClosable`、`choices`、`FindChoiceAction(item)`、`HideResponseWindow()`。
  - `DialoguePhoneUIManager.Instance`：`currentDialog`、`dialogChoiceBubbles`、`isWaitingForManualAdvance`、`IsChoice()`、`OnAdvancePressed()`、`SelectChoice(index)`。
- **PRIVATE 禁区**：
  - `DialogUIManager`：`isAutoAdvancePending`、`isEndPending`、`advanceSerial`、`conversationEpoch`、`pausedDialog`、`displayingUncompletedDialog`、`scheduledEndActionLines`（均为 `private`）。判断对话是否处于活跃/可推进态，直接用 `currentDialog != null` + `IsChoice()` + `OnAdvancePressed()`（该函数内部自动处理打字机跳过、`isEndPending` 与手动/自动推进！）。

---

## 3. 检验、赝品、估价、扫描仪与称重（Inspection, Appraisal & Scanners）

### 3.1 `InspectionUIManager`：7 大可视觉检验品类全表

调用 `InspectionUIManager.Instance.OnInspectItem(GameItem)` 时，按以下 7 个标签分发渲染小/大双视图，并检查 `APPRAISAL_ITEM` 决定是否显示估价输入面板 `appraisalPanel`：

| # | 品类 | 物品标签 | Helper / UI 类 | 玩法类型 | 质询/估价逻辑 |
|---:|---|---|---|---|---|
| 1 | 香烟 | `CIGARETTE_TAG` | `InsCigaretteHelper` / `CigaretteUI` | 真伪质询 | 5 个缺陷勾选（`OnCigaretteConfront`） |
| 2 | 食物券 | `FOOD_STAMP_TAG` | `InsStampHelper` / `StampUI` | 真伪质询 | 5 个缺陷勾选（`OnStampConfront`） |
| 3 | 疫苗注射器 | `INS_INJECTOR_TAG` | `InsInjectorHelper` / `InjectorUI` | 真伪/过期/召回质询 | 5 个缺陷勾选（`OnInjectorConfront`） |
| 4 | 义体机械手 | `HAND_TAG` | `AppHandHelper` / `AppHandUI` | 鉴宝估价（Rank 0 解锁） | 输入估价（`OnAppraisalServiceEstimated`） |
| 5 | 肋排汉堡 | `RIBWICH_TAG` | `RibwichHelper` / `RibwichUI` | 鉴宝估价（Rank 1 解锁） | 输入估价（含假货/拆封判定） |
| 6 | 等离子燃料 | `PLASMA_CELL_TAG` | `PlasmaHelper` / `FuelUI` | 鉴宝估价（Rank 2 解锁） | 输入估价（无假货，看品相与印章组合） |
| 7 | 浆果 | `BERRY_TAG` | `InsBerryUI` | 农业品质目视 | 仅展示外观，无质询/估价面板 |

### 3.2 真伪质询规则与 `toggle1`~`toggle5` 精确映射

- **开启条件（`CanOpenConfrontPanel`）**：物品**非玩家拥有**（`!IsItemOwned`）、不带 `ALREADY_CONFRONTED_TAG`、且 `!IsConfrontLocked()`。
- **判定与奖惩**：`InspectableHelper.IsConfrontCorrect(reason, item)` 直接检查 `item.IsTag(reason)`！
  - **质询成功**（`InspectableHelper.OnConfrontSuccess`）：打上 `ALREADY_CONFRONTED_TAG`，添加 `ConfrontSucessDiscount` 降价特性（注射器同时揭露 `CATEGORY_GENUINE_INJECTOR`）。
  - **质询失败**（`InspectionUIManager.OnConfrontFailed`）：当前顾客派系（无则默认 `FACTION_LOWER_LEVEL`）**声望 `-2`**！

| Toggle | 香烟 (`OnCigaretteConfront`) | 食物券 (`OnStampConfront`) | 注射器 (`OnInjectorConfront`) |
|---|---|---|---|
| `toggle1` | `CIGARETTE_LETTERING_ISSUE` | `STAMP_LETTERING_ISSUE` | `ISSUE_INDICATOR` |
| `toggle2` | `CIGARETTE_COLOR_ISSUE` | `STAMP_LOGO_ISSUE` | `ISSUE_LABEL` |
| `toggle3` | `CIGARETTE_SEAL_ISSUE` | `STAMP_SEAL_ISSUE` | `ISSUE_SERIAL` |
| `toggle4` | `CIGARETTE_LOGO_ISSUE` | `STAMP_AMOUNT_ISSUE` | `ISSUE_BODY` |
| `toggle5` | `CIGARETTE_BOX_ISSUE` | `STAMP_CHIP_ISSUE` | `ISSUE_COLOR` |

> **关键细节**：质询代码按 `toggle1 -> toggle5` 顺序覆盖局部变量 `reason`，**只检查最后勾选的单个 Toggle**！不要同时勾多个。

#### 各真伪品类生成与判定规则

1. **香烟（`InsCigaretteHelper`）**：伪造概率权重（循环直至至少 1 项缺陷）：封条 10%（`SEAL_COUNT=2`）、Logo 20%（`LOGO_COUNT=5`）、字样 30%（`LETTERING_COUNT=8`）、颜色 20%（`COLOR_COUNT=4`）。另有剧情专版（`SetConterfeitGeorgio1/2`）。
2. **食物券（`InsStampHelper`）**：面额估值 `unitValue = (long)(0.75 * amount)`；合法防伪印章按面额分档：`amount >= 160` 用高额印章，`< 160` 用普通印章。伪造权重：Logo 20%（6种）、芯片 20%（4种）、字样 20%（9种）、面额篡改 12%（`+10` 且刷新名称与价值）、印章错配 10%。
3. **疫苗注射器（`InsInjectorHelper`）**：
   - 正品标签：`CORRECT_COMPANY = "Carmicheal Pharmaceutical"`，`CORRECT_MODEL = "Immunivax"`，指示器 `0`，颜色 `0`，破损 `-1`。
   - **过期（`SetExpired`）**：`INJECTOR_INDICATOR = 1` + `ISSUE_INDICATOR`。
   - **假冒（`SetCounterfeit`）**：25% 错序列号（`ISSUE_SERIAL`）；否则 33% 错颜色（`ISSUE_COLOR`）；否则 50/50 错型号或错厂商（均为 `ISSUE_LABEL`）。
   - **不可用（`SetUnusable`）**：33% 指示器坏（`3`, `ISSUE_INDICATOR`）；否则 50% 壳体破损（`1..3`, `ISSUE_BODY`）；否则 **召回批次序列号**（`ISSUE_SERIAL`，前三位命中 `RECALLED_PREFIX = { 250, 251, 301, 355, 385, 386, 421 }`）。`IsOnlyIssueRecalled` 可专门判定是否仅因召回失效。

### 3.3 三大鉴宝物品精准估价公式（`AppraisalHelper.GetCorrectBaseValue`）

1. **义体机械手（`AppHandHelper.GetCorrectValue`，Rank 0）**：
   - 基础 `100`，下限 `Mathf.Max(val, 50)`。
   - **材质（`HAND_MATERIAL`）**：`GOLD_PLATED` `+200`；`CARBON_COMPOSITE` `+50`；`ALUMINUM_ALLOY` `+0`。
   - **神经接口（`HAND_INTERFACE`）**：`NEURAL` `+120`；`EMG_PLUS` `+45`；`EMG` `+0`；`UNSPECIFIED` `-60`。
   - **成色（`HAND_CONDITION`）**：`NONE` `+0`；`WEAR` `-35`；`DAMAGE` `-85`。
   - **改装件**：`HAND_ADDON_ARMORED == "ARMORED"` `+50`；`HAND_ADDON_BLADED == "BLADED"` `+80`。
   - **套装加成**：
     - **战术套装（`IsTacticalSet`，`+100`）**：`CARBON_COMPOSITE` + (`EMG_PLUS` 或 `NEURAL`) + `condition == NONE` + `ARMORED` + `BLADED`。
     - **豪华套装（`IsDeluxeSet`，`+200`）**：`GOLD_PLATED` + `NEURAL` + `condition == NONE`。

2. **肋排汉堡（`RibwichHelper.GetCorrectValue`，Rank 1）**：
   - **已拆封**（`RIBWICH_WRAP_TAG` 为 `1` 左开或 `2` 右开）或 **赝品**（`IsCounterfeit`）：**直接固定 `40`**！
   - **赝品判定（`IsCounterfeit`）**：满足以下任一即为赝品：
     - 生产日期无效（合法范围：`month` `1..12` 且 `year` 在第一批次 `425..429` 或第二批次 `432..438`）；
     - 工厂编号无效（合法范围 `1..35`）；
     - `RIBWICH_DAVRE_LOGO_TAG != 0`；
     - 第二批次（`432..438`）要求 `RIBWICH_RIBWICH_LOGO_TAG == 0`，第一批次（`425..429`）要求 `RIBWICH_RIBWICH_LOGO_TAG == -1`（无标）；
     - 条码或工厂标签缺失（`RIBWICH_PRODUCTION_TAG == -1` 或 `RIBWICH_FACILITY_TAG == -1`）；
     - 豪华版配料不合法（`!IsValidDeluxeEdition`）。
   - **正品未拆封估值**：基础 `150` + 双倍肉（`RIBWICH_MEAT_TAG == 1`）`+800` + 豪华版（`IsDeluxeEdition`）`+300` + 首月/末月（`425年1月` 或 `438年12月`）`+50` + 第一批次（`425..429`）`+80` + 工厂加成：
     - 高质量工厂 `{ 1, 2, 5, 8, 21, 34 }`：`+50`
     - 低质量工厂 `{ 7, 15, 18, 26, 31 }`：`-50`
     - 其余 `1..35`：`+0`。下限 `40`。

3. **等离子燃料（`PlasmaHelper.GetCorrectValue`，Rank 2）**：
   - 基础 `300`，下限 `Mathf.Max(val, 90)`。
   - **磨损（`PLASMA_CASING_CONDITION_WEAR`）**：`WEAR` `-45`；`WEAR_HEAVY` `-90`。
   - **裂纹（`PLASMA_CASING_CONDITION_CRACK`）**：`CRACK` `-150`。
   - **裸露（`PLASMA_CASING_CONDITION_UNCOVERED`）**：`UNCOVERED` `-30`。
   - **加固（`PLASMA_CASING_CONDITION_REINFORCED`）**：`REINFORCED` `+60`。
   - **燃料色泽（`PLASMA_COLOR`）**：`STANDARD` `+0`；`POOR1`/`POOR2` `-150`；`HIGH_QUALITY` `+150`。
   - **印章组合加成（`PLASMA_SEAL`）**：
     - `LL` 且色泽为 `STANDARD/POOR1/POOR2`：`+60`
     - `ZHONGHUA` 且无磨损/无裂纹/无裸露且 `STANDARD`：`+120`
     - `REPUBLIC` 且无裂纹且 `STANDARD`：`+120`
     - `IGNITION_LAB` 且无加固/无磨损/无裂纹/无裸露且 `HIGH_QUALITY`：**`+750`**（总计 `1200`！）。

4. **浆果视觉状态（`InsBerryUI.OnInit`）**：读取 `BERRY_CONDITION_INT`：`-2` 发霉（`mold`）；`-1` 按 `BERRY_VISUAL_VARIANT_INT` 显示 `under2`（1）/ `over1`（2）/ `under1`（其余）；`+2` 偏小（`small`）；`0`/`+1` 正常（`normal`）。

### 3.4 鉴宝评级、费用、晋升与黑名单规则（`AppraisalRankHelper` & `AppraisalServiceHelper`）

#### 精度分档（`GetEstimatePrecision(correct, estimate)`）

| Grade | 名称 | 相对误差区间（相对于 `correctValue`） |
|---:|---|---|
| 1 | `GRADE_PERFECT` | `[95%, 105%]`（±5% 内） |
| 2 | `GRADE_EXCELLENT` | `(90%, 95%)` 或 `(105%, 110%)`（±10% 内） |
| 3 | `GRADE_GOOD` | `(85%, 90%]` 或 `[110%, 115%)`（±15% 内） |
| 4 | `GRADE_MEDIOCRE` | `(75%, 85%]` 或 `[115%, 125%)`（±25% 内） |
| 5 | `GRADE_AWFUL` | `<= 75%` 或 `>= 125%`（超 ±25%） |

#### 四级鉴宝师完整数值表（解码自 `AppraisalRankHelper.Ranks`）

| Rank | 称号 / 证书 | 解锁品类 | `baseFee` | 提成比例 `feePercent[G1..G5]` | 经验进度 `progress[G1..G5]` | 客户气走惩罚 | 晋升门槛 | 晋升费系数 (`* baseJoin85 * diffMult`) | 招客概率 |
|---:|---|---|---:|---|---|---:|---:|---:|---:|
| 0 | Junior (`cert1`) | `hand` | 20 | `15 / 12 / 10 / 8 / 5`% | `+10 / +7 / +5 / +4 / +3` | `0` | `100` | `1.00x` | 33% |
| 1 | Appraiser (`cert2`) | `ribwich` | 40 | `18 / 15 / 12 / 10 / 0`% | `+10 / +7 / +5 / +4 / -3` | `-5` | `150` | `1.25x` | 42% |
| 2 | Senior (`cert3`) | `plasma_fuel` | 60 | `21 / 18 / 15 / 0 / 0`% | `+10 / +7 / +5 / -3 / -4` | `-5` | `250` | `1.50x` | 48% |
| 3 | Master (`cert4`) | （全解锁） | 100 | `25 / 21 / 0 / 0 / 0`% | `0 / 0 / 0 / 0 / 0` | `0` | — | `1.75x` | 55% |

- **是否接受估价**：先检查 `IsAppraisalAcceptable`（是否在 `[50%, 150%]` 内），再检查 `AppraisalRankHelper.IsGradeAccepted(grade)`（即当前 Rank 对应 `feePercent[grade-1] > 0`！**Rank 3 仅接受 Grade 1~2，即误差必须在 ±10% 以内**）。
- **被拒惩罚**：扣进度 `Min(0, progress[grade-1])`，顾客不耐烦值 `clientImpatience += 49`；累计 `>= 100`（即被拒 **3 次**，实际第 3 次达到 147，前两次 49/98）立刻触发 `OnCustomerWalkout()` 收回物品走人！
- **鉴宝费公式（`GiveAppraisalFee`）**：`playerCash += baseFee + RNG.CalculatePercentage(estimateValue, feePercent)`，并在柜台生成估价凭条。
- **黑名单屏蔽规则（`AppraisalItemRegistry.CanBlock` + `PlayerStore.appraisalBlacklist`）**：
  - 仅在已解锁品类中生效，且永远至少保留 1 个允许品类（`!IsLastAllowed`）。
  - Rank 0~2 **只能屏蔽严格早于当前最新解锁等级的旧品类**（`type.unlockRank < GetNewestUnlockRank(rank)`）；**Rank 3（Master）可屏蔽任意已解锁品类**（只留 1 个）。
  - 晋升被拒绝后 `PROMOTION_RETRY_DAYS = 7` 天重试，也可永久拒绝（`appraisalPromotionDeclined`）。

### 3.5 电子秤、化学/水质/植物扫描仪与放大镜

- **`StoreScale`**：统计 `EmporiumEntry.Instance.backInvinvElement.childItems` 总克重（`GeneralHelper.GetWeight`）转千克显示。**注意**：`OnClick()` 仅在后柜台**恰好有 1 件物品**时，尝试发现 `currentNegociatedItem` 的 `"weight"` 特性（`DiscoverFeature()`）。
- **`ChemScannerUIManager`** & **`WaterScannerUIManager`**：
  - 两者均需通过将扫描仪拖到目标物品（或由代码调用 `Open(scanner, target)`）打开；内部协程监控物品仍在窗口中。
  - **质询（`OnConfront` -> `ConFrontChem` / `ConfrontWater`）**：要求物品未拥有、未锁定质询、特性可揭露且未揭露、且标签与真实值不符（`!IsFeatureMatch`）。成功后直接调用 `InspectableHelper.OnConfrontSuccess` 打折！
  - **校正标签（`OnMatch` -> `MatchChemLabel` / `MatchWaterLabel`）**：水质校正要求物品已拥有且非空且未揭露且不匹配；化学校正要求 `realCondition.identifier != fakeCondition.identifier`。调用后同步标签并重算等级，**避免出售时因标签不符触发欺诈/危害犯罪**。
- **`PlantAnalyserUIManager`**：`OpenUI(seedItem)` 展示种子营养范围、耗肥、抗污染（`GetContaminantSentitivity`）、耗水与生长分。
- **`StoreMagnifyingGlass` / `StoreUIManager.isMagnifyingMode`**：
  - 进入条件（`StoreMagnifyingGlass.CanEnterMode()`）：有在场顾客且非逮捕中且非枪战中（且 `!isShootingMode && !isMagnifyingMode`）。
  - `EnterMagnifyingMode()` 通过黑屏过渡切到近景镜头观察顾客面容/义体特征；`ToggleMagnifyZoom()` 切换放大倍数；`ExitMagnifyingMode()` 退出。

### 3.6 检验与扫描 PUBLIC API 与 PRIVATE 禁区

- **PUBLIC 安全路径**：
  - `InspectionUIManager.Instance`：`panel`、`currentInspectingItem`、`confrontPanel`、`appraisalPanel`、`apprisalServiceInputField`、`toggle1..toggle5`、`OnInspectItem(item)`、`CloseUI()`、`OnConfront()`/`OnCigaretteConfront()`/`OnStampConfront()`/`OnInjectorConfront()`、`OnAppraisalServiceEstimated()`、`ChangeAppraisalServicePrice(mod)`。
  - 估值与规则直查：`AppraisalHelper.GetCorrectBaseValue(item)`、`AppHandHelper.GetCorrectValue(item)`、`RibwichHelper.GetCorrectValue(item)`、`RibwichHelper.IsCounterfeit(item)`、`RibwichHelper.IsOpened(item)`、`PlasmaHelper.GetCorrectValue(item)`、`InspectableHelper.IsConfrontCorrect(reason, item)`、`InsInjectorHelper.IsOnlyIssueRecalled(item)`、`AppraisalRankHelper.GetRank()`/`GetProgressPercent()`/`IsPromotionReady()`/`Promote()`、`AppraisalItemRegistry.GetAll()`/`GetUnlocked(rank)`/`CanBlock(type, rank)`/`IsBlocked(type, rank)`。
  - 扫描仪与秤：`StoreScale.Instance.OnClick()`/`UpdateScaleDisplay()`；`ChemScannerUIManager.Instance.Open(scanner, item)`/`OnConfront()`/`OnMatch()`/`Close()`；`WaterScannerUIManager.Instance.Open(scanner, item)`/`OnConfront()`/`OnMatch()`/`Close()`；`PlantAnalyserUIManager.Instance.OpenUI(seed)`/`HideUI()`；`StoreUIManager.Instance.EnterMagnifyingMode()`/`ExitMagnifyingMode()`/`ToggleMagnifyZoom()`/`isMagnifyingMode`。
- **PRIVATE 禁区**：
  - `InspectionUIManager.pendingConfrontItemId` / `pendingConfrontType` / `toggle1TMP..toggle5TMP` / `CanOpenConfrontPanel`（`private`）
  - `AppraisalRankHelper.Ranks`（`private static`，改用 `GetRankData(rank)`！）
  - `AppraisalServiceHelper.GetEstimatePrecision`（`private`，按上述 5%/10%/15%/25% 公式计算即可）
  - `FuelUI.color/logo/condition/seal` 字典（`private`，读取燃料属性直接读 `GameItem.GetTagReadonly("PLASMA_*")`）
  - `StoreUIManager.isMagnifyZoomedIn` / `magnifyBaseOrthoSize`（`private`）

---

## 4. 安保、通缉、搜查、贿赂、枪战与义体人（Security, Wanted & Shootout）

### 4.1 报警按钮与举报结算（`StoreSecButton` & `PlayerStore.OnCustomerReported`）

- **按钮可用性（`StoreSecButton.IsClientArrestable()` / `StoreClient.CanReport()`）**：
  - 若解锁 `SEC_ALARM_IGNORED` 特权，`OnClick()` 直接静默失效。
  - 要求有在场顾客、未枪击（`!isShot`）、非枪战中、未被恐吓（`!BargainUIManager.IsCurrentClientCoerced()`）、未重复举报（`!reported`），且 `nonDismissableArrestable || (dismissable && arrestable)`。
  - 长按防误触：`ShouldRequireHold()` 受选项 `EmporiumOption.instantCallSecurity` 控制。
- **举报后 4 条分支（`PlayerStore.OnCustomerReported()`）**：
  1. **举报到义体人（`storeClient.isAug == true`）**：**大坑！** 义体人立刻逃跑（`DismissCurrentClient(false, true, true)`），设置 `StoreUIManager.isReportedAug = true`，延迟 `2.5s` 才进安保且扑空！**对付义体人必须开枪，不能按警铃**。
  2. **举报通缉犯（`isWanted == true`）**：
     - 触发 `GrantWantedCaptureReward(client, isShot: false)`：现金 `+= reportReward`（受 Convict/ModelCitizen 特质修正）、安保声望 `+5`（同受修正）、写入 `wantedStatus[wantedPosterId] = 1` 并划掉通缉令 `WantedUIManager.OnArrested`、柜台放 `sec_slip` 凭条。
     - 注：`isStealthWanted == true` 表示隐藏通缉犯（不会在 `CloseWantedPoster` 中标记海报）。若通缉犯当日来访未被举报，夜结算 `HandleWantedPersonVistedCheck` 写入 `NightLog.WantedPersonVisited` 并发 `WantedNotReportedEvent`。
  3. **举报出售违禁品或赃物（`IsSellingContraband() || IsSellingStolen()`）**：
     - 结算 `CreateStolenReportReward`：基础奖励 `50` + `ContrabandHelper.GetReportReward(items)`（违禁品每件 `Mid=+25 / High=+40 / Critical=+60`；赃物每件 `round(4% * GetNegociatedValue)`），安保声望 `+= highestContrabandLevelInt`（0~4），若 `reportDegradesFaction` 则降低其所属派系声望。
  4. **误报（Wrongful Report）**：
     - **安保声望 `-8`**，`wrongfulReportCount += 1`。
     - 若 **`playerCash >= 100`**，扣除罚款 `WRONGFUL_REPORT_FINE = 50`（不足 100 不扣钱）。
     - 默认上限 `wrongfulReportMax = 5`（在 `PlayerStore..ctor` 初始化）；达到 `count + 2 == max` 警告严重后果，`count + 1 == max` 警告下次逮捕。

### 4.2 犯罪档案与证据调查系统（`SecData` & `PlayerStore.CheckCrime`）

`SecData` 追踪 10 类罪名：`WEAPON_TRAFFICKING`、`DRUG_TRAFFICKING`、`CARD_TRAFFICKING`、`CONTRABAND_TRAFFICKING`、`BRIBERY`、`FRAUD`、`ENDANGERMENT`、`FENCING`、`OPERATING_WITHOUT_LICENSE`、`MANSLAUGHTER`。

- **犯罪值修正（`CommitCrime`）**：`Intimidating` `*0.67`，`Blabbermouth` `*1.33`，再乘 `Difficulty.Rules.crimeGainMultiplier`。
- **每日追踪器衰减与入罪（`PlayerStore.CheckCrime()`）**：
  - `dirtyWaterTracker`、`mislabeledWaterTracker`、`bribeTracker` 每日 `-5`（下限 0）。
  - `dirtyWaterTracker >= 2500`：按 500 整除提交 `count * 20` 点 `ENDANGERMENT` 并给威胁信；`mislabeledWaterTracker >= 2500`：按 500 整除提交 `count * 20` 点 `FRAUD`。
  - `badChemTrackerFraud` / `badChemTrackerEndangerment` / `endangermentItemTracker` 每满 `300` 转入对应罪名；`badAmmoTrackerLegal >= 300` 转 `300` 点 `FRAUD`；`badAmmoTracker >= 500` 清零并给弹药威胁信；`bribeTracker >= 250` 转 `250` 点 `BRIBERY`。
- **证据等级 `evidenceLevel` 每日增长（`SecData.OnNewDay()`）**：
  - 先将 `crimeAmount[i] >= 80` 的各项减 20（自然衰减）。
  - 按 `GetTotalCrimeValue()` 增加 `evidenceLevel`：`<100: +0`；`100..299: +2`；`300..849: +6`；`850..1199: +9`；`1200..1499: +12`；`1500..2499: +20`；`>=2500: +33`（再经声望特权与难度倍率修正，上限 `100`）。
  - `evidenceLevel > 90` 触发夜间警告 `SecurityInvestigationNearComplete`；达到上限调用 `SendOfficer()` 派出宣判官（`isSentenceOfficer = true`）。
- **预计刑罚（`GetProjectedSentence`）**：`<100` 无；`100..299` 罚款；`300..1499` 监禁；`>=1500` 处决！
- **钓鱼执法（`IsStringOperation`）**：`GetContrabandTotalCrimeValue() > 1000` 为 `true`。
- **清理犯罪记录（`OnFixerUsed`）**：按 `NetworkUpgrade.GetWildFixerTier()` 读取 `WILD_FIXER_PERCENT` 与 `WILD_FIXER_FLAT`，先按比例再按固定值削减所有 `crimeAmount[i]`。

### 4.3 安保突击搜查、倒计时、走私舱藏匿与贿赂规则

#### 搜查触发条件与倒计时（`StoreClientManager.HandleInspectionClient`）

- **豁免条件**：解锁 `SEC_VIP` 声望特权，或 `secData.GetTotalTraffickingCrimes() < 50`（`INSPECTION_MIN_TRAFFICKING_CRIME`）-> 倒计时不激活。
- **即刻触发**：展示柜出现 `Mid/High/Critical` 违禁品或严重赃物（`HandleShowCaseSecurity`）-> **当天立刻插队搜查**（`fromShowcase = true`）。
- **倒计时周期区间 `[min, max]`（`ComputeInspectionCooldownRange`）**：

| 走私犯罪总值 `GetTotalTraffickingCrimes()` | 基础间隔（天） |
|---|---:|
| `50..149` | `3 ~ 5` |
| `150..299` | `3 ~ 4` |
| `300..449` | `3 ~ 3` |
| `450..599` | `2 ~ 3` |
| `600..749` | `2 ~ 2` |
| `>= 750` | `1 ~ 2` |

- 特权修正：`SEC_TRUSTED` `+2 ~ +4` 天；`SEC_THOROUGH_INSPECTION` `-1 ~ -1` 天（下限 `min >= 1, max >= 2`）。
- **提前预警服务**：开启 `StoreService.GetInspectionEarlyWarningService()` 时，`dayUntilInspection` 为 `3/2/1` 天分别写夜志提示“2天后/明天/即将搜查”。

#### 搜查扫描范围与走私舱隐藏机制（`ContrabandHelper.StartInspection`）

搜查官（`personality`：`0` 严格、`1` 普通、`2` 懒散 `isLazyInspector`）按顺序调用 `RecursiveInspect(item, contraband, concealed)` 扫描以下 **6 个容器**：
1. `invElement`（主库存）
2. `frontInvinvElement`（前柜台）
3. `backInvinvElement`（后柜台）
4. `showcaseElement`（展示柜）
5. `hiddenElement`（海报后暗格）—— **仅当 `StorePoster.Instance.isPulled == true` 时才搜查！** 若海报合上（`isPulled == false`），暗格内所有违禁/赃物仅计入 `concealed`（**完全不被查获、不没收、不罚款**）！
6. `trashInvElement`（垃圾桶）—— **当 `personality == 2`（懒散搜查官）时跳过不搜！**

**核心藏匿规则（`RecursiveInspect` & `InspectItem`）**：
- **阻断搜查容器（`IsBlockSearchContainer`）**：若容器满足 `item.IsTag("ITEM_HIDDEN_TAG")` **或** `IsSmugglerBay(item)`（`identifier` 为 `"smuggler_bay"`、`"smuggler_bay_mod"`、`"smuggler_bay_mini"` 三者之一），搜查**立即停止递归**，将该容器内所有违禁/赃物只记入 `concealed` 列表，**100% 逃避查获**！
- **单件免检标签（`InspectItem`）**：携带 `ITEM_BEHIND_LOCK_TAG`、`ITEM_HIDDEN_TAG`、`LOCKED_TAG` 的物品均直接跳过。
- **赃物漏检与幸运救场**：非违禁的纯赃物有 `100 - StolenHelper.GetFoundChance(item)`% 概率被忽略；若最终仍有违禁/赃物被发现且 `HealthData.RollLuck()` 命中，**清空全部被查获列表**（`contraband.Clear()`）并弹出幸运通知！
- **假搜查官（`wanted9`）**：声望惩罚归零，最高等级 `CRITICAL`/`HIGH` 降格为 `MID`（只没收不罚款不逮捕）。

#### 搜查结果分档与罚款/贿赂公式

- **最高等级（`GetHighestContrabandLevel`）处置**：
  - `CONTRABAND_LEVEL_CRITICAL`（4级）：若已解锁 `NetworkUpgrade.IsSecGraceUnlocked()` 则触发宽限对话（扣声望+没收），否则**立刻逮捕（Game Over）**！
  - `CONTRABAND_LEVEL_HIGH`（3级）：扣声望 + 没收 + **罚款 `GetFineAmount(contraband)` = 被查获所有物品 `unitValue` 之和**（无力支付且无 `SecGrace` 则逮捕/强拍）。
  - `CONTRABAND_LEVEL_MID`（2级）或 `STOLEN_TAG`：扣声望 + 没收。
  - `CONTRABAND_LEVEL_LOW`（1级）：扣声望 + 警告（`GetSeizedItems` **不没收**低级违禁品！）。
  - `CONTRABAND_LEVEL_NONE`（无查获）：通过检查。**隐藏细节**：仅当 `!fromShowcase && concealed.Count == 0 && !luckSaved && !isFakeInspector` 时才奖励 **安保声望 `+3`**（用走私舱或暗格藏货躲过检查时**不加**声望！）。
- **声望惩罚上限**：每件查获物品 `+1 + GetContrabandLevel(item)` + 赃物按基础价值分档（`<=17: 0`，`<50: +1`，`<85: +2`，`<140: +3`，`>=140: +4`），总扣分封顶 **`-25`**。
- **贿赂公式（`ContrabandHelper.GetBribeAmount()`）**：
  ```csharp
  int raw = Math.Clamp(100 + dayCounter * 2 - StoreReputation.GetSecReputation() * 2, 40, 400);
  int bribe = Math.Max(1, Mathf.RoundToInt(raw * Difficulty.Rules.inspectorBribeMultiplier));
  ```
- **普通安保顾客进店巡视（`StoreClient.CompleteSecClient`）**：只要非 `isSentenceOfficer`，进店立刻调用 `SecurityCheckCounter()` 与 `SecurityCheckDisplayCase()`，发现违禁品或（掷骰命中的）赃物直接置 `dismissable = false` 并当场触发搜查！
- **遥测事件类**：`InspectorArrivedEvent`、`InspectionBribeEvent`、`OnInspectedEvent`、`WantedNotReportedEvent`、`CustomerReportedEvent` 均继承 Unity Analytics `Event`（只写属性，非游戏逻辑驱动）。

### 4.4 逮捕流程、枪战模式与义体人识别（`StoreUIManager` & `AugHelper`）

#### 逮捕与枪战流程状态机

1. `StartArrestSequence(delay)` -> `PlayerStore.isClientBeingArrested = true` -> 关防弹玻璃 -> `secGameObject`/`secGameObject2` 入场 -> 触发 `OnGenericArrived("SEC")` -> 播放 `customOnArrestDialogue` / `ClientArrestDialogCriminal` / `ClientArrestDialog` -> `OnArrestDialoguePlayed()` -> `DismissCurrentClient` + `StartLeaveSec()` -> `OnGenericLeft("SEC")` 开玻璃并执行 `PlayerStore.onSecAlarmLeftAction`（发赏金/扣误报罚款）。
2. `ClearArrestState()` 为入夜兜底清理，防止逮捕状态泄漏到夜间。

#### 射击模式（`EnterShootingMode` / `CanShoot` / `Shoot`）

- 解锁条件：`PlayerStore.isShootingUnlocked == true`（且 `currentClientInstance != null`，`!nonShootable || forceShootable`）。
- `CanShoot()`：仅当 `!isShot && pendingSurvivedShot == null` 返回 `true`。
- **`survivesShot == true`**：触发 `ShootSurvivor(target)`（仅播放 `SURVIVED_SHOT_WOUND_FRAMES = 3` 帧伤口动画 + `0.6s` 停顿，执行 `onShotSurvived` 和 `shotSurvivedDialogue`，不死不进安保结算）。
- **正常击毙（`Shoot()`）**：设置 `isShot = true`、`shotClientInstance`、取消该顾客化学反馈、清除柜台非拥有物、关闭质询窗、触发枪声与倒地动画 -> `StartShootoutSequence()`（`isHandlingShootout = true`）-> 安保进场调用 `AugHelper.GetShootResult()` 并播放 `SecShootoutDialog(result)`：
  - **`SHOT_AUG (0)`**（`isAug == true`）：调用 **`AugHelper.OnGoodKill()`**：
    - 现金奖励：`Clamp(100 + (dayCounter - GetAugIntroducedDay()), 100, 250)`（受 Convict/ModelCitizen 与 `AugMenace * 1.25` 修正）。
    - 声望奖励：**Sec `+8`**，**LL / BM / Rev 各 `+2`**（均受特质修正）。
    - `PlayerStore.augPresence = Max(0, augPresence - Difficulty.Rules.augKillPresenceDrop)`；发放 `sec_slip`。
  - **`SHOT_WANTED_CAPTURE (2)`**（`!isAug && shotCountsAsCapture && isWanted`）：调用 `PlayerStore.OnWantedClientShot(client)`（按抓捕通缉犯发全额赏金与声望）。
  - **`SHOT_INNOCENT (1)`**（误杀无辜）：调用 **`AugHelper.CleanupKill()`**：
    - 提交 **`MANSLAUGHTER`** 罪名：Day `< 25` 记 **`250`**，Day `25..49` 记 **`500`**，Day `>= 50` 记 **`750`**！
    - 全派系声望暴跌：**Rev `-10`、BM `-10`、LL `-15`、Sec `-15`**！
    - 触发 `onShotDead`。

#### 义体人（Aug）生成、伪装与破绽规则

- **引入与清零**：普通模式 `AUG_INTRODUCED_DAY = 12`（`AugMenace` 开局为 Day 1），初始 `DEFAULT_AUG_PRESENCE = 15`。非 `AugMenace` 下 `introDay + 1` 与 `introDay + 6` 必刷标准 `CreateAugMed`，此后每 `RNG.GetRandomInt(6, 8)` 天刷 1 名。放走活着的义体人触发 `OnAugLeftAlive()`，增加 `augPresence += augLeftAlivePresenceRise`。
- **清零条件（`IsAugAllClearDue(day)`）**：非 `AugMenace`、`day >= introDay + 50`、`augPresence <= 0`、`hasBusinessPermit` 且 `day >= permitBoughtDay + 25` -> 派出 `CreateAugAllClearOfficer()` 并设 `isAugEnded = true`。
- **80% 伪装机制（`AddAugClient`）**：80% 概率尝试改造为伪装义体人（优先劫持当日队列中已有的事件顾客，其次由展示柜生成带 `_disguised_aug` 后缀买家），其余 20% 直接刷纯医药/材料义体人。
- **难度分档（`RollAugTier`）**：引入后过 `7` 天（`AUG_TIER_RAMP_HOLD_DAYS`）起按 `t = Clamp01((day - intro - 7) / 100f)` 线性插值：Tier 1 概率 `5%->75%`，Tier 2 `15%->25%`，Tier 3 `40%->0%`，Tier 4 `40%->0%`（越后期越容易出现隐蔽的 Tier 1）。
- **视觉破绽（`MakeDisguisedAug` & `StoreClientMono.PlayIdleForCurrentClient`）**：
  - `MakeDisguisedAug` 按 0..99 掷骰组合 `augIdleTell`（`Normal=1 / Freeze=2 / Seizure=3`）与外观（`0` 原图、`1` 跨派系错配立绘 `RandomMismatchSprite`、`2` 义体异常立绘 `GetRandomAugSprite`）：
    - `0..34`: `Freeze` + 错配立绘；`35..54`: `Normal` + 义体立绘；`55..74`: `Seizure` + 原图；`75..84`: `Freeze` + 义体立绘；`85..94`: `Seizure` + 错配立绘；`95..99`: `Seizure` + 义体立绘。
  - 若 `augIdleTell == Default (0)`（非伪装义体人），`StoreClientMono` 掷 `25%` 冻结（`AUG_STILL_CHANCE`）或（未冻结时）`5%` 水平抽搐（`AUG_SHAKE_CHANCE`，振幅 `0.035`，频率 `4`）。
- **义体扫描仪（`AugScanner`）**：需要电池槽供电，单次激活耗电 `ACTIVATION_COST = 25`，扫描后将 `StoreClient.isAugScanned = true`。

### 4.5 安保系统 PUBLIC API 与 PRIVATE 禁区

- **PUBLIC 安全路径**：
  - `StoreSecButton.Instance`：`OnClick()`、`IsClientArrestable()`、`ShouldRequireHold()`。
  - `PlayerStore.Instance`：`secData`（全部字段与 `GetTotalCrimeValue()`/`GetTotalTraffickingCrimes()`/`GetProjectedSentence()`/`IsStringOperation()`/`GetInspectorPersonality()`）、`wrongfulReportCount`、`wrongfulReportMax`、`wantedStatus`、`isClientBeingArrested`、`isHandlingShootout`、`isShootingUnlocked`、`isAugIntroduced`、`isAugEnded`、`augPresence`、`nextAugSpawnDay`、`OnCustomerReported()`、`ArrestCurrentClientForStolenGoods()`。
  - `ContrabandHelper`：`IsContraband(item)`、`GetContrabandLevel(item)`、`IsSeriousContraband(item)`、`IsSmugglerBay(item)`、`IsBlockSearchContainer(item)`、`GetBribeAmount()`、`GetFineAmount(list)`、`GetReportReward(list)`、`SecurityCheckCounter()`、`SecurityCheckDisplayCase()`。
  - `StoreUIManager.Instance`：`isShootingMode`、`isShot`、`shotClientInstance`、`isReportedAug`、`EnterShootingMode()`、`ExitShootingMode()`、`CanShoot()`、`Shoot()`。
  - `AugHelper`：`GetShotClient()`、`GetShootResult()`；`StorePoster.Instance.isPulled`。
- **PRIVATE 禁区**：
  - `PlayerStore.WRONGFUL_REPORT_FINE`（`private const = 50`）
  - `StoreUIManager.shootingModeSequence` / `pendingSurvivedShot` / `ShootSurvivor`（`private`，用 `CanShoot()` 判断）
  - `WantedUIManager.wantedElements`（`private`，读通缉状态直接查 `PlayerStore.Instance.wantedStatus`）

---

## 5. 派系行动、世界事件、报纸与破坏（Factions, Operations & Events）

### 5.1 派系行动系统（`StoreOperationManager`）

维护 5 项 `0..100` 的公开态势指标：`lowerLevelUnrest`、`upperLevelFriendliness`、`revPower`、`secPower`、`blackMarketPower`。每日开局 `OnDayStart()` 按顺序执行下层 -> 革命军 -> 安保 -> 上层 -> 黑市：
- **自然日漂移**：`lowerLevelUnrest`（`>=27` 时 `-2`，`<=23` 时也 `-2`）；`upperLevelFriendliness`（`<=48` 时 `+2`，否则 `+1`）；`secPower`（Day `>5` 每日 `+4`）。
- **准入限制**：每派系同一时间最多 **1 个**进行中或排队中的行动（`CanFactionQueueOperation`）；被选中行动通过 `StoreEventManager.QueueFuturEvent(ev, 4, IsKnown: false)` **固定延迟 4 天爆发**。
- **提前获知行动（`CanPlayerKnowFactionOperation`）**：拥有对应派系声望特权即可在排队阶段自动标为 `IsKnown = true` 并写夜志 `FactionOperationDateShared()`：
  - 下层 `LLTIPS` | 安保 `SEC_TRUSTED` | 上层 `UL_GOSSIP` | 革命军 `REV_FRIEND` | 黑市 `BM_NETWORK`。

#### 全量 17 个派系行动触发条件

| 派系 | 最早天数 | 行动 ID（`OperationList*`） | 触发门槛 |
|---|---:|---|---|
| 黑市 (`BM`) | Day `>9` | `bm_gang_war` | `blackMarketPower >= 85` |
| 黑市 (`BM`) | Day `>9` | `bm_illegal_weapon_shipment` | 无额外门槛（有空位即可） |
| 下层 (`LL`) | Day `>=1` | `ll_riot` | `lowerLevelUnrest >= 85` |
| 下层 (`LL`) | Day `>=1` | `ll_worker_strike` | `lowerLevelUnrest >= 50` |
| 革命军 (`Rev`) | Day `>7` | `rev_mobilization_secret` | `revPower <= 25` |
| 革命军 (`Rev`) | Day `>7` | `rev_mobilization` | `revPower >= 50` |
| 革命军 (`Rev`) | Day `>7` | `rev_raid_upper_level` | `revPower >= 15` |
| 革命军 (`Rev`) | Day `>7` | `raid_security` | `revPower >= 25` |
| 安保 (`Sec`) | Day `>5` | `crackdown` | `secPower >= 20 && blackMarketPower >= 40` |
| 安保 (`Sec`) | Day `>5` | `sec_increase_patrols` | `secPower >= 20 && (rev>=33 \|\| ll>=33 \|\| bm>=33)` |
| 安保 (`Sec`) | Day `>5` | `sec_raid_revolution` | `secPower >= 15 && revPower >= 40` |
| 安保 (`Sec`) | Day `>5` | `sec_raid_black_market` | `secPower >= 15 && blackMarketPower >= 40` |
| 安保 (`Sec`) | Day `>5` | `sec_martial_law` | `secPower >= 50 && (rev>=65 \|\| ll>=65 \|\| bm>=65)` |
| 安保 (`Sec`) | Day `>5` | `sec_budget_increase` | `secPower <= 5` |
| 上层 (`UL`) | Day `>=1` | `ul_medical_aid` / `ul_household_relief`（另 `FoodDrive` 蓝图） | `ulFriend >= 50` 且 (`unrest >= 50` 医疗 / `unrest <= 35` 日用；注：`HandleUpperLevel` 未调用 `QueueOperation` 为源码细节，待下一次触发清空） |

### 5.2 世界事件与价格波动（`StoreEventManager` & `StoreEvent`）

- **4 类 `EventType`**：`NORMALE (0)`、`THREAT (1)`、`COSMETIC (2)`、`INNATE (3)`；3 类 `EventArea`：`UPPER / LOWER / ALL`。
- **每日事件生成（`QueueEvent`）**：
  - `HandleLotteryEvent()` + `HandleNewEventNormale()`（需 `skipIntro || dayCounter > 5`；当前非装饰活跃数 `GetEventCounter() < 3` 时按 `0个: 50% / 1个: 35% / 2个: 25%` 概率刷 1 个普通事件）+ `HandleNewEventComestic()`（保证总活跃事件至少 2 个）+ 第 7 天非 `skipIntro` 必触发 `CreateEvidenceLockerBreakIn()`。
- **激活/延期/互斥（`ActivateEvent`）**：
  - 同 ID 已活跃 -> `ExtendActiveEvent` 延长 `duration`/`totalDuration` 并同步延长关联 `StoreRequest.duration`。
  - 空间站封锁（`IsStationOnLockdown()`）时拦截 `isBlockByLockDown == true` 的事件。
  - 若与现存事件互斥，仅当新事件 `IsPriority` 不低于旧事件时才停用旧事件并替换。
  - 冷却在激活时设为 `duration + cooldown`，结束时按 `ApplyCooldownAfterEnd` 校正。
- **全站停电（`CheckBlackOutEvent`）**：若 `IsBlackoutEventActive()` 且 `IsPlayerAffectedByBlackout()`（即**既未解锁 `PowerHijack` 也非 `MakeshiftReactor` 开局**），强制开启黑暗遮罩并 `OnPowerOff()`；否则写夜志 `BlackoutBypassed`。
- **市场价格修正与紧缺度（`StoreEventManager.GetShortageType(type)` / `CommissaryData.GetTotalTypeMarketPriceModifier(type)`）**：
  - 累加所有活跃事件 `negociationDatas` 中匹配 `itemType` 的 `value`（百分比），分 5 档：`> +75`: `+2`（严重紧缺）；`> +30`: `+1`（紧缺）；`-30..+30`: `0`；`< -30`: `-1`（过剩）；`< -75`: `-2`（严重过剩）。
- **谣言事件（`PickRumorEvent`）**：随机挑 1 个普通事件，提前 `2~3` 天塞入 `futurEvents`（`IsKnown = true`）并生成事件纸条（`CreateAndAddSlip`）。

### 5.3 报纸与涂鸦破坏（`NewsUIManager` & `HandleVandalism`）

- **`NewsUIManager`**：`newspaperUnlockDay = 8` 解锁。`PopulateUI()` 过滤掉隐藏事件，若空则强制激活 `EventListCosmetic.AllQuiet()`，按事件数 `1 / 2 / 3 / >=4` 切换 `layout1..layout4`。每个 `NewsUIElement` 继承 `NegociationElement`，**点击新闻条目可作为讨价还价的筹码**！
- **涂鸦破坏（`PlayerStore.HandleVandalism()`）**：
  - 剧情触发：二次举报 John Smith 次日必破坏；逮捕屠夫（Butcher）`7` 天后必破坏。
  - **派系低声望破坏**：若 `!isVandalized && daySinceLastVandalism >= 2`，遍历所有派系，凡 `GetReputation() <= -20` 者，每晚掷 **`Math.Abs(rep) / 5`%** 概率破坏店铺（例如 `-50` 声望每晚 10% 概率）！
  - **后果**：`isVandalized = true` 直接令 `GetNormalCustomerCount()` 失去全部吸引力客流加成，直到使用夜间保洁清除（`NightLog.VandalismCleaned`）。

### 5.4 事件系统 PUBLIC API 与 PRIVATE 禁区

- **PUBLIC 安全路径**：
  - `StoreStation.Instance.storeEventManager`：`GetActiveEvents()`（**注意：用此方法，字段 `activeEvents` 是 `private`！**）、`GetActiveEventsForPricing()`、`futurEvents`、`futurEventsDay`、`eventTracker`、`IsEventActive(id)`、`IsBlackoutEventActive()`、`IsPlayerAffectedByBlackout()`、`GetActiveEventOnDay(day, exclCosmetic, exclUnknown)`、`StoreEventManager.GetShortageType(type)`。
  - `StoreEvent`：`identifier`、`eventType`、`eventArea`、`GetDisplayName()`、`newsName`、`newsDescription`、`duration`、`totalDuration`、`currentDay`、`IsKnown`、`isHiddenFromNewsPaper`、`isFactionOperation`、`sourceFaction`、`negociationDatas`、`GetEventPriceEffect()`、`IsShortage()`/`IsSurplus()`。
  - `StoreStation.Instance.storeOperationManager`（或对应持有字段）：`lowerLevelUnrest`、`upperLevelFriendliness`、`revPower`、`secPower`、`blackMarketPower`、`CanPlayerKnowFactionOperation(faction)`、`IsOperationActive(id)`、`IsOperationInQueue(id)`。
  - `NewsUIManager.Instance`：`uiGameObject`、`ToggleUI()`、`CloseUI()`、`PopulateUI()`；`PlayerStore.Instance`：`isVandalized`、`daySinceLastVandalism`、`nightLogs`。
- **PRIVATE 禁区**：
  - `StoreEventManager.activeEvents` / `pricingEvents`（`private`，必须调用 `GetActiveEvents()`！）
  - `NewsUIManager.activeLayout` / `activeLayoutElements`（`private`，读取当前报纸内容直接遍历 `StoreEventManager.GetActiveEvents()` 并过滤 `isHiddenFromNewsPaper`）

---

## 6. 电话、订单、配给站、交易、刮刮卡、夜生活与文档 UI

### 6.1 电话系统（`PhoneUIManager` & `StorePhoneClient`）

- **全量 6 个固定号码（`StorePhoneClient` 常量）**：
  - `WILD_CLIENT_NUMBER = 8376`（Joe Wild / Wild Network）
  - `RED_IMP_REP_NUMBER = 8815`（啤酒厂代表）
  - `MINING_NUMBER = 56371`（采矿公司）
  - `PHARMA_NUMBER = 4615`（医药公司）
  - `CHEM_NUMBER = 3319`（化工公司）
  - `REV_MERCHANT_NUMBER = 51189`（革命军商人）
- **状态机（`StorePhoneClient.PhoneState`）**：`None (0)` / `NotResponding (1)` / `Responding (2)` / `Introduction (3)` / `Regular (4)` / `Cooldown (5)`。
- **接通判定（`PhoneUIManager.WillAnswerCall(number)`）**：
  - 号码存在且 `phoneState` 不为 `None (0)` 与 `NotResponding (1)`；
  - `!StorePhoneClient.IsPhoneClientAtStore(number)`（对方当前不在店里）；
  - **关键限制**：若对方为 `PhoneClientType.Supplier (1)` 且玩家解锁了负面声望特权 **`LLAVOIDED`**，供应商直接拒接！
- **拨号方式**：手动 `PressNumber(0..9)`（`-1` 挂断，输入窗口 `clickWindow = 2.25s`，最多保留 9 位）；**桥接推荐直接调用 `AutoCall(long number)`**，若 `WillAnswerCall(number)` 为真则跳过等待直接进入 `DialoguePhoneUIManager` 对话！

### 6.2 电脑订单系统（`StoreRequest`）

- **开启条件**：`NetworkUpgrade.IsMarketplaceRequestsUnlocked()` 且（`skipIntro || dayCounter > 8`）。
- **每日刷单规则（`StoreRequest.StartDay()`）**：
  - **革命军订单**：需解锁 `REV_REQUEST` 声望特权；每逢 `dayCounter % 7 == 5` 有 80% 概率刷 1 单；若有开局特质 `RevolutionSympathizer` 则 `dayCounter % 7 == 1` 额外必刷 1 单。
  - **上层订单**：按 `ULReputation` 概率 `<-25: 4% / -25..24: 8% / >=25: 12%`（75% 稀有品需求 / 25% 慈善需求）。
  - **下层订单**：按 `LLReputation` 概率 `<-25: 2% / -25..24: 4% / >=25: 6%`（提神类物品）。
  - **支线脚本订单**：非无尽模式下按 `dayCounter - marketplaceUnlockedDay` 顺序激活 `MINOR_SCRIPTED_REQUESTS`（每次最多 1 单）。
- **交付与校验**：`CanFillRequest()` 扫描 `EmporiumEntry.GetAllOwnedItems(false, true)`（含夜生活袋！），跳过 `ITEM_BEHIND_LOCK_TAG` 与未解锁的 `LOCKED_CONTAINER_TAG`。调用 `FillRequest()` 会检查交付物品是否存在标签造假（`CheckDeliveredItem` 记入 `requestMislabel*` 欺诈/危害/声望损失），销毁物品，发放 `creditReward` 与 `reputationReward` 并移除订单。

### 6.3 配给站（`CommissaryUIManager` & `CommissaryData`）

#### 完整 7 种商品目录（`CommissaryData..ctor`）

| 物品 ID | 价格（配给点数） | 每日基础补货 | 最大库存 | 主分类 |
|---|---:|---:|---:|---|
| `processed_meat` | 25 | 2 | 12 | `FOOD` |
| `nutrifruit` | 12 | 4 | 20 | `FOOD` |
| `galaxy_blend` | 25 | 2 | 10 | `FOOD` |
| `processed_juice` | 14 | 2 | 12 | `FOOD` |
| `processed_milk` | 16 | 2 | 12 | `FOOD` |
| `water_ration` | 30 | 2 | 8 | `WATER` |
| `bandage_item` | 8 | 2 | 8 | `MEDICAL` |

- **每日补货倍率（`GetStockMult(type)`）**：根据 `GetTotalTypeMarketPriceModifier(type)`（全站事件价格波动总和）：
  - `== 0`: `+1x` | `1..32`: **`-2x`**（缺货反而减库存！）| `33..65`: **`-3x`** | `>=66`: **`-5x`**
  - `-32..-1`: `+2x` | `-65..-33`: `+3x` | `<=-66`: `+4x`。
  - 叠加夜生活事件 `fresh_restock`（每周五额外补货 `35%` 最大库存）。
- **兑换与购买**：`OnRedeemAllButtonClick()` 激活背包所有带 `FOOD_STAMP_TAG` 的食物券转为 `redeemedCredit`；`OnRedeemAllLottery()` 兑现全部中奖彩票/刮刮卡到现金；`CommissaryData.BuyItem(id)` 扣 `redeemedCredit` 与 `StockCount`，物品放入**夜生活背包**（`TryAddToAfterhourInv`）。

### 6.4 刮刮卡（`ScratcherUIManager` & `ScratcherHelper`）

- 售价 `SCRATCHER_PRICE = 20`，共 3 个刮区、5 种符号（`NUTRIFRUIT_SYMBOL = 1` 为大奖符号）。
- **生成概率（`SetRandomSymbols` & `RollSymbol`）**：按生成时幸运值 `luckMult = 1 + GetSpawnLuck(item) / 100f`，每个槽位偏向目标符号的基础命中率 `20% * luckMult`（槽 1 偏向 Nutrifruit，槽 2 偏向槽 1，槽 3 若前两槽有 Nutrifruit 则偏向 Nutrifruit 否则偏向槽 2）。打开 UI 时调用 `TryRerollForBetterLuck` 允许更高幸运重掷未刮卡。
- **奖金规则（`UpdateValue`）**：
  - 任意普通符号 2 连：`10`；3 连：`75`。
  - Nutrifruit（1号）2 连：`30`；3 连：**`350`**。
  - 中奖自动打上 `LOTTERY_IS_WINNING_TAG` 并更新物品价值；全刮完（`IsFullyScratched`）后可调用 `TryRedeemPrize(item)` 兑奖。

### 6.5 黑市夜间交易所（`ExchangeManager` & `ExchangeUIManager`）

- 每晚结算执行 `ExchangeManager.HandleExchange()`：合并常驻 `activeBarter` 与当前激活的促销 `promotionalBarter`（ID 在 `activePromotionalBarterIds`），按 `priority` 排序，依次尝试 `ExchangeBarter.TryAccept(allowCommandWildcard: false)`（自动消耗满足条件的物品/充能）。
- 每成交 1 笔，黑市进度声望 **`+75`**（`StoreReputation.GetBMFaction().ModProgressReputation(75)`），产出暂存 `itemsBuffer`，次日由 `TransferBuffer()` 交付。
- `ExchangeList` 共 14 项交易：Filter、Module、DreamDust、CommandKeycard、Poison、Bullet、Smuggler、ImprovedDreamDust（按平均纯度分档奖励）、Sec/Med/Eng Crate、Seed、BMRep、Immunivax。

### 6.6 夜生活、地图、通勤 UI 与垃圾场拾荒（`AfterhourEvents`, `MapUIManager`, `TransitUI`, `ScavHelper`）

#### 3 个原版夜生活地点与 6 个原版事件（`VanillaAfterhourEvents`）

| 地点 ID | 事件 ID | 周期 / 触发 | 精确效果 |
|---|---|---|---|
| `dumping_ground` | `fresh_dump` | 每周三 (`Wednesday=3`) | `junk_chance -50%`，`injury_chance +25%` |
| `dumping_ground` | `georgio_assistance` | 付费 `50` / 剧情触发（1~3天） | `scav_attempts +5` |
| `dr_jackson` | `special_stock` | 每周一 (`Monday=1`) | `price +150%`（特殊库存） |
| `dr_jackson` | `jackson_discount` | 每周日 (`Sunday=0`) | `price -10%` |
| `dr_jackson` | `jackson_closed` | 随机/事件 | 关闭地点（`closesLocation = true`） |
| `commissary` | `fresh_restock` | 每周五 (`Friday=5`) | `commissary_restock_percent_of_max +35%` |
| `commissary` | `commissary_burglary` | 随机/事件 | 盗窃事件 |

#### 关键实盘 Bug 根因：`MapUIManager.IsShowingGoOutsideConfirm()`

> **实盘 Bug 精确根因（Day 1–8 假阳性 `"go_outside_confirm"`）**：  
> 反编译 `MapUIManager.IsShowingGoOutsideConfirm()` 的全部 IL 仅为：
> ```csharp
> public bool IsShowingGoOutsideConfirm()
>     => EmporiumEntry.Instance.backInvinvElement.childItems.Count > 0;
> ```
> 它**根本没有检查** `confirmationPanel.activeSelf`！它的本意是"出门前是否需要弹出警告（因为后柜台还有东西）"，而不是"确认弹窗当前是否打开"！因此白天正常交易时只要后柜台有东西，旧桥接调用 `IsShowingGoOutsideConfirm()` 就会误报弹窗激活。  
> **正确修复**：检测出门确认弹窗是否可见，必须读 `MapUIManager.Instance.confirmationPanel != null && MapUIManager.Instance.confirmationPanel.activeSelf`！

#### 垃圾场拾荒精确公式（`ScavHelper`）

- **单晚最大次数 `GetMaxScavAttempts()`**：
  - 开局特质 `Maimed` -> 直接 `0` 次；
  - 基础 `5` 次；`ProficientScavenger` `+2`；`CarefulScavenger` `-2`；`DegenerativeOsteoarthritis` 每周 `-1`（降到 `<3` 直接归 `0`）；叠加 `scav_attempts` 事件修正（下限 `0`）。
- **受伤概率**：
  - 开局保护期：前 `10` 次搜索免轻伤（`dumpingGroundMinorWoundImmunitySearchesLeft`），前 `20` 次免重伤（`dumpingGroundMajorWoundImmunitySearchesLeft`）。
  - `CarefulScavenger` 或 `injury_immunity > 0`：概率 `0%`。
  - 否则 **轻伤** = `(5 + scavengingAttempts * 1.0)`%，**重伤** = `(1 + scavengingAttempts * 0.25)`%；若夜生活袋携带 `"flashlight"` 则**两者减半**；最后乘 `(1 + injury_chance / 100f)`。
  - 命中受伤时还会先掷 `HealthData.RollLuck()`，幸运命中则免伤！未受伤时掷 `RollBadLuck()`，坏运气导致空手而归。
- **掉落与升级**：金属探测器（`metal_scanner`）每升级一次 `SCAV_SCANNER_DOUBLE_CHANCE +5%`（上限 `100%`）且 `unitValue +15`；背包（`satchel`/`kids_backpack`）发现率 `3%`；工具 `10%`；另有损坏机器与隐藏藏匿点（`HiddenStashHelper.RollDiscovery`）。

### 6.7 远征与雇佣兵（`ExpeditionData`, `ExpeditionRun`, `Hireling`）

- `PlayerStore.Instance.expeditionData` 持久化保存：`isExpeditionUnlocked`、`List<Hireling> hirelings`、`List<ExpeditionRun> runs`、`recruitCounter`。
- `HirelingStatus`：`Available (0)` / `OnExpedition (1)` / `Injured (2)` / `Reporting (3)` / `Dead (4)`。
- `ExpeditionOutcome`：`Ongoing (0)` / `Returned (1)` / `Fled (2)` / `Dead (3)`；`ExpeditionPayment`：`Fee (0)` / `Share (1)`。
- 由 `StoreClientManager.HandleExpeditionClient()` 在每日开店时对接远征归来/招募访客（`ClientIntent.EXPEDITION`）和 `EmporiumEntry.hirelingInv` 交付战利品。

### 6.8 文档、笔记、录音机与日志阅读器

- **`PaperUIManager.Instance`**：集中管理 20+ 种静态纸质面板（`panel`/`contractPanel`/`deedPanel`/`bookPanel`/`slipPanel`/`generalSlipPanel`/`JoeWildBusinessCard`/`cigaretteGuidePanel`/`foodStampGuidePanel`/`injectorGuidePanel`/`wantedPanel`/`secCardPanel`/`cardBrewer`/`cardChem`/`cardPharma`/`cardMining`/`cardRev`/`cigaretteColorPanel`/`codeBookPanel`/`secSlip`/`lotteryInfo`/`augIdGuide`），提供 `CloseAllPaperUI()`、`OpenBook(item)`、`BookLeftClick()`/`BookRightClick()`、`OpenSlipUI(item)`、`OpenGeneralSlipUI(item)`。
- **`PaperUI`**：面向 Mod 与自定义书册的编程式纸面排版框架（`LAYER = "paper"`），支持多页、模板、`FlipLeft()`/`FlipRight()`。
- **`NotebookUIManager.Instance`**：展示当前谈判物品（`backInvinvElement` 非空且 `currentNegociatedItem != null`）的所有已发现 `ItemFeature`（`IsFeatureDiscovered()`），支持 `OpenUI()`/`CloseUI()`/`Toggle()`；点击 `NotebookElement.ElementClicked()` 可在谈判中引用该特性。
- **`HandnoteUIManager.Instance`**：读取物品 `HANDNOTE_TITLE` / 正文 / 署名标签展示手写纸条，`OpenPanel(item)` / `ClosePanel()`。
- **`LogUIManager.Instance`**：读取物品 `LOG_CONTENT_TAG` 并按 `'/'` 分割显示多行日志，`OpenUI(item)` / `CloseUI()` / `Toggle(item)`。
- **`RecorderUIManager.Instance`**（由柜台 `StoreRecorder.OnClick()` 打开）：渲染 `PlayerStore.Instance.dialogHistory`（最近 100 条对话），提供 `OpenUI()`/`CloseUI()`/`RefreshUI()`/`Toggle()`。

### 6.9 第 6 节 PUBLIC API 与 PRIVATE 禁区

- **PUBLIC 安全路径**：
  - 电话：`PhoneUIManager.Instance` -> `phonePanel`、`currentPhoneClient`、`OpenUI()`/`CloseUI()`/`AutoCall(num)`/`PressNumber(d)`/`StopCall()`/`WillAnswerCall(num)`；`PlayerStore.Instance.PhoneClientDict`（所有联系人状态与冷却）。
  - 订单：`PlayerStore.Instance.storeRequests` -> `CanFillRequest()`、`CanThisItemFillRequest(item)`、`FillRequest()`、`title`/`factionId`/`requiredItem`/`requiredItemCount`/`creditReward`/`reputationReward`/`duration`。
  - 配给站：`PlayerStore.Instance.commissaryData` -> `redeemedCredit`、`commissaryItemDatas`、`BuyItem(id)`、`RedeemAllStampInInventory()`；`CommissaryUIManager.Instance` -> `panel`、`OpenUI()`/`CloseUI()`/`OnRedeemAllButtonClick()`/`OnRedeemAllLottery()`。
  - 刮刮卡：`ScratcherUIManager.Instance` -> `ui`、`currentActiveScratcherItem`、`OpenUI(item)`/`CloseUI()`；`ScratcherHelper` -> `MarkSymbolScratched(item, idx)`、`UpdateValue(item)`、`IsFullyScratched(item)`、`CanRedeemPrize(item)`、`TryRedeemPrize(item)`。
  - 交易所：`PlayerStore.Instance.exchangeManager` -> `isExchangeUnlocked`、`activeBarter`、`promotionalBarter`、`activePromotionalBarterIds`、`itemsBuffer`；`ExchangeBarter.CanPay(false)`/`TryAccept(false)`。
  - 夜生活/拾荒：`MapUIManager.Instance` -> `IsOutside`/`Current`/`LastVisitedTonightId`/`IsInTransit`/`confirmationPanel`（用 `.activeSelf`！）/`OpenUI()`/`CloseUI(true)`/`Travel(loc)`/`Return()`/`ReturnNow()`/`Sleep()`/`ScavengeButtonClick()`；`TransitUI.IsOpen`/`Select(loc)`/`Close()`；`AfterhourLocation.GetDiscovered()`/`Get(id)`/`IsAvailable()`/`IsClosedByEvent()`/`ActiveEvents`；`ScavHelper.CanScavenge()`/`GetScavTimeLeft()`/`GetMaxScavAttempts()`/`GetMinorWoundChance()`/`GetMajorWoundChance()`/`ScavengeDumpingGrounds()`。
  - 远征/阅读器：`PlayerStore.Instance.expeditionData`；`PaperUIManager.Instance.CloseAllPaperUI()`；`NotebookUIManager.Instance`；`HandnoteUIManager.Instance`；`LogUIManager.Instance`；`RecorderUIManager.Instance`。
- **PRIVATE 禁区**：
  - `PhoneUIManager.currentNumber` / `isCalling` / `isTalking` / `clickTimer`（`private`，判定通话中用 `currentPhoneClient != null || DialoguePhoneUIManager.Instance.currentDialog != null`）
  - `CommissaryUIManager.commissaryElements`、`ExchangeUIManager.exchangeElements`（`private`，直接读 `PlayerStore.Instance.commissaryData` 与 `exchangeManager`）
  - `MapUIManager.inTransit` / `bagShown`（`private`，用 public 属性 `IsInTransit` / `IsOutside` / `Current`）
  - `TransitUI.selected` / `page` / `cards` / `OnTravelClicked`（`private`，直接调用 `MapUIManager.Instance.Travel(AfterhourLocation.Get(id))` 即可绕过 TransitUI 内部选择态！）
  - `LogUIManager.elementList` / `RecorderUIManager.elementList`（`private`，直接读物品 `LOG_CONTENT_TAG` 与 `PlayerStore.Instance.dialogHistory`）

---

## 7. ModScanner 约束与跨系统 PRIVATE 禁区速查表

`ModScanner`（`VERSION = 6`）对所有 Mod DLL 执行静态 IL 扫描，v1.0 桥接设计必须严格遵守：
1. **禁止反射触碰非白名单外部类型与受保护类型**：`GuardTypeNames` 共 20 个类型（含 `ModLoader`/`ModScanner`/`ModReflect`/`SteamManager`/`PaperBookRegistry`/`GunModPlacements`/`ModUIManager` 等）完全不可反射、不可打补丁（仅 `ModUIManager.ShowMod` 允许补丁）。
2. **禁止使用任何 Harmony 重定向特性/方法**：`TargetMethod`/`TargetMethods`/`Transpiler`/`HarmonyReversePatch` 一律触发硬拒绝（`FLAG_*`）。
3. **禁止用反射读取游戏 `private` 字段**：所有状态采集与动作触发均须走纯 C# `public` 路径，零 `System.Reflection`。
4. **高频避坑速查（6 大实盘/设计易错点）**：

| 场景 | 错误写法（Private / Bug） | 正确 PUBLIC 写法 |
|---|---|---|
| 读取顾客预算 | 反射 `StoreClient.clientBudget`（`private`） | `storeClient.GetBudget()` |
| 读取当前活跃事件 | 反射 `StoreEventManager.activeEvents`（`private`） | `StoreStation.Instance.storeEventManager.GetActiveEvents()` |
| 检测出门确认弹窗 | 调用 `MapUIManager.IsShowingGoOutsideConfirm()`（查的是后柜台物品数！） | `MapUIManager.Instance.confirmationPanel.activeSelf` |
| 拨打已知联系人电话 | 反射改 `PhoneUIManager.currentNumber` | `PhoneUIManager.Instance.AutoCall(number)` |
| 夜生活前往某地 | 反射 `TransitUI.OnTravelClicked` | `MapUIManager.Instance.Travel(AfterhourLocation.Get(locationId))` |
| 对付义体人 / 检查是否可开枪 | 按安保警铃（会放跑义体人！）或反射 `pendingSurvivedShot` | 进 `EnterShootingMode()` -> 检查 `CanShoot()` -> `Shoot()` |

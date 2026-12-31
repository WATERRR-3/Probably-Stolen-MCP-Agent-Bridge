# 《深空当铺 / Probably Stolen》核心机制、经济公式与公开 API 审计手册

> **审计基准**：`Assembly-CSharp.dll`（Unity `2021.3.45f2` Mono，`PlayerStore.GAME_VERSION = "1.0.2.2"` / `VERSION 102-Rev2`）  
> **审计范围**：主菜单与开局、日循环与状态机、夜间服务与盗窃/停电、店铺吸引力与展示柜、荒野网络（Wild Network）升级、定价/议价/派系声望、租金/贷款/按揭/结局。  
> **ModScanner 约束**：所有 C# Mod 桥接代码**严禁**访问非公开（`PRIVATE`）字段/方法，严禁反射、线程、文件 IO、原生调用。下文每个模块均明确标注 **PUBLIC（可用）** 与 **PRIVATE（禁碰）**。

---

## 0. 实战 Day 1–8 关键 Bug 源码根因速查

| 线上现象 | 源码根因（100% 实证） | 正确 PUBLIC 接入方式 |
|---|---|---|
| `store.date` 永远返回 `null`，天数缺失 | `StoreDate.SetDateToday()` 在整个 `Assembly-CSharp.dll` 中**零处调用**，`StoreDate.today` 恒为 `null`（废弃遗留类）。 | **`StoreStation.GetDayCounter()`** 或 **`StoreStation.Instance.dayCounter`**（`int`，从 1 开始）；星期 = `dayCounter % 7`（0=周日..6=周六，`StoreCalendar.GetDayOfWeek()`）。 |
| `store.reputations` 的 `strength`/`influence` 全为 0 | 真实声望值存在 `StoreReputation` 的 **PRIVATE** 字段 `double amount` 中；`strength`/`influence`/`maxInfluence` 为未使用的遗留字段。 | 调用 **`rep.GetReputation()`**（返回 `int`）和 **`rep.GetReputationExact()`**（返回 `double`），以及 `StoreReputation.GetReputationStatus(rep.GetReputation())`。 |
| 无法勾选夜间保洁/保险导致垃圾满格、被盗、吸引力暴跌至 125 | `EndOfDayUIManager.OnToggled(StoreService, bool)` 是 `private`，但它内部**仅修改公开字段 `storeService.isUsing = on`** 并调用公开 `RefreshUI()`。 | 遍历 `PlayerStore.Instance.storeService`（`List<StoreService>`），校验 `s.unlocked && !s.isMandatory && !s.IsOnCooldown()` 后直接设置 **`s.isUsing = true/false`**，再调用 `EndOfDayUIManager.Instance?.RefreshUI()`。 |
| 无法查看/购买 Wild Network 升级（Favor 与现金闲置） | `WildNetworkUI.OnUseClicked()` 是 `private`，但其内部扣费与解锁逻辑 **100% 仅依赖公开成员**。 | 遍历 `PlayerStore.Instance.networkUpgrade`（`Dictionary<string, NetworkUpgrade>`），校验 `u.IsReady() && !u.IsUnlocked()` 与 `ps.playerCash + ps.wildFavor >= cost`，优先扣 `wildFavor` 再扣 `playerCash`，调用 **`u.Unlock()`** + `RunStats.OnWildUpgradeBought(cost)` + `WildNetworkUI.RefreshAll()`。 |
| `GetLoan()` / `PaidLoan()` / `OpenDebtsUI()` 调用无效果 | 这 3 个方法在 `Assembly-CSharp.dll` 中均为**空方法体（stub）**。 | 放贷人还款走 `ClientIntent.LOAN_SHARK` 对话；店铺按揭/买断走 `PlayerStore` 的 `TakeMortgage()`、`PayWeeklyMortgage()`、`PayOffMortgage()`、`BuyOutStore()`。 |

---

## 1. 主菜单、开局配置、难度、出身与特质

### 1.1 主菜单与存档流（`MainMenuUIController`, `NewGameData`, `SaveManager`, `AutosaveHelper`）
- **`MainMenuUIController.Instance`**（`MonoBehaviour`，`pub-get priv-set`）：
  - **PUBLIC 字段**：`GameObject newGamePanel`, `creditPanel`, `welcomePanel`, `modPanel`, `skipIntroLock`, `playtestEndedPanel`; `Button startGameButton`; `Toggle skipToggle`, `hardToggle`, `endlessToggle`; `ConfirmPanelUIManager confirmPanelUIManager`; `SaveUIManager saveUIManager`; `TMP_Dropdown localeDropdown`。
  - **PUBLIC 方法**：
    - `bool IsPreviousSaveExist()`
    - `void OnContinueClick()`：继续存档（有黑屏过渡）。
    - `void OnNewGameClick()` / `void OnScenarioContinue(StartingScenario scenario)` / `void OpenPerkInterface()` / `void OnPerksContinue()` / `void StartNewGameClick()` / `void CloseNewGameMenu()`。
    - 快捷出身选择：`OnGeneralistClick()`, `OnWaterMerchantClick()`, `OnScavengerClick()`, `OnFenceClick()`, `OnFarmer()`, `OnGunsmithClick()`, `OnDrugDealer()`, `OnRancher()`, `OnRockBottomClick()` 等。
    - 开关：`OnSkipIntroToggled()`, `OnHardToggled()`, `OnEndlessToggled()`。
    - 面板：`OpenWelcomePanel()`, `CloseWelcomePanel()`, `OpenModPanel()`, `CloseModPanel()`, `OpenCreditPanel()`, `CloseCreditPanel()`, `ClosePlaytestEndedPanel()`。
- **`NewGameData.Instance`**（跨场景开局配置单例）：
  - **PUBLIC 字段**：`StartType startType`, `string startScenarioId`, `bool skipIntro`, `bool endlessMode`, `string difficultyId`, `bool hardMode`, `string customDifficultyCode`, `bool disableTutorialHint`, `int saveSlot`, `string saveFile`, `List<StartingPerk> startingPerks`, `bool isInMainMenu`, `bool isShowcase`, `bool isLoadFromMainMenu`。
  - **PUBLIC 方法**：`static void HardReset()`, `static void HandleInitialItem()`, `static string GetStartDisplayName(StartType, string)`。
  - **程序化发起新局路径**：在主菜单场景设置 `NewGameData.Instance` 的 `startType` / `startScenarioId` / `difficultyId` / `hardMode` / `skipIntro` / `endlessMode` / `disableTutorialHint` / `startingPerks` -> 调用 `MainMenuUIController.Instance.StartNewGameClick()`。
  - **`NewGameData.StartType` 枚举**：
    `NONE=0`, `WATER_MERCHANT=1`, `APPRENTICE=2`, `SCAV=3`, `FENCE=4`, `MOONSHINER=5`, `DRUG_DEALER=6`, `ORGAN_TRADER=7`, `PHARMACIST=8`, `STREET_FOOD_VENDOR=9`, `FARMER=10`, `GUNSMITH=11`, `ROCK_BOTTOM=12`, `RANCHER=13`, `MODDED=14`, `AQUAFARMER=15`。
- **`SaveManager`**（静态工具）：`static bool IsDecoding { get; }`, `static bool HasSave()`, `static void Save()`, `static void Load()`。
- **`AutosaveHelper`**（静态工具）：
  - **PUBLIC 常量/属性**：`SETTLE_SECONDS = 5f`, `LABEL_SECONDS = 1f`; `IsSaveUnderWay`, `IsSaveDue`, `SecondsSinceLastSave`, `QuietSeconds`, `IntervalSeconds`。
  - **PUBLIC 方法**：`string BeginSave()`, `string BeginManualSave()`, `string SaveNow()`, `string GetBlockReason()`, `string GetManualSaveBlockReason()`, `string GetUnsettledReason()`, `string GetBusyHandsReason()`, `string GetPauseMenuReason()`（均返回阻塞原因字符串，为空表示可保存）。
  - 注意：`FindUnsettledReason` 检查 `closeShutterConfirmationPanel`、对话、交易锁等未稳定状态，可用于判断当前是否处于过渡态。

### 1.2 难度系统（`Difficulty` & `DifficultyRules`）
- 访问：`Difficulty.Current`（当前难度）、`Difficulty.Rules`（当前 `DifficultyRules`）、`Difficulty.GetAll()`、`Difficulty.Get(string id)`、`Difficulty.IsHardOrAbove()`。
- 内置 5 个 ID：`cozy` ("Price Gouge", order 100), `normal` ("Mark Up", order 200), `hard` ("Thin Margins", order 300), `challenge` ("Red Ink", order 400), `custom` (order 500, `unranked=true`, `achievementsDisabled=true`)。

**4 档原版难度精确数值表（来自 `Difficulty.Vanilla()` IL）：**

| `DifficultyRules` 字段 | Cozy (`cozy`) | Normal (`normal`) | Hard (`hard`) | Challenge (`challenge`) |
|---|---|---|---|---|
| `retailMarkup`（零售默认加价 %） | `20` | `15` | `0` | `0` |
| `startingRent`（初始周租） | `200` | `200` | `200` | `200` |
| `rentIncreaseMultiplier`（每周涨租倍率） | `1.025` | `1.05` | `1.10` | `1.10` |
| `landlordGraceOwnedAtStart`（开局自带房东宽限） | `true` | `true` | `false` | `false` |
| `powerCostMultiplier` / `startPowerCostBonus` | `1` / `+0` | `1` / `+0` | `2` / `+3` | `2` / `+3` |
| `startJanitorialCostBonus` | `+0` | `+0` | `+3` | `+3` |
| `insuranceCostMultiplier` / `startInsuranceCostBonus` | `1` / `+0` | `1` / `+0` | `2` / `+4` | `3` / `+5` |
| `serviceCostMultiplier`（通用服务倍率） | `1.0` | `1.0` | `1.0` | `1.0` |
| `upgradePriceMultiplier`（Wild 升级倍率） | `1.0` | `1.0` | `1.5` | `2.0` |
| `tradeFavorRate`（交易获取 Wild Favor 比例） | `0.10` | `0.05` | `0.0` | `0.0` |
| `wildServiceFavorRefund`（Wild 夜间服务返还比例） | `0.75` | `0.50` | `0.25` | `0.15` |
| `networkIntroFavor`（荒野网络引导赠送 Favor） | `300` | `200` | `100` | `0` |
| `reputationGainMultiplier` / `LossMultiplier` | `1.5` / `0.5` | `1.0` / `1.0` | `0.75` / `1.25` | `0.5` / `2.0` |
| `appraisalJoinCostMultiplier`（基础 85） | `1` | `1` | `2` | `3` |
| `appraisalProgressGain` / `Loss` Multiplier | `1.25` / `0.5` | `1.0` / `1.0` | `1.0` / `1.5` | `0.75` / `2.0` |
| `vendorPermitFee`（营业许可费，Day 24 起） | `500` | `1500` | `2000` | `3000` |
| `newCustomerDiscount` / `merchantDiscount` | `75` / `10` | `75` / `15` | `35` / `20` | `10` / `25` |
| `supplierMarkupMultiplier` / `inventorMarkup` / `retiredSupplierMarkup` | `1.0` / `0` / `0` | `1.0` / `15` / `15` | `2.0` / `50` / `30` | `3.0` / `100` / `45` |
| `scalperMarkupBase` / `scalperMarkupPerDay` | `0` / `0.5` | `15` / `1.0` | `25` / `2.0` | `25` / `3.0` |
| `propertyBasePrice`（房产基础价） | `12000` | `12000` | `24000` | `36000` |
| `propertyPriceIncreaseStartDay` / `PerDay` / `Cap` | `50` / `+25` / `3000` | `50` / `+50` / `5000` | `50` / `+50` / `10000` | `50` / `+100` / `20000` |
| `mortgageInterestRate`（年化 %）/ `mortgageWeeks` / `DownPaymentShare` | `25%` / `8w` / `20%` | `50%` / `12w` / `15%` | `75%` / `16w` / `12.5%` | `100%` / `16w` / `20%` |
| `augKillPresenceDrop` / `augLeftAlivePresenceRise` | `-25` / `+10` | `-25` / `+10` | `-10` / `+15` | `-8` / `+16` |
| `augWarning` / `augGameOverAtFullPresence` | `true` / `false` | `true` / `false` | `false` / `true` | `false` / `true` |
| `louDemandValue` | `500` | `750` | `1000` | `1500` |
| `wildBailout` / `wildReminders` / `displayCaseTip` / `eventEndCountdown` / `impostorTell` | 全 `true` | 全 `true` | 全 `false` | 全 `false` |

### 1.3 开局出身（`StartingScenario`）
- **PUBLIC API**：`StartingScenario.GetAll()`, `GetVisible()`, `Get(string id)`, `GetByStartType(StartType)`, `GetCurrent()`, `CanStart()`, `IsAvailableInBuild()`, `GetTitle()`, `GetDescription()`, `GetStartWith()`。
- **14 个内置出身**（其中 10 个可玩，4 个 `comingSoon=true` WIP）：
  - **可玩（10）**：`apprentice` (`APPRENTICE`, 新手推荐), `water_merchant` (`WATER_MERCHANT`), `fence` (`FENCE`, 默认 `skipIntro=true`), `junker` (`SCAV`), `rock_bottom` (`ROCK_BOTTOM`, `skipIntro=true`, 极限挑战), `hydroponic_farmer` (`FARMER`), `gunsmith` (`GUNSMITH`, `skipIntro=true`), `chemist` (`DRUG_DEALER`, `skipIntro=true`), `rancher` (`RANCHER`), `aquafarmer` (`AQUAFARMER`, 初始租金更高)。
  - **WIP 不可选（4）**：`organ_trader` (`ORGAN_TRADER`), `street_food_vendor` (`STREET_FOOD_VENDOR`), `moonshiner` (`MOONSHINER`, `hidden=true`), `pharmacist` (`PHARMACIST`, `hidden=true`)。

### 1.4 开局特质（`StartingPerk`, `StartingPerkList`, `StartingPerkContent`）
- **PUBLIC API**：`StartingPerkList.AllPerkDefinitionsWithMods()`, `StartingPerk.IsPerkActive(string id)`, `StartingPerk.GetPerkById(string id)`, `PlayerStore.Instance.startingPerks` (`List<StartingPerk>`), `StartingPerkContent`（运行时特质逻辑：如 `IsAgoraphobiaResting()`, `GetAgoraphobiaRestNightsLeft()`, `GetNightEatingChance(int balance)`）。
- `StartingPerkType` 枚举：`POSITIVE = 0`, `NEGATIVE = 1`, `NEUTRAL = 2`。
- **52 个原版特质及关键数值（`StartingPerkList` 公开常量）**：
  - **正面特质（`cost > 0`）**：
    - `saving` (+1)：初始资金 `+150`（`SAVING_CREDITS = 150`）。
    - `model_citizen` (+1)：初始治安声望 `+30`，举报奖励 `+50%`。
    - `well_connected` (+2)：全派系初始声望 `+15`。
    - `sycophant` (+1)：上层初始声望 `+15`，上层声望获取 `+25%`，上层顾客预算 `+10%`。
    - `alert` (+2)：夜间**免疫盗窃**（`HandleInsurance` 直接跳过）。
    - `sawyer_crew` (+1)：免费保洁服务（被涂鸦时改为 `30 + day/5`）且保洁默认解锁。
    - `diplomatic` (+2)：正面交易声望获取 `+33%`（`×1.33`）。
    - `intimidating` (+2)：威吓加成 `+33%`。
    - `secret_admirer` (+1)：开卷帘门时概率刷秘密仰慕者送礼。
    - `welfare_program` (+1)：定期补贴/救济。
    - `secret_stash` (+1)：初始隐藏暗格/物品。
    - `supplier_connection` (+2)：提前引入供应商，送货快 `1` 天（`SUPPLIER_CONNECTION_DAYS_SOONER = 1`）。
    - `proficient_scavenger` (+1)：拾荒强化。
    - `revolution_sympathizer` (+1)：革命派初始声望 `+25`。
    - `tapehead` (+1)：初始附带磁带。
    - `wild_favorite` (+1)：Wild 升级 `-10%`（`×0.9`），保险 `-50%`（`×0.5`）。
    - `lucky` (+1)：幸运 `+15`。
    - `handy` (+1)：初始附带 `4` 格工具箱（`HANDY_TOOLBOX_SLOTS = 4`）。
    - `tinkerer` (+1)：改装/修理有 `20%` 概率保留材料（`TINKERER_KEEP_CHANCE = 20`）。
    - `vending` (+2)：开局解锁自动售货机。
    - `short_sleeper` (+1)：夜间外出后**不扣**次日普通顾客数。
    - `working_pipes` (+2)：开局通水。
  - **中性/机制改造特质（`type = NEUTRAL`）**：
    - `colorful_character` (+1, val=3), `makeshift_reactor` (+1，关闭电网改用自制反应堆供电), `aug_menace` (+1，Day 1 引入 Aug 机制，击杀奖励 `+25`), `specialist` (0，专精槽 `3`, 影响升级折扣与顾客过滤), `hoarder` (0), `careful_scavenger` (0，拾荒次数 `-2` 换低伤), `prime_real_estate` (0，租金更高 `75` 换每日普通顾客 `+1`)。
  - **负面特质（`cost < 0`）**：
    - `bad_lease` (-1，初始租金 `+40`), `convict` (-1，初始治安 `-30`，举报奖励变动 `25`), `awful_negotiator` (-3，议价/价格劣势 `5%`), `public_enemy` (-2，初始声望 `-15`), `side_street` (-1，基础吸引力 `-50`), `nicotine_addiction` / `narcotic_addiction` / `alcohol_addiction` (-1，各惩罚 `8`), `blackmail` (-2，`-30`), `blabbermouth` (-2，黑市与革命派正面声望获取减半 `×0.5`), `minimalist` (-2，主仓库宽减至 `20`), `ascetic` (-4，主仓库宽减至 `16`), `sentinel` (-3), `agoraphobia` (-1，每次夜间外出后需休息 `2` 晚不可出门), `night_eating` (-1，每晚消耗 `200 kcal`，缺口每 `200 kcal` 增加 `20%` 吃掉店里食物概率), `banned_commissary` (-1), `maimed` (-2), `gambling_addiction` (-1，自动强买彩票/刮刮卡), `wild_bad_side` (-1，Wild 升级 `+10%` `×1.1`，保险 `+50%` `×1.5`), `unlucky` (-1，幸运 `-15`), `illiterate` (-1), `degenerative_osteoarthritis` (-1), `known_snitch` (-2，声望 `-10` 且屏蔽部分顾客)。

---

## 2. 核心日循环、日期系统与店铺状态机

### 2.1 状态枚举与天数真相
- **`PlayerStore.StoreState`**：
  - `CLOSED = 0`（打烊夜间，可外出/使用机器/点击地铺睡觉）
  - `OPEN = 1`（营业中，可摇铃叫客、交易、打烊）
  - `MORNING = 2`（清晨未开门，展示晨报 `StartOfDayUIManager`，可调整展示柜、开卷帘门）
- **`PlayerStore.PlayerLocation`**：`IN_STORE = 0`, `INVENTOR = 1`。
- **真实天数与星期（彻底弃用 `StoreDate`）**：
  - `StoreStation.GetDayCounter()` / `StoreStation.Instance.dayCounter`（`int`，在 `BeginDay() -> StoreStation.StartDay()` 时 `+1`）。
  - 星期计算：`dayCounter % 7`（`0=周日, 1=周一, 2=周二, 3=周三, 4=周四, 5=周五, 6=周六`），对应 `StoreCalendar.GetDayOfWeek()`。
  - `StoreStation.StartDay()` 副作用：
    1. `dayCounter++`
    2. `storeEventManager.OnDayStart()`
    3. 每 5 天（`dayCounter % 5 == 0`）若 `wrongfulReportCount > 0` 则 `-1`
    4. 随机刷新 `todayGutterflowPurity` (`8000..8999`) 与 `todayRustwaterPurity` (`9000..9150`)
    5. `HandleFaction()`, `HandleOrder()`, `HandleStoreRequests()`
    6. 遍历 `PlayerStore.Instance.networkUpgrade.Values` 调用 `OnDayStart()`（冷却 `-1`）

### 2.2 完整单日状态机流转

```
[MORNING (2)]
  ├─ StartOfDayUIManager.UIPanel 显示晨报（PlayerStore.nightLogs / shownNightLogs）
  ├─ 关闭晨报: StartOfDayUIManager.Instance.OnStartDayButtonClicked() -> HideUI()
  ├─ 布置展示柜 / 整理库存 / 隐藏违禁品至暗格
  └─ 开门: StoreShutterButton.Instance.OpenShutter() (或 OnClick())
       ├─ 执行 StoreShutterButton.HandlePermit()（若解锁 Gun Permit I/II/III 且治安声望 >= 20/50/80，自动发放对应枪证到柜台）
       └─ PlayerStore.OpenShutter() -> storeState = OPEN (1)，生成今日顾客栈 clientStack
[OPEN (1)]
  ├─ 叫下一位顾客: StoreBell.OnClick() / PlayerStore.Instance.TryCallNextClient()
  │    前提: PlayerStore.CanNextClient() == true
  │    (clientStack.Count > 0 && !IsEndingOnScreen && !isShot && !isHandlingShootout && !isClientBeingArrested && currentClientInstance == null)
  ├─ 顾客交互: 对话 / 买卖 / 议价 / 检验 / 举报 / 赶人
  │    赶人: StoreDismissButton.OnClick() / PlayerStore.TryPlayerDismissCurrentClient(bool callNext)
  │    前提: lockNextBellFlag <= 0 && IsClientPresent() && CanDismissCurrentClient() (client.dismissable == true)
  └─ 打烊: StoreShutterButton.Instance.OnClick() / CloseShutter()
       ├─ 检查锁定: lockShutterButtonFlag <= 0 && !isClientBeingArrested && !isHandlingShootout && CanEndDay()
       │    注意: CanEndDay() 检查 clientStack 和 currentClientInstance 中**不能存在 dismissable == false 的强制剧情/收租/安检顾客**！
       ├─ 若 clientStack.Count > 0: 打开 StoreUIManager.Instance.closeShutterConfirmationPanel
       │    确认早关门: StoreShutterButton.Instance.EndAndClose()
       │    取消: StoreUIManager.Instance.closeShutterConfirmationPanel.SetActive(false)
       └─ EndAndClose():
            设置 visitLeftTonight = 1, healthData.wentToAfterhoursLastNight = false,
            RemoveNotOwnedItemFromTable(), PlayerStore.EndDay() -> storeState = CLOSED (0),
            DismissClientStack(), UpdateServiceCost()
[CLOSED (0)]
  ├─ 夜间整理 / 操作机器 / Wild Network 升级 / 电话 / 垃圾桶地下交易 / 外出 Afterhours (MapUIManager)
  ├─ 点击地铺睡觉: StoreBedroll.OnClick() 或 MapUIManager.Instance.Sleep()
  │    -> PaperUIManager.Instance.CloseAllPaperUIForSleep()
  │    -> EndOfDayUIManager.Instance.OpenUI()（显示夜间服务平板）
  ├─ 勾选/取消夜间服务: 修改 StoreService.isUsing + EndOfDayUIManager.Instance.RefreshUI()
  └─ 确认入睡: EndOfDayUIManager.Instance.OnEndDayButtonClick()
       -> 黑屏序列内调用 PlayerStore.EndNight() -> PlayerStore.BeginDay() -> StartOfDayUIManager.OpenUI()
       -> storeState = MORNING (2)
```

### 2.3 日历与状态面板（`StoreCalendar`, `AdvCalendarUIManager`）
- **`StoreCalendar`**（桌面日历交互体）：`TextMeshProUGUI dayTMP`, `string GetDayOfWeek()`, `void OnClick()`（打开 `AdvCalendarUIManager.Instance.ToggleUI()`）。
- **`AdvCalendarUIManager.Instance`**：
  - **PUBLIC 字段**：`GameObject UIPanel`, `calendarSection`, `nightlyReportSection`, `statusSection`; `TextMeshProUGUI detailNameTMP`, `detailDescriptionTMP`, `totalWealthTMP`, `currentCreditTMP`, `redeemedTokenTMP`, `storeAttractivenessTMP`, `landlordTMP`, `mentorTMP`。
  - **PRIVATE（禁碰）**：`List<CalendarDayElement> dayElements`, `CalendarDecorationTab decorationTab`。
  - **PUBLIC 方法**：`OpenUI()`, `CloseUI()`, `ToggleUI()`, `OnCalendarButtonClicked()`, `OnNightlyReportButtonClicked()`, `OnStatusButtonClicked()`, `OpenUIFromNightlyReport()`, `UpdateAttractivenessSubsection()`, `static string GetFormattedDayDisplay(int day)`, `static int GetNextDay(int today, int targetWeekday, int which)`。
  - **注**：晨报记录存在 **`PlayerStore.Instance.nightLogs`**（待读）与 **`PlayerStore.Instance.shownNightLogs`**（今日已展示列表），均为 **PUBLIC `List<string>`**！

---

## 3. 夜间服务、电力、保洁/垃圾、保险与盗窃机制

### 3.1 `StoreService` 与 `EndOfDayUIManager` 公开操控协议
- **数据源**：`PlayerStore.Instance.storeService`（`List<StoreService>`），或用静态快捷方法 `StoreService.FindServiceByID(string id)`、`GetPowerService()`、`GetJanitorialService()`、`GetInsuranceService()` 等。
- **`StoreService` 全 PUBLIC 字段**：
  - `string id`, `string displayName`, `string description`, `string tooltip`
  - `int cost`（调用 `PlayerStore.Instance.UpdateServiceCost()` 或 `service.UpdateCost()` 后为当晚实时费用）
  - `bool unlocked`（是否已解锁显示在平板上）
  - `bool introduced`（是否已经剧情引入）
  - `bool isUsing`（**核心开关！** 是否开启该服务）
  - `bool isMandatory`（强制开启，不可取消勾选；`BuildServiceRow` 会强置 `isUsing = true`）
  - `int totalCooldown`, `int currentCooldown`（冷却期内 `IsOnCooldown() == true`，`BuildServiceRow` 会强置 `isUsing = false`）
- **如何安全切换服务（100% PUBLIC，零反射）**：
  1. 校验 `service.unlocked && !service.isMandatory && !service.IsOnCooldown()`。
  2. 设置 `service.isUsing = targetState;`
  3. 若当前 `EndOfDayUIManager.Instance != null && EndOfDayUIManager.Instance.IsOpen`，调用 `EndOfDayUIManager.Instance.RefreshUI()`（会重算总费用与余额标红、刷新 `endDayButton` 是否可点）。
  4. **重要校验**：`EndOfDayUIManager.RefreshUI()` 计算所有 `unlocked && isUsing` 服务总价 `totalCost`，当 `totalCost > 0 && playerCash < totalCost` 时会禁用入睡按钮（`endDayButton.SetInteractable(false)`）。
  5. **跨天持久性**：`EndNight()` 扣费后**不会**重置 `isUsing = false`（除非该服务有 `totalCooldown > 0` 进入冷却，次日 `BuildServiceRow` 会将其置 `false`）。所以一旦开启保洁/保险，后续每晚自动保持开启，直到玩家手动关闭或余额不足！
- **Wild Favor 返还机制（`PlayerStore.EndNight()` 实证）**：
  - 以下 **5 项** 夜间服务扣费时会自动返还 Wild Favor：`INSURANCE_SERVICE`, `BUY_REFERAL`, `SELL_REFERAL`, `WILD_FIXER`, `CRIMINEL_NETWORK`。
  - 返还公式：`wildFavor += (int)(service.cost * Difficulty.Rules.wildServiceFavorRefund * Difficulty.Rules.wildFavorGainMultiplier)`（Normal 难度返还 50%！）。

### 3.2 全部 13 项夜间服务与实时费用公式（`StoreServiceSheet` & `StoreService.UpdateCost()`）

| Service ID | 初始解锁 | 强制/冷却 | 实时费用公式（最终均乘以 `Rules.serviceCostMultiplier`） | 核心效果 |
|---|---|---|---|---|
| `POWER_SERVICE` | `true` (`isUsing=true`) | 0 | `(5 + day/10) * Rules.powerCostMultiplier`。若有 `POWER_HIJACK` -> `0` 且强开；若停电事件 -> `0`；若 `MakeshiftReactor` -> `0` 且隐藏关闭 | 维持店铺供电（`isPowerOn`） |
| `JANITORIAL_SERVICE` | `false`（引入或 `SawyerCrew` 解锁） | 0 | 正常：`3 + day/10`；被涂鸦时：`75 + day/10`；`SawyerCrew`：正常 `0`，涂鸦 `30 + day/5`；若 `BM_DISTRUSTED` 触发则 `×2` | 清理垃圾、清空垃圾桶并结算地下交换、清除涂鸦 |
| `INSURANCE_SERVICE` | `false`（引入解锁；若 Cartel 保护生效或 `BM_UNINSURABLE` 则强制锁定 `unlocked=false`） | 0 | `(GetTotalEstimatedValue() / 400 + 3) * (LLTARGET ? 2 : 1) * Rules.insuranceCostMultiplier * (WildFavorite ? 0.5 : 1) * (WildBadSide ? 1.5 : 1)` | 免除夜间被盗损失并清零 `dayWithoutInsurance`（返 Favor） |
| `CARTEL_PROTECTION` | `false` | `isMandatory=true` | 0（或由帮派剧情控制） | 激活期间免疫普通盗窃且替代保险 |
| `SEC_INFORMANT` | `false`（升级解锁） | 0 | 固定 `10` | 提前预警安全检查（Inspection Early Warning） |
| `BUY_REFERAL` | `false`（升级解锁） | 0 | 固定 `10` | 次日展示柜吸引顾客槽位 `+1`（返 Favor） |
| `SELL_REFERAL` | `false`（升级解锁） | 0 | 固定 `10` | 引导额外卖家顾客（返 Favor） |
| `CRIMINEL_NETWORK` | `false`（升级解锁） | 冷却 `3` 天 | 固定 `45` | 引导黑市/犯罪网络顾客（返 Favor） |
| `WILD_FIXER` | `false`（升级解锁） | 0 | 按 `GetWildFixerTier()`（1/2/3）：`WILD_FIXER_FEE = [25, 45, 70]` | 调用 `secData.OnFixerUsed()` 清除犯罪记录/证据（百分比 `[15, 20, 25]%` / 固定 `[50, 150, 400]`，返 Favor） |
| `CURRENT_CONVERTER_SERVICE` | `false` | 0 | 由 `CurrentConverterHelper.UpdateServiceCost()` 按电量与 `POWER_HIJACK` 折扣（15%/25%/50%）计算 | 电网电流转换器供能 |
| `HYPERTECH_SMUGGLER_SERVICE` | `false`（高级升级） | 冷却 `5` 天 | 固定 `500` | 召唤高科技走私商 |
| `DEBRIS_REMOVAL_SERVICE` | 有残骸堆时解锁 | 0 | 固定 `50` | 清除店铺残骸堆 |
| `BUTCHER_HUNTING_SERVICE` | 屠夫猎杀剧情且 Sawyer 报价后解锁 | 0 | 固定 `500` | 雇佣人员应对屠夫追杀 |

### 3.3 垃圾（`garbageLevel`）、停电（`isPowerOn`）与被盗（`HandleInsurance`）精确规则
1. **垃圾与保洁（`PlayerStore.HandleJanitorial()` & `ClearTrash()`）**：
   - 保洁未解锁时跳过。
   - 已解锁但 **`!isUsing`**：`garbageLevel = Math.Min(garbageLevel + 2, 10)`，记录 `NightLog.StorefrontNotCleaned(...)`。
   - 已解锁且 **`isUsing`**：
     - 若 `exchangeManager.isExchangeUnlocked && !StoreReputation.IsPerkUnlocked("BM_DISTRUSTED")`：执行 `exchangeManager.Reset()` -> `HandleExchange()`（扫描垃圾桶内物品换货）。
     - 执行 `ClearTrash()`：`garbageLevel = 0`，销毁垃圾桶内所有非危险废物（`!IsHazardousWaste`）且非保留物品（`!IsKeptInTrash`）。
     - 执行 `exchangeManager.TransferBuffer()`（发放换货奖励）。
     - 若 `isVandalized`：清零 `isVandalized = false`, `daySinceLastVandalism = 0`。
2. **电力（`UpdatePowerState()` & `HandlePower()`）**：
   - 若持有 `MakeshiftReactor` 特质：`isPowerOn = ReactorHelper.IsStorePowered()`。
   - 否则：`isPowerOn = GetPowerService().isUsing || NetworkUpgrade.IsPowerHijackUnlocked()`。
   - 若 `!isPowerOn`：开启 `StoreUIManager.Instance.darknessPanel`（昏暗面板），记录 `NightLog.PowerOff()`，依赖店电的机器与警报停摆。
3. **盗窃与保险（`PlayerStore.HandleInsurance()`）**：
   - 先处理警报器：`bool alarmActive = isSecurityAlarmActive; isSecurityAlarmActive = false;` 若激活则调用 `MachineAlarm.Operate(FindAlarmeItem())`。
   - 若保险未解锁 -> 跳过。
   - 跳过引导保护期：若 `skipIntro && dayCounter < startingDay + 3`（`SKIP_INTRO_BURGLARY_GRACE_DAYS = 3`），仅记录宽限倒计时并返回（另有 `SKIP_INTRO_HIDDEN_BURGLARY_GRACE_DAYS = 2` 隐藏宽限判断）。
   - 若 `GetCartelProtectionService().IsActive()` 或 `StartingPerk.IsAlert()` -> 免疫盗窃并返回。
   - **已买保险（`isUsing == true`）**：`dayWithoutInsurance = 0`，记录 `InsurancePaid()`；6% 概率弹出“保险拦截了一次入室盗窃”日志（零损失）。
   - **未买保险（`isUsing == false`）**：
     - `dayWithoutInsurance++`
     - 若解锁 `SEC_VIP` 声望特权 -> 概率 `-100000`（完全免疫）。
     - 否则每晚被盗概率（%）：
       $$\text{BurglaryChance} = 33 + (\text{LLTARGET} ? 33 : 0) - (\text{SEC\_PROTECTION} ? 16 : 0) + 5 \times \text{dayWithoutInsurance}$$
     - 若 `RNG.Roll(BurglaryChance)` 命中：
       - 若有警报器激活，再掷 `RNG.Roll(MachineAlarm.GetAlarmeStopRate(alarm) + 1)`；成功则拦截（`BurglaryAlarmStopped`）。
       - 否则从 `GetRandomBurglaryEligibleItem()` 随机抽取 1 件物品执行 `StealItem(item)` 永久偷走！

---

## 4. 店铺吸引力、展示柜与装饰/海报机制

### 4.1 精确吸引力公式（`PlayerStore`）
- **基础吸引力**：
  $$\text{BaseAtt} = \text{baseStoreAttractiveness} - (\text{StartingPerk.IsSideStreet()} ? 50 : 0)$$
  - `baseStoreAttractiveness` 初始值为 **`250`**。
  - Wild Network 装修升级 `RENOVATION1` / `RENOVATION2` / `RENOVATION3` 每级 **`+150`**（`NetworkUpgradeList.RENOVATION_ATTRACTIVENESS = 150`），最高基础 `250 + 450 = 700`。
- **垃圾惩罚（`GetTrashAttPenalty()`）**：
  - 当 `garbageLevel <= 2` 时，惩罚 = **`0`**。
  - 当 `garbageLevel >= 3` 时（最高 `10`）：
    $$\text{TrashPenalty} = \lfloor \frac{\text{garbageLevel} \times 5}{100} \times \text{BaseAtt} \rfloor$$
  - 例：`BaseAtt = 250, garbageLevel = 10` -> 扣 `50% = 125` -> 实得 `125`！
- **当前总吸引力（`GetCurrentStoreAttractiveness()`）**：
  $$\text{CurrentAtt} = \text{BaseAtt} - \text{TrashPenalty} + \text{projectorAttractivenessBonus}$$
  - `projectorAttractivenessBonus` 来自全息投影机（`MachineProjector`），每晚 `EndNight()` 会清零后由夜间机器循环重新注入。
  - 注意：`AdvCalendarUIManager.METER_MAX_ATTRACTIVENESS = 1000`（UI 进度条上限 1000）。

### 4.2 吸引力阈值全表（`StoreClientManager` PUBLIC 常量）

| 常量名 | 阈值 | 精确效果（已核对 IL） |
|---|---|---|
| `MINIMUM_ATT_DISPLAY_CASE` | `100` | `< 100` 时 `HandleShowcaseClient()` 直接跳过，**展示柜完全不刷客**！ |
| `ONE_NORMAL_ATT_THRESHOLD` | `200` | `>= 200` 且 `!isVandalized` -> 每日普通顾客 `+1` |
| `TWO_NORMAL_ATT_THRESHOLD` | `250` | `>= 250` 且 `!isVandalized` -> 每日普通顾客再 `+1`（累计 2） |
| `THREE_NORMAL_ATT_THRESHOLD` | `500` | `>= 500` 且 `!isVandalized` -> 每日普通顾客再 `+1`（累计 3） |
| `EXTRA_BUDGET_10_THRESHOLD` | `300` | `>= 300` -> 顾客预算 `+10%`（`StoreClient.ApplyBudgetModifier`） |
| `RICH_CUSTOMER_400_THRESHOLD` | `400` | `GetAttractivenessTier()` 返回 **`1`**（解锁中产/富客池） |
| `EXTRA_BUDGET_25_THRESHOLD` | `450` | `>= 450` -> 顾客预算 `+25%`（不与 10% 叠加，按最高档生效） |
| `EXTRA_BUDGET_50_THRESHOLD` | `600` | `>= 600` -> 顾客预算 `+50%` |
| `RICH_CUSTOMER_650_THRESHOLD` | `650` | `GetAttractivenessTier()` 返回 **`2`**（解锁顶级富客池） |
| `EXTRA_BUDGET_75_THRESHOLD` | `750` | `>= 750` -> 顾客预算 `+75%` |
| `EXTRA_BUDGET_100_THRESHOLD` | `900` | `>= 900` -> 顾客预算 **`+100%`**（翻倍） |

- **每日普通顾客数公式（`StoreClientManager.GetNormalCustomerCount()`）**：
  - 初始 `count = 0`
  - 若 `LLPOORREVIEWS` 解锁：`count -= 1`（100% 触发）
  - 若 `LLREFERAL` 解锁：`count += 1`（100% 触发）
  - 若 `!isVandalized`：`CurrentAtt >= 200` (+1), `>= 250` (+1), `>= 500` (+1)
  - 若 `PrimeRealEstate` 特质：`count += 1`
  - 若 `healthData.wentToAfterhoursLastNight && !ShortSleeper`：`count -= 1`
  - 最终 `Mathf.Clamp(count, 0, 6)`。
- **顾客预算叠加公式（`StoreClient.ApplyBudgetModifier()`）**：
  - 在基础 `clientBudget` 上依次累加百分比加成（均为对原 `baseBudget` 或当前值的乘加）：
    - `UL_TOP_REVIEW` (`+25%`)、`SEC_RELIABLE_VENDOR` (`+50%`)、`Sycophant` 对上层顾客 (`+10%`)、`NetworkUpgrade.GetEndorsementTier() * 25%`（0/25/50/75%）、以及上述 `CurrentAtt` 最高档（`+10/25/50/75/100%`）。

### 4.3 展示柜机制（`ShowcaseHelper`, `EmporiumEntry`）
- **展示柜网格尺寸（`EmporiumEntry` 常量）**：初始 `7×5` -> `SHOWCASE_I` 升级为 `8×6` -> `SHOWCASE_II` 升级为 `9×7`。
- **展示柜吸引客位（`PlayerStore.GetShowcaseTypeVisitorCount()`）**：
  - 基础 `1` + (`BUY_REFERAL.isUsing` ? `+1` : `0`) + (`SHOWCASE_I` ? `+1` : `0`) + (`SHOWCASE_II` ? `+1` : `0`) - 涂鸦扣减（`isVandalized` 最多扣至保底 `1`）。
- **选客规则（`ShowcaseHelper.GetDisplayCaseType()` & `HandleDisplayCase()`）**：
  - 第 1 天若非 `skipIntro`，不刷展示柜顾客；`CurrentAtt < 100` 不刷展示柜顾客。
  - 统计 `EmporiumEntry.Instance.showcaseElement.childItems` 中属于 `TypeHelper.MAJOR_TYPES_LIST` 的各主品类总价值，降序取前 `GetShowcaseTypeVisitorCount()` 个品类，生成对应品类买家（`T3_SPAWN_DAY = 14` 天后开始刷 T3 武器/药品买家）。
  - 特殊招牌：`sign_firearm` / `sign_firearm_heavy`（40% 概率刷枪械买家），`sign_ruined_machine`（45% 基础概率刷废机买家）。
  - 风险检测（**PUBLIC**）：`ShowcaseHelper.IsShowCaseContainSeriousContraband()`、`IsShowCaseContainSeriousStolen()`、`HasMerchandise()`、`GetDisplayCasePrediction()`（返回预测吸引的顾客列表！）。

### 4.4 装饰与墙面海报（`StoreDecorationHelper`, `StorePoster`, `StorePosterHelper`）
- **装饰系统（`StoreDecorationHelper`）**：4 个装饰槽位 `door`, `lights`, `lights_shutter`, `side_table`（目前原版含 `xmas` 圣诞主题及 `ornaments`/`lights` 图层），纯视觉装饰，**不加吸引力**；公开 API：`GetAll()`, `GetUnlocked(slotId)`, `GetActive(slotId)`, `SetActive(slotId, decorationId)`, `SetLayer(decorationId, layerId, isOn)`。
- **海报系统（`StorePoster.Instance` & `StorePosterHelper`）**：
  - 海报后方关联隐藏格 `EmporiumEntry.Instance.hiddenElement` / `posterHolderElement`！
  - `StorePoster.Instance`: PUBLIC `bool isPulled`, `void OnClick()`, `void PullDown(bool mute)`, `void PullUp(bool mute)`, `void SetPoster(string posterId)`。
  - `StorePosterHelper`: `GetHeldItems()`, `GetHungItem()`, `Hang(GameItem)`, `GetAll()`（`nutrifruit_damaged`, `nutrifruit_new`, `xmas`）。

---

## 5. 荒野网络（Wild Network）与全部升级树

### 5.1 Wild Favor（`PlayerStore.Instance.wildFavor`）获取与消费
- **获取渠道**：
  1. 买卖交易（`StoreReputation.OnItemTraded`）：若 `Rules.tradeFavorRate > 0`（Cozy `10%`，Normal `5%`，Hard/Challenge `0%`），每笔交易 `wildFavor += Round(|value| * tradeFavorRate * wildFavorGainMultiplier)`。
  2. 下层派系正向声望变动（`StoreReputation.ModReputation(FACTION_LOWER_LEVEL, int value, bool)`）：当 `value > 0` 时，`wildFavor += value * 40`！
  3. Wild 夜间服务返还（`INSURANCE_SERVICE`, `BUY_REFERAL`, `SELL_REFERAL`, `WILD_FIXER`, `CRIMINEL_NETWORK`）：`cost * wildServiceFavorRefund * wildFavorGainMultiplier`。
  4. 荒野网络初次引导：`Rules.networkIntroFavor`（Cozy 300 / Normal 200 / Hard 100 / Challenge 0）。
- **消费规则（`WildNetworkUI.OnUseClicked()` IL 实证）**：
  - **可支付判定**：`ps.playerCash + ps.wildFavor >= cost`。
  - **扣款顺序**：优先扣除 `wildFavor`，不足部分从 `playerCash` 补足（即 `wildFavor` 等价于 1:1 专用于 Wild Network 的代金券！）。

### 5.2 `NetworkUpgrade` 公开 API 与状态值
- **存储位置**：`PlayerStore.Instance.networkUpgrade`（`Dictionary<string, NetworkUpgrade>`）。
- **状态字段 `int state`**：`1` = 未解锁/待购买，`2` = 已解锁（`IsUnlocked()` 即 `state == 2`）。
- **前置与就绪检查（全 PUBLIC）**：
  - `bool IsUnlocked()`（`state == 2`）
  - `bool IsHavePrerequisite()`（检查 `List<string> prerequisite` 全部 `IsUnlocked()`）
  - `string GetMissingPrerequisite()`
  - `bool IsReady()`（`!IsLockedForRun(id) && IsHavePrerequisite() && (cooldownDuration == 0 || cooldownCurrent == 0) && state == 1`）
  - `static bool IsHiddenForRun(string id)` / `static bool IsLockedForRun(string id)`
  - `string GetLocalizedTitle()` / `GetLocalizedSubtitle()` / `GetLocalizedDescription()`
  - `int GetCost()` 精确公式：
    $$\text{Cost} = \text{Round}\Big(\text{cost} \times \text{Rules.upgradePriceMultiplier} \times (\text{LLPILLAR} ? 0.85 : 1) \times (\text{WildFavorite} ? 0.9 : 1) \times (\text{WildBadSide} ? 1.1 : 1) \times \frac{\text{SpecialistHelper.GetPricePercent}(id)}{100}\Big)$$
- **ModScanner 安全购买流程（复刻私有 `OnUseClicked()`）**：
  ```csharp
  PlayerStore ps = PlayerStore.Instance;
  if (!ps.networkUpgrade.TryGetValue(upgradeId, out NetworkUpgrade upg)) return Fail("unknown upgrade");
  if (!upg.IsReady() || upg.IsUnlocked()) return Fail("not ready or already unlocked");
  int cost = upg.GetCost();
  if (ps.playerCash + ps.wildFavor < cost) return Fail("insufficient funds");
  int cashSpent = 0;
  if (ps.wildFavor >= cost) { ps.wildFavor -= cost; }
  else { cashSpent = cost - ps.wildFavor; ps.wildFavor = 0; ps.playerCash -= cashSpent; }
  RunStats.OnWildUpgradeBought(cashSpent); // PUBLIC static
  upg.Unlock(); // PUBLIC: sets state=2, runs NetworkUpgradeList.UnlockActions[id], sets cooldown, fires ModHook
  if (WildNetworkUI.IsOpen) WildNetworkUI.RefreshAll(); // PUBLIC static
  ```
- **注意**：`WildNetworkUI.Open(bool debug)` / `Close()` / `IsOpen` / `RefreshAll()` 均为 PUBLIC static；`selectedId`/`slots`/`OnUseClicked` 均为 **PRIVATE（禁碰）**。

### 5.3 全量 Wild Network 升级清单（`NetworkUpgradeList` 全部原版升级）

| 类别（Subtitle / Tab） | Upgrade ID | 基础费用 | 前置条件 | 关键效果 / 备注 |
|---|---|---|---|---|
| **Store（店铺设施）** | `SHOWCASE_I` ⭐ | `200` | 无 | 展示柜扩至 `8×6`，展示柜客位 `+1` |
| | `SHOWCASE_II` | `500` | `SHOWCASE_I` | 展示柜扩至 `9×7`，展示柜客位再 `+1` |
| | `RENOVATION1` / `2` / `3` | `500` / `750` / `1000` | 逐级递进 | 每级基础吸引力 `+150`（共 `+450`） |
| | `DOSSIER_UPGRADE` | `300` | 无 | 文件夹扩容至 `17×10`（`EmporiumEntry.UpgradeDossier()`） |
| | `TRASHCAN_UPGRADE` | `300` | 无 | 垃圾桶扩容至 `17×10`（`EmporiumEntry.UpgradeTrashcan()`） |
| | `VENDING_MACHINE` | `1200` | 无 | 解锁自动售货机 |
| | `VENDING_FOUNTAIN` | `1200` | 无 | 解锁自动售水机 |
| **Service（服务）** | `POWER_HIJACK` / `2` / `3` | `300` / `600` / `1000` | 逐级递进 | 1 级免常规电费并永开；1/2/3 级电流转换器费用减免 `15%`/`25%`/`50%` |
| | `COMMERCIAL_POWER` | `350` | 无 | 商用电力（电池充能速度 `+100`） |
| | `MARKETPLACE_REQUESTS` | `250` | 无 | 解锁市场订单系统（`StoreRequest`） |
| | `COUNTERFEIT_SPOTTING` | `350` | 无 | 解锁假货识别辅助 |
| **Referral（引荐）** | `BUY_REFERAL` ⭐ | `200` | 无 | 解锁夜间买家引荐服务（10/晚，展示柜客位 +1） |
| | `SELL_REFERAL` | `200` | 无 | 解锁夜间卖家引荐服务（10/晚） |
| | `CRIMINEL_NETWORK` | `350` | 无 | 解锁夜间犯罪网络服务（45/晚，冷却 3 天） |
| | `UNDERGROUND_EXCHANGE_ACCESS` | `300` | 无 | 解锁垃圾桶地下以物易物（`exchangeManager.isExchangeUnlocked = true`） |
| | `WINEMAKER` ⭐ | `200` | 无 | 引入酿酒师 |
| | `RETIRED_CHEMIST` | `1000` | 无 | 引入退休化学家 |
| | `RETIRED_RANCHER` | `750` | 无 | 引入退休牧场主 |
| | `RUINED_MACHINE_UNLOCK`（`hidden`）/ `1` / `2` / `3` | `300` / `350` / `400` / `600` | 1->2->3 | 废旧机器拆解线（送新手工具套件） |
| | `HYPERTECH_SMUGGLER` ⭐ (`Advanced` tab) | `2500` | 无 | 解锁高科技走私商服务（500/次，冷却 5 天） |
| **Favor（人情/保命）** | `LANDLORD_GRACE`（可重复，`heldUntilUsed`） | `100`（每次递增/×2） | 无 | 交不起房租时免于直接 Game Over，改为欠租顺延下周 |
| | `SEC_GRACE`（可重复） | `250`（递增 `+100`） | 无 | 监狱/逮捕保释宽限 |
| **Informant（线人/洗白）** | `INSPECTION_INFORMANT` | `300` | 无 | 解锁安检预警服务（10/晚） |
| | `WILD_FIXER` / `2` / `3` | `350` / `450` / `550` | 逐级递进 | 解锁/升级夜间清道夫（25/45/70 晚费，清除犯罪证据） |
| | `EVIDENCE_REMOVAL`（冷却 `14` 天） | `500` | 无 | 立即大幅清除治安证据 |
| **Introduction / Shareholder** | `BREWER` ⭐ / `MINER` / `CHEMIST` / `PHARMA` | `200` / `250` / `250` / `300` | 无 | 介绍四大电话供应商 |
| | `*_SHAREHOLDER`（4 项） | `1450` / `900` / `1440` / `2500` | 对应供应商 | 供应商入股分红（`ShareholderHelper.AnnounceDividends()`） |
| **Supplier（Jackson）** | `JACKSON1` / `JACKSON2` / `JACKSON_SPECIAL_STOCK` | `400` / `650` / `1250` | 1->2->Special | Jackson 机器店投资（10/20 增值与特殊进货） |
| **Water / Aquaculture** | `WATER_TRADER` ⭐ / `GUTTERFLOW_TAP` / `RUSTWATER_TAP` | `350` / `250` / `350` | WT->GF->RW | 水商与水龙头改造 |
| | `AQUACULTURE` ⭐ / `AQUACULTURE_II` | `400` / `1200` | WT->AQ->AQ2 | 水产养殖线 |
| **Hydroponic** | `RETIRED_FARMER` / `PLANT_DNA` | `350` / `1250` | Farmer->DNA | 水培农场与植物基因（送 4 张 DNA 盘） |
| **Gunsmith** | `RETIRED_GUNSMITH` / `AMMO_RELOADING` | `650` / `200` | Gunsmith->Ammo | 枪匠与弹药复装 |
| | `GUN_PERMIT_I` / `II` / `III` | `300` / `600` / `900` | I->II->III | 需治安声望 `20`/`50`/`80`，开门自动发枪证 |
| **Advanced / Endorsement** | `ENDORSEMENT1` / `2` / `3` | `2500` / `5000` / `10000` | 1->2->3 | 每级所有顾客预算 `+25%`（最高 `+75%`） |
| **Decoration** | `XMAS_DECORATION` (`Decoration` tab) | `200` | 无 | 解锁圣诞店铺装饰 |

---

## 6. 定价公式、议价系统与派系声望/特权

### 6.1 物品定价流水线（`GameItem.GetCurrentValue` / `GetNegociatedValue` / `ComposeItemValue`）
- **基础加价率（`PlayerStore` PUBLIC 字段）**：
  - `retailMarkup`：普通零售加价 %（Cozy 20 / Normal 15 / Hard 0 / Challenge 0）。
  - 违禁品加价 %（由 `ScaleContrabandMarkup(base)` 乘以 `Rules.contrabandMarkupMultiplier`）：
    `contrabandMarkupLow = 35`, `contrabandMarkupMid = 70`, `contrabandMarkupHigh = 100`, `contrabandMarkupCritial = 150`（注意拼写 `Critial`）。
- **分阶段估值公式（`GameItem.AccumulateFeatureStages` + `ComposeItemValue`）**：
  1. `totalBase = unitValue + GetComplexeItemValue()`
  2. 遍历所有 `!isDisabled` 的 `ItemFeature`，按 `ItemFeature.GetValueStage()` 分类汇总：
     - Stage `0`（`innateMult`，累加百分比）：物品固有品相/特征修正。
     - Stage `1`（`marketMult`，累加百分比）：市场/活动/零售加价（`retailMarkup` 若 `IsApplyMarkUp()` 且尚未有 `retailMarkUp` 特征则加入；`includeEvents` 时累加 `storeEventManager.GetActiveEventsForPricing()` 中匹配 `item.IsTag(negData.itemType)` 的 `negData.value`）。
     - Stage `2`（`finalFactor`，连乘系数）：每次乘以 `Math.Max(0.0, 1.0 + mod / 100.0)`（议价、勒索、威吓等交易级修正）。
  3. 非装水容器估值（`ComposeStagedValue`）：
     $$\text{Value} = \text{Round}\Big(\big(\max(0, \text{totalBase} \cdot (1 + \frac{\text{innateMult}}{100})) \cdot \max(0, 1 + \frac{\text{marketMult}}{100}) + \text{miscValue} + \text{lateUnitValue}\big) \cdot \text{finalFactor}\Big)$$
     （装水容器且非空时，容器本体价格与水体价格分离，最后同样乘以 `finalFactor`，再经 `CheckValueSafe()` 保底。）
  - **PUBLIC 读取方法**：`item.GetBaseValue()`, `item.GetCurrentValue(bool useRetailMarkup, bool withChild, bool includeEvents, bool forceMarkup, long extraMarketMod)`, `item.GetNegociatedValue()`, `item.GetRefreshedValue()`。

### 6.2 议价系统精确公式（`BargainUIManager` & `BargainType`）
- **`BargainType` 枚举（PUBLIC）**：
  - `Discount = 0`（我卖货给顾客：给顾客打折）
  - `Markup = 1`（我卖货给顾客：对顾客加价）
  - `BuyingMarkup = 2`（顾客卖货给我：主动加价收购）
  - `BuyingDiscount = 3`（顾客卖货给我：压价砍价）
  - `Blackmail = 4`（勒索犯罪顾客：固定 20%）
  - `Threaten = 5`（威胁 Aug 仿生人顾客：固定 20%）
- **可用档位（PRIVATE 静态数组，已验证数值）**：
  - `PRICE_PERCENTS = [10, 25, 50, 75]`（对应 4 档按钮）
  - `MARKUP_BUDGET_CUT_PERCENTS = [10, 15, 20, 25]`（`OfferMarkup` 成功后分别削减顾客预算 `10%/15%/20%/25%`）
- **公共前置判定（全 PUBLIC）**：
  - `CanOfferDiscount()` / `CanOfferMarkup()`：需要 `IsClientBuying()`，且本客未用过 Discount/Markup（Discount 还要求未用过 Blackmail/Threaten）。
  - `CanOfferBuyingMarkup()` / `CanDemandBuyingDiscount()`：需要 `IsClientSelling()`，且本客未用过 BuyingMarkup/BuyingDiscount（BuyingMarkup 还要求未用过 Blackmail/Threaten）。
  - `CanBlackmail()` / `CanThreatenAug()`：非治安官（`!isSecurity`）且买卖任一成立且本客未用过。
  - 状态只读属性：`IsOpen`, `DiscountOffered`, `DiscountPercent`, `MarkupOffered`, `MarkupPercent`, `BlackmailOffered`, `BuyingMarkupOffered`, `BuyingMarkupPercent`, `BuyingDiscountOffered`, `BuyingDiscountPercent`, `ThreatenOffered`, `IsCurrentClientCoerced()`, `IsCriminal()`, `IsEventCustomer()`。
  - **直接预测公式（PUBLIC！）**：`GetBargainSuccessChance(BargainType, int percent)`, `GetBargainLeaveChance(BargainType, int percent)`, `GetBargainTooltip(BargainType, int percent)`。
- **底层精确数学公式（IL 实证）**：
  - **派系声望加成**：
    - 普通议价（Markup / BuyingDiscount）：`repBonus = rep / 6`；若 `rep < 0` 则 **`× 2`**（负声望双倍惩罚！）。
    - 勒索（Blackmail）：`repBonusBM = rep / 4`；若 `rep < 0` 则 **`× 2`**。
  - **附加加成**：活动顾客 `eventBonus = IsEventCustomer() ? 15 : 0`；交易促成机 `dealBonus = PlayerStore.Instance.dealMakerBargainBonus`。
  - **成功率（0..100 截断）**：
    - `Discount` / `BuyingMarkup` / `Threaten`：**100%**（其中 Threaten 若对象不是 Aug 则走误威胁惩罚）。
    - `Markup` / `BuyingDiscount`：若 `alwaysRejectBadBargain` 则 0%；若对象是 `isAug` 则走 `RefuseAugHaggle()`；否则：
      $$\text{Success} = \text{Clamp}\Big(\text{Round}(100 - 2 \times \text{percent} + \text{repBonus} + \text{eventBonus} + \text{dealBonus}),\ 0,\ 100\Big)$$
    - `Blackmail`（仅当 `IsCriminal()` 为真）：若 `alwaysRejectBadBargain` 则 0%；否则：
      $$\text{Success} = \text{Clamp}\big(60 + \text{repBonusBM} + \text{eventBonus} + \text{dealBonus},\ 0,\ 100\big)$$
  - **失败离店率（`Markup` / `BuyingDiscount` 且 `!staysAfterFailedBargain`）**：
    - 先算 `stayThreshold = Max(acceptRollThreshold, Round(100 - 1.2 * percent + repBonus + eventBonus))`
    - 离店率 = `Clamp(100 - stayThreshold, 0, 100)`。注意单次掷骰 `r = RNG.GetRandomInt(0, 99)`：
      - `r < successChance` -> 接受；
      - `successChance <= r < stayThreshold` -> 拒绝但留店继续交易；
      - `r >= stayThreshold` -> **派系声望 `-3`**，切为 `ClientIntent.DIALOGUE` 并**愤怒离店**！
  - **特殊议价后果**：
    - `Discount(p)`：必然接受；若有预算，顾客预算 **`+ Round(budget * 2 * p / 100)`**（例如让利 10% 可换顾客预算 +20%！）。
    - `Blackmail()`：对罪犯失败 -> 声望 **`-5`**；对**无辜者**（`!IsCriminal()`）-> 拒绝声望 **`-7`**，50% 概率离店且额外声望 **`-10`**。
    - `ThreatenAug()`：对真 Aug 必然接受（打折/加价 20%，且交易声望倍率归 0）；对**非 Aug 人类** -> 拒绝声望 **`-7`**，50% 离店且声望 **`-10`**。
  - **议价对交易声望倍率的影响（`ComputeDirectionalMultiplier`）**：
    - `Threaten` 生效 -> 交易声望倍率 = **`0`**。
    - 好意议价加分（`GetNiceBargainBonus`，按 `10/25/50/75%`）：`+0.65 / +1.20 / +2.00 / +2.90`。
    - 恶意议价扣分（`GetBadBargainPenalty`，按 `10/25/50/75%`）：`-0.50 / -1.50 / -3.00 / -5.00`；`Blackmail` 生效额外扣 **`-6.0`**（变成负声望交易！）。

### 6.3 派系声望系统（`StoreReputation` & `StoreReputationPerk`）
- **核心存储与 PUBLIC API**：
  - `PlayerStore.Instance.storeReputations`（`List<StoreReputation>`），**PRIVATE 字段 `double amount`**（截断在 `[-200, +200]`）。
  - **必须使用 PUBLIC 方法读取**：
    - `int rep.GetReputation()`（直接截断 `(int)amount`）
    - `double rep.GetReputationExact()`
    - `string rep.factionId`, `string rep.factionDisplay`, `List<StoreReputationPerk> rep.perks`
    - `static string StoreReputation.GetReputationStatus(int amount)`
    - `static bool StoreReputation.IsPerkUnlocked(string perkId)`
    - 快捷读取：`GetLLReputation()`, `GetULReputation()`, `GetSecReputation()`, `GetBMReputation()`, `GetRevReputation()`, `GetCartelReputation()`。
  - **切勿读取** `rep.strength` / `rep.influence` / `rep.maxInfluence`（恒为 0）。
- **交易声望计算（`StoreReputation.OnItemTraded` + `ModReputation`）**：
  1. `baseVal = BargainUIManager.GetPreBargainValue(item, originalValue) * tradeRepMultiplier`（若买卖价有差额外调整）。
  2. 玩家买进赃物或严重违禁品有额外倍数（赃物 `GetStolenItemTradingRepBonus`，违禁品 `1 + level / 2`）。
  3. 派系系数：`FACTION_LOWER_LEVEL` 乘 **`0.66`**；`FACTION_UPPER_LEVEL` 乘 **`1.20`**。
  4. `Diplomatic` 特质正面声望乘 **`1.33`**。
  5. 除以 **`REP_TRADE_DIVISOR = 400`**，送入 `ModReputation(double)`：
     - `Blabbermouth` 对黑市/革命正面 `×0.5`；`Sycophant` 对上层正面 `×1.25`；黑市负面声望 **`×2.0`**；`UL_PETITION` 激活时治安负面 **`×2.0`**；最后乘以难度 `reputationGainMultiplier`（正）或 `reputationLossMultiplier`（负）。
- **声望等级名称（`GetReputationStatus`）**：
  - 正向：`0..9` neutral, `10..19` known, `20..29` established, `30..39` recognized, `40..49` dependable, `50..59` recommended, `60..69` trusted, `70..79` highly_rated, `80..89` renowned, `90..99` esteemed, `100..200` prestigious。
  - 负向：`-1..-9` neutral, `-10..-19` inconsistent, `-20..-29` disfavored, `-30..-39` unreliable, `-40..-49` shady, `-50..-59` dubious, `-60..-69` questionable, `-70..-79` notorious, `-80..-89` disreputable, `-90..-99` avoided, `-100..-149` boycotted, `-150..-200` blacklisted。
- **解锁判定（`StoreReputation.UpdateReputation()`）**：
  - 若 `perkThreshold >= 0`：`isUnlocked = (amount >= perkThreshold)`；
  - 若 `perkThreshold < 0`：`isUnlocked = (amount <= perkThreshold)`（即负面阈值，声望跌到该值或更低时触发惩罚！）。

**全部 6 大派系 × 47 项声望特权阈值总表（`StoreReputationPerk` IL 实证）：**

| 派系 ID | 正面特权（`perkId` : 阈值） | 负面惩罚（`perkId` : 阈值） |
|---|---|---|
| `FACTION_LOWER_LEVEL`（下层） | `LLREFERAL` (+20，每日普通客 +1), `LLRAREGOOD` (+40), `LLTIPS` (+60), `LLTIGHTLIPS` (+80，治安证据 ×0.5), `LLPILLAR` (+100，Wild 升级 -15%) | `LLPOORREVIEWS` (-20，每日普通客 -1), `LLDISTRUSTED` (-40), `LLTARGET` (-60，被盗率 +33% 且保险 ×2), `LLAVOIDED` (-80，供应商拒接电话), `LLLYNCH` (-100，暴民围攻结局风险) |
| `FACTION_UPPER_LEVEL`（上层） | `UL_DISCERNING_TASTE` (0，常驻按声望算概率), `UL_TIPS` (+20，小费 +15), `UL_CHARITY` (+40), `UL_GOSSIP` (+60), `UL_HOUSEHOLD_NAME` (+80，20% 额外客 +1), `UL_TOP_REVIEW` (+100，顾客预算 +25%) | `UL_TOURISTTRAP` (-40), `UL_PETITION` (-60，治安扣声望 ×2 & 调查 ×1.5), `UL_HITMAN` (-100，杀手结局) |
| `FACTION_SECURITY`（治安） | `SEC_REQUISITION` (0), `SEC_SURPLUS` (+20), `SEC_PROTECTION` (+40，被盗率 -16%), `SEC_TRUSTED` (+60，安检间隔 +2~4 天), `SEC_RELIABLE_VENDOR` (+80，顾客预算 +50%), `SEC_VIP` (+100，完全免疫盗窃) | `SEC_WATCHLIST` (-20，调查 ×1.2), `SEC_ALARM_IGNORED` (-40，报警按钮无效!), `SEC_PRIORITY` (-60，调查 ×1.5), `SEC_THOROUGH_INSPECTION` (-80), `SEC_CONTRABAND_TOLERANCE` (-100), `SEC_IMMEDIATE_ARREST` (-100) |
| `FACTION_BLACK_MARKET`（黑市） | `BM_HONOR` (0，失信声望惩罚 ×1.5), `BM_SMALL_TIME_BROKER` (+20), `BM_RELIABLE` (+40), `BM_NETWORK` (+60) | `BM_DISTRUSTED` (-40，保洁费 ×2 且禁用地下交换!), `BM_UNINSURABLE` (-60，永久锁死保险服务!) |
| `FACTION_REVOLUTION`（革命） | `REV_REQUEST` (+20), `REV_QUARTERMASTER` (+40), `REV_FRIEND` (+60), `REV_RAID_LOOT` (+80) | `REV_BLACKLISTED` (-40), `REV_HIT` (-100，爆炸/刺杀结局) |
| `FACTION_CARTEL`（卡特尔） | `CARTEL_INCREASED_STIPEND` (+25), `CARTEL_RELIABLE_CHEMIST` (+50，费用减 50), `CARTEL_AUTHORIZED_EXIT` (+100) | `CARTEL_RETIRED` (-100，触发 `cartel_retired` 结局) |

---

## 7. 租金、贷款、按揭、房产买断、营业许可与全结局

### 7.1 租金与房东宽限（`PlayerStore`）
- **周期**：每周 `DAY_IN_WEEK = 7` 天；每天 `BeginDay()` 执行 `dayUntilRent--`；通过 `GetRentDayCounter()` 读取剩余天数，`0` 表示今日交租。
- **当期应付租金**：`GetRentValue() = rentValue + temporaryRent`（初始 `startingRent = 200`，`CanPayRent()` 即 `playerCash >= rentValue + temporaryRent`）。
- **正常交租（`OnRentPaid()`）**：
  - `dayUntilRent = 7`，扣除 `rentValue + temporaryRent`，`temporaryRent = 0`，然后调用 `RentIncrease()`。
- **每周涨租（`RentIncrease()`）**：
  - `rentValue = (int)(rentValue * Difficulty.Rules.rentIncreaseMultiplier)`（若倍率 `> 1` 且取整未增，至少 `+1`）。
- **欠租宽限（`OnRentNotPaid()`，需持有 `LANDLORD_GRACE`）**：
  - 消耗 `LANDLORD_GRACE`（`state = 1`），`dayUntilRent = 7`，`temporaryRent += rentValue`（未付租金滚入下周），且依然调用 `RentIncrease()`！若无宽限则触发 **`rent`** 失败结局。

### 7.2 贷款与营业许可
- **贷款**：`STARTING_LOAN = 200`，实时欠款 `PlayerStore.Instance.loanValue`，剩余天数 `GetLoanDayCounter()`（`dayUntilLoan`）。放贷人会在到期日以 `ClientIntent.LOAN_SHARK` 上门，需通过对话偿还（无法偿还可能触发 `repo` 查封或 `mob`/`lou_bombed_debt` 结局）。
- **`LoanPanelUIManager.Instance`**：纯只读按揭合同纸面 UI（PUBLIC：`panel`, `body`, `OpenUI()`, `CloseUI()`），无借款/还款按钮。
- **营业许可（Business Permit）**：
  - 常量 `BUSINESS_PERMIT_STARTING_DAY = 24`（第 24 天起要求办理），标志位 `PlayerStore.Instance.hasBusinessPermit`。
  - 费用 `PlayerStore.GetBusinessPermitPrice()` = `Difficulty.Rules.vendorPermitFee`（Cozy 500 / Normal 1500 / Hard 2000 / Challenge 3000）；逾期未办触发 `vendor_permit` 结局。

### 7.3 房产买断与按揭贷款（通关核心路径）
- **房产实时售价（`GetStoreBuyPrice(bool applyDownPayment)`）**：
  - 全款价（`applyDownPayment = false`）：
    $$\text{Price} = \text{Rules.propertyBasePrice} + \begin{cases} 0 & \text{day} \le \text{IncreaseStartDay}\ (50) \\ \min\big((\text{day} - \text{IncreaseStartDay}) \times \text{IncreasePerDay},\ \text{IncreaseCap}\big) & \text{day} > 50 \end{cases}$$
    （Normal 难度：第 50 天前恒为 `12000`，第 51 天起每天 `+50`，上限 `+5000` 即 `17000`。）
  - 贷款本金（`applyDownPayment = true`）：`FullPrice - GetMortgageDownPayment()`。
- **首付（`GetMortgageDownPayment()`）**：
  - `Max(500, RoundToInt(FullPrice * Rules.mortgageDownPaymentShare / 500f) * 500)`（按 500 取整，Normal 难度 `12000 * 15% = 1800 -> 2000`）。
- **周供公式（`CalculateWeeklyPayment(int loanAmount, int annualInterestRate, int weeks)`）**：
  - 单利按周计息向上取整：
    $$\text{WeeklyPayment} = \left\lceil \frac{\text{loanAmount} + \lfloor \frac{\text{loanAmount} \times \text{annualRate}}{100 \times 52} \rfloor \times \text{weeks}}{\text{weeks}} \right\rceil$$
- **触发条件与 PUBLIC 操作**：
  - `CanBeOfferedMortgage()`：`playerCash >= 2 * GetMortgageDownPayment()`。
  - `TakeMortgage()`：扣除首付，置 `isPayingMortgage = true`，记录 `mortgageWeekLeft = mortgageTotalWeeks = GetMortgageWeeks()`、`mortgageWeeklyPayment`、`propertyBoughtAt`。
  - `PayWeeklyMortgage()`：重置 `dayUntilRent = 7`，`mortgageWeekLeft--`，扣除 `mortgageWeeklyPayment`。
  - `GetMortgagePayoffAmount()`：`isPayingMortgage ? Math.Max(0, mortgageWeekLeft) * mortgageWeeklyPayment : 0`；`PayOffMortgage()` 一次性结清剩余期数。
  - `CanBuyOutStore()`：`GetCash() >= GetStoreBuyPrice(false) && !IsPropertyPaid`。
  - `BuyOutStore()`：全款扣除，`IsPropertyPaid = true`，移除放贷人并调用 `OnStoreOwned()`（触发胜利结局）。

### 7.4 全结局清单与结算界面（`GameEnding`, `GameOverUIManager`, `RunSummaryUI`）
- **`PlayerStore.ExecuteGameOver(string endingId)`**：记录统计 `RunStats.OnRunEnded` -> `GameOverUIManager.Instance.SetEnding(id)` -> `GameEnding.RunOnTriggered()` -> `GameOverUIManager.Instance.DisplayUI(title, desc, ending.victory)`。
- **`GameOverUIManager.Instance`**：PUBLIC `bool IsShowing { get; }`, `uiPanel`, `reason.text`, `description.text`, `continuePlayButton`（胜利结局可继续游玩！）, `ContinuePlayClick()`, `OnMenuButtonClick()`, `GoToMainMenu()`。
- **`RunSummaryUI`**：PUBLIC static `bool IsOpen { get; }`, `bool CanOpen()`, `void Close()`。
- **全部 17 个原版结局（`GameEnding.Vanilla()` IL 实证）**：
  - **胜利结局（`victory = true`，2 个）**：`buyout`（全款买断店铺）、`buyout_mortgage`（按揭还清买断店铺）。
  - **失败结局（`victory = false`，15 个）**：
    `rent`（欠租破产）、`arrest`（被捕入狱）、`execution`（处决）、`repo`（查封倒闭）、`mob`（下层暴民围攻）、`sec`（治安制裁）、`hitman`（上层雇凶刺杀）、`sentinel`（哨兵结局）、`bombed`（革命炸弹）、`lou_bombed`（Lou 炸弹报复）、`lou_bombed_debt`（Lou 债务炸弹）、`cartel_retired`（卡特尔处决/退休）、`vendor_permit`（无证经营停业）、`aug`（仿生人失控占领）、`reactor`（自制反应堆事故）。

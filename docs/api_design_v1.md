# 《深空当铺 / Probably Stolen》v1.0 原生 Mod HTTP 与 MCP 接口架构设计

> **设计基准**：`Assembly-CSharp.dll`（Unity `2021.3.45f2` Mono，`GAME_VERSION = 1.0.2.2` / `VERSION 102-Rev2`，`ModScanner.VERSION = 6`）  
> **前置依据**：综合 3 份全量 Cecil 审计手册（[rules_core_economy.md](./rules_core_economy.md)、[rules_clients_events_security.md](./rules_clients_events_security.md)、[rules_items_machines_crafting.md](./rules_items_machines_crafting.md)）与 v0.2.0 实盘 Day 1–8 运行观测。  
> **当前阶段**：纯架构与契约设计文档（本阶段不修改 C# / Python 源码；待评审通过后按 P0 → P3 里程碑落地）。

---

## 目录

1. [设计目标、ModScanner 安全铁律与 v0.2.0 根因复盘](#1-设计目标modscanner-安全铁律与-v020-根因复盘)
2. [全量游戏子系统覆盖矩阵（v0.2.0 vs v1.0）](#2-全量游戏子系统覆盖矩阵v020-vs-v10)
3. [ModScanner 安全 C# PUBLIC API 精确绑定计划](#3-modscanner-安全-c-public-api-精确绑定计划)
4. [统一 HTTP API v1.0 协议规范](#4-统一-http-api-v10-协议规范)
5. [精简 MCP Server v1.0 门面设计（解决工具审批轰炸）](#5-精简-mcp-server-v10-门面设计解决工具审批轰炸)
6. [分阶段实施路线图（P0 → P3）与验收标准](#6-分阶段实施路线图p0--p3与验收标准)

---

## 1. 设计目标、ModScanner 安全铁律与 v0.2.0 根因复盘

### 1.1 ModScanner v6 安全铁律（零妥协红线）
v1.0 原生 Mod（`ProbablyStolenMcpBridge.dll`）必须保持与 v0.2.0 相同的最高安全评级：
1. **权限清单**：`manifest.xml` **仅声明** `<Capability>network</Capability>`；部署目录 `D:\Steam\steamapps\common\Probably Stolen\Mods\ProbablyStolen.McpBridge\` **严格只含** `ProbablyStolenMcpBridge.dll` 与 `manifest.xml`。
2. **零反射与零非公开访问**：严禁 `System.Reflection`、`Harmony` / `AccessTools`、`TargetMethod`/`Transpiler`、`Type.GetType`，严禁触碰任何 `PRIVATE` 字段/方法，严禁触碰 `ModScanner.GuardTypeNames` 中的 20 个受保护类型（特别注意两个非显眼受保护类型：**`PaperBookRegistry`** 与 **`GunModPlacements`**，切勿在阅读器或改枪模块中引用！）。
3. **零并发/文件/原生调用**：严禁 `System.Threading.Thread`/`ThreadPool`/`Task`/`TaskFactory`、`DllImport`、`System.IO.File`/`Directory`/`FileStream`、`Process.Start`、`TypeNameHandling`、`StartCoroutine` 跨对象调用。继续沿用单线程 `MonoBehaviour.Update()` 非阻塞轮询 `TcpListener(127.0.0.1:19876)` + `Application.runInBackground = true`。
4. **全链路零 HTTP 500**：保留并强化 `GameStateReader.Safe<T>` 与分节 `try/catch` + `sectionErrors` 故障隔离，确保任何初始化中间态、主菜单或特殊剧情帧下 `GET /state` 均稳定返回 HTTP 200。

### 1.2 v0.2.0 实盘 Day 1–8 缺陷与源码级根治清单

| # | v0.2.0 线上问题 / 架构缺陷 | IL 审计实证根因 | v1.0 根治方案 |
|---:|---|---|---|
| 1 | `store.date` 恒为 `null`，无法感知第几天/星期几 | `StoreDate.SetDateToday()` 全程序集 0 调用，属废弃遗留类 | 改用 **`StoreStation.GetDayCounter()`**（`public static int`，1-based）与 `dayCounter % 7`（0=周日..6=周六；注：`StoreCalendar.GetDayOfWeek()` 为实例方法），同时暴露 `PlayerStore.Instance.nightLogs` / `shownNightLogs` |
| 2 | `store.reputations` 的 `strength`/`influence` 全为 `0` | 真实声望在私有 `double amount`，`strength`/`influence` 恒 0 | 改用 PUBLIC **`rep.GetReputation()`**、`rep.GetReputationExact()`、`StoreReputation.GetReputationStatus(int)` 与 `rep.perks` 列表 |
| 3 | 夜间服务（保洁/保险等）无法勾选，导致垃圾满格、被盗、吸引力腰斩 | 私有 `OnToggled` 内部其实仅改 PUBLIC 字段 **`StoreService.isUsing`** 并调 PUBLIC `EndOfDayUIManager.Instance.RefreshUI()` | 新增 `store.services` 状态与 `set_nightly_service` 动作（含余额、冷却、`isMandatory` 校验） |
| 4 | Wild Network 无法读取/购买升级，Favor 与现金闲置 | `WildNetworkUI.OnUseClicked` 虽为 private，但扣费与解锁逻辑 100% 为 PUBLIC | 新增 `wildNetwork` 状态与 `buy_wild_upgrade`（优先扣 `wildFavor` 再扣 `playerCash` → `RunStats.OnWildUpgradeBought` → `u.Unlock()` → `WildNetworkUI.RefreshAll()`） |
| 5 | `activeModals` 在正常顾客交易时误报 `go_outside_confirm` | `MapUIManager.IsShowingGoOutsideConfirm()` 源码实际返回 `backInvinvElement.childItems.Count > 0`（非弹窗可见性！） | 改为检查 **`MapUIManager.Instance.confirmationPanel != null && MapUIManager.Instance.confirmationPanel.activeSelf`** |
| 6 | `move_item` 成功时返回 `moved: 0`；`machine_move_to_slot` / `machine_take_from_slot` 误触发回滚！ | **`GraphUtils.TryAcceptAll(node, item, amount)` 返回的是「剩余未搬运数量 `amount - moved`」**，而非已搬运数量；且空参也返回 `0`！ | 统一封装 `SafeTryAcceptAll`：先判空 → `req = (amount < 0 ? item.unitCount : amount)` → `remaining = TryAcceptAll(node, item, req)` → `moved = req - remaining`，回滚条件改为 `moved <= 0`（即 `remaining >= req`） |
| 7 | `bargain.chances` 仅查 `{10, 20, 30}`，与游戏真实档位不符 | `BargainUIManager` 真实档位为 **`[10, 25, 50, 75]`**，且未暴露 `IsCriminal()`、`IsCurrentClientCoerced()`、`dealMakerBargainBonus` | 更新为 `[10, 25, 50, 75]`，补充 `isCriminal`、`isCoerced`、`dealMakerBonus` 与各档 `tooltip` |
| 8 | 走私舱藏匿检测漏洞 + 无法存取嵌套容器内物品 | `GameItem.IsRootedInSmugglerBay()` 源码漏掉 `smuggler_bay_mini` 与 `smuggler_bay_mod`；v0.2.0 仅支持 8 个顶层容器 | 新增 `GET /containers/nested` 与 `move_item_nested`，藏匿判定统一使用 **`ContrabandHelper.IsConcealedFromInspection(item)`** 与 `ContrabandHelper.IsSmugglerBay(parent)` |
| 9 | 质询 `confront_item` 多选 Toggle 与仅支持 3/7 检验品类 | `InspectionUIManager` 按 `toggle1..5` 顺序覆盖局部变量，**只判最后一个勾选**；v0.2.0 漏了机械手/汉堡/燃料/浆果与精准估价公式 | `confront_item` 仅勾选 1 个有效缺陷；支持全部 7 品类、`AppraisalHelper.GetCorrectBaseValue(item)`、`AppraisalRankHelper` 与 `AppraisalItemRegistry` 黑名单 |
| 10 | `machine_craft` 绑定了 Space Looter 遗留 `CraftingRecipeManager` / `item.recipeManager` | `CraftingRecipeManager` / `RecipeManager` / `VendingRecipeManager` 均为不可达遗留代码 | 废弃遗留配方绑定，替换为真实活跃生产系统：通用 `item_target`/`item_activate`（`GameItemFunc`）、`ChemFinisher` 8 配方、枪械 8 槽改装、自动售货/售水机、标签机、拆解机/损毁机器 |
| 11 | 缺少店铺吸引力/垃圾/犯罪/安检倒计时/市场事件/电脑订单/刮刮卡/放大镜/开新局等可见性与操控 | v0.2.0 仅覆盖基础交易循环 | 按第 2、3 节全量补齐活跃玩法，覆盖率达 100% |
| 12 | MCP 22 个分散工具在 Antigravity Auto 模式下触发 15+ 次权限弹窗 | 工具颗粒度过细且读工具缺少 `readOnlyHint=True` 注解 | 推出默认 **`lean` 2 工具门面**（`read_game` 只读免审批 + `play_actions` 批量执行+可选回读状态），保留 `--profile legacy` 兼容 |

---

## 2. 全量游戏子系统覆盖矩阵（v0.2.0 vs v1.0）

全程序集 1,007 个非编译器生成顶层类型经审计划分为 **836 个活跃类型（803 运行时 + 33 调试工具）**、**136 个遗留 Space Looter 类型** 与 **35 个空桩/死代码**。v1.0 目标覆盖 **100% 活跃可玩系统**，并显式排除全部 171 个非活跃/死代码类型。

### 2.1 活跃当铺子系统覆盖矩阵（16 大域）

| 域 | 子系统 | v0.2.0 状态 | v1.0 目标状态 | v1.0 核心新增能力 |
|---:|---|---|---|---|
| 1 | **主菜单、开局、难度、出身、特质与存档** | 仅 `continue_game`、`save_game` | **全覆盖** | 列出出身/难度/特质、`start_new_game`、`AutosaveHelper` 稳定态与阻断原因读取 |
| 2 | **日循环、真实天数、晨报与日历** | `date=null` 坏掉；无晨报日志 | **全覆盖** | `dayCounter`、星期、`nightLogs`/`shownNightLogs`、`canEndDay`（校验不可赶走剧情客） |
| 3 | **夜间服务（电力/保洁/保险等 13 项）与盗窃/垃圾** | 完全缺失 | **全覆盖** | 读取全部 13 项服务（费用/解锁/强制/冷却/开关/Favor 返还）、`set_nightly_service`、垃圾/涂鸦/停电/被盗概率预估 |
| 4 | **吸引力、展示柜预测、海报与装饰** | 仅展柜库存 | **全覆盖** | `currentAttractiveness`/`baseAttractiveness`/`trashPenalty`/`projectorBonus`/吸引力档位、`GetDisplayCasePrediction()`、展柜违禁警报、海报拉合与装饰切换 |
| 5 | **荒野网络（Wild Network）~55 项升级** | 仅检测到窗体打开 | **全覆盖** | 读取全量升级状态/费用/前置/冷却、`buy_wild_upgrade`（Favor+现金混合支付） |
| 6 | **定价、议价与 6 派系 47 项声望特权** | 声望读 0；议价档位错（10/20/30） | **全覆盖** | `GetReputation()`/`GetReputationExact()`/状态名/47 项特权解锁状态；修正 `[10,25,50,75]` 档位、`GetCurrentValue(useFake)` 账面/真实双价对比 |
| 7 | **租金、贷款、按揭、许可与 17 结局** | 缺营业许可与宽限状态 | **全覆盖** | 补齐 `hasBusinessPermit`、`GetBusinessPermitPrice()`、`temporaryRent`、按揭/买断完整参数、`RunSummaryUI` |
| 8 | **顾客队列、交易多样性、以物易物与采购单** | 缺队列/多样性/易物详情 | **全覆盖** | 当日队列计数与冷却、`varietyTrackingList`、`barterOffer` 多页切换、`procurementData`、`gunOrderData`、物品拒收原因细化 |
| 9 | **检验（7 品类）、鉴宝师晋升、扫描仪、秤与放大镜** | 仅 3 品类+多选 Bug；缺估价公式/晋升/植物/放大镜 | **全覆盖** | 全部 7 品类 + 单 Toggle 质询、`AppraisalHelper.GetCorrectBaseValue`、鉴宝等级/晋升/黑名单、`PlantAnalyserUIManager`、`EnterMagnifyingMode`/`ToggleMagnifyZoom`/`ExitMagnifyingMode` |
| 10 | **安保、犯罪档案、突击搜查、贿赂、枪战与 Aug** | 缺 `secData`、搜查倒计时、贿赂、Aug 识别与开枪安全流 | **全覆盖** | `secData`（10 罪名/证据等级/刑罚/钓鱼执法）、`dayUntilInspection`、`GetBribeAmount()`、`augPresence`/`augIdleTell`、枪战安全流程（开镜→`CanShoot`→`Shoot`→收镜） |
| 11 | **派系行动（17 项）、世界事件、价格波动与报纸** | 仅关报纸窗 | **全覆盖** | 5 项派系态势、活跃/预告事件、品类紧缺度 `GetShortageType`、全站停电状态、报纸作为谈判筹码 |
| 12 | **电话、电脑委托订单、配给站、刮刮卡与黑市交换** | 缺电脑订单、刮刮卡 | **全覆盖** | `StoreRequest` 列表与 `fill_request`、`ScratcherHelper` 刮开与兑奖、完整配给站与垃圾桶地下交换 |
| 13 | **嵌套容器、走私舱隐藏与通用物品交互（`GameItemFunc`）** | 仅 8 顶层容器；`TryAcceptAll` 语义反；无物品对物品交互 | **全覆盖** | 递归容器树（`smuggler_bay*`/`storage_bay*`/`backpack*`/`dossier`/机器/枪槽）、`IsConcealedFromInspection`、`move_item_nested`、`item_target(src, dst)`、`item_activate`、`item_toggle` |
| 14 | **26 种活跃机器、模组、供电与损毁机器 v1/v2** | 误绑遗留 `CraftingRecipeManager`；回滚反写 | **全覆盖** | 移除遗留合成；精准读写电池/模组/进度/按钮/槽位；修复 `TryAcceptAll` 回滚；支持 `ChemFinisher` 8 配方、损毁机器拆解与 `MachineDeconstructor` |
| 15 | **枪械 8 槽改装、红/蓝标签机、自动售货/售水机与水产** | 完全缺失 | **全覆盖** | 枪械 8 槽（Stock..Special3）读写/装卸/维修/拆解/枪架精加工；红标签机 `Repeat`/蓝标签机重命名+伪标审计；售货/售水机补货/价格/吸引力/收款；RAS 水产状态 |
| 16 | **夜生活、拾荒、远征雇员与纸质阅读器/场景设施** | 缺远征与阅读器 | **全覆盖** | 修复 `confirmationPanel.activeSelf`；补齐 `expeditionData`、`Handnote`/`Log`/`Notebook`/`Recorder`/`Record` 文本读取、`StorePoster` 拉合、`StoreLamp` 安全开关 |

### 2.2 显式排除清单（171 个非活跃/空桩类型，v1.0 禁止绑定）
- **遗留 Space Looter 引擎（136 类）**：`GameMaster`、`RaidManager`、`ShipManager`、`CombatManager`、`Overworld*`、`TurnManager`、`Room`、`Base`、**`CraftingRecipeManager`**、**`RecipeManager`**、**`VendingRecipeManager`**、`Space*Trigger` 等。
- **空桩 / 废弃死代码（35 类）**：**`StoreDate`**（`today` 恒 `null`）、**`StoreComputer`**（空类；真实电脑为 `StorePC`+`PCUIManager`）、**`WaterLiquidHelper`**（空类；真实水质为 `WaterHelper`+`WaterFeatureHelper`）、**`MachineMeatCulture`**（0 调用）、`CraftingHelper`、`UnusedDirectory`、`LoanPanelUIManager` 空借款桩（`PlayerStore.GetLoan()`/`PaidLoan()`/`StoreUIManager.OpenDebtsUI()` 均为空体）、`ItemUseBehaviour`/`ItemTargetBehaviour` 抽象旧框架（真实交互 100% 走 `GameItemFunc`）、`GunModEditor`（开发排版工具，非玩家改枪）。

---

## 3. ModScanner 安全 C# PUBLIC API 精确绑定计划

以下所有 C# 绑定均经 `Unity.Burst.Cecil.dll` 对 `Assembly-CSharp.dll`（1.0.2.2）核验为 **`public`**，零反射、零私有字段引用。

### 3.1 核心店铺、真实天数、吸引力与声望（`GameStateReader.cs`）
- **真实天数与星期**：
  - `StoreStation.Instance != null ? StoreStation.GetDayCounter() : 0`（注意 `StoreStation.GetDayCounter()` 是 **`public static int`**，也可直接读实例字段 `StoreStation.Instance.dayCounter`；切勿写成 `StoreStation.Instance.GetDayCounter()` 导致 `CS0176` 编译错误！）
  - 星期：直接计算 `dayCounter % 7`（`0=Sunday..6=Saturday`；注：`StoreCalendar.GetDayOfWeek()` 为场景组件实例方法而非静态方法）
  - 空间站封锁：`StoreStation.Instance.IsStationOnLockdown()`
  - 每日水质基准：`StoreStation.Instance.todayGutterflowPurity`, `todayRustwaterPurity`
  - 晨报/夜志：`PlayerStore.Instance.nightLogs`（未读 `List<string>`）、`PlayerStore.Instance.shownNightLogs`（今日已读 `List<string>`）
- **吸引力、垃圾、涂鸦与保险风险**：
  - `ps.baseStoreAttractiveness`、`ps.GetCurrentStoreAttractiveness()`、`ps.GetTrashAttPenalty()`、`ps.projectorAttractivenessBonus`、`ps.garbageLevel`、`ps.isVandalized`、`ps.daySinceLastVandalism`、`ps.dayWithoutInsurance`
  - 客流与档位：`ps.storeClientManager.GetNormalCustomerCount()`、`ps.storeClientManager.GetAttractivenessTier()`、`ps.GetShowcaseTypeVisitorCount()`
  - 展示柜预测与风险：`ShowcaseHelper.HasMerchandise()`、`ShowcaseHelper.GetDisplayCasePrediction()`、`ShowcaseHelper.IsShowCaseContainSeriousContraband()`、`ShowcaseHelper.IsShowCaseContainSeriousStolen()`、`ShowcaseHelper.GetGunBuyerChance(0..2)`
- **真实派系声望（替换废弃的 `strength`/`influence`）**：
  - 遍历 `ps.storeReputations`（`List<StoreReputation>`）：
    - `rep.factionId`、`rep.factionDisplay`
    - **`rep.GetReputation()`**（`int`）、**`rep.GetReputationExact()`**（`double`）
    - `StoreReputation.GetReputationStatus(rep.GetReputation())`（`string`）
    - 遍历 `rep.perks`（`List<StoreReputationPerk>`）：`p.perkId`、`p.perkThreshold`、`p.isUnlocked`
- **租金、按揭与营业许可**：
  - `ps.GetRentValue()`、`ps.temporaryRent`、`ps.GetRentDayCounter()`、`ps.CanPayRent()`
  - `ps.hasBusinessPermit`、`PlayerStore.GetBusinessPermitPrice()`
  - `ps.loanValue`、`ps.GetLoanDayCounter()`
  - `ps.IsPropertyPaid`、`ps.IsPayingRent()`、`ps.isPayingMortgage`、`ps.mortgageWeekLeft`、`ps.mortgageWeeklyPayment`、`ps.GetMortgageDownPayment()`、`ps.GetMortgagePayoffAmount()`、`ps.GetStoreBuyPrice(false)`（全款价）、`ps.CanBeOfferedMortgage()`、`ps.CanBuyOutStore()`
- **营业/打烊前置守卫**：
  - `ps.CanStartDay()`、`ps.CanNextClient()`、`ps.IsClientPresent()`、`ps.currentClientInstance != null && ps.CanDismissCurrentClient()`、`ps.CanEndDay()`（是否存在强制不可赶走顾客）、`ps.storeClientManager.clientStack.Count`

### 3.2 夜间服务（`StoreService`）与荒野网络（`NetworkUpgrade`）
- **夜间服务读写（100% PUBLIC）**：
  - 读：先确保费用最新（夜间可调 `ps.UpdateServiceCost()` 或单条 `s.UpdateCost()`），遍历 `ps.storeService`（`List<StoreService>`）：
    - `s.id`、`s.displayName`、`s.cost`、`s.unlocked`、`s.introduced`、`s.isUsing`、`s.isMandatory`、`s.currentCooldown`、`s.totalCooldown`、`s.IsOnCooldown()`
    - 计算汇总：`totalActiveCost`（所有 `unlocked && isUsing` 的 `cost` 之和）、`canAffordSleep = (totalActiveCost <= 0 || ps.playerCash >= totalActiveCost)`
  - 写（`set_nightly_service`）：
    - 查找 `StoreService s = StoreService.FindServiceByID(serviceId)`（或遍历 `ps.storeService`）
    - 校验：`s != null && s.unlocked && !s.isMandatory && !s.IsOnCooldown()`
    - 执行：`s.isUsing = enabled;`
    - 刷新：`if (EndOfDayUIManager.Instance != null && EndOfDayUIManager.Instance.IsOpen) EndOfDayUIManager.Instance.RefreshUI();`
- **荒野网络读取与购买（100% PUBLIC）**：
  - 读：遍历 `ps.networkUpgrade`（`Dictionary<string, NetworkUpgrade>`），跳过 `NetworkUpgrade.IsHiddenForRun(id)`：
    - `u.id`、`u.GetLocalizedTitle()`、`u.GetLocalizedSubtitle()`、`u.GetLocalizedDescription()`、`u.GetCost()`、`u.IsUnlocked()`、`u.IsReady()`、`u.IsHavePrerequisite()`、`u.GetMissingPrerequisite()`、`u.cooldownCurrent`、`u.cooldownDuration`、`canAfford = (ps.playerCash + ps.wildFavor >= u.GetCost())`
  - 写（`buy_wild_upgrade`）：
    - 校验 `ps.networkUpgrade.TryGetValue(id, out u)`、`u.IsReady() && !u.IsUnlocked()`、`cost = u.GetCost()`、`ps.playerCash + ps.wildFavor >= cost`
    - 扣费（与私有 `OnUseClicked` 100% 等价）：
      ```csharp
      int cashSpent = 0;
      if (ps.wildFavor >= cost) { ps.wildFavor -= cost; }
      else { cashSpent = cost - ps.wildFavor; ps.wildFavor = 0; ps.playerCash -= cashSpent; }
      RunStats.OnWildUpgradeBought(cashSpent);
      u.Unlock();
      if (WildNetworkUI.IsOpen) WildNetworkUI.RefreshAll();
      ```

### 3.3 弹窗修复、顾客、议价与对话
- **修复 `go_outside_confirm`**：
  - 改为 `MapUIManager.Instance != null && MapUIManager.Instance.confirmationPanel != null && MapUIManager.Instance.confirmationPanel.activeSelf`（同步修复 `ExtendedStateReader.CollectModals`、`ReadAfterhour` 与 `DoDismissModal`/`DoGoOutside`）。
  - 同时新增 `plant_analyser`（`PlantAnalyserUIManager.Instance.UIPanel.activeInHierarchy`）、`chem_finisher`（`ChemFinisherUIManager.Instance.UIPanel.activeInHierarchy`）、`labeler`（`LabelerUIManager.Instance.panel.activeInHierarchy`）、`labeler_blue`（`LabelerBlueUIManager.Instance.panel.activeInHierarchy`）、`scratcher`（`ScratcherUIManager.Instance.ui.activeInHierarchy`）、`pc`（`PCUIManager.Instance.panel.activeInHierarchy`）、`record`（`RecordUIManager.Instance.UIPanel.activeInHierarchy`）、`recorder`、`calendar`（`AdvCalendarUIManager.Instance.UIPanel.activeInHierarchy`）到 `activeModals` 与 `dismiss_modal`。
- **议价修正**：
  - `BargainUIManager.Instance`：将 `percents` 从 `{10, 20, 30}` 改为真实 **`{10, 25, 50, 75}`**；读取 `IsCriminal()`、`IsCurrentClientCoerced()`、`PlayerStore.Instance.dealMakerBargainBonus`、`GetBargainSuccessChance(type, pct)`、`GetBargainLeaveChance(type, pct)`。
- **顾客扩展字段**：
  - `client.clientIntent.ToString()`、`client.isRequireVariety`、`client.varietyTrackingList`、`client.noAcceptingContraband`、`client.isAug`、`client.augTier`、`client.augIdleTell.ToString()`、`client.barterOffer != null`（含条件与多页 `ShowSetByOffset`）、`client.procurementData`、`client.gunOrderData`（`tier`, `isBestOrder`, `isServiceOrder`, `isItemReward`, `factionId`, `GetTotalRewardDisplay()`, `GetPlacedServiceGun()`）。
  - 物品双价读取：在库存与报价中同时暴露 `apparentValue = item.GetCurrentValue(useFake: true)`、`trueValue = item.GetCurrentValue(useFake: false)`、`isMislabelled = VendingMachineHelper.IsMislabelled(item)`、`isContraband = ContrabandHelper.IsContraband(item)`、`contrabandLevel = ContrabandHelper.GetContrabandLevel(item)`、`isConcealed = ContrabandHelper.IsConcealedFromInspection(item)`。

### 3.4 检验（全 7 品类）、鉴宝师、扫描仪、放大镜与安保/枪战
- **全 7 品类检验与单 Toggle 质询**：
  - 扩展 `AnalyzeInspectableItem(GameItem)` 支持全部 7 标签：
    1. `InsCigaretteHelper.CIGARETTE_TAG`（5 缺陷）
    2. `InsStampHelper.FOOD_STAMP_TAG`（5 缺陷）
    3. `InsInjectorHelper.INS_INJECTOR_TAG`（5 缺陷 + `InsInjectorHelper.IsOnlyIssueRecalled(item)`）
    4. `AppHandHelper.HAND_TAG`（`AppHandHelper.GetCorrectValue(item)`）
    5. `RibwichHelper.RIBWICH_TAG`（`RibwichHelper.GetCorrectValue(item)`、`IsCounterfeit(item)`、`IsOpened(item)`）
    6. `PlasmaHelper.PLASMA_CELL_TAG`（`PlasmaHelper.GetCorrectValue(item)`）
    7. `BERRY_TAG`（`item.ReadTagInt("BERRY_CONDITION_INT")`）
  - 估价真值：对 `item.IsTag("APPRAISAL_ITEM")` 暴露 `correctBaseValue = AppraisalHelper.GetCorrectBaseValue(item)`（可在配置开关下提供或仅提供组件特征供 AI 自算，详见第 4 节 `spoiler` 策略！）。
  - **单 Toggle 质询修复**：`DoConfrontItem` 在 `autoDetect=true` 或收到 `toggles` 数组时，仅勾选**1 个**命中的 Toggle（因为游戏源码按 `toggle1..5` 覆写 `reason` 只检查最后一项）。
  - **鉴宝师晋升与黑名单**：
    - 读：`AppraisalRankHelper.GetRank()`、`GetRankName(rank)`、`GetProgressPercent()`、`IsPromotionReady()`、`GetPromotionCost(rank + 1)`、`AppraisalItemRegistry.GetUnlocked(rank)`、`IsBlocked(type, rank)`、`CanBlock(type, rank)`、`IsLastAllowed(type, rank)`。
    - 动作 `appraisal_promote({accept, permanent?})`：**注意 `AppraisalRankHelper.Promote()` 内部不自动扣款！** 当 `accept=true` 时，必须先校验 `AppraisalRankHelper.IsPromotionReady()` 且 `ps.playerCash >= cost`（`cost = AppraisalRankHelper.GetPromotionCost(rank + 1)`），手动扣除 `ps.playerCash -= cost` 后再调用 `AppraisalRankHelper.Promote()`；当 `accept=false` 时调用 `DeclinePromotionForGood()`（`permanent=true`）或 `DeclinePromotionForNow()`。
    - 动作 `appraisal_set_blacklist({itemTypeId, blocked})`：`AppraisalItemRegistry` 无 `SetBlocked` 方法，黑名单直接存在公开字段 **`PlayerStore.Instance.appraisalBlacklist`**（`List<string>`，存 `AppraisalItemType.id`）中；拉黑前必须校验 `AppraisalItemRegistry.CanBlock(type, rank) && !AppraisalItemRegistry.IsLastAllowed(type, rank)` 再添加至列表，解除拉黑则从列表移除。
- **植物扫描仪 & 放大镜**：
  - `PlantAnalyserUIManager.Instance`：`OpenUI(seed)`、`HideUI()`，读 6 个 TMP 文本与 `GetContaminantSentitivity(seed)`。
  - `StoreUIManager.Instance`：`isMagnifyingMode`、`EnterMagnifyingMode()`、`ToggleMagnifyZoom()`、`ExitMagnifyingMode()`。
- **安保犯罪档案、搜查倒计时与枪战**：
  - 读 `ps.secData`：`evidenceLevel`、`GetEvidenceLevelDisplay()`、`GetTotalCrimeValue()`、`GetTotalTraffickingCrimes()`、`GetContrabandTotalCrimeValue()`、`GetProjectedSentence()`、`IsStringOperation()`、`IsOfficerPending()`、`GetInspectorPersonality()`、`GetFineValue()`、`crimeTypes`/`crimeAmount` 键值对、全部 7 个追踪器计数。
  - 搜查与贿赂：`ps.storeClientManager.dayUntilInspection`、`ContrabandHelper.GetBribeAmount()`、`StorePoster.Instance.isPulled`。
  - Aug 与枪战：`ps.isAugIntroduced`、`ps.isAugEnded`、`ps.augPresence`、`ps.nextAugSpawnDay`；动作 `shooting_mode({enter: true|false})`（调用 `EnterShootingMode()`/`ExitShootingMode()`）+ `shoot_client({confirm: true, allowInnocent: false})`（默认拒绝误杀无辜 `client.isAug == false && !(client.isWanted && ...)`，防 `MANSLAUGHTER 250~750` 惨案）。
  - **防举报 Aug 踩坑**：`report_client` 默认若检测到 `client.isAug == true` 则拒绝举报并提示改用射击模式（除非 `force: true`），避免按警铃放跑 Aug！

### 3.5 世界事件、派系行动、电脑订单、刮刮卡与文档阅读器
- **世界事件与派系行动**：
  - `StoreEventManager em = StoreStation.Instance.storeEventManager;`
  - 活跃事件（必须用方法，**不可碰私有 `activeEvents` 字段**）：`em.GetActiveEvents()` → 每项读 `identifier`, `GetDisplayName()`, `newsName`, `newsDescription`, `eventType`, `eventArea`, `duration`, `currentDay`, `IsKnown`, `isHiddenFromNewsPaper`, `isFactionOperation`, `sourceFaction`, `negociationDatas`。
  - 预告事件：`em.futurEvents` / `em.futurEventsDay`（仅当 `ev.IsKnown == true` 时暴露给 AI，防透视）。
  - 市场紧缺度：对主品类调 `StoreEventManager.GetShortageType(type)`；停电状态 `em.IsBlackoutEventActive()`、`em.IsPlayerAffectedByBlackout()`。
  - 派系行动态势：`StoreOperationManager om = StoreStation.Instance.storeOperationManager;` → `lowerLevelUnrest`, `upperLevelFriendliness`, `revPower`, `secPower`, `blackMarketPower`。
- **电脑委托订单（`StoreRequest`）**：
  - 读 `ps.storeRequests`（`List<StoreRequest>`）：`id`, `title`, `description`, `factionId`, `requesterName`, `requiredItem`, `requiredItemCount`, `creditReward`, `reputationReward`, `duration`, `CanFillRequest()`。
  - 动作 `fill_request({id})`：查找匹配 `StoreRequest`，校验 `req.CanFillRequest()`，调用 `req.FillRequest()`（可选防伪标校验 `checkMislabel: true`）。
- **刮刮卡（`ScratcherHelper`）**：
  - 动作 `scratch_ticket({uniqueId, redeem: true})`：校验 `item.IsTag(ScratcherHelper.SCRATCHER_TAG)`，调 `ScratcherHelper.TryRerollForBetterLuck(item)`，对 0..2 调用 `MarkSymbolScratched(item, i)` → `UpdateValue(item)`；若 `redeem && ScratcherHelper.CanRedeemPrize(item)` 调 `TryRedeemPrize(item)`。
- **文档与历史读取**：
  - `GET /logs` 直读 `ps.nightLogs`、`ps.shownNightLogs`、`ps.dialogHistory`（最近 N 条）、`ps.secData` 摘要，无需打开 `RecorderUIManager`/`RecordUIManager`。
  - 对携带 `HANDNOTE_TITLE` 或 `LOG_CONTENT_TAG` 的纸条/日志物品，在库存或 `/logs` 中直接解析其 Tag 文本；另支持 `open_paper_ui` / `close_paper_ui`、`poster_toggle({pulled: true|false})`（调用 `StorePoster.Instance.PullDown(false)` / `PullUp(false)`）。

### 3.6 嵌套容器、通用物品交互（`GameItemFunc`）、机器、改枪、标签机与售货机
- **修复 `GraphUtils.TryAcceptAll` 统一封装**：
  ```csharp
  public static bool SafeTryMove(GraphNodeStorage dest, GameItem item, int amount, out int moved, out int remaining)
  {
      moved = 0;
      remaining = 0;
      if (dest == null || item == null) return false;
      int req = (amount < 0) ? item.unitCount : Math.Min(amount, item.unitCount);
      if (req <= 0) return false;
      remaining = GraphUtils.TryAcceptAll(dest, item, req);
      moved = req - remaining;
      return moved > 0;
  }
  ```
  - **关键修正**：搬移到新容器前先用 `GraphUtils.CanAccept(dest, item)` 预检；对于需要先 `Expel` 的场景，保存 `prevInv = item.parentInventory`，仅当 `moved <= 0`（而非旧版的 `remaining <= 0`！）时回滚到 `prevInv`！
- **嵌套容器树与跨容器搬运（`GET /containers/nested` & `move_item_nested`）**：
  - 递归扫描顶层库存（含 `invElement`, `showcaseElement`, `frontInvinvElement`, `backInvinvElement`, `hiddenElement`, `docInvElement`, `trashInvElement`, `vendingMachineElement`, `vendingFountainElement`, `afterhourInventory`）中所有 `item.contentWindow != null` 的容器节点（`smuggler_bay*`, `storage_bay*`, `backpack*`, `dossier`, `gun`, `vending*`, `machine*`）。
  - 通过 `GraphUtils.FindChildrenType<GameInventory>(containerItem.contentWindow)` 列出每个子 `GameInventory`（索引 `subInvIndex`、类型 `grid`/`slot`、尺寸 `inventoryShape`、包含物品列表、是否走私舱 `ContrabandHelper.IsSmugglerBay(containerItem)`、是否安检隐藏 `ContrabandHelper.IsConcealedFromInspection(item)`）。
  - `move_item_nested({itemId, targetContainerId, subInvIndex?: 0, amount?: -1})` 或 `move_item({uniqueId, target, amount?: -1})`（兼容顶层容器名 + 新增可选 `amount` 拆堆参数！）。
- **通用物品交互（`GameItemFunc` 100% 活跃交互全覆盖）**：
  - `item_target({sourceId, targetId})`：检查 `source.MayTarget(target) && source.CanTarget(target)` → `source.Target(target)`（覆盖电池充电/换电、工具拆解/修枪/取鱼子酱/清苗、倒水/测水/净水、模组提取/扩容、开锁箱、连漏斗、打包材料、涡轮加速、标签机触发等全部 100+ 处交互！）。
  - `item_activate({uniqueId})`：检查 `item.MayActivateSlotItem() && item.CanActivateSlotItem()` → `item.ActivateSlotItem()`（覆盖消耗品、刮刮卡、手册、扫地机、装弹盒、协调器、`MachineDealMaker` 等 91 处交互）。
  - `item_toggle({uniqueId})`：检查 `item.MayToggleSlotItem() && item.CanToggleSlotItem()` → `item.ToggleSlotItem()`。
  - 在库存物品可选元数据中暴露 `canActivate`, `canToggle`（及指定目标时可查询 `canTarget`）。
- **机器与专精生产（移除 Space Looter 遗留 `CraftingRecipeManager`）**：
  - 机器列表保留 `MachineHelper` / `MachineryHelper` / `MachineProgressHelper` / `MachineryPanelRow` 槽位与按钮（修复回滚逻辑 + 移除废弃 `item.recipeManager` 依赖）。
  - **化学封装机**：`chem_finisher_open({machineId})`、`chem_finisher_craft({machineId, recipeId})`（调 `ChemFinisherUIManager.Instance.OpenUI(machine)` → `OnChemRecipeSelected(recipeId)`，可选 8 配方：`dream_dust`, `nightmare_dust`, `caffeine_pill`, `zyanide_pill`, `birth_control_pill`, `fanta_pill`, `pink_alt_injector`, `gun_powder`）。
  - **枪械 8 槽改装与维修**（严禁触碰 `ModScanner.GuardTypeNames` 中的 `GunModPlacements` 与开发工具 `GunModEditor`）：
    - `gun_slots({gunId})`（或在 `/containers/nested` 中自动映射）：`GraphUtils.FindChildrenType<GameSlotInventory>(gun.contentWindow)` 的 8 个槽位固定标签 `["stock","rail","magazine","underbarrel","barrel","special1","special2","special3"]`。
    - `gun_mod_install({gunId, modItemId, slot})` / `gun_mod_remove({gunId, slot, target:"storage"})`（调用 `SafeTryMove` + `GunHelper.UpdateCurrentGunStats(gun)`）。
    - `gun_repair({gunId, materialId})` / `gun_disassemble({gunId, lossless: false})` / `gun_frame_finish({frameId, toolId})`（调 `GunHelper` / `GunFrameHelper`）。
  - **红/蓝标签机**：
    - `labeler_rename({uniqueId, name})`（零 UI 合法重命名：空串调 `GeneralHelper.RemoveCustomName(item)`，非空调 `GeneralHelper.SetCustomName(item, name)`）。
    - `labeler_open({uniqueId, blue: false})` / `labeler_repeat()` / `labeler_close()`（`LabelerUIManager.Instance` / `LabelerBlueUIManager.Instance`）。
  - **自动售货机 & 自动售水机**：
    - 读 `EmporiumEntry.Instance.vendingMachineElement.childItem` 与 `vendingFountainElement.childItem`：电量、吸引力（`VENDING_ATTRACTIVENESS`）、容量等级（`GetCapacityUpgradeCount`）、暂存现金（`VENDING_CASH`）、在售商品列表（含重复件数与 `VendingMachineHelper.GetSaleChance`、伪标预警 `IsMislabelled`）、售水机 3 槽状态（Base/High/Pure 纯度与余量）。
    - 动作：`vending_collect_cash({fountain: false})`（调用 `VendingMachineHelper.TransferCashToPlayer(vendingItem)`）、`vending_stock({itemId, fountainSlot?: 0|1|2})`（用 `SafeTryMove` 放入 `VendingMachineHelper.GetVendingInventory` 或售水机对应槽，并拒绝往售水机放 `Gutterflow`/`Rustwater`）。
- **主菜单新局创建（P3）**：
  - `GET /catalog?scope=new_game`：读取 `StartingScenario.GetVisible()`、`Difficulty.GetAll()`、`StartingPerkList.AllPerkDefinitionsWithMods()`。
  - `start_new_game({scenarioId, difficultyId:"normal", perks?:[], skipIntro?:false, endlessMode?:false, disableTutorialHint?:true})`：在 `scene == "main_menu"` 下配置 `NewGameData.Instance` 并调用 `MainMenuUIController.Instance.StartNewGameClick()`。

---

## 4. 统一 HTTP API v1.0 协议规范

所有端点运行在 `http://127.0.0.1:19876`，纯 UTF-8 JSON，支持 `Connection: close`，零阻塞。

### 4.1 端点全景（7 个端点，100% 向后兼容 v0.2.0）

| 方法与路径 | 用途 | 关键查询参数 / 请求体 |
|---|---|---|
| `GET /health` | 存活与能力探针 | 返回 `ok`, `mod`, `version:"1.0.0"`, `gameVersion`, `endpoints`, `autosaveBlockReason` |
| `GET /state` | 核心实时快照（支持按需裁剪） | `?compact=0\|1&sections=all\|core,client,trade,dialogue,modals,economy,world,security,afterhour,machines&inventories=1\|0&container=...&extended=1\|0&includeNestedSummary=0\|1&includeAppraisalTruth=0\|1` |
| `GET /containers/nested` | 嵌套容器树与走私舱/枪槽详情 | `?root=all\|storage\|showcase\|counters\|hidden\|trashcan\|vending\|afterhour&onlyContainers=0\|1` |
| `GET /catalog` | 静态/半静态目录（低频查询省 Token） | `?scope=all\|wild_upgrades\|commissary\|services\|new_game\|difficulty` |
| `GET /logs` | 晨报、对话录音、犯罪前科与纸条文本 | `?dialogLimit=30&includeNews=1&includeSecRecord=1` |
| `POST /action` | 执行单个动作 | `{ "action": "<name>", "params": { ... } }` |
| `POST /actions` | 顺序批量执行（大幅降低往返） | `{ "actions": [...], "stopOnError": true, "includeState": true, "compact": true, "sections": "core,client,trade,dialogue,modals" }` |

### 4.2 `GET /state` v1.0 关键 Schema 升级（兼顾低 Token 与向后兼容）

1. **`store` 核心扩展字段（保留全部 v0.2.0 键名，修复并新增）**：
   ```json
   {
     "day": 8,
     "weekday": 1,
     "weekdayName": "Monday",
     "date": { "day": 8, "weekday": 1, "weekdayName": "Monday" },
     "storeState": "OPEN",
     "cash": 801,
     "wildFavor": 133,
     "rentValue": 250,
     "temporaryRent": 0,
     "dayUntilRent": 5,
     "canPayRent": true,
     "hasBusinessPermit": false,
     "businessPermitPrice": 1500,
     "loanValue": 200,
     "dayUntilLoan": 5,
     "isPowerOn": true,
     "isPropertyPaid": false,
     "attractiveness": {
       "current": 250,
       "base": 250,
       "trashPenalty": 0,
       "projectorBonus": 0,
       "tier": 0,
       "normalCustomerCount": 2,
       "showcaseVisitorCount": 1
     },
     "garbageLevel": 0,
     "isVandalized": false,
     "dayWithoutInsurance": 0,
     "estimatedBurglaryChance": 0,
     "isStationOnLockdown": false,
     "remainingClientsToday": 3,
     "canStartDay": false,
     "canEndDay": true,
     "canNextClient": true,
     "isClientPresent": false,
     "canDismissClient": false,
     "showcase": {
       "hasMerchandise": true,
       "seriousContraband": false,
       "seriousStolen": false,
       "predictions": ["buyer_food_t1"]
     },
     "services": [
       {
         "id": "JANITORIAL_SERVICE",
         "name": "Janitorial Service",
         "cost": 3,
         "unlocked": true,
         "isUsing": true,
         "isMandatory": false,
         "onCooldown": false,
         "currentCooldown": 0
       }
     ],
     "servicesTotalActiveCost": 18,
     "canAffordActiveServices": true,
     "reputations": [
       {
         "factionId": "FACTION_LOWER_LEVEL",
         "factionDisplay": "Lower Level",
         "reputation": 24,
         "reputationExact": 24.5,
         "status": "established",
         "unlockedPerks": ["LLREFERAL"],
         "nextPositivePerk": { "perkId": "LLRAREGOOD", "threshold": 40 }
       }
     ]
   }
   ```
   > **向后兼容**：`date` 不再返回 `null`，改为包含 `{day, weekday, weekdayName}`；`reputations` 中保留 `factionId`/`factionDisplay`，新增真实 `reputation`/`reputationExact`/`status`/`unlockedPerks`！

2. **新顶层按需分节（`compact=1` 下仅当活跃/有告警/显式请求时输出，节省 60%+ Token）**：
   - `wildNetwork`（`/catalog?scope=wild_upgrades` 读全量；`/state` 默认仅给 `{ readyCount, affordableReadyIds[] }` 摘要）
   - `world`（活跃事件、已知预告事件、品类紧缺表、5 项派系态势、停电预警）
   - `requests`（`StoreRequest` 活跃委托单与 `canFill` 状态）
   - `security`（在 v0.2.0 基础上新增 `secData` 犯罪总值/证据等级/预计刑罚/钓鱼执法、`dayUntilInspection`、`bribeAmount`、`posterPulled`、`augPresence`）
   - `vending`（自动售货机 & 售水机电量/吸引力/现金/伪标数）
   - `appraisal`（当前鉴宝师 Rank/进度%/是否可晋升/黑名单）
   - `expedition`（`isUnlocked`, `hirelings[]`, `activeRuns[]`）
   - `sectionErrors`（仅当某分节发生异常时出现，平时省略）

3. **估价真值开关（公平性可控）**：
   - `GET /state?includeAppraisalTruth=0`（默认 `0`）：在 `inspection.itemAnalysis` 中仅暴露客观视觉属性（材质/接口/成色/批次/工厂/印章等），由 AI 根据规则自行计算估价；
   - `includeAppraisalTruth=1`：额外附带 `AppraisalHelper.GetCorrectBaseValue(item)`，便于测试或辅助模式。

### 4.3 v1.0 动作全集（兼容全部 83 个 v0.2.0 动作［`GameActionExecutor.cs` 26 个 + `ExtendedActionExecutor.cs` 57 个］ + 32 个新增/增强动作）

- **P0 核心修复与新增（经济/反软锁/嵌套容器）**：
  - `set_nightly_service({id, enabled})` — 切换保洁/保险等夜间服务并刷新平板
  - `buy_wild_upgrade({id})` — 优先用 `wildFavor` + 现金购买 Wild Network 升级
  - `move_item({uniqueId, target, amount?})` — 修正 `moved`/`remaining`/`fullyMoved` 返回值，支持拆堆 `amount`
  - `move_item_nested({itemId, targetContainerId, subInvIndex?:0, amount?})` — 向任意嵌套容器（`smuggler_bay*`/`storage_bay*`/`backpack*`/`dossier` 等）搬入物品
  - `take_item_nested({containerId, itemId?, subInvIndex?:0, target:"storage", amount?})` — 从嵌套容器取出单件或全部物品
  - `poster_toggle({pulled})` — 拉开/合上墙上海报（控制 `hiddenElement` 暗格隐藏/暴露）
  - `confront_item({uniqueId?, toggle?, toggles?, autoDetect?})` — 修正为单 Toggle 提交，支持全部 3 类真伪品类
- **P1 经济、安保、订单与刮刮卡**：
  - `fill_request({id, allowMislabelled?:false})` — 交付电脑市场委托单
  - `scratch_ticket({uniqueId, redeem?:true})` — 刮开刮刮卡并可选自动兑奖
  - `magnifying_mode({op:"enter"|"exit"|"toggle_zoom"})` — 操控放大镜观察顾客
  - `shooting_mode({enter:true|false})` — 进入/退出射击模式
  - `shoot_client({confirm:true, allowInnocent?:false})` — 射击（默认保护不误杀无辜）
  - `report_client({force?:false})` — 默认拦截举报 Aug（提示改用射击）与无辜者
  - `barter_switch_page({offset:1|-1})` — 切换以物易物顾客多方案页
  - `appraisal_promote({accept:true|false, permanent?:false})` — 晋升/拒绝鉴宝师晋升
  - `appraisal_set_blacklist({itemTypeId, blocked:true|false})` — 配置鉴宝黑名单
  - `scan_plant({uniqueId})` / `close_plant_analyser` — 植物种子分析仪
  - `open_pc` / `close_pc` / `open_calendar({tab?})` / `close_calendar` / `open_record` / `close_record`
- **P2 通用物品交互、机器、改枪、标签机与自动售货**：
  - `item_target({sourceId, targetId})` — 通用物品拖拽作用（覆盖 `GameItemFunc` 100+ 交互：充电/修枪/取鱼子酱/倒水/试纸/模组/开锁/涡轮/清苗）
  - `item_activate({uniqueId})` — 通用物品激活使用（覆盖 91 处交互）
  - `item_toggle({uniqueId})` — 通用物品切换开关
  - `chem_finisher_open({machineId})` / `chem_finisher_craft({machineId, recipeId})` / `chem_finisher_close` — 化学封装 8 配方
  - `gun_mod_install({gunId, modItemId, slot})` / `gun_mod_remove({gunId, slot, target?:"storage"})` — 枪械 8 槽改装
  - `gun_repair({gunId, materialId})` / `gun_disassemble({gunId, lossless?:false})` / `gun_frame_finish({frameId, toolId})`
  - `labeler_rename({uniqueId, name})` — 蓝标签机合法重命名（零 UI）
  - `labeler_open({uniqueId, blue?:false})` / `labeler_repeat` / `labeler_close` — 红/蓝标签机 UI
  - `vending_collect_cash({fountain?:false})` / `vending_stock({itemId, fountainSlot?})` — 自动售货机/售水机收款与补货
  - `machine_move_to_slot` / `machine_take_from_slot` — 修复 `TryAcceptAll` 回滚 Bug（废弃旧 `machine_craft` 遗留调用，若收到则返回友好提示指引改用 `chem_finisher_craft` / `machine_press_button`）
- **P3 新局、存档与装饰**：
  - `start_new_game({scenarioId, difficultyId?:"normal", perks?:[], skipIntro?:false, endlessMode?:false, disableTutorialHint?:true})` — 主菜单程序化开新局
  - `autosave_now` — 调用 `AutosaveHelper.BeginManualSave()` 并返回阻断原因（若有）
  - `set_decoration({slotId, decorationId, layerId?, isOn?})` — 店铺装饰切换
  - `lamp_control({mode:"toggle"|"off"})` — 安全控灯（带防连点冷却保护，避免触发 `BreakLamp()`）

---

## 5. 精简 MCP Server v1.0 门面设计（解决工具审批轰炸）

### 5.1 痛点分析
v0.2.0 在 `mcp_server/server.py` 注册了 **22 个独立 MCP 工具**，且全部缺少 MCP `ToolAnnotations`。在 Antigravity / Claude Desktop 等客户端的 Auto 审批模式下，AI 玩 1 天（读状态 → 看库存 → 开门 → 叫客 → 对话 → 移动 → 议价 → 交易 → 检验 → 关门 → 睡觉）会跨越十几个不同工具名，触发 **15+ 次人工审批弹窗**，严重打断体验。

### 5.2 v1.0 默认 `lean` 2 工具门面（推荐默认）

| MCP 工具名 | MCP 注解 | 功能定位 |
|---|---|---|
| **`read_game`** | `readOnlyHint=True`, `idempotentHint=True`, `destructiveHint=False` | 统一只读入口（客户端可自动放行免审批！）。参数：`view: Literal["health","summary","full","inventory","nested","client","economy","world","logs","catalog"] = "summary"`，辅以 `container`、`sections`、`dialog_limit`、`catalog_scope`、`include_appraisal_truth`。 |
| **`play_actions`** | `readOnlyHint=False`, `destructiveHint=False` | 统一执行入口。支持单动作或批量动作数组 `actions: list[{action, params?}]`，内置 `stop_on_error: bool = True`、`pause_during_batch: bool = False`、`auto_advance_dialogue: bool = False`（自动推进非选项对话省回环！）、`return_state: Literal["none","summary","full"] = "summary"`。 |

**体验收益**：
1. 全部只读探测（`read_game`）带 `readOnlyHint=True`，**0 次审批打断**；
2. 用户只需对 `play_actions` 授权一次，AI 即可通过单次批量调用完成「选品 + 验假 + 质询 + 砍价 + 购入 + 移入走私舱/展柜 + 回读最新状态」，单日总工具调用量减少 **60%~75%**，Token 消耗下降 **50%+**；
3. **向后兼容**：通过启动参数 `--profile legacy` 或环境变量 `PROBABLY_STOLEN_MCP_PROFILE=legacy`，仍可暴露全部原 22 个细粒度工具（且为其中的 `health_check`/`get_*` 补上 `readOnlyHint=True`），不破坏既有脚本与测试。

---

## 6. 分阶段实施路线图（P0 → P3）与验收标准

### 里程碑总览

| 阶段 | 优先级 | 范围与核心交付 | 预计改动模块 | 关键验收指标 |
|---|---|---|---|---|
| **P0** | **关键阻塞修复**（必做） | 1. 修复 `dayCounter`/星期/`nightLogs`、`GetReputation()`+perks、`confirmationPanel.activeSelf` 假阳性、`TryAcceptAll` 剩余量与回滚、`Bargain` `[10,25,50,75]`、单 Toggle 质询；<br>2. 新增 `services` + `set_nightly_service`、`wildNetwork` + `buy_wild_upgrade`、`GET /containers/nested` + `move_item_nested`/`take_item_nested` + `IsConcealedFromInspection`、`poster_toggle`；<br>3. 上线 MCP `lean` 2 工具门面（`read_game` + `play_actions`）。 | `GameStateReader.cs`, `ExtendedStateReader.cs`, `GameActionExecutor.cs`, `ExtendedActionExecutor.cs`, `LocalHttpServer.cs`, `mcp_server/server.py` | 实盘连续自动跑完 7 天无软锁：保洁/保险可自动勾选、0 垃圾、Wild 升级可购、走私舱藏货躲过安检、单日审批 ≤ 2 次；`ModScanner.Scan` 仅 `network` 且 0 `HardFlags`。 |
| **P1** | **完整经济、安保与世界** | 1. 新增吸引力/展示柜预测、营业许可、`SecData` 犯罪/证据/安检倒计时/贿赂、`world` 活跃事件/派系态势/紧缺度、`GET /logs`；<br>2. 新增电脑委托 `fill_request`、刮刮卡 `scratch_ticket`、全 7 品类检验/鉴宝晋升与黑名单、放大镜与安全枪战流（防误报 Aug、防误杀无辜）、`barter_switch_page`、`PlantAnalyser`。 | 新增 `WorldAndEconomyReader.cs`（模块化拆分防单文件膨胀）、`ExtendedActionExecutor.cs`、`auto_player/` 策略升级 | 实盘可自动识别通缉/违禁/Aug、自动交付电脑订单、准确估价全部 3 类鉴宝品、AI 能根据市场事件/紧缺度囤货套利。 |
| **P2** | **深度生产、改枪、标签与售货** | 1. 通用 `item_target` / `item_activate` / `item_toggle`（`GameItemFunc` 全覆盖）；<br>2. 移除遗留 `CraftingRecipeManager` 绑定，新增 `ChemFinisher` 8 配方、枪械 8 槽改装/维修/拆解/枪架、`GunOrderData`；<br>3. 红/蓝标签机 + 伪标审计、自动售货/售水机补货与收款、水产 RAS 与损毁机器 v2/拆解机状态；<br>4. `expeditionData` 与 `GET /catalog`。 | 新增 `ItemsAndProductionExecutor.cs`、`NestedContainerReader.cs`、`mcp_server/` & `auto_player/` 测试套件 | 单元测试 + 实盘验证电池换电、改枪 8 槽装卸、ChemFinisher 制药、售货机分散补货与收款、零误损物品。 |
| **P3** | **开新局、稳定存档与体验打磨** | 1. 主菜单程序化 `start_new_game`（出身/难度/特质/无尽/跳教程）+ `GET /catalog?scope=new_game`；<br>2. `AutosaveHelper` 稳定态检测与 `autosave_now`；<br>3. 店铺装饰 `set_decoration`、防炸台灯 `lamp_control`、全量文档与 `auto_player` 端到端回归。 | `MainMenuExecutor.cs`、`README.md`、`tests/` | AI 可从主菜单一键开新局并连续自动经营至买断店铺胜利结局，全流程 0 HTTP 500、0 反射、0 HardFlags。 |

### 全阶段统一验收闸门
1. `dotnet build "d:\大学\杂项\游戏mcp桥接\ProbablyStolenMcpBridge\ProbablyStolenMcpBridge.csproj" -c Release`：**0 errors, 0 warnings**。
2. 实机 `ModScanner.Scan` 扫描已部署 DLL：**`Capabilities=[network]` ONLY，`HardFlags=[]`，`Pending=[]`**。
3. 部署目录 `D:\Steam\steamapps\common\Probably Stolen\Mods\ProbablyStolen.McpBridge\` **严格仅包含 `ProbablyStolenMcpBridge.dll` 和 `manifest.xml`**。
4. 契约一致性测试：C# 动作/字段清单 ↔ `mcp_server/server.py` ↔ `auto_player/` 100% 自动对账通过。

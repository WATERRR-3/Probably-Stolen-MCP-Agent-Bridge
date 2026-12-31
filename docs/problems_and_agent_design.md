# 《深空当铺 / Probably Stolen》全量问题审计、避坑矩阵与 AI Agent v1.0 架构设计

> **审计依据**：
> 1. 三份 `Assembly-CSharp.dll`（`GAME_VERSION = 1.0.2.2`，Unity `2021.3.45f2` Mono，`ModScanner v6`）全量 IL 审计手册：
>    - [rules_core_economy.md](rules_core_economy.md)（核心日循环、经济、服务、吸引力、荒野网络、声望、按揭结局）
>    - [rules_clients_events_security.md](rules_clients_events_security.md)（顾客队列、对话、鉴宝、扫描、安保/搜查/枪战/义体人、事件与夜生活）
>    - [rules_items_machines_crafting.md](rules_items_machines_crafting.md)（1,007 类型全覆盖、库存图与嵌套容器、`TryAcceptAll`、27 台机器、改枪/标签机/售货机/水产）
> 2. 真实实盘 **Fence 档 Day 1–8** 在线游玩暴露的全部 Bug、摩擦点与权限体验痛点。
> 3. v1.0 桥接协议设计：[api_design_v1.md](api_design_v1.md)。

---

## 目录

1. [实盘 Day 1–8 Bug 与摩擦点全景复盘（根因 + v1.0 根治方案）](#1-实盘-day-18-bug-与摩擦点全景复盘根因--v10-根治方案)
2. [Antigravity / MCP 客户端权限审批体验重构（22 工具 → 精简双工具门面）](#2-antigravity--mcp-客户端权限审批体验重构22-工具--精简双工具门面)
3. [全游戏系统风险、死锁与失败模式矩阵（Full-Game Problem Matrix）](#3-全游戏系统风险死锁与失败模式矩阵full-game-problem-matrix)
4. [AI Agent v1.0 自主经营架构、标准日夜 SOP 与记忆/Token 预算设计](#4-ai-agent-v10-自主经营架构标准日夜-sop-与记忆token-预算设计)
5. [v1.0 升级后 `auto_player` 与 `mcp_server` 演进清单](#5-v10-升级后-auto_player-与-mcp_server-演进清单)

---

## 1. 实盘 Day 1–8 Bug 与摩擦点全景复盘（根因 + v1.0 根治方案）

以下 9 个问题全部来自真实 Day 1–8 Fence 实盘游玩（开局现金 450、周租 250/6d、贷款 200/12d，运行 v0.2.0 桥接），每一项均已由三份 IL 审计定位到 `Assembly-CSharp.dll` 精确源码行级根因。

### 问题总览表

| # | 实盘现象（Day 1–8 真实发生） | IL 级源码根因（100% 实证） | 业务影响 | v1.0 根治方案（零反射 / ModScanner 安全） |
|---:|---|---|---|---|
| **B1** | `store.date` 永远为 `null`，AI 无法知道当前第几天、星期几 | `StoreDate.SetDateToday()` 在整个 `Assembly-CSharp.dll` 中 **0 处调用**，`StoreDate.today` 恒为 `null`（废弃遗留类）。 | 无法追踪星期事件（周一杰克逊特殊货/周三垃圾场新货/周五小卖部补货/周日打折）、无法预判 Day 24 营业许可与 Day 50 房产涨价。 | 改为读取 **`StoreStation.GetDayCounter()`**（或 `StoreStation.Instance.dayCounter`，1-based）及星期 `dayCounter % 7`（`StoreCalendar.GetDayOfWeek()`），同时暴露 `PlayerStore.Instance.nightLogs` 与 `shownNightLogs`。 |
| **B2** | `store.reputations` 中所有派系 `strength`/`influence` 恒为 `0` | 真实声望存在 `StoreReputation` 的 **PRIVATE** 字段 `double amount`（截断 `[-200, 200]`），`strength`/`influence`/`maxInfluence` 为未使用的遗留 0 值字段。 | AI 误以为全派系声望为 0，看不到何时触发 `LLPOORREVIEWS(-20)`、`BM_DISTRUSTED(-40)`、`SEC_ALARM_IGNORED(-40)`、`LLTARGET(-60)` 或正面特权。 | 调用公开 **`rep.GetReputation()`**（`int`）、**`rep.GetReputationExact()`**（`double`）、**`StoreReputation.GetReputationStatus(int)`**，并输出 `rep.perks`（`perkId`, `perkThreshold`, `isUnlocked`）。 |
| **B3** | `EndOfDay` 夜间保洁与保险无法勾选 → 垃圾堆满 10/10、连续 4 晚无保险、第 7 晚被盗、吸引力暴跌至 125 | `EndOfDayUIManager.OnToggled(StoreService, bool)` 为 `private`，但反编译证实其方法体**仅执行两件事**：修改公开字段 **`storeService.isUsing = on`**，再调用公开 **`EndOfDayUIManager.Instance.RefreshUI()`**。 | 实盘连续 4 晚裸奔被偷走库存，垃圾满 10 级按公式 `floor(10*5%*250)=125` 直接腰斩吸引力，导致次日客流断崖。 | 状态中暴露 `store.services[]`（`id, name, cost, unlocked, isUsing, isMandatory, onCooldown, currentCooldown`）与 `attractiveness`/`garbageLevel`/`isVandalized`/`dayWithoutInsurance`；新增 **`set_nightly_service({id, enabled})`** 动作校验 `unlocked && !isMandatory && !IsOnCooldown()` 后设置 `s.isUsing` 并调用 `EndOfDayUIManager.Instance?.RefreshUI()`。 |
| **B4** | `WildNetworkUI` 不可读、不可买 → 133 Wild Favor 与 801 现金长期闲置 | `WildNetworkUI.OnUseClicked()` 为 `private`，但其扣费与解锁链 **100% 为公开成员**：遍历 `PlayerStore.Instance.networkUpgrade[id]`，校验 `u.IsReady() && !u.IsUnlocked()`、`cost = u.GetCost()`、`ps.playerCash + ps.wildFavor >= cost`，先扣 `wildFavor` 再扣 `playerCash`，调 `RunStats.OnWildUpgradeBought(cashSpent)` + **`u.Unlock()`** + `WildNetworkUI.RefreshAll()`。 | 无法购买 `SHOWCASE_I`(200)、`BUY_REFERAL`(200)、`POWER_HIJACK`(300)、`RENOVATION1`(500) 等核心滚雪球升级，白白浪费可 1:1 抵扣的 `wildFavor`。 | `/catalog?scope=wild_upgrades` 暴露全量升级、`/state` 返回 `wildNetwork` 可买摘要，新增 **`buy_wild_upgrade({id})`** 动作复刻上述公开扣费解锁流程。 |
| **B5** | 正常白天交易中 `activeModals` 误报 `"go_outside_confirm"` | 反编译 `MapUIManager.IsShowingGoOutsideConfirm()` 证实其方法体**仅一行**：`EmporiumEntry.Instance.backInvinvElement.childItems.Count > 0`！它判断的是“后柜台有东西、出门前需提醒”，**根本不是**确认弹窗是否打开！ | 只要后柜台放着商品，watchdog 与 AI 就会持续看到假弹窗 `"go_outside_confirm"`，干扰决策甚至误触发 `go_outside(confirm=false)`。 | 改为检测公开字段 **`MapUIManager.Instance.confirmationPanel != null && MapUIManager.Instance.confirmationPanel.activeSelf`**（或 `.activeInHierarchy`）。 |
| **B6** | `move_item` 移动成功却返回 `moved: 0`；且机器槽转移回滚逻辑反判 | `GraphUtils.TryAcceptAll(node, item, amount)` 的真实返回值是 **`amount - transferred`（剩余未搬运数）** 而非已搬运数！返回 `0` = 100% 搬完，返回 `amount` = 失败；且空参（`node==null \|\| item==null`）**也返回 `0`**！ | v0.2.0 返回 `"moved": 0` 误导 AI 以为搬运失败并重试；更严重的是 `DoMachineMoveToSlot` / `DoMachineTakeFromSlot` 中 `if (moved <= 0)` 把成功误判为失败并把刚搬进去的物品强行回滚！ | 搬运前先空检查 + `GraphUtils.CanAccept(target, item)`，计算 `int remaining = GraphUtils.TryAcceptAll(target, item, req); int moved = req - remaining; bool ok = (remaining == 0 && moved > 0);`，JSON 清晰返回 `{moved, remaining, requested}`。 |
| **B7** | 展示柜提示“别忘了补充展示柜存货！”与 `sell_all` / `buy_all` 边界语义不清 | 1) 展示柜：`ShowcaseHelper.HasMerchandise()` 仅统计不带 `SHOWCASE_SPECIAL_ITEM_TAG` 的己方物品，且 `CurrentAtt < 100`（`MINIMUM_ATT_DISPLAY_CASE`）或非 `skipIntro` Day 1 时不刷展柜客；2) 柜台区分：`GameItem.IsApplyMarkUp()` 要求 **`IsRootedInBackInv() && IsItemEffectivelyOwned && IsCurrentClientAcceptMarkup()`**，而 `StoreScale` 要求 `back_counter` 恰好 1 件；3) 多样性买家：`IsClientRefusingItem` 第 5 步检查 `isRequireVariety && varietyTrackingList.Contains(item.identifier)`，卖出一件后同 ID 重复物品被拒收留在柜台上。 | AI 盲目往 `front_counter` 放多件同 ID 物品导致 `sell_all` 残留；或者忽略展示柜客流预测与 `back_counter` 零售加价/称重规则。 | 状态中暴露 `showcase.hasMerchandise`、`showcase.predictions`（`ShowcaseHelper.GetDisplayCasePrediction()`）、`client.isRequireVariety` 与 `varietyTrackingList`，并区分 `front_counter`（客侧交货）与 `back_counter`（店主侧加价/称重）；对 `useFake=true` vs `useFake=false` 同时暴露账面价与真实价。 |
| **B8** | 情报贩子 `shadyCustomerInformation` / `StoreResponse` / 报纸 / 犯罪前科可读性不足 | 1) `NewsUIManager.activeLayout` 为 `private`，旧版仅读 UI 文本易遗漏未打开报纸时的活跃事件与未来已知谣言（`futurEvents`）；2) `StoreResponse` 打开 `responseWindow` 时会将 **`Interactable.isPaused = true` 且 `TooltipContainer.isPaused = true`**，未正确选择/关闭会锁死全场景交互；3) `RecorderUIManager`（对话历史 `dialogHistory` 100 条）与 `RecordUIManager`（安保犯罪档案 `secData`）命名极易混淆；4) `StoreComputer` 是空桩，真实委托单在 `PlayerStore.Instance.storeRequests`（`StorePC` / `PCUIManager`）。 | AI 看不到即将爆发的谣言事件、看不到犯罪证据条 `evidenceLevel`（满 100 直接派宣判官！）、看不到电脑采购单和对话记录。 | 直接从 `StoreStation.Instance.storeEventManager.GetActiveEvents()` + `futurEvents`（过滤 `IsKnown`）输出事件与价格波动；直接读 `PlayerStore.Instance.secData` 输出犯罪明细、`evidenceLevel` 与预计刑罚；暴露 `storeRequests`、`dialogHistory`（最近 N 条）及完整 `responseWindow` 选项信息。 |
| **B9** | Antigravity Auto 模式下 **22 个 MCP 工具**触发 15+ 次人工权限弹窗 | MCP 客户端按工具名逐个授权；22 个细粒度动作工具（`day_action`、`trade_action`、`modal_action`、`inspection_action`…）导致每遇到一种新面板就打断用户点一次 Allow。 | 严重破坏“启动游戏看 AI 自动玩”的流畅体验，且频繁单步调用放大往返延迟与 Token 消耗。 | 重构为 **精简双工具 MCP 门面**（详见第 2 节）：只读 `read_game`（带 `readOnlyHint=True` 静默免审）+ 统一批量执行 `play_actions`（只需点 1 次 Always Allow）。 |

---

## 2. Antigravity / MCP 客户端权限审批体验重构（22 工具 → 精简双工具门面）

### 2.1 问题诊断
在 v0.2.0 中，`mcp_server/server.py` 注册了 22 个独立工具：
- 5 个只读工具未声明 MCP `ToolAnnotations(readOnlyHint=True)`，部分客户端仍当作有副作用工具弹框；
- 17 个写操作工具按子系统拆分，在一次正常单日循环中（开局 → 关教程 → 开门 → 叫客 → 推进对话 → 鉴宝 → 移物 → 议价 → 交易 → 报警 → 关门 → 勾选服务 → 买 Wild 升级 → 睡觉）会陆续命中 **12~15 个不同工具名**，造成连环审批打断；
- 每次仅做 1 个机械动作再调用一次 `get_game_state`，单日耗费 40~60 次 LLM 往返。

### 2.2 v1.0 精简双工具架构设计（默认模式）

推荐在 `mcp_server/server.py` 中提供 **默认精简 `lean` 2-Tool 门面**（并通过 `--profile legacy` 或环境变量 `PROBABLY_STOLEN_MCP_PROFILE=legacy` 保留旧 22 工具向下兼容，同时与 [api_design_v1.md §5](api_design_v1.md#5-精简-mcp-server-v10-门面设计解决工具审批轰炸) 保持 100% 契约一致）：

```text
┌──────────────────────────────────────────────────────────────────────────┐
│  1. read_game(...)   [ToolAnnotations: readOnlyHint=True, idempotent=True]│
│     • 客户端自动免审批静默执行                                              │
│     • view: "health" | "summary" | "full" | "inventory" | "nested"       │
│             | "client" | "economy" | "world" | "logs" | "catalog"        │
│     • 支持 container / sections / dialog_limit / catalog_scope /         │
│       include_appraisal_truth 按需裁剪，精准控制 Token 体积                 │
├──────────────────────────────────────────────────────────────────────────┤
│  2. play_actions(...)  [ToolAnnotations: readOnlyHint=False]             │
│     • 用户整局只需点 1 次 "Always Allow"                                   │
│     • 参数:                                                               │
│         actions: [{action: str, params?: dict}]  // 1..N 步顺序执行        │
│         stop_on_error: bool = True                                       │
│         pause_during_batch: bool = False  // 批量执行期间可选暂停游戏流速    │
│         auto_advance_dialogue: bool = False // 自动推进非选择反应对话       │
│         return_state: "none" | "summary" | "full" = "summary"            │
│     • 一次调用完成「选品 + 砍价 + 买下 + 推进反应台词 + 返回最新状态」         │
└──────────────────────────────────────────────────────────────────────────┘
```

### 2.3 效果量化对比

| 维度 | v0.2.0（22 工具） | v1.0（双工具门面） |
|---|---:|---:|
| 首日权限审批弹窗次数 | **12–16 次** | **1 次**（`read_game` 静默免审，`play_actions` 仅一次） |
| MCP Schema 注入系统提示 Token 占用 | ~3,200 tokens | **~550 tokens**（节省 ~83%） |
| 单日平均 LLM 工具调用轮次 | ~45–60 轮 | **~12–20 轮**（批处理 + 自动推进对话 + 附带状态） |
| 工具扩展成本（新增 C# 动作） | 需改 Python 枚举 + 新增审批 | **零新增 MCP 工具**，`availableActions` + `/catalog` 自动自描述 |

> **安全边界提示**：对于高危不可逆操作（如 `shoot_client` 开枪误杀可能记 `MANSLAUGHTER 250~750`、`buy_out` 花费 12,000+、`game_over_main_menu`），在 C# 动作层与 `play_actions` 校验层均强制要求显式二次确认参数（如 `confirm: true`），不会因为合并为单一 `play_actions` 工具而降低安全性。

---

## 3. 全游戏系统风险、死锁与失败模式矩阵（Full-Game Problem Matrix）

基于三份 IL 审计，完整覆盖全游 10 大高危领域，明确 **触发条件 / 源码数值 / 灾难后果 / 防护与恢复策略**：

### 3.1 安保搜查、违禁品藏匿与犯罪证据（`ContrabandHelper` & `SecData`）

| 风险 ID | 触发机制与精确数值 | 灾难后果 | Agent / 桥接防护与恢复策略 |
|---|---|---|---|
| **SEC-01** | 展示柜放入 `Mid/High/Critical` 违禁品或严重赃物（`HandleShowCaseSecurity`） | 开门当日**立即插队**生成 `fromShowcase=true` 严格搜查官（`personality=0`）。 | 上架展示柜前强制检查 `ContrabandHelper.IsSeriousContraband(item) \|\| StolenHelper.IsStolenItem(item)`，并在开门前复核 `ShowcaseHelper.IsShowCaseContainSeriousContraband()` 与 `ShowcaseHelper.IsShowCaseContainSeriousStolen()`，严禁将高危违禁/赃物放入 `showcaseElement`。 |
| **SEC-02** | 搜查官到店时未隐藏违禁品（`StartInspection` 扫描 `inv`/`front`/`back`/`showcase`，以及 `isPulled==true` 时的 `hidden`、`personality!=2` 时的 `trash`） | `CRITICAL`(4级)无 `SEC_GRACE` → **直接 Game Over (`arrest`)**；`HIGH`(3级) → 没收 + **全额 `unitValue` 罚款**；`MID`/赃物 → 没收 + 声望最高 `-25`。 | 1) 违禁品一律收纳至 `smuggler_bay` / `smuggler_bay_mini` / `smuggler_bay_mod`（`IsBlockSearchContainer` **100% 阻断递归**）或放进 `hiddenElement` 且**务必合上海报**（`StorePoster.Instance.isPulled == false`）；2) 桥接绝不调有 Bug 的 `item.IsRootedInSmugglerBay()`（漏检 mini/mod），统一用 `ContrabandHelper.IsConcealedFromInspection(item)`；3) 若 `dayUntilInspection <= 1` 或收到安保顾客，先清台再接客；4) 注意隐藏货虽零损失，但会失去无藏货清白通过的 `+3` 治安声望。 |
| **SEC-03** | 犯罪累计 `SecData.evidenceLevel` 达 100（每日按总犯罪值增长 `+2..+33`，`>90` 夜间警告） | 派出不可送走的宣判官（`isSentenceOfficer=true`），按总犯罪值判处：`<300` 罚款、`300..1499` 监禁、**`>=1500` 直接处决（`execution`）**！ | 监控 `secData.evidenceLevel` 与 `GetProjectedSentence()`；一旦总犯罪值 `>= 150` 或 `evidenceLevel >= 50`，优先解锁/开启夜间 `WILD_FIXER`（按 tier 减 15/20/25% + 50/150/400）或使用冷却 14 天的 `EVIDENCE_REMOVAL`（500）。 |
| **SEC-04** | 误报无辜顾客（`OnCustomerReported`）或 `SEC_ALARM_IGNORED`（治安声望 `<= -40`） | 每次误报 **治安 `-8`**、`cash >= 100` 时罚 `50`，累计 `wrongfulReportCount >= 5` 面临逮捕；声望 `<= -40` 时警铃静默失效。 | `report_client` 默认强制校验 `isWanted \|\| isSellingContraband \|\| isSellingStolen` 且 **`!isAug`**，严禁对普通顾客设 `force=true`。 |

### 3.2 义体人（Aug）识别与枪战模式（`AugHelper` & `StoreUIManager`）

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **AUG-01** | 对义体人（`client.isAug == true`）误按安保警铃 `report_client` | 义体人**当场逃跑**（`isReportedAug = true`），安保扑空，`augPresence += augLeftAlivePresenceRise`（+10/+15/+16），在 Hard/Challenge 满 100 直接触发 **`aug` 失败结局**！ | 桥接在 `report_client` 中增加硬拦截：若 `client.isAug` 且未显式绕过，拒绝报警并提示必须使用枪击流程！ |
| **AUG-02** | 误杀无辜人类（`SHOT_INNOCENT`） | 提交 **`MANSLAUGHTER` 重罪（Day <25: 250 / 25..49: 500 / >=50: 750）** + 全派系声望暴跌（Rev `-10`、BM `-10`、LL `-15`、Sec `-15`）！ | 仅在确凿证据下开枪：`client.isAugScanned == true && isAug`、`augIdleTell` 异常（`Freeze`/`Seizure`）、或 `shotCountsAsCapture && isWanted`。桥接要求 `shoot_client({confirm: true})` 且在状态中明确暴露 `isAugScanned`、`augIdleTell`、`canShoot`、`survivesShot`（注意区分合法玩法信息与作弊透视：建议为 AI 暴露是否已扫描及可见 `augIdleTell`，或通过配置开关控制公平模式）。 |
| **AUG-03** | 枪击 `survivesShot == true` 目标后误以为进入安保结算 | 播放 3 帧中弹动画 + `0.6s` 停顿并触发 `shotSurvivedDialogue`，期间 `CanShoot()` 返回 `false`（`pendingSurvivedShot != null`）。 | 动作后等待 `>= 0.8s` 并检查 `dialogue.isActive` 与 `CanShoot()`，切勿连续连点 `shoot_client`。 |

### 3.3 真伪质询与鉴宝估价（`InspectionUIManager` & `AppraisalRankHelper`）

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **INS-01** | 同时勾选多个 `toggle1..toggle5` 进行 `confront_item` | `OnCigaretteConfront` / `OnStampConfront` / `OnInjectorConfront` 顺序覆盖局部变量 `reason`，**仅最后一个被勾选的 Toggle 生效**！若最后一个恰好错选，直接判定质询失败，顾客派系**声望 `-2`**！ | 永远只勾选 **1 个**已确认命中的 Toggle（`toggles: [singleIndex]`）；`confront_item(autoDetect=true)` 务必只选 `issueToggles[0]` 单项！ |
| **INS-02** | 鉴宝估价偏差超标或连续被拒 3 次 | Rank 3 (Master) 仅接受 Grade 1–2（**误差必须 <= ±10%**）；每次被拒顾客不耐烦值 **`+49`**，第 3 次（`>= 100`）当场掀桌走人并扣晋升进度（`-5`）。 | Agent 直接运用 IL 精确公式计算三类鉴宝品真实基价（`AppHand` / `Ribwich` / `Plasma`，误差 `0%` 必拿 Grade 1 最高提成 `15~25%`）！桥接可直接透出目视可见属性标签（材质/接口/成色/生产年月/工厂号/封装/外壳裂纹/燃料色泽/印章），由 AI 按公式精准心算，完全公平且 100% 拿 Perfect！ |
| **INS-03** | 称重台放了 0 件或 `>= 2` 件物品时点击 `StoreScale` | `StoreScale.OnClick()` 仅在 `backInvinvElement.childItems.Count == 1` 时发现 `"weight"` 特性，多放一件静默无效。 | `weigh_item` 前确保 `back_counter` 仅有目标 1 件物品（先清走其他物品）。 |

### 3.4 伪标欺诈、售货机/售水机与水质混合（`LabelerUIManager` & `VendingMachineHelper` & `WaterHelper`）

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **VND-01** | 红标签机伪标后经售货机/售水机/市场订单售出 | 每晚 `SettleMislabelledSales` 自动结算：伪造注射器/有毒化学品记 **`ENDANGERMENT`** 重罪，普通伪标记 **`FRAUD`**，并扣除 `value/100` 派系声望（单派系每晚封顶 `-20`）。 | 上架售货机/售水机及交付 `StoreRequest` 前，检查 `fakeCondition != realCondition`；若发现假标签且要合法经营，先用 `WaterScanner`/`ChemScanner` 的 `match` 校正标签！ |
| **VND-02** | 自动售货机塞满同款商品 | 夜间出货概率含 **`0.5^(n-1)` 衰减**（第 5 件同款仅剩 6.25% 概率）；售水机装入 `Gutterflow`/`Rustwater` 直接硬拒售。 | 售货机严格坚持**一类放 1~2 件、多品种混放**；售水机按 3 槽对应标牌（`Pure/High/Base`）仅灌装匹配纯度的干净水。 |
| **VND-03** | 液体倾倒混入低纯度水 | `WaterHelper.TransferLiquid` 按容积加权混合；哪怕混进一点点水导致纯度跌破 `9990`，纯水价值直接从 **`200 cr/L` 腰斩到 `100 cr/L`**！ | 仅在目标容器为空或源纯度 `>=` 目标纯度时执行倒水；绝不把未知水倒进 Pure(9990) 桶。 |

### 3.5 机器、模组、废旧机器与停电（`Machine*` & `RuinedMachine*`）

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **MCH-01** | 误以为 `MachineBrokenHelper`（v1）可以“修好机器”，或手工强拆带电 `RuinedMachine*`（v2） | v1 切完最后焊点会**直接销毁**；v2 带电触发 **Anti-Tamper 自毁装置**会直接炸毁内部高价值元件！ | 明确区分两者：v2 损毁机器优先直接丢进 **`MachineDeconstructor`（耗电 12）**过夜安全无损 `AutoStrip`；若无拆解机，必先拆 Power Cell / 剪断供电线再动 Anti-Tamper。 |
| **MCH-02** | 机器运转期插拔模组 / 安装 `OVERVOLTED` 模组 | 运转期模组槽被 `LOCKED_WORKING_TAG` 锁死；`OVERVOLTED` 每次启动有 **10% 概率永久烧毁报废**。 | 仅在 `machineState == "STATE_READY"` 时换模组；高价值稀有模组避免超压或提前备件。 |
| **MCH-03** | 全站停电事件（`IsBlackoutEventActive()`）或关闭 `POWER_SERVICE` | 未解锁 `POWER_HIJACK` 且非 `MakeshiftReactor` 时，常规电网瘫痪：冰箱食物腐败、报警器停摆、所有电网机器停转。 | 尽早买 **`POWER_HIJACK`（300）**，既永久免日常电费又**彻底免疫全站停电事件**！停电期仅 `ElectricEel`（RAS 电鳗）和 `HypertechBattery` 可维持供电。 |

### 3.6 租金、贷款、按揭、营业许可与 15 种失败结局

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **ECO-01** | 交租日（`dayUntilRent == 0`）现金 `< rentValue + temporaryRent` | 无 `LANDLORD_GRACE` 直接触发 **`rent` Game Over**；有宽限虽保命但未付租金滚入 `temporaryRent` 且继续每周涨租（Normal ×1.05）。 | 始终保持现金储备 `>= rentValue`（剩余 `<= 3` 天停止非刚需进货）；Wild Favor 充裕时提前常备 1 次 `LANDLORD_GRACE`（首购 100）兜底。 |
| **ECO-02** | Day 24 营业许可（`BUSINESS_PERMIT_STARTING_DAY = 24`，Normal 1500 / Hard 2000）或贷款到期 | 逾期触发 **`vendor_permit`** / **`repo`** / **`lou_bombed_debt`** 结局。 | Day 18 起在记忆模块启用“许可储蓄目标”（Normal 预留 1500），贷款到期前 3 天锁定 `loanValue` 现金。 |
| **ECO-03** | 派系声望跌破关键负阈值 | `LL <= -100` (`mob`)、`UL <= -100` (`hitman`)、`Rev <= -100` (`bombed`)、`Cartel <= -100` (`cartel_retired`)、`LL/UL/Sec <= -20` 每晚 `|rep|/5`% 概率涂鸦破坏清零全部吸引力客流！ | 当任一派系声望 `<= -10` 时，主动通过好意议价（`Discount 10%` 不仅声望加成 `+0.65` 还给买家预算 `+20%`！）、交付市场订单或停止勒索/强硬砍价修复声望。 |
| **ECO-04** | 连续未买保洁/保险导致涂鸦、垃圾与盗窃滚雪球 | `garbageLevel` 每次 `+2` 最高 `10`（吸引力 `-50%`）；无保险被盗率 `33 + 5*days (+33 if LLTARGET)`%/晚！ | 保洁一旦解锁默认常开（仅 `3+day/10` 极其便宜，还能触发垃圾桶地下交换并清涂鸦）；保险一旦解锁且无 `Alert`/`SEC_VIP`/`CartelProtection` 免疫时默认常开（Normal 还返 50% Wild Favor！）。 |

### 3.7 夜生活、拾荒受伤与响应窗口锁死（`Afterhour` & `StoreResponse`）

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **AFT-01** | 无 `ShortSleeper` 特质时夜间外出 | 次日普通顾客名额 **`-1`**（`wentToAfterhoursLastNight`）；若带 `Agoraphobia` 需连休 2 晚；垃圾场拾荒每次递增轻伤 `(5+attempts)%`、重伤 `(1+0.25*attempts)%`。 | 夜间外出前务必核算收益（如周五小卖部补货 +35%、周日杰克逊 -10%、周三新垃圾场）是否高于少 1 名普通客的机会成本；去垃圾场务必在夜生活袋带上 **`flashlight`（手电筒直接让轻/重伤概率减半！）**。 |
| **AFT-02** | `StoreResponse` 打开 `responseWindow` 后未选择/关闭 | **`Interactable.isPaused = true` 且 `TooltipContainer.isPaused = true`**，导致全场景点击失效近似软锁。 | Watchdog 与策略最高优先级检测 `activeModals` 中的 `response_window`，及时执行 `select_response_choice` 或 `close_response_window`。 |

### 3.8 背包满格、溢出销毁与特殊物品保护

| 风险 ID | 触发机制与精确数值 | 灾难后果 | 防护与恢复策略 |
|---|---|---|---|
| **INV-01** | 仓库满格时触发 `GraphUtils.EmporiumTryAdd` 或盲目移动 | 溢出链全满时 **`DestroyIfUnplaced` 永久销毁物品**！对未拥有物品向 `inv`/`showcase`/`hidden` 移动会被 `mayInventoryAddItemFunc` 直接拒绝。 | 桥接统一用 `CanAccept` + `TryAcceptAll`（绝不调 `EmporiumTryAdd`）；仓库满 75% 时自动调用 `sort_inventory("storage")`、购入 `storage_bay`/`storage_bay_large`、或把商品塞进售货机/展示柜变现。 |
| **INV-02** | 误卖/拆解服务枪（`SERVICE_GUN_TAG`）、误把负 UID 设施（`-101/-102/-103`）当作无效品、疯狂点击 `StoreLamp` | 违约赔款/声望大跌；跳过档案夹/垃圾桶/磁带机导致无法读写；连点台灯触发 `BreakLamp()` 炸灯泡。 | 策略层过滤 `SERVICE_GUN_TAG` 禁止出售/拆解；桥接允许负 `uniqueId`（`-101` dossier, `-102` trashcan, `-103` cassette）；台灯动作加冷却防连点。 |
| **INV-03** | 顾客队列仍含不可送走（`dismissable == false`）的剧情/收租/安检客时点击关门 | `CanEndDay()` 返回 `false`，无法打烊，若反复尝试 `close_shutter` 会死循环。 | 关门前检查 `store.canEndDay`（新增暴露字段）与 `canNextClient`；只要有强制客必须先叫号接待完再关门。 |
| **INV-04** | 对话打字机未播完、过渡黑屏、或逮捕/枪战协程进行中强行发动作 | 触发 `AutosaveHelper.GetUnsettledReason()` 非空、动作被 `lockNextBellFlag`/`lockShutterButtonFlag`/`IsTradeLocked` 静默吞掉。 | 桥接暴露 `isUnsettled` + `unsettledReason`（复用公开 `AutosaveHelper.GetUnsettledReason()`）及 `isClientMoving`（`StoreClientMono.Instance.IsMoving()`）；Agent 见 `isUnsettled` 时短暂退避 `0.4s` 再行动，极大降低假失败与看门狗误触发！ |

---

## 4. AI Agent v1.0 自主经营架构、标准日夜 SOP 与记忆/Token 预算设计

### 4.1 双运行形态统一架构

v1.0 同时服务两种运行模式，共享同一套 **v1.0 HTTP 协议 + 规则内核 + 状态压缩器 + 记忆模型**：

1. **直接 MCP 交互接管模式（Antigravity / Claude / Cursor）**：
   - 通过精简双工具（`read_game` + `play_actions`）以极低权限弹窗、高批处理效率实时操作游戏；
   - 使用结构化 `play_journal.md` 记录跨天账本、核心计划、未完成任务与历史教训。
2. **全自动后台守护模式（`auto_player` v1.0）**：
   - `--mode rule`（零成本纯规则托管，适合长跑回归与零费用挂机）
   - `--mode hybrid`（**主力推荐**：机械步 + 精确数学算子如鉴宝估价公式/防卡死看门狗由本地代码瞬时完成；策略性对话选项、收购定价、Wild 升级投资、夜间外出、改枪/机器规划交由 LLM）
   - `--mode llm`（全步 LLM 决策，适合评测模型纯自主游玩能力）
   - 持久化存储：`auto_player/data/run_memory.db`（SQLite 跨天账本、成本基数、历史成交均价、策略笔记）+ `auto_player/logs/run_<timestamp>.jsonl`（逐 Tick 完整回放）。

### 4.2 每日标准作业程序（6 阶段 Daily SOP）

严格对齐真实 `PlayerStore.StoreState`（`MORNING(2) → OPEN(1) → CLOSED(0) → EndOfDay → MORNING(2)`）：

```mermaid
flowchart TD
    M["Phase 1: MORNING 清晨"] --> S["Phase 2: 展柜/暗格/设施筹备"]
    S --> O["Phase 3: OPEN 开门接客循环"]
    O --> C["Phase 4: 打烊校验 close_shutter"]
    C --> N["Phase 5: CLOSED 夜间投资/机器/外出"]
    N --> E["Phase 6: 睡觉 & 勾选保洁/保险 & 日结"]
    E --> M
```

1. **Phase 1 — 清晨信息同步（`MORNING`，关闭 `start_of_day` 晨报后）**：
   - 读取 `dayCounter` + 星期（`dayOfWeek`）+ `nightLogs` / `shownNightLogs`；
   - 读取 `activeEvents` + 已知 `futureEvents`（锁定今日紧缺高价品类与过剩抄底品类）；
   - 读取 `secData`（`evidenceLevel`、`projectedSentence`、`dayUntilInspection`）与 `reputations`（检查是否有派系逼近 `-20` 涂鸦线或 `-40` 封锁线）；
   - 汇总财务红线：`cash` vs `rentValue(dayUntilRent)`、`loanValue(dayUntilLoan)`、Day 24 营业许可（`1500` Normal）、房产首付/买断目标。
2. **Phase 2 — 展柜、暗格与店内设施筹备（开门前）**：
   - **违禁品隐匿**：将仓库/柜台上所有违禁品与高热度赃物移入 `smuggler_bay*`（优先）或 `hiddenElement`（确保 `StorePoster.isPulled == false`）；
   - **展示柜优化**：检查 `showcase.predictions` 与 `CurrentAttractiveness`（确保 `>= 100`，优先冲 `200 / 250 / 400 / 500`）；上架当前紧缺品类或高价值合法商品，确保 `HasMerchandise == true` 且**绝对不含违禁品**；
   - **店外收钱/交单**：提取 `StoreVendingMachine` / `StoreVendingFountain` 货款（`VENDING_CASH`）并按“多品种分散”原则补货；检查 `storeRequests` 能否用现有合法库存交付赚现金+声望；
   - 执行 `open_shutter` 开门（顺便自动领取已解锁的 Gun Permit 枪证）。
3. **Phase 3 — 营业接客决策循环（`OPEN`）**：
   - 优先级 0（过渡等待）：若 `isUnsettled` 或 `isClientMoving`，等待 `0.4s`；
   - 优先级 1（安全/义体人）：
     - 若确认义体人（已扫描 `isAug` 或明确异常破绽）→ **`EnterShootingMode` + `shoot_client`**（拿 `100..250` 赏金 + Sec `+8`，**绝不按警铃**）；
     - 若 `!isAug` 且 `canReportClient` 且（通缉犯 / 卖违禁品 / 卖赃物）→ **`report_client`**（拿赏金 + 治安声望）；
   - 优先级 2（鉴宝与真伪验证）：
     - 可质询真伪物品（香烟/食物券/注射器）→ `inspect_item` → 仅勾 **1 个**缺陷 Toggle 执行 `confront_item` 压价；
     - 液体/化学品 → 用 `scan_water` / `scan_chem` 检测，卖家标签不符直接 `confront` 压价；
     - 鉴宝估价单（`APPRAISAL_SERVICE`）→ 直接套用 `AppHand` / `Ribwich` / `Plasma` 精确公式提交 0 误差 Perfect 估价！
   - 优先级 3（交易与最优议价）：
     - **买家（`isBuying`）**：
       - 优先卖紧缺事件加成货与高毛利库存；对 `isRequireVariety` 买家严格只放**不同 `identifier`** 的物品；
       - 放在 `back_counter` 以激活零售加价（`IsApplyMarkUp()`）；
       - 议价档位按真实 `PRICE_PERCENTS = [10, 25, 50, 75]` 查询 `bargain.chances`：高成功率（`>= 75%`）低离店率（`<= 15%`）才加价；若买家预算略差一点，调用 **`Discount(10%)`**（必成 + **顾客预算 `+20%`** + 好意声望 `+0.65`，常常反而能多卖出一件大货！）。
     - **卖家（`isSelling`）**：
       - 同时比对 `valueFake`（账面价）与 `valueReal`（真实价），规避隐藏瑕疵亏本货；
       - 保护现金安全线：`spendable = cash - rentReserve - permitReserve - serviceReserve`；
       - 优先看 `isOfferWholesale` 整批折扣；高成功率尝试 `buying_discount(10% / 25%)` 后购入；买到违禁品/高热赃物立即收入 `smuggler_bay*`！
   - 优先级 4（收尾）：`transfer_owned_to_storage` → `dismiss_client(callNext=True)`。
4. **Phase 4 — 打烊校验**：
   - 当 `!isClientPresent && !canNextClient && canEndDay` 时执行 `close_shutter`（若仍有未接待客且必须早关，需处理 `close_shutter_confirm`）。
5. **Phase 5 — 夜间经营与投资（`CLOSED`）**：
   - **Wild Network 升级投资优先级表（优先消耗 1:1 抵扣的 `wildFavor`！）**：
     1. `SHOWCASE_I` (200)：展柜 8×6 + 每日展柜客 `+1`（最高 ROI！）
     2. `BUY_REFERAL` (200)：10/晚再加展柜客 `+1` 且返 50% Favor
     3. `UNDERGROUND_EXCHANGE_ACCESS` (300)：垃圾桶每晚自动以物易物 + 黑市声望 `+75`/笔
     4. `POWER_HIJACK` (300)：永久免常规电费 + **彻底免疫全站停电**
     5. `RENOVATION1` (500)：基础吸引力 `250 → 400`（瞬间解锁富客池 Tier 1 + 顾客预算 `+10%`！）
     6. `INSPECTION_INFORMANT` (300) / `WILD_FIXER` (350)：黑货/走私路线必备护身符
     7. `SHOWCASE_II` (500) → `RENOVATION2` (750，冲 500 客流 +3 & 550 预算 +25%) → `ENDORSEMENT1..3`（全局顾客预算 +25%/50%/75%）
   - **机器装料与产出回收**：取走昨日 `output` 成品 → 把 v2 损毁机器塞进 `MachineDeconstructor`、脏水进 `MachinePurifier`、废金属进 `MachineFurnace`、检查 `MachineRAS` 喂食与电池电量；
   - **垃圾桶地下交换**：把满足 `ExchangeManager` 条件的材料放入 `trashcan`（确保当晚开启保洁才会触发夜间结算！）；
   - **夜间外出评估**：仅在目标收益显著高于“次日普通客 `-1`”（无 `ShortSleeper` 时）才外出，优先周三新垃圾场（**必带手电筒**）、周五小卖部补货（带食物券兑换）、周日杰克逊 `-10%` 采购机器/升级。
6. **Phase 6 — 入睡与夜间服务强制核验（`EndOfDay`）**：
   - 调用 `sleep(confirm=false)` 打开结算平板；
   - **强制服务核验规则**：
     - `POWER_SERVICE`：无 `POWER_HIJACK`/`MakeshiftReactor` 时保持 **ON**；
     - `JANITORIAL_SERVICE`：已解锁时只要 `garbageLevel >= 2 || isVandalized || 垃圾桶有交换物` 必须 **ON**（默认常开最省心）；
     - `INSURANCE_SERVICE`：已解锁且无 `Alert`/`SEC_VIP`/`CartelProtection` 免疫、且现金充裕时必须 **ON**（避免 33%+ 盗窃率并拿 50% Favor 返还）；
     - `WILD_FIXER`：当 `secData.GetTotalCrimeValue() >= 150` 或 `evidenceLevel >= 50` 时临时开启；
     - 校验 `cash >= totalSelectedServiceCost`（避免入睡按钮被禁用卡死）；
   - 确认 `end_day` 进入次日！

### 4.3 跨天记忆模型与 Token 预算控制

#### 四层紧凑记忆结构（单次注入严格控制在 `<= 450` tokens）
1. **财务与风险警戒条（~80 tokens）**：最近 3 天账本（日初/日终现金、净利、成交笔数）+ 倒计时红线（房租/贷款/营业许可/安检/证据条）。
2. **长期策略笔记（`strategic_notes`，最多 6 条，~120 tokens）**：跨天目标（例如“Day 5 攒 500 买 RENOVATION1 冲 400 吸引力”、“下周三带手电去垃圾场”），同义去重、旧目标达成后自动归档。
3. **当前物品价格先验（按需过滤，~100 tokens）**：仅注入与当前柜台/仓库物品 `identifier` 相关的历史平均买价与卖价（不再全表倾倒）。
4. **滚动动作缓冲（最近 6 步，~150 tokens）**：`(day, action, ok, short_msg)`，防止上下文失忆或重复试错。

#### Token 预算分配目标（单次 LLM 决策总输入 `< 1,800` tokens）

| 上下文区块 | 目标预算 | 压缩手段 |
|---|---:|---|
| 静态 `SYSTEM_PROMPT`（命中 Prompt Cache） | ~1,400 tokens（缓存 90% 折扣） | 保持字节级不变；动态规则与目录通过 `read_game(view="catalog")` 按需查 |
| `state`（`GET /state?compact=1`） | ~700–1,100 tokens | 非活跃子面板完全省略；库存仅保留非空容器的核心字段；嵌套容器默认仅输出摘要计数，按需再查子物品 |
| 四层持久化 `memory` | ~350–450 tokens | 按需筛选相关物品均价 + 截断最近 6 步 |
| `watchdogHint`（仅卡顿时出现） | 0–80 tokens | 仅在连续停滞/失败时动态注入 |
| **实际未缓存增量输入** | **~1,100–1,600 tokens / 决策** | 配合 `HybridFastPath` 拦截 70% 机械步 + `POST /actions` 批处理，整日 LLM 消耗可控在 **1.5万–3万 tokens / 天**！ |

---

## 5. v1.0 升级后 `auto_player` 与 `mcp_server` 演进清单

待后续实施阶段（按 `api_design_v1.md` 的 P0→P3 里程碑推进）同步更新：

1. **`mcp_server/server.py`**：
   - 默认切换为 **`lean` 2-Tool 门面**（`read_game` 带 `ToolAnnotations(readOnlyHint=True)` + `play_actions` 批量动作/自动推进对话/附带状态），保留 `--profile legacy` / `PROBABLY_STOLEN_MCP_PROFILE=legacy` 开关兼容旧版 22 工具。
2. **`auto_player/rule_policy.py` & `watchdog.py`**：
   - 移除 `go_outside_confirm` 假阳性绕行，对接真实 `dayCounter`、`reputations`、`services`（`set_nightly_service` 自动开关保洁/保险）、`wildNetwork`（`buy_wild_upgrade` 按 ROI 表自动买升级）、`showcase.predictions`、`isUnsettled` 退避、单 Toggle `confront_item`、三类鉴宝精确公式自动算价、义体人严禁报警改走 `shooting_mode`+`shoot_client` 流程、违禁品通过 `move_item_nested` 自动移入 `smuggler_bay*` / `poster_toggle(pulled=false)` 合上海报。
3. **`auto_player/llm_policy.py` & `memory.py`**：
   - 系统提示词同步升级为 v1.0 动作集与 6 阶段 SOP；`RunMemory` 改用真实 `dayCounter` 作为主键，增加派系声望曲线、犯罪证据预警与展示柜客流命中率统计。
4. **`play_cli.py`**：
   - `status` 展示真实天数/星期、全派系真实声望、吸引力/垃圾/保险状态、夜间服务开关、Wild Network 可买升级、`secData` 证据条与嵌套容器摘要；新增 `services` / `wild` / `nested` 快捷子命令。

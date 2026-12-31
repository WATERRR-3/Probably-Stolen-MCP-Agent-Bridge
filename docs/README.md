# 《深空当铺 / Probably Stolen》全量源码规则审计与 v1.0 桥接架构文档索引

> **审计基准**：`Assembly-CSharp.dll`（Unity `2021.3.45f2` Mono，`GAME_VERSION = 1.0.2.2` / `VERSION 102-Rev2`，`ModScanner v6`）  
> **审计覆盖度**：全程序集 **1,007 个**非编译器生成顶层类型 100% 分类核验（**836 活跃类型** + **136 遗留 Space Looter 类型** + **35 空桩/死代码**），所有 C# API 绑定均经 `Unity.Burst.Cecil.dll` 静态 IL 核验为纯 `PUBLIC`（零反射、零线程、零文件 IO，仅 `network` 权限）。

---

## 文档总览（5 份核心文档）

| 序号 | 文档 | 角色 / 职责 | 核心内容摘要 |
|---:|---|---|---|
| **1** | [rules_core_economy.md](rules_core_economy.md) | 核心经济与循环规则手册 | 主菜单/开局配置/4 档难度/14 出身/52 特质；真实天数 `StoreStation.dayCounter` 与日循环状态机；13 项夜间服务（保洁/保险等）开关与费用公式；垃圾/涂鸦/吸引力阈值/被盗概率；~55 项 Wild Network 升级树与公开购入链；定价流水线与 6 种议价公式；6 派系 × 47 声望特权阈值；租金/按揭/营业许可/17 结局。 |
| **2** | [rules_clients_events_security.md](rules_clients_events_security.md) | 顾客、鉴宝、安保与事件手册 | 每日顾客生成流水线、27 个 `StoreClientList*`、17 种意图与 10 条拒收规则（含 `isRequireVariety`）；对话优先级与 `StoreResponse` 交互暂停机制；7 大检验品类、单 Toggle 真伪质询与 3 大鉴宝精准估价公式（机械手/肋排汉堡/等离子燃料）、4 级鉴宝师晋升与黑名单；安保通缉/犯罪档案 `SecData`/搜查与走私舱隐藏/贿赂/枪战与 Aug 义体人识别；17 项派系行动、世界事件、报纸、电话 6 号码、电脑委托、配给站、刮刮卡、黑市交换、夜生活与拾荒公式。 |
| **3** | [rules_items_machines_crafting.md](rules_items_machines_crafting.md) | 物品、容器与机器全量手册 | 全部 1,007 顶层类型 14 域清单（明确剔除 171 个遗留/空桩类）；`EmporiumEntry` 21+ 容器/固定位（含负 UID `-101/-102/-103`）；**`GraphUtils.TryAcceptAll` 剩余量返回值陷阱**；走私舱 3 型号藏匿与 `IsRootedInSmugglerBay` 源码缺陷；`GameItemFunc` 通用交互委托（100+ 拖放 / 91 激活）；全部 27 个 `Machine*` 类、10 种模组词条、v1/v2 损毁机器与拆解机；化学封装 8 配方、枪械 8 槽改装、红/蓝标签机伪标惩罚、自动售货/售水机、水产 RAS、水质与场景设施。 |
| **4** | [api_design_v1.md](api_design_v1.md) | v1.0 Mod HTTP 与 MCP 接口设计 | 16 大活跃子系统 v0.2.0 → v1.0 全覆盖矩阵与 171 死代码排除清单；ModScanner v6 安全的 C# PUBLIC 精确绑定计划；7 端点 HTTP v1.0 协议（`/health`、`/state`、`/containers/nested`、`/catalog`、`/logs`、`/action`、`/actions`）与 32+ 新增/修复动作；默认 `lean` 2 工具 MCP 门面（`read_game` + `play_actions`）；P0 → P3 分阶段实施路线图与验收闸门。 |
| **5** | [problems_and_agent_design.md](problems_and_agent_design.md) | 实盘 Bug 复盘与 AI Agent 架构设计 | 真实 Day 1–8 Fence 实盘 9 大 Bug 与摩擦点 IL 根因总表；Antigravity MCP 审批轰炸解决方案（12–16 次弹窗 → 1 次）；全游 10 大系统死锁/失败风险矩阵；双形态 AI Agent（直接 MCP + `auto_player`）6 阶段日夜标准 SOP、Wild Network 投资 ROI 排序、四层跨天记忆模型与 `< 1,800` tokens/决策预算控制。 |

---

## 推荐阅读路线

- **快速定位 Day 1–8 实盘 Bug 与解法**：先看 [problems_and_agent_design.md §1](problems_and_agent_design.md#1-实盘-day-18-bug-与摩擦点全景复盘根因--v10-根治方案) → 对照 [api_design_v1.md §1.2](api_design_v1.md#12-v020-实盘-day-18-缺陷与源码级根治清单)。
- **开发 C# 原生 Mod v1.0（按 P0 → P3 实施）**：以 [api_design_v1.md §3–§6](api_design_v1.md#3-modscanner-安全-c-public-api-精确绑定计划) 为蓝图，遇到具体字段/公式细节随时查阅对应 `rules_*.md` 的 PUBLIC / PRIVATE 标注。
- **开发 Python MCP Server / `auto_player` AI 策略**：以 [api_design_v1.md §4–§5](api_design_v1.md#4-统一-http-api-v10-协议规范) 核对接口契约，以 [problems_and_agent_design.md §2–§5](problems_and_agent_design.md#2-antigravity--mcp-客户端权限审批体验重构22-工具--精简双工具门面) 实现 2 工具门面、日夜 SOP 与防卡死策略。

---

## 高频关键源码踩坑速查（跨文档置顶）

| 陷阱 | 错误做法 | 正确 PUBLIC 做法 | 出处 |
|---|---|---|---|
| 读取当前第几天 | `StoreDate.GetDateToday()`（恒为 `null`） | `StoreStation.GetDayCounter()` & `dayCounter % 7` | `rules_core_economy.md §0, §2.1` |
| 读取派系声望 | `rep.strength` / `rep.influence`（恒为 `0`） | `rep.GetReputation()` / `rep.GetReputationExact()` | `rules_core_economy.md §0, §6.3` |
| 开关夜间保洁/保险 | 寻找 public Toggle 方法 | 直接改 `StoreService.isUsing` + `EndOfDayUIManager.RefreshUI()` | `rules_core_economy.md §0, §3.1` |
| 判断出门确认弹窗 | `MapUIManager.IsShowingGoOutsideConfirm()`（查的是后柜台物品数！） | `MapUIManager.Instance.confirmationPanel.activeSelf` | `rules_clients_events_security.md §6.6` |
| 移动物品判成功 | 把 `GraphUtils.TryAcceptAll(...) > 0` 当成功 | 返回值是**剩余未搬运数**！先判空，再算 `moved = req - remaining` | `rules_items_machines_crafting.md §2.3` |
| 判定物品藏在走私舱 | `item.IsRootedInSmugglerBay()`（漏掉 mini/mod） | `ContrabandHelper.IsConcealedFromInspection(item)` | `rules_items_machines_crafting.md §2.5` |
| 真伪质询勾选 Toggle | 同时勾多个 `toggle1..toggle5` | 源码覆写局部变量仅判最后一项，**永远只勾 1 个** | `rules_clients_events_security.md §3.2` |
| 应对义体人（Aug） | 按警铃 `report_client`（义体人直接逃跑！） | `EnterShootingMode()` → `CanShoot()` → `Shoot()` | `rules_clients_events_security.md §4.1, §4.4` |
| 触发物品交互/合成 | 调遗留 `CraftingRecipeManager` / `ItemUseBehaviour` | `source.Target(target)` / `item.ActivateSlotItem()`（`GameItemFunc`） | `rules_items_machines_crafting.md §3.4, §5.1` |
| 命名极易混淆类 | `StoreComputer` / `WaterLiquidHelper`（空类）、`Recorder`≠`Record` | `StorePC`+`PCUIManager`、`WaterHelper`、`Recorder`(对话) vs `Record`(犯罪) | `rules_items_machines_crafting.md §5.7, §5.8` |

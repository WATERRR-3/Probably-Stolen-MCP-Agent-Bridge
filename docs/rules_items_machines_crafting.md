# 《Probably Stolen（深空当铺）》物品、库存、机器与合成系统技术参考

> **验证基线**：`Assembly-CSharp.dll`（Unity `2021.3.45f2` Mono，`GAME_VERSION 1.0.2.2`，由 `Unity.Burst.Cecil.dll` 静态反编译 IL 全量核验）。
> **受众**：`mod-dev`（零反射、ModScanner 安全的 C# 桥接 Mod 开发）与 `mcp-agent`（游戏规则推理与工具设计）。
> **写法约定**：每个子系统统一拆分为 **(a) 精确游戏机制与数值规则**、**(b) 已验证的 PUBLIC C# 访问路径（零反射、ModScanner 安全）**、**(c) PRIVATE 字段与踩坑提示**。

---

## 目录

1. [全量 1,007 类型覆盖审计：活跃当铺系统 vs 遗留 Space Looter / 死代码](#1-全量-1007-类型覆盖审计活跃当铺系统-vs-遗留-space-looter--死代码)
2. [库存图、网格、嵌套容器与 `GraphUtils.TryAcceptAll`](#2-库存图网格嵌套容器与-graphutilstryacceptall)
3. [物品估值、标签、特征与交互行为](#3-物品估值标签特征与交互行为)
4. [全部 27 种机器（`Machine*`）、模组、供电与损毁机器](#4-全部-27-种机器machine模组供电与损毁机器)
5. [合成、枪械改装、标签机、自动售货与特色设施系统](#5-合成枪械改装标签机自动售货与特色设施系统)

---

## 1. 全量 1,007 类型覆盖审计：活跃当铺系统 vs 遗留 Space Looter / 死代码

### 1.1 总量与命名空间统计

通过 Cecil 遍历 `Assembly-CSharp.dll` 的 `MainModule.Types`（排除 `<Module>` 与编译器生成的 `<PrivateImplementationDetails>`，共 1,009 原始顶层项 → **1,007 个非编译器生成顶层类型**；含嵌套类总计 **1,239** 个类型）：

| 类型形态 | 数量 | 命名空间分布 | 数量 |
|---|---:|---|---:|
| `class` | 960 | 全局命名空间 `""` | 1,005 |
| `interface` | 22 | `Directory.Item.Behaviour.Target`（`TestTargetBehaviour`） | 1 |
| `enum` | 18 | `Febucci.UI.Examples`（`TAnimSoundWriter`） | 1 |
| `struct` | 7 | — | — |
| **合计** | **1,007** | **合计** | **1,007** |

### 1.2 功能域分布与活跃/遗留切分（14 域总计 = 1,007）

静态调用图可达性分析（以 `EmporiumEntry`、`PlayerStore`、`MainMenuUIController`、`ModLoader` 等当铺场景入口为根，排除 `GameMaster` 遗留根）结合目录注册与场景引用验证，可将全量 1,007 类型无重叠、无遗漏地划分为 **836 个活跃 Probably Stolen 类型（803 运行时 + 33 调试/编辑器工具）**、**136 个遗留 Space Looter 引擎类型** 与 **35 个未使用/空桩/第三方示例类型**：

| 域编号 | 功能域 | 数量 | 状态 |
|---|---|---:|---|
| **A01** | 当铺核心经济、声望、服务、野路子网络与开局配置 | 60 | 活跃 |
| **A02** | 顾客、对话、议价、以物易物与电话系统 | 79 | 活跃 |
| **A03** | 事件、安保、打烊后（Afterhour）、地图、剧情与远征 | 71 | 活跃 |
| **A04** | 库存图（Graph）、网格、槽位、展柜与容器系统 | 26 | 活跃 |
| **A05** | 物品实体、标签、特征、鉴定、违禁/赃物、目录与掉落表 | 123 | 活跃 |
| **A06** | 机器（26 活跃）、模组、供电、反应堆、漏斗与损毁机器 v2 | 74 | 活跃 |
| **A07** | 制药精炼、枪械改装/订单、标签机、自动售货与酿酒/磁带 | 42 | 活跃 |
| **A08** | 农业水培、水产养殖、水质液体、食品与畜牧生物 | 46 | 活跃 |
| **A09** | 店铺场景交互物、纸质书报（PaperUI）与游戏 UI 管理器 | 104 | 活跃 |
| **A10** | PixelUI 渲染引擎、CustomUI、平板框架（Tablet）与输入处理 | 64 | 活跃 |
| **A11** | 存档、本地化、音频、基础设施与官方 Mod 沙盒/扫描器 | 114 | 活跃 |
| **A12** | 调试面板、控制台命令与开发者可视化编辑器（含 `GunModEditor`/`PaperEditor*`） | 33 | 活跃（仅开发/调试） |
| **L01** | **遗留 Space Looter 太空拾荒原型引擎（不可达）** | 136 | **遗留不可达** |
| **L02** | **显式废弃目录、空 MonoBehaviour 桩、孤立代码与第三方示例** | 35 | **死代码/空桩** |
| **总计** | **全部非编译器生成顶层类型** | **1,007** | **836 活跃 / 171 非活跃** |

### 1.3 关键可达性核验结论（防误判指南）

1. **确认不可达的遗留 Space Looter 系统（切勿向其发起 API 调用）**：
   - `GameMaster`（旧版主循环，`current` 在当铺场景中永为 `null`）、`MenuScene`、`MenuManager`、`RaidScene`、`RaidManager`、`RaidAnimation`、`ShipScene`、`ShipManager`、`ShipHelper`、`TurnManager`、`Room`、`RoomFactory`、`Base`、`Station`、`StationGeneration`、`StationFeature`、`Schematic`、`SchematicCorridor`、`SchematicStandard`、`EnemyFactory`、`TraderFactory`、`StealPixelElement`、`TradeSheet`、`TiconderogaCharacters`、`Loadout`、`HumanCreature`、`Creature`、`Survival`、`AmenitiesManager`、`StationMachinery`、`StationMachinerieHelper`。
   - **旧版回合制战斗**：`CombatManager`、`CombatManagerMono`、`CombatMaster`、`CombatAI`、`CombatAIHelper`、`CombatParty`、`CombatEntity*`、`CombatEvent*`、`CombatLog`、`CombatEndedUIController`、`CombatAbility*`、`DirectoryCombat*`、`StandardCombatAbilityDirectory`、`PerkDirectory`、`PlayerAbilityItemDirectory`、`ExplosiveItemDirectory`、`ArmorItemDirectory`、`EquipmentDirectory`、`ConstructionItemDirectory`、`MeleeWeaponItemDirectory`、`TechnicianBackpackDirectory`/`TechnicianBackpackHelper`。
   - **旧版大地图与太空事件**：`OverworldPOI`、`OverworldSpace`、`OverworldStation`、`SpaceBattleHelper`、全部 23 个 `Space*Trigger`、3 个 `TraderStation*Trigger`、`NavigationHelper`、`NavDiskHelper`、`PropulsionHelper`、`HullHelper`、`MiningHelper`、`SalvageHelper`、`SalvageSystemHelper`。
   - **旧版通用合成/售货表**：`CraftingRecipeManager`、`CraftingHelper`（仅被 `UnusedDirectory` 引用）、`RecipeManager`、`VendingRecipeManager`、`CraftingRecipe`/`Crafting*Filter`/`RecipeSelectHandler`。
   - **旧版角色与搜刮背包**：`GameCharacterRaidInventory`、`GameCharacterItem`、`GCIHelper`、`CharacterItemDirectory`、`NpcCharacterItemDirectory`、`PlayerCharacterItemDirectory`。
2. **显式空桩/死代码（名称极易误导！）**：
   - `StoreComputer`：**完全空的 `MonoBehaviour`**！真实店铺电脑是 **`StorePC` + `PCUIManager`**。
   - `WaterLiquidHelper`：**完全空的 `Object` 类**！真实水质/液体逻辑在 **`WaterHelper`、`WaterFeatureHelper`、`WaterTankHelper`、`WaterTestHelper`、`Liquid`**。
   - `StoreDate`：`StoreDate.SetDateToday()` 全程 **0 调用者**，`StoreDate.today` 恒为 `null`；真实天数在 `StoreStation.Instance.dayCounter`。
   - `MachineMeatCulture`：`AutomaticMeatCultureLab()` 在全程序集 **0 外部调用者**，未注册到任何目录。
   - `LoanPanelUIManager`、`IntelUnusedHelper`：仅被 `UnusedDirectory`（198 个方法）引用。
   - `SceneSwitcher`：完全空的 `MonoBehaviour`。
   - `StoreClientListCommand`（0 调用者）、`StoreClientListProcurement`（仅内部闭合互相引用，无外部入口）、`StoreClientListUnused`（0 调用者）、`EventUnused`（0 调用者）、`EventListThreat`（0 调用者）。
   - `OrganDirectory`/`OrganBehavior`/`OrganHelper`、`ThingConstants`/`ThingContainer`/`MatterConstants`/`MatterData`/`MatterType`/`EnergyType`：早期器官/物质原型残余。
3. **名称看似“太空/旧版”但实际处于活跃态的系统（切勿误删！）**：
   - **`ShipSystemDirectory`**：**活跃！** 负责注册当铺核心容器 `storage_bay`、`storage_bay_large`、`storage_bay_gun`、`storage_bay_chem`、`makeshift_storage_bay`、`machine_bay`、`machine_bay_ext`、`smuggler_bay`、`smuggler_bay_mini`、`smuggler_bay_mod`、`hypertech_bay`、`dumping_ground_stash`。
   - **`MapUIManager`**：**活跃！** 控制打烊后大地图（Dumping Ground、Dr Jackson、Commissary、`TransitUI`）。
   - **`ReactorHelper` / `ReactorUpgradeGraph` / `ReactorUpgradeWindow`**：**活跃！** 被 `PlayerStore`、`EndOfDayUIManager`、`MachineRecharger`、`ModuleHelper`、`CurrentConverterHelper` 使用。
   - **`ExpeditionData` / `ExpeditionRun` / `ExpeditionLogEntry` / `Hireling` / `HirelingStatus`**：**活跃！** 被 `PlayerStore` 与 `StoreClient` 引用。
   - **`FuelUI`**：**活跃！** 被 `InspectionUIManager` 用于等离子电池（Plasma Cell）检查界面。
   - **`Arm`**：**活跃！** 被 `StoreUIManager` 控制机械臂表现。
   - **`RTSController` / `EmporiumRTSController`**：**活跃！** 被 `Interactable`、`InteractableUI`、`ItemFeatureUI` 引用。

### 1.4 全部 1,007 顶层类型完整分组清单

<details>
<summary>点击展开全部 14 域 × 1,007 顶层类型完整名录（100% 覆盖、无重复）</summary>

- **A01 当铺核心经济与开局（60）**：`AdvCalendarUIManager`, `CalendarDayElement`, `CalendarDecorationTab`, `CalendarEventElement`, `CustomDifficulty`, `Difficulty`, `DifficultyRules`, `DifficultySetting`, `EndOfDayTabletFrame`, `EndOfDayUIManager`, `GameEnding`, `NetworkElement`, `NetworkUpgrade`, `NetworkUpgradeLayout`, `NetworkUpgradeList`, `NewGameCheckbox`, `NewGameCommonButton`, `NewGameCustomDifficultyUI`, `NewGameData`, `NewGameDifficultyFrame`, `NewGameDifficultyUI`, `NewGamePanelFrame`, `NewGamePerksFrame`, `NewGamePerksUI`, `NewGamePerkTooltip`, `NewGameSpecializationFrame`, `NewGameSpecializationUI`, `NewGameStartedEvent`, `NewGameStyle`, `NewGameUIElements`, `NightLog`, `PerkElement`, `PerkIconEntry`, `PerkUIController`, `PlayerStore`, `ReputationElement`, `ReputationUIManager`, `RunSummaryUI`, `ServiceElement`, `SoldItem`, `StartingPerk`, `StartingPerkContent`, `StartingPerkElement`, `StartingPerkIconLoader`, `StartingPerkList`, `StartingPerkSelectedEvent`, `StartingScenario`, `StartOfDayUIManager`, `StoreCalendar`, `StoreReputation`, `StoreRequest`, `StoreService`, `StoreStation`, `WildNetworkFrame`, `WildNetworkSlot`, `WildNetworkStyle`, `WildNetworkUI`, `WildUIManager`, `WildUIOpenedEvent`, `WildUpgradePurchasedEvent`
- **A02 顾客、对话、议价与电话（79）**：`BargainButton`, `BargainPanelDock`, `BargainPanelFrame`, `BargainType`, `BargainUIManager`, `BarterCondition`, `BarterHelper`, `BarterOffer`, `BarterOfferList`, `BarterResult`, `ClientCanExposeFunc`, `ClienteleUIManager`, `ClientSpriteVariety`, `ContactElement`, `DialogBubbleClickAdvance`, `DialogBubbleList`, `DialogBubbleScaler`, `DialogBubbleWidth`, `DialogChoiceBubble`, `DialogSettingUIManager`, `Dialogue`, `DialoguePhoneUIManager`, `DialogUIManager`, `ExchangeBarter`, `ExchangeElement`, `ExchangeList`, `ExchangeManager`, `ExchangeUIManager`, `GenericClientMono`, `NegociationData`, `NegociationElement`, `NegociationTarget`, `NegociationUIManager`, `NegotiationTabletFrame`, `PhoneBookUIManager`, `PhoneButton`, `PhoneClientList`, `PhoneDialogList`, `PhoneUIManager`, `QuickChooseHandler`, `RandomClientPool`, `ResponseList`, `StoreClient`, `StoreClientCounter`, `StoreClientData`, `StoreClientDialogList`, `StoreClienteleDisplay`, `StoreClientFactionSetup`, `StoreClientInstance`, `StoreClientList`, `StoreClientListAppraisal`, `StoreClientListBarter`, `StoreClientListCartel`, `StoreClientListChurch`, `StoreClientListDict`, `StoreClientListEvent`, `StoreClientListGun`, `StoreClientListInformation`, `StoreClientListInformationDialog`, `StoreClientListMinor`, `StoreClientListMorning`, `StoreClientListRev`, `StoreClientListSecurity`, `StoreClientListShortage`, `StoreClientListSpec`, `StoreClientListStory`, `StoreClientListSupplier`, `StoreClientListSurplus`, `StoreClientListTier`, `StoreClientListTierSubstance`, `StoreClientListTierWeapon`, `StoreClientListWanted`, `StoreClientListWater`, `StoreClientManager`, `StoreClientMono`, `StoreClientUniqueList`, `StorePhoneClient`, `StorePhoneObject`, `StoreResponse`
- **A03 事件、安保、打烊后与剧情（71）**：`AfterhourActiveEvent`, `AfterhourEffect`, `AfterhourEffectPolarity`, `AfterhourEventDefinition`, `AfterhourEvents`, `AfterhourEventTone`, `AfterhourLocation`, `AfterhourLocationState`, `AfterhourWeekday`, `BusinessPermitBoughtEvent`, `CommissaryData`, `CommissaryElement`, `CommissaryItemData`, `CommissaryLocation`, `CommissaryUIManager`, `ConfrontEvent`, `CustomerReportedEvent`, `DelegateAfterhourLocation`, `DrJacksonLocation`, `DumpingGroundLocation`, `EscapeUIManager`, `EventListCosmetic`, `EventListInnate`, `EventListNormal`, `EventListSpecial`, `EventListUnique`, `ExpeditionData`, `ExpeditionLogEntry`, `ExpeditionOutcome`, `ExpeditionPayment`, `ExpeditionRun`, `GameExitEvent`, `GameOverEvent`, `HealthData`, `Hireling`, `HirelingStatus`, `LeaveToMainMenuEvent`, `LoadGameEvent`, `MapUIManager`, `OnInspectedEvent`, `OnSleepEvent`, `OperationListBM`, `OperationListLL`, `OperationListRev`, `OperationListSec`, `OperationListUL`, `PriorityTrigger`, `ProcurementData`, `RecorderUIManager`, `RecordUIManager`, `SecData`, `SecuritySlip`, `SerpicoStoryline`, `StoreEvent`, `StoreEventActionDict`, `StoreEventBlueprint`, `StoreEventManager`, `StoreRecorder`, `StoreSecButton`, `StoryHelper`, `StorylineSchedule`, `TransitCardView`, `TransitClickSwallow`, `TransitFrame`, `TransitHoverRelay`, `TransitStyle`, `TransitUI`, `VanillaAfterhourEvents`, `WantedElement`, `WantedNotReportedEvent`, `WantedUIManager`
- **A04 库存图、网格与容器（26）**：`ContainerHelper`, `ContainerItemDirectory`, `EmporiumEntry`, `GameGridInventory`, `GameGridScrollableInventory`, `GameInventory`, `GameInventoryFunc`, `GameSlotInventory`, `GraphHandler`, `GraphNodeStorage`, `GraphNodeWindow`, `GraphUtils`, `GridShape`, `GridShapeBuilder`, `HiddenStashHelper`, `InventorySortHelper`, `ItemShapeModifier`, `OutOfStockSignHelper`, `SecuredContainerHelper`, `ShipSystemDirectory`, `ShowcaseHelper`, `SlotMarker`, `StockPageHelper`, `StorageExpansionHelper`, `ToolboxHelper`, `WindowsHandler`
- **A05 物品实体、标签、特征、目录与鉴定（123）**：`AmenitiesItemDirectory`, `AppHandHelper`, `AppHandUI`, `AppraisalGuildInteractionEvent`, `AppraisalHelper`, `AppraisalItemRegistry`, `AppraisalItemsWindow`, `AppraisalItemType`, `AppraisalRankHelper`, `AppraisalSentEvent`, `AppraisalServiceHelper`, `AugHelper`, `AugScanner`, `BlackLampHelper`, `BookHelper`, `CigaretteUI`, `ContrabandHelper`, ``Directory`1``, `DirectoryEntry`, `DirectoryMaster`, `DirectoryUtils`, `DropDirectory`, `Drops`, `DropTable`, `DropTableDirectory`, `DropTableFournitureDirectory`, `DropTableItem`, `DurabilityHelper`, `EffectHelper`, `EquipmentHelper`, `FuelUI`, `FurnitureItemDirectory`, `GameItem`, `GameItemElement`, `GameItemFunc`, `GeneralHelper`, `HackedKeycardHelper`, `InjectorUI`, `InsBerryUI`, `InsCigaretteHelper`, `InsInjectorHelper`, `InspectableHelper`, `InspectionBribeEvent`, `InspectionUIManager`, `InspectorArrivedEvent`, `InsStampHelper`, `IntelHelper`, `ItemBehaviourManager`, `ItemCategory`, `ItemCondition`, `ItemConditionActionList`, `ItemConditionList`, `ItemContextHandler`, `ItemDefaultActivateHandler`, `ItemDirectory`, `ItemFeature`, `ItemFeatureHelper`, `ItemFeatureList`, `ItemFeatureUI`, `ItemInsertRemoveBehaviour`, `ItemMouseDoubleClickHandler`, `ItemMouseDragHandler`, `ItemMouseHandler`, `ItemMultiSelectHandler`, `ItemOfInterestAcquisitionEvent`, `ItemPinHelper`, `ItemQuickTransferAltHandler`, `ItemQuickTransferAltHandler1`, `ItemQuickTransferHandler`, `ItemSelectHandler`, `ItemSpawner`, `ItemSpawnerHiddenList`, `ItemSpriteModifier`, `ItemStateModifier`, `ItemTargetBehaviour`, `ItemTooltipHandler`, `ItemTypeUIElement`, `ItemUseBehaviour`, `KeyItemDirectory`, `LockHelper`, `LootEntry`, `LootRegistry`, `LootRollContext`, `LootTable`, `LotteryHelper`, `LouBombHelper`, `LouOperativeHelper`, `LouToyBoxHelper`, `MaterialDirectory`, `MedsItemDirectory`, `MindReprogrammerHelper`, `MiscItemDirectory`, `PermitHelper`, `PlasmaHelper`, `PreBuiltItemHelper`, `PriceHelper`, `ReloadDirectory`, `RibwichUI`, `ScavHelper`, `ScratcherHelper`, `ScratcherUIManager`, `ScratchFlake`, `ScratchInput`, `ScratchMaskInit`, `ShareholderHelper`, `Shotgun`, `SpecialistHelper`, `StampUI`, `StolenHelper`, `TableEntry`, `TableGroup`, `TableGroupEntry`, `TableGroupMaster`, `TableMaster`, `TagElement`, `TagState`, `TagSystem`, `ToggleAppearanceHelper`, `ToolDirectory`, `TypeHelper`, `UniqueItemHelper`, `UseCountHelper`, `XmasHelper`
- **A06 机器、模组、供电与损毁机器（74）**：`AmmoPressHelper`, `CurrentConverterHelper`, `DeconstructorHelper`, `GutterflowPressHelper`, `HopperHelper`, `HypertechBatteryHelper`, `MachineAlarm`, `MachineAmmoPress`, `MachineAutoButcher`, `MachineBlender`, `MachineBottlePrinter`, `MachineBrokenHelper`, `MachineCassettePlayer`, `MachineChemFinisher`, `MachineDealMaker`, `MachineDeconstructor`, `MachineDesequencer`, `MachineDnaManipulator`, `MachineEvaporator`, `MachineFeedDispenser`, `MachineFridge`, `MachineFurnace`, `MachineHeatingPlate`, `MachineHelper`, `MachineHydroponic`, `MachineMoistureFarm`, `MachinePrinter`, `MachineProgressHelper`, `MachineProjector`, `MachinePurifier`, `MachineRAS`, `MachineRecharger`, `MachineRecycler`, `MachineryButton`, `MachineryContainer`, `MachineryContainerUtils`, `MachineryHelper`, `MachineryIntake`, `MachineryLabel`, `MachineryPanel`, `MachineryPanelRow`, `MachineryProgressBar`, `MachineryRadioButton`, `MachineryRadioGroup`, `MachineryRadioList`, `MachineryRangeSlider`, `MachineryRaycastHoles`, `MachinerySlider`, `MachineryStack`, `MachineryStorageOwner`, `MachineryStyle`, `MachineryTabs`, `MachineryText`, `MachineryWidget`, `MachineStorageCoordinator`, `MachineTurboBoosterAdv`, `MachineWineRack`, `MaterialCompactorHelper`, `ModuleDirectory`, `ModuleEffectHelper`, `ModuleHelper`, `ModuleProgrammerHelper`, `PowerHelper`, `ReactorHelper`, `ReactorUpgradeGraph`, `ReactorUpgradeWindow`, `RecyclerHelper`, `RepackagerHelper`, `RuinedMachineDirectory`, `RuinedMachineHelper`, `RuinedMachineLayout`, `RuinedMachineLayoutAnalysis`, `RuinedMachineLayoutEntry`, `RuinedMachineLayouts`
- **A07 制药精炼、枪械改装、标签机、售货与酒/磁带（42）**：`AmmoBoxHelper`, `CassetteHelper`, `ChemFinishElement`, `ChemFinisherRecipe`, `ChemFinisherUIManager`, `ChemicalCompositionHelper`, `ChemicalFeedbackHelper`, `ChemicalHelper`, `ChemicalProductHelper`, `ChemScannerEffect`, `ChemScannerUIManager`, `GunFactory`, `GunFrameHelper`, `GunHelper`, `GunModDirectory`, `GunModEditorStage`, `GunModFit`, `GunModGunRule`, `GunModHelper`, `GunModPlacement`, `GunModPlacementFile`, `GunModPlacements`, `GunmodPosition`, `GunOrderData`, `GunOrderItemReward`, `GunOrderRequirement`, `GunsItemDirectory`, `IngotPurityHelper`, `LabelerBlueUIManager`, `LabelerElement`, `LabelerHelper`, `LabelerUIManager`, `PipetteHelper`, `PreBuildChemHelper`, `PrecisionToolHelper`, `ProgrammableChipHelper`, `StoreVendingFountain`, `StoreVendingMachine`, `VendingFountainHelper`, `VendingMachineHelper`, `WineDirectory`, `WineHelper`
- **A08 农业、水产、水质、食品与畜牧（46）**：`AgableHelper`, `AnimalCage`, `AnimalMarkHelper`, `AnimalSpecies`, `AquacultureHelper`, `AquacultureItems`, `ConsumableHelper`, `DebrisHelper`, `FishDiet`, `FishSpecies`, `FishStage`, `FoodItemDirectory`, `FoodItemHelper`, `GeneticHelper`, `GutterflowPelletHelper`, `HusbandryDirectory`, `HusbandryHelper`, `HydroponicDirectory`, `HydroponicHelper`, `IndustrialFishFeedHelper`, `Liquid`, `LiquidContainerHelper`, `LiquidLuckHelper`, `PlantAnalyserUIManager`, `PlantDefinition`, `PlantGeneticsHelper`, `PlantGeneticsText`, `PlantHarvest`, `PlantHarvestContext`, `PlantList`, `PlantRegistry`, `PlantStat`, `PlantTrait`, `PlantTraitContext`, `PlantTraitList`, `PlantTraitRegistry`, `PlantWaterQuality`, `RatTrap`, `RibwichHelper`, `WaterFeatureHelper`, `WaterHelper`, `WaterPremadeHelper`, `WaterScannerUIManager`, `WaterStripUIManager`, `WaterTankHelper`, `WaterTestHelper`
- **A09 店铺设施、纸质书报与游戏 UI（104）**：`Arm`, `BannerLocationElement`, `BetaNotice`, `CommonTooltipHelper`, `ConfirmPanelUIManager`, `CounterMoveChild`, `CreditsFrame`, `CreditsUI`, `CustomUIAfterhourEventsPanel`, `CustomUIManager`, `EmporiumRTSController`, `EmporiumScreen`, `FeedbackBox`, `GameOptionUIManager`, `GameOverUIManager`, `GenericConfirmationUIManager`, `HandnoteUIManager`, `HighlightManager`, `IdleAnimator`, `Interactable`, `InteractableUI`, `LoadGameFrame`, `LoadGameUI`, `LogUIManager`, `MagnifyingGlassMono`, `MainMenuUIController`, `MultiPageUIManager`, `NewsPaper`, `NewsUIElement`, `NewsUIManager`, `NotebookElement`, `NotebookUIManager`, `PaperAction`, `PaperAssetCatalog`, `PaperAssets`, `PaperBookData`, `PaperBookRegistry`, `PaperElementData`, `PaperElementType`, `PaperImageFit`, `PaperItemData`, `PaperJson`, `PaperLineArrow`, `PaperPageData`, `PaperPanelFocusStamp`, `PaperSpriteEffects`, `PaperStarters`, `PaperTemplateData`, `PaperTextStyle`, `PaperUI`, `PaperUIManager`, `PaperUIPanel`, `PCUIManager`, `RepublicLogoUIManager`, `RTSController`, `SplashTextManager`, `StoreBedroll`, `StoreBell`, `StoreBookData`, `StoreCreditDisplay`, `StoreDecoration`, `StoreDecorationCatalog`, `StoreDecorationDefinition`, `StoreDecorationHelper`, `StoreDecorationIdAttribute`, `StoreDismissButton`, `StoreDoor`, `StoreGlass`, `StoreLamp`, `StoreMagnifyingGlass`, `StoreMagnifyingWindow`, `StoreNotebook`, `StoreOperationManager`, `StorePC`, `StorePhysical`, `StorePoster`, `StorePosterCatalog`, `StorePosterDefinition`, `StorePosterHelper`, `StoreReputationPerk`, `StoreRequestElement`, `StoreRequestList`, `StoreScale`, `StoreServiceSheet`, `StoreShutterButton`, `StoreSoundPlayer`, `StoreTablet`, `StoreTransferButton`, `StoreUI`, `StoreUIManager`, `StoreUISounds`, `TextBubble`, `TMPIconHover`, `TooltipContainer`, `TooltipInterface`, `TooltipListener`, `TooltipManager`, `TooltipUseHelper`, `TutorialUIManager`, `TypeElement`, `UIController`, `Walker`, `WalkerManager`, `ZoomFollower`
- **A10 PixelUI 引擎、CustomUI、平板与输入（64）**：`AdvancedContentSizeFitter`, `AdvancedHorizontalFlowLayoutGroup`, `AdvancedHorizontalLayoutGroup`, `AdvButtonElement`, `ButtonElement`, `ButtonTextColor`, `Cancelable`, `ColoredPixelElement`, `Confirmable`, `CustomEventHandler`, `CustomUIBuilder`, `CustomUICanvasAnchor`, `CustomUIDragForwarder`, `CustomUIElement`, `CustomUIItemSpawner`, `CustomUIMachineryStyle`, `CustomUIProgressBar`, `CustomUITooltipTrigger`, `CustomUIWindow`, `CustomUIWindowFrame`, `EmptyAction`, `EmptyActionHandler`, `EmptyPixelElement`, `GridPixelElement`, `HorizontalStackPixelElement`, `IClickable`, `IControlable`, `IDoubleClickable`, `IHoldClickable`, `IndicatorElement`, `InputActionHandler`, `InputActionManager`, `IPointerDoubleClickHandler`, `MultiEventHandler`, `PixelElement`, `PixelPerfectHorizontalLayoutGroup`, `PixelWindow`, `PushButtonElement`, `RefineFlowLayoutGroup`, `RichTableBuilder`, `RichText`, `RichTextBuilder`, `RichTextElement`, `RichTextGenerator`, `ScrollableRichTextElement`, `ScrollElement`, `SelectableButtonElement`, `SelectableElement`, `SelectableElementHandler`, `SpritePixelElement`, `TabletButton`, `TabletCheckbox`, `TabletFrame`, `TabletListRow`, `TabletScrollRect`, `TabletSkin`, `TabletStyle`, `TabletTooltipTrigger`, `TabletUI`, `TreeNodeRender`, `UIDragHandler`, `UIFamilyLayer`, `UIHelper`, `WindowStyle`
- **A11 存档、本地化、音频、基础设施与 Mod 体系（114）**：`AchievementTracker`, `ActionQueue`, `AnimationUtils`, `AudioAsset`, `AudioDirectory`, `AudioHelper`, `AudioManager`, `AutosaveHelper`, `BetaGenerator`, `BoxMullerGenerator`, `ConfigEntry`, ``ConfigEntry`1``, `ConstHelper`, `CultureBootstrap`, `CustomGameAction`, `DelayedAnimatorEnable`, ``Deque`1``, `DropdownLocalizer`, `EmporiumAnalytics`, `EmporiumAudioPlayer`, `EmporiumOption`, `FontLoader`, `GameAction`, `GameOptionRegistry`, `IconProvider`, ``IDeque`1``, `IMod`, `IntExtensions`, `InvokeFuncExtensions`, `ItemGameAction`, `KeyBindHelper`, `LetterboxBars`, `LetterboxManager`, `LoadedMod`, `LocalizedLines`, `LocalObjectEnabler`, `LocGenderHelper`, `LocHelper`, `LocSmartStringHelper`, `LogWriter`, `ModBuild`, `ModCapability`, `ModConfig`, `ModConfigWindow`, `ModElement`, `ModEnableCheck`, `ModEnablePromptUI`, `ModFingerprint`, `ModGameVersion`, `ModGuardHit`, `ModHelper`, `ModHook`, `ModInternal`, `ModItemDirectory`, `ModListVerdict`, `ModLoader`, `ModLog`, `ModLootEntryJson`, `ModLootFile`, `ModLootFileJson`, `ModLootListJson`, `ModLootPatchJson`, `ModManifest`, `ModMonitor`, `ModReflect`, `ModReflectAccessException`, `ModRefusalUI`, `ModRestrictedAttribute`, `ModRowHoverTooltip`, `ModScanFinding`, `ModScanner`, `ModScanResult`, `ModSoundSamples`, `ModSource`, `ModSourceHelper`, `ModSteamAuth`, `ModSteamGuard`, `ModSteamRules`, `ModSteamUse`, `ModTrust`, `ModTrustList`, `ModTrustRecord`, `ModTrustState`, `ModUIManager`, `ModWarningUI`, `ModWindowControl`, `ModWindowRect`, `ModWorkshop`, `RenderHandler`, `ResolutionLocalizer`, `RNG`, `RunStats`, `SaveFiles`, `SaveHistoryEntry`, `SaveItemNode`, `SaveManager`, `SavePreviewData`, `SaveSlotElement`, `SaveState`, `SaveUIManager`, `ScriptFontSwap`, `SimpleAnimator`, `SimpleSpriteAnimator`, `SmoothMouseMovement`, `SpriteAnimationHelper`, `SpriteAnimationManager`, `SpriteDict`, `SpriteHelper`, `StallWatchdog`, `SteamManager`, `TMPInputFieldLocalizer`, `TMPLocalizer`, `UISettings`, `VerboseLog`
- **A12 调试面板与开发编辑器（33）**：`AfterhourDebug`, `AppraisalDebug`, `ArmorDebug`, `AutosaveDebug`, `CustomUIDebugPanel`, `CustomUIDebugWindows`, `Debug`, `DebugHandler`, `DebugOwnershipToggleMode`, `DebugPanel`, `DevConsoleFonts`, `DevConsoleStripper`, `DevMode`, `DevTools`, `GunModEditor`, `GunOrderDebug`, `LocSmartStringDebug`, `LootDebug`, `ModSecurityDebug`, `PaperDebugCommands`, `PaperEditor`, `PaperEditorFiles`, `PaperEditorHistory`, `PaperEditorInspect`, `PaperEditorOverlay`, `PaperEditorSpritePicker`, `PaperEditorValidation`, `PaperEditorWindow`, `StoreDebugBell`, `StoreDecorationDebug`, `StorePosterDebug`, `TutorialDebug`, `XmasDebug`
- **L01 遗留 Space Looter 引擎（136，不可达）**：`AbilityItemHelper`, `AmenitiesManager`, `ArmorHelper`, `ArmorItemDirectory`, `Base`, `CanteenHelper`, `CharacterGameAction`, `CharacterItemDirectory`, `CombatAbility`, `CombatAbilityDirectory`, `CombatAbilityEffect`, `CombatAbilityEffectDirectory`, `CombatAbilityEffectInstantDirectory`, `CombatAbilityEffectPermanentDirectory`, `CombatAbilityEffectStandardDirectory`, `CombatAI`, `CombatAIHelper`, `CombatEndedUIController`, `CombatEntity`, `CombatEntityBuilder`, `CombatEntityStat`, `CombatEvent`, `CombatEventHandler`, `CombatLog`, `CombatManager`, `CombatManagerMono`, `CombatMaster`, `CombatParty`, `ConstructionItemDirectory`, `CorporateSheet`, `CraftingCustomFilter`, `CraftingFilter`, `CraftingIdentifierFilter`, `CraftingRecipe`, `CraftingRecipeManager`, `CraftingTagsFilter`, `Creature`, `DialogueHandler`, `DirectoryCombatAbilityEffect`, `DirectoryCombatAI`, `DirectoryCombatEntity`, `DirectoryCombatEvent`, `EnemyFactory`, `EquipmentDirectory`, `EventData`, `EventTrigger`, `EventTriggerManager`, `ExplosiveItemDirectory`, `FactionStatus`, `FactionStatusList`, `GameCharacterItem`, `GameCharacterRaidInventory`, `GameMaster`, `GCIHelper`, `HullHelper`, `HumanCreature`, `IngesterHelper`, `LevelListLoot`, `Loadout`, `MedicalHelper`, `MeleeWeaponItemDirectory`, `MenuManager`, `MenuScene`, `MetaHelper`, `MiningHelper`, `NavDiskHelper`, `NavigationHelper`, `NpcCharacterItemDirectory`, `OverlayHandler`, `OverlayHelper`, `OverworldPOI`, `OverworldSpace`, `OverworldStation`, `PerkDirectory`, `PlayerAbilityItemDirectory`, `PlayerCharacterItemDirectory`, `PropulsionHelper`, `RaidAnimation`, `RaidManager`, `RaidScene`, `RecipeManager`, `RecipeSelectHandler`, `Room`, `RoomFactory`, `SalvageHelper`, `SalvageSystemHelper`, `Scenario`, `Schematic`, `SchematicCorridor`, `SchematicStandard`, `ShipHelper`, `ShipItemDirectory`, `ShipManager`, `ShipScene`, `SpaceAsteroidTrigger`, `SpaceBanditTrigger`, `SpaceBattleHelper`, `SpaceBattleTrigger`, `SpaceButcherTrigger`, `SpaceCargoConvoyTrigger`, `SpaceCargoPodTrigger`, `SpaceDebrisFieldTrigger`, `SpaceDistressSignalFakeTrigger`, `SpaceDistressSignalTrigger`, `SpaceDrugShipTrigger`, `SpaceExampleTrigger`, `SpaceFuelTankerTrigger`, `SpaceGhostShipTrigger`, `SpaceMedicTrigger`, `SpaceMerchantTrigger`, `SpaceMiningShipTrigger`, `SpaceNavySupplyTrigger`, `SpaceNutrifruitShopTrigger`, `SpaceRefugeeTrigger`, `SpaceRepairShipTrigger`, `SpaceSalvageShipTrigger`, `SpaceScalperTrigger`, `SpaceSpaTrigger`, `StandardCombatAbilityDirectory`, `Station`, `StationFeature`, `StationGeneration`, `StationMachinerieHelper`, `StationMachinery`, `StealPixelElement`, `Survival`, `TechnicianBackpackDirectory`, `TechnicianBackpackHelper`, `TiconderogaCharacters`, `TraderFactory`, `TraderStationBlockadeTrigger`, `TraderStationFreeportTrigger`, `TraderStationInspectionTrigger`, `TradeSheet`, `TurnManager`, `VendingRecipeManager`
- **L02 废弃目录、空桩、孤立类与第三方示例（35）**：`AppGemstoneHelper`, `AppNavHelper`, `CraftingHelper`, `Directory.Item.Behaviour.Target.TestTargetBehaviour`, `EnergyType`, `EventListThreat`, `EventUnused`, `Febucci.UI.Examples.TAnimSoundWriter`, `IntelUnusedHelper`, `LoanPanelUIManager`, `MachineMeatCulture`, `MatterConstants`, `MatterData`, `MatterType`, `NegociationHelper`, `NewBehaviourScript`, `OrganBehavior`, `OrganDirectory`, `OrganHelper`, `SceneSwitcher`, `SpaceInvadersText`, `StaticClass`, `StoreClientItem`, `StoreClientListCommand`, `StoreClientListProcurement`, `StoreClientListUnused`, `StoreComputer`, `StoreDate`, `TestCoinEventTrigger`, `TestTraderStationEventTrigger`, `ThingConstants`, `ThingContainer`, `TutorialTrigger`, `UnusedDirectory`, `WaterLiquidHelper`

</details>

---

## 2. 库存图、网格、嵌套容器与 `GraphUtils.TryAcceptAll`

### 2.1 `EmporiumEntry.Instance` 全部库存与槽位全景图

#### (a) 精确游戏机制与规则
`EmporiumEntry` 是当铺场景的核心容器与窗口宿主。所有库存节点实现 `GraphNodeStorage` 接口（分为多格二维网格 `GameGridInventory` 与单物品槽 `GameSlotInventory`）。全量库存清单如下（尺寸全部由 `EmporiumEntry.Start()` IL 验证）：

| 成员名（`EmporiumEntry.Instance.*`） | 类型 | 初始尺寸 / 升级尺寸 | 用途与特殊规则 |
|---|---|---|---|
| `invElement` | `GameGridInventory`（pub get/set） | **24×10**（`SetSmallInv` 可缩为 Ascetic 苦行尺寸） | 玩家后屋主仓库；`mayInventoryAddItemFunc = CanInsertIntoPlayerInventories`（仅允许 `GeneralHelper.IsItemOwned(item)`）；增删触发 `PlayerStore.AddedItemToMainInvArea` / `RemovedItemToMainInvArea`。 |
| `showcaseElement` | `GameGridInventory`（pub get） | **7×5** → I 级 **8×6** → II 级 **9×7** | 橱窗展柜；仅允许已拥有物品；增删触发 `AddedItemToDisplayCase`（`onSlotAddItemLateFunc`）/ `RemovedItemToDisplayCase`。决定次日特殊客流预测（详见 2.5）。 |
| `frontInvinvElement` | `GameGridInventory`（pub get） | **18×4**（`ExpandFrontCounterGrid` → **14×21**） | 柜台客侧（顾客放物/交货区）；`slotPriority = 8`（其余多为 `4`）；在户外（`MapUIManager.Instance.IsOutside`）禁止放入核废料等危险废物（`IsHazardousWaste`）；增删触发 `AddedItemToClientArea` / `RemovedItemToClientArea`。 |
| `backInvinvElement` | `GameGridInventory`（pub get） | **18×4**，`identifier = "backInv"` | 柜台店主侧（成交估价/零售加价区）；户外禁止放危险废物；增删触发 `AddedItemToWeightedArea` / `RemovedItemToWeightedArea`。位于此处的玩家物品满足 `GameItem.IsRootedInBackInv()`，启用零售加价（Markup）。 |
| `backInvinvElementCounter` | `GameGridInventory`（pub get） | **18×4** | 副后柜台网格（与 `backInvinvElement` 并存用于界面切换/交换）。 |
| `hiddenElement` | `GameGridInventory`（pub get） | **2×2** | 墙上海报（`StorePoster`）后的暗格；仅允许已拥有物品；放入的物品自动打上 `ITEM_HIDDEN_TAG`，取出时（`onSlotRemoveItemEndFunc`）除非该物品是走私舱（`IsSmugglerBay`）否则自动清除 `ITEM_HIDDEN_TAG`。**安检仅在 `StorePoster.Instance.isPulled == true` 时才会搜索暗格！** |
| `docInvElement` / `dossier` | `GameSlotInventory` / `GameItem` | 1 槽，内含 `dossier`（`uniqueId = -101`；升级后内网格 **17×10**） | 档案夹固定位，专门存放纸质文件、蓝图、账单、许可证等。`UpgradeDossier()` 升级其内部 `contentWindow` 为 17×10。 |
| `trashInvElement` / `trashcan` / `trashcanInvElement` | `GameSlotInventory` / `GameItem` / `GameGridInventory` | 1 槽，内含 `trashcan`（`uniqueId = -102`；升级后 **17×10**） | 垃圾桶。`trashcanInvElement` 是垃圾桶内部网格快捷引用。**安检注意**：非懒散型安检员（`personality != 2`）会搜查 `trashInvElement`！ |
| `drainInvElement` / `drain` | `GameSlotInventory` / `GameItem` | 1 槽，内含 `drain` | 地漏固定位（用于倾倒液体容器、清洗等交互）。 |
| `faucetElement` / `faucet` | `GameSlotInventory` / `GameItem` | 1 槽，内含 `faucet` | 水龙头固定位（由 `RUSTWATER_TAP` / `GUTTERFLOW_TAP` 解锁，`IsWaterTapUnlocked()`）。 |
| `cassettePlayerElement` / `cassettePlayer` | `GameSlotInventory` / `GameItem` | 1 槽，内含 `cassettePlayer`（`uniqueId = -103`） | 磁带播放器固定位（详见 4.2 `MachineCassettePlayer`）。 |
| `vendingMachineElement` | `GameSlotInventory`（pub get） | 1 槽，解锁后放 `vending_machine` | 自动售货机固定位（与场景物体 `StoreVendingMachine` 联动）。 |
| `vendingFountainElement` | `GameSlotInventory`（pub get） | 1 槽，解锁后放 `vending_fountain` | 自动售水机固定位（与场景物体 `StoreVendingFountain` 联动）。 |
| `stashHolderElement` | `GameGridInventory`（pub get） | 隐藏暂存网格 | 玩家不在垃圾场（Dumping Ground）时用于暂存 `dumping_ground_stash`（8×8 容器）的后端锚点。 |
| `posterHolderElement` | `GameGridInventory`（pub get） | **10×10** | 存放店内海报/墙面装饰品的后端库存。 |
| `hirelingInv` | `GameGridInventory`（pub field） | **10×10** | 雇员/远征库存。 |
| `bazarLeftinvElement` | `GameGridInventory`（pub get） | **24×4** | 集市/户外左侧交易网格。 |
| `afterhourInventory` + 3 个口袋槽 | `GameGridInventory` + 3× `GameSlotInventory` | 地面网格 + `afterhourPocketSlotInvLeft` / `afterhourPocketSlotInvBackpack` / `afterhourPocketSlotInvRight` | 打烊后外出（垃圾场/杰克逊诊所/小卖部）使用的地面与随身口袋；中槽仅接受背包（`BACKPACK_TAG`）。返回店铺调用 `TransferAfterhourToInv`。 |
| `soldElement` | `GameGridInventory`（pub get） | **50×50**（隐藏） | 存放已售出物品的克隆/留档，供售后反馈、退货或 `GetItemFromSoldElement(uniqueId)` 检索。 |
| `responseInventory` / `responseInventoryClosable` | `GameGridInventory`（pub field） | 动态选项网格 | 对话选项弹窗的“物品化选项”承载网格；点击即执行 `choices` 对应 `Action`。 |
| `swapBufferElement` | `GameSlotInventory`（pub get） | 隐藏 1 槽，`mayInventoryAddItemFunc = true` | 专供 `GraphUtils.SwapItemsInPlace(source, target)` 临时周转的无限制单槽。 |

#### (b) 已验证的 PUBLIC C# 访问路径
- 单例：`EmporiumEntry.Instance`
- 所有库存属性均 `public get`：`invElement`、`showcaseElement`、`frontInvinvElement`、`backInvinvElement`、`backInvinvElementCounter`、`hiddenElement`、`docInvElement`、`trashInvElement`、`trashcanInvElement`、`drainInvElement`、`faucetElement`、`cassettePlayerElement`、`vendingMachineElement`、`vendingFountainElement`、`stashHolderElement`、`posterHolderElement`、`soldElement`、`bazarLeftinvElement`、`swapBufferElement`；以及 `public` 字段 `afterhourInventory`、`afterhourPocketSlotInvLeft/Backpack/Right`、`hirelingInv`、`responseInventory`、`responseInventoryClosable`。
- 常用公共查询与流转方法：
  - `GetAllOwnedItems(bool isBurglary = false, bool includeAfterhour = false)`：递归收集玩家全部已拥有物品。
  - `GetAllOwnedItemsShallow(bool isBurglary = false)`：仅浅层顶格物品。
  - `GetAllNonOwnedItem()`、`GetNonOwnedItemsBack()`、`GetOwnedItemsBack()`、`GetAllItems()`、`FindItemByUniqueID(int id)`、`GetItemCountById(string id)`、`HaveItem(string identifier, bool ownedOnly = true)`。
  - `CanInsertIntoPlayerInventories(GameItem item)`（实为 `GeneralHelper.IsItemOwned(item)`）。
  - `TransferOwnedItemBackToInv()`、`TransferOwnedItemFrontToInv()`、`TransferOwnershipFrontInv()`、`TransferOwnershipBackInv()`、`ClearFrontInvNonOwned()`、`ClearBackInvNonOwned()`、`TryAddToPlayerInv(GameItem)`、`TryAddToAfterhourInv(GameItem)`、`SwapInv()`。

#### (c) PRIVATE 字段与踩坑提示
- **固定设施负 UID**：`FIXTURE_UID_DOSSIER = -101`、`FIXTURE_UID_TRASHCAN = -102`、`FIXTURE_UID_CASSETTE = -103` 为 `private const`，切勿误把负数 `uniqueId` 当成无效物品过滤掉。
- **`frontInvinvElement` 拼写**：原文确为双 `inv`（`frontInvinvElement`、`backInvinvElement`、`bazarLeftinvElement`），不是 `frontInvElement`！
- **禁止直接将未买下的顾客物品移入仓库/展柜/暗格**：`invElement`/`showcaseElement`/`hiddenElement` 的 `mayInventoryAddItemFunc` 均校验 `GeneralHelper.IsItemOwned(item)`，对未成交的顾客物品执行 `TryAcceptAll` 会直接被拒绝（返回 `amount`）。

---

### 2.2 `GameInventory` / `GameGridInventory` / `GameSlotInventory` 与嵌套容器（`contentWindow`）

#### (a) 精确游戏机制与规则
1. **树/图存储结构**：
   - 节点关系：`PixelWindow`（实现 `GraphNodeWindow`）⇄ `GameInventory`（`GameGridInventory` / `GameSlotInventory`，实现 `GraphNodeStorage`）⇄ `GameItem`（自身同时是 `GraphNodeStorage` 与 `TagSystem`！）。
   - 若 `GameItem` 是容器、背包、机器、枪械、损毁机器或动物笼，它拥有非空的 **`item.contentWindow`**（`PixelWindow`），内部挂着一个或多个子 `GameInventory`（如容器的 1 个网格，或机器的电池槽 + 输入网格 + 输出网格 + 模组网格）。
2. **嵌套容器尺寸全表**（由 `ShipSystemDirectory` & `ContainerItemDirectory` IL 核验）：
   - **货仓/储物箱（`ShipSystemDirectory`）**：
     - `makeshift_storage_bay`：10×10 异形掩码网格（100 格中仅 `0` 位可用，约半数可用，250cr）
     - `storage_bay`：**10×10**（300cr）；`storage_bay_large`：**17×10**（850cr）
     - `storage_bay_gun`：**17×10**（400cr，限枪械/枪配件/弹药/枪架/安保用品/复装材料/精密工具及特定 ID）
     - `storage_bay_chem`：**17×10**（400cr，限 `CHEMICAL_SUPPLIES`、`LIQUID_CONTAINER_TAG` 等）
     - `machine_bay`：**6×8**；`machine_bay_ext`：**11×14**（专放机器）
     - `smuggler_bay_mini`：**3×3**；`smuggler_bay`：**5×5**；`smuggler_bay_mod`：**8×8**
     - `dumping_ground_stash`（`HiddenStash`）：**8×8**
   - **随身包/箱（`ContainerItemDirectory`）**：
     - `fanny_pack`：**3×3**；`satchel`：**6×3**；`kids_backpack`：**5×5**；`kids_backpack_large`：**5×6**
     - `backpack_small`：**6×6**（300cr）；`backpack_medium` / `backpack_medium_military`：**6×9**（450cr）
     - `backpack_large`：**8×9**；`backpack_large_military`：**7×11**
     - `nutrifruit_seed_packet`：**3×3**；`sec_box` / `eng_box` / `med_box` / `service_box`：**7×5**；`beerCase`：**8×4**
3. **容器嵌套限制（`ContainerHelper.CanContainerStoredItem` & `InitSmugglerBay`）**：
   - 普通容器禁止放入任何容器（`CONTAINER_TAG`）、背包（`BACKPACK_TAG`）或机器，**仅两项例外**：
     1. 带有 `NESTABLE_DEVICE_TAG` 的小装置可放进任意容器；
     2. `STORABLE_PACKAGE_TAG` 与 `BACKPACK_TAG` 可放进类型为 `STORAGE` 的大储物箱（`storage_bay*`）。
   - **走私舱（`InitSmugglerBay`）额外禁止**：所有储物舱/机器舱/走私舱（`storage_bay*`、`machine_bay*`、`hypertech_bay`、`smuggler_bay*`）、背包（`BACKPACK_TAG`）及动物笼（`CAGE_TAG`）。

#### (b) 已验证的 PUBLIC C# 访问路径
- **遍历容器内容**：
  - `GameItem.contentWindow`（`public PixelWindow { get; }`）
  - `GameItem.FindAllChildItems()`（递归返回所有子物品 `List<GameItem>`）
  - `GameInventory.childItems`（`public List<GameItem>`）；`GameSlotInventory.childItem`（`public GameItem`）
  - `GraphUtils.FindChildrenType<GameInventory>(item.contentWindow)`（仅一层子库存）与 `GraphUtils.FindAllChildrenType<GameInventory>(item)` / `FindAllChildrenType<GameItem>(node)`（全子树递归）
  - `GameItem.parentInventory`（`public GameInventory`），`GameInventory.GetParentItem()`（若该库存属于某个容器/机器的 `contentWindow`，返回宿主 `GameItem`，否则 `null`）。
- **网格坐标与旋转**：
  - `GameGridInventory.inventoryShape`（`public GridShape`），`GameGridInventory.TryFindOneValidInventorySlot(GameItem)`、`TryFindOneValidInventorySlot_TopMiddle(GameItem, bool)`、`CheckShapePlacement(GameItem, GridShape, List<GameItem>)`、`Expel(GameItem)`、`ExpelAll()`、`IsInsertLocked()`、`IsRemoveLocked()`。
  - `GameItem.gridPosition` / `modifiedShape` / `currentRotation` / `Rotate()` / `SetRotation(int)`。
  - 整理排序：`InventorySortHelper.SortInventory(GameGridInventory)`。

#### (c) PRIVATE 字段与踩坑提示
- **`GameGridInventory.items`**、**`GameSlotInventory.item`** 均为 `private`，必须通过公共属性 `childItems` / `childItem` 访问。
- **`GameItem.contentWindow` 的 setter 是 `private`**（只能通过 `SetContentWindow(PixelWindow)` 修改，普通 Mod 仅需只读）。
- **打开/关闭容器窗口**：窗口管理走 `WindowsHandler` 或 `item.contentWindow.Show()` / `Hide()`，但**程序化读写嵌套容器内物品完全不需要先打开 `contentWindow`**！只要持有 `GameInventory` 引用即可直接调用 `GraphUtils.TryAcceptAll`。

---

### 2.3 `GraphUtils.TryAcceptAll` 精确返回值语义与堆叠机制

#### (a) 精确游戏机制与规则（已逐指令核验 IL）
**为什么移动一个 1 单位物品成功时 `GraphUtils.TryAcceptAll` 返回 `0`？**

逐行反编译 `GraphUtils.TryAcceptAll(GraphNodeStorage currentNode, GameItem item, int amount = -1)` 的真实等价 C# 逻辑如下：

```csharp
public static int TryAcceptAll(GraphNodeStorage currentNode, GameItem item, int amount = -1)
{
    if (item == null || currentNode == null) return 0;      // ⚠️ 陷阱1：空参也返回 0！
    if (amount < 0) amount = item.unitCount;
    if (amount <= 0) return 0;
    int transferred = 0;
    for (int iter = 0; iter < 40 && transferred < amount; iter++) // 最多尝试 40 个槽位
    {
        SlotMarker slot = currentNode.TryFindOneValidInventorySlot(item);
        if (slot == null || slot.numTransfer <= 0) break;
        int moved = slot.TryAcceptOnce(amount - transferred);
        if (moved == 0) break;
        transferred += moved;
    }
    return amount - transferred;                            // ⚠️ 返回【剩余未搬运的数量】！
}
```

**关键语义对照表（极其容易写反！）**：

| 方法 | 返回值含义 | 移动 1 件成功时返回 | 移动 1 件失败时返回 | 备注 |
|---|---|---|---|---|
| `GraphUtils.TryAcceptAll(node, item, amount = -1)` | **剩余未接受数量**（`amount - moved`） | **`0`** | **`1`**（或 `amount`） | 最多循环 40 轮，支持拆堆/合堆；**空参也返回 0，调用前必判空！** |
| `GraphUtils.TryAcceptOnce(node, item, amount = -1)` | **剩余未接受数量**（`amount - moved`） | **`0`** | **`1`**（或 `amount`） | 仅尝试单次找槽放置 |
| `GraphUtils.TryAcceptAllMid(grid, item, amount = -1)` | **剩余未接受数量**（`amount - moved`） | **`0`** | **`1`**（或 `amount`） | 优先居中上方放（`TryFindOneValidInventorySlot_TopMiddle`） |
| `GraphUtils.TryAccept(node, item)` | **本次实际接受数量**，找不到槽返回 **`-1`** | **`1`** | **`-1`**（或 `0`） | 与 `TryAcceptAll` 语义**完全相反**！ |
| `GraphUtils.CanAccept(node, item)` | `bool`（能否找到至少 1 个合法槽） | `true` | `false` | 不修改状态，适合先验检查 |
| `GraphUtils.SwapItemsInPlace(src, dst)` | `bool`（原地交换成功与否） | `true` | `false` | 借用 `EmporiumEntry.Instance.swapBufferElement` 原子交换，失败自动回滚 |
| `GraphUtils.EmporiumTryAdd(node, item)` | `bool` | — | — | **溢出链**：`node` → `HopperHelper.TryRouteOverflow` → (户外则 `afterhourWindow`) → `GetStoreSpillChain()`（`backInvinvElement` → `invElement` → `showcaseElement` → `frontInvinvElement`）→ **仍放不下则 `DestroyIfUnplaced` 销毁物品！** |

**堆叠（Stacking）规则**：
- `GameItem.maxUnitCount` 控制单格最大堆叠数（非堆叠物品为 `1`）。
- 堆叠合并仅在两件物品的 `identifier`、关键 Tag/Feature 及拥有权一致时由 `GameGridInventory` 的槽位查找自动合并；当 `TryAcceptAll` 将多单位堆叠放进已有同类不完整堆叠的目标库存时，会在 40 次循环内先填满已有残堆（`GetIncompleteItemInventorySlot`），再把剩余数量拆分到空位。
- **拆堆方法**：给 `TryAcceptAll(targetInv, item, splitAmount)` 传入小于 `item.unitCount` 的正整数 `splitAmount`，框架会自动从源堆扣除 `moved` 并在目标生成新堆。

#### (b) 已验证的 PUBLIC C# 访问路径
- **推荐安全移动模板（零陷阱）**：
  ```csharp
  if (targetInv == null || item == null) return false;
  int req = (amount < 0) ? item.unitCount : amount;
  int remaining = GraphUtils.TryAcceptAll(targetInv, item, req);
  int moved = req - remaining;
  bool fullyMoved = (remaining == 0 && moved > 0);
  ```
- 放置前预判：`GraphUtils.CanAccept(targetInv, item)`。

#### (c) PRIVATE 字段与踩坑提示
- **致命陷阱 #1（反向判成功）**：很多代码直觉把 `TryAcceptAll(...) > 0` 当成成功——实际上 `== 0` 才是全部搬运成功，`> 0` 代表失败或仅部分搬运！
- **致命陷阱 #2（null 误判成功）**：若 `targetInv` 或 `item` 为 `null`，`TryAcceptAll` 直接返回 `0`，若不先判空会被误判为“成功移动”！
- **致命陷阱 #3（`EmporiumTryAdd` 静默毁物）**：所有格子全满时 `EmporiumTryAdd` / `TryAcceptAllOrDestroy` 会调用 `DestroyIfUnplaced` 永久销毁物品，Mod 搬运玩家物品务必使用 `TryAcceptAll` 而非 `EmporiumTryAdd`。

---

### 2.4 橱窗展柜（`showcaseElement`）放置规则、上限与客流预测

#### (a) 精确游戏机制与规则
1. **空间上限**：初始 `7×5`（35 格）→ 野路子升级 `SHOWCASE_I` 为 `8×6`（48 格）→ `SHOWCASE_II` 为 `9×7`（63 格）。由 `EmporiumEntry.SHOWCASE_X/Y` 等 `public const` 定义。
2. **准入限制**：仅受 `CanInsertIntoPlayerInventories`（`GeneralHelper.IsItemOwned(item)`）与物理网格尺寸限制；**没有硬性的物品数量或品类黑名单**，但**违禁品放在橱窗会被安检直接查出**（`ContrabandHelper.SecurityCheckDisplayCase`）！
3. **客流吸引规则（`ShowcaseHelper`）**：
   - `ShowcaseHelper.HasMerchandise()`：展柜中存在至少 1 件**不带** `SHOWCASE_SPECIAL_ITEM_TAG` 的商品。
   - `ShowcaseHelper.HasShowcaseSpecialItem()`：展柜中存在带有 `SHOWCASE_SPECIAL_ITEM_TAG` 的特殊引流物（由 `InitShowcaseSpecialItem(item, type)` 标记）。
   - `ShowcaseHelper.GetTypeTotalValue(string type)`：按商品 `GetGameItemType()` 汇总展柜估值（特殊规则：`ENERGY_CELL` 也计入 `"MATERIAL"` 品类估值！）。
   - **枪械买家保底递进概率（`GetGunBuyerChance(int index)`）**：
     - 展柜内摆放指定枪械可触发 3 档枪械买家（Basic / Mid / High），基础概率来自 `GUN_BUYERS[index].Item3`；
     - 连续未到访天数（`StoreClientManager.gunBuyerDaysMissedBasic/Mid/High`）按公式递增加成：
       $$\text{Chance} = \text{Clamp}\Big(\text{Round}\big(\min(100,\ \text{baseChance} \times (2 + \text{daysMissed}) / 2) \times \max(0,\ 1 + \text{GunOrderData.GetMarketModifierPercent()} / 100)\big),\ 0,\ 100\Big)$$
   - **前置门槛**：店铺当前吸引力（`CurrentAttractiveness`）需 `>= 100` 才会触发橱窗客流加成（见 `rules_core_economy.md`）。

#### (b) 已验证的 PUBLIC C# 访问路径
- 网格访问：`EmporiumEntry.Instance.showcaseElement`（`childItems`、`inventoryShape`）
- 常量：`EmporiumEntry.SHOWCASE_X` (7), `SHOWCASE_Y` (5), `SHOWCASE_X_I` (8), `SHOWCASE_Y_I` (6), `SHOWCASE_X_II` (9), `SHOWCASE_Y_II` (7)
- `ShowcaseHelper` 公共方法：`HasShowcaseSpecialItem()`、`HasMerchandise()`、`GetTypeCount(string type)`、`GetTypeTotalValue(string type)`、`GetGunBuyerChance(int index)`、`IsShowcaseContainItemById(string id)`、`GetDisplayCasePredictions()` 等。

#### (c) PRIVATE 字段与踩坑提示
- `ShowcaseHelper.CountsAsDisplayType`、`GUN_BUYERS`（若非 public）、`GetGunBuyerDaysMissed`、`AddGunBuyerPredictions` 均为 `private`。
- 橱窗添加回调绑定在 `onSlotAddItemLateFunc`（而非 `onSlotAddItemEndFunc`），移除绑定在 `onSlotRemoveItemEndFunc`。

---

### 2.5 走私舱（Smuggler Bay）与违禁品安检隐藏机制

#### (a) 精确游戏机制与规则（已核验 `ContrabandHelper` 完整 IL）
安检入口 `ContrabandHelper.StartInspection(...)` 按如下严格规则扫描全店：
1. **被扫描的顶层库存**：
   - 必扫：`invElement`、`frontInvinvElement`、`backInvinvElement`、`showcaseElement`；
   - 条件扫 `hiddenElement`（墙后暗格）：**仅当 `StorePoster.Instance.isPulled == true`（海报被揭开露馅）时才扫**；
   - 条件扫 `trashInvElement`（垃圾桶）：**仅当安检员性格 `personality != 2`（非懒散型）时才扫**；
   - **不扫描**：`docInvElement`、`afterhourInventory`、`stashHolderElement`、`vendingMachineElement`、`vendingFountainElement` 等（但 `vendingMachine` 卖出的违禁/伪标物品另有夜间举报机制）。
2. **递归阻断与隐藏逻辑（`RecursiveInspect`）**：
   - 对每件顶层物品先执行 `IsBlockSearchContainer(item)`：
     ```csharp
     public static bool IsBlockSearchContainer(GameItem item)
         => item.IsTag("ITEM_HIDDEN_TAG") || IsSmugglerBay(item);

     public static bool IsSmugglerBay(GameItem item)
         => item.identifier == "smuggler_bay"
         || item.identifier == "smuggler_bay_mod"
         || item.identifier == "smuggler_bay_mini";
     ```
   - **若 `IsBlockSearchContainer(item) == true`**：调用 `CollectConcealed` 记录“成功藏匿的违禁品”，并**立刻 `return`，绝不递归进入该容器的 `contentWindow`**！因此放入任意走私舱（mini 3×3 / 标准 5×5 / 改装 8×8）内的所有违禁品与赃物在安检中 **100% 免疫搜查**。
   - 若不是屏蔽容器，再调用 `InspectItem` 检查物品本身，随后递归检查 `item.contentWindow` 内所有子库存（普通背包、`storage_bay`、机器内部、锁箱等均会被递归穿透，**除非物品自身带有 `ITEM_BEHIND_LOCK_TAG`、`ITEM_HIDDEN_TAG` 或 `LOCKED_TAG`**——`InspectItem` 会跳过带这三个标签的物品）。
3. **查获判定与罚款/贿赂**：
   - **纯违禁品**（`ContrabandHelper.IsContraband(item)`）：直接被标记查获。
   - **纯赃物（非违禁）**：有 `StolenHelper.GetFoundChance(item)`% 概率被查出，即 `(100 - foundChance)%` 概率逃过检查。
   - **幸运豁免**：即便扫出违禁/赃物，若 `HealthData.RollLuck()` 命中仍可整场免于查获。
   - **罚款与贿赂**：`ContrabandHelper.GetFineAmount(...)` 与 `GetBribeAmount(...)` 基于被查获物品总价、违禁等级与声望/特权计算。

#### (b) 已验证的 PUBLIC C# 访问路径
- `ContrabandHelper.IsSmugglerBay(GameItem)`、`IsBlockSearchContainer(GameItem)`、`IsConcealedFromInspection(GameItem)`、`IsFlaggableItem(GameItem)`、`IsContraband(GameItem)`、`GetFineAmount(...)`、`GetBribeAmount(...)`。
- `StorePoster.Instance.isPulled`（公开字段，反映墙后暗格当前是否暴露）。

#### (c) PRIVATE 字段与踩坑提示
- **源码不一致陷阱（极易踩坑！）**：
  - `ContrabandHelper.IsSmugglerBay(item)` 正确识别全部 3 种走私舱：`smuggler_bay`、`smuggler_bay_mod`、`smuggler_bay_mini`；
  - **但 `GameItem.IsRootedInSmugglerBay()` 源码只检查了 `GetParentWithIdentifier("smuggler_bay")`**，漏掉了 `smuggler_bay_mini` 和 `smuggler_bay_mod`！因此判断某物品是否藏在任意走私舱内时，**务必使用 `ContrabandHelper.IsConcealedFromInspection(item)` 或逐级向上用 `ContrabandHelper.IsSmugglerBay(parent)`**，不要依赖 `item.IsRootedInSmugglerBay()`！
- 海报合上时（`isPulled == false`），`hiddenElement`（2×2 暗格）完全安全；但一旦忘了拉回海报，`hiddenElement` 会被完整搜查。

---
## 3. 物品估值、标签、特征与交互行为

### 3.1 `GameItem.GetCurrentValue` 与 `GetNegociatedValue` 精确估值公式

#### (a) 精确游戏机制与规则
`GameItem` 的核心价格计算全部汇聚于私有管线 `AccumulateFeatureStages` + `ComposeStagedValue`（已核验完整 IL）：

1. **基础价**：
   $$\text{totalBaseValue} = \text{item.unitValue} + \text{GetComplexeItemValue()}$$
   其中 `GetComplexeItemValue()` = `PowerHelper.GetPowerSourceItemValue(this)`（含电量附加价值，例如电池当前电量）。
2. **三阶段特征加成（`ItemFeature.ValueStage`）**：
   遍历 `item.itemFeatures` 中所有 `!feature.isDisabled` 的特征，根据 `useFake`（`true` 取表面/伪造标签修正，`false` 取真实修正；若特征已 `IsExposed()` 则一律取真实修正）归入 3 个阶段：
   - **`ValueStage.Innate` (0)**：物品固有属性（新旧、成色、纯度、生锈、破损、赝品等），百分比**累加**为 `innateMult`；
   - **`ValueStage.Market` (1)**：市场/事件/客户/香水/零售加价/售货机加成，百分比**累加**为 `marketMult`；
   - **`ValueStage.Final` (2)**：终段乘算修正（如部分特殊折扣/事件），按**连乘**计入 `finalFactor *= Math.Max(0.0, 1.0 + mod / 100.0)`。
3. **最终组合公式（`ComposeStagedValue`）**：
   - 液体/水体折价：`marketScaledValue = WaterHelper.GetContainerSalePrice(this)`（对非空水容器，若存在市场事件修正 `eventMult != 0`，计算 `marketScaledValue` 时会先从 `marketMult` 中扣减 `eventMult` 避免重复乘算）。
   - 子物品附加价：`miscValue = lateUnitValue + GetCurrentChildValue(...)`（若物品带有 `IGNORE_CHILD_VALUE` 标签或 `includeChildren == false`，则不计子物品价值）。
   - 综合估值：
     $$\text{Value} = \text{Round}\!\left(\Big(\big(\max(0,\ \text{totalBaseValue} \cdot (1 + \tfrac{\text{innateMult}}{100})) + \text{marketScaledValue}\big) \cdot \max(0,\ 1 + \tfrac{\text{marketMult}}{100}) + \text{miscValue}\Big) \cdot \text{finalFactor}\right)$$
4. **零售加价生效条件（`GameItem.IsApplyMarkUp()`）**：
   仅当同时满足 3 条时生效：`IsRootedInBackInv() && GeneralHelper.IsItemEffectivelyOwned(this) && PlayerStore.Instance.IsCurrentClientAcceptMarkup()`。
5. **议价估价（`GetNegociatedValue`）**：
   在 `GetCurrentValue` 基础上，结合当前顾客/买卖方向、是否暴露特征及临时议价修正（如 `NegotiationData`、香水、成瘾/劣质谈判惩罚、`ConfrontSucessDiscount`）计算柜台最终报价。

#### (b) 已验证的 PUBLIC C# 访问路径
- `GameItem.GetCurrentValue(bool useFake = false, bool includeChildren = true, bool applyEvent = true, bool useMarkUp = false, long lateUnitValue = 0)` → `long`
- `GameItem.GetNegociatedValue(...)`、`GameItem.GetItemMiscValue(...)`、`GameItem.GetComplexeItemValue()`、`GameItem.IsApplyMarkUp()`、`GameItem.IsRootedInBackInv()`
- `GameItem.unitValue`、`unitCount`、`maxUnitCount`、`identifier`、`uniqueId`、`name`、`GetDisplayName()`、`GetGameItemType()`、`IsGameItemType(string)`、`itemFeatures`（`List<ItemFeature>`）、`FindItemFeatureByCategory(string)`。
- `PriceHelper`：各类市场价/事件价辅助计算方法。

#### (c) PRIVATE 字段与踩坑提示
- `GameItem.AccumulateFeatureStages`、`ComposeStagedValue` 均为 `private`。
- **`useFake` 参数极其关键**：玩家视角/客户未识破时的报价为 `useFake = true`；AI/Agent 做盈利分析或验真时，应同时比对 `GetCurrentValue(useFake: true)`（账面价）与 `GetCurrentValue(useFake: false)`（真实价），两者差值即隐藏瑕疵或伪标差价！

---

### 3.2 `ItemFeature`、`ItemConditionList` 全量修正表与特殊标签体系

#### (a) 精确游戏机制与规则
`ItemFeature` 挂载在 `GameItem.itemFeatures` 上，承载全部成色、纯度、真伪、瑕疵与市场修正；`ItemConditionList` 定义了全部标准档位（数值 100% 经 Cecil IL 核验）：

| 特征类别（`ItemFeatureList.CATEGORY_*`） | 档位与精确 `modValue`（%） | 备注与标签机编辑权限 |
|---|---|---|
| **磨损/二手/卡模/赝品/免费** | `shabby` **-75%**；`second_hand` **-50%**；`module_stuck` **-75%**；`replica` **-75%**（`non_replica` 0%）；`free` **-999%** | `ItemFeatureHelper.SetShabby` / `IsShabby` / `SetSecondHand` / `IsSecondHand` |
| **开箱/生锈/过期/凹痕** | `factory_sealed` **+10%**（`open_box` 0%）；`rusted` **-40%**；`expired` **-10%**；`dented` **-5%** | 紫外线手电（`HandleFactoryNewCheckFlashlight` / `HandleRustCheckFlashlight` / `HandleCannedCheckFlashlight`）可验真 |
| **装备成色** `CATEGORY_EQUIPMENT_CONDITION` | New **+25%** / Excellent **+12%** / Good **0%** / Fair **-12%** / Poor **-25%** | **红标签机禁止篡改！** |
| **金属锭纯度** `CATEGORY_INGOT_PURITY` | Perfect **+200%** / Very High **+50%** / High **+25%** / Fair **0%** / Low **-15%** / Very Low **-25%** | **红标签机禁止篡改！** |
| **水质纯度** `CATEGORY_WATER_PURITY` | Pure (9990, 200cr/L) **+100%** / High (9900, 100cr/L) **+50%** / Base (9800, 40cr/L) **0%** / Ghostwater (9600, 27cr/L) **-33%** / Rustwater (9000, 20cr/L) **-75%** / Gutterflow (3500, 10cr/L) **-90%** | 水质试纸/扫描仪可测真；可被红标签机或售水机伪标 |
| **化学品纯度** `CATEGORY_CHEMICAL_PURITY` | Lab Pure (`>=99%`) **+135%** / Pharma (`>=90%`) **+85%** / Near Pharma (`>=80%`) **+40%** / Street (`>=60%`) **0%** / Cut (`>=45%`) **-45%** / Junk (`>=30%`) **-75%** / Starch (`<30%`) **-95%** | `ChemScanner` 可测真；可伪标但会触发售货机欺诈/危害罪 |
| **葡萄酒品质** `CATEGORY_WINE_QUALITY` | Master Vintage **+75%** / Reserve **+50%** / Production **+25%** / Homebrew **0%** / Bucket Brew **-15%** / Undrinkable **-100%** | **红标签机禁止篡改！** |
| **食品新鲜度** `CATEGORY_FRESHNESS` | Very Fresh **+15%** / Fresh **0%** / Stale **-15%** / Spoiled **-50%** | 冰箱（`MachineFridge`）可延缓/阻止衰减 |
| **真伪鉴定项** | `CATEGORY_GENUINE_CIGARETTE`、`CATEGORY_GENUINE_STAMP`、`CATEGORY_GENUINE_INJECTOR` | 伪造注射器出售会直接触发 **`ENDANGERMENT`** 重罪！ |

**违禁、赃物与耐久系统**：
- **违禁品（`ContrabandHelper`）**：4 级违禁等级（Low / Mid / High / Critical），通过 Tag 与品类表判定 `IsContraband(item)`；违禁等级还会降低同件赃物的每日消热速度（分别惩罚 **-2 / -4 / -6 / -8** 消热值）。
- **赃物热度（`StolenHelper`）**：
  - 按基础价分档（`<=17` 无热度，`<50`、`<85`、`<140`、`>=140` 对应不同初始热度）；
  - 每晚基础消热 `DEFAULT_HEAT_LOSS = 18`（减去上述违禁惩罚）；
  - `StolenHelper.GetFoundChance(item)` 决定安检中纯赃物的查出概率；
  - 收购赃物时附带 `ItemFeatureList.StolenBonusBuyingLow/Mid/High` 折扣特征。
- **耐久与使用次数（`DurabilityHelper`、`EquipmentHelper`、`UseCountHelper`）**：
  - 工具/精密仪器/试纸/芯片等通过 `UseCountHelper` 存储剩余次数 Tag；消耗归零时自动销毁或进入不可用状态。
  - 装备/枪械成色与耐久由 `EquipmentHelper` & `DurabilityHelper` 维护（如 `GunHelper.TryRepairGun`）。

#### (b) 已验证的 PUBLIC C# 访问路径
- `ItemFeature` 公共字段/属性：`identifier`、`category`、`featureType`、`valueStage`、`fakeCondition`、`realCondition`、`useCondition`、`isDisabled`、`isExposable`、`isPublicHidden`、`isExposing`、`customIntValue1`、`isFeatureMatch`。
- `ItemFeature` 公共方法：`IsExposed()`、`SetExposed(bool)`、`IsFeatureDiscovered()`、`DiscoverFeature()`、`SetFeatureDiscovered(bool)`、`IsInitiallyShown()`、`GetPublicDisplay()`、`GetActualDisplay()`、`GetActualValueModifier()`、`GetFakeValueModifier()`、`GetCurrentValueMod()`、`GetCurrentItemCondition()`、`GetToolNeeded()`、`IsRealFeatureCheaper()`、`ExposeFeature(bool lowkey, bool playBad)`。
- `TagSystem`（`GameItem` 基类）公共方法：`IsTag(string)`、`TryGetTag(string, out TagState)`、`GetTagReadonly(string)`、`ModifyTag(string, Action<TagState>, bool)`、`EnableTag(string, bool)`、`DisableTag(string, bool)`；`TagState` 公共读写：`GetInt()`/`GetFloat()`/`GetDouble()`/`GetLong()`/`GetString()`/`GetBool()` 及对应 `Set*`。

#### (c) PRIVATE 字段与踩坑提示
- **`ItemFeature` 的 6 个高频坑位全是 `private`**：`isFeatureExposed`、`isFeatureDiscovered`、`publicDisplay`、`actualDisplay`、`valueModifier`、`initiallyShown`、`removedByTool`。Mod 绝不能直接访问这些字段，必须调用对应的 `IsExposed()`、`IsFeatureDiscovered()`、`GetPublicDisplay()`、`GetActualDisplay()`、`GetActualValueModifier()`、`GetFakeValueModifier()`！
- **`TagState.internalValueString` 是 `private`**，必须走 `public string valueString` 属性或 `GetString()` / `SetString(string)`。
- `ItemCategory` 是纯常量/枚举类，物品类型字符串实际存在 `GameItem.GetGameItemType()`（返回 `List<string>`）。

---

### 3.3 `ItemDirectory`（全部 30 个目录）与 `DirectoryMaster`

#### (a) 精确游戏机制与规则
`DirectoryMaster.Item(string identifier, bool isOwned)` 从注册的 `ItemDirectory` 子类工厂创建物品，分配 `uniqueId`（来自 `PlayerStore.Instance.GetUniqueID()`）并触发 `PermitHelper.OnNewItemCreated`。全程序集共 **30 个 `ItemDirectory` 直接子类**（外加 `CharacterItemDirectory` 体系 3 个角色目录）：
- **活跃当铺目录（19 个）**：`AmenitiesItemDirectory`、`ContainerItemDirectory`、`FoodItemDirectory`、`FurnitureItemDirectory`、`GunModDirectory`、`GunsItemDirectory`、`HusbandryDirectory`、`HydroponicDirectory`、`KeyItemDirectory`、`MaterialDirectory`、`MedsItemDirectory`、`MiscItemDirectory`、`ModItemDirectory`（Mod 自定义物品）、`ModuleDirectory`、`ReloadDirectory`、`RuinedMachineDirectory`、`ShipSystemDirectory`、`ToolDirectory`、`WineDirectory`。
- **遗留 Space Looter / 废弃目录（11 个 `ItemDirectory` 直接子类 + 3 个角色目录）**：`ArmorItemDirectory`、`ConstructionItemDirectory`、`EquipmentDirectory`、`ExplosiveItemDirectory`、`MeleeWeaponItemDirectory`、`OrganDirectory`、`PlayerAbilityItemDirectory`、`ShipItemDirectory`、`StationMachinery`、`TechnicianBackpackDirectory`、`UnusedDirectory`（另：`CharacterItemDirectory` 及其子类 `NpcCharacterItemDirectory`、`PlayerCharacterItemDirectory`）。

#### (b) 已验证的 PUBLIC C# 访问路径
- `DirectoryMaster.Item(string identifier, bool isOwned = false)`、`DirectoryMaster.Has(string)`、`DirectoryMaster.GetIdentifierList(string dirClassName)`、`DirectoryMaster.GetDictionaryClassNameList()`、`ItemSpawner.Spawn(string identifier)`。

#### (c) PRIVATE 字段与踩坑提示
- 调用 `DirectoryMaster.Item` 创建包含预设子物品的复杂物品时，若子物品在工厂内未正确分离，`DirectoryMaster.Item` 会打印警告并销毁子物品（设计上要求工厂只建壳、运行时再装子物品）；因此完整生成带配置物品应优先用对应 Helper（如 `PreBuiltItemHelper`、`ItemSpawner.Spawn`）。

---

### 3.4 `ItemUseBehaviour` / `ItemDefaultActivateHandler` / `ItemTargetBehaviour` 与 `GameItemFunc` 真实分发机制

#### (a) 精确游戏机制与规则（核心架构发现！）
1. **`ItemBehaviourManager` / `ItemUseBehaviour` / `ItemTargetBehaviour` 几乎完全弃用！**
   - Cecil 全程序集子类扫描证明：`ItemUseBehaviour` **0 个子类**，`ItemTargetBehaviour` 仅有 **2 个遗留/测试子类**（`OrganBehavior` 与 `Directory.Item.Behaviour.Target.TestTargetBehaviour`）。
2. **100% 活跃的 Probably Stolen 物品交互全部通过 `GameItemFunc`（`GameItem` 的父类）上的委托实现！**
   - **拖拽物品 A 到物品 B 上（Item-on-Item Targeting）**：
     - 玩家拖 `source` 到 `target` 上时，调用 `source.MayTarget(target)` → `source.CanTarget(target)` → `source.Target(target)`，底层按三路委托分发：
       1. `source.onThisTargetItemFunc`（55 处注册点）
       2. `target.onItemTargetThisFunc`（5 处：`MachineBottlePrinter`、`GlassShard`、`ModuleProgrammerHelper`、`ToolboxHelper`、`WineHelper`）
       3. `onItemTargetItemFunc`（40 处：`AquaScan`、`UVFilter`、`WaterTestStrip`、`ChemicalHelper`、`PlantAnalyser`、`ChemScanner`、7 种钥匙卡、`ModuleBayExpansionKit`、饮品/倒水等）
     - **完整活跃交互分类（已核验全部 55+40+5 注册点）**：
       - **工具拆解/修理**：`ToolDirectory` 的螺丝刀/剪线钳/焊枪（拆 `MachineBrokenHelper` 与 `RuinedMachine*`）、精密工具（`PrecisionToolHelper` 拆修枪械与完成枪架）、放大镜/X 光扫描仪、红/蓝标签机（`CreateLabeler` / `CreateLabelerBlue`）、3 档涡轮加速器（`TurboBooster` / `Adv` / `Hypertech`）。
       - **供电与电池**：`PowerHelper.InitPowerSourceItem`（电池拖到机器电池槽或直接拖到机器/可充设备上换电/充电）。
       - **液体/水质/酿酒**：`WaterHelper` / `LiquidContainerHelper` / `WineHelper`（容器互倒液体）、`PortableWaterPurifier`、`UVFilter`、`WaterTestStrip`、`AquaScan`、`GutterflowPressHelper`。
       - **畜牧/水产/农业**：`HusbandryHelper`（刀片屠宰、手术工具）、`AquacultureHelper.InitEggSurgeryTool`（鲟鱼取鱼子酱手术）、`AnimalMarkHelper`（记号笔）、`GutterflowPelletHelper` & `IndustrialFishFeedHelper`（投喂鱼食）、`SerumGreen`/`SerumRed`（血清）、`HydroponicHelper.InitHatchetPlantRemoval`（斧头清苗）、`DebrisHelper`（清垃圾）。
       - **模组与扩容**：`ModuleDirectory`（模组提取器、`ModuleBayExpansionKit` 扩展模组槽、`InitChipSwap`）、`ModuleProgrammerHelper`、`ProgrammableChipHelper`、`StorageExpansionHelper.CreateKit`（扩容包）、`MaterialDirectory` 零件修理（电子元件修模组/提取器、枪零件修枪）、`MaterialCompactorHelper`（打包压缩材料）、`HopperHelper`（连接漏斗输入/输出目标）、`SecuredContainerHelper.InitKey` & `HackedKeycardHelper`（开锁箱/刷卡器）。
   - **单击/双击激活物品（Activate / Toggle / Configure）**：
     - `ItemDefaultActivateHandler` 监听鼠标点击（由 `EmporiumOption.SingleClickChoice` 控制单击还是双击触发），最终调用 `GameItem.ActivateSlotItem()` → 触发 `onActivateSlotItemFunc`（91 处活跃注册：消耗品/药物/烟酒/神经香水/费洛蒙、刮刮乐、书报/指南手册、证件证书、垃圾扫地机器人、装弹盒、漏斗、存储协调器、`MachineDealMaker`、机器取消工作 `MachineHelper.SetupCancelAction`、扫描仪、拆包等）。
     - 右键/切换开关：`GameItem.ToggleSlotItem()`（20 处注册）与 `ConfigureSlotItem()`（2 处注册）。

#### (b) 已验证的 PUBLIC C# 访问路径
- **程序化触发“物品 A 作用于物品 B”**：
  ```csharp
  if (source.MayTarget(target) && source.CanTarget(target))
      source.Target(target);
  ```
- **程序化触发“激活/使用物品”**：
  ```csharp
  if (item.MayActivateSlotItem() && item.CanActivateSlotItem())
      item.ActivateSlotItem();
  ```
- **程序化触发“切换开关 / 配置”**：
  `item.MayToggleSlotItem()` / `item.CanToggleSlotItem()` / `item.ToggleSlotItem()`；`item.ConfigureSlotItem()`。
- `GameItemFunc` 上所有 `may*`/`can*`/`on*` 委托属性均为 `public get; public set`。

#### (c) PRIVATE 字段与踩坑提示
- **切勿去 Hook 或调用 `ItemBehaviourManager.current`** 期望触发当铺物品使用——活跃物品根本不走 `ItemUseBehaviour`/`ItemTargetBehaviour`！
- 调用 `source.Target(target)` 或 `item.ActivateSlotItem()` 前**必须先校验 `May*` 和 `Can*`**，否则可能绕过状态锁、次数耗尽检查或触发空引用。

---

## 4. 全部 27 种机器（`Machine*`）、模组、供电与损毁机器

### 4.1 机器公共底座：供电、模组槽、多夜进度与热键协调器

#### (a) 精确游戏机制与规则
1. **供电体系（`MachineryHelper` & `PowerHelper` & `HypertechBatteryHelper` & `CurrentConverterHelper` & `ReactorHelper`）**：
   - 每台机器初始化时调用 `MachineryHelper.InitMachinery(item, baseDrawnPower, isTogglable)`，写入 `MACHINERY_DRAWN_POWER_BASE` 与 `MACHINERY_DRAWN_POWER`。
   - 电池槽位于 `MachineHelper.GetBatterySlot(machine)`；判断当前是否可供能调用 `MachineHelper.CanPower(machine)`，夜间/周期扣电调用 `MachineHelper.TryDrawCyclePower(machine, batterySlot)`。
   - **反应堆与充电**：店铺反应堆（`ReactorHelper` / `ReactorUpgradeGraph`）在夜间通过 `MachineRecharger` 或 `MachineHelper.RechargeMachineBattery(machine, amount, ignoreBlackout)` 为带 `MACHINE_RECHARGABLE_TAG` 的机器补电；停电（Blackout）期间常规电网失效，唯有电鳗（`ElectricEel`）与超科技电池（`HypertechBatteryHelper`）可抗停电。
2. **模组槽与 10 种模组特性（`MachineHelper` & `ModuleHelper` & `ModuleEffectHelper`）**：
   - 标准机器模组网格由 `MachineHelper.GetModuleInv(machine)` 访问，支持 3 阶段扩容（`MachineHelper.ExpandModule`，宽度 7：`DEFAULT_MODULE_BAY_CONFIG` → `MODULE_BAY_1_CONFIG` → `MODULE_BAY_2_CONFIG` 全开 7×5）。
   - 3 类核心增益汇总 Tag：`TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT`（速度/产量）、`TOTAL_PERCENTAGE_POWER_BONUS_INT`（节能效率）、`TOTAL_PERCENTAGE_QUALITY_BONUS_INT`（品质）。
   - **10 种 `ModuleEffectHelper` 模组词条精确数值**：
     - `MODULE_EFFECT_PREMIUM`：基础属性 ×**1.2**，价值 +40；
     - `MODULE_EFFECT_INFERIOR`：基础属性 ×**0.8**，价值 -40；
     - `MODULE_EFFECT_RECEIVER`：每个相邻节点（Node）额外 +**10%**（价值 +15）；
     - `MODULE_EFFECT_TOP_MOUNT` / `MODULE_EFFECT_SIDE_MOUNT`：贴顶/贴侧放置额外 +**20%**（价值 +15）；
     - `MODULE_EFFECT_OVERVOLTED`：基础属性 ×**2.0**，但每次启动有 **10%** 概率烧毁报废（`OVERVOLTED_RUIN_CHANCE = 10`）；
     - `MODULE_EFFECT_DEGRADING`：基础属性 ×**2.0**，每次使用衰减 **-1**（`DEGRADING_LOSS_PER_USE = 1`）；
     - `MODULE_EFFECT_LEARNING_ALGORITHM`：每次使用增益 **+1**，最高成长至 **2.0×** 基础属性（`LEARNING_ALGO_MAX_MULT = 2`）；
     - `MODULE_EFFECT_NEGATIVE_FEEDBACK`：基础属性 ×**1.25**，但按 `1/4` 施加负反馈惩罚（`NEGATIVE_FEEDBACK_PENALTY_DIVISOR = 4`）；
     - `NODE_EFFECT_SUPPORT`：辅助节点按 `1/5` 提供相邻加成（`SUPPORT_NODE_BONUS_DIVISOR = 5`）。
   - 卡死模组（`MODULE_STUCK_TAG`）：需用模组提取器（`ModuleExtractor`，6 次使用）拔出；损坏模组可用电子零件（`ModuleHelper.RestoreModule`）修复。
3. **多夜进度机器（`MachineProgressHelper`）**：
   - 状态存储在 `MACHINE_STATE_TAG`（`"STATE_READY"` / `"STATE_WORKING"`），进度存储在 `MACHINE_PROGRESS_CURRENT_TAG` / `MACHINE_PROGRESS_TARGET_TAG`，速度在 `BASE_PROCESSING_SPEED_TAG` / `CURRENT_PROCESSING_SPEED_TAG`。
   - 原料/蓝图可声明附加消耗物（`SetAdditionalRequiredItems` / `GetAdditionalRequiredItems`，支持按件或按使用次数 `IsRequiredItemCountedInUses` 计），启动时锁定模组槽（`LockModuleInv`），支持右键/激活取消（`SetupCancelAction`）。

#### (b) 已验证的 PUBLIC C# 访问路径
- `MachineHelper.GetBatterySlot(machine)`、`GetModuleInv(machine)`、`GetModules(machine)`、`GetBodyStorage(machine, index)`、`GetSlot(machine, index)`、`CanPower(machine)`、`HasBattery(machine)`、`CanExpand(machine)`、`HasCancelAction(machine)`、`IsMachineRechargable(machine)`。
- `MachineryHelper.GetMachinePowerUsage(machine)`、`IsMachineryToggleOn(machine)`、`IsProcessingActive(machine)`、`IsLowPowerMode(machine)`、`GetCurrentPerformanceBonus(machine)`、`GetCurrentQualityBonus(machine)`、`CanMachineOutput(machine)`。
- `MachineProgressHelper.GetMachineState(machine)`、`GetProgress(machine)`（返回 `(int current, int target)`）、`CanStart(sourceItem, machine)`、`HasRequiredAdditionalItems(sourceItem, providedItems)`、`GetAdditionalRequiredItems(sourceItem)`、`IsProgressTypeMachineFinished(machine)`。
- `ModuleEffectHelper.moduleEffects`、`ComputeAllModuleTempStat(list)`、`UndoEffect(item, id)`。

#### (c) PRIVATE 字段与踩坑提示
- 模组网格在工作期间会被 `LockModuleInv(machine)` 锁死（`LOCKED_WORKING_TAG`），此时强行插拔模组会失败。
- `ModuleDirectory` 中的 `PRINTER_CHIP_COUNT_*` 等常量均为 `private const`。

---

### 4.2 全部 27 个 `Machine*` 类完整规格表

`Assembly-CSharp.dll` 中全部 `Machine*` 机器类共 **27 个**（**26 个活跃 + 1 个未引用遗留**），每台的 `InitMachinery` 基础耗电、槽位结构与精确机制均经 Cecil IL 逐一核验：

| # | 类名 | 状态 | 基础耗电 | 精确机制、输入/输出、模组与特殊规则 |
|---:|---|---|---:|---|
| 1 | **`MachineAlarm`** | 活跃 | **4** | 店铺防盗报警器。夜间通电保护店铺免受入室盗窃；支持 `MODULE_TYPE_ALARM` 模组（如 `AlarmTransmitter` 触发时额外给 +1 声望）。 |
| 2 | **`MachineAmmoPress`** | 活跃 | **6** | 复装弹药压床。多夜/周期输入火药、弹壳、底火、弹头（`RELOAD_COMPONENT_TAG`），压制各类成品弹药（由 `AmmoPressHelper` 定义配方）。 |
| 3 | **`MachineAutoButcher`** | 活跃 | 内置供电/笼位 | 自动屠宰机。按物种分页配置自动屠宰阈值（`harvestTag`、`weightMinTag`/`weightMaxTag`、`ageMinTag`/`ageMaxTag`），夜间自动屠宰笼中达标动物产出肉类/副产品，支持拖拽配置与过滤。 |
| 4 | **`MachineBlender`** | 活跃 | 电池/主动 | 搅拌粉碎机。将原料（植物果实、化学原料、食品等）混合/研磨成基础浆料或化学半成品，供后续加热/精炼使用。 |
| 5 | **`MachineBottlePrinter`** | 活跃 | 电池/热印 | 制瓶打印机。消耗塑料耗材打印空瓶（小瓶/中瓶/啤酒瓶/酒瓶等），支持 `onItemTargetThisFunc` 拖放升级扩容与模组。 |
| 6 | **`MachineCassettePlayer`** | 活跃 | 无（固定位） | 磁带播放器（位于 `EmporiumEntry.Instance.cassettePlayerElement`，`uniqueId = -103`）。插入录音磁带（`CassetteHelper`）播放背景音乐/剧情录音，无需消耗电网。 |
| 7 | **`MachineChemFinisher`** | 活跃 | 配合 UI | 化学精炼封装机（详见 5.2）。与 `ChemFinisherUIManager` 联动制作 8 种成药/粉末/注射器/火药；默认引入 `GetLoss(machine)`% 物理杂质，需靠 `MODULE_TYPE_CHEM` 模组降低损耗提升纯度。 |
| 8 | **`MachineDealMaker`** | 活跃 | **25** | 高能耗交易促成/推销机（单次耗电高达 25）。带 `onActivateSlotItemFunc` 激活交互，消耗高额电力提升店铺商业/谈判收益（依赖 `PlayerStore` 状态）。 |
| 9 | **`MachineDeconstructor`** | 活跃 | **12** | 自动拆解机（配合 `DeconstructorHelper`）。**专拆 v2 损毁机器（`RuinedMachine*`）**：放入损毁机器后，夜间自动安全拆除所有外壳/螺钉/卡扣/防篡改装置（`AutoStrip`），无损回收内部零件与缓存宝物！ |
| 10 | **`MachineDesequencer`** | 活跃 | **10** | 基因解序仪。分解/提取植物或生物样本的遗传序列/性状信息，供基因分析与 `MachineDnaManipulator` 育种使用。 |
| 11 | **`MachineDnaManipulator`** | 活跃 | **12** | DNA 基因编辑仪。支持 `MODULE_TYPE_DNA_MANIPULATOR` 模组与 `SetupPrecisionModule` 精密组件拖拽，编辑/重组植物或生物的 `PlantTrait` / 基因属性（`PlantGeneticsHelper`）。 |
| 12 | **`MachineEvaporator`** | 活跃 | **6** | 蒸发浓缩机。支持 `MODULE_TYPE_EVAPORATOR` 模组；将液态化学溶剂或原料蒸发结晶为高纯度固体粉末/提取物。 |
| 13 | **`MachineFeedDispenser`** | 活跃 | 电池/自动 | 自动喂食器。连接/配合动物笼或水产设施，夜间自动投喂饲料，免除手工逐个喂养。 |
| 14 | **`MachineFridge`** | 活跃 | **2** | 冷藏冰箱。低耗电（2），通电时保护内部网格中的所有食品/易腐物（`CATEGORY_FRESHNESS`）延缓或停止变质；支持升级扩容。 |
| 15 | **`MachineFurnace`** | 活跃 | **8** | 熔炼高炉。支持 `MODULE_TYPE_FURNACE` 模组（如鼓风模组 `BLAST_FURNACE`：3 进 2 出）；将废金属/矿石/低纯度锭熔炼为高纯度金属锭（`IngotPurityHelper`，Perfect 纯度高达 +200% 价值）。 |
| 16 | **`MachineHeatingPlate`** | 活跃 | 电池/加热 | 化学加热板。配合液体容器/烧杯进行加热反应、蒸馏或合成前处理。 |
| 17 | **`MachineHydroponic`** | 活跃 | **8** | 水培种植箱。支持 `MODULE_TYPE_HYDROPONIC` 模组（如营养果增产 +1、水芦苇滤材增产 +1、梦帽中和剂 +2）；消耗水（水质 `PlantWaterQuality` 影响品质/产量）培养各类作物，用斧头（`InitHatchetPlantRemoval`）可铲除植株。 |
| 18 | **`MachineMoistureFarm`** | 活跃 | **6** | 空气集水机。夜间通电从空气中冷凝产出干净水注入内部水容器（配合 `WaterHelper`），无需依赖水龙头。 |
| 19 | **`MachinePrinter`** | 活跃 | **8** | 3D 打印机（多夜进度 `MachineProgressHelper`）。支持 `MODULE_TYPE_PRINTER` 模组与打印芯片（瞄具、激光、消音器、弹匣、刀具、瓶子、弹簧等，芯片次数见 `ModuleDirectory`）；消耗 `printer_plastic` / `filament_spool` 打印成品。 |
| 20 | **`MachineProjector`** | 活跃 | **16** | 全息广告投影仪。夜间通电为店铺提供 `PlayerStore.projectorAttractivenessBonus` 额外吸引力加成（拉高次日客流与富豪档位）。 |
| 21 | **`MachinePurifier`** | 活跃 | **4** | 净水器（`WaterPurifier`）。将输入容器中的脏水（Gutterflow / Rustwater / Ghostwater）提纯为高质水/纯水（`WaterHelper`），耗电仅 4。 |
| 22 | **`MachineRAS`** | 活跃 | **5** | 循环水产养殖系统（Recirculating Aquaculture System，详见 5.6）。基础耗电 5，内部养殖 6 种鱼类，管理水质污染/过滤/投喂/成长阶段，支持升级扩容与电鳗反向发电！ |
| 23 | **`MachineRecharger`** | 活跃 | 接入反应堆 | 充电桩（由 `FurnitureItemDirectory` 创建，接入 `ReactorHelper`）。将反应堆电力充入放入槽内的各类电池与可充设备，夜间结算。 |
| 24 | **`MachineRecycler`** | 活跃 | **6** | 回收粉碎机（配合 `RecyclerHelper`）。分解垃圾、旧物、废件为可用金属/塑料/电子零件（支持垃圾回收模组 `JUNK_MODULE`：6 进 4 出）。 |
| 25 | **`MachineTurboBoosterAdv`** | 活跃 | 消耗/辅助 | 高级涡轮加速器。拖拽作用于正在运转的机器上直接加速进度/提升当轮效率（与 `ToolDirectory` 的基础/高级/超科技三档 TurboBooster 协同）。 |
| 26 | **`MachineWineRack`** | 活跃 | **24** | 恒温陈酿酒架（`AgeWell`，高耗电 24）。通电陈化内部葡萄酒瓶，随天数逐步提升 `CATEGORY_WINE_QUALITY`（最高达 Master Vintage +75%）。 |
| 27 | **`MachineMeatCulture`** | **遗留/未引用** | 无调用者 | `AutomaticMeatCultureLab`：**全程序集 0 外部调用者**，未注册至任何 `ItemDirectory`（仅 `UnusedDirectory` 存在旧版同名方法），当前版本不可获取。 |

> **注**：所有机器的电池槽、模组槽与输入/输出网格统一通过 `MachineHelper.GetBatterySlot(m)`、`MachineHelper.GetModuleInv(m)`、`MachineHelper.GetBodyStorage(m, idx)` / `GetSlot(m, idx)` 访问，无需硬编码窗口层级。

---

### 4.3 `MachineStorageCoordinator`（储物窗口快捷键协调器）

#### (a) 精确游戏机制与规则
- 它是一个可放入玩家物品栏的辅助物品（带 `STORAGE_COORDINATOR_TAG`），激活后打开 `CustomUIWindow`（ID `"storage_coordinator"`），允许玩家创建多个“预设分组（`Preset`）”：每个预设绑定一个键盘快捷键与一组玩家拥有的容器物品 `uniqueId`。
- 预设序列化为 JSON 存在该物品的 `STORAGE_COORDINATOR_PRESETS_STRING` Tag 中。按下快捷键时调用 `TogglePresets`，批量打开或关闭该组所有容器的 `contentWindow`。

#### (b) 已验证的 PUBLIC C# 访问路径
- `MachineStorageCoordinator.IsBusy`（`public static bool`，拾取/录键模式中为 true）
- `MachineStorageCoordinator.FindCoordinatorInReach()`、`LoadPresets(GameItem)`、`SavePresets(GameItem, List<Preset>)`、`OpenWindow(GameItem)`、`TogglePresets(List<Preset>)`、`ConsumedEscapeThisFrame()`。

#### (c) PRIVATE 字段与踩坑提示
- 内部 `openItem`、`presets`、`pickingPreset`、`capturingPreset`、`refusedKeys` 均为 `private`。
- 自动化 Mod 可直接读写容器的 `GameInventory`，完全不需要通过 `MachineStorageCoordinator` 打开 UI 窗口。

---

### 4.4 `MachineBrokenHelper`（v1 破损机器）vs `RuinedMachine*`（v2 损毁机器拆解谜题）

#### (a) 精确游戏机制与规则
**极易混淆的两套系统——两者均不可“修好变成可用机器”，都是拆解回收系统！**

1. **`MachineBrokenHelper`（v1 简易破损机器）**：
   - 物品带 `BROKEN_MACHINE_TAG`，内部记录 3 个整型 Tag：`BROKEN_MACHINE_SCREW_COUNT`、`BROKEN_MACHINE_WIRE_COUNT`、`BROKEN_MACHINE_WELD_COUNT`。
   - 用螺丝刀（`OnScrewdriverUsed`）拆螺钉掉螺母/小件，用剪线钳（`OnWireCutterUsed`）剪线掉电线，用焊枪（`OnWelderUsed`）切焊点掉废铁；**最后一个焊点切完时机器直接销毁**，不会修复成正常机器！
2. **`RuinedMachine*`（v2 深度拆解谜题系统：`RuinedMachineDirectory` / `RuinedMachineHelper` / `RuinedMachineLayout*`）**：
   - 分为 Small / Medium / Large 三档损毁机器，包含 3 个内部网格：**External（外壳层）**、**Internal（内部电路层）**、**Cache（核心宝藏舱）**。
   - **核心谜题机制**：
     - 面板锁定：Structural / Reinforced Panel 与 Access Panel 遮挡内部；需按顺序解除 Screws（螺丝刀）、Clamps / Reverse Clamps（钳/工具）、Card Swipers（对应权限钥匙卡或 `HackedKeycardHelper` 解锁）。
     - **防篡改自毁装置（Anti-Tamper）**：连接电路与电池（Power Cell）！若在**未断电**状态下强行拆解带电的防篡改节点，会触发防篡改警报并**直接炸毁相连的高价值组件**！正确解谜顺序是先剪断供电线或拔除 Power Cell，再拆防篡改模块，最后开启 Cache。
     - **自动化逃课方案**：将任意 v2 损毁机器放进 **`MachineDeconstructor`（拆解机，耗电 12）**，过夜自动执行安全 `AutoStrip`，100% 无风险回收全部内部零件与宝藏。

#### (b) 已验证的 PUBLIC C# 访问路径
- `MachineBrokenHelper`：`BROKEN_MACHINE_TAG`、`BROKEN_MACHINE_SCREW_COUNT`、`BROKEN_MACHINE_WIRE_COUNT`、`BROKEN_MACHINE_WELD_COUNT`、`OnScrewdriverUsed(machine, tool)`、`OnWireCutterUsed(machine, tool)`、`OnWelderUsed(machine, tool)`。
- `RuinedMachineHelper`：公共方法用于查询损毁机器层结构、电路状态与工具交互（拖拽螺丝刀/剪线钳/焊枪/钥匙卡至对应部件触发 `GameItem.Target`）。

#### (c) PRIVATE 字段与踩坑提示
- 拆解 v2 损毁机器时切忌盲目按顺序对所有内部元件调用工具——若未先检测电路通电与 Anti-Tamper 状态，直接操作会导致物品损毁。AI Agent 优先策略：若有 `MachineDeconstructor`，直接塞进拆解机零风险自动化处理。

---
## 5. 合成、枪械改装、标签机、自动售货与特色设施系统

### 5.1 合成系统现状：`CraftingRecipeManager` / `CraftingHelper` / `RecipeManager`（遗留）vs 活跃生产体系

#### (a) 精确游戏机制与规则
- **重要真相**：`CraftingRecipeManager`、`CraftingHelper`、`RecipeManager`、`VendingRecipeManager` 以及 `CraftingRecipe` / `Crafting*Filter` / `RecipeSelectHandler` **全部属于遗留 Space Looter 引擎**！其中 `CraftingHelper` 在全程序集仅被 `UnusedDirectory` 调用，当铺正式玩法**完全不使用通用配方表**。
- **活跃 Probably Stolen 的实际“合成/制造”完全分散在专用机器与工具 Helper 中**：
  - 化学制毒/制药：`MachineBlender` + `MachineHeatingPlate` + `MachineEvaporator` + `MachineChemFinisher`（`ChemFinisherRecipe`）
  - 3D 打印：`MachinePrinter`（芯片 + 塑料/耗材）与 `MachineBottlePrinter`（空瓶）
  - 弹药复装：`MachineAmmoPress` + `AmmoPressHelper`（火药 + 弹壳 + 底火 + 弹头）
  - 金属熔炼与拆解回收：`MachineFurnace`、`MachineRecycler`（`RecyclerHelper`）、`MachineDeconstructor`（`DeconstructorHelper`）
  - 枪架精加工与改装：`GunFrameHelper.Finish` + `GunModHelper` + `PrecisionToolHelper`
  - 酿酒陈化：`WineHelper` + `MachineWineRack`
  - 基因育种：`MachineDesequencer` + `MachineDnaManipulator` + `MachineHydroponic`

#### (b) 已验证的 PUBLIC C# 访问路径
- 桥接 Mod **不要封装** `CraftingRecipeManager` / `CraftingHelper` / `RecipeManager` / `VendingRecipeManager`（在当铺场景无业务意义）。请直接对接各专用机器（第 4 节）与下文各专用子系统。

#### (c) PRIVATE 字段与踩坑提示
- `CraftingRecipeManager` / `RecipeManager` 仍存在于 DLL 中且具有 `public` 单例/方法，极易被静态扫描误当成当铺合成入口，务必排除。

---

### 5.2 化学精炼封装机：`ChemFinisherUIManager` & `ChemFinisherRecipe`

#### (a) 精确游戏机制与规则
- 当玩家操作 `MachineChemFinisher` 时打开 `ChemFinisherUIManager.Instance`，从 `ChemFinisherRecipe.chemFinisherRecipes` 选择 **8 种固定成品配方** 之一：
  1. `dream_dust`（梦尘）
  2. `nightmare_dust`（噩梦尘）
  3. `caffeine_pill`（咖啡因片）
  4. `zyanide_pill`（氰化物片，高危毒物）
  5. `birth_control_pill`（避孕药）
  6. `fanta_pill`（芬达药片）
  7. `pink_alt_injector`（粉红替代注射器）
  8. `gun_powder`（火药，供给 `MachineAmmoPress`）
- **纯度损耗机制**：`MachineChemFinisher` 压片/封装过程会按 `GetLoss(machine)`% 引入物理杂质（稀释纯度，降低 `CATEGORY_CHEMICAL_PURITY` 档位）；安装 `MODULE_TYPE_CHEM` 化学模组可大幅降低损耗，冲击 Pharma（`>=90%`, +85%）或 Lab Pure（`>=99%`, +135%）。

#### (b) 已验证的 PUBLIC C# 访问路径
- `ChemFinisherUIManager.Instance`（打开/选择配方/触发制作 UI）
- `ChemFinisherRecipe.chemFinisherRecipes`（静态配方集合）
- `ChemicalHelper`、`ChemicalCompositionHelper`、`ChemicalProductHelper`、`ChemicalFeedbackHelper`（读取真实化学成分比例、计算纯度与检测毒性/致死性）。

#### (c) PRIVATE 字段与踩坑提示
- `ChemScannerUIManager` 与 `ChemScanner` 工具仅用于展示扫描仪读数；真实成分数据可直接从物品的 `TagSystem` / `ChemicalCompositionHelper` 公共方法读取。

---

### 5.3 枪械改装与枪械订单：`GunModEditor`（开发工具）vs `GunModHelper` / `GunHelper` / `GunFrameHelper` & `GunOrderData`

#### (a) 精确游戏机制与规则
1. **`GunModEditor` 是开发者/Mod 作者可视化排版工具！**
   - 它用于编辑枪械配件贴图偏移 JSON（`GunMods/placements.json`，由 `GunModPlacements` / `GunModPlacementFile` 加载），**不是玩家的改枪界面**！
2. **玩家真实改枪系统（`GunModHelper` + `GunHelper` + `GunFrameHelper`）**：
   - 每把可改装枪械自带 `item.contentWindow`，由 `GunModHelper.CreateGunModWindow` 构建 **8 个固定 `GameSlotInventory` 配件槽**（顺序已从 IL 逐槽核验）：
     1. **Stock**（枪托，`mech_gun_tag_stock`）
     2. **Rail**（导轨/瞄具，`mech_gun_tag_rail`）
     3. **Magazine**（弹匣，`mech_gun_tag_magazine`）
     4. **Underbarrel**（下挂/激光/握把，`mech_gun_tag_underbarrel`）
     5. **Barrel**（枪管/消音器，`mech_gun_tag_barrel`）
     6. **Special 1 / Special 2 / Special 3**（3 个内部/特殊改装槽，`mech_gun_tag_special1..3`）
   - 装卸配件遵循互斥组规则（`GunModGunRule` / `GunModFit`），变动后自动触发 `GunHelper.UpdateCurrentGunStats(gun)` 重算枪械属性与估值。
   - **枪械维修、拆解与枪架加工**：
     - 维修：`GunHelper.TryRepairGun(gun, repairMaterial)`（提升 `CATEGORY_EQUIPMENT_CONDITION`）；
     - 拆解：`GunHelper.DisassembleWeapon(gun)` / `DisassembleWeaponLossless(gun)`（需精密工具 `PrecisionToolHelper`，产出 `gun_part` 与拆下配件）；
     - 枪架精加工：`GunFrameHelper.Finish(frame, precisionTool)`（将半成品 `GUN_FRAME_TAG` 枪架加工成完整枪械）。
3. **枪械定制订单（`GunOrderData` & `GunOrderItemReward`）**：
   - 3 档难度：`TIER_BASIC`、`TIER_MID`、`TIER_HIGH`（可由橱窗展柜放枪吸引对应档位枪械买家，见 2.4）。
   - **特殊订单变体**：
     - **Best 精品单**：满足最高指标要求可获 **+50%** 溢价奖励；
     - **Service 维修/改装服务单**：顾客自带一把带 `SERVICE_GUN_TAG` 的枪交给玩家按要求改好/修好后归还；
     - **Faction 派系单**：**15%** 概率出现，报酬打 **75 折（-25% 现金折扣）** 但额外奖励派系声望；
     - **Item Reward 以物抵酬单**：**15%** 概率出现，由 `GunOrderItemReward` 从价值 **150%** 的候选物品池中提供 **115%** 预算额度的实物挑选作为报酬。

#### (b) 已验证的 PUBLIC C# 访问路径
- **读取/安装枪械配件**：直接遍历 `GraphUtils.FindChildrenType<GameSlotInventory>(gun.contentWindow)` 获取 8 个配件槽（顺序严格为 Stock, Rail, Magazine, Underbarrel, Barrel, Special1, Special2, Special3），直接对目标 `GameSlotInventory` 调用 `GraphUtils.TryAcceptAll(slot, modItem)` 即可装上（规则与互斥由槽位委托自动校验），装卸后自动更新属性！
- `GunHelper`：`UpdateCurrentGunStats`、`TryRepairGun`、`DisassembleWeapon`、`DisassembleWeaponLossless`。
- `GunFrameHelper.Finish(...)`。
- `GunOrderData`：公共订单字段、需求列表 `GunOrderRequirement`、`GetMarketModifierPercent()`。

#### (c) PRIVATE 字段与踩坑提示
- 千万不要尝试打开 `GunModEditor` 来给玩家改枪！真正改枪只是往 `gun.contentWindow` 的 8 个 `GameSlotInventory` 里放/取配件。
- Service 订单的顾客枪带有 `SERVICE_GUN_TAG`，切勿误卖或拆解！

---

### 5.4 标签机（红/蓝）与伪造标签惩罚机制：`LabelerUIManager`、`LabelerBlueUIManager` & `VendingMachineHelper`

#### (a) 精确游戏机制与规则
1. **红标签机（`LabelerUIManager.Instance` + `LabelerHelper`）——欺诈篡改物品特征标签**：
   - 将红标签机拖到目标物品上打开 `LabelerUIManager`，列出所有通过 `LabelerHelper.CanEditLabel(feature)` 校验的可改特征，允许改写 `feature.fakeCondition` 并将 `feature.SetExposed(false)`（重新隐藏真实瑕疵/低纯度）。
   - **不可编辑黑名单（`LabelerHelper.CanEditLabel` 硬编码排除）**：
     - **`CATEGORY_INGOT_PURITY`**（金属锭纯度）
     - **`CATEGORY_EQUIPMENT_CONDITION`**（装备/枪械成色）
     - **`CATEGORY_WINE_QUALITY`**（葡萄酒品质）
   - 便捷功能：`Repeat()` 按钮记忆 `lastLabels`，支持对同品类批量一键重贴相同假标签。
2. **蓝标签机（`LabelerBlueUIManager.Instance`）——纯外观重命名**：
   - 调用 `GeneralHelper.SetCustomName(item, text)` / `RemoveCustomName(item)` 重命名普通物品或储物舱标签页。**完全合法，零欺诈惩罚**。
3. **伪标售出的精确惩罚结算（`VendingMachineHelper.SettleMislabelledSales()` IL 全量核验）**：
   每晚结算所有通过**自动售货机**、**自动售水机**及**市场委托订单（Marketplace Requests）**交付的伪标商品：
   - **罪名定性（`SecData.CommitCrime`）**：
     - 一般伪标（过期、低纯度水/普通商品、赝品等）→ 累加 `FRAUD`（欺诈罪）涉案金额；
     - **致命/危险伪标**（伪造注射器非正品、或有毒/致死化学品伪标）→ 累加 **`ENDANGERMENT`**（危害公共安全罪）涉案金额！
   - **声望扣除公式**：
     - 单次销售基础声望扣分按 `value / 100.0` 累计；
     - **售货机伪标**：按当前上下城区正向声望占比 `ulRatio = max(0, UL) / (max(0, LL) + max(0, UL))`（全为 0 时默认 `0.5`）拆分为 `FACTION_UPPER_LEVEL` 与 `FACTION_LOWER_LEVEL` 两部分扣分；
     - **售水机伪标**：由 `TrackMislabelledFountainSale(labelPurity, value * weight)` 按所贴假水标签档位分别记入 `fountainMislabelRepLossLL` 与 `fountainMislabelRepLossUL`；
     - **市场委托伪标**：按委托所属派系直接记入 `PlayerStore.requestMislabelRepLoss[factionId]`；
     - **单派系每晚扣分上限**：`SettleMislabelRep` 硬截断在 **`MISLABEL_REP_LOSS_CAP = 20`**（单晚对同一派系最多扣 20 点声望）。
     - 结算完毕写入红色夜间日志（`9c3738`）并清零计数。

#### (b) 已验证的 PUBLIC C# 访问路径
- `LabelerHelper.CanEditLabel(ItemFeature)`、`LabelerUIManager.Instance`（及 `Repeat()`）、`LabelerBlueUIManager.Instance`。
- 零 UI 程序化重命名：`GeneralHelper.SetCustomName(item, name)` / `GeneralHelper.RemoveCustomName(item)`。
- 伪标审计（给 Agent 风险预警用）：遍历待售物品 `item.itemFeatures`，检查 `f.useCondition && f.fakeCondition != null && f.realCondition != null && f.fakeCondition.identifier != f.realCondition.identifier`。
- `PlayerStore.Instance` 公共计数：`vendingMislabelCount`、`vendingMislabelFraudValue`、`vendingMislabelEndangermentValue`、`requestMislabelCount` 等。

#### (c) PRIVATE 字段与踩坑提示
- `VendingMachineHelper.SettleVendingMislabels`、`SettleRequestMislabels`、`SettleMislabelRep`、`AddRepLoss` 均为 `private`（由 `public static SettleMislabelledSales()` 统一驱动）。
- 切勿通过改 `feature.realCondition` 伪装成标签机——标签机只改 `fakeCondition` 并把 `SetExposed(false)`。

---

### 5.5 自动售货机与自动售水机：`StoreVendingMachine` / `StoreVendingFountain`（及遗留 `VendingRecipeManager`）

#### (a) 精确游戏机制与规则
> 注：`VendingRecipeManager` 是遗留 Space Looter 类，**与当铺自动售货机无关**！真实逻辑全部在 `VendingMachineHelper` 与 `VendingFountainHelper`。

1. **自动售货机（`StoreVendingMachine` + `VendingMachineHelper`）**：
   - 存放于 `EmporiumEntry.Instance.vendingMachineElement`（内部含 `vending_machine` 及其 `vending_machine_core`），需先通过野路子网络解锁。
   - **容量与耗电**：初始商品网格 **8×2**，每次扩容增加行数，最高升至 **8×12**；基础耗电 `2`，总耗电 = **`2 + capUpgrades`**。
   - **售货机吸引力（`VENDING_ATTRACTIVENESS` Tag）**：范围 **15..100**。
   - **夜间自动销售概率公式**：
     $$P_{\text{sale}} = \text{attractiveness} \times \text{typeMult} \times \frac{200}{200 + \max(0,\ \text{price})} \times 0.5^{(n - 1)}$$
     - 其中 `0.5^(n-1)` 为**同款重复商品衰减惩罚**（第 1 件 ×1.0，第 2 件同款 ×0.5，第 3 件 ×0.25…——因此售货机务必多品种混放，切忌塞满同一件商品！）；
     - 售出价格附带 `ItemFeatureList.VendingMachineBonus()` 加成，货款暂存于机器 `VENDING_CASH` Tag 中，需通过 `TransferCashToPlayer` 取出。
2. **自动售水机（`StoreVendingFountain` + `VendingFountainHelper`）**：
   - 存放于 `EmporiumEntry.Instance.vendingFountainElement`，基础耗电 **2**，内置 **3 个独立水源槽**（对应标牌档位：`2 = BaseWater`、`1 = HighQualityWater`、`0 = PureWater`）。
   - **夜间售水逻辑（`VendingFountainHelper.HandleNight` & `SimulateWaterSale`）**：
     - 按 `VENDING_ATTRACTIVENESS` 档位（20/30/35/40/50/60/65/70/75/80/85/100）每晚执行多轮虚拟购水：根据吸引力生成不同容量的临时空瓶（`mini_bottle` → `small_bottled_water` → `bottled_water` → `large_bottled_water`），从对应水源槽抽水（`WaterHelper.TransferLiquid`），自动贴上该槽位的固定档位标签并叠加 `VendingMachineBonus()` 结算计入 `VENDING_CASH` 及 `RunStats.OnFountainSale(value)`。
     - **硬拒售低质脏水**：若槽内水源真实纯度为 **`GUTTERFLOW_WATER_DISPLAY`（下水道水）或 `RUST_WATER_DISPLAY`（铁锈水）**，`SimulateWaterSale` 直接 `return` 拒售（但幽灵水 Ghostwater 或基础水放入高质/纯水槽会被卖出并触发伪标惩罚！）。

#### (b) 已验证的 PUBLIC C# 访问路径
- `StoreVendingMachine.Instance`、`StoreVendingFountain.Instance`。
- 实体物品：`EmporiumEntry.Instance.vendingMachineElement.childItem`、`EmporiumEntry.Instance.vendingFountainElement.childItem`。
- 内部槽位与网格：通过 `GraphUtils.FindChildrenType<GameInventory>(vendingItem.contentWindow)` 访问电池槽、商品网格或 3 个水源槽。
- 货款读取：`vendingItem.GetTagReadonly("VENDING_CASH").GetInt()`；提取货款：`VendingMachineHelper.TransferCashToPlayer(...)`（或触发机器内收款按钮/回调）。
- 吸引力读取：`vendingItem.GetTagReadonly("VENDING_ATTRACTIVENESS").GetInt()`。

#### (c) PRIVATE 字段与踩坑提示
- 售货机/售水机实体一旦解锁即设置 `mayInventoryRemoveItemFunc` 锁定在固定槽位中，不能搬进背包。
- 售货机内放 5 件完全相同的低价品会导致第 5 件出货概率仅剩 `1/16`（`0.5^4`），AI 自动补货策略应严格按品种分散上架。

---

### 5.6 水产养殖（`AquacultureItems` / `AquacultureHelper` / `MachineRAS`）

#### (a) 精确游戏机制与规则
- **6 个鱼种（`FishSpecies`）**：
  1. `Tilapia`（罗非鱼，常规肉用）
  2. `GutterTilapia`（下水道罗非鱼，抗污染/抗廉价颗粒）
  3. `GraftTilapia`（移植罗非鱼，可产出高价值 **医用植皮 `TilapiaSkinGraft`** 与 **医用鱼卵 `InitMedicalRoe`**）
  4. `Eel`（鳗鱼）
  5. `ElectricEel`（**电鳗**，存活于 `MachineRAS` 中时每晚可反向发电：不仅自给 RAS 电力，还能为相邻/同组电池与机器充电，且**无视停电 Blackout**！）
  6. `Sturgeon`（**鲟鱼**，可用手术工具 `AquacultureHelper.InitEggSurgeryTool` 活体取鱼子酱！）
- **6 个成长阶段（`FishStage`）**：`Roe`（鱼卵）→ `Fry`（鱼苗）→ `Juvenile`（幼鱼）→ `SubAdult`（亚成鱼）→ `Adult`（成鱼）→ `Elder`（老鱼）。
- **水质污染与饲料污染规则**：
  - `MachineRAS`（基础耗电 5）维护缸内废物/氨氮与过滤状态，需要换水/过滤维持生长；
  - **廉价颗粒饲料污染（Pellet Taint）**：若鱼类进食廉价下水道颗粒（`GutterflowPelletHelper`）的比例超过 **25%**，成鱼会被污染降级为垃圾级（Trash Grade），**除非该鱼种具有 `pelletProof` 属性**（如 `GutterTilapia`）；安全高质饲料为 `IndustrialFishFeedHelper`。

#### (b) 已验证的 PUBLIC C# 访问路径
- `AquacultureItems`、`AquacultureHelper`（鱼类物种、阶段、重量、污染率、手术/发电判定等公共静态方法）
- 枚举：`FishSpecies`、`FishStage`、`FishDiet`
- `MachineRAS` 内部网格/槽位 via `MachineHelper.GetBodyStorage` / `GraphUtils.FindChildrenType<GameInventory>(rasItem.contentWindow)`。

#### (c) PRIVATE 字段与踩坑提示
- 廉价饲料喂食高价值鱼（鲟鱼、移植罗非鱼、电鳗）超过 25% 会永久毁掉其品质评级；务必区分 `GutterflowPellet` 与 `IndustrialFishFeed`。

---

### 5.7 水质液体（`WaterLiquidHelper` 空类 vs `WaterHelper`）与食品系统（`FoodItemHelper`）

#### (a) 精确游戏机制与规则
1. **水质与液体系统**：
   - **`WaterLiquidHelper` 是完全空的类（0 字段、0 方法）**！
   - 真实水体逻辑在 **`WaterHelper`、`WaterFeatureHelper`、`WaterTankHelper`、`WaterTestHelper`、`Liquid`、`LiquidContainerHelper`**：
     - 6 档水质纯度阈值与单价（精确值）：Pure `9990`（200cr/L，+100%）、High Quality `9900`（100cr/L，+50%）、Base `9800`（40cr/L，0%）、Ghostwater `9600`（27cr/L，-33%）、Rustwater `9000`（20cr/L，-75%）、Gutterflow `3500`（10cr/L，-90%）。
     - 混合倾倒（`WaterHelper.TransferLiquid(src, dst)`）：按容积加权混合纯度并自动刷新目标容器的 `CATEGORY_WATER_PURITY` 真实特征！
     - 水质检测：`WaterTestStrip`（一次性试纸，揭露 `WaterStripUIManager`）、`AquaScan`（电子扫描仪，`WaterScannerUIManager`）；净化手段：`MachinePurifier`（耗电 4）、`PortableWaterPurifier`、`UVFilter`。
2. **食品系统（`FoodItemHelper`）**：
   - 活跃当铺使用其卡路里/营养值、生肉/罐头标记与新鲜度（`CATEGORY_FRESHNESS`：Very Fresh +15% / Fresh 0% / Stale -15% / Spoiled -50%）及冰箱保鲜机制；
   - `FoodItemHelper` 中的泡面煮水（`CanCookCupNoodle`）与水壶饮用相关逻辑多为早期生存系统遗留。

#### (b) 已验证的 PUBLIC C# 访问路径
- `WaterHelper`：`IsEmpty(item)`、`GetWaterPurity(item)`、`GetContainerSalePrice(item)`、`TransferLiquid(src, dst)`、`GetLiquidAmount(item)` / `GetMaxLiquidAmount(item)`。
- `WaterFeatureHelper`：`GetConditionFromPurity(int purity)`、`GUTTERFLOW_WATER_DISPLAY`、`RUST_WATER_DISPLAY`。
- `FoodItemHelper`：食品分类与新鲜度查询公共静态方法。

#### (c) PRIVATE 字段与踩坑提示
- 绝不要去引用 `WaterLiquidHelper`（空类）。
- 混倒哪怕少量低纯度水进纯水桶，加权平均后若纯度跌破 `9990`，整桶水价值会从 200cr/L 暴跌至 100cr/L（直接腰斩）！

---

### 5.8 店铺场景交互设施：`StoreBedroll`、`StoreComputer` vs `StorePC`/`PCUIManager`、`StoreLamp`、`StoreRecorder`

#### (a) 精确游戏机制与规则
| 设施类 | 状态 | 精确交互行为 |
|---|---|---|
| **`StoreBedroll`** | 活跃 | 点击 `OnClick()`：关闭当前打开的 `PaperUI`，然后调用 `EndOfDayUIManager.Instance.OpenUI()` 打开每日结算/睡觉面板（选择夜间服务、缴纳账单并推进到次日）。 |
| **`StoreComputer`** | **空桩（死代码）** | **空 `MonoBehaviour`（仅空构造）**，切勿调用！ |
| **`StorePC` + `PCUIManager`** | **活跃（真实电脑）** | 点击 `StorePC.OnClick()` 调用 **`PCUIManager.Instance.ToggleUI()`**，显示 `PlayerStore.Instance.storeRequests`（市场采购委托单列表，供玩家查看并交付物品赚取报酬/声望）。 |
| **`StoreLamp`** | 活跃 | 点击 `OnClick()` 在 **Off → Low → High** 三档灯光间循环；**连续快速狂点会触发 `BreakLamp()` 把灯泡点炸**（需维修/替换或影响氛围）。 |
| **`StoreRecorder` + `RecorderUIManager`** | 活跃 | 点击 `StoreRecorder.OnClick()` 调用 **`RecorderUIManager.Instance.Toggle()`**，回放展示 **`PlayerStore.Instance.dialogHistory`**（历史对话录音记录）。 |
| **`RecordUIManager`**（极易混淆！） | 活跃 | 与 `RecorderUIManager` **完全不是同一个 UI**！`RecordUIManager` 展示的是 **`PlayerStore.Instance.secData`**（安保部门的**玩家犯罪前科记录**、通缉/罚款记录）。 |

#### (b) 已验证的 PUBLIC C# 访问路径
- 睡觉/日结：`EndOfDayUIManager.Instance.OpenUI()`（等价于点击 `StoreBedroll`）。
- 电脑委托列表：`PlayerStore.Instance.storeRequests`（直读数据，无需开 UI）；开关电脑 UI：`PCUIManager.Instance.ToggleUI()`。
- 对话历史：`PlayerStore.Instance.dialogHistory`；开关录音机 UI：`RecorderUIManager.Instance.Toggle()`。
- 犯罪记录：`PlayerStore.Instance.secData`；开关前科记录 UI：`RecordUIManager.Instance` 公共方法。
- 台灯状态：`StoreLamp` 公共方法/属性（控制灯光档位，避免短时间内高频调用 `OnClick()` 触发 `BreakLamp()`）。

#### (c) PRIVATE 字段与踩坑提示
- **三大命名陷阱汇总（务必牢记）**：
  1. `StoreComputer` 是空壳 → 真实电脑是 **`StorePC` + `PCUIManager`**；
  2. `RecorderUIManager`（对话录音机 `dialogHistory`） ≠ `RecordUIManager`（安保犯罪前科 `secData`）；
  3. `WaterLiquidHelper` 是空壳 → 真实水质系统是 **`WaterHelper` + `WaterFeatureHelper`**。

---

### 5.9 暗灯（`BlackLampHelper`）、通用机器面板控件、料斗自动化（`HopperHelper`）与特化机器升级

#### (a) 暗灯（`black_lamp` / `BlackLampHelper`）精确机制
- **生效前提**：暗灯（`identifier == "black_lamp"`）**必须摆放在展示柜（`showcase`）中**才会生效，用于吸引地下黑市窃贼上门兜售低价赃物或补给箱。
- **3 个可切换档位（`BlackLampHelper.TARGETS`）与基础吸引概率**：
  1. `foodThief`（食品窃贼，偷食品杂货）：基础概率 **`30%`**；
  2. `pettyThief`（扒手，偷小件赃物）：基础概率 **`20%`**；
  3. `thief`（小偷，偷补给箱与高价值大件）：基础概率 **`10%`**。
- **概率叠加公式**：最终触发概率受**黑市声望 / 2** 与**展示柜中同档位暗灯数量**叠加影响，封顶上限 **`95%`**（实时值由 `BlackLampHelper.GetChanceForTarget(target)` 与 `GetLampCountForTarget(target)` 读取）。
- **切档操作**：支持直接调用 **`set_black_lamp_target({uniqueId, target})`**（接受 `"foodThief"` / `"pettyThief"` / `"thief"` 及别名 `"food"` / `"petty"` / `"pickpocket"` / `"crate"`）精准设档，或调用 `item_activate({uniqueId})` 循环切换（底层调用 `BlackLampHelper.CycleTarget(item)`）。

#### (b) 全机器与工具面板调节控件（`Machinery*` Widgets）
许多机器与特殊工具在其 `contentWindow` 内部嵌有可交互调节控件（`item_widgets({uniqueId})` 读取、`machine_set_widget` 调节）：
- **`MachineryRadioList` / `MachineryRadioButton`（单选组 / 独立开关）**：
  - 典型应用：**养鼠/畜牧标记笔（`AnimalMarkHelper`）**颜色档位、**自动屠宰机（`MachineAutoButcher`）**工作模式与丢弃开关、**加热板（`MachineHeatingPlate`）**温控档位。
  - 操控：`machine_set_widget({uniqueId, kind:"radio_list", index, value})` / `kind:"radio_button", index, on`。
- **`MachinerySlider`（单滑块）**：
  - 典型应用：**自动喂食器（`MachineFeedDispenser`）**每日喂食量滑块。
  - 操控：`machine_set_widget({uniqueId, kind:"slider", index, value})`。
- **`MachineryRangeSlider`（双端区间滑块）**：
  - 典型应用：**自动屠宰机（`MachineAutoButcher`）**体重上下限区间（`weightMin`/`weightMax`）或年龄区间过滤。
  - 操控：`machine_set_widget({uniqueId, kind:"range_slider", index, low, high})`。
- **`MachineryTabs`（多分页标签）**：
  - 典型应用：**自动屠宰机**按物种分页、**扩容储藏柜 / 超科技货舱（`HyperTechBay`）**多页切换。
  - 操控：`machine_set_widget({uniqueId, kind:"tab", index, tabIndex})`。

#### (c) 料斗自动化管线（`HopperHelper`）与 `item_configure`
- **物品配置入口**：带有配置回调的物品（`canConfigure == true`，即 `MayConfigureSlotItem() && CanConfigureSlotItem()`）可通过 **`item_configure({uniqueId})`** 打开/触发配置。
- **料斗管线（`hopper_action`）**：
  - 将**进料口（Intake）**与**出料口（Outlet）**配对连线后，可自动将产出或溢出物品路由到目标容器，并支持颜色分组与黑白名单过滤。
  - 支持操作：`op="info"`（查看进/出口身份、颜色、已连接目标与过滤配置）、`op="link"`（`intakeId` + `outletId` 配对连线）、`op="unlink"`（断开连线）、`op="set_color"`（设定管线颜色）、`op="set_filter_list"`（配置 `filterList` 过滤白/黑名单）、`op="run"`（立即执行一次搬运并记录）。

#### (d) 特化机器升级与激活（`machine_special`）
针对具备专属升级或开关接口的机器，统一通过 **`machine_special({uniqueId, op, targetMachineId?, upgradeItemId?})`** 调用公开方法：
- **冰箱（`MachineFridge`）**：`fridge_upgrade_storage`（扩容网格，可传 `upgradeItemId`）、`fridge_upgrade_power`（降低耗电，可传 `upgradeItemId`）；
- **制瓶机（`MachineBottlePrinter`）**：`bottle_printer_upgrade`（升级制瓶能力，可传 `upgradeItemId`）；
- **谈价机（`MachineDealMaker`）**：`deal_maker_activate`（消耗高电激活议价成功率加成）；
- **防盗警报器（`MachineAlarm`）**：`alarm_toggle_transmitter`（开关警报发射器）；
- **高级涡轮加速器（`MachineTurboBoosterAdv`）**：`turbo_boost`（配合 `targetMachineId` 加速目标机器）、`turbo_upgrade`（升级至超科技档）、`turbo_feed`（投喂燃料/耗材）；
- **通用模组仓扩容（`MachineHelper`）**：`expand_module`（扩展机器模组网格，最多 3 阶段至 7×5）。

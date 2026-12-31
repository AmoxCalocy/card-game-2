---
id: kd_16876443-f2bb-491f-9661-53b0cba3b249
injectMode: inherit
aiEditMode: inherit
---

# 架构与文件职责（截至 2026-12-31）

## 目录与程序集
- `Assets/Scripts/Core/` — 核心运行时逻辑（程序集 OneJourney.Core，无外部引用）。
- `Assets/Tests/EditMode/` — EditMode 测试（OneJourney.EditModeTests.asmdef，NUnit 风格）。
- `Assets/Tests/PlayMode/` — `OneJourney.PlayModeTests` 在 `SampleScene` 上测试首领奖励、手牌提示、营地交互、队伍编成及牌组与遗物管理。测试使用独立的存档目录和引导键。

## 运行时入口与场景
- `GameBootstrap.cs` — `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`：依次初始化 `GameConfigProvider`、`TutorialProgressService`、`ContentRegistry.LoadAll()`、`RunSession.Reset()` 与 `CampaignSaveService.Initialize()`。**不创建 UI**——UI 由场景承载（MVP 单场景，UI 不跨场景存活）。
- `Assets/Scenes/SampleScene.unity` — 唯一主场景：Main Camera + GameUi 根对象（`GameUi` / `BattleView` / `TutorialCoordinator` / `AccessibilityInputController`）+ Canvas + EventSystem。Canvas 的静态子对象有 `MainMenu`、`MapPage`、`EventPage`、`CampOptions`、`VictoryPage`、`FailurePage`、`TestHud`、`TutorialOverlay`、`HelpPage`、`AccessibilityOverlay` 十个 Prefab 实例；`BattlePage` 与 `RewardPage` 由 `BattleView` 运行时从 Prefab 实例化。场景不包含旧 `TestPage`、`SettlementActions` 或根级种子控件。

## 配置系统
- `GameMode.cs` — 枚举 Development / Testing / Release。
- `GameConfig.cs` — ScriptableObject：`_mode`、`_showTestHud`、`_enableTestEntries`；静态工厂 `Create(mode, showTestHud, enableTestEntries)`。
- `GameConfigProvider.cs` — 静态提供者：`Initialize` 按优先级选择启动模式（`-releaseMode` 锁定 Release、`-testMode` 进入 Testing、Editor 默认 Development、普通独立 Player 默认 Release）；从 `Resources/Configs/GameConfig_<Mode>.asset` 加载，缺失时按模式创建回退配置。`TestToolsEnabled = Active.EnableTestEntries && Mode != Release` 是所有测试 UI 的统一门禁；Release 回退配置也同时关闭 HUD 与测试入口。
- `Assets/Data/Resources/Configs/GameConfig_{Development,Testing,Release}.asset` — 三套配置资产（Release：HUD 与测试入口均隐藏；开发/测试：均开启）。
- `GameConfigProviderTests.cs` — 验证 Release 配置关闭 `TestToolsEnabled`，Testing 配置开启统一测试门禁。

## 会话与流程
- `GameFlow.cs` — 流程状态机：`CurrentState`（唯一状态源）、11 状态转移表（`IsAllowed`）、`TryTransition(to, reason)`（非法转移拒绝且无副作用并打警告）、状态日志 `Log`（上限 100 条，`LastTransition` 取最新）、`Reset` 清空日志、`Changed` 事件；A3-25 的 `RestoreSafeState` 仅允许读档恢复到 Map/Move/Camp，绕过普通转移表但仍重建一条可读恢复日志。`GameState` 枚举值：None/MainMenu/Combat/Map/Event/Camp/NewGame/Move/Reward/Victory/Defeat/Settlement（新状态为追加，旧值不变）。
- `RunSession.cs` — 静态会话数据：随机种子（支持 `-seed <n>` 与 UI 种子输入）、`CurrentState` 委托 `GameFlow`、结算记录列表（上限 20 条）；`StartNewGame`（含阻塞检查 + `GameRandom` 初始化 + `RunRecord.Clear()` + `InitCampaignResources()` + `RegionMap.Generate(Plains)`）、`EnterTestPage`（Combat 时调用 `InitTestCombat` 创建测试战斗；Map 时生成地图；Camp 时补建造调试资源）、`RecordResolution`、`Reset`（清理 `Random`/`RunRecord`/`Records`/`GameFlow`/`PartnerRoster`/`RewardResolver`/`RegionMap`/资源/风险/疲劳；**遗物与首领击败标记跨测试入口保留**，仅新游戏 `StartNewGame` 清零）；`Random` 静态属性；`Changed` 事件驱动 UI 刷新。
- 战役状态（A2-18）：`Food`/`Wealth`/`Reputation`/`Materials`（起始资源）、`Risk`（0-12 区域风险）、`PlayerFatigue`（主角战役疲劳）、`AmbushPending`（危机伏击标记）；`TryMoveToNode(nodeIndex)`（移动结算：Map→Move 状态转移（幂等）→粮食消耗（草原 1/密林 2）→不足惩罚（粮归 0/主角疲劳 +1/风险 +2）→风险增长（基础 +1/+2、精英额外 +1）→阈值 12 重置 5 并检查伏击，返回可读文本，拒绝时资源不变）；`SyncPlayerFromCombat`（胜利时回写旅人的当前生命、疲劳与疾病）；测试辅助 `SetFoodForTest`/`SetRiskForTest`/`SetWealthForTest`/`SetReputationForTest`/`SetMaterialsForTest`/`SetPlayerFatigueForTest`/`SetPlayerDiseaseForTest`。
- `RunSession.StartNewGame` 调用 `PartnerRoster.Clear()`，清空招募和上阵状态，旅人独自站在第 1 位。地图、营地和战斗测试入口同样以旅人独行开始。
- `RunSession.BuildCampaignTeam` 在节点、伏击和事件战斗中复用已确认的队伍，进入战斗时不会自动补人。`CreateCampaignPlayer` 以 `PlayerHp`、疾病及疲劳重建旅人。`PartnerRoster.SyncFromCombat` 回写伙伴状态，将阵亡者移出上阵列表并保留其零生命记录。
- 节点战斗与区域切换（A2-23）：`StartNodeCombat(node)`（战斗/精英/首领节点按种子抽敌人→进入战斗，遭遇类型 Normal/Elite/Boss，首领优先，普通战斗和精英可由伏击替代；**状态转移失败检查**，失败 End+return false）、`StartAmbushCombat`（§9.1：草原 EN01+EN02 / 密林 EN06+EN08，按精英奖励结算）、`AdvanceToNextRegion`（草原首领胜利→密林：保留牌组/伙伴/资源/遗物/建筑，重置风险与区域级一次性标记，Combat→Reward）、`RegionDisplayName()`（奖励区域池）。
- 结局与结算（A2-24）：`SettlementSummary`（结果/原因/用时/区域进度/最终牌组/伙伴/资源/建筑/遗物/种子）+ `LastSettlement` 快照 + `EnterSettlement(victory, reason)`（Victory/Defeat→Settlement）+ `EnterVictoryState`（密林首领胜利）/`EnterDefeatState`（主角死亡）/`EnterRewardState`（普通/精英胜利）+ `MarkSessionStart`（会话计时）+ `RegionMapRegion`；胜利分支统一状态转移（首领密林→Victory、草原→切区域、普通/精英→Reward，修复战斗胜利后状态残留 Combat）；A3-25 起进入结算时先清理战斗临时态并删除活动存档，避免结局后继续到旧检查点。
- 存档协调（A3-25，`RunSession.cs` 内）：`CanCaptureCheckpoint`/`CaptureSaveData`/`TryRestoreFromSaveData` 负责把各静态系统聚合为完整战役快照并在全量校验后一次性恢复；`TryContinue` 按 Map/NodeEntry/Camp 分流，成功后同时写入页面结算记录和 `RunRecord` 的“继续游戏”一般记录；`CompleteRewardAndReturnToMap` 保证奖励完成→清战斗→回地图→存档的顺序；`EventFlags` 保存已完成事件 ID。自动存档调用只放在明确的领域完成点，不订阅通用 `Changed` 事件。
- `GameStartParameters.cs` — 第一版起始参数与全局规则常量（唯一代码来源，对应《MVP 配置表》）：主角 36 血/6 指令伤害、上阵 4 人、牌组 10–30、从首回合起每回合抽 4 张、上限 7 张、能量 3、起始资源（粮 16 财 30 声望 0 建材 0）、粮食不足惩罚（+1 疲劳、风险 +2）、风险常量（阈值 12、危机后重置 5、草原/密林移动 +1/+2、精英额外 +1、营地结算 -2）、起始牌组 10 张（C01×4、C09×3、C17、C33、C36）、垂直切片目标 EN10。

## 内容系统
- `ContentBase`（`ContentModels.cs`）— 内容数据基类 `ScriptableObject`（id/displayName/description）。七类内容：`CardData`（卡牌，cost 0–4、targetType、effectText）、`PartnerData`（伙伴，maxHp 1–100、commandDamage 0–20、role/joinCardId）、`EnemyData`（敌人，maxHp 1–200、intents）、`EventData`（事件，options≥2）、`RelicData`（遗物，effectText）、`NodeData`（节点，enemyPoolIds/eventPoolIds）、`BuildingData`（建筑，四项成本 0–999、effectText）。
- `ContentCatalog.cs` — 静态 ID 清单与引用关系表（伙伴加入卡/建筑解锁卡/事件授予卡/事件战斗敌人），与《MVP 配置表》保持一致。
- `ContentValidator.cs` — 校验纯函数：必填/范围/引用/ID 唯一；`ValidationIssue` 结构可定位到类型[ID]字段。`ContentRegistry`：从 `Resources/Content` 加载全部资产并校验；`HasBlockingIssues` 为 true 时 `StartNewGame` 被阻止；`Clear()` 供测试隔离与修复后重加载。
- `ContentValidationTests.cs` — 12 个 EditMode 用例覆盖全部校验场景，`LogAssert.Expect` 声明预期错误日志。
- `design/content-validation-spec.md` — 校验规范（必填字段表、校验流程、错误格式、新增内容要求）。

## 随机与记录
- `GameRandom.cs` — 可复现且可持久化的随机数器：显式实现与经典 `System.Random` 兼容的内部 56 项状态，提供 `Next`/`NextFloat`/`Shuffle`/`WeightedPick`；A3-25 新增 `GameRandomState`、`CaptureState`/`TryCreate`，使读档后从原随机序列继续，而不是只用种子重开序列。
- `RunRecord.cs` — 本局详细记录（上限 200 条）：5 类 `RecordCategory`（抽牌/敌人意图/地图分支/事件选项/奖励选择）+ 一般；`Log` 写入有序条目、`Clear` 清空、`Entries` 只读访问；溢满时截断并重新编号；A3-25 的 `CaptureSaveData`/`RestoreSaveData` 使继续游戏保留可复现记录。
- `GameRandomTests.cs` — 14 个 EditMode 用例：同种子/异种子、洗牌、加权边界、内部状态往返及经典 `System.Random` 序列兼容。
- `RunRecordTests.cs` — 5 个 EditMode 用例：记录顺序/清空/超上限截断/分类名。

## 安全存档系统（A3-25）
- `CampaignSaveData.cs` — 纯 `[Serializable]` DTO 定义，不执行文件 IO 或游戏逻辑。`CampaignSaveData` 聚合检查点、保存时间、种子与 RNG 内部状态、累计用时、资源、牌组与升级、伙伴、`ActivePartnerIds`（按站位排列的伙伴 ID）、`PlayerPosition`（从 1 起算的旅人位置）、遗物、建筑、事件标记、区域级一次性标记、地图拓扑/路径和本局记录；`SaveCheckpointKind` 仅有 Map / NodeEntry / Camp 三种安全恢复语义。
- `CampaignResourceSaveData.PlayerMissingHp` 为旅人有效生命上限与当前生命之差。伙伴记录 `CurrentHp`。`CampaignFlagSaveData` 保存 `UsedCampAction`、`SharpenPending` 和 `EquipPending`，从营地继续时保留已消耗的机会及下一战准备。
- `CampaignSaveService.cs` — 存档基础设施边界：路径固定在 `Application.persistentDataPath`，外层 `SaveEnvelope` 包含结构版本与 SHA-256；写入先落临时文件，再替换主档并保留备份；读取顺序为主档→备份，备份成功时恢复主档；`CampaignSaveValidator` 在修改运行时状态前检查关键字段、范围、静态目录 ID、队伍、牌组、地图连通性与检查点一致性。文件损坏、字段缺失或版本不支持只返回明确错误，不钳制或猜测修复。
- 当前写入版本 5，支持读取版本 1 至 5。版本 1 通过完整性校验后由 `MigrateVersionOneHealth` 在内存中换算旅人（45 → 36）和阿德里安（42 → 30）的生命。新旧上限都扣除疾病影响，按剩余生命比例向上取整，阵亡者保持 0。换算后再执行完整数据校验，版本 2 及以上不重复换算。
- 版本 3 起保存 `CampaignFlagSaveData.JungleEliteDefeated`。版本 1、2 先按旧容量校验装备，再按当前解锁进度和原顺序截取装备列表。超额遗物仍在收藏，旧档未记录的密林精英进度不推断。
- 版本 4 起保存 `PartnerSaveData.RecruitmentDeclines`，负数视为无效。版本 1 至 3 仅保留去重的 `EventFlags`，按 `PartnerDef.RecruitEventId` 匹配已完成事件，未招募的对应伙伴按放弃一次恢复，其他伙伴为 0。
- A3-27.1 在版本 5 中新增 `RegionMapSaveData.LayerCount`。版本 1 至 4 按四层校验。版本 5 根据实际层数选择旧版构成或当前配置，逐层核对节点类型及数量（包括同层重复的普通战斗）、相邻层连线和已走路径。旧图再次存盘仍保留四层与原有连线。只有生成下一区域或开始新局时才使用新配置。A3-27.2 沿用版本 5，在 `CampaignFlagSaveData` 中将 `SecondRelicSlotUnlocked` 和 `JungleEliteDefeated` 分开保存。旧档保留精英胜利带来的槽位。缺少解锁标记又已完成保底层的存档在继续游戏时补开并保存。Map 检查点计入当前层，NodeEntry 和 Camp 只计入上一层。
- A3-27.6 于 2026-12-31 通过用户验收。`CampaignSaveValidator.ValidateProgress` 在 `ValidateMap` 核对路径与连线后校验检查点和解锁记录。首领仅能从 `NodeEntry` 恢复战斗。若 `Map` 已走完最后一层，原区域将没有可选节点，校验器拒绝该存档。主档无效时按原流程尝试备份。
- `JungleEliteDefeated` 为真时，必须已击败草原首领、当前位于密林，且已完成的路径中至少有一个精英节点。节点入口和营地内都排除当前层。经过精英节点可能实际打的是伏击，因此路径本身不会设置胜利标记。没有精英胜利标记时，仍按当前地图的保底层数校验第 2 槽。
- `CampaignSaveTests.cs` 的四层样本省略旧格式没有的 `LayerCount`、`EncounterSeed` 和 `SecondRelicSlotUnlocked` 字段。测试覆盖旧图再存、跨区后读档、节点随机序列、营地行动和首领入口补开槽位。历史代码生成的样本验证另见[A3-27.6 迁移验证](implementation-plan.md#a3-276-存档升级与兼容p0)。
- 安全点语义：新游戏地图、移动完成后的节点入口、事件完成、营地入口/操作、奖励全部完成并返回地图后写盘。NodeEntry 保存发生在随机抽取节点内容之前，因此战斗/事件/奖励中退出不会保存半结算状态，继续时会恢复 RNG 并从同一节点内容开头重启；Camp 检查点在入口效果结算后覆盖 NodeEntry，避免区域首次效果重复触发。
- 明确不持久化：战斗单位副本、手牌/抽牌堆/弃牌堆/消耗区、回合/能量/护甲/流血/敌人意图、事件待选项、待领奖励和 UI 实例。它们要么由 NodeEntry 重新创建，要么必须在升级为下一安全点前完整清理。
- `CampaignSaveTests.cs` — EditMode 用例：队伍站位与旧存档兼容、全状态与 RNG 往返、三类节点入口恢复、事件/营地/奖励自动存档、战斗中拒绝覆盖、主档回退、双档损坏、缺字段、版本 1 生命换算、营地准备、战后生命及结算删档；测试通过可注入目录隔离真实玩家存档。

## 卡牌系统（A1-13）
- `CardDef.cs` — 卡牌效果类型枚举（28 种 `CardEffectType`：Damage/GainArmor/Heal/Draw/ApplyBleed/ApplyDisease/ApplyFatigue/AddMorale/RemoveBleed/RemoveDisease/RemoveFatigue/RemoveArmor/ReduceIntent/SelfArmor/PartnerArmor/BonusDrawNextTurn/CostReduction/Exhaust/SupplyFood/FocusFire/Taunt/RemoveCapture/RemoveInjury/PartnerDamage/AllPartnerDamage/DrawThenDiscard/DiscardThenDraw/ExhaustThenDraw/Choice）、效果条件枚举（TargetBleedGE2/SelfArmorGE10）、`CardEffect` 结构（Type/P0/P1/Condition）、`CardDef` 数据类（Id/DisplayName/Cost/TargetType/Rarity/Effects）。
- `CardCatalog.cs` — 40 张卡牌静态目录：`All` 只读列表（按配置表 §3 分五类 C01-C40）、`Find(id)`/`Exists(id)` 查找。MVP 阶段为代码内硬编码，后续可迁移至 ScriptableObject。
- `C09 格挡` 以 `Self` 指向第一位存活队员，增加 6 护甲。`C33 包扎` 治疗 6 点后触发 `Exhaust`，未打出时仍随手牌正常弃置。

## 战斗系统
- `CombatUnit.cs` — 战斗单位：`Id`/`DisplayName`/`MaxHp`/`CurrentHp`/`Armor`/`IsAlive`/`IsPlayerCharacter`；`TakeDamage`（优先扣护甲再扣血，返回实际伤害）、`Heal`、`Clone`（独立副本隔离原始数据）；工厂方法 `CreatePlayer`/`CreateCompanion`/`CreateEnemy`。`FocusFireExtra`（集火标记额外伤害）。
- `CombatDeck.cs` — 战斗独立牌堆：`DrawPile`/`Hand`/`DiscardPile`/`ExhaustZone`；`InitFromCampaign`（复制+洗牌）、`DrawToHand`（空堆洗回/手牌上限）、`DiscardHand`（临时卡 `TEMP_` 前缀→消耗区，普通卡→弃牌堆）、`ExhaustFromHand`/`DiscardFromHand`、`Clone`。
- `DrawToHand` 在手牌达到上限时停止，不取走后续卡牌。`BlockedDrawCount` 记录实际因满手少抽的张数，保留到下一次成功出牌或抽牌。`CombatResolver.DrawCards` 返回实际抽牌数，先抽再弃的卡牌也能显示这次少抽的数量。
- `CombatManager.cs` — 战斗生命周期 + 回合结构 + 敌人行动：`Phase`/`TurnPhase`/`TurnNumber`/`Energy`（MaxEnergy=3 每回合重置）；`BeginPlayerTurn` 从首回合开始统一抽取 `CardsPerTurn`（4 张）加 `PendingBonusDraw`，上限 7 张，额外抽牌结算一次后清零；`Morale`/`MoraleUsedThisTurn`/`Plunder`；`CostReductionRemaining`（本回合减费）；`RevealEnemyIntents`（BeginPlayerTurn 揭示敌人意图供玩家规划）、`ExecuteEnemyActions`（攻击/全体攻击/防御/掠夺四类执行，行动前重验目标存活，无目标默认跳过；支持 `TargetsPlayer` 诱饵定向）、`PickDefaultTarget`（第一位存活队员）、`PlayerCharacter()`（获取存活主角）；`CanPlayerAct`/`CanSpendEnergy`/`SpendEnergy`/`RefundEnergy`；`ForceDefeat`/`End`。
- `EndPlayerTurn` 清空能量与本回合减费，调用 `DiscardHand` 后再执行敌人行动。`ClearArmor` 在双方各自回合开始时清除该方剩余护甲。首个玩家回合跳过清除，保留营地整备与遗物的开战护甲。
- `CombatManagerTests.cs` — 覆盖首回合只发 4 张、剩余手牌弃置、额外抽牌到上限、能量恢复和双方护甲生效时段。
- `CombatDeckTests.cs` — 13 个 EditMode 用例：副本独立/洗牌确定/同种子同序/弃牌堆洗回/两堆皆空/手牌上限/弃手牌/消耗/弃单张/Clone/临时卡隔离。
- `CombatResolver.cs` — 目标选择与伤害结算：`ResolveTargets`（六种 TargetType，仅存活单位，无目标 out issue）、`ApplyDamage`（护甲吸收→生命→死亡→CheckEndCondition，返回可读结算文本；接入士气和集火标记）、`PlayCard(int handIndex, CombatUnit selectedTarget)`（完整出牌管线：费用校验→目标解析→移除手牌→`ApplyEffect` 分发 28 种效果→弃牌/消耗→结束检查）、`PlayTestCard`（保留为 Obsolete 测试兼容入口；`GameUi` 已不再绑定旧 TestPage 调试按钮）。
- `CombatResolverTests.cs` — 18 个 EditMode 用例：目标范围/死亡排除/无目标报错/护甲恰好吸收/伤害多1/单体只伤一个/全体伤全部/批内击杀胜利/批内跳过死目标/能量不足/无目标退款。
- `CombatStatus.cs` — 状态规则统一入口：上限常量（流血 5/士气 3/疾病 3/疲劳 3/护甲 30）、每层效果（疾病 -4 最大生命/疲劳 -5 护甲上限 -1 指令伤害/士气 +2 伤害）、施加叠加（钳上限、不作用于死亡单位、疾病钳当前生命、疲劳钳护甲）、移除、`TriggerTurnStartBleed`（真实伤害=层数，伤害后 -1，致死触发结束检查）、`TriggerTeamTurnStartBleed`。
- `CombatStatusTests.cs` — 16 个 EditMode 用例：流血叠加/真实伤害/衰减/致死/死亡不施加/疾病上限钳制/疲劳上限钳制/士气加成重置/多状态共存顺序。
- `CampaignDeck.Cards` 保存持有顺序，`Active` 是出战列表，备用为两者按副本数相减。`CloneCardList` 仅复制出战牌供节点、伏击、事件和测试战斗使用。`AddBlockReason` 统一检查同名上限与总上限。新牌优先出战。删除优先用备用副本，低于最低出战张数时自动补入最早获得的备用牌。删除最后一份时同步移除升级标记。
- `JourneyRules.cs` 从 `Assets/Data/Resources/Configs/JourneyRules.json` 读取容量、槽位、事件权重、价格及 40 张卡的升级效果参数。`CardCatalog.Upgraded` 缓存独立定义并保留目标、费用及效果条件，`ForCampaign` 按本局升级 ID 返回实际定义。`CombatResolver`、手牌、战利品与牌组共用定义。减费在目标和能量校验成功后消费。`CombatManager` 在胜利时结算补给牌的粮食与疲劳恢复，战斗结束清除待结算值。
- `RewardResolver.cs` — 战斗奖励（A2-16）：按遭遇类型生成资源+卡牌选项；`PendingOptions`/`ClaimCard`（先校验容量并加入牌组，成功后只移除卡牌选项，遗物保留——A2-23 起卡牌与遗物各选一个）/`ClaimRelic`（领取后只移除遗物选项，卡牌保留）/`SkipReward`/`Clear`；A2-20：资源奖励由 `RunSession.ApplyCombatRewards` 在胜利时钳制入账（跳过只放弃卡牌）；A2-21：池逻辑重构为 `BuildRegionPool(region, commonOnly)`（区域来源卡 + 建筑奖励卡 B03：C04/C11、B04：C34/C37/C40 跨区域进池），新增 `RewardPoolContains(region, cardId)` 池内容直查；A2-22：遗物奖励（配置表 §5.1）精英 +2 件、首领 +3 件（`GenerateRelicOptions`：未持有池、已持有不重复、BossOnly 仅首领出），`RewardOption.RelicId`。
- `PartnerDef.cs` / `PartnerRoster.cs` — 管理 8 名伙伴的招募、上阵、生命、疾病、疲劳和忠诚度。`FormationIds` 将旅人插入伙伴序列，`SetFormation` 校验旅人恰好一位、总人数不超过 4、伙伴已招募且存活、ID 无重复。`BuildCombatTeam` 按确认的站位建队。`SyncFromCombat` 移除阵亡伙伴时保留其余队员的相对顺序。
- `RunSession.TryApplyFormation` 只接受地图和营地的调整，确认后写入对应安全检查点，写入失败恢复原队伍。编队不消耗营地行动。
- 新局保存 `PlayerPosition = 1` 和空的 `ActivePartnerIds`。`PartnerRoster.RestoreSaveData` 按存档恢复招募状态和上阵顺序。旧档缺少 `PlayerPosition` 时沿用 `SetActiveTeam` 的默认站位，有上阵伙伴时旅人在第 2 位，否则旅人独行。读档不会自动招募或补入阿德里安。
- `FormationView.cs` / `Assets/Prefabs/FormationOverlay.prefab` — `SampleScene` 的 `GameUi` 持有全屏队伍管理面板引用。地图和营地可编辑，事件、战斗和奖励页只读。营地按已确认顺序排列队员，后备列在末尾。
- `RunSession.ApplyRecruitment` 处理事件直接招募和事件战斗胜利招募。阿德里安（P01）通过 `EventCatalog` 中 E04「受伤哨兵」的「救治」选项走通用招募流程。新伙伴进入后备，`NewPartnerId` 让 `GameUi` 在返回地图时自动打开一次编队面板。若直接指定事件重复招募，仍增加 10 忠诚度且不触发弹窗。正常地图抽取会排除已招募伙伴的招募事件。
- `EventDef.RecruitPartnerId` 检查直接招募与战斗胜利招募奖励。`RunSession.RecordEventCompletion` 在即时结算或事件战斗胜利发奖后记录事件 ID。若对应伙伴仍未加入，则将其 `PartnerState.RecruitmentDeclines` 加 1。`PartnerRoster.Clear()` 在新局清零，读档按伙伴恢复。
- `StartEventFromNode` 使用 `GameRandom.WeightedPick` 按节点原顺序抽取。`EventDrawWeight` 对普通事件返回 `EventWeight`（10000），已招募返回 0。未招募时，每放弃一次乘以 `DeclinedRecruitmentWeightPercent / 100`（默认 0.5），最后取整且最低为 1。若池内所有权重为 0，改抽本区域普通事件。继续游戏从节点入口恢复随机状态和放弃次数，未结算的选择不计数。
- `CardCatalogTests.cs` — 覆盖卡牌定义、出牌流程、格挡数值、包扎打出与未打出时的去向、满手时先抽再弃的实际张数。
- `PartnerRosterTests.cs` — 16 个 EditMode 用例（A2-15）：数据完整性/招募/上阵上限/未招募拒绝/死亡拒绝/BuildCombatTeam/SyncFromCombat/Clear。
- `CampaignDeckTests.cs` — EditMode 用例（A2-16）：牌组初始化/上下限/独立副本/奖励生成/领取/跳过。
- `EnemyUnit.cs` — 敌人单位（继承 CombatUnit）：`EnemyIntentExec`（攻击/全体攻击/防御/掠夺 + 副作用 BleedStacks/DiseaseStacks + 诱饵标记 `TargetsPlayer`）+ `RollIntent`（种子驱动加权抽取）+ 10 种敌人工厂（EN01-EN10，按配置表 §5）；草原 EN01–EN05 生命依次为 32、26、42、40、66，最高单次伤害依次为 8、8、12、13、15。密林 EN10 生命为 68；EN01/03/04/05/07/08/09/10 的防御意图护甲依次为 5/5/5/8/4/6/5/9。
- `EnemyIntentTests.cs` — 覆盖意图抽取与执行、默认目标、草原五种敌人的生命与伤害预告、密林首领生命及八种防御意图。
- `EncounterConfig.cs` — 9 组遭遇表（草原普通×2/精英/首领，密林普通×3/精英/首领，含标签/区域/类型）；`RunSession._testEncounterIndex` 翻页选择。

## 绕过精英的核心功能解锁验证（A3-27.5，2026-12-31 用户验证通过）
- `RegionTransitionTests.cs` 用种子 1 从新局逐层移动，检查地图上的 `CanEditFormation`、`CanEditInventory`、`RelicManagementUnlocked` 和 `RelicSlots`。旅人保持初始牌组和空遗物收藏。草原首领战前，`BuildBlockReason` 提示需要击败首领。进入密林后，这条路线的城镇建筑仍因建材不足而不可建。
- `BossRewardTests.cs` 用种子 118 从开局存档进入 `SampleScene`，通过界面完成招募、建设、领奖、换位与牌组和遗物的跨页确认。密林第 4 层离营后第 2 槽开放，`JungleEliteDefeated` 仍为假。进入 EN10 战斗时核对艾达在前排且铁锅已装备，胜利后检查结算页。
- 两条路线均使用生成的地图与实际资源结算，战斗直接击败敌人后调用 `CombatManager.CheckEndCondition`。复现步骤见[A3-27.5 路线记录](implementation-plan.md#a3-275-检查核心功能解锁p1)。

## 六层路线招募验证（A3-27.4，2026-12-31 用户验证通过）
- `RecruitmentRouteTests.cs` 在 EditMode 中关闭自动存档，用独立的 `GameRandom` 从 `RegionMap.ReachableNext()` 选路。通过 `RunSession` 执行移动、伏击、入营和事件选择。战斗直接击败敌人，再由 `CombatManager.CheckEndCondition` 结算资源、战斗招募和区域切换。
- 两组各 1,000 局，逐步核对实际招募人数，检查已招募伙伴的事件不再出现。测试结果 XML 的 `output` 记录各伙伴的遇到次数和成功人数。抽样方法与结果见[A3-27.4 招募抽样](implementation-plan.md#a3-274-验证长路线上的伙伴招募p1)。
- `EventTests.cs` 对照固定节点种子验证放弃 0 至 4 次后的相对权重、其他伙伴和普通事件的权重、新局重置及 E18 胜利奖励只结算一次。种子 14 的两条自然路线另由 `RecruitmentRouteTests` 覆盖，保留原始地图连线、事件池和节点种子。

## 粮食与风险（A3-27.3，2026-12-25 用户验证通过）
- 新局使用 `GameStartParameters.StartFood` 的 16 粮，读档保留原粮食和风险。存档格式仍为版本 5。`CampaignSaveValidator`、移动和侦察均读取 `RiskThreshold`（12）。事件增加风险时最多到 12，下一次移动结算时检查伏击。
- `TryMoveToNode` 先计入缺粮、区域移动及精英额外风险。达到阈值后风险回落到 5。普通战斗、精英或事件被伏击替代。营地仍正常结算风险 -2，保留待触发伏击。首领优先，进入时取消伏击，恢复旧首领入口时也会清除遗留标记。
- `GameUi.BuildMapRiskHint` 在只剩首领时显示优先规则。`MoveCostTests`、`RegionTransitionTests`、`CampaignSaveTests`、`MapPageTests` 覆盖 12 步耗粮、风险边界、战利品、侦察、营地与首领入口。

## 区域地图（A3-27.1，2026-12-24 用户验证通过）
- `JourneyRules.json` 的 `MapLayers` 定义两区共用的候选节点。数组长度决定层数，每行的 `Nodes` 保留重复项。新图每区 6 层、16 个候选节点，逐层构成见 [MVP 配置表 §9](mvp-configuration-tables.md#9-两区域地图配置)。草原普通敌人池 EN01/02/04、精英 EN03、首领 EN05、事件 E01–E10。密林普通敌人池 EN06/07/09、精英 EN08、首领 EN10、事件 E11–E20。
- `RegionMap.Generate` 用同一个 `GameRandom` 洗牌和决定相邻列斜线方向。起点连接第一层所有节点，非首领层等宽且同列相连，相邻两列之间每次只加一条斜线。第五层全部通往首领。三列中只有两个精英节点，至少有一列可绕过全部精英。生成时拒绝非法类型、非末层首领、列数不符或精英总数达到列数的配置。
- `TryMoveTo` 检查下一层、连线与访问记录。`ReachableNext` 提供可选节点。`CaptureSaveData` 和 `RestoreSaveData` 保存并恢复层数、节点顺序、内容池、连接、当前位置、访问集合和路径。读档不重新生成地图，也不消耗地图随机数。
- `RegionMapNode.EncounterSeed` 和 `RegionMapNodeSaveData.EncounterSeed` 保存每个节点的遭遇种子。生成地图后，`AssignEncounterSeeds` 复制随机状态，按节点顺序生成正整数。旧档缺失字段按 0 处理，只给当前层之后的节点补种子。旧档当前入口仍使用存档中的战役随机状态，负数种子拒绝读入。
- `RunSession.ScoutEncounter` 与节点结算共用 `ResolveNodeEnemy`、`ResolveNodeEvent`。预览不推进战役随机数。下一步会计入粮食不足、移动风险和已待触发的危机，普通战斗、精英和事件可能被伏击取代。营地不显示遭遇，首领照常显示。第二层沿当前可达路线按当前招募权重预估，前一步结算后重新计算。
- `RegionMapTests` 对草原和密林分别用种子 1–100 遍历路线，核对逐层构成、无死路、精英可选和同种子复现。`CampaignSaveTests` 覆盖旧草原原路续玩、转入新密林以及层数、构成、连线损坏时拒绝恢复。

## 地图界面 Prefab（A3-27.1）
- `MapPageView.FitPanels` 按可用宽高等比缩放 `MapPage.prefab` 的顶栏与路线区。顶栏显示当前层、总层数、剩余层数、资源和风险。上阵诺克斯或装备旅人罗盘时，选中节点显示后续路线，取消恢复进度。
- `RunSession.ScoutRange` 按存活且上阵的 P03 和已装备的 R01 各增加一层。`MapPageView.RefreshScouting` 在地图刷新、选择和取消时更新节点。全图保留类型与图标，已侦察节点在层数位置显示遭遇名。选中路线后将第二层预览限制在该路线，标为「预计遭遇」，仍不可点击。确认编队或换装后刷新地图。
- `RowY` 根据 `RegionMap.LayerCount` 和节点区高度排列起点与各层，节点、路线、辅助线和层级标签共用纵坐标。上下预留半个节点高度和 12 个本地单位的描边空间。新图显示七行，旧图显示五行。多余的辅助线和标签隐藏后可复用。
- `MapPageTests` 覆盖全图边界与文字、默认焦点、两层侦察、选中路线过滤与取消恢复、鼠标二次点击入营、第五层路径高亮与键盘提交进入密林首领战。
- A3-27.7 于 2026-12-31 通过用户验收。`MapPageTests.ChangeLoadout_JungleMap_RefreshesScoutingOnlyOnApplyAndRestoresOnContinue` 使用种子 71，在 `SampleScene` 中通过编队和牌组、遗物面板操作。取消时保留原配置，确认后检查地图节点文字。返回主菜单再继续游戏后，核对上阵顺序、出战牌数、已装备遗物和地图焦点。全过程保持在密林起点，操作前后的 `GameRandom.CaptureState()` 完整状态一致。
- `Assets/Prefabs/MapNode.prefab` / `MapNodeView.cs` — 单个地图节点模板与视觉状态组件：未来/可达/当前/已访问四态，节点类型徽标、层数和状态文字；只有可达节点可交互，首次点击进入选中态，第二次点击通过回调交给 `GameUi.OnMapNodeClicked` 执行领域移动，`Esc` 可取消首次选择。
- `GameUi.RefreshMapPage` — `GameUi` 与地图 View 的适配层：传入 `RegionMap.Nodes/Path/VisitedIndexes/ReachableNext`、当前资源与风险文本；旧 `MapNodes` 纵向按钮生成逻辑已删除，地图规则仍全部归 `RegionMap`/`RunSession`。

## 队伍管理界面（2026-12-22）
- `FormationView` 按画布可用空间等比缩放面板。左侧用 `Active/Slot` 和 `Reserve/Row` 两个模板展示 4 个上阵位和每页 5 名后备。选中新招募或刚下阵的伙伴时自动翻到对应页。首名存活队员标记为前排。右侧 `Detail` 显示所选队员的生命、忠诚度、状态和特质说明，战斗时优先读取战斗副本。协同技暂未开放。
- `FormationCard.cs` 处理选中和上阵卡拖放。拖到另一名上阵队员或使用“换位”后选择目标均交换两个位置。换位选人时 Esc 先退出选人。取消、关闭或普通浏览时按 Esc 放弃草稿，只有“确认编队”调用 `RunSession.TryApplyFormation`。满员时仍须先下阵，旅人不可下阵，阵亡伙伴不可上阵。
- `FormationFrame.cs` 绘制切角框和渐变。临时图集 `Assets/Art/UI/FormationPlaceholder.png` 按 Sprite 切片使用。正式立绘可在预制体的 `FormationView._art` 中按角色 ID 替换 `Portrait`、可选的 `ReservePortrait` 和 `RoleIcon`。背景和按钮图标直接绑定在预制体的 Image 上。
- `FormationTests.cs` 覆盖拖动与按钮换位、取消、确认读档、只读查看、新伙伴定位、满员限制、后备翻页和营地队伍刷新。

## 常驻牌组与遗物
- `InventoryView.cs` 负责 `InventoryOverlay.prefab` 下的牌组页 `DeckPanel` 和遗物页 `Panel`，统一缩放、切换标签和管理草稿。切换标签保留两页修改，取消或关闭放弃两页草稿。按 Esc 优先退出排序菜单、交换或替换选择，再次按 Esc 关闭面板。
- 地图与营地可编辑，事件、战斗和奖励页只读。确认配置时，`RunSession.TryApplyLoadout` 校验当前状态、卡牌副本数、出战与备用容量、装备归属和槽位。两页一次提交并写入安全检查点，写盘失败恢复原配置。
- `HasLoadout` 区分旧档和主动清空装备。`ActiveCards` 及 `EquippedRelicIds` 保存确认顺序。旧档按持有列表取前 15 张出战，按已解锁槽位从遗物列表开头装备，超额同名牌保留。`CampaignSaveValidator` 在恢复前核对两份列表。
- `RunSession.CampCardService` 通过副本结算永久删牌或同名升级，验证营地、建筑、财富和下限。先消耗免费升级机会，再按配置收费。操作失败回滚财富、牌组和免费次数。确认弹窗显示成本、删牌后补位或升级预览。服务独立于免费行动。
- `GameUi.AddJourneyButtons` 在地图、营地、事件、战斗和奖励页放置「队伍」「牌组」。`RunSession.RelicManagementUnlocked` 控制「遗物」按钮和页签的可见性。解锁前禁止打开遗物页，牌组管理仍可用。`SampleScene` 的 `GameUi` 持有 `InventoryOverlay.prefab` 引用，首次打开时实例化 `InventoryView`。营地原有「牌组管理」也打开该窗口。切页时关闭弹窗，Esc 只退出当前弹窗，焦点交回原页面。
- `GameUi.OpenInventory` 首次打开面板时检查 `_inventoryPrefab`。若导入新资源后已打开的场景仍缺少引用，仅在 Unity 编辑器内通过 `AssetDatabase.LoadAssetAtPath` 从 `Assets/Prefabs/InventoryOverlay.prefab` 重新取得并缓存 `InventoryView`。正式版依赖 `SampleScene` 的序列化绑定。引用仍为空时记录明确错误并停止实例化。
- `DeckPanelView.cs` 从 `RunSession.CampaignDeck` 读取持有列表，逐张扣除出战草稿中的副本来重建备用栏。两栏各 3 列 × 5 行，独立排序和筛选。`DeckCardTile.cs` 保留副本在原列表中的索引，拖动或点选交换时只处理目标副本。中间箭头可在容量和出战下限允许时移动单张。排序和筛选不改变抽牌顺序。
- 牌组详情用 `CardCatalog.ForCampaign` 展示费用、类别、稀有度和效果，标明初始与升级状态，分别统计同名卡的出战和备用张数。面板显示出战均费，战斗中额外显示手牌、抽牌堆、弃牌堆和耗尽区数量。
- A3-27.2 于 2026-12-24 通过用户验收。`RunSession.SlotsFor` 根据 `GrasslandBossDefeated` 和 `SecondRelicSlotUnlocked` 读取 `InitialSlots`、`PlainsBossSlots`、`JungleEliteSlots`，依次开放 0、1、2 槽。草原首领胜利后先开放管理与第 1 槽，再领奖。开槽不会自动填入之前收藏的遗物。
- `JourneyRules.json` 的 `JungleEarlySlotLayer` 和 `JungleGuaranteedSlotLayer` 分别为 3 和 4。旧四层密林使用第 2、3 层。`CombatManager` 在密林精英节点胜利后调用 `MarkJungleEliteDefeated`，仅在提前解锁层于领奖前开槽。危机伏击和事件战斗不算精英胜利。
- `RunSession.ReturnFromNode` 在事件结算、战斗奖励处理完成或 `LeaveCamp` 离营并成功返回地图后检查保底进度，再保存地图。第 4 层触发事件战斗或伏击同样在返回地图后达成保底。仅进入营地或使用免费行动不算完成。提前解锁后经过保底层、再击败第 5 层精英均不会重复开槽。
- 首次解锁写入 `RunRecord` 与结算记录。`BattleView` 在奖励页提示提前解锁，`GameUi` 在地图顶栏提示进度解锁。一次性提示不写入存档。`CampaignSaveTests` 覆盖不同节点、读档和防重复，`BossRewardTests`、`InventoryTests` 与 `MapPageTests` 检查领奖、锁定文案和离营提示。
- `RelicPanelView.cs` 固定展示 3 个位置，按 `RunSession.RelicSlots` 标记可用槽位。第二槽按地图层数提示精英提前解锁与完成指定层解锁两种条件，第三槽暂未开放。收藏栏从 `RunSession.Relics` 排除草稿中已装备的遗物，每页 3 列 × 2 行，可切换未装备、探索和战斗筛选。`RelicTile.cs` 处理选择与拖放，支持装备、换位、替换和卸下。卸下后后续装备前移，收藏栏定位到刚卸下的遗物。
- 遗物详情对照草稿和已确认装备显示待确认状态。效果来自 `RelicCatalog`，区域次数读取 `RunSession` 的铁锅、医师药箱和商队印记状态，战斗触发记录读取 `CombatManager` 的狼牙坠饰和指挥旗状态。换装不重置区域次数。
- 两页没有待确认的改动时，营地可按原条件使用永久删牌、铁匠铺升级或医师药箱治疗。药箱仅在移除疾病或疲劳成功后扣除机会并写入营地存档。
- 临时图集 `Assets/Art/UI/DeckArtPlaceholder.png` 与 `RelicPlaceholder.png` 按 Sprite 切片使用。在预制体上按 ID 替换 `DeckPanelView._art` 的缩略图和插画、`RelicPanelView._art` 的图标、底座和详情图。`RelicArtwork.cs` 负责图像边缘渐隐。
- `InventoryTests.cs`、`BossRewardTests.cs` 使用独立临时存档和引导键，覆盖双栏独立筛选与排序、满栏单张交换、出战下限、锁定槽保护、全部卸下后翻页、跨页取消与确认、永久删牌扣费、营地服务、战斗只读和事件与奖励上下文。`OpenRelics_MissingEditorReference_RestoresOverlayAndShowsSavedRelics` 模拟编辑器引用丢失，验证读档后两件遗物均可见且牌组仍可打开。

## 遗物系统（A2-22）
- `RelicCatalog.cs` — 8 件遗物静态目录（配置表 §7）：`RelicDef`（Id/DisplayName/EffectText/BossOnly）；R01 旅人罗盘（装备后侦察一层，和上阵的 P03 叠加为两层）/R02 铁锅（每区域首次进营地粮 +4）/R03 琥珀护符（每场战斗开始全队 +3 护甲）/R04 医师药箱（每区域可在营地移除疾病或疲劳一次）/R05 商队印记（每区域首次事件财富 +5）/R06 狼牙坠饰（每场首次普通伤害 +3）/R07 指挥旗（每场首张战术卡 -1 费）/R08 不熄灯（BossOnly，首领战开始 +2 士气）。
- 触发接入：`RunSession.Relics`（持有记录，**跨测试入口保留**、新游戏 `StartNewGame` 清零）+ `AddRelic`/`HasRelic`（持有）和 `IsEquipped`（实际生效）。新获得的遗物有空槽时自动装备，无槽时只收藏，重复转财富，换装保留区域标记；R02 在 `EnterCampNode`（与 B01 同时触发时共 +7 粮食）、R04 `RelicClinicAvailable`/`RelicClinic`（区域级一次）、R05 在 `ApplyEventOptionEffects`（与 B05 市集叠加，事件财富首次 +10）；`CombatManager.ApplyCombatStartRelics`（R03 全队护甲、R08 首领战士气）+ 战斗级标记 `RelicWolfUsedThisCombat`/`RelicFlagUsedThisCombat`（End 重置）；`CombatResolver` R06（首伤 +3，`RelicWolfBonus` 常量）+ R07（首张战术卡 C25-C32 减 1 费）+ `IsTacticalCard`；`Init` 内 `CurrentEncounterType` 先于战斗开始应用（R08 判断首领战）。
- 奖励接入：`RewardResolver.GenerateRelicOptions`（精英 2 / 首领 3，已持有不重复）；`BattleView.ShowRewardPage` 将遗物实例化到 `RewardPage/Content/RelicSection/RelicOptions`，`RelicReward.prefab` 负责横向金色槽视觉，点击后调用 `ClaimRelic` 加入持有。
- `RelicTests.cs` — 26 个 EditMode 用例：目录/每件触发时点与一次性/叠加（R02+B01、R05+B05）/奖励生成与领取/战斗级标记重置/Reset 保留+新局清零。

## 营地行动与建筑系统（A2-21）
- `BuildingCatalog.cs` — 5 座一阶建筑静态目录（配置表 §8）：`BuildingDef`（Id/DisplayName/Type 营地或城镇/CostWealth/CostMaterial/CostReputation/RequiresBossDefeated/EffectText）；B01 储粮帐篷（2 建材）/B02 野战医棚（15 财 2 建材）/B03 铁匠铺（30 财 5 建材 5 声望，需首领）/B04 医馆（25 财 4 建材 5 声望，需首领）/B05 市集（30 财 5 建材 5 声望，需首领）；`Find(id)`。
- `CampAction.cs` 定义存档枚举 None、Rest、Sharpen、Equip、Gather（0–4）。`GameUi` 展示可用状态、选择目标和确认框。`RunSession.CampActionBlockReason` 检查资格，`UseCampAction` 仅在成功后记录选择、收益并存档。每次入营最多使用一次免费行动，建筑和服务独立结算。
- 篝火为一名生命未满或疲劳的存活队员恢复有效生命上限的 30%（向上取整），并减 1 层疲劳。搜集增加 3 粮食和 1 建材，受各自上限限制。打磨与整备分别写入待生效标记，不能重复准备同一项。
- `CombatManager.Init` 通过 `ConsumeCampPreparation` 取出并清除准备标记。整备为每名存活上阵队员增加 4 护甲，与 R03 叠加为 7。打磨设置 `SharpenReady`，由 `CombatResolver.ApplyDamage` 在己方首次普通伤害时增加 6 并清除。
- `EnterCampNode` 重置本次行动、风险减 2 并结算入营效果。B01 建成时粮食 +3，每区域首次持有它入营再 +3。B02 每次入营为旅人和所有已招募的存活伙伴各恢复 3 生命，包括后备。`CampClinic` 另可移除 1 层疾病。恢复 Camp 检查点不重新执行入营效果。
- `BuildBlockReason` 校验成本、前置与重复建造，`TryBuildBuilding` 扣费并登记。草原首领胜利后开放城镇建筑。B03 建成后首种卡免费升级，之后每种 15 财富，B04 提供医馆服务，B05 每区域首次事件财富 +5。
- 营地测试入口补调试资源（建材 10/财富 50/声望 10）便于 Play 验证建造。
- `BuildingTests.cs` — 23 个 EditMode 用例：目录/建造/成本不足/重复/首领前置/建筑效果/B05/Reset。

## 事件系统（A2-19）
- `EventCatalog.cs` — 20 个事件静态目录（配置表 §6，与 CardCatalog/EnemyUnit 同模式：代码内硬编码，可复现）：`EventDef`（Id/DisplayName/Description/Region/Category/Options）、`EventOptionDef`（条件/支付/即时结果/招募/获得卡与遗物/移除卡/升级/状态移除/事件战斗与胜利额外奖励）、`EventOptionCondition`（PayResource/HasPartner*/ReputationAtLeast/HasRemoveableCard 等 8 种）、`EventStatusChoice`（FatigueSingle/DiseaseAll/DiseaseOrFatigueSingle）；`Find(id)`。
- 事件结算（RunSession 内）：`StartEventFromNode`（地图事件节点按种子和当前权重抽取）/`StartEvent`（测试与节点进入，Event 状态幂等）/`EventOptionBlockReason`（资源/伙伴/卡牌/声望及状态目标校验，返回禁用原因）/`ChooseEventOption`（即时与战斗选项校验后支付；需要移除卡、升级卡或选择单位的选项只进入待选态，暂不扣费）/`ChooseEventCard`、`ChooseEventStatusUnit`（最终目标再次校验成功后支付并结算）/`CancelEventChoice`（只退出待选态并留在当前事件，资源、牌组、队伍与记录均不变）/`ApplyPendingEventCombatRewards`（胜利额外奖励仅结算一次，由 CombatManager 胜利分支调用）/`ClearPendingEventCombatRewards`（失败清除，防残留）；`Relics` 遗物持有记录；`EventFlags` 记录已完成事件 ID；事件完整结束回 Map 后触发安全存档，事件选择或事件战斗中不写盘；`PlayerDisease` 为主角战役疾病。状态目标规则：E10 需至少一名存活单位有疲劳，E14 需至少一名存活单位有疲劳或疾病，否则选项置灰且不得进入待选状态。
- 资源钳制：事件与移动结算统一用 `Clamp` 保证粮 0-30/财 0-999/声望 0-100/建材 0-99/风险 0-12 不为负；招募伙伴已招募→忠诚 +10、阵亡→选项禁用（配置表 §6 通用规则）。
- `EventTests.cs` — EditMode 用例：目录完整性/每选项结算/条件不满足/事件战斗胜利与失败/卡牌与状态子选择/忠诚规则/资源钳制；含 E10/E14 无合法状态目标时拒绝且不进入空子选择的回归覆盖。

## 基础引导与规则说明（A3-26）
- `TutorialContent.cs` — 引导与帮助文本的唯一目录：8 个 `TutorialTopic`（地图移动、粮食、出牌、共享能量、敌人意图、奖励、事件选择、营地建筑）和 5 个 `HelpSection`（总览、卡牌、状态、资源、图标）；每条引导包含标题、摘要、详情及关联帮助分类。
- `TutorialProgressService.cs` — 当前活动战役的引导进度服务：用 PlayerPrefs 位掩码在退出/继续之间保留确认状态，`Complete`/`SkipAll` 仅写引导位，不触碰 `RunSession`。`BeginNewRun` 在普通新游戏、指定种子、同种子重开和失败后新游戏时清零；继续游戏不调用它，因此保持当前存档进度。提供隔离存储键与重载接口供测试使用。
- `TutorialCoordinator.cs` — 场景级队列协调器：按机制首次出现去重入队，地图两条和战斗三条保持固定顺序；管理“知道了 / 查看详情 / 跳过全部”、帮助页层级、静态与运行时 `HelpButton` 注册，以及 Development/Testing 的重置入口。
- `TutorialOverlayView.cs` / `Assets/Prefabs/TutorialOverlay.prefab` — 全屏模态引导层：展示总进度、标题与摘要并阻挡底层点击；关闭当前主题才展示下一条，查看详情时 `HelpPage` 覆盖其上，关闭帮助后回到原引导。
- `HelpPageView.cs` / `Assets/Prefabs/HelpPage.prefab` — 全屏规则页：左侧五类导航，右侧上下文详情与可滚动正文；Release 隐藏“重置引导（测试）”，但规则页本身和首次机制引导保持可用。
- 触发边界：`GameUi.ShowPage` 负责 Map/Combat/Event/Camp，`BattleView.ShowRewardPage` 负责 Reward；帮助入口分布于主菜单、地图、事件、营地、战斗、奖励、胜利和失败页。引导只覆盖 UI 提示，不参与状态机、资源结算、目标判定或存档快照。
- `TutorialProgressServiceTests.cs` — 7 个 EditMode 用例：主题与帮助目录顺序、单主题幂等与重载、跳过全部、新局清零、手动重置、机制数据不变；A3-26 完整回归基线为 358/358。

## 基础无障碍与输入（A3-27）
- 自动化测试已通过，用户于 2026-12-22 确认键盘与鼠标专项手动验收通过。
- `AccessibilityInputController.cs` — 场景级输入与焦点协调器：维护页面上下文和模态上下文；页面显示或动态列表重建后选择首个/上次有效 `Selectable`；方向键沿用 `StandaloneInputModule`，额外支持 `Tab / Shift+Tab` 循环、`Esc` 上一步取消、`H / F1` 打开规则说明，并在焦点进入 ScrollRect 子项时调整 Content 位置保证可见。
- 同文件 `AccessibilityFocusIndicator` — 运行时为每个可交互 `Selectable` 的目标 Graphic 追加独立金色 Outline，选中时启用、失焦时关闭，不覆盖 Prefab 自带描边与颜色。`AccessibleName` 只用于内部识别和自动化检查，不在正式界面显示。
- `AccessibilityOverlayView.cs` / `Assets/Prefabs/AccessibilityOverlay.prefab` — 全屏透明覆盖层，仅保留 `ConfirmationRoot` 安全确认模态框及确认/取消按钮；确认框默认选择“取消”。用户明确不需要“当前焦点”和快捷键提示，因此 `InputHintPanel` 默认关闭且 `SetHints`/`SetHintPlacement` 不会重新启用。
- `AccessibilityCopy.cs` — 建筑建设、事件卡牌移除/升级、放弃剩余奖励的最终成本和结果文案唯一生成入口。
- 接入边界：`GameUi` 管理主菜单/地图/事件/营地/结算页面焦点、建筑与事件确认及 `Esc` 取消；`BattleView` 管理战斗/奖励页面焦点、选牌目标取消与放弃奖励确认；`TutorialCoordinator` 将引导和帮助页压入/弹出模态焦点栈，关闭后恢复原页面焦点。
- 颜色冗余：地图节点状态和风险使用图标+文字；战斗合法目标追加 `[可选目标]`，卡牌效果追加类别文字，敌方意图与状态继续使用文字描述，关键数值变化不只依赖颜色。
- `AccessibilityTests.cs` — 5 个 EditMode 用例覆盖建筑确认文案、事件升级/移除取消无副作用、最终选择只扣费一次和事件确认文案。

## UI 结构（全 Prefab 页面路由，2026-09-14）
- `GameUi.cs` — 页面路由总协调器：序列化持有主菜单、地图、事件、营地、胜利、失败与 `BattleView` 引用；`ResolvePrefabPageRefs` 从各 Prefab 固定路径解析导航控件，`BindButtons` 连接业务回调，`ShowPage` 按 `GameState` 激活对应页面并通知 `TutorialCoordinator` 与 `AccessibilityInputController`。普通新游戏、指定种子、同种子重开和失败后新游戏先调用 `TutorialProgressService.BeginNewRun`；继续游戏保留引导进度。`ReturnToMenu` 统一先 `RunSession.Reset()`，旧 TestPage 依赖均已删除。
- `Assets/Prefabs/MainMenu.prefab` — 主菜单唯一模板：ScrollRect + Viewport + Content，包含新游戏、继续游戏、存档状态、正式“规则说明”、测试入口、指定种子、模式切换和退出；测试项由 `GameConfigProvider.TestToolsEnabled` 控制。
- `Assets/Prefabs/TestHud.prefab` — 开发/测试诊断 HUD：显示随机种子、状态、配置、最近结算/状态切换、内容校验与本局记录；Release 隐藏，且不参与正式页面布局。
- `Assets/Prefabs/VictoryPage.prefab` — Canvas 直属全屏胜利结算页：中央 `VictoryCard` 显示结算原因、区域、用时、牌组、伙伴、资源、建筑、遗物和种子，提供“返回主菜单 / 同种子重开”；文本由 `GameUi.SetVictoryPage` 写入。
- `BattleView.cs` — 战斗与奖励运行时页面控制器：实例化 `BattlePage.prefab`、`RewardPage.prefab` 及单位/卡牌/遗物条目；绑定返回主菜单、规则说明、继续旅程及测试按钮；向 `AccessibilityInputController` 注册战斗/奖励焦点范围，选目标时将合法单位变为 Button 并支持 `Esc` 取消，放弃剩余奖励前打开确认框。监听 `GameConfigProvider.Changed` 控制测试工具；首次奖励页调用 `TutorialCoordinator.Enqueue(Reward)`。
- `FailurePageView.cs` — 失败页展示绑定器：将 `SettlementSummary` 的原因、区域进度、用时和种子写入 Prefab，并重绑“开始新游戏”；“返回主菜单”由 `GameUi` 统一绑定。
- Canvas：ScreenSpaceOverlay + CanvasScaler（参考分辨率 `1920×1080`，match 0.5）。十个静态页面/覆盖层子对象全部是 Prefab 实例；`MapPage`、`EventPage`、`CampOptions`、胜败页、引导/帮助与无障碍覆盖层均为全屏根节点，`BattlePage`/`RewardPage` 是运行时全屏实例。`TestHud` 仅 Development/Testing 可见且 raycastTarget 关闭，Release 不参与正式页面观感与交互。
- EventSystem：`EventSystem + StandaloneInputModule`（Legacy Input）提供方向键与 Submit/Cancel 基础事件，`AccessibilityInputController` 补充 Tab 循环、上下文取消、帮助快捷键、模态焦点栈和滚动跟随。

## 营地界面 Prefab（2026-09-14 全屏与文字适配）
- `Assets/Prefabs/CampOptions.prefab` — Canvas 直属全屏根节点；`HeaderPanel` 与 `CampLayout` 以 `8/7` 缩放并保留用户后续调整的纵向布局，左侧为队伍滚动区、右侧为设施双列滚动区。Header 展示标题、四资源、最近结算/操作提示、`FormationButton`、`DeckButton`、`RelicsButton`、`HelpButton` 与 `ReturnToMenuButton`。
- `CampLayout/FacilityPanel/FacilityScroll/Viewport/FacilityGrid` — 固定 2 列、间距 12；单元尺寸 `445×140`。Grid 单元高度必须与 `CampFacilityCard.prefab` 一致，不能回退为 104，否则 Grid 会覆盖卡片 Prefab 高度并令 Title/Detail Rect 各越出卡片约 3.5px。
- `Assets/Prefabs/CampTeamCard.prefab` / `CampTeamCardView.cs` — 伙伴卡模板与绑定组件：头像占位、姓名、编队位置/定位、HP/忠诚、疲劳/疾病、主/次操作按钮；同一模板渲染主角与所有已招募伙伴。
- `Assets/Prefabs/CampFacilityCard.prefab` / `CampFacilityCardView.cs` — `445×140` 设施卡模板：图标、名称、成本/条件/效果、禁用状态与点击入口；Detail 区高 82、字号自动 12-14。篝火、牌组、建筑、遗物服务和离开入口共用。
- 营地动态文字统一为 `TextMeshProUGUI` 与 `Assets/Fonts/SIMHEI SDF.asset`；运行时校验需同时检查 `TMP_Text.isTextOverflowing` 和文字 Rect 是否越出设施卡边界。

## 事件界面 Prefab（2026-09-14 全屏适配）
- `Assets/Prefabs/EventPage.prefab` / `EventPageView.cs` — Canvas 直属全屏根节点；左插画、中叙事、右选项三栏保持横向 `8/7` 缩放，面板本地高度 945，视觉高度恰好覆盖 1080。`Artwork`、`Description` 与 `OptionScroll` 使用 stretch 锚点随面板增高，Meta/资源/提示和顶部控制保持边缘锚定。
- `OptionsPanel` 顶部包含正式 `HelpButton`、`ReturnToMenuButton` 和仅 Development/Testing 显示的上一组/下一组；右侧选项列表为垂直 ScrollRect，动态选项由 `EventOptionCard.prefab` 实例化。
- `Assets/Prefabs/EventOptionCard.prefab` / `EventOptionCardView.cs` — 可复用选项卡：角色/类型徽标、选项名称、条件或成本、预期结果、锁定原因和交互状态；普通选项、伙伴条件、事件战斗、卡牌子选择和状态治疗均使用同一模板。
- `EventPageView` 只负责展示和实例化选项卡；条件判定与结算归 `RunSession`，`GameUi` 负责连接 `ChooseEventOption`/`ChooseEventCard`/`ChooseEventStatusUnit`/`CancelEventChoice`/`PrevEvent`/`NextEvent`，并为待选状态追加“取消并返回事件选项”卡。

## 失败界面 Prefab（2026-09-02 优化）
- `Assets/Prefabs/FailurePage.prefab` / `FailurePageView.cs` — Canvas 直属全屏失败页：中央 `FailureCard` 显示失败摘要，顶部有 `HelpButton`，底部“返回主菜单 / 开始新游戏”并排；开始新游戏会同时清理旧会话并重置本局引导。

## 战斗与奖励界面 Prefab（2026-09-02 优化）
- `Assets/Prefabs/BattlePage.prefab` — 保持 TopBar/MainArea/BottomBar 五区块；`RightPanel` 扩展为战斗目标、`HelpButton`、`ReturnBtn` 三部分，TopBar 的上一组/下一组/模拟胜负仅测试配置显示。
- `BottomBar/HandCards` 宽 1452，居中排列 7 张宽 200 的牌，间距 8。`BattleView.RefreshDeckCounts` 在抽牌堆旁显示手牌数量和上限，满手或少抽时使用金色文字并给出具体提示。
- `Assets/Prefabs/UnitCard.prefab` / `Assets/Prefabs/EnemyCard.prefab` — 结构相同的单位卡模板（TopBar/Name/HP/Status/Intent），分别提供友方与敌方基线样式；`BattleView.CreateUnitCard` 写入实时数据并在选目标模式追加金色高亮。`EnemyCard/Intent` 固定为 `FontStyles.Normal + FontWeight.Regular`，运行时敌人意图不加粗。
- `Assets/Prefabs/HandCard.prefab` — 战斗手牌与奖励卡共享的唯一卡牌模板：固定 `200×300`、缩放 1，TopBar / CostRow(Cost/Name) / Effect。Effect Rect 为 `188×64`，字号自动 11-16；费用、名称和效果均为 `FontStyles.Normal`。`BattleView.CreateHandCard` / `CreateRewardCard` 写入类别和稀有度文字并再次强制普通字重，不覆盖卡片 RectTransform 或 LayoutElement。
- `Assets/Prefabs/RewardPage.prefab` — 独立奖励页：`HeaderPanel` 包含胜利标题、资源摘要、队伍、牌组、遗物、`HelpButton` 与 `ReturnToMenuButton`；内容区处理卡牌/遗物，底栏处理放弃剩余奖励与继续旅程。
- `Assets/Prefabs/RelicReward.prefab` — `280×124` 横向金色遗物槽：图标占位、名称、效果与首领专属标签；只由奖励页实例化。
- 草原首领首次胜利会先解锁建筑并触发刷新。`GameUi.Refresh` 在战斗已获胜但战役状态仍为 `Combat` 时跳过胜利页构建，等待奖励生成和区域切换。`BattleView.OnRewardContinue` 交由 `GameUi.ReturnToMap` 处理，仍有待选奖励时保留奖励页。`CompleteRewardAndReturnToMap` 成功后清理战斗、返回密林地图并存档。
- `BattleView.ShowRewardPage` — 保留 `RewardResolver` 全局混合索引，分别将卡牌/遗物放入独立容器；领卡后遗物区自动居中，全部处理后隐藏选项区并显示完成提示。卡牌类别标签按 C01-C40 目录段映射为攻击/防御/策略/战术/后勤，稀有度只作展示，不改奖励规则；返回主菜单会关闭战斗/奖励运行时实例并交给 `GameUi.ReturnToMenu` 清理会话。

## 事件流
- `RunSession.Changed` / `GameFlow.Changed` → `GameUi.Refresh()`（HUD：种子/状态/配置/最近结算/最近状态切换）；`GameConfigProvider.Changed` → `GameUi.RefreshConfigUi()`；`CampaignSaveService.Changed` → `GameUi.RefreshSaveUi()`（继续按钮可用性与明确存档状态）。
- `GameBootstrap`（BeforeSceneLoad）→ `GameConfigProvider.Initialize()` + `TutorialProgressService.Initialize()` + `ContentRegistry.LoadAll()` + `RunSession.Reset()` + `CampaignSaveService.Initialize()` → 场景 `GameUi` / `TutorialCoordinator` 接管页面与引导。

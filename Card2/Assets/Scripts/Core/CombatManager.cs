using System.Collections.Generic;

namespace OneJourney.Core
{
    /// <summary>战斗宏观阶段。</summary>
    public enum CombatPhase
    {
        None = 0,
        Initializing = 1,
        Running = 2,
        Victory = 3,
        Defeat = 4,
        Ended = 5
    }

    /// <summary>回合内阶段（仅在 Running 状态有效）。</summary>
    public enum TurnPhase
    {
        None = 0,
        PlayerTurnStart = 1,  // 回合开始结算
        PlayerTurn = 2,       // 玩家行动（可出牌）
        PlayerTurnEnd = 3,    // 回合结束结算
        EnemyTurn = 4,        // 敌方行动
        EnemyTurnEnd = 5      // 敌方回合结束、过渡至下一回合
    }

    /// <summary>
    /// 战斗生命周期 + 回合结构（实施计划 A1-6 / A1-7）。
    /// 玩家先手，回合开始抽牌并重置能量，回合结束弃掉未使用的手牌。
    /// </summary>
    public static class CombatManager
    {
        public static CombatPhase Phase { get; private set; } = CombatPhase.None;
        public static TurnPhase CurrentTurnPhase { get; private set; } = TurnPhase.None;

        public static List<CombatUnit> PlayerTeam { get; private set; }
        public static List<CombatUnit> EnemyTeam { get; private set; }
        public static CombatDeck Deck { get; private set; }

        public static int TurnNumber { get; private set; }
        public static int Energy { get; private set; }
        public const int MaxEnergy = GameStartParameters.BaseEnergy;

        /// <summary>队伍士气 0-3 层（共享）：玩家回合首次造成普通伤害时每层 +2 伤害，触发后清空。</summary>
        public static int Morale { get; private set; }

        /// <summary>本回合是否已消耗士气。</summary>
        public static bool MoraleUsedThisTurn { get; private set; }

        /// <summary>获得士气（夹取 0-MaxMorale）。</summary>
        public static int AddMorale(int stacks)
        {
            Morale = System.Math.Min(CombatStatus.MaxMorale, Morale + System.Math.Max(0, stacks));
            return Morale;
        }

        /// <summary>清空士气（士气触发后调用）。</summary>
        public static void ClearMorale()
        {
            Morale = 0;
        }

        /// <summary>标记本回合士气已消耗（首次伤害触发后调用）。</summary>
        public static void MarkMoraleUsed()
        {
            MoraleUsedThisTurn = true;
        }

        /// <summary>玩家队伍掠夺层数 0-3（共享）：战斗胜利时每层失去 2 财富。</summary>
        public static int Plunder { get; private set; }

        /// <summary>下回合额外抽牌数（C15 预备等卡牌效果，回合开始结算后清零）。</summary>
        public static int PendingBonusDraw { get; set; }

        /// <summary>本回合下一张牌费用减免（C19 节能，出牌后清零）。</summary>
        public static int CostReductionRemaining { get; set; }

        /// <summary>当前遭遇类型（用于奖励生成与遗物触发）。</summary>
        public static EncounterConfig.EncounterType CurrentEncounterType { get; set; }

        // 事件和危机伏击没有节点战胜进度，即使伏击按精英奖励结算。
        private static ContentRegion _nodeRegion;

        public static bool SharpenReady { get; internal set; }

        public static int BonusFood { get; internal set; }
        internal static int FatigueRelief { get; set; }

        // A2-22 遗物战斗级触发标记（每场战斗重置）
        /// <summary>R06 狼牙坠饰：本场战斗主角首次普通伤害加成已用。</summary>
        public static bool RelicWolfUsedThisCombat { get; set; }
        /// <summary>R07 指挥旗：本场战斗首次战术卡减费已用。</summary>
        public static bool RelicFlagUsedThisCombat { get; set; }

        public static int AddPlunder(int stacks)
        {
            Plunder = System.Math.Min(CombatStatus.MaxPlunder, Plunder + System.Math.Max(0, stacks));
            return Plunder;
        }

        public static void ClearPlunder()
        {
            Plunder = 0;
        }

        public static bool RetreatAllowed => false;

        public static bool IsActive => Phase >= CombatPhase.Initializing && Phase < CombatPhase.Ended;

        /// <summary>玩家当前是否可以执行出牌操作。</summary>
        public static bool CanPlayerAct => IsActive && Phase == CombatPhase.Running && CurrentTurnPhase == TurnPhase.PlayerTurn;

        // ------- 初始化 -------

        public static void Init(
            IReadOnlyList<CombatUnit> playerUnits,
            IReadOnlyList<CombatUnit> enemyUnits,
            IReadOnlyList<string> campaignDeck,
            ContentRegion nodeRegion = ContentRegion.None)
        {
            _nodeRegion = nodeRegion;
            if (playerUnits == null || playerUnits.Count == 0)
            {
                RunRecord.Log(RecordCategory.General, "[错误] 战斗初始化失败：玩家队伍为空");
                Phase = CombatPhase.None;
                return;
            }

            if (enemyUnits == null || enemyUnits.Count == 0)
            {
                RunRecord.Log(RecordCategory.General, "[错误] 战斗初始化失败：敌人队伍为空");
                Phase = CombatPhase.None;
                return;
            }

            BonusFood = FatigueRelief = 0;
            RelicFlagUsedThisCombat = false;
            RelicWolfUsedThisCombat = false;
            Phase = CombatPhase.Initializing;

            PlayerTeam = new List<CombatUnit>(playerUnits.Count);
            foreach (var u in playerUnits) PlayerTeam.Add(u.Clone());

            EnemyTeam = new List<CombatUnit>(enemyUnits.Count);
            foreach (var u in enemyUnits) EnemyTeam.Add(u.Clone());

            Deck = new CombatDeck();
            Deck.InitFromCampaign(campaignDeck, RunSession.Random);

            Phase = CombatPhase.Running;
            RunRecord.Log(RecordCategory.General, "战斗开始：玩家 " + PlayerTeam.Count + " 人 vs 敌人 " + EnemyTeam.Count + " 个，牌组 " + campaignDeck.Count + " 张");

            // A2-22 遗物战斗开始效果
            ApplyCombatStartRelics();
            RunSession.ConsumeCampPreparation(out bool sharpen, out bool equip);
            SharpenReady = sharpen;
            if (equip)
            {
                foreach (var member in PlayerTeam)
                    if (member.IsAlive) member.AddArmor(GameStartParameters.CampEquipArmor);
                RunRecord.Log(RecordCategory.General, $"整备装备：全队护甲 +{GameStartParameters.CampEquipArmor}");
            }

            BeginPlayerTurn();
        }

        /// <summary>战斗开始遗物效果：R03 琥珀护符（全队 +3 护甲）；R08 不熄灯（首领战队伍 +2 士气）。</summary>
        private static void ApplyCombatStartRelics()
        {
            if (RunSession.IsEquipped("R03"))
            {
                foreach (var u in PlayerTeam)
                {
                    if (u.IsAlive)
                    {
                        u.AddArmor(3);
                    }
                }

                RunRecord.Log(RecordCategory.General, "遗物琥珀护符：全队获得 3 护甲");
            }

            if (RunSession.IsEquipped("R08") && CurrentEncounterType == EncounterConfig.EncounterType.Boss)
            {
                AddMorale(2);
                RunRecord.Log(RecordCategory.General, "遗物不熄灯：首领战开始，队伍获得 2 层士气");
            }
        }

        // ------- 回合流转 -------

        /// <summary>玩家回合开始：结算状态，恢复能量，抽取基础和额外手牌。</summary>
        public static void BeginPlayerTurn()
        {
            if (!IsActive || Phase != CombatPhase.Running) return;
            if (CurrentTurnPhase != TurnPhase.None && CurrentTurnPhase != TurnPhase.EnemyTurnEnd) return;

            TurnNumber++;
            Energy = MaxEnergy;
            MoraleUsedThisTurn = false;
            CurrentTurnPhase = TurnPhase.PlayerTurnStart;

            RunRecord.Log(RecordCategory.General, "第 " + TurnNumber + " 回合开始，能量重置为 " + MaxEnergy);

            // 开战时的遗物及营地护甲要能抵挡第一轮攻击。
            if (TurnNumber > 1) ClearArmor(PlayerTeam);

            // 回合开始结算：玩家队伍流血
            string bleedText = CombatStatus.TriggerTeamTurnStartBleed(PlayerTeam);
            if (bleedText != null && CheckEndConditionRaw() != null) return;

            // 敌人抽取下一意图（玩家回合可见，供玩家规划）
            RevealEnemyIntents();

            int drawCount = GameStartParameters.CardsPerTurn + PendingBonusDraw;
            PendingBonusDraw = 0;
            Deck.DrawToHand(drawCount, GameStartParameters.MaxHandSize);
            CurrentTurnPhase = TurnPhase.PlayerTurn;
        }

        /// <summary>为所有存活敌人按权重抽取下一意图。</summary>
        public static void RevealEnemyIntents()
        {
            if (EnemyTeam == null) return;

            foreach (var e in EnemyTeam)
            {
                if (!e.IsAlive) continue;
                if (e is EnemyUnit eu)
                {
                    eu.RollIntent(RunSession.Random);
                }
            }
        }

        /// <summary>玩家结束回合：未用能量清零，进入敌方回合。</summary>
        public static void EndPlayerTurn()
        {
            if (!CanPlayerAct) return;

            CurrentTurnPhase = TurnPhase.PlayerTurnEnd;
            RunRecord.Log(RecordCategory.General, "玩家结束第 " + TurnNumber + " 回合");

            Energy = 0;
            CostReductionRemaining = 0;

            Deck.DiscardHand();
            ProcessEnemyTurn();
        }

        private static void ClearArmor(List<CombatUnit> team)
        {
            foreach (var unit in team) unit.Armor = 0;
        }

        private static void ProcessEnemyTurn()
        {
            CurrentTurnPhase = TurnPhase.EnemyTurn;
            RunRecord.Log(RecordCategory.General, "敌方回合开始");

            ClearArmor(EnemyTeam);
            // 敌方回合开始：敌人流血
            string bleedText = CombatStatus.TriggerTeamTurnStartBleed(EnemyTeam);
            if (bleedText != null)
            {
                RunRecord.Log(RecordCategory.General, bleedText);
                if (CheckEndConditionRaw() != null) return;
            }

            // 敌方行动：逐个执行已揭示的意图
            ExecuteEnemyActions();

            CurrentTurnPhase = TurnPhase.EnemyTurnEnd;
            RunRecord.Log(RecordCategory.General, "敌方回合结束");

            if (CheckEndConditionRaw() != null) return;

            BeginPlayerTurn();
        }

        private static void ExecuteEnemyActions()
        {
            foreach (var e in EnemyTeam)
            {
                if (!e.IsAlive) continue;

                if (!(e is EnemyUnit eu) || eu.CurrentIntent == null)
                {
                    RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 没有可用意图，跳过行动");
                    continue;
                }

                var intent = eu.CurrentIntent;

                // 行动前重新校验目标（存活）
                var targets = AliveUnits(PlayerTeam);
                if (targets.Count == 0)
                {
                    RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 无有效目标，采取默认行为（放弃行动）");
                    continue;
                }

                string result;
                switch (intent.Kind)
                {
                    case IntentKind.Attack:
                    {
                        var target = intent.TargetsPlayer ? PlayerCharacter() : PickDefaultTarget(targets);
                        if (target == null || !target.IsAlive) break;
                        result = CombatResolver.ApplyDamage(target, intent.Damage, fromPlayer: false);
                        ApplySideEffects(target, intent);
                        RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 执行「" + intent.Name + "」→ " + result);
                        break;
                    }

                    case IntentKind.AoeAttack:
                    {
                        foreach (var t in targets)
                        {
                            CombatResolver.ApplyDamage(t, intent.Damage, fromPlayer: false);
                            ApplySideEffects(t, intent);
                        }

                        result = intent.Name + "：全体 " + intent.Damage + " 伤害";
                        RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 执行「" + intent.Name + "」→ " + result);
                        break;
                    }

                    case IntentKind.Defense:
                    {
                        e.AddArmor(intent.ArmorGain);
                        result = intent.Name + "：获得 " + intent.ArmorGain + " 护甲（当前 " + e.Armor + "）";
                        RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 执行「" + intent.Name + "」→ " + result);
                        break;
                    }

                    case IntentKind.Plunder:
                    {
                        var target = intent.TargetsPlayer ? PlayerCharacter() : PickDefaultTarget(targets);
                        if (target == null || !target.IsAlive) break;
                        CombatResolver.ApplyDamage(target, intent.Damage, fromPlayer: false);
                        ApplySideEffects(target, intent);
                        if (intent.PlunderStacks > 0)
                        {
                            AddPlunder(intent.PlunderStacks);
                        }

                        result = intent.Name + "：" + intent.Damage + " 伤害 + 掠夺 " + intent.PlunderStacks + " 层（当前 " + Plunder + " 层）";
                        RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 执行「" + intent.Name + "」→ " + result);
                        break;
                    }

                    default:
                        RunRecord.Log(RecordCategory.EnemyIntent, e.DisplayName + " 未知意图类型，跳过");
                        break;
                }

                if (CheckEndConditionRaw() != null) return;
            }
        }

        private static void ApplySideEffects(CombatUnit target, EnemyIntentExec intent)
        {
            if (intent.BleedStacks > 0)
            {
                CombatStatus.AddBleed(target, intent.BleedStacks);
            }

            if (intent.DiseaseStacks > 0)
            {
                CombatStatus.AddDisease(target, intent.DiseaseStacks);
            }
        }

        private static List<CombatUnit> AliveUnits(List<CombatUnit> units)
        {
            var result = new List<CombatUnit>();
            foreach (var u in units)
            {
                if (u.IsAlive) result.Add(u);
            }

            return result;
        }

        /// <summary>
        /// 默认目标：队伍第一位存活单位（用户确认规则：敌人默认攻击第一位）。
        /// </summary>
        public static CombatUnit PickDefaultTarget(List<CombatUnit> candidates)
        {
            if (candidates == null) return null;
            foreach (var u in candidates)
            {
                if (u.IsAlive) return u;
            }
            return null;
        }

        /// <summary>获取存活的主角单位。</summary>
        public static CombatUnit PlayerCharacter()
        {
            if (PlayerTeam == null) return null;
            foreach (var u in PlayerTeam)
            {
                if (u.IsPlayerCharacter && u.IsAlive) return u;
            }
            return null;
        }

        // ------- 能量 -------

        public static bool CanSpendEnergy(int cost)
        {
            return CanPlayerAct && cost >= 0 && Energy >= cost;
        }

        public static bool SpendEnergy(int cost)
        {
            if (!CanSpendEnergy(cost)) return false;
            Energy -= cost;
            return true;
        }

        /// <summary>退还能量（出牌失败时回滚，仅玩家行动阶段有效）。</summary>
        public static void RefundEnergy(int cost)
        {
            if (!CanPlayerAct) return;
            Energy = System.Math.Min(MaxEnergy, Energy + cost);
        }

        // ------- 胜负判定 -------

        public static string CheckEndCondition()
        {
            return CheckEndConditionRaw();
        }

        private static string CheckEndConditionRaw()
        {
            if (!IsActive || Phase != CombatPhase.Running) return null;

            foreach (var u in PlayerTeam)
            {
                if (u.IsPlayerCharacter && !u.IsAlive)
                {
                    Phase = CombatPhase.Defeat;
                    CurrentTurnPhase = TurnPhase.None;
                    Energy = 0;
                    RunSession.ClearPendingEventCombatRewards();
                    // A2-24：主角死亡进入失败状态（Combat→Defeat）
                    RunSession.EnterDefeatState();
                    RunRecord.Log(RecordCategory.General, "主角死亡，战斗失败");
                    return "defeat";
                }
            }

            bool anyAlive = false;
            foreach (var e in EnemyTeam)
            {
                if (e.IsAlive) { anyAlive = true; break; }
            }

            if (!anyAlive)
            {
                Phase = CombatPhase.Victory;
                CurrentTurnPhase = TurnPhase.None;
                Energy = 0;
                RunRecord.Log(RecordCategory.General, "所有敌人被击败，战斗胜利");

                // A2-16：战斗胜利后同步伙伴状态并生成奖励
                PartnerRoster.SyncFromCombat(PlayerTeam);
                var player = PlayerCharacter();
                if (FatigueRelief > 0 && player != null)
                    player.Fatigue = System.Math.Max(0, player.Fatigue - FatigueRelief);
                FatigueRelief = 0;
                RunSession.SyncPlayerFromCombat(PlayerTeam);
                // 领奖前开放新槽位，本场获得的遗物即可按空槽规则装备。
                if (_nodeRegion == ContentRegion.Plains && CurrentEncounterType == EncounterConfig.EncounterType.Boss)
                    RunSession.MarkGrasslandBossDefeated();
                else if (_nodeRegion == ContentRegion.Jungle && CurrentEncounterType == EncounterConfig.EncounterType.Elite)
                    RunSession.MarkJungleEliteDefeated();
                // A2-23：奖励按当前区域池生成（草原/密林）
                RewardResolver.GenerateRewards(CurrentEncounterType, RunSession.RegionDisplayName());
                // A2-20：资源奖励入账（来源/变化量/变化后总量入结算记录）
                RewardResolver.PendingFood += BonusFood;
                BonusFood = 0;
                RunSession.ApplyCombatRewards();
                RunRecord.Log(RecordCategory.General,
                    "奖励已生成：" + RewardResolver.PendingOptions.Count + " 张卡牌可选，财富 "
                    + RewardResolver.PendingWealth + " 粮食 " + RewardResolver.PendingFood);

                // A2-19：事件战斗胜利额外奖励（仅结算一次）
                RunSession.ApplyPendingEventCombatRewards();

                // A2-23：区域首领胜利 → 草原首领切密林、密林首领进入垂直切片结局（A2-24）
                if (CurrentEncounterType == EncounterConfig.EncounterType.Boss)
                {
                    if (RunSession.RegionMapRegion() == ContentRegion.Jungle)
                    {
                        // 密林首领：垂直切片胜利，进入 Victory 状态（奖励页后进结算页）
                        RunSession.EnterVictoryState();
                    }
                    else
                    {
                        RunSession.AdvanceToNextRegion();
                    }
                }
                else
                {
                    // 普通/精英胜利：进入奖励状态（Combat→Reward 合法，奖励页继续后分流）
                    RunSession.EnterRewardState();
                }

                return "victory";
            }

            return null;
        }

        public static void ForceDefeat()
        {
            if (IsActive && Phase == CombatPhase.Running)
            {
                Phase = CombatPhase.Defeat;
                CurrentTurnPhase = TurnPhase.None;
                Energy = 0;
                RunRecord.Log(RecordCategory.General, "强制失败");
            }
        }

        // ------- 结束 -------

        public static void End()
        {
            _nodeRegion = ContentRegion.None;
            Phase = CombatPhase.Ended;
            CurrentTurnPhase = TurnPhase.None;
            TurnNumber = 0;
            Energy = 0;
            Morale = 0;
            MoraleUsedThisTurn = false;
            Plunder = 0;
            PendingBonusDraw = 0;
            CostReductionRemaining = 0;
            SharpenReady = false;
            RelicWolfUsedThisCombat = false;
            RelicFlagUsedThisCombat = false;
            BonusFood = FatigueRelief = 0;
            PlayerTeam = null;
            EnemyTeam = null;
            Deck = null;
            RunRecord.Log(RecordCategory.General, "战斗结束，临时状态已清理");
        }
    }
}

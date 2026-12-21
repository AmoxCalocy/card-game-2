using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OneJourney.Core;

namespace OneJourney.Tests.EditMode
{
    /// <summary>A3-25 安全存档：安全点、完整状态往返、主备份恢复与坏档拒绝。</summary>
    public class CampaignSaveTests
    {
        private string _saveDirectory;

        [SetUp]
        public void SetUp()
        {
            _saveDirectory = Path.Combine(Path.GetTempPath(), "OneJourneySaveTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_saveDirectory);
            CampaignSaveService.SetStorageDirectoryForTests(_saveDirectory);
            RunSession.Reset();
            RunSession.Relics.Clear();
            RunSession.EventFlags.Clear();
            RunSession.BuiltBuildings.Clear();
            RunSession.SetBossDefeatedForTest(false);
            RunSession.StartNewGame(24680);
            ContentRegistry.Clear();
            Assert.IsTrue(CampaignSaveService.HasValidSave, CampaignSaveService.StatusMessage);
        }

        [TearDown]
        public void TearDown()
        {
            CombatManager.End();
            RewardResolver.Clear();
            RunSession.Reset();
            CampaignSaveService.DeleteActiveSave();
            CampaignSaveService.ResetStorageDirectoryForTests();
            ContentRegistry.Clear();
            if (Directory.Exists(_saveDirectory)) Directory.Delete(_saveDirectory, true);
        }

        [Test]
        public void TryApplyFormation_InvalidTeam_LeavesOrderAndCheckpointUntouched()
        {
            var initial = new[] { "P01", "PLAYER" };
            CollectionAssert.AreEqual(initial, PartnerRoster.FormationIds());
            string json = File.ReadAllText(CampaignSaveService.PrimaryPath);
            PartnerRoster.Recruit("P02");
            PartnerRoster.Recruit("P03");
            PartnerRoster.Recruit("P04");
            PartnerRoster.Find("P04").CurrentHp = 0;
            foreach (var invalid in new[]
            {
                new[] { "P01" }, new[] { "PLAYER", "PLAYER" }, new[] { "PLAYER", "P01", "P01" },
                new[] { "PLAYER", "P04" }, new[] { "PLAYER", "P05" }, new[] { "PLAYER", "invalid" },
                new[] { "PLAYER", "P01", "P02", "P03", "P04" }
            })
            {
                Assert.IsFalse(RunSession.TryApplyFormation(invalid, out _));
                CollectionAssert.AreEqual(initial, PartnerRoster.FormationIds());
            }
            Assert.AreEqual(json, File.ReadAllText(CampaignSaveService.PrimaryPath));
        }

        [Serializable]
        private class LegacyEnvelope
        {
            public int SchemaVersion;
            public string Payload;
            public string IntegrityHash;
        }

        [Test]
        public void TryContinue_MissingPlayerPosition_DefaultsToSecondAndKeepsPartnerOrder()
        {
            PartnerRoster.Recruit("P02");
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "PLAYER", "P02", "P01" }, out string issue), issue);
            var path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            StringAssert.Contains("\"PlayerPosition\":1,", envelope.Payload);
            envelope.Payload = envelope.Payload.Replace("\"PlayerPosition\":1,", "");
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(envelope.Payload));
                envelope.IntegrityHash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
            File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(envelope));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(new[] { "P02", "PLAYER", "P01" }, PartnerRoster.FormationIds());
        }

        [Test]
        public void TryApplyFormation_Solo_SurvivesContinueAndCombat()
        {
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "PLAYER" }, out string issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(new[] { "PLAYER" }, PartnerRoster.FormationIds());
            Assert.IsTrue(PartnerRoster.Find("P01").IsRecruited);
            int index = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            Assert.AreEqual(1, CombatManager.PlayerTeam.Count);
            Assert.IsTrue(CombatManager.PlayerTeam[0].IsPlayerCharacter);
            Assert.IsFalse(RunSession.TryApplyFormation(new[] { "P01", "PLAYER" }, out _));
        }

        [Test]
        public void TryApplyFormation_Camp_PreservesActionAndCombatOrderAfterLoad()
        {
            PartnerRoster.Recruit("P02");
            PartnerRoster.Recruit("P03");
            RunSession.TryMoveToNode(FindReachable(NodeType.Camp));
            Assert.IsTrue(GameFlow.TryTransition(GameState.Camp, "进入营地"));
            RunSession.EnterCampNode();
            RunSession.UseCampAction(CampAction.Sharpen);
            var order = new[] { "P03", "P02", "PLAYER", "P01" };
            Assert.IsTrue(RunSession.TryApplyFormation(order, out string issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(CampAction.Sharpen, RunSession.UsedCampAction);
            Assert.IsTrue(GameFlow.TryTransition(GameState.Map, "离开营地"));
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            Assert.IsTrue(RunSession.StartAmbushCombat());
            var team = CombatManager.PlayerTeam;
            CollectionAssert.AreEqual(order, team.ConvertAll(u => u.Id));
            Assert.AreEqual("P03", CombatManager.PickDefaultTarget(team).Id);
            team[0].CurrentHp = 0;
            PartnerRoster.SyncFromCombat(team);
            CollectionAssert.AreEqual(new[] { "P02", "PLAYER", "P01" }, PartnerRoster.FormationIds());
        }

        [Test]
        public void ChooseEventOption_RepeatRecruit_AwardsLoyaltyWithoutNewPartnerPrompt()
        {
            RunSession.TryMoveToNode(FindReachable(NodeType.Event));
            Assert.IsTrue(RunSession.StartEvent("E04"));
            Assert.IsFalse(RunSession.TryApplyFormation(new[] { "PLAYER" }, out _));
            var partner = PartnerRoster.Find("P01");
            int previous = partner.Loyalty;
            RunSession.ChooseEventOption(0);
            Assert.AreEqual(previous + 10, partner.Loyalty);
            Assert.IsNull(RunSession.NewPartnerId);
        }

        [Test]
        public void MapRoundTrip_RestoresCampaignAndRandomState()
        {
            RunSession.SetFoodForTest(9);
            RunSession.SetWealthForTest(77);
            RunSession.SetReputationForTest(18);
            RunSession.SetMaterialsForTest(7);
            RunSession.SetRiskForTest(4);
            RunSession.SetPlayerFatigueForTest(2);
            RunSession.SetPlayerDiseaseForTest(1);

            Assert.IsTrue(RunSession.CampaignDeck.AddCard("C02"));
            Assert.IsTrue(RunSession.CampaignDeck.UpgradeCard("C17"));
            Assert.IsTrue(PartnerRoster.Recruit("P02"));
            Assert.IsTrue(PartnerRoster.Recruit("P03"));
            var p02 = PartnerRoster.Find("P02");
            p02.Disease = 1;
            p02.Fatigue = 2;
            p02.CurrentHp = 24;
            p02.Loyalty = 73;
            Assert.IsNull(PartnerRoster.SetActiveTeam(new[] { "P03", "P02" }));
            RunSession.AddRelicForTest("R03");
            RunSession.BuiltBuildings.Add("B01");
            RunSession.EventFlags.Add("E01");
            RunSession.SetBossDefeatedForTest(true);
            RunRecord.Log(RecordCategory.General, "存档往返测试记录");

            Assert.IsTrue(CampaignSaveService.TrySave(SaveCheckpointKind.Map, out string saveMessage), saveMessage);
            int expectedNextRandom = RunSession.Random.Next(1000000);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string loadMessage), loadMessage);

            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(24680, RunSession.Seed);
            Assert.AreEqual(9, RunSession.Food);
            Assert.AreEqual(77, RunSession.Wealth);
            Assert.AreEqual(18, RunSession.Reputation);
            Assert.AreEqual(7, RunSession.Materials);
            Assert.AreEqual(4, RunSession.Risk);
            Assert.AreEqual(2, RunSession.PlayerFatigue);
            Assert.AreEqual(1, RunSession.PlayerDisease);
            CollectionAssert.AreEqual(new[] { "P03", "P02" }, ActivePartnerIds());
            Assert.AreEqual(24, PartnerRoster.Find("P02").CurrentHp);
            Assert.AreEqual(73, PartnerRoster.Find("P02").Loyalty);
            Assert.IsTrue(RunSession.CampaignDeck.Cards.Contains("C02"));
            Assert.IsTrue(RunSession.CampaignDeck.UpgradedCards.Contains("C17"));
            Assert.IsTrue(RunSession.HasRelic("R03"));
            Assert.IsTrue(RunSession.HasBuilding("B01"));
            Assert.IsTrue(RunSession.EventFlags.Contains("E01"));
            Assert.IsTrue(RunSession.GrasslandBossDefeated);
            Assert.AreEqual(expectedNextRandom, RunSession.Random.Next(1000000), "读档后随机序列继续而非重置");
            Assert.GreaterOrEqual(RunRecord.Count, 2, "保留原本局记录并追加继续游戏记录");
        }

        [Test]
        public void NodeEntry_Event_ContinueRestartsSameEvent()
        {
            int nodeIndex = FindReachable(NodeType.Event);
            var node = RegionMap.Nodes[nodeIndex];
            GameRandom.TryCreate(RunSession.Random.CaptureState(), out GameRandom previewRandom, out _);
            string expectedEventId = node.EventPoolIds[previewRandom.Next(node.EventPoolIds.Length)];

            RunSession.TryMoveToNode(nodeIndex);
            RunSession.Reset();

            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.AreEqual(GameState.Event, RunSession.CurrentState);
            Assert.IsNotNull(RunSession.CurrentEvent);
            Assert.AreEqual(expectedEventId, RunSession.CurrentEvent.Id);
        }

        [Test]
        public void NodeEntry_Combat_ContinueRestartsCombatFromBeginning()
        {
            int nodeIndex = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(nodeIndex);
            RunSession.Reset();

            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.AreEqual(GameState.Combat, RunSession.CurrentState);
            Assert.IsTrue(CombatManager.IsActive);
            Assert.AreEqual(1, CombatManager.TurnNumber);
        }

        [Test]
        public void NodeEntry_Camp_FirstContinueAppliesEntryOnce_SecondContinueUsesCampCheckpoint()
        {
            RunSession.SetRiskForTest(5);
            int nodeIndex = FindReachable(NodeType.Camp);
            RunSession.TryMoveToNode(nodeIndex);
            Assert.AreEqual(6, RunSession.Risk, "节点入口存档前已完成移动风险结算");
            RunSession.Reset();

            Assert.IsTrue(RunSession.TryContinue(out string firstMessage), firstMessage);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(4, RunSession.Risk, "首次继续结算营地风险 -2");

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string secondMessage), secondMessage);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(4, RunSession.Risk, "营地检查点继续时不重复结算入口效果");
        }

        [Test]
        public void EventCompletion_AutosavesMapAndEventFlag()
        {
            int nodeIndex = FindReachable(NodeType.Event);
            RunSession.TryMoveToNode(nodeIndex);
            Assert.IsTrue(RunSession.StartEvent("E01"));
            RunSession.ChooseEventOption(2); // 离开：风险 +1，立即完成
            int expectedRisk = RunSession.Risk;
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(expectedRisk, RunSession.Risk);
            Assert.IsTrue(RunSession.EventFlags.Contains("E01"));
        }

        [Test]
        public void CombatVictory_ReloadThenAmbush_KeepsTravellerHealth()
        {
            int index = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            var player = CombatManager.PlayerCharacter();
            player.TakeTrueDamage(19);
            CombatStatus.AddDisease(player, 1);
            CombatStatus.AddFatigue(player, 2);
            foreach (var enemy in CombatManager.EnemyTeam) enemy.TakeTrueDamage(enemy.CurrentHp);
            CombatManager.CheckEndCondition();
            RewardResolver.SkipReward();
            Assert.IsTrue(RunSession.CompleteRewardAndReturnToMap(out string saved), saved);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string loaded), loaded);
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            Assert.IsTrue(RunSession.StartAmbushCombat());
            var restored = CombatManager.PlayerCharacter();
            Assert.AreEqual(17, restored.CurrentHp);
            Assert.AreEqual(32, restored.EffectiveMaxHp);
            Assert.AreEqual(2, restored.Fatigue);
        }

        [Test]
        public void Victory_FallenFrontliner_SavesTravellerAndDoesNotRevivePartner()
        {
            int index = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            CombatManager.PlayerTeam[0].TakeTrueDamage(100);
            CombatManager.PlayerCharacter().TakeTrueDamage(9);
            foreach (var enemy in CombatManager.EnemyTeam) enemy.TakeTrueDamage(enemy.CurrentHp);
            CombatManager.CheckEndCondition();
            RewardResolver.SkipReward();
            Assert.IsTrue(RunSession.CompleteRewardAndReturnToMap(out string saved), saved);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string loaded), loaded);
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(27, RunSession.PlayerHp);
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            Assert.IsTrue(RunSession.StartAmbushCombat());
            Assert.IsFalse(PartnerRoster.Find("P01").IsAlive);
            Assert.AreEqual(1, CombatManager.PlayerTeam.Count);
        }

        [Test]
        public void CampPreparation_ContinueAndReenterCombat_AppliesOnce()
        {
            int index = FindReachable(NodeType.Camp);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(GameFlow.TryTransition(GameState.Camp, "进入营地"));
            RunSession.EnterCampNode();
            RunSession.UseCampAction(CampAction.Sharpen);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.AreEqual(CampAction.Sharpen, RunSession.UsedCampAction);
            RunSession.UseCampAction(CampAction.Gather);
            Assert.AreEqual(0, RunSession.Materials);
            Assert.IsTrue(GameFlow.TryTransition(GameState.Map, "离开营地"));
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            Assert.IsTrue(RunSession.StartAmbushCombat());
            var enemy = CombatManager.EnemyTeam[0];
            CombatResolver.ApplyDamage(CombatManager.PlayerTeam[0], 1, false);
            CombatResolver.ApplyDamage(enemy, 6);
            Assert.AreEqual(enemy.MaxHp - 12, enemy.CurrentHp);
            CombatResolver.ApplyDamage(enemy, 6);
            Assert.AreEqual(enemy.MaxHp - 18, enemy.CurrentHp);
            Assert.IsFalse(RunSession.SharpenPending);
        }

        [Test]
        public void PrepareArmor_NextBattleOnly_StacksWithRelicForWholeTeam()
        {
            RunSession.TryMoveToNode(FindReachable(NodeType.Camp));
            GameFlow.TryTransition(GameState.Camp, "进入营地");
            RunSession.EnterCampNode();
            RunSession.UseCampAction(CampAction.Equip);
            RunSession.AddRelicForTest("R03");
            GameFlow.TryTransition(GameState.Map, "离开营地");
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            Assert.IsTrue(RunSession.StartAmbushCombat());
            foreach (var member in CombatManager.PlayerTeam) Assert.AreEqual(7, member.Armor);
            Assert.IsFalse(RunSession.EquipPending);
            CombatManager.End();
            CombatManager.Init(new[] { CombatUnit.CreatePlayer(GameStartParameters.PlayerMaxHp, GameStartParameters.PlayerCommandDamage) },
                new[] { EnemyUnit.CreateBandit() }, GameStartParameters.StartingDeck);
            Assert.AreEqual(3, CombatManager.PlayerTeam[0].Armor);
        }

        [Test]
        public void CampCheckpoint_ClinicHealingAndAction_DoNotRepeatOnContinue()
        {
            var player = CombatUnit.CreatePlayer(GameStartParameters.PlayerMaxHp, GameStartParameters.PlayerCommandDamage);
            player.TakeTrueDamage(15);
            RunSession.SyncPlayerFromCombat(new[] { player });
            RunSession.BuiltBuildings.Add("B02");
            RunSession.TryMoveToNode(FindReachable(NodeType.Camp));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string resumed), resumed);
            Assert.AreEqual(24, RunSession.PlayerHp);
            RunSession.UseCampAction(CampAction.Gather);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string reloaded), reloaded);
            Assert.AreEqual(24, RunSession.PlayerHp);
            RunSession.UseCampAction(CampAction.Gather);
            Assert.AreEqual(1, RunSession.Materials);
        }

        [Test]
        public void CampOperation_AutosavesChangedStatus()
        {
            int nodeIndex = FindReachable(NodeType.Camp);
            RunSession.TryMoveToNode(nodeIndex);
            Assert.IsTrue(GameFlow.TryTransition(GameState.Camp, "测试进入营地"));
            RunSession.EnterCampNode();
            RunSession.SetPlayerFatigueForTest(2);
            RunSession.CampfireRest("PLAYER");

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(1, RunSession.PlayerFatigue);
        }

        [Test]
        public void RewardCompletion_AutosavesOnlyAfterReturningToMap()
        {
            int nodeIndex = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(nodeIndex);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[nodeIndex]));
            foreach (var enemy in CombatManager.EnemyTeam) enemy.TakeDamage(enemy.CurrentHp + enemy.Armor);
            CombatManager.CheckEndCondition();
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
            RewardResolver.SkipReward();
            int expectedFood = RunSession.Food;
            int expectedWealth = RunSession.Wealth;

            Assert.IsTrue(RunSession.CompleteRewardAndReturnToMap(out string saveMessage), saveMessage);
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.IsFalse(CombatManager.IsActive);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string loadMessage), loadMessage);
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(expectedFood, RunSession.Food);
            Assert.AreEqual(expectedWealth, RunSession.Wealth);
            Assert.IsFalse(CombatManager.IsActive);
        }

        [Test]
        public void CombatInProgress_ManualSaveRejectedAndPreviousCheckpointUnchanged()
        {
            int nodeIndex = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(nodeIndex);
            string checkpointJson = File.ReadAllText(CampaignSaveService.PrimaryPath);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[nodeIndex]));

            Assert.IsFalse(CampaignSaveService.TrySave(SaveCheckpointKind.Map, out string message));
            StringAssert.Contains("战斗", message);
            Assert.AreEqual(checkpointJson, File.ReadAllText(CampaignSaveService.PrimaryPath));
        }

        [Test]
        public void CorruptPrimary_ValidBackup_LoadsBackupAndRecoversPrimary()
        {
            RunSession.SetFoodForTest(11);
            Assert.IsTrue(CampaignSaveService.TrySave(SaveCheckpointKind.Map, out _));
            Assert.IsTrue(File.Exists(CampaignSaveService.BackupPath), "第二次保存生成备份");
            File.WriteAllText(CampaignSaveService.PrimaryPath, "{ truncated", System.Text.Encoding.UTF8);
            RunSession.Reset();

            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            StringAssert.Contains("备份", message);
            Assert.AreEqual(GameStartParameters.StartFood, RunSession.Food, "回退到第一次保存的状态");
            Assert.IsTrue(File.Exists(CampaignSaveService.PrimaryPath), "备份恢复为主存档");
        }

        [Test]
        public void CorruptPrimaryAndBackup_RejectsWithoutPartialState()
        {
            File.WriteAllText(CampaignSaveService.PrimaryPath, "{ truncated", System.Text.Encoding.UTF8);
            File.WriteAllText(CampaignSaveService.BackupPath, "{ also truncated", System.Text.Encoding.UTF8);
            RunSession.Reset();

            Assert.IsFalse(RunSession.TryContinue(out string message));
            StringAssert.Contains("存档不可用", message);
            Assert.AreEqual(GameState.MainMenu, RunSession.CurrentState);
            Assert.AreEqual(0, RunSession.Seed);
        }

        [Test]
        public void MissingCriticalField_RejectsWithClearMessage()
        {
            File.Delete(CampaignSaveService.PrimaryPath);
            File.WriteAllText(CampaignSaveService.PrimaryPath,
                "{\"SchemaVersion\":1}", System.Text.Encoding.UTF8);
            RunSession.Reset();

            Assert.IsFalse(RunSession.TryContinue(out string message));
            StringAssert.Contains("缺少关键字段", message);
            Assert.AreEqual(GameState.MainMenu, RunSession.CurrentState);
        }

        [Test]
        public void TryContinue_VersionOneHealth_ScalesOnceAndKeepsInjuries()
        {
            var player = CombatUnit.CreatePlayer(GameStartParameters.PlayerMaxHp, 6);
            player.TakeTrueDamage(10);
            RunSession.SyncPlayerFromCombat(new[] { player });
            var partner = PartnerRoster.Find("P01");
            partner.Disease = 1;
            partner.CurrentHp = 19;
            Assert.IsTrue(CampaignSaveService.TrySave(SaveCheckpointKind.Map, out string message), message);

            // 两版载荷字段一致，模拟旧档旅人 35/45、阿德里安 19/38。
            string path = CampaignSaveService.PrimaryPath;
            string json = File.ReadAllText(path);
            File.WriteAllText(path, json.Replace("\"SchemaVersion\": 2", "\"SchemaVersion\": 1"));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out message), message);
            Assert.AreEqual(28, RunSession.PlayerHp);
            Assert.AreEqual(13, PartnerRoster.Find("P01").CurrentHp);
            Assert.IsTrue(CampaignSaveService.TrySave(SaveCheckpointKind.Map, out message), message);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out message), message);
            Assert.AreEqual(28, RunSession.PlayerHp);
            Assert.AreEqual(13, PartnerRoster.Find("P01").CurrentHp);
        }

        [Test]
        public void OldSchema_RejectsWithVersionMessage()
        {
            File.Delete(CampaignSaveService.PrimaryPath);
            File.WriteAllText(CampaignSaveService.PrimaryPath,
                "{\"SchemaVersion\":0,\"Payload\":\"{}\",\"IntegrityHash\":\"x\"}",
                System.Text.Encoding.UTF8);
            RunSession.Reset();

            Assert.IsFalse(RunSession.TryContinue(out string message));
            StringAssert.Contains("版本", message);
            Assert.AreEqual(GameState.MainMenu, RunSession.CurrentState);
        }

        [Test]
        public void Settlement_DeletesActiveSave()
        {
            int nodeIndex = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(nodeIndex);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[nodeIndex]));
            var player = CombatManager.PlayerCharacter();
            player.TakeDamage(player.CurrentHp + player.Armor + 1);
            CombatManager.CheckEndCondition();
            Assert.AreEqual(GameState.Defeat, RunSession.CurrentState);

            RunSession.EnterSettlement(false, "主角阵亡");

            Assert.AreEqual(GameState.Settlement, RunSession.CurrentState);
            Assert.IsFalse(File.Exists(CampaignSaveService.PrimaryPath));
            Assert.IsFalse(File.Exists(CampaignSaveService.BackupPath));
            Assert.IsFalse(CampaignSaveService.HasValidSave);
        }

        [Test]
        public void TryContinue_LegacyCollection_PreservesCopiesAndAutoEquipsFirstTwo()
        {
            foreach (var id in new[] { "R03", "R04", "R06" }) RunSession.AddRelic(id);
            foreach (var card in CardCatalog.All) RunSession.CampaignDeck.AddCard(card.Id);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            data.HasLoadout = false;
            data.ActiveCards = null;
            data.EquippedRelicIds = null;
            data.Deck.Cards[29] = "C01";
            envelope.Payload = UnityEngine.JsonUtility.ToJson(data);
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(envelope.Payload));
                envelope.IntegrityHash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
            File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(envelope));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(data.Deck.Cards, RunSession.CampaignDeck.Cards);
            Assert.AreEqual(15, RunSession.CampaignDeck.ReserveCount);
            CollectionAssert.AreEqual(new[] { "R03", "R04" }, RunSession.EquippedRelics);
        }

        [Test]
        public void ApplyLoadout_SwapAndContinue_OnlyActiveCardsAndEquipmentReachCombat()
        {
            var deck = RunSession.CampaignDeck;
            deck.AddCard("C02");
            RunSession.AddRelic("R03");
            RunSession.AddRelic("R06");
            RunSession.AddRelic("R07");
            Assert.IsFalse(RunSession.IsEquipped("R07"));
            var active = deck.CloneCardList();
            active.Remove("C02");
            Assert.IsTrue(RunSession.TryApplyLoadout(active, new[] { "R06" }, out var issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(1, RunSession.CampaignDeck.ReserveCount);
            CollectionAssert.AreEqual(active, RunSession.CampaignDeck.Active);
            CollectionAssert.AreEqual(new[] { "R06" }, RunSession.EquippedRelics);
            int index = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            Assert.IsFalse(RunSession.TryApplyLoadout(deck.Active, new[] { "R03" }, out _));
            Assert.IsFalse(CombatManager.Deck.Hand.Contains("C02"));
            Assert.IsFalse(CombatManager.Deck.DrawPile.Contains("C02"));
            Assert.AreEqual(0, CombatManager.PlayerTeam[0].Armor);
            CombatManager.Deck.Hand.Add("C25");
            CombatResolver.PlayCard(CombatManager.Deck.HandSize - 1);
            Assert.AreEqual(2, CombatManager.Energy);
            Assert.IsFalse(CombatManager.RelicFlagUsedThisCombat);
        }

        [Test]
        public void ApplyLoadout_InvalidDraft_LeavesSaveAndOwnershipUntouched()
        {
            var deck = RunSession.CampaignDeck;
            foreach (var id in new[] { "R03", "R04", "R06" }) RunSession.AddRelic(id);
            string saved = File.ReadAllText(CampaignSaveService.PrimaryPath);
            var active = deck.CloneCardList();
            active.RemoveAt(0);
            Assert.IsFalse(RunSession.TryApplyLoadout(active, new string[0], out _));
            active.Add("C40");
            Assert.IsFalse(RunSession.TryApplyLoadout(active, new string[0], out _));
            foreach (var invalid in new[] { new[] { "R03", "R03" }, new[] { "R02" }, RunSession.Relics.ToArray() })
                Assert.IsFalse(RunSession.TryApplyLoadout(deck.Active, invalid, out _));
            Assert.AreEqual(saved, File.ReadAllText(CampaignSaveService.PrimaryPath));
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RunSession.TryApplyLoadout(deck.Active, RunSession.Relics, out var message), message);
            Assert.AreEqual(3, RunSession.EquippedRelics.Count);
            Assert.IsTrue(RunSession.TryApplyLoadout(deck.Active, new string[0], out message), message);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out message), message);
            Assert.AreEqual(0, RunSession.EquippedRelics.Count);
            Assert.AreEqual(3, RunSession.RelicSlots);
        }

        [Test]
        public void ApplyLoadout_FullCollection_AllowsSwapAndRejectsExcessReserve()
        {
            var deck = RunSession.CampaignDeck;
            foreach (var card in CardCatalog.All) deck.AddCard(card.Id);
            Assert.AreEqual(30, deck.Count);
            Assert.AreEqual(15, deck.Active.Count);
            var active = deck.CloneCardList();
            active.RemoveAt(0);
            Assert.IsFalse(RunSession.TryApplyLoadout(active, new string[0], out _));
            active.Add(deck.Cards[29]);
            Assert.IsTrue(RunSession.TryApplyLoadout(active, new string[0], out var issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(active, RunSession.CampaignDeck.Active);
        }

        [Test]
        public void CampCardService_PayAndReload_PersistsCostAndLastCopyCleanup()
        {
            RunSession.CampaignDeck.AddCard("C02");
            RunSession.SetMaterialsForTest(8);
            RunSession.SetWealthForTest(60);
            RunSession.SetReputationForTest(10);
            RunSession.MarkGrasslandBossDefeated();
            RunSession.TryMoveToNode(FindReachable(NodeType.Camp));
            GameFlow.TryTransition(GameState.Camp, "进入营地");
            RunSession.EnterCampNode();
            RunSession.TryBuildBuilding("B03");
            RunSession.CampCardService("C02", false);
            Assert.AreEqual(30, RunSession.Wealth);
            RunSession.CampCardService("C09", false);
            RunSession.CampCardService("C09", false);
            Assert.AreEqual(15, RunSession.Wealth);
            RunSession.CampCardService("C02", true);
            RunSession.CampCardService("C17", true);
            RunSession.CampCardService("C01", false);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(5, RunSession.Wealth);
            Assert.AreEqual(10, RunSession.CampaignDeck.Count);
            CollectionAssert.AreEquivalent(new[] { "C09" }, RunSession.CampaignDeck.UpgradedCards);
            Assert.AreEqual(CampAction.None, RunSession.UsedCampAction);
        }

        [Test]
        public void EquipRelic_RemoveAndReequip_DoesNotRefreshRegionalCharge()
        {
            RunSession.AddRelic("R04");
            RunSession.AddRelic("R04");
            Assert.AreEqual(40, RunSession.Wealth);
            RunSession.SetPlayerFatigueForTest(2);
            RunSession.TryMoveToNode(FindReachable(NodeType.Camp));
            GameFlow.TryTransition(GameState.Camp, "进入营地");
            RunSession.EnterCampNode();
            RunSession.RelicClinic("PLAYER", false);
            var active = RunSession.CampaignDeck.Active;
            Assert.IsTrue(RunSession.TryApplyLoadout(active, new string[0], out _));
            Assert.IsTrue(RunSession.TryApplyLoadout(active, new[] { "R04" }, out _));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out _));
            Assert.IsFalse(RunSession.RelicClinicAvailable);
            Assert.AreEqual(1, RunSession.PlayerFatigue);
        }

        private static int FindReachable(NodeType type)
        {
            foreach (int index in RegionMap.ReachableNext())
            {
                if (RegionMap.Nodes[index].Type == type) return index;
            }

            Assert.Fail("当前层找不到节点类型：" + type);
            return -1;
        }

        private static List<string> ActivePartnerIds()
        {
            var result = new List<string>();
            foreach (var partner in PartnerRoster.ActiveTeamMembers) result.Add(partner.Def.Id);
            return result;
        }
    }
}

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
            var initial = new[] { "PLAYER" };
            CollectionAssert.AreEqual(initial, PartnerRoster.FormationIds());
            string json = File.ReadAllText(CampaignSaveService.PrimaryPath);
            PartnerRoster.Recruit("P02");
            PartnerRoster.Recruit("P03");
            PartnerRoster.Recruit("P04");
            PartnerRoster.Find("P04").CurrentHp = 0;
            foreach (var invalid in new[]
            {
                new[] { "P02" }, new[] { "PLAYER", "PLAYER" }, new[] { "PLAYER", "P02", "P02" },
                new[] { "P01", "PLAYER" },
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
            PartnerRoster.Recruit("P01");
            PartnerRoster.Recruit("P02");
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "PLAYER", "P02", "P01" }, out string issue), issue);
            RemovePlayerPositionFromSave();
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(new[] { "P02", "PLAYER", "P01" }, PartnerRoster.FormationIds());
        }

        [Test]
        public void TryContinue_MissingPositionAndEmptyTeam_DoesNotRecruitAdrian()
        {
            RemovePlayerPositionFromSave();
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string issue), issue);
            CollectionAssert.AreEqual(new[] { "PLAYER" }, PartnerRoster.FormationIds());
            Assert.IsFalse(PartnerRoster.Find("P01").IsRecruited);
        }

        private static void RemovePlayerPositionFromSave()
        {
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
        }

        [Test]
        public void StartNewGame_FirstCheckpoint_StartsAloneWithoutReserve()
        {
            CollectionAssert.AreEqual(new[] { "PLAYER" }, PartnerRoster.FormationIds());
            Assert.IsFalse(PartnerRoster.All.Exists(p => p.IsRecruited));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string issue), issue);
            Assert.IsFalse(PartnerRoster.All.Exists(p => p.IsRecruited));
            int index = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            Assert.AreEqual(1, CombatManager.PlayerTeam.Count);
            Assert.IsTrue(CombatManager.PlayerTeam[0].IsPlayerCharacter);
        }

        [Test]
        public void TryApplyFormation_Solo_SurvivesContinueAndCombat()
        {
            PartnerRoster.Recruit("P01");
            Assert.IsNull(PartnerRoster.SetActiveTeam(new[] { "P01" }));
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
            PartnerRoster.Recruit("P01");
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
            PartnerRoster.Recruit("P01");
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
        public void TryContinue_VersionFourMap_KeepsPathUntilNewJungle()
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            envelope.SchemaVersion = 4;
            var map = data.Map;
            map.Path.AddRange(new[] { 1, 5 });
            map.VisitedIndexes.AddRange(map.Path);
            map.CurrentNodeIndex = 5;
            data.Partners.Find(p => p.Id == "P01").RecruitmentDeclines = 2;
            WriteTestSave(path, envelope, data);
            Assert.IsFalse(envelope.Payload.Contains("EncounterSeed"));
            Assert.IsFalse(envelope.Payload.Contains("SecondRelicSlotUnlocked"));

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string issue), issue);
            Assert.AreEqual(4, RegionMap.LayerCount);
            Assert.AreEqual(2, RegionMap.RemainingLayers);
            CollectionAssert.AreEqual(map.Path, RegionMap.Path);
            CollectionAssert.AreEqual(new[] { 4, 5 }, RegionMap.Nodes[1].NextIndexes);
            int bossSeed = RegionMap.Nodes[9].EncounterSeed;
            Assert.Greater(bossSeed, 0);
            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(data.Random),
                UnityEngine.JsonUtility.ToJson(RunSession.Random.CaptureState()), "补种子不能推进战役随机数");
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out issue), issue);
            Assert.AreEqual(5, UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path)).SchemaVersion);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(new[] { 8 }, RegionMap.ReachableNext());
            Assert.AreEqual(bossSeed, RegionMap.Nodes[9].EncounterSeed);
            RunSession.TryMoveToNode(8);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.IsTrue(RunSession.LeaveCamp());
            RunSession.TryMoveToNode(9);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[9]));
            WinAndFinishRewards(1);
            Assert.AreEqual(ContentRegion.Jungle, RegionMap.Region);
            int firstSeed = RegionMap.Nodes[0].EncounterSeed;
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(ContentRegion.Jungle, RegionMap.Region);
            Assert.AreEqual(6, RegionMap.LayerCount);
            Assert.AreEqual(16, RegionMap.Nodes.Count);
            Assert.IsEmpty(RegionMap.Path);
            Assert.AreEqual(firstSeed, RegionMap.Nodes[0].EncounterSeed);
            Assert.AreEqual(2, PartnerRoster.Find("P01").RecruitmentDeclines);
        }

        [TestCase("layers")]
        [TestCase("edge")]
        [TestCase("composition")]
        public void TryContinue_InvalidSixLayerMap_RejectsBeforeRestoring(string defect)
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            Assert.AreEqual(6, data.Map.LayerCount);
            if (defect == "layers") data.Map.LayerCount = 0;
            if (defect == "edge") data.Map.Nodes[0].NextIndexes.Add(15);
            if (defect == "composition")
                data.Map.Nodes.Find(n => n.Layer == 2 && n.Type == (int)NodeType.Combat).Type = (int)NodeType.Elite;
            WriteTestSave(path, envelope, data);
            RunSession.Reset();
            Assert.IsFalse(RunSession.TryContinue(out string issue));
            StringAssert.Contains("地图", issue);
            Assert.IsFalse(RegionMap.IsGenerated);
        }

        [TestCase(SaveCheckpointKind.NodeEntry, 2)]
        [TestCase(SaveCheckpointKind.Map, 0)]
        public void TryContinue_NoCompletedElite_RejectsEliteWinFlag(SaveCheckpointKind checkpoint, int column)
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            data.Map.Region = (int)ContentRegion.Jungle;
            data.Flags.GrasslandBossDefeated = true;
            data.Flags.JungleEliteDefeated = true;
            data.Checkpoint = (int)checkpoint;
            data.Map.Path.AddRange(new[] { column, column + 3, column + 6 });
            data.Map.VisitedIndexes.AddRange(data.Map.Path);
            data.Map.CurrentNodeIndex = column + 6;
            Assert.AreEqual(checkpoint == SaveCheckpointKind.NodeEntry,
                data.Map.Nodes[data.Map.CurrentNodeIndex].Type == (int)NodeType.Elite);
            WriteTestSave(path, envelope, data);

            RunSession.Reset();
            Assert.IsFalse(RunSession.TryContinue(out var issue));
            StringAssert.Contains("密林精英", issue);
            Assert.IsFalse(RegionMap.IsGenerated);
            Assert.AreEqual(0, RunSession.RelicSlots);
        }

        [TestCase(4)]
        [TestCase(5)]
        public void TryContinue_MapCheckpointAtBoss_RejectsDeadEnd(int version)
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            envelope.SchemaVersion = version;
            data.Map.Path.AddRange(version == 4 ? new[] { 0, 3, 6, 9 } : new[] { 0, 3, 6, 9, 12, 15 });
            data.Map.VisitedIndexes.AddRange(data.Map.Path);
            data.Map.CurrentNodeIndex = data.Map.Path[data.Map.Path.Count - 1];
            WriteTestSave(path, envelope, data);

            RunSession.Reset();
            Assert.IsFalse(RunSession.TryContinue(out var issue));
            StringAssert.Contains("首领", issue);
            Assert.IsFalse(RegionMap.IsGenerated);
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

        [TestCase(0, 10, false)]
        [TestCase(0, 2, false)]
        [TestCase(1, 10, false)]
        [TestCase(1, 2, true)]
        public void StartEventFromNode_RecruitmentChoice_PreservesWeightedDrawAfterContinue(
            int option, int poolSize, bool expectRepeat)
        {
            RunSession.Reset();
            RunSession.StartNewGame(524071367);
            RunSession.MarkGrasslandBossDefeated();
            // 给相连节点相同的抽取值，单独验证招募选择对权重的影响。
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(71)));
            int first = FindReachable(NodeType.Event);
            RegionMap.Nodes[first].EncounterSeed = 238;
            RunSession.TryMoveToNode(first);
            Assert.IsTrue(RunSession.StartEventFromNode(RegionMap.Nodes[first]));
            Assert.AreEqual("E11", RunSession.CurrentEvent.Id);
            RunSession.ChooseEventOption(option);
            CollectionAssert.Contains(RunSession.EventFlags, "E11");

            // 第二次抽取落在 6.35%。十个等权事件会再次命中 E11，降权后只有缩小池子才命中。
            int second = FindReachable(NodeType.Event);
            var node = RegionMap.Nodes[second];
            node.EncounterSeed = 238;
            if (poolSize == 2) node.EventPoolIds = new[] { "E11", "E13" };
            RunSession.TryMoveToNode(second);
            Assert.IsTrue(RunSession.StartEventFromNode(node));
            string secondId = RunSession.CurrentEvent.Id;
            Assert.AreEqual(expectRepeat, secondId == "E11");

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.AreEqual(secondId, RunSession.CurrentEvent.Id);
            if (expectRepeat)
            {
                Assert.IsFalse(PartnerRoster.Find("P02").IsRecruited);
                RunSession.ChooseEventOption(0);
                Assert.IsTrue(PartnerRoster.Find("P02").IsRecruited);
            }
        }

        [TestCase(71, "E01", "E04")]
        [TestCase(71, "E04", "E01")]
        [TestCase(63, "E04", "E04")]
        public void StartEventFromNode_RepeatedDeclines_CompoundAfterContinue(
            int seed, string firstEvent, string expectedThirdEvent)
        {
            RunSession.Reset();
            RunSession.StartNewGame(seed);
            foreach (string eventId in new[] { firstEvent, "E04" })
            {
                int index = FindReachable(NodeType.Event);
                var node = RegionMap.Nodes[index];
                node.EventPoolIds = new[] { eventId };
                RunSession.TryMoveToNode(index);
                Assert.IsTrue(RunSession.StartEventFromNode(node));
                RunSession.ChooseEventOption(1);
                Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            }

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            Assert.IsFalse(PartnerRoster.Find("P01").IsRecruited);
            // 二选一时，放弃一次和两次的命中率分别为 1/3 和 1/5。节点种子 1 抽到 24.9%，43 抽到 19.0%。
            int third = FindReachable(NodeType.Event);
            var thirdNode = RegionMap.Nodes[third];
            thirdNode.EncounterSeed = seed == 71 ? 1 : 43;
            thirdNode.EventPoolIds = new[] { "E04", "E01" };
            RunSession.TryMoveToNode(third);
            Assert.IsTrue(RunSession.StartEventFromNode(thirdNode));
            Assert.AreEqual(expectedThirdEvent, RunSession.CurrentEvent.Id);
        }

        [Test]
        public void TryContinue_VersionThreeRecruitmentFlags_OnlyUnrecruitedPartnerGetsOneDecline()
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            data.EventFlags.AddRange(new[] { "E01", "E02", "E04" });
            data.Partners.Find(p => p.Id == "P03").IsRecruited = true;
            envelope.SchemaVersion = 3;
            WriteTestSave(path, envelope, data);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string issue), issue);
            Assert.AreEqual(1, PartnerRoster.Find("P01").RecruitmentDeclines);
            Assert.AreEqual(0, PartnerRoster.Find("P03").RecruitmentDeclines);
            Assert.AreEqual(0, PartnerRoster.Find("P02").RecruitmentDeclines);
            RunSession.Reset();
            RunSession.StartNewGame(24680);
            Assert.AreEqual(0, PartnerRoster.Find("P01").RecruitmentDeclines);
        }

        [Test]
        public void TryContinue_NegativeRecruitmentDeclines_RejectsSave()
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            data.Partners[0].RecruitmentDeclines = -1;
            WriteTestSave(path, envelope, data);
            RunSession.Reset();
            Assert.IsFalse(RunSession.TryContinue(out _));
        }

        [Test]
        public void StartEventFromNode_CompletedOrdinaryEvent_CanStillRepeat()
        {
            int index = FindReachable(NodeType.Event);
            var node = RegionMap.Nodes[index];
            node.EventPoolIds = new[] { "E01" };
            RunSession.EventFlags.Add("E01");
            RunSession.TryMoveToNode(index);

            Assert.IsTrue(RunSession.StartEventFromNode(node));
            Assert.AreEqual("E01", RunSession.CurrentEvent.Id);
        }

        [Test]
        public void StartEventFromNode_OnlyRecruitedPartnerInPool_FallsBackWithinRegion()
        {
            int index = FindReachable(NodeType.Event);
            var node = RegionMap.Nodes[index];
            node.EventPoolIds = new[] { "E04" };
            Assert.IsTrue(PartnerRoster.Recruit("P01"));
            RunSession.EventFlags.Add("E04");
            RunSession.TryMoveToNode(index);

            Assert.IsTrue(RunSession.StartEventFromNode(node));
            Assert.AreNotEqual("E04", RunSession.CurrentEvent.Id);
            Assert.AreEqual(ContentRegion.Plains, RunSession.CurrentEvent.Region);
        }

        [Test]
        public void ScoutEncounter_FormationAndEquipment_OnlyActiveSourcesExtendRange()
        {
            int index = FindReachable(NodeType.Combat);
            Assert.IsTrue(PartnerRoster.Recruit("P03"));
            Assert.IsNull(RunSession.ScoutEncounter(index, -1, out _));
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R01");
            Assert.AreEqual(1, RunSession.ScoutRange);
            string name = RunSession.ScoutEncounter(index, -1, out _);
            Assert.IsNotEmpty(name);
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, Array.Empty<string>(), out var issue), issue);
            Assert.IsNull(RunSession.ScoutEncounter(index, -1, out _));
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "PLAYER", "P03" }, out issue), issue);
            Assert.AreEqual(name, RunSession.ScoutEncounter(index, -1, out _));
            Assert.IsNull(RunSession.ScoutEncounter(FindReachable(NodeType.Camp), -1, out _));
            Assert.IsNull(RunSession.ScoutEncounter(-1, -1, out _));
            Assert.IsNull(RunSession.ScoutEncounter(RegionMap.Nodes.Count, -1, out _));

            int second = RegionMap.Nodes[index].NextIndexes.Find(i => RegionMap.Nodes[i].Type != NodeType.Camp);
            Assert.GreaterOrEqual(second, 0);
            Assert.IsNull(RunSession.ScoutEncounter(second, index, out _));
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, new[] { "R01" }, out issue), issue);
            Assert.AreEqual(2, RunSession.ScoutRange);
            Assert.IsNotEmpty(RunSession.ScoutEncounter(second, index, out _));
            Assert.IsNull(RunSession.ScoutEncounter(second, second, out _));
            foreach (int next in RegionMap.Nodes[second].NextIndexes)
                Assert.IsNull(RunSession.ScoutEncounter(next, -1, out _));
        }

        [TestCase(NodeType.Event)]
        [TestCase(NodeType.Combat)]
        public void ScoutEncounter_RepeatedPreviewAndContinue_MatchesEntryWithoutAdvancingRandom(NodeType type)
        {
            int index = FindReachable(type);
            Assert.IsTrue(PartnerRoster.Recruit("P03"));
            if (type == NodeType.Event)
                RegionMap.Nodes[index].EventPoolIds = new[] { "E02", "E01" };
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "PLAYER", "P03" }, out var issue), issue);
            var before = UnityEngine.JsonUtility.ToJson(RunSession.Random.CaptureState());
            string name = RunSession.ScoutEncounter(index, -1, out bool ambush);
            Assert.IsFalse(ambush);
            Assert.IsNotEmpty(name);
            if (type == NodeType.Event) Assert.AreEqual(EventCatalog.Find("E01").DisplayName, name);
            Assert.AreEqual(name, RunSession.ScoutEncounter(index, -1, out _));
            Assert.AreEqual(before, UnityEngine.JsonUtility.ToJson(RunSession.Random.CaptureState()));
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(name, RunSession.ScoutEncounter(index, -1, out _));
            RunSession.Random.Next();
            RunSession.TryMoveToNode(index);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(name, type == NodeType.Event
                ? RunSession.CurrentEvent.DisplayName : CombatManager.EnemyTeam[0].DisplayName);
        }

        [TestCase(11, 1)]
        [TestCase(9, 0)]
        public void ScoutEncounter_EventTriggersCrisis_PreviewsActualAmbush(int risk, int food)
        {
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R01");
            RunSession.SetRiskForTest(risk);
            RunSession.SetFoodForTest(food);
            int index = FindReachable(NodeType.Event);
            string preview = RunSession.ScoutEncounter(index, -1, out bool ambush);
            Assert.IsTrue(ambush);
            RunSession.TryMoveToNode(index);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(GameState.Combat, RunSession.CurrentState);
            Assert.AreEqual(CombatManager.EnemyTeam[0].DisplayName + "+" + CombatManager.EnemyTeam[1].DisplayName, preview);
        }

        [Test]
        public void TryContinue_CrisisAtCamp_ReducesRiskOnceAndDefersAmbush()
        {
            RunSession.SetRiskForTest(11);
            RunSession.TryMoveToNode(FindReachable(NodeType.Camp));
            Assert.AreEqual(5, RunSession.Risk);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(3, RunSession.Risk);
            Assert.IsTrue(RunSession.AmbushPending);
            Assert.IsTrue(RunSession.LeaveCamp());
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(GameState.Combat, RunSession.CurrentState);
            Assert.AreEqual(2, CombatManager.EnemyTeam.Count);
            Assert.AreEqual(4, RunSession.Risk);
            Assert.IsFalse(RunSession.AmbushPending);
        }

        [TestCase(14, 10, false)]
        [TestCase(16, 11, true)]
        [TestCase(16, 12, true)]
        public void TryContinue_SavedFoodAndRisk_PreservesValuesAndPredictsNextMove(int food, int risk, bool expectedAmbush)
        {
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R01");
            RunSession.SetFoodForTest(food);
            RunSession.SetRiskForTest(risk);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out var issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(food, RunSession.Food);
            Assert.AreEqual(risk, RunSession.Risk);
            int index = FindReachable(NodeType.Combat);
            RunSession.ScoutEncounter(index, -1, out bool ambush);
            Assert.AreEqual(expectedAmbush, ambush);
            RunSession.TryMoveToNode(index);
            Assert.AreEqual(expectedAmbush, RunSession.AmbushPending);
            Assert.AreEqual(expectedAmbush ? 5 : 11, RunSession.Risk);
        }

        [Test]
        public void TryContinue_LegacyEventEntry_ReusesOriginalRandomAndSeedsFutureNodes()
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            envelope.SchemaVersion = 4;
            data.Checkpoint = (int)SaveCheckpointKind.NodeEntry;
            int index = FindReachable(NodeType.Event);
            data.Map.Path.Add(index);
            data.Map.VisitedIndexes.Add(index);
            data.Map.CurrentNodeIndex = index;
            WriteTestSave(path, envelope, data);
            Assert.IsTrue(GameRandom.TryCreate(data.Random, out var rng, out _));
            var pool = data.Map.Nodes[index].EventPoolIds;
            string expected = pool[rng.Next(pool.Length)];
            int nextRandom = rng.Next();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                RunSession.Reset();
                Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
                Assert.AreEqual(4, RegionMap.LayerCount);
                Assert.AreEqual(expected, RunSession.CurrentEvent.Id);
                Assert.AreEqual(nextRandom, RunSession.Random.Next());
                foreach (int next in RegionMap.ReachableNext())
                    Assert.Greater(RegionMap.Nodes[next].EncounterSeed, 0);
            }
        }

        [Test]
        public void NodeEntry_Event_ContinueRestartsSameEvent()
        {
            int nodeIndex = FindReachable(NodeType.Event);
            var node = RegionMap.Nodes[nodeIndex];
            var previewRandom = new GameRandom(node.EncounterSeed);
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
            PartnerRoster.Recruit("P01");
            Assert.IsNull(PartnerRoster.SetActiveTeam(new[] { "P01" }));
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
            RunSession.MarkGrasslandBossDefeated();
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
            PartnerRoster.Recruit("P01");
            var partner = PartnerRoster.Find("P01");
            partner.Disease = 1;
            partner.CurrentHp = 19;
            Assert.IsTrue(CampaignSaveService.TrySave(SaveCheckpointKind.Map, out string message), message);

            // 模拟旧档旅人 35/45、阿德里安 19/38。
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            envelope.SchemaVersion = 1;
            WriteTestSave(path, envelope, data);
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
        public void AddRelic_BeforePlainsBoss_CollectsWithoutEquippingOrApplyingEffects()
        {
            Assert.AreEqual(0, RunSession.RelicSlots);
            RunSession.AddRelic("R03");
            Assert.IsTrue(RunSession.HasRelic("R03"));
            Assert.IsEmpty(RunSession.EquippedRelics);
            Assert.IsFalse(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, new[] { "R03" }, out _));
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.IsTrue(RunSession.HasRelic("R03"));
            Assert.IsFalse(RunSession.IsEquipped("R03"));
            int index = FindReachable(NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            Assert.AreEqual(0, CombatManager.PlayerTeam[0].Armor);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TryContinue_JungleEliteNode_OnlyEliteVictoryUnlocksSecondSlot(bool ambush)
        {
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R03");
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(24680)));
            MoveCostTests.MoveBeforeThirdLayerElite();
            if (ambush) RunSession.SetRiskForTest(GameStartParameters.RiskThreshold - 1);
            RunSession.TryMoveToNode(FindReachable(NodeType.Elite));

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string issue), issue);
            Assert.AreEqual(EncounterConfig.EncounterType.Elite, CombatManager.CurrentEncounterType);
            Assert.AreEqual(ambush ? 2 : 1, CombatManager.EnemyTeam.Count);
            Assert.AreEqual(1, RunSession.RelicSlots);
            foreach (var enemy in CombatManager.EnemyTeam) enemy.TakeTrueDamage(enemy.CurrentHp);
            CombatManager.CheckEndCondition();
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
            int expected = ambush ? 1 : 2;
            Assert.AreEqual(expected, RunSession.RelicSlots);
            Assert.AreEqual(ambush ? 0 : 1, SecondSlotRecords());
            RunSession.AddRelic("R06");
            RunSession.AddRelic("R04");
            Assert.AreEqual(expected, RunSession.EquippedRelics.Count);
            RewardResolver.SkipReward();
            Assert.IsTrue(RunSession.CompleteRewardAndReturnToMap(out issue), issue);

            RunSession.Reset();
            RunSession.SetBossDefeatedForTest(false);
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(expected, RunSession.RelicSlots);
            Assert.AreEqual(expected, RunSession.EquippedRelics.Count);
            var active = RunSession.CampaignDeck.Active;
            Assert.IsFalse(RunSession.TryApplyLoadout(active, new[] { "R03", "R06", "R04" }, out _));
            Assert.IsTrue(RunSession.TryApplyLoadout(active, Array.Empty<string>(), out issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(expected, RunSession.RelicSlots);
            Assert.IsEmpty(RunSession.EquippedRelics);
            RunSession.Reset();
            RunSession.StartNewGame(12345);
            Assert.AreEqual(0, RunSession.RelicSlots);
            RunSession.MarkGrasslandBossDefeated();
            Assert.AreEqual(1, RunSession.RelicSlots);
        }

        private static int SecondSlotRecords()
        {
            int count = 0;
            foreach (var entry in RunRecord.Entries)
                if (entry.Detail.Contains("已解锁第 2 个遗物槽")) count++;
            return count;
        }

        private static void WinAndFinishRewards(int slotsBeforeReturn)
        {
            foreach (var enemy in CombatManager.EnemyTeam) enemy.TakeTrueDamage(enemy.CurrentHp);
            CombatManager.CheckEndCondition();
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
            Assert.AreEqual(slotsBeforeReturn, RunSession.RelicSlots);
            Assert.IsFalse(RunSession.CompleteRewardAndReturnToMap(out _));
            Assert.AreEqual(slotsBeforeReturn, RunSession.RelicSlots);
            RewardResolver.SkipReward();
            Assert.IsTrue(RunSession.CompleteRewardAndReturnToMap(out var issue), issue);
        }

        [TestCase(NodeType.Combat, false, false)]
        [TestCase(NodeType.Event, false, false)]
        [TestCase(NodeType.Camp, false, false)]
        [TestCase(NodeType.Event, true, false)]
        [TestCase(NodeType.Event, false, true)]
        public void TryContinue_FourthLayer_UnlocksOnlyAfterReturningToMap(NodeType type, bool eventBattle, bool ambush)
        {
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R03");
            RunSession.AddRelic("R04");
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(24680)));
            int target = 9;
            while (RegionMap.Nodes[target].Type != type) target++;
            for (int i = target - 9; i < target; i += 3)
                Assert.IsTrue(RegionMap.TryMoveTo(i, out _));
            if (type == NodeType.Event) RegionMap.Nodes[target].EventPoolIds = new[] { "E13" };
            if (ambush) RunSession.SetRiskForTest(GameStartParameters.RiskThreshold - 1);
            RunSession.TryMoveToNode(target);
            Assert.AreEqual(1, RunSession.RelicSlots);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(1, RunSession.RelicSlots);
            Assert.AreEqual(0, SecondSlotRecords());

            if (type == NodeType.Camp)
            {
                RunSession.UseCampAction(CampAction.Gather);
                RunSession.Reset();
                Assert.IsTrue(RunSession.TryContinue(out issue), issue);
                Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
                Assert.AreEqual(CampAction.Gather, RunSession.UsedCampAction);
                Assert.AreEqual(1, RunSession.RelicSlots);
                Assert.IsTrue(RunSession.LeaveCamp());
                Assert.IsFalse(RunSession.LeaveCamp());
            }
            else
            {
                if (type == NodeType.Event && !ambush)
                    RunSession.ChooseEventOption(eventBattle ? 2 : 1);
                if (ambush || eventBattle || type == NodeType.Combat)
                    WinAndFinishRewards(1);
            }

            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.IsFalse(RunSession.JungleEliteDefeated);
            Assert.AreEqual(1, SecondSlotRecords());
            CollectionAssert.AreEqual(new[] { "R03" }, RunSession.EquippedRelics);
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, new[] { "R03", "R04" }, out issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.AreEqual(2, RunSession.EquippedRelics.Count);
            Assert.AreEqual(1, SecondSlotRecords());
            Assert.IsFalse(RunSession.JungleEliteDefeated);
        }

        [Test]
        public void CompleteRewardAndReturnToMap_EarlyUnlockThenFourthLayer_KeepsOneUnlockRecord()
        {
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(24680)));
            MoveCostTests.MoveBeforeThirdLayerElite();
            int elite = FindReachable(NodeType.Elite);
            RunSession.TryMoveToNode(elite);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[elite]));
            WinAndFinishRewards(2);
            Assert.AreEqual(1, SecondSlotRecords());
            int fourth = RegionMap.ReachableNext()[0];
            var node = RegionMap.Nodes[fourth];
            if (node.Type == NodeType.Event) node.EventPoolIds = new[] { "E13" };
            RunSession.SetRiskForTest(0);
            RunSession.TryMoveToNode(fourth);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            if (node.Type == NodeType.Event) RunSession.ChooseEventOption(1);
            else if (node.Type == NodeType.Camp) Assert.IsTrue(RunSession.LeaveCamp());
            else WinAndFinishRewards(2);
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(1, SecondSlotRecords());
            Assert.IsTrue(RunSession.JungleEliteDefeated);
            Assert.AreEqual(2, RunSession.RelicSlots);
        }

        [Test]
        public void TryContinue_SecondSlotWithoutProgress_RejectsBeforeRestore()
        {
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            data.Map.Region = (int)ContentRegion.Jungle;
            data.Flags.GrasslandBossDefeated = true;
            data.Flags.SecondRelicSlotUnlocked = true;
            WriteTestSave(path, envelope, data);
            RunSession.Reset();
            Assert.IsFalse(RunSession.TryContinue(out var issue));
            StringAssert.Contains("第二遗物槽", issue);
            Assert.IsFalse(RegionMap.IsGenerated);
        }

        [Test]
        public void CompleteRewardAndReturnToMap_FifthLayerElite_DoesNotRepeatGuaranteedUnlock()
        {
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(71)));
            int elite = 12;
            while (RegionMap.Nodes[elite].Type != NodeType.Elite) elite++;
            for (int i = elite - 12; i < elite; i += 3)
                Assert.IsTrue(RegionMap.TryMoveTo(i, out _));
            // 模拟已完成第 4 层、缺少进度解锁标记的 A3-27.1 存档。
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out var issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.AreEqual(1, SecondSlotRecords());
            RunSession.TryMoveToNode(elite);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[elite]));
            WinAndFinishRewards(2);
            Assert.IsTrue(RunSession.JungleEliteDefeated);
            Assert.AreEqual(1, SecondSlotRecords());
        }

        private static void WriteFourLayerJungle(SaveCheckpointKind checkpoint, bool eliteWon, params int[] route)
        {
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(71)));
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out var issue), issue);
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            envelope.SchemaVersion = 4;
            data.Flags.JungleEliteDefeated = eliteWon;
            data.Checkpoint = (int)checkpoint;
            data.Map.Path.AddRange(route);
            data.Map.VisitedIndexes.AddRange(route);
            data.Map.CurrentNodeIndex = route[route.Length - 1];
            WriteTestSave(path, envelope, data);
            RunSession.Reset();
        }

        [TestCase(SaveCheckpointKind.Map, false)]
        [TestCase(SaveCheckpointKind.NodeEntry, false)]
        [TestCase(SaveCheckpointKind.Map, true)]
        public void TryContinue_FourLayerJungle_RespectsCompletedLayersAndExistingUnlock(SaveCheckpointKind checkpoint, bool eliteWon)
        {
            // 种子 71 的旧图左列经过精英，中列第 3 层为普通战斗。
            WriteFourLayerJungle(checkpoint, eliteWon, eliteWon ? new[] { 0, 3, 6 } : new[] { 1, 4, 7 });
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(4, RegionMap.LayerCount);
            if (checkpoint == SaveCheckpointKind.NodeEntry)
            {
                Assert.AreEqual(1, RunSession.RelicSlots);
                WinAndFinishRewards(1);
            }
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.AreEqual(eliteWon, RunSession.JungleEliteDefeated);
            Assert.AreEqual(eliteWon ? 0 : 1, SecondSlotRecords());
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.AreEqual(eliteWon ? 0 : 1, SecondSlotRecords());
        }

        [Test]
        public void TryContinue_LegacyEliteEntry_UnlocksOnlyOnVictoryAndKeepsBothItems()
        {
            RunSession.AddRelic("R03");
            WriteFourLayerJungle(SaveCheckpointKind.NodeEntry, false, 0, 3);
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(EncounterConfig.EncounterType.Elite, CombatManager.CurrentEncounterType);
            Assert.AreEqual(1, RunSession.RelicSlots);
            WinAndFinishRewards(2);
            Assert.IsTrue(RunSession.JungleEliteDefeated);
            RunSession.AddRelic("R04");
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, new[] { "R03", "R04" }, out issue), issue);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(4, RegionMap.LayerCount);
            Assert.AreEqual(2, RegionMap.CurrentLayer);
            Assert.IsTrue(RunSession.JungleEliteDefeated);
            Assert.AreEqual(1, SecondSlotRecords());
            CollectionAssert.AreEqual(new[] { "R03", "R04" }, RunSession.EquippedRelics);
        }

        [Test]
        public void TryContinue_LegacyThirdLayerCamp_AppliesEntryOnceAndUnlocksOnLeave()
        {
            RunSession.SetRiskForTest(6);
            WriteFourLayerJungle(SaveCheckpointKind.NodeEntry, false, 2, 5, 8);
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(4, RunSession.Risk);
            Assert.AreEqual(1, RunSession.RelicSlots);
            RunSession.UseCampAction(CampAction.Gather);
            int food = RunSession.Food;
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(4, RunSession.Risk);
            Assert.AreEqual(food, RunSession.Food);
            Assert.AreEqual(CampAction.Gather, RunSession.UsedCampAction);
            Assert.AreEqual(1, RunSession.RelicSlots);
            Assert.IsTrue(RunSession.LeaveCamp());
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.AreEqual(1, SecondSlotRecords());
        }

        [Test]
        public void TryContinue_LegacyBossEntry_BackfillsOnceAndRestartsSameBattle()
        {
            WriteFourLayerJungle(SaveCheckpointKind.NodeEntry, false, 1, 4, 7, 9);
            Assert.IsTrue(RunSession.TryContinue(out var issue), issue);
            Assert.AreEqual(GameState.Combat, RunSession.CurrentState);
            Assert.AreEqual("EN10", CombatManager.EnemyTeam[0].Id);
            Assert.AreEqual(2, RunSession.RelicSlots);
            Assert.AreEqual(1, SecondSlotRecords());
            var hand = new List<string>(CombatManager.Deck.Hand);
            int next = RunSession.Random.Next();
            var saved = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(CampaignSaveService.PrimaryPath));
            Assert.AreEqual(5, saved.SchemaVersion);
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(saved.Payload);
            Assert.AreEqual((int)SaveCheckpointKind.NodeEntry, data.Checkpoint);
            Assert.IsTrue(data.Flags.SecondRelicSlotUnlocked);
            Assert.IsFalse(data.Flags.JungleEliteDefeated);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            Assert.AreEqual(4, RegionMap.CurrentLayer);
            Assert.AreEqual("EN10", CombatManager.EnemyTeam[0].Id);
            CollectionAssert.AreEqual(hand, CombatManager.Deck.Hand);
            Assert.AreEqual(next, RunSession.Random.Next());
            Assert.AreEqual(1, SecondSlotRecords());
        }

        [Test]
        public void ChooseEventOption_JungleBanditVictory_DoesNotUnlockSecondSlot()
        {
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(24680)));
            RunSession.TryMoveToNode(FindReachable(NodeType.Event));
            Assert.IsTrue(RunSession.StartEvent("E13"));
            RunSession.ChooseEventOption(2);
            Assert.AreEqual("EN08", CombatManager.EnemyTeam[0].Id);
            CombatManager.EnemyTeam[0].TakeTrueDamage(100);
            CombatManager.CheckEndCondition();
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
            Assert.AreEqual(1, RunSession.RelicSlots);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TryContinue_VersionTwoEquipment_PreservesCollectionAndRespectsNewCapacity(bool defeated)
        {
            RunSession.SetBossDefeatedForTest(defeated);
            foreach (var id in new[] { "R03", "R04", "R06" }) RunSession.AddRelic(id);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            string path = CampaignSaveService.PrimaryPath;
            var envelope = UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path));
            var data = UnityEngine.JsonUtility.FromJson<CampaignSaveData>(envelope.Payload);
            data.EquippedRelicIds = new List<string> { "R06", "R03" };
            if (defeated) data.EquippedRelicIds.Add("R04");
            envelope.SchemaVersion = 2;
            WriteTestSave(path, envelope, data);

            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(data.RelicIds, RunSession.Relics);
            CollectionAssert.AreEqual(defeated ? new[] { "R06" } : Array.Empty<string>(), RunSession.EquippedRelics);
            Assert.AreEqual(defeated, RunSession.RelicManagementUnlocked);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out issue), issue);
            Assert.AreEqual(CampaignSaveService.CurrentSchemaVersion,
                UnityEngine.JsonUtility.FromJson<LegacyEnvelope>(File.ReadAllText(path)).SchemaVersion);
        }

        [Test]
        public void TryContinue_LegacyCollection_PreservesCopiesAndAutoEquipsFirstUnlockedSlot()
        {
            RunSession.MarkGrasslandBossDefeated();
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
            envelope.SchemaVersion = 2;
            WriteTestSave(path, envelope, data);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(data.Deck.Cards, RunSession.CampaignDeck.Cards);
            Assert.AreEqual(15, RunSession.CampaignDeck.ReserveCount);
            CollectionAssert.AreEqual(new[] { "R03" }, RunSession.EquippedRelics);
        }

        private static void UseFourLayerMap(RegionMapSaveData map)
        {
            map.LayerCount = 0;
            // 旧版各层的候选构成对应新版第 1、3、4、6 层。
            map.Nodes.RemoveAll(n => n.Layer == 2 || n.Layer == 5);
            for (int i = 0; i < map.Nodes.Count; i++)
            {
                var node = map.Nodes[i];
                node.Layer = i / 3 + 1;
                node.EncounterSeed = 0;
                node.NextIndexes.Clear();
                if (i < 9) node.NextIndexes.Add(Math.Min(i + 3, 9));
            }
            map.Nodes[1].NextIndexes.Add(5);
        }

        private static void WriteTestSave(string path, LegacyEnvelope envelope, CampaignSaveData data)
        {
            if (envelope.SchemaVersion < 5) UseFourLayerMap(data.Map);
            envelope.Payload = UnityEngine.JsonUtility.ToJson(data);
            if (envelope.SchemaVersion < 5)
                envelope.Payload = envelope.Payload.Replace("\"LayerCount\":0,", "")
                    .Replace("\"EncounterSeed\":0,", "")
                    .Replace("\"SecondRelicSlotUnlocked\":false,", "");
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(envelope.Payload));
                envelope.IntegrityHash = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
            File.WriteAllText(path, UnityEngine.JsonUtility.ToJson(envelope));
        }

        [Test]
        public void ApplyLoadout_SwapAndContinue_OnlyActiveCardsAndEquipmentReachCombat()
        {
            var deck = RunSession.CampaignDeck;
            deck.AddCard("C02");
            RunSession.MarkGrasslandBossDefeated();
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
            Assert.IsFalse(RunSession.TryApplyLoadout(deck.Active, new[] { "R03", "R04" }, out _));
            Assert.IsFalse(RunSession.TryApplyLoadout(deck.Active, new[] { "R02" }, out _));
            Assert.IsTrue(RunSession.TryApplyLoadout(deck.Active, new[] { "R04" }, out var message), message);
            Assert.AreEqual(1, RunSession.EquippedRelics.Count);
            Assert.IsTrue(RunSession.TryApplyLoadout(deck.Active, new string[0], out message), message);
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out message), message);
            Assert.AreEqual(0, RunSession.EquippedRelics.Count);
            Assert.AreEqual(1, RunSession.RelicSlots);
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
            RunSession.MarkGrasslandBossDefeated();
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

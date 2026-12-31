using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OneJourney.Core;

namespace OneJourney.Tests.EditMode
{
    /// <summary>六层地图招募抽样。只按可达节点类型选路，沿用战役的事件池、资源和招募条件。</summary>
    public class RecruitmentRouteTests
    {
        private const int Runs = 1000;

        [SetUp]
        public void SetUp()
        {
            CampaignSaveService.ResetStorageDirectoryForTests();
            ContentRegistry.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            RunSession.Reset();
            RunSession.Relics.Clear();
        }

        [TestCase(0, "E03")]
        [TestCase(1, "E02")]
        public void StartEventFromNode_Seed14_OnlyDecliningAllowsKnoxToReappear(int option, string expected)
        {
            RunSession.Reset();
            RunSession.StartNewGame(14);
            // 草原前两层的中列均为事件，使用原始连线、节点种子与完整事件池。
            RunSession.TryMoveToNode(1);
            Assert.IsTrue(RunSession.StartEventFromNode(RegionMap.Nodes[1]));
            Assert.AreEqual("E02", RunSession.CurrentEvent.Id);
            RunSession.ChooseEventOption(option);
            Assert.AreEqual(option == 0, PartnerRoster.Find("P03").IsRecruited);
            Assert.AreEqual(option, PartnerRoster.Find("P03").RecruitmentDeclines);

            RunSession.TryMoveToNode(4);
            Assert.IsTrue(RunSession.StartEventFromNode(RegionMap.Nodes[4]));
            Assert.AreEqual(expected, RunSession.CurrentEvent.Id);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StartNewGame_SixLayerRoutes_RecruitsOnlyThroughAvailableEvents(bool preferEvents)
        {
            var routeSeeds = new GameRandom(2704);
            var encounters = PartnerRoster.All.ToDictionary(p => p.Def.Id, p => 0);
            var joined = PartnerRoster.All.ToDictionary(p => p.Def.Id, p => 0);
            int events = 0, noEvents = 0, noRecruitEvent = 0, soloAfterPlains = 0, solo = 0, full = 0;
            for (int seed = 1; seed <= Runs; seed++)
            {
                RunSession.Reset();
                RunSession.StartNewGame(seed);
                var route = new GameRandom(routeSeeds.Next());
                var recruits = new HashSet<string>();
                int previousEvents = events;
                bool sawRecruit = false;
                for (int step = 0; step < 12; step++)
                {
                    Assert.AreEqual(GameState.Map, RunSession.CurrentState, "种子 " + seed);
                    Assert.AreEqual(step < 6 ? ContentRegion.Plains : ContentRegion.Jungle, RegionMap.Region);
                    int index = PickNext(route, preferEvents);
                    var node = RegionMap.Nodes[index];
                    RunSession.TryMoveToNode(index);
                    Assert.AreEqual(GameState.Move, RunSession.CurrentState);
                    if (node.Type == NodeType.Event && !RunSession.AmbushPending)
                    {
                        events++;
                        Assert.IsTrue(RunSession.StartEventFromNode(node));
                        var evt = RunSession.CurrentEvent;
                        if (evt.RecruitPartnerId != null)
                        {
                            sawRecruit = true;
                            encounters[evt.RecruitPartnerId]++;
                            Assert.IsFalse(recruits.Contains(evt.RecruitPartnerId), "已招募后再次抽到 " + evt.Id);
                        }

                        string id = ResolveEvent(evt);
                        if (evt.RecruitPartnerId != null && id == null)
                        {
                            Assert.Greater(PartnerRoster.Find(evt.RecruitPartnerId).RecruitmentDeclines, 0, evt.Id);
                        }
                        if (id != null)
                        {
                            Assert.IsTrue(PartnerRoster.Find(id).IsRecruited, evt.Id);
                            Assert.IsTrue(recruits.Add(id));
                            joined[id]++;
                        }
                    }
                    else if (node.Type == NodeType.Camp)
                    {
                        Assert.IsTrue(GameFlow.TryTransition(GameState.Camp, "招募路线入营"));
                        RunSession.EnterCampNode();
                        RunSession.UseCampAction(CampAction.Gather);
                        Assert.IsTrue(RunSession.LeaveCamp());
                    }
                    else
                    {
                        Assert.IsTrue(node.Type == NodeType.Event
                            ? RunSession.StartAmbushCombat() : RunSession.StartNodeCombat(node));
                        WinCombat();
                    }

                    Assert.AreEqual(recruits.Count, PartnerRoster.All.Count(p => p.IsRecruited),
                        $"种子 {seed}，第 {step + 1} 步");
                    if (step == 5 && recruits.Count == 0) soloAfterPlains++;
                }

                Assert.AreEqual(GameState.Victory, RunSession.CurrentState);
                if (events == previousEvents) noEvents++;
                if (!sawRecruit) noRecruitEvent++;
                if (recruits.Count == 0) solo++;
                if (recruits.Count >= GameStartParameters.MaxPartySize - 1) full++;
            }

            TestContext.WriteLine($"招募抽样 事件优先={preferEvents} 局数={Runs} 事件数={events} " +
                $"无事件局={noEvents} 未遇招募局={noRecruitEvent} 草原零招募局={soloAfterPlains} " +
                $"全程零招募局={solo} 可满编局={full} 招募人数={joined.Values.Sum()}");
            TestContext.WriteLine("遇到次数/成功人数 " + string.Join(" ", encounters.Select(pair =>
                $"{pair.Key}={pair.Value}/{joined[pair.Key]}")));
            Assert.Greater(noRecruitEvent, 0, "允许整局错过招募");
            foreach (var pair in joined)
                Assert.Greater(pair.Value, 0, pair.Key + " 在样本中没有成功招募过");
        }

        private static int PickNext(GameRandom route, bool preferEvents)
        {
            var next = RegionMap.ReachableNext();
            int random = next[route.Next(next.Count)];
            if (preferEvents)
            {
                foreach (int index in next)
                    if (RegionMap.Nodes[index].Type == NodeType.Event) return index;
            }
            return random;
        }

        private static string ResolveEvent(EventDef evt)
        {
            // 招募优先，其余按面板顺序选择无需指定卡牌或单位的首个合法选项。
            int choice = Array.FindIndex(evt.Options, o =>
                (o.RecruitPartnerId != null || o.VictoryBonusPartnerId != null)
                && RunSession.EventOptionBlockReason(o) == null);
            if (choice < 0)
            {
                choice = Array.FindIndex(evt.Options, o => !o.RemoveCard && !o.UpgradeCard
                    && o.StatusChoice == EventStatusChoice.None && RunSession.EventOptionBlockReason(o) == null);
            }
            Assert.GreaterOrEqual(choice, 0, $"种子 {RunSession.Seed}，{evt.Id} 缺少可选项");
            var option = evt.Options[choice];
            RunSession.ChooseEventOption(choice);
            if (RunSession.CurrentState == GameState.Combat) WinCombat();
            Assert.AreEqual(GameState.Map, RunSession.CurrentState, evt.Id);
            return option.RecruitPartnerId ?? option.VictoryBonusPartnerId;
        }

        private static void WinCombat()
        {
            // 假定全胜，保留自动资源与事件奖励，放弃自选卡牌与遗物。
            foreach (var enemy in CombatManager.EnemyTeam) enemy.TakeTrueDamage(enemy.CurrentHp);
            CombatManager.CheckEndCondition();
            if (RunSession.CurrentState == GameState.Victory) return;
            RewardResolver.SkipReward();
            Assert.IsTrue(RunSession.CompleteRewardAndReturnToMap(out string result), result);
        }
    }
}

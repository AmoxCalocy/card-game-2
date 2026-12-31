using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OneJourney.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace OneJourney.Tests.PlayMode
{
    public class MapPageTests
    {
        private string _directory;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            CampaignSaveService.SetStorageDirectoryForTests(_directory);
            TutorialProgressService.SetStorageKeyForTests("MapPageTests." + Guid.NewGuid());
            TutorialProgressService.SkipAll();
            RunSession.Reset();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            RunSession.Reset();
            CampaignSaveService.ResetStorageDirectoryForTests();
            TutorialProgressService.ResetStorageKeyForTests();
            Directory.Delete(_directory, true);
        }

        [UnityTest]
        public IEnumerator Continue_SixLayerPlains_ShowsEntireRouteAndSupportsPreviewAndCancel()
        {
            RunSession.StartNewGame(71);
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R01");
            Assert.IsTrue(PartnerRoster.Recruit("P03"));
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "PLAYER", "P03" }, out string issue), issue);
            RunSession.Reset();
            FormationTests.Click("Button_继续游戏");
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();

            var page = UnityEngine.Object.FindObjectOfType<MapPageView>();
            var nodes = page.GetComponentsInChildren<MapNodeView>();
            StringAssert.Contains("粮食 16/30", page.transform.Find("HeaderPanel/Resources").GetComponent<TMP_Text>().text);
            StringAssert.Contains("0/12", page.transform.Find("HeaderPanel/Risk").GetComponent<TMP_Text>().text);
            Assert.AreEqual(17, nodes.Length);
            Assert.AreEqual(3, nodes.Count(n => n.Button.IsInteractable()));
            Assert.AreEqual(page.PreferredButton.gameObject, EventSystem.current.currentSelectedGameObject);
            var panel = (RectTransform)page.transform.Find("RoutePanel");
            var nodeLayer = (RectTransform)panel.Find("NodeLayer");
            var start = (RectTransform)nodeLayer.Find("MapStart");
            int combat = RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Combat);
            string enemy = RunSession.ScoutEncounter(combat, -1, out _);
            Assert.IsNotEmpty(enemy);
            Assert.AreEqual(enemy, nodeLayer.Find("MapNode_" + combat + "/Layer").GetComponent<TMP_Text>().text);
            int second = RegionMap.Nodes[combat].NextIndexes.First(i => RegionMap.Nodes[i].Type != NodeType.Camp);
            var future = nodeLayer.Find("MapNode_" + second);
            Assert.AreEqual("预计遭遇", future.Find("State").GetComponent<TMP_Text>().text);
            Assert.IsFalse(future.GetComponent<MapNodeView>().Button.IsInteractable());
            float previousY = start.anchoredPosition.y;
            Assert.Greater(previousY + start.rect.yMin, nodeLayer.rect.yMin);
            for (int layer = 1; layer <= 6; layer++)
            {
                var label = panel.Find("GuideLabel_" + layer).GetComponent<TMP_Text>();
                Assert.AreEqual("第 " + layer + " 层", label.text);
                float y = label.rectTransform.anchoredPosition.y;
                Assert.Greater(y - previousY, start.rect.height);
                Assert.Less(y + start.rect.yMax, nodeLayer.rect.yMax);
                previousY = y;
                for (int i = 0; i < RegionMap.Nodes.Count; i++)
                {
                    if (RegionMap.Nodes[i].Layer != layer) continue;
                    var node = (RectTransform)panel.Find("NodeLayer/MapNode_" + i);
                    Assert.AreEqual(y, node.anchoredPosition.y, 0.01f);
                }
            }
            foreach (var text in page.GetComponentsInChildren<TMP_Text>())
                Assert.IsFalse(text.isTextOverflowing, text.name + " " + text.text);

            var progress = page.transform.Find("HeaderPanel/Progress").GetComponent<TMP_Text>();
            StringAssert.Contains("共 6 层", progress.text);
            var focus = page.PreferredButton;
            focus.OnSubmit(new BaseEventData(EventSystem.current));
            StringAssert.Contains("后续路线", progress.text);
            int first = RegionMap.ReachableNext().First();
            int offRoute = RegionMap.ReachableNext()
                .SelectMany(i => RegionMap.Nodes[i].NextIndexes)
                .First(i => !RegionMap.Nodes[first].NextIndexes.Contains(i) && RegionMap.Nodes[i].Type != NodeType.Camp);
            var labelOffRoute = nodeLayer.Find("MapNode_" + offRoute + "/Layer").GetComponent<TMP_Text>();
            Assert.AreEqual("第 2 层", labelOffRoute.text);
            Assert.IsTrue(page.CancelSelection());
            Assert.AreEqual(RunSession.ScoutEncounter(offRoute, -1, out _), labelOffRoute.text);
            Assert.AreEqual(0, RegionMap.CurrentLayer);
            StringAssert.Contains("共 6 层", progress.text);

            int camp = RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Camp);
            var button = panel.Find("NodeLayer/MapNode_" + camp).GetComponent<MapNodeView>().Button;
            var click = new PointerEventData(EventSystem.current);
            button.OnPointerClick(click);
            Assert.AreEqual(0, RegionMap.CurrentLayer);
            button.OnPointerClick(click);
            Assert.AreEqual(1, RegionMap.CurrentLayer);
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
        }

        [UnityTest]
        public IEnumerator ChangeLoadout_JungleMap_RefreshesScoutingOnlyOnApplyAndRestoresOnContinue()
        {
            RunSession.StartNewGame(71);
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(71)));
            Assert.IsTrue(PartnerRoster.Recruit("P03"));
            Assert.IsTrue(RunSession.CampaignDeck.AddCard("C02"));
            RunSession.AddRelic("R01");
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, Array.Empty<string>(), out var issue), issue);
            RunSession.Reset();
            FormationTests.Click("Button_继续游戏");
            yield return null;
            AssertScouting(0);
            string randomState = JsonUtility.ToJson(RunSession.Random.CaptureState());

            foreach (bool apply in new[] { false, true })
            {
                FormationTests.Click("HeaderPanel/FormationButton");
                yield return null;
                FormationTests.Click("Reserve/Row1");
                yield return null;
                FormationTests.Click("Detail/Toggle");
                FormationTests.Click(apply ? "Panel/Apply" : "Panel/Cancel");
                yield return null;
                AssertScouting(apply ? 1 : 0);
            }

            foreach (bool apply in new[] { false, true })
            {
                FormationTests.Click("HeaderPanel/DeckButton");
                yield return null;
                FormationTests.Click("DeckPanel/Move");
                yield return null;
                FormationTests.Click("DeckPanel/RelicTab");
                yield return null;
                FormationTests.Click("Items/Item1");
                yield return null;
                FormationTests.Click("Detail/Replace");
                yield return null;
                FormationTests.Click(apply ? "Panel/Apply" : "Panel/Cancel");
                yield return null;
                Assert.AreEqual(apply ? 10 : 11, RunSession.CampaignDeck.Active.Count);
                AssertScouting(apply ? 2 : 1);
            }

            FormationTests.Click("HeaderPanel/ReturnToMenuButton");
            yield return null;
            FormationTests.Click("Button_继续游戏");
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "PLAYER", "P03" }, PartnerRoster.FormationIds());
            CollectionAssert.AreEqual(new[] { "R01" }, RunSession.EquippedRelics);
            Assert.AreEqual(10, RunSession.CampaignDeck.Active.Count);
            AssertScouting(2);
            var page = UnityEngine.Object.FindObjectOfType<MapPageView>();
            Assert.AreEqual(page.PreferredButton.gameObject, EventSystem.current.currentSelectedGameObject);

            FormationTests.Click("HeaderPanel/FormationButton");
            yield return null;
            FormationTests.Click("Active/Slot2");
            yield return null;
            FormationTests.Click("Detail/Toggle");
            FormationTests.Click("Panel/Apply");
            yield return null;
            AssertScouting(1);
            FormationTests.Click("HeaderPanel/RelicsButton");
            yield return null;
            FormationTests.Click("Detail/Remove");
            yield return null;
            FormationTests.Click("Panel/Apply");
            yield return null;
            AssertScouting(0);
            Assert.AreEqual(randomState, JsonUtility.ToJson(RunSession.Random.CaptureState()));
        }

        private static void AssertScouting(int range)
        {
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(0, RegionMap.CurrentLayer);
            Assert.AreEqual(range, RunSession.ScoutRange);
            for (int layer = 1; layer <= 2; layer++)
            {
                int index = Enumerable.Range(0, RegionMap.Nodes.Count)
                    .First(i => RegionMap.Nodes[i].Layer == layer && RegionMap.Nodes[i].Type == NodeType.Combat);
                var node = GameObject.Find("MapNode_" + index).transform;
                string expected = layer <= range ? RunSession.ScoutEncounter(index, -1, out _) : "第 " + layer + " 层";
                Assert.IsNotEmpty(expected);
                Assert.AreEqual(expected, node.Find("Layer").GetComponent<TMP_Text>().text);
                if (layer == 2)
                    Assert.AreEqual(range == 2, node.Find("State").GetComponent<TMP_Text>().text == "预计遭遇");
            }
        }

        [UnityTest]
        public IEnumerator LeaveCamp_JungleFourthLayer_ShowsUnlockOnMapOnce()
        {
            RunSession.StartNewGame(71);
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(71)));
            RunSession.SetWealthForTest(GameStartParameters.MaxWealth);
            RunSession.SetReputationForTest(GameStartParameters.MaxReputation);
            RunSession.SetMaterialsForTest(GameStartParameters.MaxBuildingMaterials);
            int camp = Enumerable.Range(9, 3).First(i => RegionMap.Nodes[i].Type == NodeType.Camp);
            for (int i = camp - 9; i < camp; i += 3)
                Assert.IsTrue(RegionMap.TryMoveTo(i, out _));
            RunSession.TryMoveToNode(camp);
            RunSession.Reset();
            FormationTests.Click("Button_继续游戏");
            yield return null;
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
            Assert.AreEqual(1, RunSession.RelicSlots);
            RunSession.UseCampAction(CampAction.Sharpen);
            var leave = GameObject.Find("CampDynamic_Facility_离开营地");
            leave.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            var resources = GameObject.Find("HeaderPanel/Resources").GetComponent<TMP_Text>();
            StringAssert.Contains("已解锁第 2 个遗物槽", resources.text);
            StringAssert.Contains("已打磨", resources.text);
            Assert.IsFalse(resources.isTextOverflowing);
            Assert.IsFalse(resources.isTextTruncated);
            Assert.AreEqual(2, RunSession.RelicSlots);
            FormationTests.Click("HeaderPanel/RelicsButton");
            yield return null;
            Assert.AreEqual("空槽", GameObject.Find("Slots/Slot2/Name").GetComponent<TMP_Text>().text);
            FormationTests.Click("Panel/Close");
            yield return null;
            RunSession.Reset();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
            FormationTests.Click("Button_继续游戏");
            yield return null;
            resources = GameObject.Find("HeaderPanel/Resources").GetComponent<TMP_Text>();
            StringAssert.DoesNotContain("已解锁", resources.text);
            Assert.AreEqual(2, RunSession.RelicSlots);
        }

        [UnityTest]
        public IEnumerator Continue_JungleFifthLayer_HighlightsPathAndSubmitsBoss()
        {
            RunSession.StartNewGame(71);
            RunSession.MarkGrasslandBossDefeated();
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(71)));
            for (int row = 1; row <= 5; row++)
                Assert.IsTrue(RegionMap.TryMoveTo(RegionMap.ReachableNext().First(), out _));
            RunSession.SetRiskForTest(10);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            FormationTests.Click("Button_继续游戏");
            yield return null;
            yield return null;
            var page = UnityEngine.Object.FindObjectOfType<MapPageView>();
            var progress = page.transform.Find("HeaderPanel/Progress").GetComponent<TMP_Text>();
            StringAssert.Contains("5/6 层 · 剩余 1 层", progress.text);
            Assert.IsFalse(progress.isTextOverflowing);
            var risk = page.transform.Find("HeaderPanel/Risk").GetComponent<TMP_Text>();
            StringAssert.Contains("10/12", risk.text);
            StringAssert.Contains("首领", risk.text);
            Assert.IsFalse(risk.isTextOverflowing, risk.text);
            Assert.IsFalse(risk.isTextTruncated, risk.text);
            var nodes = page.transform.Find("RoutePanel/NodeLayer");
            var lines = page.transform.Find("RoutePanel/ConnectionLayer");
            for (int i = 0; i < RegionMap.Path.Count; i++)
            {
                int index = RegionMap.Path[i];
                var state = nodes.Find("MapNode_" + index + "/State").GetComponent<TMP_Text>();
                Assert.AreEqual(i == 4 ? "当前位置" : "已经过", state.text);
                string from = i == 0 ? "Start" : RegionMap.Path[i - 1].ToString();
                var line = (RectTransform)lines.Find("MapRoute_" + from + "_" + index);
                Assert.Greater(line.rect.height, 4f);
            }
            var boss = page.PreferredButton;
            Assert.AreEqual("MapNode_15", boss.name);
            Assert.AreEqual(boss.gameObject, EventSystem.current.currentSelectedGameObject);
            boss.OnSubmit(new BaseEventData(EventSystem.current));
            Assert.AreEqual(5, RegionMap.CurrentLayer);
            boss.OnSubmit(new BaseEventData(EventSystem.current));
            Assert.AreEqual(6, RegionMap.CurrentLayer);
            Assert.AreEqual(0, RegionMap.RemainingLayers);
            Assert.AreEqual("EN10", CombatManager.EnemyTeam.Single().Id);
            Assert.AreEqual(5, RunSession.Risk);
            Assert.IsFalse(RunSession.AmbushPending);
        }
    }
}

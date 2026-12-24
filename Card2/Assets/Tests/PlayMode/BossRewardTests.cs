using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OneJourney.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OneJourney.Tests.PlayMode
{
    public class BossRewardTests
    {
        private string _directory;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            CampaignSaveService.SetStorageDirectoryForTests(_directory);
            TutorialProgressService.SetStorageKeyForTests("BossRewardTests." + Guid.NewGuid());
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
        public IEnumerator BattleHand_BonusDrawAtLimit_ShowsCapAndClearsWarningAfterPlay()
        {
            RunSession.StartNewGame(24680);
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Combat));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            FormationTests.Click("TopBar/FormationButton");
            yield return null;
            Assert.IsNull(GameObject.Find("Panel/Apply"));
            FormationTests.Click("Panel/Cancel");
            var label = GameObject.Find("DrawCount").GetComponent<TMP_Text>();
            StringAssert.Contains("手牌 4/7", label.text);
            StringAssert.Contains("上限 7 张", label.text);

            CombatManager.PendingBonusDraw = 3;
            Click("EndTurnBtn");
            yield return null;
            Canvas.ForceUpdateCanvases();
            StringAssert.Contains("手牌 7/7", label.text);
            StringAssert.Contains("手牌已满", label.text);
            Assert.IsFalse(label.isTextOverflowing);
            var cards = GameObject.Find("HandCards").transform;
            Assert.AreEqual(7, cards.childCount);
            var left = GameObject.Find("DrawPile").GetComponent<RectTransform>();
            var right = GameObject.Find("DiscardPile").GetComponent<RectTransform>();
            var first = (RectTransform)cards.GetChild(0);
            var last = (RectTransform)cards.GetChild(6);
            Assert.Greater(first.TransformPoint(first.rect.min).x, left.TransformPoint(left.rect.max).x);
            Assert.Less(last.TransformPoint(last.rect.max).x, right.TransformPoint(right.rect.min).x);

            CombatManager.Deck.Hand[0] = "C18";
            UnityEngine.Object.FindObjectOfType<BattleView>().Refresh();
            yield return null;
            Click("HC_C18");
            yield return null;
            StringAssert.Contains("手牌 6/7", label.text);
            StringAssert.Contains("少抽 1 张", label.text);
            Assert.IsFalse(label.isTextOverflowing);
            Click("EndTurnBtn");
            yield return null;
            StringAssert.Contains("手牌 4/7", label.text);
            StringAssert.DoesNotContain("少抽", label.text);
        }

        [UnityTest]
        public IEnumerator Continue_PlainsEliteReward_CollectsRelicWithoutUnlockingManagement()
        {
            RunSession.StartNewGame(24680);
            yield return WinEliteFromCheckpoint();
            Assert.IsNull(GameObject.Find("HeaderPanel/RelicsButton"));
            var hint = GameObject.Find("RelicSection/Hint").GetComponent<TMP_Text>();
            StringAssert.Contains("击败草原首领", hint.text);
            Assert.IsFalse(hint.isTextOverflowing);
            Options("RewardRelic_")[0].onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, RunSession.Relics.Count);
            Assert.IsEmpty(RunSession.EquippedRelics);
            Assert.IsFalse(RunSession.RelicManagementUnlocked);
        }

        [UnityTest]
        public IEnumerator Continue_JungleEliteVictory_EquipsRewardInSecondSlotAndKeepsThirdLocked()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R03");
            Assert.IsTrue(RegionMap.Generate(ContentRegion.Jungle, new GameRandom(24680)));
            yield return WinEliteFromCheckpoint();
            Assert.AreEqual(2, RunSession.RelicSlots);
            var summary = GameObject.Find("HeaderPanel/ResourceSummary").GetComponent<TMP_Text>();
            StringAssert.Contains("已解锁第 2 个遗物槽", summary.text);
            Assert.IsFalse(summary.isTextOverflowing);
            Options("RewardRelic_")[0].onClick.Invoke();
            yield return null;
            yield return null;
            FormationTests.Click("HeaderPanel/RelicsButton");
            yield return null;
            Assert.AreEqual(2, RunSession.EquippedRelics.Count);
            Assert.AreEqual("R03", RunSession.EquippedRelics[0]);
            StringAssert.Contains("2/2", GameObject.Find("Panel/EquippedTitle").GetComponent<TMP_Text>().text);
            string name = RelicCatalog.Find(RunSession.EquippedRelics[1]).DisplayName;
            Assert.AreEqual(name, GameObject.Find("Slots/Slot2/Name").GetComponent<TMP_Text>().text);
            var slots = GameObject.Find("Panel/Slots").transform;
            Assert.IsFalse(slots.Find("Slot2/Lock").gameObject.activeInHierarchy);
            Assert.IsTrue(slots.Find("Slot2").GetComponent<Button>().interactable);
            Assert.IsTrue(slots.Find("Slot3/Lock").gameObject.activeInHierarchy);
            Assert.IsFalse(slots.Find("Slot3").GetComponent<Button>().interactable);
            FormationTests.Click("Panel/Close");
        }

        private static IEnumerator WinEliteFromCheckpoint()
        {
            int first = RegionMap.ReachableNext().Find(i => RegionMap.Nodes[i].NextIndexes.Exists(
                second => RegionMap.Nodes[second].NextIndexes.Exists(next => RegionMap.Nodes[next].Type == NodeType.Elite)));
            Assert.GreaterOrEqual(first, 0);
            RunSession.TryMoveToNode(first);
            int secondIndex = RegionMap.ReachableNext().Find(i =>
                RegionMap.Nodes[i].NextIndexes.Exists(next => RegionMap.Nodes[next].Type == NodeType.Elite));
            RunSession.TryMoveToNode(secondIndex);
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Elite));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            var elite = CombatManager.EnemyTeam[0];
            elite.TakeDamage(elite.CurrentHp - 1);
            CombatManager.Deck.Hand[0] = "C01";
            UnityEngine.Object.FindObjectOfType<BattleView>().Refresh();
            yield return null;
            Click("HC_C01");
            yield return null;
            Click("Unit_" + elite.DisplayName);
            yield return null;
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
        }

        [UnityTest]
        public IEnumerator Continue_FirstPlainsBossVictory_ShowsRewardsThenJungleMap()
        {
            // 固定种子建立首领入口检查点，走继续游戏和真实出牌回调。
            RunSession.StartNewGame(1746728912);
            for (int layer = 1; layer <= RegionMap.LayerCount; layer++)
                RunSession.TryMoveToNode(RegionMap.ReachableNext().First());

            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Assert.AreEqual(6, RegionMap.CurrentLayer);
            Assert.AreEqual("EN05", CombatManager.EnemyTeam[0].Id);
            Assert.IsNull(GameObject.Find("TopBar/RelicsButton"));
            Assert.AreEqual(0, RunSession.RelicSlots);
            FormationTests.Click("TopBar/DeckButton");
            yield return null;
            Assert.IsNull(GameObject.Find("DeckPanel/RelicTab"));
            FormationTests.Click("DeckPanel/Close");
            var boss = CombatManager.EnemyTeam[0];
            boss.TakeDamage(boss.CurrentHp - 1);
            CombatManager.Deck.Hand[0] = "C01";
            UnityEngine.Object.FindObjectOfType<BattleView>().Refresh();
            yield return null;
            Click("HC_C01");
            yield return null;
            Click("Unit_" + boss.DisplayName);
            yield return null;
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
            Assert.AreEqual(1, RunSession.RelicSlots);
            StringAssert.Contains("已解锁遗物管理和第 1 槽", GameObject.Find("HeaderPanel/ResourceSummary").GetComponent<TMP_Text>().text);
            Assert.IsNotNull(GameObject.Find("HeaderPanel/RelicsButton"));
            FormationTests.Click("HeaderPanel/FormationButton");
            yield return null;
            Assert.IsNull(GameObject.Find("Panel/Apply"));
            FormationTests.Click("Panel/Cancel");
            Assert.AreEqual(6, RewardResolver.PendingOptions.Count);
            Assert.IsNull(GameObject.Find("ContinueBtn"), "奖励未处理时不能提前继续");
            Assert.AreEqual(3, Options("RewardCard_").Length);
            Assert.AreEqual(3, Options("RewardRelic_").Length);

            // 提前请求返回地图时，奖励必须仍可领取。
            UnityEngine.Object.FindObjectOfType<GameUi>().ReturnToMap();
            yield return null;
            Assert.AreEqual(GameState.Reward, RunSession.CurrentState);
            Assert.AreEqual(3, Options("RewardCard_").Length);
            Assert.AreEqual(3, Options("RewardRelic_").Length);
            int previousCount = RunSession.CampaignDeck.Count;
            FormationTests.Click("HeaderPanel/DeckButton");
            yield return null;
            Assert.AreEqual(6, RewardResolver.PendingOptions.Count);
            Assert.IsNotNull(GameObject.Find("DeckPanel/RelicTab"));
            FormationTests.Click("DeckPanel/Close");
            Options("RewardCard_")[0].onClick.Invoke();
            yield return null;
            yield return null;
            Assert.IsNull(GameObject.Find("ContinueBtn"));
            FormationTests.Click("HeaderPanel/DeckButton");
            yield return null;
            StringAssert.Contains("持有  " + (previousCount + 1) + "/", GameObject.Find("DeckPanel/Summary").GetComponent<TMP_Text>().text);
            FormationTests.Click("DeckPanel/Close");
            Options("RewardRelic_")[0].onClick.Invoke();
            yield return null;
            yield return null;
            FormationTests.Click("HeaderPanel/RelicsButton");
            yield return null;
            Assert.AreEqual(1, RunSession.EquippedRelics.Count);
            StringAssert.Contains("1/1", GameObject.Find("Panel/EquippedTitle").GetComponent<TMP_Text>().text);
            StringAssert.Contains("1/8", GameObject.Find("Panel/Summary").GetComponent<TMP_Text>().text);
            FormationTests.Click("Panel/Close");
            Click("ContinueBtn");
            yield return null;
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.AreEqual(ContentRegion.Jungle, RegionMap.Region);
            Assert.IsNotNull(GameObject.Find("HeaderPanel/RelicsButton"));
            Assert.IsFalse(RewardResolver.HasPendingRewards);
            Assert.IsNotNull(UnityEngine.Object.FindObjectOfType<MapPageView>().PreferredButton);
        }

        private static Button[] Options(string prefix)
        {
            return UnityEngine.Object.FindObjectsOfType<Button>()
                .Where(button => button.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        }

        private static void Click(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name);
            var button = go.GetComponent<Button>();
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.IsInteractable(), name);
            button.onClick.Invoke();
        }
    }
}

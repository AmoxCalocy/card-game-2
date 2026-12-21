using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OneJourney.Core;
using TMPro;
using UnityEngine;
using static OneJourney.Tests.PlayMode.FormationTests;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OneJourney.Tests.PlayMode
{
    public class InventoryTests
    {
        private string _directory;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            CampaignSaveService.SetStorageDirectoryForTests(_directory);
            TutorialProgressService.SetStorageKeyForTests("InventoryTests." + Guid.NewGuid());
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

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator OpenRelics_MissingEditorReference_RestoresOverlayAndShowsSavedRelics()
        {
            RunSession.StartNewGame(24680);
            RunSession.AddRelic("R04");
            RunSession.AddRelic("R06");
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;

            // 编辑器在导入面板前已经打开场景，内存中的字段可能仍为空。
            var ui = UnityEngine.Object.FindObjectOfType<GameUi>();
            using (var serialized = new UnityEditor.SerializedObject(ui))
            {
                var prefab = serialized.FindProperty("_inventoryPrefab");
                Assert.IsNotNull(prefab.objectReferenceValue, "场景文件必须包含正式构建需要的预制体引用");
                prefab.objectReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            Click("RelicsButton");
            yield return null;
            StringAssert.Contains("持有 2 件", Label("Summary"));
            Assert.AreEqual("医师药箱", Label("Items/Item1/Name"));
            Assert.AreEqual("狼牙坠饰", Label("Items/Item2/Name"));
            Assert.IsEmpty(Label("Empty"));
            Click("Panel/Close");
            Click("DeckButton");
            yield return null;
            StringAssert.Contains("剑击", Label("Items/Item1/Name"));
            Click("Panel/Close");
        }
#endif

        [UnityTest]
        public IEnumerator OpenDeck_FullDeck_FiltersAndPagesWithoutChangingDrawOrder()
        {
            RunSession.StartNewGame(24680);
            foreach (var card in CardCatalog.All)
            {
                if (!RunSession.CampaignDeck.Cards.Contains(card.Id)) RunSession.CampaignDeck.AddCard(card.Id);
            }
            RunSession.CampaignDeck.UpgradeCard("C01");
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Canvas.ForceUpdateCanvases();
            var header = UnityEngine.Object.FindObjectOfType<MapPageView>().transform.Find("HeaderPanel");
            foreach (var label in header.GetComponentsInChildren<TMP_Text>())
                Assert.IsFalse(label.isTextOverflowing, label.text);
            var original = RunSession.CampaignDeck.Cards.ToArray();
            var saved = File.ReadAllText(CampaignSaveService.PrimaryPath);
            Click("RelicsButton");
            yield return null;
            StringAssert.Contains("尚未获得遗物", Label("Empty"));
            Click("Panel/Close");
            Click("DeckButton");
            yield return null;
            StringAssert.Contains("30 / 30", Label("Summary"));
            Assert.AreEqual("剑击 ×4", Label("Items/Item1/Name"));
            StringAssert.Contains("已升级", Label("Items/Item1/Status"));
            Assert.AreEqual("1 / 4", Label("Page"));
            for (int i = 1; i <= 4; i++)
            {
                CheckText();
                if (i < 4) Click("Panel/Next");
                yield return null;
            }
            Assert.IsFalse(GameObject.Find("Panel/Next").GetComponent<Button>().IsInteractable());
            Click("Panel/Prev");
            Click("Filters/Filter1");
            yield return null;
            Assert.AreEqual("1 / 1", Label("Page"));
            StringAssert.Contains("攻击", Label("Items/Item2/Status"));
            Click("Panel/Sort");
            int min = CardCatalog.All.Where(c => c.RoleName == "攻击").Min(c => c.Cost);
            Assert.AreEqual(min.ToString(), Label("Items/Item1/Value"));
            Click("Panel/RelicTab");
            yield return null;
            StringAssert.Contains("尚未获得遗物", Label("Empty"));
            Click("Panel/Close");
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            CollectionAssert.AreEqual(original, RunSession.CampaignDeck.Cards);
            Assert.AreEqual(saved, File.ReadAllText(CampaignSaveService.PrimaryPath));
        }

        [UnityTest]
        public IEnumerator OpenRelics_Camp_UsesExistingClinicAndUpgradeOnce()
        {
            RunSession.StartNewGame(24680);
            foreach (var relic in RelicCatalog.All) RunSession.AddRelic(relic.Id);
            RunSession.SetPlayerFatigueForTest(1);
            RunSession.SetBossDefeatedForTest(true);
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, new[] { "R02", "R04" }, out var issue), issue);
            RunSession.SetMaterialsForTest(8);
            RunSession.SetWealthForTest(60);
            RunSession.SetReputationForTest(10);
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Camp));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("DeckButton");
            yield return null;
            Click("Panel/Close");
            RunSession.TryBuildBuilding("B03");
            Assert.IsTrue(RunSession.FreeUpgradePending);
            Click("RelicsButton");
            yield return null;
            StringAssert.Contains("8 件", Label("Summary"));
            Assert.AreEqual("本区域已触发", Label("Items/Item2/Status"));
            Assert.AreEqual("本区域可用", Label("Items/Item4/Status"));
            CheckText();
            Click("Filters/Filter2");
            Assert.AreEqual("琥珀护符", Label("Items/Item1/Name"));
            Click("Filters/Filter0");
            Click("Panel/Service");
            yield return null;
            var player = GameObject.Find("CampDynamic_Team_PLAYER").GetComponent<CampTeamCardView>();
            player.PrimaryActionButton.onClick.Invoke();
            yield return null;
            Assert.AreEqual(0, RunSession.PlayerFatigue);
            Assert.IsFalse(RunSession.RelicClinicAvailable);
            Click("RelicsButton");
            yield return null;
            Assert.AreEqual("本区域已使用", Label("Items/Item4/Status"));
            Assert.IsFalse(View.transform.Find("Panel/Service").gameObject.activeInHierarchy);
            Click("Panel/DeckTab");
            yield return null;
            Click("Panel/Service");
            yield return null;
            Click("CampDynamic_Facility_升级 剑击");
            yield return null;
            Click("ConfirmButton");
            yield return null;
            Assert.IsTrue(RunSession.CampaignDeck.UpgradedCards.Contains("C01"));
            Assert.IsFalse(RunSession.FreeUpgradePending);
            Assert.AreEqual(CampAction.None, RunSession.UsedCampAction);
            Click("DeckButton");
            yield return null;
            Assert.IsTrue(View.transform.Find("Panel/Service").gameObject.activeInHierarchy);
            StringAssert.Contains("15 财富", Label("Service/Text"));
            StringAssert.Contains("已升级", Label("Items/Item1/Status"));
            Click("Panel/Close");
        }

        [UnityTest]
        public IEnumerator OpenInventory_Event_PreservesChoice()
        {
            RunSession.StartNewGame(24680);
            RunSession.AddRelic("R06");
            int index = RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Event);
            RegionMap.Nodes[index].EventPoolIds = new[] { "E02" };
            RunSession.TryMoveToNode(index);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            var evt = RunSession.CurrentEvent;
            Click("DeckButton");
            yield return null;
            Click("Panel/Close");
            Click("RelicsButton");
            yield return null;
            Click("Panel/Close");
            Assert.AreSame(evt, RunSession.CurrentEvent);
        }

        [UnityTest]
        public IEnumerator OpenInventory_Combat_ShowsHandCountAndRelicTrigger()
        {
            RunSession.StartNewGame(24680);
            RunSession.AddRelic("R06");
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Combat));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            var hand = CombatManager.Deck.Hand.ToArray();
            Click("TopBar/DeckButton");
            yield return null;
            Assert.IsFalse(View.transform.Find("Panel/Items/Item1/Remove").gameObject.activeInHierarchy);
            Assert.IsFalse(View.transform.Find("Panel/Apply").gameObject.activeInHierarchy);
            StringAssert.Contains("手牌 4/7", Label("Hint"));
            Assert.IsFalse(View.transform.Find("Panel/Service").gameObject.activeInHierarchy);
            CheckText();
            Click("Panel/Close");
            CollectionAssert.AreEqual(hand, CombatManager.Deck.Hand);
            CombatResolver.ApplyDamage(CombatManager.EnemyTeam[0], 1);
            Click("TopBar/RelicsButton");
            yield return null;
            Assert.AreEqual("本场已触发", Label("Items/Item1/Status"));
            Click("Panel/Close");
        }

        [UnityTest]
        public IEnumerator ApplyLoadout_Map_CancelOrSaveBothTabs()
        {
            RunSession.StartNewGame(24680);
            RunSession.CampaignDeck.AddCard("C02");
            RunSession.AddRelic("R03");
            RunSession.AddRelic("R04");
            RunSession.AddRelic("R06");
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out var issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("DeckButton");
            yield return null;
            Click("Items/Item1/Remove");
            yield return null;
            Click("Panel/Close");
            yield return null;
            Assert.AreEqual(11, RunSession.CampaignDeck.Active.Count);
            Click("DeckButton");
            yield return null;
            Click("Items/Item1/Remove");
            yield return null;
            Click("Panel/Scope");
            yield return null;
            Click("Panel/Scope");
            yield return null;
            StringAssert.Contains("剑击", Label("Items/Item1/Name"));
            CheckText();
            Click("Panel/RelicTab");
            yield return null;
            StringAssert.Contains("琥珀护符", Label("Slot1/Text"));
            StringAssert.Contains("未解锁", Label("Slot3/Text"));
            Click("Panel/Slot1");
            yield return null;
            Click("Items/Item3/Add");
            yield return null;
            CheckText();
            Click("Panel/Apply");
            yield return null;
            Assert.IsNull(View);
            Assert.AreEqual(10, RunSession.CampaignDeck.Active.Count);
            CollectionAssert.AreEqual(new[] { "R04", "R06" }, RunSession.EquippedRelics);
        }

        [UnityTest]
        public IEnumerator DeleteCard_Camp_ConfirmOnceChargesOnlyOnce()
        {
            RunSession.StartNewGame(24680);
            RunSession.CampaignDeck.AddCard("C02");
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Camp));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("DeckButton");
            yield return null;
            Click("Panel/Delete");
            yield return null;
            CheckText();
            Click("Items/Item1/Add");
            yield return null;
            Click("CancelButton");
            yield return null;
            Assert.AreEqual(30, RunSession.Wealth);
            Click("Items/Item1/Add");
            yield return null;
            Click("ConfirmButton");
            yield return null;
            Assert.AreEqual(20, RunSession.Wealth);
            Assert.AreEqual(3, RunSession.CampaignDeck.Cards.Count(id => id == "C01"));
            Assert.AreEqual(CampAction.None, RunSession.UsedCampAction);
        }

        private static InventoryView View => UnityEngine.Object.FindObjectOfType<InventoryView>();

        private static string Label(string path)
        {
            return View.transform.Find("Panel/" + path).GetComponent<TMP_Text>().text;
        }

        private static void CheckText()
        {
            Canvas.ForceUpdateCanvases();
            foreach (var label in View.GetComponentsInChildren<TMP_Text>())
                Assert.IsFalse(label.isTextOverflowing, label.text);
        }
    }
}

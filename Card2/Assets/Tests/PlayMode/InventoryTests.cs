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
using UnityEngine.EventSystems;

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

        [UnityTest]
        public IEnumerator OpenDeck_BeforePlainsBoss_HidesRelicsEvenWithCollectedItems()
        {
            RunSession.StartNewGame(24680);
            RunSession.AddRelic("R04");
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Assert.IsNull(GameObject.Find("RelicsButton"));
            var buttons = UnityEngine.Object.FindObjectsOfType<Button>(true).Where(b => b.name == "RelicsButton").ToArray();
            Assert.GreaterOrEqual(buttons.Length, 3);
            foreach (var button in buttons) Assert.IsFalse(button.gameObject.activeSelf, button.transform.parent.name);
            Click("DeckButton");
            yield return null;
            var tab = Deck.Find("RelicTab").gameObject;
            Assert.IsFalse(tab.activeSelf);
            tab.GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(Deck.gameObject.activeInHierarchy);
            Assert.IsFalse(View.transform.Find("Panel").gameObject.activeInHierarchy);
            Click("DeckPanel/Close");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator OpenRelics_MissingEditorReference_RestoresOverlayAndShowsSavedRelics()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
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
            StringAssert.Contains("2/8", Label("Summary"));
            Assert.AreEqual("医师药箱", Label("Slots/Slot1/Name"));
            Assert.AreEqual("狼牙坠饰", Label("Items/Item1/Name"));
            Assert.AreEqual("已装备  1/1", Label("EquippedTitle"));
            Click("Panel/Close");
            Click("DeckButton");
            yield return null;
            Assert.AreEqual("剑击", DeckLabel("Active/Grid/Card1/Face/Name"));
            Click("DeckPanel/Close");
        }
#endif

        [UnityTest]
        public IEnumerator OpenDeck_FullDeck_FiltersAndSortsEachColumnWithoutChangingDrawOrder()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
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
            Assert.IsFalse(View.transform.Find("Panel/Detail/Replace").gameObject.activeInHierarchy);
            Assert.IsFalse(View.transform.Find("Panel/Detail/Remove").gameObject.activeInHierarchy);
            Click("Panel/Close");
            Click("DeckButton");
            yield return null;
            StringAssert.Contains("30/30", DeckLabel("Summary"));
            Assert.AreEqual("剑击+", DeckLabel("Active/Grid/Card1/Face/Name"));
            Assert.AreEqual("剑击+", DeckLabel("Active/Grid/Card4/Face/Name"));
            StringAssert.Contains("已升级", DeckLabel("Detail/Face/Status"));
            StringAssert.Contains("出战 4", DeckLabel("Detail/Count"));
            CheckText();
            string spare = DeckLabel("Reserve/Grid/Card1/Face/Name");
            Click("DeckPanel/Active/Sort");
            yield return null;
            Click("Options/Option4");
            yield return null;
            Assert.AreEqual("攻击", DeckLabel("Active/Sort/Text"));
            Assert.AreEqual(spare, DeckLabel("Reserve/Grid/Card1/Face/Name"));
            Assert.IsFalse(Deck.Find("Active/Grid/Card15").gameObject.activeInHierarchy);
            Click("DeckPanel/Active/Sort");
            yield return null;
            Click("Options/Option2");
            yield return null;
            Assert.AreEqual("0", DeckLabel("Active/Grid/Card1/Face/Cost"));
            Click("DeckPanel/RelicTab");
            yield return null;
            StringAssert.Contains("尚未获得遗物", Label("Empty"));
            Click("Panel/Close");
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            CollectionAssert.AreEqual(original, RunSession.CampaignDeck.Cards);
            Assert.AreEqual(saved, File.ReadAllText(CampaignSaveService.PrimaryPath));
        }

        [UnityTest]
        public IEnumerator Exchange_FullColumns_DragAndButtonSaveOneCopyWithoutChangingOwnership()
        {
            RunSession.StartNewGame(24680);
            foreach (var card in CardCatalog.All)
                if (!RunSession.CampaignDeck.Cards.Contains(card.Id)) RunSession.CampaignDeck.AddCard(card.Id);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            var original = RunSession.CampaignDeck.CloneCardList();
            var owned = RunSession.CampaignDeck.Cards.ToArray();
            Click("DeckButton");
            yield return null;
            Assert.IsFalse(Deck.Find("Detail/Delete").gameObject.activeInHierarchy);
            string incoming = DeckLabel("Reserve/Grid/Card1/Face/Name");
            Drag("Active/Grid/Card2", "Reserve/Grid/Card1");
            yield return null;
            StringAssert.Contains("出战 3", DeckLabel("Detail/Count"));
            StringAssert.Contains("备用 1", DeckLabel("Detail/Count"));
            CollectionAssert.AreEqual(original, RunSession.CampaignDeck.Active);
            Click("DeckPanel/Cancel");
            Click("DeckButton");
            yield return null;
            Click("Active/Grid/Card2");
            Click("Detail/Exchange");
            Click("Reserve/Grid/Card1");
            yield return null;
            StringAssert.Contains("出战 3", DeckLabel("Detail/Count"));
            Click("DeckPanel/Apply");
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(owned, RunSession.CampaignDeck.Cards);
            Assert.AreEqual(incoming, CardCatalog.Find(RunSession.CampaignDeck.Active[1]).DisplayName);
            Assert.AreEqual(JourneyRules.Current.ActiveLimit, RunSession.CampaignDeck.Active.Count);
            Assert.AreEqual(JourneyRules.Current.ReserveLimit, RunSession.CampaignDeck.ReserveCount);
        }

        private static void Drag(string from, string to, Transform parent = null)
        {
            parent = parent ?? Deck;
            var source = parent.Find(from).gameObject;
            var target = (RectTransform)parent.Find(to);
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center))
            };
            ExecuteEvents.Execute(source, pointer, ExecuteEvents.beginDragHandler);
            ExecuteEvents.Execute(source, pointer, ExecuteEvents.dragHandler);
            Canvas.ForceUpdateCanvases();
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            pointer.pointerCurrentRaycast = hits.First();
            ExecuteEvents.Execute(source, pointer, ExecuteEvents.endDragHandler);
        }

        [UnityTest]
        public IEnumerator OpenRelics_Camp_UsesExistingClinicAndUpgradeOnce()
        {
            RunSession.StartNewGame(24680);
            foreach (var relic in RelicCatalog.All) RunSession.AddRelic(relic.Id);
            RunSession.SetPlayerFatigueForTest(1);
            RunSession.SetBossDefeatedForTest(true);
            Assert.IsTrue(RunSession.TryApplyLoadout(RunSession.CampaignDeck.Active, new[] { "R04" }, out var issue), issue);
            RunSession.SetMaterialsForTest(8);
            RunSession.SetWealthForTest(60);
            RunSession.SetReputationForTest(10);
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Camp));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("DeckButton");
            yield return null;
            Click("DeckPanel/Close");
            RunSession.TryBuildBuilding("B03");
            Assert.IsTrue(RunSession.FreeUpgradePending);
            Click("RelicsButton");
            yield return null;
            StringAssert.Contains("8/8", Label("Summary"));
            Assert.AreEqual("医师药箱", Label("Detail/Body/Name"));
            Assert.AreEqual("1 次", Label("Detail/Body/Remaining"));
            Click("Items/Item2");
            Assert.AreEqual("铁锅", Label("Detail/Body/Name"));
            Assert.AreEqual("1 次", Label("Detail/Body/Remaining"));
            CheckText();
            Click("Panel/Filter");
            Click("Panel/Filter");
            Assert.AreEqual("琥珀护符", Label("Items/Item1/Name"));
            Click("Panel/Filter");
            Click("Slots/Slot1");
            Click("Panel/Service");
            yield return null;
            var player = GameObject.Find("CampDynamic_Team_PLAYER").GetComponent<CampTeamCardView>();
            player.PrimaryActionButton.onClick.Invoke();
            yield return null;
            Assert.AreEqual(0, RunSession.PlayerFatigue);
            Assert.IsFalse(RunSession.RelicClinicAvailable);
            Click("RelicsButton");
            yield return null;
            Assert.AreEqual("0 次", Label("Detail/Body/Remaining"));
            Assert.IsFalse(View.transform.Find("Panel/Service").gameObject.activeInHierarchy);
            Click("Detail/Remove");
            yield return null;
            Click("Detail/Replace");
            Assert.AreEqual("0 次", Label("Detail/Body/Remaining"));
            Assert.IsFalse(View.transform.Find("Panel/Service").gameObject.activeInHierarchy);
            Click("Panel/DeckTab");
            yield return null;
            Click("Detail/Service");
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
            Assert.IsTrue(Deck.Find("Detail/Service").gameObject.activeInHierarchy);
            StringAssert.Contains("15 财富", DeckLabel("Detail/Service/Text"));
            StringAssert.Contains("已升级", DeckLabel("Detail/Face/Status"));
            Click("DeckPanel/Close");
        }

        [UnityTest]
        public IEnumerator RelicReplacement_DragAndSelect_ProtectsLockedSlotAndCommitsOnlyOnApply()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
            foreach (var relic in RelicCatalog.All) RunSession.AddRelic(relic.Id);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("RelicsButton");
            yield return null;
            var panel = View.transform.Find("Panel");
            Assert.AreEqual("遗物收藏  7", Label("CollectionTitle"));
            foreach (var slot in new[] { "Slots/Slot2", "Slots/Slot3" })
            {
                Assert.IsFalse(panel.Find(slot).GetComponent<Button>().interactable);
                Drag("Items/Item2", slot, panel);
                Assert.AreEqual("已装备  1/1", Label("EquippedTitle"));
                Assert.AreEqual("旅人罗盘", Label("Slots/Slot1/Name"));
            }
            Drag("Items/Item2", "Slots/Slot1", panel);
            yield return null;
            Assert.AreEqual("琥珀护符", Label("Slots/Slot1/Name"));
            Assert.AreEqual("待确认装备", Label("Detail/Body/State"));
            Click("Panel/Cancel");
            CollectionAssert.AreEqual(new[] { "R01" }, RunSession.EquippedRelics);

            Click("RelicsButton");
            yield return null;
            Click("Slots/Slot1");
            Click("Detail/Replace");
            Click("Items/Item2");
            Assert.AreEqual("琥珀护符", Label("Slots/Slot1/Name"));
            Click("Panel/DeckTab");
            yield return null;
            Click("DeckPanel/RelicTab");
            yield return null;
            Assert.AreEqual("琥珀护符", Label("Slots/Slot1/Name"));
            Click("Panel/Apply");
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out issue), issue);
            CollectionAssert.AreEqual(new[] { "R03" }, RunSession.EquippedRelics);
            Assert.AreEqual(8, RunSession.Relics.Count);
        }

        [UnityTest]
        public IEnumerator Unequip_AllRelics_PagesThroughEightAndAllowsEmptySlot()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
            foreach (var relic in RelicCatalog.All) RunSession.AddRelic(relic.Id);
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("RelicsButton");
            yield return null;
            Click("Detail/Remove");
            yield return null;
            Assert.AreEqual("遗物收藏  8", Label("CollectionTitle"));
            Assert.AreEqual("空槽", Label("Slots/Slot1/Name"));
            Click("Panel/Next");
            yield return null;
            Assert.AreEqual("2/2", Label("Page"));
            Assert.AreEqual("不熄灯", Label("Items/Item2/Name"));
            CheckText();
            Click("Items/Item2");
            Click("Slots/Slot1");
            Assert.AreEqual("不熄灯", Label("Slots/Slot1/Name"));
            Click("Panel/Apply");
            CollectionAssert.AreEqual(new[] { "R08" }, RunSession.EquippedRelics);
        }

        [UnityTest]
        public IEnumerator OpenInventory_Event_PreservesChoice()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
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
            Click("DeckPanel/Close");
            Click("RelicsButton");
            yield return null;
            Click("Panel/Close");
            Assert.AreSame(evt, RunSession.CurrentEvent);
        }

        [UnityTest]
        public IEnumerator OpenInventory_Combat_ShowsHandCountAndRelicTrigger()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
            RunSession.AddRelic("R06");
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Combat));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            var hand = CombatManager.Deck.Hand.ToArray();
            Click("TopBar/DeckButton");
            yield return null;
            Assert.IsFalse(Deck.Find("Detail/Exchange").gameObject.activeInHierarchy);
            Assert.IsFalse(Deck.Find("Apply").gameObject.activeInHierarchy);
            StringAssert.Contains("手牌 4/7", DeckLabel("Hint"));
            Assert.IsFalse(Deck.Find("Detail/Service").gameObject.activeInHierarchy);
            Click("Active/Grid/Card5");
            Assert.AreEqual("格挡", DeckLabel("Detail/Face/Name"));
            CheckText();
            Click("DeckPanel/Close");
            CollectionAssert.AreEqual(hand, CombatManager.Deck.Hand);
            CombatResolver.ApplyDamage(CombatManager.EnemyTeam[0], 1);
            Click("TopBar/RelicsButton");
            yield return null;
            Assert.AreEqual("本场已触发", Label("Detail/Body/Status"));
            Assert.IsFalse(View.transform.Find("Panel/Detail/Remove").gameObject.activeInHierarchy);
            Assert.IsFalse(View.transform.Find("Panel/Detail/Replace").gameObject.activeInHierarchy);
            Assert.IsFalse(View.transform.Find("Panel/Apply").gameObject.activeInHierarchy);
            Click("Panel/Close");
        }

        [UnityTest]
        public IEnumerator ApplyLoadout_Map_CancelOrSaveBothTabs()
        {
            RunSession.StartNewGame(24680);
            RunSession.MarkGrasslandBossDefeated();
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
            Click("DeckPanel/Move");
            yield return null;
            Click("DeckPanel/Cancel");
            yield return null;
            Assert.AreEqual(11, RunSession.CampaignDeck.Active.Count);
            Click("DeckButton");
            yield return null;
            Click("DeckPanel/Move");
            yield return null;
            Assert.AreEqual("剑击", DeckLabel("Reserve/Grid/Card1/Face/Name"));
            CheckText();
            Click("DeckPanel/RelicTab");
            yield return null;
            Assert.AreEqual("琥珀护符", Label("Slots/Slot1/Name"));
            Assert.AreEqual("击败密林第 3 层精英提前解锁，\n或完成密林第 4 层解锁", Label("Slots/Slot2/Name"));
            Assert.AreEqual("暂未开放", Label("Slots/Slot3/Name"));
            Click("Detail/Remove");
            yield return null;
            Click("Items/Item2");
            Click("Detail/Replace");
            yield return null;
            CheckText();
            Click("Panel/Apply");
            yield return null;
            Assert.IsNull(View);
            Assert.AreEqual(10, RunSession.CampaignDeck.Active.Count);
            CollectionAssert.AreEqual(new[] { "R04" }, RunSession.EquippedRelics);
        }

        [UnityTest]
        public IEnumerator MoveCard_MinimumActiveCount_OffersExchangeAndAllowsMovingBack()
        {
            RunSession.StartNewGame(24680);
            RunSession.CampaignDeck.AddCard("C02");
            Assert.IsTrue(RunSession.SaveMapCheckpoint(out string issue), issue);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("DeckButton");
            yield return null;
            Click("DeckPanel/Move");
            yield return null;
            Assert.AreEqual("剑击", DeckLabel("Reserve/Grid/Card1/Face/Name"));
            Click("Active/Grid/Card1");
            Assert.IsTrue(Deck.Find("Move/Swap").gameObject.activeInHierarchy);
            Click("DeckPanel/Move");
            Assert.AreEqual("取消交换", DeckLabel("Detail/Exchange/Text"));
            Click("Reserve/Grid/Card1");
            yield return null;
            Assert.AreEqual("出战牌  10/15", DeckLabel("Active/Title"));
            Assert.AreEqual("备用牌  1/15", DeckLabel("Reserve/Title"));
            Assert.IsFalse(Deck.Find("Move/Swap").gameObject.activeInHierarchy);
            Click("Reserve/Grid/Card1");
            Click("DeckPanel/Move");
            yield return null;
            Assert.AreEqual("暂无备用牌", DeckLabel("Reserve/Empty"));
            Click("DeckPanel/Apply");
            Assert.AreEqual(11, RunSession.CampaignDeck.Active.Count);
            Assert.AreEqual(0, RunSession.CampaignDeck.ReserveCount);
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
            CheckText();
            Click("Detail/Delete");
            yield return null;
            Click("CancelButton");
            yield return null;
            Assert.AreEqual(30, RunSession.Wealth);
            Click("Detail/Delete");
            yield return null;
            Click("ConfirmButton");
            yield return null;
            Assert.AreEqual(20, RunSession.Wealth);
            Assert.AreEqual(3, RunSession.CampaignDeck.Cards.Count(id => id == "C01"));
            Assert.AreEqual(CampAction.None, RunSession.UsedCampAction);
        }

        private static Transform Deck => View.transform.Find("DeckPanel");

        private static string DeckLabel(string path) => Deck.Find(path).GetComponent<TMP_Text>().text;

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

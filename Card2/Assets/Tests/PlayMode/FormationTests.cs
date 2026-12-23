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
using UnityEngine.UI;

namespace OneJourney.Tests.PlayMode
{
    public class FormationTests
    {
        private string _directory;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            CampaignSaveService.SetStorageDirectoryForTests(_directory);
            TutorialProgressService.SetStorageKeyForTests("FormationTests." + Guid.NewGuid());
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

        private static void SavePartyWithAdrianInFront()
        {
            RunSession.StartNewGame(24680);
            Assert.IsTrue(PartnerRoster.Recruit("P01"));
            Assert.IsTrue(RunSession.TryApplyFormation(new[] { "P01", "PLAYER" }, out string issue), issue);
            RunSession.Reset();
        }

        [UnityTest]
        public IEnumerator OpenFormation_MapCancelAndConfirm_OnlyConfirmedOrderPersists()
        {
            SavePartyWithAdrianInFront();
            Click("Button_继续游戏");
            yield return null;
            Click("FormationButton");
            yield return null;
            Assert.AreEqual("旅人", Label("Active/Slot2/Member/Name"));
            Click("Active/Slot2");
            AssertHidden("Detail/Toggle");
            Click("Detail/Swap");
            Click("Active/Slot1");
            Assert.AreEqual("旅人", Label("Active/Slot1/Member/Name"));
            Click("Panel/Cancel");
            CollectionAssert.AreEqual(new[] { "P01", "PLAYER" }, PartnerRoster.FormationIds());
            Click("FormationButton");
            Click("Detail/Swap");
            Click("Active/Slot2");
            Click("Panel/Apply");
            Assert.IsNull(UnityEngine.Object.FindObjectOfType<FormationView>());
            RunSession.Reset();
            Assert.IsTrue(RunSession.TryContinue(out string message), message);
            CollectionAssert.AreEqual(new[] { "PLAYER", "P01" }, PartnerRoster.FormationIds());
            int index = RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Combat);
            RunSession.TryMoveToNode(index);
            Assert.IsTrue(RunSession.StartNodeCombat(RegionMap.Nodes[index]));
            Assert.IsTrue(CombatManager.PlayerTeam[0].IsPlayerCharacter);
        }

        [UnityTest]
        public IEnumerator DragCard_ActiveSlots_ChangesDraftUntilClosed()
        {
            SavePartyWithAdrianInFront();
            Click("Button_继续游戏");
            yield return null;
            Click("FormationButton");
            yield return null;
            var first = GameObject.Find("Active/Slot1");
            var second = GameObject.Find("Active/Slot2");
            var pointer = new PointerEventData(EventSystem.current)
            {
                pressPosition = Center(first),
                position = Center(second),
                button = PointerEventData.InputButton.Left
            };
            ExecuteEvents.Execute(first, pointer, ExecuteEvents.beginDragHandler);
            ExecuteEvents.Execute(first, pointer, ExecuteEvents.dragHandler);
            Assert.Less(Vector2.Distance(Center(first), pointer.position), 1f);
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            pointer.pointerCurrentRaycast = hits.First();
            ExecuteEvents.Execute(first, pointer, ExecuteEvents.endDragHandler);
            Assert.AreEqual("旅人", Label("Active/Slot1/Member/Name"));
            Assert.AreEqual("阿德里安", Label("Detail/Name"));
            Click("Panel/Close");
            CollectionAssert.AreEqual(new[] { "P01", "PLAYER" }, PartnerRoster.FormationIds());
        }

        private static Vector2 Center(GameObject card)
        {
            var rect = (RectTransform)card.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        [UnityTest]
        public IEnumerator ChooseEventOption_NewScout_OpensEditableReserveOnReturnToMap()
        {
            yield return RecruitFirstPartner("E02", "带回", "P03", "诺克斯");
        }

        [UnityTest]
        public IEnumerator ChooseEventOption_HealSentry_OffersAdrianAsFirstReserve()
        {
            yield return RecruitFirstPartner("E04", "救治", "P01", "阿德里安");
        }

        private static IEnumerator RecruitFirstPartner(string eventId, string option, string partnerId, string partnerName)
        {
            RunSession.StartNewGame(24680);
            int index = RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Event);
            RegionMap.Nodes[index].EventPoolIds = new[] { eventId };
            RunSession.TryMoveToNode(index);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Assert.AreEqual(GameState.Event, RunSession.CurrentState);
            Click("FormationButton");
            yield return null;
            AssertHidden("Apply");
            Assert.AreEqual("旅人", Label("Active/Slot1/Member/Name"));
            AssertHidden("Active/Slot2/Member");
            AssertHidden("Reserve/Row1");
            Click("Active/Slot1");
            AssertHidden("Detail/Swap");
            AssertHidden("Detail/Toggle");
            Click("Panel/Cancel");
            Click("EventDynamic_Option_" + option);
            yield return null;
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
            Assert.IsNull(RunSession.NewPartnerId);
            Assert.AreEqual(partnerName, Label("Reserve/Row1/Member/Name"));
            Assert.AreEqual(partnerName, Label("Detail/Name"));
            Assert.IsFalse(PartnerRoster.Find(partnerId).IsInActiveTeam);
            Click("Detail/Toggle");
            yield return null;
            Click("Detail/Swap");
            Click("Active/Slot1");
            Assert.AreEqual("前排", Label("Active/Slot1/Member/Position"));
            Click("Panel/Apply");
            CollectionAssert.AreEqual(new[] { partnerId, "PLAYER" }, PartnerRoster.FormationIds());
            Click("FormationButton");
            yield return null;
            StringAssert.DoesNotContain("已加入", Label("Panel/Notice"));
            Click("Panel/Cancel");
        }

        [UnityTest]
        public IEnumerator OpenFormation_CampFullTeam_RequiresVacancyAndRefreshesRoster()
        {
            RunSession.StartNewGame(24680);
            foreach (var p in PartnerRoster.All) PartnerRoster.Recruit(p.Def.Id);
            PartnerRoster.SetActiveTeam(new[] { "P01", "P02", "P03" });
            RunSession.TryMoveToNode(RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Camp));
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Click("FormationButton");
            yield return null;
            Assert.AreEqual("布蕾", Label("Reserve/Row5/Member/Name"));
            Click("Reserve/Row1");
            Assert.IsFalse(GameObject.Find("Detail/Toggle").GetComponent<Button>().IsInteractable());
            Click("Active/Slot1");
            Click("Detail/Toggle");
            Click("Panel/Next");
            Assert.AreEqual("布蕾", Label("Detail/Name"));
            AssertHidden("Reserve/Row2");
            Click("Panel/Previous");
            Click("Reserve/Row2");
            Click("Detail/Toggle");
            Canvas.ForceUpdateCanvases();
            foreach (var label in UnityEngine.Object.FindObjectOfType<FormationView>().GetComponentsInChildren<TMP_Text>())
                Assert.IsFalse(label.isTextOverflowing, label.text);
            Click("Panel/Apply");
            yield return null;
            Assert.AreEqual(CampAction.None, RunSession.UsedCampAction);
            CollectionAssert.AreEqual(new[] { "PLAYER", "P02", "P03", "P04" }, PartnerRoster.FormationIds());
            Assert.Less(GameObject.Find("CampDynamic_Team_PLAYER").transform.GetSiblingIndex(),
                GameObject.Find("CampDynamic_Team_P01").transform.GetSiblingIndex());
        }

        private static void AssertHidden(string path)
        {
            var view = UnityEngine.Object.FindObjectOfType<FormationView>();
            Assert.IsFalse(view.transform.Find("Panel/" + path).gameObject.activeInHierarchy, path);
        }

        private static string Label(string path)
        {
            return GameObject.Find(path).GetComponent<TMP_Text>().text;
        }

        internal static void Click(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name);
            Assert.IsTrue(go.activeInHierarchy, name);
            var button = go.GetComponent<Button>();
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.IsInteractable(), name);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, name);
            Assert.AreEqual(button, hits[0].gameObject.GetComponentInParent<Button>(), name + " 被 " + hits[0].gameObject.name + " 遮挡");

            button.onClick.Invoke();
        }
    }
}

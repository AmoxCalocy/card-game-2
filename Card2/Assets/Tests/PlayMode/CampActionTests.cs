using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OneJourney.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OneJourney.Tests.PlayMode
{
    public class CampActionTests
    {
        private string _directory;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            CampaignSaveService.SetStorageDirectoryForTests(_directory);
            TutorialProgressService.SetStorageKeyForTests("CampActionTests." + Guid.NewGuid());
            TutorialProgressService.SkipAll();
            RunSession.Reset();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
            RunSession.StartNewGame(24680);
            int index = RegionMap.ReachableNext().First(i => RegionMap.Nodes[i].Type == NodeType.Camp);
            var player = CombatUnit.CreatePlayer(GameStartParameters.PlayerMaxHp, GameStartParameters.PlayerCommandDamage);
            player.TakeTrueDamage(20);
            RunSession.SyncPlayerFromCombat(new[] { player });
            RunSession.SetMaterialsForTest(1);
            RunSession.TryMoveToNode(index);
            RunSession.Reset();
            Click("Button_继续游戏");
            yield return null;
            Assert.AreEqual(GameState.Camp, RunSession.CurrentState);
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
        public IEnumerator Gather_CancelThenConfirm_CanBuildAndLeave()
        {
            Click("CampDynamic_Facility_打磨武器");
            Click("CancelButton");
            Assert.AreEqual(CampAction.None, RunSession.UsedCampAction);
            Assert.IsFalse(RunSession.SharpenPending);
            Click("CampDynamic_Facility_搜集物资");
            Click("ConfirmButton");
            yield return null;
            Assert.AreEqual(16, RunSession.Food);
            Assert.AreEqual(2, RunSession.Materials);
            Assert.IsFalse(ButtonNamed("CampDynamic_Facility_整备装备").IsInteractable());
            Click("CampDynamic_Facility_储粮帐篷");
            Click("ConfirmButton");
            yield return null;
            Assert.AreEqual(19, RunSession.Food);
            Assert.AreEqual(0, RunSession.Materials);
            Click("CampDynamic_Facility_离开营地");
            yield return null;
            Assert.AreEqual(GameState.Map, RunSession.CurrentState);
        }

        [UnityTest]
        public IEnumerator Rest_InjuredTravellerWithoutFatigue_PersistsAfterContinue()
        {
            Click("CampDynamic_Facility_篝火休整");
            yield return null;
            var card = GameObject.Find("CampDynamic_Team_PLAYER").GetComponent<CampTeamCardView>();
            Assert.IsTrue(card.PrimaryActionButton.gameObject.activeInHierarchy);
            card.PrimaryActionButton.onClick.Invoke();
            Click("ConfirmButton");
            yield return null;
            Assert.AreEqual(27, RunSession.PlayerHp);
            UnityEngine.Object.FindObjectOfType<GameUi>().ReturnToMenu();
            Click("Button_继续游戏");
            yield return null;
            Assert.AreEqual(27, RunSession.PlayerHp);
            Assert.AreEqual(CampAction.Rest, RunSession.UsedCampAction);
            Assert.IsFalse(ButtonNamed("CampDynamic_Facility_搜集物资").IsInteractable());
        }

        private static Button ButtonNamed(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name);
            return go.GetComponent<Button>();
        }

        private static void Click(string name)
        {
            var button = ButtonNamed(name);
            Assert.IsTrue(button.IsInteractable(), name);
            button.onClick.Invoke();
        }
    }
}

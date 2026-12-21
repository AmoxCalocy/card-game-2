using NUnit.Framework;
using OneJourney.Core;

namespace OneJourney.Tests.EditMode
{
    public class CampaignDeckTests
    {
        [SetUp]
        public void SetUp()
        {
            RunSession.Reset();
            RunSession.StartNewGame(1);
            ContentRegistry.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            CombatManager.End();
            RewardResolver.Clear();
            RunSession.Reset();
            ContentRegistry.Clear();
        }

        // ---- CampaignDeck ----

        [Test]
        public void Deck_InitializesFromStartingDeck()
        {
            var deck = new CampaignDeck(GameStartParameters.StartingDeck);
            Assert.AreEqual(10, deck.Count);
        }

        [Test]
        public void AddCard_WithinLimit_ReturnsTrue()
        {
            var deck = new CampaignDeck(new[] { "C01", "C09" });
            Assert.IsTrue(deck.AddCard("C17"));
            Assert.AreEqual(3, deck.Count);
        }

        [Test]
        public void AddCard_AtMaxLimit_ReturnsFalse()
        {
            var cards = new string[GameStartParameters.MaxDeckSize];
            for (int i = 0; i < cards.Length; i++) cards[i] = "C01";
            var deck = new CampaignDeck(cards);
            Assert.IsFalse(deck.AddCard("C17"));
        }

        [Test]
        public void RemoveCard_AboveMin_ReturnsTrue()
        {
            var deck = new CampaignDeck(new[] { "C01", "C09", "C17", "C33", "C36", "C02", "C03", "C04", "C05", "C06", "C07" });
            // 11 cards, min is 10, so can remove 1
            Assert.IsTrue(deck.RemoveCard("C01"));
            Assert.AreEqual(10, deck.Count);
        }

        [Test]
        public void RemoveCard_AtMinLimit_ReturnsFalse()
        {
            var cards = new string[GameStartParameters.MinDeckSize];
            for (int i = 0; i < cards.Length; i++) cards[i] = "C01";
            var deck = new CampaignDeck(cards);
            Assert.IsFalse(deck.RemoveCard("C01"));
        }

        [Test]
        public void CloneCardList_IsIndependent()
        {
            var deck = new CampaignDeck(new[] { "C01", "C09" });
            var clone = deck.CloneCardList();
            clone.Add("C17");
            Assert.AreEqual(2, deck.Count);
            Assert.AreEqual(3, clone.Count);
        }

        [Test]
        public void ClaimCard_FullDeck_LeavesPendingChoicesAndCardsUntouched()
        {
            var deck = RunSession.CampaignDeck;
            Assert.IsFalse(deck.AddCard("C01"));
            for (int i = 0; i < 3; i++) Assert.IsTrue(deck.AddCard("C02"));
            Assert.IsFalse(deck.AddCard("C02"));
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Normal, "草原");
            foreach (var option in RewardResolver.PendingOptions)
                Assert.IsNull(deck.AddBlockReason(option.CardId));
            foreach (var card in CardCatalog.All) deck.AddCard(card.Id);
            Assert.IsNull(RewardResolver.ClaimCard(0));
            Assert.AreEqual(30, deck.Count);
            Assert.AreEqual(3, RewardResolver.PendingOptions.Count);
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Elite, "草原");
            Assert.AreEqual(2, RewardResolver.PendingOptions.Count);
            foreach (var option in RewardResolver.PendingOptions) Assert.IsNotEmpty(option.RelicId);
        }

        [Test]
        public void RemoveCard_MinimumActive_PromotesFirstReserve()
        {
            var deck = RunSession.CampaignDeck;
            deck.AddCard("C02");
            Assert.IsTrue(RunSession.TryApplyLoadout(GameStartParameters.StartingDeck, new string[0], out _));
            Assert.IsTrue(deck.RemoveCard("C01"));
            Assert.AreEqual(10, deck.Active.Count);
            Assert.AreEqual("C02", deck.Active[9]);
        }

        [Test]
        public void UpgradeCard_AllDefinitions_ChangesEffectWithoutEditingCatalog()
        {
            Assert.AreEqual(40, JourneyRules.Current.Upgrades.Length);
            foreach (var card in CardCatalog.All)
            {
                var upgrade = CardCatalog.Upgraded(card.Id);
                Assert.AreNotSame(card, upgrade);
                Assert.AreNotEqual(card.EffectText, upgrade.EffectText);
                CollectionAssert.AreNotEqual(card.Effects, upgrade.Effects, card.Id);
                Assert.AreEqual(card.Cost, upgrade.Cost);
                Assert.AreSame(card, CardCatalog.ForCampaign(card.Id));
            }
        }

        [Test]
        public void PlayCard_UpgradedAttackDefenseAndDraw_UsesEnhancedEffects()
        {
            var deck = RunSession.CampaignDeck;
            foreach (var id in new[] { "C01", "C09", "C17" }) Assert.IsTrue(deck.UpgradeCard(id));
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            RunSession.StartAmbushCombat();
            var enemy = CombatManager.EnemyTeam[0];
            var hand = CombatManager.Deck.Hand;
            hand.Clear();
            hand.AddRange(new[] { "C01", "C09", "C17" });
            CombatResolver.PlayCard(0);
            Assert.AreEqual(enemy.MaxHp - 8, enemy.CurrentHp);
            CombatResolver.PlayCard(0);
            Assert.AreEqual(7, CombatManager.PlayerTeam[0].Armor);
            CombatResolver.PlayCard(0);
            Assert.AreEqual(2, hand.Count);
        }

        [Test]
        public void PlayCard_UpgradedDiscountAndRations_ReducesTwoCostsAndPaysAtVictory()
        {
            RunSession.SetPlayerFatigueForTest(2);
            var deck = RunSession.CampaignDeck;
            foreach (var id in new[] { "C19", "C39" })
            {
                deck.AddCard(id);
                deck.UpgradeCard(id);
            }
            RunSession.TryMoveToNode(RegionMap.ReachableNext()[0]);
            RunSession.StartAmbushCombat();
            int food = RunSession.Food;
            var hand = CombatManager.Deck.Hand;
            hand.Clear();
            hand.AddRange(new[] { "C19", "C02", "C09", "C39" });
            CombatResolver.PlayCard(0);
            CombatResolver.PlayCard(0);
            Assert.AreEqual(2, CombatManager.Energy);
            CombatResolver.PlayCard(0);
            Assert.AreEqual(2, CombatManager.Energy);
            CombatResolver.PlayCard(0);
            Assert.AreEqual(food, RunSession.Food);
            foreach (var enemy in CombatManager.EnemyTeam) CombatResolver.ApplyDamage(enemy, 999);
            Assert.AreEqual(food + 3 + 4, RunSession.Food);
            Assert.AreEqual(1, RunSession.PlayerFatigue);
        }

        // ---- RewardResolver ----

        [Test]
        public void GenerateRewards_Normal_CreatesOptions()
        {
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Normal, "草原");
            Assert.GreaterOrEqual(RewardResolver.PendingOptions.Count, 1);
            Assert.AreEqual(5, RewardResolver.PendingWealth);
            Assert.AreEqual(2, RewardResolver.PendingFood);
        }

        [Test]
        public void GenerateRewards_Elite_HasRareCard()
        {
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Elite, "草原");
            Assert.AreEqual(5, RewardResolver.PendingOptions.Count); // 3 卡 + 2 遗物（A2-22）
            Assert.AreEqual(10, RewardResolver.PendingWealth);
        }

        [Test]
        public void ClaimCard_ValidIndex_ReturnsCardId()
        {
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Normal, "草原");
            string claimed = RewardResolver.ClaimCard(0);
            Assert.IsNotNull(claimed);
            Assert.IsTrue(CardCatalog.Exists(claimed));
            Assert.IsFalse(RewardResolver.HasPendingRewards, "普通奖励只有卡牌，领完即清空");
        }

        [Test]
        public void ClaimCard_Elite_KeepsRelicOptions()
        {
            // 精英奖励 3 卡 + 2 遗物：领取卡牌后遗物选项保留（可再选 1 件遗物）
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Elite, "草原");
            string claimed = RewardResolver.ClaimCard(0);

            Assert.IsNotNull(claimed);
            Assert.IsTrue(RewardResolver.HasPendingRewards, "遗物选项仍在");
            int relicCount = 0;
            foreach (var opt in RewardResolver.PendingOptions)
                if (!string.IsNullOrEmpty(opt.RelicId)) relicCount++;
            Assert.AreEqual(2, relicCount, "2 件遗物保留");
        }

        [Test]
        public void ClaimCard_InvalidIndex_ReturnsNull()
        {
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Normal, "草原");
            Assert.IsNull(RewardResolver.ClaimCard(99));
        }

        [Test]
        public void SkipReward_ClearsCardOptions_KeepsResources()
        {
            RewardResolver.GenerateRewards(EncounterConfig.EncounterType.Normal, "草原");
            RewardResolver.SkipReward();
            Assert.IsFalse(RewardResolver.HasPendingRewards, "跳过清空卡牌选项");
            Assert.AreEqual(5, RewardResolver.PendingWealth, "资源奖励不受跳过影响（由 ApplyCombatRewards 在胜利时入账）");
        }
    }
}

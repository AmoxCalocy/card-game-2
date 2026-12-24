using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>
    /// 战斗界面（A1-14）。BattlePage 从 Prefab 动态实例化，场景中不留战斗 UI。
    /// </summary>
    public sealed class BattleView : MonoBehaviour
    {
        [Header("整体战斗界面 Prefab")]
        [SerializeField] private GameObject _battlePagePrefab;

        [Header("卡片 Prefab")]
        [SerializeField] private GameObject _handCardPrefab;
        [SerializeField] private GameObject _unitCardPrefab;   // 队伍用
        [SerializeField] private GameObject _enemyCardPrefab;  // 敌人用
        [SerializeField] private GameObject _skipRewardButtonPrefab; // 跳过奖励按钮（旧结算区用）
        [SerializeField] private GameObject _rewardPagePrefab;       // 独立奖励页（胜利后弹出）
        [SerializeField] private GameObject _relicRewardPrefab;      // 遗物奖励条目（A2-22）

        // 从 Prefab 实例中解析的引用（非序列化）
        private GameObject _rootPanel;
        private TMP_Text _turnInfoText;
        private TMP_Text _energyText;
        private TMP_Text _moraleText;
        private TMP_Text _plunderText;
        private Button _endTurnButton;
        private Button _returnButton;
        private Button _helpButton;
        private Button _prevEncounterButton;
        private Button _nextEncounterButton;
        private Button _simulateVictoryButton;
        private Button _simulateDefeatButton;
        private Transform _teamContainer;
        private Transform _enemyContainer;
        private Transform _handContainer;
        private TMP_Text _drawPileText;
        private TMP_Text _discardPileText;

        // 奖励页（A2-20.5）运行时引用
        private GameObject _rewardPanel;
        private TMP_Text _rewardTitleText;
        private TMP_Text _rewardDetailText;
        private GameObject _rewardCardSection;
        private TMP_Text _rewardCardTitleText;
        private TMP_Text _rewardCardHintText;
        private Transform _rewardCardContainer;
        private GameObject _rewardRelicSection;
        private TMP_Text _rewardRelicTitleText;
        private TMP_Text _rewardRelicHintText;
        private Transform _rewardRelicContainer;
        private TMP_Text _rewardCompletionText;
        private Button _rewardSkipBtn;
        private TMP_Text _rewardSkipText;
        private Button _rewardContinueBtn;
        private TMP_Text _rewardContinueText;
        private Button _rewardMenuButton;
        private Button _rewardHelpButton;
        private readonly List<GameObject> _rewardCardGos = new List<GameObject>();
        private string _rewardStatusText; // 领卡/跳过后显示在明细下

        private int _selectedHandIndex = -1;
        private CardDef _selectedCard;
        private readonly List<GameObject> _handCardGos = new List<GameObject>();
        private readonly List<GameObject> _teamUnitGos = new List<GameObject>();
        private readonly List<GameObject> _enemyUnitGos = new List<GameObject>();
        private bool _targetMode;
        private bool _combatWon; // 本场胜利标记（模拟胜利 End 后 Phase 变 Ended，不依赖 Phase 判断）

        private void Awake()
        {
            GameConfigProvider.Changed += RefreshTestControls;
            // 按钮绑定延迟到首次 Show 时（因为那时才实例化 Prefab）
        }

        private void OnDestroy()
        {
            GameConfigProvider.Changed -= RefreshTestControls;
        }

        public void Show()
        {
            if (_rootPanel == null)
            {
                if (_battlePagePrefab == null) return;
                var canvas = GetComponentInChildren<Canvas>();
                var canvasTr = canvas != null ? canvas.transform : transform;
                _rootPanel = Instantiate(_battlePagePrefab, canvasTr);
                ResolveRefs();
                if (_endTurnButton != null) _endTurnButton.onClick.AddListener(OnEndTurn);
                if (_returnButton != null) _returnButton.onClick.AddListener(OnReturn);
                if (_prevEncounterButton != null) _prevEncounterButton.onClick.AddListener(OnPrevEncounter);
                if (_nextEncounterButton != null) _nextEncounterButton.onClick.AddListener(OnNextEncounter);
                if (_simulateVictoryButton != null) _simulateVictoryButton.onClick.AddListener(OnSimulateVictory);
                if (_simulateDefeatButton != null) _simulateDefeatButton.onClick.AddListener(OnSimulateDefeat);
                TutorialCoordinator.Instance?.RegisterHelpButton(_helpButton);
                EnsureRewardPanel(canvasTr);
                RefreshTestControls();

                // 确保 HUD 渲染在最上层
                var hud = canvasTr.Find("TestHud");
                if (hud != null) hud.SetAsLastSibling();
            }

            _postCombatBuilt = false;
            _rewardStatusText = null;
            _combatWon = false;
            if (_rewardPanel != null) _rewardPanel.SetActive(false);
            _rootPanel.SetActive(true);
            RefreshTestControls();
            Refresh();
        }

        public void Hide()
        {
            if (_rootPanel != null) _rootPanel.SetActive(false);
            if (_rewardPanel != null) _rewardPanel.SetActive(false);
            _selectedHandIndex = -1; _selectedCard = null; _targetMode = false;
            _postCombatBuilt = false;
            _rewardStatusText = null;
            _combatWon = false;
        }

        public void Refresh()
        {
            if (_rootPanel == null || !_rootPanel.activeSelf) return;
            if (CombatManager.Phase != CombatPhase.Running)
            {
                // 战斗已结束（胜利/失败），显示结算信息
                if (CombatManager.Phase == CombatPhase.Victory || CombatManager.Phase == CombatPhase.Defeat)
                    RefreshPostCombat();
                else
                    Hide();
                return;
            }
            RefreshTurnInfo();
            RefreshTeam();
            RefreshEnemies();
            RefreshHand();
            RefreshDeckCounts();
            if (_endTurnButton != null)
            {
                _endTurnButton.gameObject.SetActive(CombatManager.CanPlayerAct);
                _endTurnButton.interactable = CombatManager.CanPlayerAct;
            }
            RefreshAccessibilityScope();
        }

        private void ResolveRefs()
        {
            var r = _rootPanel.transform;
            _turnInfoText = r.Find("TopBar/TurnInfo")?.GetComponent<TMP_Text>();
            _energyText = r.Find("TopBar/EnergyLabel")?.GetComponent<TMP_Text>();
            _moraleText = r.Find("TopBar/MoraleLabel")?.GetComponent<TMP_Text>();
            _plunderText = r.Find("TopBar/PlunderLabel")?.GetComponent<TMP_Text>();
            // 结束回合按钮：TopBar 或 MainArea 下均可
            _endTurnButton = r.Find("TopBar/EndTurnBtn")?.GetComponent<Button>()
                ?? r.Find("MainArea/EndTurnBtn")?.GetComponent<Button>();
            _returnButton = r.Find("MainArea/RightPanel/ReturnBtn")?.GetComponent<Button>();
            _helpButton = r.Find("MainArea/RightPanel/HelpButton")?.GetComponent<Button>();
            GetComponent<GameUi>()?.AddJourneyButtons(r.Find("TopBar"), new Vector2(0, 0.5f), new Vector2(1090, 0));
            // 测试入口遭遇翻页：BattlePage 顶部按钮仅在测试配置下显示。
            _prevEncounterButton = r.Find("TopBar/Button_PrevEncounter")?.GetComponent<Button>();
            _nextEncounterButton = r.Find("TopBar/Button_NextEncounter")?.GetComponent<Button>();
            _simulateVictoryButton = r.Find("TopBar/Button_SimulateVictory")?.GetComponent<Button>();
            _simulateDefeatButton = r.Find("TopBar/Button_SimulateDefeat")?.GetComponent<Button>();
            _teamContainer = r.Find("MainArea/TeamPanel");
            _enemyContainer = r.Find("MainArea/EnemyPanel");
            _handContainer = r.Find("BottomBar/HandCards");
            _drawPileText = r.Find("BottomBar/DrawPile/DrawCount")?.GetComponent<TMP_Text>();
            _discardPileText = r.Find("BottomBar/DiscardPile/DiscardCount")?.GetComponent<TMP_Text>();
        }

        private void RefreshTestControls()
        {
            bool show = GameConfigProvider.TestToolsEnabled;
            if (_prevEncounterButton != null) _prevEncounterButton.gameObject.SetActive(show);
            if (_nextEncounterButton != null) _nextEncounterButton.gameObject.SetActive(show);
            if (_simulateVictoryButton != null) _simulateVictoryButton.gameObject.SetActive(show);
            if (_simulateDefeatButton != null) _simulateDefeatButton.gameObject.SetActive(show);
        }

        private bool _postCombatBuilt;

        private void RefreshPostCombat()
        {
            // 防重入：同一状态只重建一次
            if (_postCombatBuilt) return;
            _postCombatBuilt = true;

            // 清空手牌区（延迟销毁避免点击事件被吞）
            for (int i = _handContainer.childCount - 1; i >= 0; i--)
                Destroy(_handContainer.GetChild(i).gameObject);
            _handCardGos.Clear();

            // 结算信息：胜利的标题/资源/卡牌由独立奖励页展示，战斗页不再显示；失败提示保留在战斗页
            if (_turnInfoText != null)
            {
                _turnInfoText.text = CombatManager.Phase == CombatPhase.Defeat ? "战斗结束 — 失败" : "";
            }
            if (_energyText != null) _energyText.text = "";
            if (_moraleText != null) _moraleText.text = "";
            if (_plunderText != null) _plunderText.text = "";

            // 刷新队伍/敌人显示最终状态
            RefreshTeam();
            RefreshEnemies();

            // 胜利：弹出独立奖励页（资源明细 + 卡牌选项）
            if (CombatManager.Phase == CombatPhase.Victory || _combatWon)
            {
                ShowRewardPage();
            }
            else if (CombatManager.Phase == CombatPhase.Defeat && RunSession.CurrentState == GameState.Defeat)
            {
                // A2-24：真实主角死亡（已转移 Defeat）→ 进入结算页
                var ui = FindObjectOfType<GameUi>();
                if (ui != null)
                {
                    RunSession.EnterSettlement(false, "主角阵亡");
                    ui.ShowSettlement();
                }
            }

            if (_endTurnButton != null) _endTurnButton.gameObject.SetActive(false);
        }

        private System.Collections.IEnumerator RebuildPostCombatNextFrame()
        {
            yield return null; // 等点击事件完全结束再重建
            _postCombatBuilt = false;
            RefreshPostCombat();
        }

        // === 奖励页（A2-20.5）===

        private void EnsureRewardPanel(Transform canvasTr)
        {
            if (_rewardPagePrefab == null || _rewardPanel != null) return;
            _rewardPanel = Instantiate(_rewardPagePrefab, canvasTr);
            _rewardPanel.SetActive(false);
            var r = _rewardPanel.transform;
            _rewardTitleText = r.Find("HeaderPanel/Title")?.GetComponent<TMP_Text>();
            _rewardDetailText = r.Find("HeaderPanel/ResourceSummary")?.GetComponent<TMP_Text>();
            _rewardCardSection = r.Find("Content/CardSection")?.gameObject;
            _rewardCardTitleText = r.Find("Content/CardSection/Title")?.GetComponent<TMP_Text>();
            _rewardCardHintText = r.Find("Content/CardSection/Hint")?.GetComponent<TMP_Text>();
            _rewardCardContainer = r.Find("Content/CardSection/CardOptions");
            _rewardRelicSection = r.Find("Content/RelicSection")?.gameObject;
            _rewardRelicTitleText = r.Find("Content/RelicSection/Title")?.GetComponent<TMP_Text>();
            _rewardRelicHintText = r.Find("Content/RelicSection/Hint")?.GetComponent<TMP_Text>();
            _rewardRelicContainer = r.Find("Content/RelicSection/RelicOptions");
            _rewardCompletionText = r.Find("Content/CompletionMessage")?.GetComponent<TMP_Text>();
            _rewardSkipBtn = r.Find("BottomBar/SkipBtn")?.GetComponent<Button>();
            _rewardSkipText = r.Find("BottomBar/SkipBtn/Text")?.GetComponent<TMP_Text>();
            _rewardContinueBtn = r.Find("BottomBar/ContinueBtn")?.GetComponent<Button>();
            _rewardContinueText = r.Find("BottomBar/ContinueBtn/Text")?.GetComponent<TMP_Text>();
            _rewardMenuButton = r.Find("HeaderPanel/ReturnToMenuButton")?.GetComponent<Button>();
            _rewardHelpButton = r.Find("HeaderPanel/HelpButton")?.GetComponent<Button>();
            GetComponent<GameUi>()?.AddJourneyButtons(r.Find("HeaderPanel"), Vector2.one, new Vector2(-516, -50));
            if (_rewardSkipBtn != null) _rewardSkipBtn.onClick.AddListener(OnRewardSkip);
            if (_rewardContinueBtn != null) _rewardContinueBtn.onClick.AddListener(OnRewardContinue);
            if (_rewardMenuButton != null) _rewardMenuButton.onClick.AddListener(OnRewardReturnToMenu);
            TutorialCoordinator.Instance?.RegisterHelpButton(_rewardHelpButton);
        }

        /// <summary>弹出奖励页（战斗胜利后自动调用；模拟胜利等外部路径也可直接调用）。</summary>
        public bool ShowRewardPage()
        {
            if (_rewardPanel == null) return false;
            _combatWon = true; // End 后 Phase 变 Ended，领卡重建等路径依赖此标记
            _rewardPanel.SetActive(true);

            // 确保 HUD 渲染在最上层
            var hud = _rewardPanel.transform.parent?.Find("TestHud");
            if (hud != null) hud.SetAsLastSibling();

            if (_rewardTitleText != null) _rewardTitleText.text = "战斗胜利";
            _rewardStatusText = RunSession.TakeRelicUnlockNotice() ?? _rewardStatusText;
            if (_rewardDetailText != null)
            {
                string rewardLine = string.IsNullOrEmpty(RunSession.LastCombatRewardText)
                    ? "无资源奖励"
                    : RunSession.LastCombatRewardText;
                string resourceLine = "当前资源：粮食 " + RunSession.Food + "/" + GameStartParameters.MaxFood
                    + "  ·  财富 " + RunSession.Wealth + "/" + GameStartParameters.MaxWealth
                    + "  ·  声望 " + RunSession.Reputation + "/" + GameStartParameters.MaxReputation
                    + "  ·  建材 " + RunSession.Materials + "/" + GameStartParameters.MaxBuildingMaterials;
                if (RunSession.CampaignDeck?.Count >= GameStartParameters.MaxDeckSize)
                    rewardLine += "  ·  牌组已满，无卡牌奖励";
                _rewardDetailText.text = rewardLine + "\n" + resourceLine
                    + (string.IsNullOrEmpty(_rewardStatusText) ? string.Empty : "\n" + _rewardStatusText);
            }

            ClearRewardOptionObjects();

            int total = RewardResolver.PendingOptions.Count;
            int cardCount = 0;
            int relicCount = 0;
            for (int i = 0; i < total; i++)
            {
                var option = RewardResolver.PendingOptions[i];
                if (!string.IsNullOrEmpty(option.CardId)) cardCount++;
                else if (!string.IsNullOrEmpty(option.RelicId)) relicCount++;
            }

            ConfigureRewardSections(cardCount, relicCount);

            for (int i = 0; i < total; i++)
            {
                int optionIndex = i;
                var option = RewardResolver.PendingOptions[i];
                if (!string.IsNullOrEmpty(option.RelicId))
                {
                    CreateRewardRelic(option.RelicId, optionIndex);
                }
                else if (!string.IsNullOrEmpty(option.CardId))
                {
                    CreateRewardCard(option.CardId, optionIndex);
                }
            }

            if (_rewardCardContainer != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_rewardCardContainer);
            if (_rewardRelicContainer != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_rewardRelicContainer);

            bool hasPending = RewardResolver.HasPendingRewards;
            if (_rewardCompletionText != null)
            {
                _rewardCompletionText.gameObject.SetActive(!hasPending);
                _rewardCompletionText.text = "奖励已处理\n<color=#AAB2C0><size=70%>准备好后继续旅程</size></color>";
            }
            if (_rewardSkipBtn != null) _rewardSkipBtn.gameObject.SetActive(hasPending);
            if (_rewardContinueBtn != null) _rewardContinueBtn.gameObject.SetActive(!hasPending);
            if (_rewardSkipText != null)
                _rewardSkipText.text = relicCount > 0 ? "放弃剩余奖励" : "跳过卡牌奖励";
            if (_rewardContinueText != null) _rewardContinueText.text = "继续旅程";
            RefreshAccessibilityScope();
            TutorialCoordinator.Instance?.Enqueue(TutorialTopic.Reward);
            return true;
        }

        private void ClearRewardOptionObjects()
        {
            for (int i = 0; i < _rewardCardGos.Count; i++)
            {
                var go = _rewardCardGos[i];
                if (go == null) continue;
                go.SetActive(false);
                Destroy(go);
            }
            _rewardCardGos.Clear();
        }

        private void ConfigureRewardSections(int cardCount, int relicCount)
        {
            bool showCards = cardCount > 0 && _rewardCardContainer != null;
            bool showRelics = relicCount > 0 && _rewardRelicContainer != null;
            if (_rewardCardSection != null) _rewardCardSection.SetActive(showCards);
            if (_rewardRelicSection != null) _rewardRelicSection.SetActive(showRelics);

            if (_rewardCardTitleText != null) _rewardCardTitleText.text = "选择 1 张卡牌";
            if (_rewardCardHintText != null)
            {
                int deckCount = RunSession.CampaignDeck != null ? RunSession.CampaignDeck.Count : 0;
                _rewardCardHintText.text = (RunSession.CampaignDeck?.Active.Count >= JourneyRules.Current.ActiveLimit
                    ? "加入备用  ·  当前 " : "加入出战  ·  当前 ") + deckCount + "/" + GameStartParameters.MaxDeckSize;
            }
            if (_rewardRelicTitleText != null) _rewardRelicTitleText.text = "选择 1 件遗物";
            if (_rewardRelicHintText != null)
                _rewardRelicHintText.text = RunSession.RelicManagementUnlocked
                    ? "有空槽自动装备，否则收入收藏" : "先收入收藏，击败草原首领后可装备";

            var cardRect = _rewardCardSection != null ? _rewardCardSection.GetComponent<RectTransform>() : null;
            var relicRect = _rewardRelicSection != null ? _rewardRelicSection.GetComponent<RectTransform>() : null;
            if (showCards && showRelics)
            {
                if (cardRect != null)
                {
                    cardRect.anchoredPosition = new Vector2(0f, 115f);
                    cardRect.sizeDelta = new Vector2(1040f, 400f);
                }
                if (relicRect != null)
                {
                    relicRect.anchoredPosition = new Vector2(0f, -245f);
                    relicRect.sizeDelta = new Vector2(1040f, 230f);
                }
            }
            else if (showCards && cardRect != null)
            {
                cardRect.anchoredPosition = Vector2.zero;
                cardRect.sizeDelta = new Vector2(1040f, 520f);
            }
            else if (showRelics && relicRect != null)
            {
                relicRect.anchoredPosition = Vector2.zero;
                relicRect.sizeDelta = new Vector2(1040f, 360f);
            }
        }

        private void CreateRewardCard(string cardId, int optionIndex)
        {
            if (_handCardPrefab == null || _rewardCardContainer == null) return;
            var card = CardCatalog.ForCampaign(cardId);
            if (card == null) return;

            var go = Instantiate(_handCardPrefab, _rewardCardContainer);
            go.name = "RewardCard_" + card.Id;

            Color baseColor = CardColor(card);
            var image = go.GetComponent<Image>();
            if (image != null) image.color = Color.Lerp(new Color(0.09f, 0.11f, 0.15f, 1f), baseColor, 0.50f);
            var outline = go.GetComponent<Outline>() ?? go.AddComponent<Outline>();
            outline.effectColor = Color.Lerp(new Color(0.52f, 0.46f, 0.34f, 1f), baseColor, 0.35f);
            outline.effectDistance = new Vector2(2f, -2f);

            var bar = go.transform.Find("TopBar")?.GetComponent<Image>();
            if (bar != null) bar.color = Color.Lerp(baseColor, new Color(0.88f, 0.63f, 0.25f, 1f), 0.14f);

            SetTmp(go, "Word/CostRow/Cost", card.Cost.ToString());
            SetTmp(go, "Word/CostRow/Name", card.DisplayName + (RunSession.CampaignDeck?.UpgradedCards.Contains(card.Id) == true ? "+" : "")
                + "  <size=60%><color=#E9BD5A>" + card.RoleName + " · "
                + card.RarityName + "</color></size>");
            SetTmp(go, "Word/Effect", card.EffectText);

            TMP_FontAsset font = _rewardTitleText != null ? _rewardTitleText.font : null;
            var costText = go.transform.Find("Word/CostRow/Cost")?.GetComponent<TMP_Text>();
            if (costText != null)
            {
                if (font != null) costText.font = font;
                costText.color = new Color(0.97f, 0.78f, 0.34f, 1f);
                costText.fontStyle = FontStyles.Normal;
            }
            var nameText = go.transform.Find("Word/CostRow/Name")?.GetComponent<TMP_Text>();
            if (nameText != null)
            {
                if (font != null) nameText.font = font;
                nameText.color = new Color(0.96f, 0.94f, 0.88f, 1f);
                nameText.fontSize = 20f;
                nameText.fontStyle = FontStyles.Normal;
                nameText.enableWordWrapping = false;
                nameText.overflowMode = TextOverflowModes.Ellipsis;
            }
            var effectText = go.transform.Find("Word/Effect")?.GetComponent<TMP_Text>();
            if (effectText != null)
            {
                if (font != null) effectText.font = font;
                effectText.color = new Color(0.78f, 0.81f, 0.86f, 1f);
                effectText.fontStyle = FontStyles.Normal;
            }

            var button = go.GetComponent<Button>();
            if (button != null)
            {
                var colors = button.colors;
                colors.highlightedColor = new Color(1f, 0.94f, 0.78f, 1f);
                colors.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
                colors.selectedColor = colors.highlightedColor;
                colors.fadeDuration = 0.08f;
                button.colors = colors;
                string displayName = card.DisplayName;
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() =>
                {
                    string claimed = RewardResolver.ClaimCard(optionIndex);
                    if (claimed != null && RunSession.CampaignDeck != null)
                    {
                        var deck = RunSession.CampaignDeck;
                        RunSession.RecordResolution("战斗奖励", "选择卡牌 " + claimed,
                            "已加入牌组，当前 " + RunSession.CampaignDeck.Count + " 张");
                        _rewardStatusText = "已领取卡牌：" + displayName
                            + (deck.ReserveCount > 0 && deck.Active.Count == JourneyRules.Current.ActiveLimit
                                ? "（可在牌组中调整出战）" : "");
                    }
                    else
                    {
                        _rewardStatusText = RunSession.CampaignDeck?.AddBlockReason(cardId) ?? "奖励已失效";
                    }
                    _postCombatBuilt = false;
                    StartCoroutine(RebuildPostCombatNextFrame());
                });
            }

            _rewardCardGos.Add(go);
        }

        private void CreateRewardRelic(string relicId, int optionIndex)
        {
            if (_relicRewardPrefab == null || _rewardRelicContainer == null) return;
            var relic = RelicCatalog.Find(relicId);
            if (relic == null) return;

            var go = Instantiate(_relicRewardPrefab, _rewardRelicContainer);
            go.name = "RewardRelic_" + relic.Id;
            var rect = go.GetComponent<RectTransform>();
            rect.localScale = Vector3.one;
            rect.sizeDelta = new Vector2(280f, 124f);
            var layout = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            layout.minWidth = 280f;
            layout.preferredWidth = 280f;
            layout.minHeight = 124f;
            layout.preferredHeight = 124f;

            SetTmp(go, "Name", relic.DisplayName);
            SetTmp(go, "Effect", RunSession.HasRelic(relicId) ? $"重复遗物 · 折算 {JourneyRules.Current.DuplicateWealth} 财富" : (relic.BossOnly ? "<color=#F0C96A><b>首领专属</b></color>\n" : string.Empty)
                + relic.EffectText);
            var button = go.GetComponent<Button>();
            if (button != null)
            {
                string displayName = relic.DisplayName;
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() =>
                {
                    int before = RunSession.Wealth;
                    bool duplicate = RunSession.HasRelic(relicId);
                    string claimed = RewardResolver.ClaimRelic(optionIndex);
                    if (claimed != null)
                    {
                        _rewardStatusText = duplicate ? $"重复遗物 {displayName} · 财富 +{RunSession.Wealth - before}"
                            : (RunSession.IsEquipped(relicId) ? "已装备：" : "已收藏：") + displayName;
                        RunSession.RecordResolution("战斗奖励", "选择遗物 " + claimed, _rewardStatusText);
                    }
                    _postCombatBuilt = false;
                    StartCoroutine(RebuildPostCombatNextFrame());
                });
            }

            _rewardCardGos.Add(go);
        }

        private void OnRewardSkip()
        {
            int cardCount = 0;
            int relicCount = 0;
            for (int i = 0; i < RewardResolver.PendingOptions.Count; i++)
            {
                RewardOption option = RewardResolver.PendingOptions[i];
                if (!string.IsNullOrEmpty(option.CardId)) cardCount++;
                else if (!string.IsNullOrEmpty(option.RelicId)) relicCount++;
            }

            var accessibility = AccessibilityInputController.Instance;
            if (accessibility != null && accessibility.RequestConfirmation(
                "确认放弃剩余奖励",
                AccessibilityCopy.RewardSkipConfirmation(cardCount, relicCount),
                "确认放弃",
                CompleteRewardSkip))
            {
                return;
            }

            CompleteRewardSkip();
        }

        private void CompleteRewardSkip()
        {
            RewardResolver.SkipReward();
            RunSession.RecordResolution("战斗奖励", "放弃剩余奖励", "已放弃未领取的卡牌与遗物");
            _rewardStatusText = "已放弃剩余奖励";
            _postCombatBuilt = false;
            StartCoroutine(RebuildPostCombatNextFrame());
        }

        private void OnRewardReturnToMenu()
        {
            Hide();
            var ui = FindObjectOfType<GameUi>();
            if (ui != null) ui.ReturnToMenu();
        }

        private void OnRewardContinue()
        {
            var ui = FindObjectOfType<GameUi>();
            if (ui != null)
            {
                // A2-24：密林首领胜利（Victory 状态）→ 结算页
                if (RunSession.CurrentState == GameState.Victory)
                {
                    RunSession.EnterSettlement(true, "击败密林首领（垂直切片）");
                    ui.ShowSettlement();
                    return;
                }

                // A2-23：地图战斗（含区域首领胜利后切密林）→ 返回地图继续；测试入口无地图 → 回主菜单
                if (RegionMap.IsGenerated && RunSession.CurrentState != GameState.MainMenu)
                    ui.ReturnToMap();
                else
                    ui.ReturnToMenu();
            }
        }

        private void RefreshTurnInfo()
        {
            if (_turnInfoText != null)
                _turnInfoText.text = "回合 " + CombatManager.TurnNumber + "  |  "
                    + (CombatManager.CanPlayerAct ? "你的回合" : "敌方行动中");
            if (_energyText != null)
                _energyText.text = "能量 " + CombatManager.Energy + "/" + CombatManager.MaxEnergy;
            if (_moraleText != null)
                _moraleText.text = "士气 " + CombatManager.Morale + (CombatManager.SharpenReady
                    ? $"  <size=70%><color=#E9BD5A>打磨 +{GameStartParameters.CampSharpenDamage}</color></size>" : "");
            if (_plunderText != null) _plunderText.text = "掠夺 " + CombatManager.Plunder;
        }

        // === 队伍 / 敌人 ===

        private void RefreshTeam()
        {
            ClearContainer(_teamContainer, _teamUnitGos);
            if (CombatManager.PlayerTeam == null || _unitCardPrefab == null) return;
            foreach (var u in CombatManager.PlayerTeam)
                _teamUnitGos.Add(CreateUnitCard(u, _teamContainer, true, _unitCardPrefab));
        }

        private void RefreshEnemies()
        {
            ClearContainer(_enemyContainer, _enemyUnitGos);
            if (CombatManager.EnemyTeam == null || _enemyCardPrefab == null) return;
            foreach (var e in CombatManager.EnemyTeam)
                _enemyUnitGos.Add(CreateUnitCard(e, _enemyContainer, false, _enemyCardPrefab));
        }

        private GameObject CreateUnitCard(CombatUnit unit, Transform parent, bool isAlly, GameObject prefab)
        {
            var go = Instantiate(prefab, parent);
            go.name = "Unit_" + unit.DisplayName;

            var img = go.GetComponent<Image>();
            Color panelColor = isAlly
                ? (unit.IsPlayerCharacter
                    ? new Color(0.12f, 0.18f, 0.26f, 1f)
                    : new Color(0.10f, 0.15f, 0.22f, 1f))
                : new Color(0.19f, 0.09f, 0.09f, 1f);
            if (img != null) img.color = panelColor;

            var outline = go.GetComponent<Outline>() ?? go.AddComponent<Outline>();
            outline.effectColor = isAlly
                ? (unit.IsPlayerCharacter
                    ? new Color(0.78f, 0.58f, 0.25f, 1f)
                    : new Color(0.28f, 0.42f, 0.58f, 1f))
                : new Color(0.58f, 0.24f, 0.20f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);

            var bar = go.transform.Find("TopBar");
            if (bar != null)
            {
                var barImg = bar.GetComponent<Image>();
                if (barImg != null) barImg.color = isAlly
                    ? (unit.IsPlayerCharacter
                        ? new Color(0.52f, 0.37f, 0.16f, 1f)
                        : new Color(0.23f, 0.36f, 0.49f, 1f))
                    : new Color(0.50f, 0.20f, 0.17f, 1f);
            }

            bool accessibleTarget = _targetMode && unit.IsAlive && IsValidTarget(unit);
            SetTmp(go, "Name", unit.DisplayName + (unit.IsAlive ? "" : " [阵亡]")
                + (accessibleTarget ? " [可选目标]" : ""));
            var nameT = go.transform.Find("Name")?.GetComponent<TMP_Text>();
            if (nameT != null) nameT.color = unit.IsAlive
                ? new Color(0.95f, 0.92f, 0.85f, 1f)
                : new Color(0.48f, 0.48f, 0.50f, 1f);

            // 伙伴定位/特质
            string subText = "";
            if (!unit.IsPlayerCharacter)
            {
                var partner = PartnerRoster.Find(unit.Id);
                if (partner != null) subText = partner.Def.Role + " · " + partner.Def.Trait;
            }
            string hpStr = (subText.Length > 0 ? subText + "\n" : "")
                + "生命 " + unit.CurrentHp + "/" + unit.EffectiveMaxHp;
            if (unit.Armor > 0) hpStr += "  护甲 " + unit.Armor;
            SetTmp(go, "HP", hpStr);
            var hpText = go.transform.Find("HP")?.GetComponent<TMP_Text>();
            if (hpText != null) hpText.color = new Color(0.80f, 0.83f, 0.87f, 1f);

            var parts = new List<string>();
            if (unit.Bleed > 0) parts.Add("流血" + unit.Bleed);
            if (unit.Disease > 0) parts.Add("疾病" + unit.Disease);
            if (unit.Fatigue > 0) parts.Add("疲劳" + unit.Fatigue);
            if (unit.FocusFireExtra > 0) parts.Add("集火+" + unit.FocusFireExtra);
            var st = go.transform.Find("Status")?.GetComponent<TMP_Text>();
            if (st != null)
            {
                st.text = parts.Count > 0 ? string.Join("  ", parts) : "";
                st.color = new Color(0.95f, 0.66f, 0.26f, 1f);
                st.gameObject.SetActive(parts.Count > 0);
            }

            var it = go.transform.Find("Intent")?.GetComponent<TMP_Text>();
            if (it != null)
            {
                bool show = !isAlly && unit is EnemyUnit eu && eu.CurrentIntent != null;
                it.text = show ? "意图：" + ((EnemyUnit)unit).CurrentIntent.Describe() : "";
                it.color = new Color(0.95f, 0.43f, 0.34f, 1f);
                it.gameObject.SetActive(show);
            }

            if (accessibleTarget)
            {
                var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
                var captured = unit;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() => OnTargetSelected(captured));
                if (img != null) img.color = new Color(0.30f, 0.25f, 0.12f, 1f);
                outline.effectColor = new Color(1f, 0.76f, 0.30f, 1f);
                outline.effectDistance = new Vector2(3f, -3f);
            }

            return go;
        }

        // === 手牌 ===

        private void RefreshHand()
        {
            ClearContainer(_handContainer, _handCardGos);
            if (CombatManager.Deck == null || _handCardPrefab == null) return;
            for (int i = 0; i < CombatManager.Deck.HandSize; i++)
            {
                var cd = CardCatalog.ForCampaign(CombatManager.Deck.Hand[i]);
                if (cd != null) _handCardGos.Add(CreateHandCard(cd, i));
            }
        }

        private GameObject CreateHandCard(CardDef card, int handIndex)
        {
            var go = Instantiate(_handCardPrefab, _handContainer);
            go.name = "HC_" + card.Id;

            Color baseColor = CardColor(card);
            bool selected = _selectedHandIndex == handIndex;

            var img = go.GetComponent<Image>();
            Color cardPanel = Color.Lerp(new Color(0.09f, 0.11f, 0.15f, 1f), baseColor, 0.42f);
            if (img != null) img.color = selected
                ? new Color(0.31f, 0.27f, 0.13f, 1f)
                : cardPanel;

            var outline = go.GetComponent<Outline>() ?? go.AddComponent<Outline>();
            outline.effectColor = selected
                ? new Color(1f, 0.76f, 0.30f, 1f)
                : Color.Lerp(new Color(0.30f, 0.33f, 0.38f, 1f), baseColor, 0.58f);
            outline.effectDistance = selected ? new Vector2(3f, -3f) : new Vector2(2f, -2f);

            var bar = go.transform.Find("TopBar");
            if (bar != null)
            {
                var barImg = bar.GetComponent<Image>();
                if (barImg != null) barImg.color = selected
                    ? new Color(0.88f, 0.63f, 0.25f, 1f)
                    : Color.Lerp(baseColor, new Color(0.88f, 0.63f, 0.25f, 1f), 0.12f);
            }

            SetTmp(go, "Word/CostRow/Cost", CombatResolver.EffectiveCost(card, out _, out _).ToString());
            SetTmp(go, "Word/CostRow/Name", card.DisplayName + (RunSession.CampaignDeck?.UpgradedCards.Contains(card.Id) == true ? "+" : "") + (selected ? " [已选]" : ""));
            SetTmp(go, "Word/Effect", "[" + card.RoleName + "] " + card.EffectText);

            TMP_FontAsset uiFont = _turnInfoText != null ? _turnInfoText.font : null;
            var costText = go.transform.Find("Word/CostRow/Cost")?.GetComponent<TMP_Text>();
            if (costText != null)
            {
                if (uiFont != null) costText.font = uiFont;
                costText.color = new Color(0.97f, 0.78f, 0.34f, 1f);
                costText.fontStyle = FontStyles.Normal;
            }
            var cardNameText = go.transform.Find("Word/CostRow/Name")?.GetComponent<TMP_Text>();
            if (cardNameText != null)
            {
                if (uiFont != null) cardNameText.font = uiFont;
                cardNameText.color = new Color(0.96f, 0.94f, 0.88f, 1f);
                cardNameText.fontStyle = FontStyles.Normal;
            }
            var effectText = go.transform.Find("Word/Effect")?.GetComponent<TMP_Text>();
            if (effectText != null)
            {
                if (uiFont != null) effectText.font = uiFont;
                effectText.color = new Color(0.76f, 0.79f, 0.84f, 1f);
                effectText.fontStyle = FontStyles.Normal;
            }

            var btn = go.GetComponent<Button>();
            if (btn != null)
            {
                var colors = btn.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1f, 0.94f, 0.78f, 1f);
                colors.pressedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
                colors.selectedColor = colors.highlightedColor;
                colors.disabledColor = new Color(0.48f, 0.48f, 0.48f, 0.65f);
                colors.fadeDuration = 0.08f;
                btn.colors = colors;

                int captured = handIndex;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() => OnHandCardClicked(captured));
            }

            return go;
        }

        private void RefreshDeckCounts()
        {
            var deck = CombatManager.Deck;
            if (deck == null) return;
            if (_drawPileText != null)
            {
                int limit = GameStartParameters.MaxHandSize;
                bool full = deck.HandSize >= limit;
                string hint = full ? "手牌已满" : $"上限 {limit} 张";
                if (deck.BlockedDrawCount > 0)
                    hint = $"抽牌时已满\n少抽 {deck.BlockedDrawCount} 张";
                string color = full || deck.BlockedDrawCount > 0 ? "#FFCA68" : "#C2CCDB";
                _drawPileText.text = $"抽牌堆\n{deck.DrawPileCount}\n\n<color={color}>手牌 {deck.HandSize}/{limit}\n<size=80%>{hint}</size></color>";
            }
            if (_discardPileText != null) _discardPileText.text = "弃牌堆\n" + deck.DiscardPileCount;
        }

        public void RefreshAccessibilityScope()
        {
            var accessibility = AccessibilityInputController.Instance;
            if (accessibility == null) return;

            if (_rewardPanel != null && _rewardPanel.activeInHierarchy)
            {
                Selectable preferred = FirstInteractable(_rewardCardGos);
                if (preferred == null && _rewardSkipBtn != null && _rewardSkipBtn.gameObject.activeInHierarchy
                    && _rewardSkipBtn.IsInteractable()) preferred = _rewardSkipBtn;
                if (preferred == null && _rewardContinueBtn != null && _rewardContinueBtn.gameObject.activeInHierarchy
                    && _rewardContinueBtn.IsInteractable()) preferred = _rewardContinueBtn;
                if (preferred == null) preferred = _rewardMenuButton;

                accessibility.SetPageScope(_rewardPanel, preferred, null,
                    "卡牌类别、遗物效果、资源入账与剩余奖励均以文字显示；放弃前需要再次确认。",
                    true,
                    true);
                return;
            }

            if (_rootPanel == null || !_rootPanel.activeInHierarchy) return;

            Selectable battlePreferred = null;
            if (_targetMode)
            {
                battlePreferred = FirstInteractable(_enemyUnitGos);
                if (battlePreferred == null) battlePreferred = FirstInteractable(_teamUnitGos);
            }
            else
            {
                battlePreferred = FirstInteractable(_handCardGos);
            }

            if (battlePreferred == null && _endTurnButton != null && _endTurnButton.gameObject.activeInHierarchy
                && _endTurnButton.IsInteractable()) battlePreferred = _endTurnButton;
            if (battlePreferred == null) battlePreferred = _returnButton;

            accessibility.SetPageScope(_rootPanel, battlePreferred,
                _targetMode ? (System.Func<bool>)CancelTargetSelectionFromInput : null,
                _targetMode
                    ? "名称后的“[可选目标]”同时标记合法目标；Esc 可取消选牌与目标选择。"
                    : "卡牌名称与效果区标明类别；敌方意图、状态与数值均有文字说明。",
                true,
                true);
        }

        private bool CancelTargetSelectionFromInput()
        {
            if (!_targetMode) return false;
            _selectedHandIndex = -1;
            _selectedCard = null;
            _targetMode = false;
            Refresh();
            return true;
        }

        private static Selectable FirstInteractable(List<GameObject> objects)
        {
            if (objects == null) return null;
            for (int i = 0; i < objects.Count; i++)
            {
                GameObject go = objects[i];
                if (go == null || !go.activeInHierarchy) continue;
                Selectable selectable = go.GetComponent<Selectable>();
                if (selectable != null && selectable.IsInteractable()) return selectable;
            }
            return null;
        }

        // === 交互 ===

        private void OnHandCardClicked(int handIndex)
        {
            if (!CombatManager.CanPlayerAct) return;
            var card = CardCatalog.ForCampaign(CombatManager.Deck.Hand[handIndex]);
            if (card == null) return;
            if (card.TargetType == TargetType.None || card.TargetType == TargetType.Self
                || card.TargetType == TargetType.AllEnemies || card.TargetType == TargetType.AllAllies)
            {
                string result = CombatResolver.PlayCard(handIndex);
                // 若这一击结束战斗，CheckEndCondition 已记录「战斗奖励」，出牌记录不再覆盖
                if (CombatManager.Phase != CombatPhase.Victory && CombatManager.Phase != CombatPhase.Defeat)
                    RunSession.RecordResolution("手牌出牌", "打出 " + card.DisplayName, result);
                _selectedHandIndex = -1; _selectedCard = null; _targetMode = false;
                Refresh();
            }
            else
            {
                _targetMode = _selectedHandIndex != handIndex;
                _selectedHandIndex = _targetMode ? handIndex : -1;
                _selectedCard = _targetMode ? card : null;
                Refresh();
            }
        }

        private void OnTargetSelected(CombatUnit target)
        {
            if (!_targetMode || _selectedCard == null || _selectedHandIndex < 0) return;
            if (!CombatManager.CanPlayerAct) return;
            string result = CombatResolver.PlayCard(_selectedHandIndex, target);
            if (CombatManager.Phase != CombatPhase.Victory && CombatManager.Phase != CombatPhase.Defeat)
                RunSession.RecordResolution("手牌出牌",
                    "打出 " + _selectedCard.DisplayName + " → " + target.DisplayName, result);
            _selectedHandIndex = -1; _selectedCard = null; _targetMode = false;
            Refresh();
        }

        private void OnEndTurn()
        {
            if (!CombatManager.CanPlayerAct) return;
            CombatManager.EndPlayerTurn();
            _selectedHandIndex = -1; _selectedCard = null; _targetMode = false;
            Refresh();
            if (CombatManager.IsActive) Refresh();
        }

        private void OnReturn()
        {
            Hide();
            var ui = FindObjectOfType<GameUi>();
            if (ui != null) ui.ReturnToMenu();
        }

        // === 测试遭遇翻页（A1-12 测试辅助，战斗中重开战斗）===

        private void OnPrevEncounter()
        {
            RunSession.PrevEncounter();
            RunSession.RelaunchTestCombat();
            Refresh();
        }

        private void OnNextEncounter()
        {
            RunSession.NextEncounter();
            RunSession.RelaunchTestCombat();
            Refresh();
        }

        // === 测试模拟胜负（A2-21：首领遭遇胜利解锁城镇建筑）===

        private void OnSimulateVictory()
        {
            if (!CombatManager.IsActive) return;
            foreach (var e in CombatManager.EnemyTeam)
            {
                if (e.IsAlive) e.TakeDamage(e.CurrentHp + e.Armor);
            }

            CombatManager.CheckEndCondition();
            bool won = CombatManager.Phase == CombatPhase.Victory;
            CombatManager.End();
            Refresh(); // Ended → 隐藏战斗页
            if (won) ShowRewardPage(); // 胜利弹出独立奖励页（CheckEndCondition 已记录战斗奖励）
        }

        private void OnSimulateDefeat()
        {
            if (!CombatManager.IsActive) return;
            CombatManager.ForceDefeat();
            CombatManager.End();
            // A2-24：失败 → Defeat 状态 + 结算页
            RunSession.EnterDefeatState();
            RunSession.EnterSettlement(false, "主角阵亡");
            var ui = FindObjectOfType<GameUi>();
            if (ui != null) ui.ShowSettlement();
            else Refresh();
        }

        // === 辅助 ===

        private static void SetTmp(GameObject root, string childPath, string value)
        {
            var t = root.transform.Find(childPath);
            if (t != null)
            {
                var tmp = t.GetComponent<TMP_Text>();
                if (tmp != null) tmp.text = value;
            }
        }

        private void ClearContainer(Transform container, List<GameObject> tracked)
        {
            foreach (var go in tracked) { if (go != null) Destroy(go); }
            tracked.Clear();
        }

        private bool IsValidTarget(CombatUnit unit)
        {
            if (_selectedCard == null || !unit.IsAlive) return false;
            var tt = _selectedCard.TargetType;
            bool isEnemy = CombatManager.EnemyTeam != null && CombatManager.EnemyTeam.Contains(unit);
            bool isAlly = CombatManager.PlayerTeam != null && CombatManager.PlayerTeam.Contains(unit);
            switch (tt)
            {
                case TargetType.SingleEnemy: return isEnemy;
                case TargetType.SingleAlly: return isAlly;
                default: return true;
            }
        }

        private static Color CardColor(CardDef card)
        {
            if (card.TargetType == TargetType.SingleEnemy || card.TargetType == TargetType.AllEnemies)
            {
                bool hasDef = card.Effects.Exists(e =>
                    e.Type == CardEffectType.GainArmor || e.Type == CardEffectType.SelfArmor);
                return hasDef ? new Color(0.55f, 0.25f, 0.2f) : new Color(0.6f, 0.18f, 0.15f);
            }
            if (card.TargetType == TargetType.Self || card.TargetType == TargetType.SingleAlly
                || card.TargetType == TargetType.AllAllies)
            {
                bool hasDmg = card.Effects.Exists(e => e.Type == CardEffectType.Damage);
                return hasDmg ? new Color(0.4f, 0.25f, 0.5f) : new Color(0.18f, 0.3f, 0.55f);
            }
            bool isLog = card.Effects.Exists(e =>
                e.Type == CardEffectType.Heal || e.Type == CardEffectType.SupplyFood
                || e.Type == CardEffectType.RemoveBleed || e.Type == CardEffectType.RemoveDisease
                || e.Type == CardEffectType.RemoveFatigue || e.Type == CardEffectType.RemoveInjury);
            return isLog ? new Color(0.15f, 0.4f, 0.2f) : new Color(0.35f, 0.22f, 0.5f);
        }
    }
}

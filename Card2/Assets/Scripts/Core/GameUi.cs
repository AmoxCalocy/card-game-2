using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>主界面驱动：场景只保留页面 Prefab 实例，本组件负责页面切换与运行时交互绑定。</summary>
    public sealed class GameUi : MonoBehaviour
    {
        [Header("根引用")]
        [SerializeField] private Text _hudText;
        [SerializeField] private GameObject _menuPanel;
        [SerializeField] private GameObject _menuContent;

        [Header("按运行配置显隐的元素")]
        [SerializeField] private List<GameObject> _testEntryElements = new List<GameObject>();
        [SerializeField] private List<GameObject> _modeSwitchElements = new List<GameObject>();

        [Header("按钮绑定")]
        [SerializeField] private Button _startNewGameButton;
        [SerializeField] private Button _continueButton;
        [SerializeField] private Text _saveStatusText;
        [SerializeField] private InputField _seedInput;
        [SerializeField] private Button _startWithSeedButton;
        [SerializeField] private Button[] _testEntryButtons;
        [SerializeField] private GameState[] _testEntryStates;
        [SerializeField] private Button[] _modeSwitchButtons;
        [SerializeField] private GameMode[] _modeSwitchModes;
        [SerializeField] private Button _quitButton;

        [Header("地图页（A2-17 / 布局优化）")]
        [SerializeField] private MapPageView _mapPageView;
        [SerializeField] private FormationView _formationPrefab;
        private FormationView _formation;
        [SerializeField] private InventoryView _inventoryPrefab;
        private InventoryView _inventory;
        private readonly List<GameObject> _relicButtons = new List<GameObject>();

        [Header("营地页（A2-21 / 布局优化）")]
        [SerializeField] private Transform _campOptionContainer;
        [SerializeField] private GameObject _campLayoutRoot;
        [SerializeField] private Transform _campTeamContainer;
        [SerializeField] private Transform _campFacilityContainer;
        [SerializeField] private TMP_Text _campFacilityTitleText;
        [SerializeField] private CampTeamCardView _campTeamCardPrefab;
        [SerializeField] private CampFacilityCardView _campFacilityCardPrefab;

        [Header("结算页面（A2-24 / Prefab）")]
        [SerializeField] private GameObject _victoryPage;
        [SerializeField] private FailurePageView _failurePageView;

        private Button _mapMenuButton;
        private Button _eventMenuButton;
        private Button _eventPreviousButton;
        private Button _eventNextButton;
        private Button _campMenuButton;
        private TMP_Text _campTitleText;
        private TMP_Text _campResourceText;
        private TMP_Text _campFeedbackText;
        private Button _failureMenuButton;
        private TMP_Text _victoryTitleText;
        private TMP_Text _victoryReasonText;
        private TMP_Text _victoryDetailText;
        private TMP_Text _victoryRestartText;
        private Button _victoryMenuButton;
        private Button _victoryRestartButton;

        private enum CampPageMode { None, Rest, ClinicCamp, ClinicTown, ClinicRelic, Upgrade }
        private CampPageMode _campMode;
        private Button _campPreferredButton;

        [Header("事件页面（A2-19 / 布局优化）")]
        [SerializeField] private EventPageView _eventPageView;
        private string _eventFeedback;

        [Header("战斗界面（A1-14）")]
        [SerializeField] private BattleView _battleView;

        private TutorialCoordinator _tutorialCoordinator;
        private AccessibilityInputController _accessibility;

        private void Awake()
        {
            _tutorialCoordinator = GetComponent<TutorialCoordinator>();
            _accessibility = GetComponent<AccessibilityInputController>();
            if (_accessibility == null) _accessibility = gameObject.AddComponent<AccessibilityInputController>();
            ResolvePrefabPageRefs();
            BindButtons();

            RunSession.Changed += Refresh;
            GameConfigProvider.Changed += RefreshConfigUi;
            GameFlow.Changed += Refresh;
            CampaignSaveService.Changed += RefreshSaveUi;

            ShowMenu();
            RefreshConfigUi();
        }

        private void OnDestroy()
        {
            RunSession.Changed -= Refresh;
            GameConfigProvider.Changed -= RefreshConfigUi;
            GameFlow.Changed -= Refresh;
            CampaignSaveService.Changed -= RefreshSaveUi;
        }

        private IEnumerator Start()
        {
            yield return null;

            if (_menuContent != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_menuContent.transform);
            }
        }

        private void ResolvePrefabPageRefs()
        {
            AddJourneyButtons(_mapPageView?.transform.Find("HeaderPanel"), new Vector2(1, 0.5f), new Vector2(-486, 0));
            AddJourneyButtons(_campOptionContainer?.Find("HeaderPanel"), new Vector2(1, 0.5f), new Vector2(-486, 0));
            AddJourneyButtons(_eventPageView?.transform.Find("IllustrationPanel"), new Vector2(0.5f, 1), new Vector2(0, -60));

            if (_mapPageView != null)
                _mapMenuButton = _mapPageView.transform.Find("HeaderPanel/ReturnToMenuButton")?.GetComponent<Button>();

            if (_eventPageView != null)
            {
                _eventMenuButton = _eventPageView.transform.Find("OptionsPanel/ReturnToMenuButton")?.GetComponent<Button>();
                _eventPreviousButton = _eventPageView.transform.Find("OptionsPanel/TestControls/PreviousButton")?.GetComponent<Button>();
                _eventNextButton = _eventPageView.transform.Find("OptionsPanel/TestControls/NextButton")?.GetComponent<Button>();
            }

            if (_campOptionContainer != null)
            {
                _campMenuButton = _campOptionContainer.Find("HeaderPanel/ReturnToMenuButton")?.GetComponent<Button>();
                _campTitleText = _campOptionContainer.Find("HeaderPanel/Title")?.GetComponent<TMP_Text>();
                _campResourceText = _campOptionContainer.Find("HeaderPanel/Resources")?.GetComponent<TMP_Text>();
                _campFeedbackText = _campOptionContainer.Find("HeaderPanel/Feedback")?.GetComponent<TMP_Text>();
            }

            if (_failurePageView != null)
                _failureMenuButton = _failurePageView.transform.Find("FailureCard/ReturnToMenuButton")?.GetComponent<Button>();

            if (_victoryPage != null)
            {
                Transform card = _victoryPage.transform.Find("VictoryCard");
                _victoryTitleText = card?.Find("Title")?.GetComponent<TMP_Text>();
                _victoryReasonText = card?.Find("Reason")?.GetComponent<TMP_Text>();
                _victoryDetailText = card?.Find("Detail")?.GetComponent<TMP_Text>();
                _victoryMenuButton = card?.Find("ReturnToMenuButton")?.GetComponent<Button>();
                _victoryRestartButton = card?.Find("RestartButton")?.GetComponent<Button>();
                _victoryRestartText = card?.Find("RestartButton/Text")?.GetComponent<TMP_Text>();
            }
        }

        internal void AddJourneyButtons(Transform parent, Vector2 anchor, Vector2 center)
        {
            if (parent == null || _mapPageView == null || parent.Find("FormationButton") != null) return;
            var template = _mapPageView.transform.Find("HeaderPanel/HelpButton").GetComponent<Button>();
            Add("FormationButton", "队伍", -1, OpenFormation);
            Add("DeckButton", "牌组", 0, () => OpenInventory(false));
            var relics = Add("RelicsButton", "遗物", 1, () => OpenInventory(true));
            _relicButtons.Add(relics);
            relics.SetActive(RunSession.RelicManagementUnlocked);

            GameObject Add(string name, string title, int offset, UnityEngine.Events.UnityAction open)
            {
                var button = Instantiate(template, parent);
                button.name = name;
                var rect = (RectTransform)button.transform;
                rect.anchorMin = rect.anchorMax = anchor;
                rect.sizeDelta = new Vector2(84, 52);
                rect.anchoredPosition = center + Vector2.right * (offset * 96);
                var label = button.GetComponentInChildren<TMP_Text>(true);
                label.text = title;
                label.fontSize = 22;
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(open);
                return button.gameObject;
            }
        }

        private void OpenInventory(bool relics)
        {
            if (relics && !RunSession.RelicManagementUnlocked) return;
            if (_inventory == null)
            {
#if UNITY_EDITOR
                // 场景已打开时导入新预制体，编辑器内存中的引用可能尚未随磁盘场景更新。
                if (_inventoryPrefab == null)
                {
                    var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/InventoryOverlay.prefab");
                    if (asset != null) _inventoryPrefab = asset.GetComponent<InventoryView>();
                }
#endif
                if (_inventoryPrefab == null)
                {
                    Debug.LogError("[GameUi] 无法打开牌组与遗物面板，请检查 InventoryOverlay 预制体及 InventoryView 组件。", this);
                    return;
                }

                _inventory = Instantiate(_inventoryPrefab, _mapPageView.GetComponentInParent<Canvas>(true).transform);
            }

            _inventory.Show(relics, useClinic =>
            {
                _campMode = useClinic ? CampPageMode.ClinicRelic : CampPageMode.Upgrade;
                ShowCampPage("");
            }, message =>
            {
                if (RunSession.CurrentState == GameState.Camp) ShowCampPage(message);
                else if (RunSession.CurrentState == GameState.Map) RefreshMapPage();
            });
        }

        private void OpenFormation()
        {
            if (_formation == null)
                _formation = Instantiate(_formationPrefab, _mapPageView.GetComponentInParent<Canvas>(true).transform);
            string newId = RunSession.CanEditFormation ? RunSession.NewPartnerId : null;
            _formation.Show(newId, () =>
            {
                if (RunSession.CurrentState == GameState.Camp) RefreshCampButtons();
                else if (RunSession.CurrentState == GameState.Map) RefreshMapPage();
            });
            if (newId != null) RunSession.AcknowledgeNewPartner();
        }

        private void BindButtons()
        {
            if (_startNewGameButton == null || _quitButton == null)
            {
                Debug.LogError("[GameUi] 主菜单关键按钮引用缺失，请检查 MainMenu Prefab 与 GameUi 绑定", this);
                return;
            }

            _startNewGameButton.onClick.AddListener(OnStartNewGame);
            if (_continueButton != null) _continueButton.onClick.AddListener(OnContinueGame);
            _quitButton.onClick.AddListener(OnQuit);
            if (_mapMenuButton != null) _mapMenuButton.onClick.AddListener(ReturnToMenu);
            if (_eventMenuButton != null) _eventMenuButton.onClick.AddListener(ReturnToMenu);
            if (_eventPreviousButton != null) _eventPreviousButton.onClick.AddListener(OnPrevEncounter);
            if (_eventNextButton != null) _eventNextButton.onClick.AddListener(OnNextEncounter);
            if (_campMenuButton != null) _campMenuButton.onClick.AddListener(ReturnToMenu);
            if (_failureMenuButton != null) _failureMenuButton.onClick.AddListener(ReturnToMenu);
            if (_victoryMenuButton != null) _victoryMenuButton.onClick.AddListener(ReturnToMenu);
            if (_victoryRestartButton != null) _victoryRestartButton.onClick.AddListener(RestartWithSameSeed);

            if (_startWithSeedButton != null)
            {
                _startWithSeedButton.onClick.AddListener(OnStartWithSeed);
            }

            int testCount = Math.Min(_testEntryButtons.Length, _testEntryStates.Length);
            for (int i = 0; i < testCount; i++)
            {
                GameState state = _testEntryStates[i];
                if (state == GameState.None || state == GameState.MainMenu)
                {
                    Debug.LogWarning("[GameUi] 测试入口按钮 " + _testEntryButtons[i].name + " 对应的状态无效，已跳过绑定", this);
                    continue;
                }

                GameState captured = state;
                _testEntryButtons[i].onClick.AddListener(() => OnEnterTestPage(captured));
            }

            int modeCount = Math.Min(_modeSwitchButtons.Length, _modeSwitchModes.Length);
            for (int i = 0; i < modeCount; i++)
            {
                GameMode captured = _modeSwitchModes[i];
                _modeSwitchButtons[i].onClick.AddListener(() => GameConfigProvider.ApplyMode(captured));
            }
        }

        private void ShowMenu()
        {
            _tutorialCoordinator?.CloseAllOverlays();
            HidePrefabPages();
            if (_menuPanel != null) _menuPanel.SetActive(true);

            bool showTestTools = GameConfigProvider.TestToolsEnabled;
            if (_seedInput != null) _seedInput.gameObject.SetActive(showTestTools);
            if (_startWithSeedButton != null) _startWithSeedButton.gameObject.SetActive(showTestTools);
            RefreshSaveUi();
            RefreshConfigUi();
            ApplyAccessibilityScope();
        }

        private void HidePrefabPages()
        {
            if (_formation != null) _formation.Close();
            if (_inventory != null) _inventory.Close();
            if (_battleView != null) _battleView.Hide();
            if (_mapPageView != null) _mapPageView.gameObject.SetActive(false);
            if (_eventPageView != null) _eventPageView.gameObject.SetActive(false);
            if (_campOptionContainer != null) _campOptionContainer.gameObject.SetActive(false);
            if (_victoryPage != null) _victoryPage.SetActive(false);
            if (_failurePageView != null) _failurePageView.gameObject.SetActive(false);
        }

        private void ApplyAccessibilityScope()
        {
            if (_accessibility == null) return;

            if (_menuPanel != null && _menuPanel.activeInHierarchy)
            {
                _accessibility.SetPageScope(_menuPanel, _startNewGameButton, null,
                    "主菜单可全程使用键盘；继续游戏不可用时会自动跳过。", true);
                return;
            }

            if (RunSession.CurrentState == GameState.Combat && CombatManager.IsActive && _battleView != null)
            {
                _battleView.RefreshAccessibilityScope();
                return;
            }

            if (_mapPageView != null && _mapPageView.gameObject.activeInHierarchy)
            {
                _accessibility.SetPageScope(_mapPageView.gameObject,
                    _mapPageView.PreferredButton != null ? _mapPageView.PreferredButton : _mapMenuButton,
                    CancelMapSelection,
                    "可达节点首次确认路线，再次确认才会移动和结算资源。", true);
                return;
            }

            if (_eventPageView != null && _eventPageView.gameObject.activeInHierarchy)
            {
                Func<bool> cancel = RunSession.PendingEventChoice != EventOptionChoiceKind.None
                    ? (Func<bool>)CancelEventSelection
                    : null;
                _accessibility.SetPageScope(_eventPageView.gameObject,
                    _eventPageView.FirstInteractableButton != null ? _eventPageView.FirstInteractableButton : _eventMenuButton,
                    cancel,
                    RunSession.PendingEventChoice == EventOptionChoiceKind.None
                        ? "选项卡会同时显示条件、成本、预期结果和锁定原因。"
                        : "最终确认前可取消，取消不会扣费或修改战役状态。",
                    true);
                return;
            }

            if (_campOptionContainer != null && _campOptionContainer.gameObject.activeInHierarchy)
            {
                Func<bool> cancel = _campMode != CampPageMode.None ? (Func<bool>)CancelCampSelection : null;
                _accessibility.SetPageScope(_campOptionContainer.gameObject,
                    _campPreferredButton != null ? _campPreferredButton : _campMenuButton,
                    cancel,
                    _campMode == CampPageMode.None
                        ? "建筑入口会先展示最终成本与结果，再由确认框执行建设。"
                        : "可随时取消当前队员或卡牌选择并返回设施列表。",
                    true);
                return;
            }

            if (_failurePageView != null && _failurePageView.gameObject.activeInHierarchy)
            {
                _accessibility.SetPageScope(_failurePageView.gameObject,
                    _failurePageView.StartNewGameButton, null, "失败原因、区域进度和种子均以文字显示。", true);
                return;
            }

            if (_victoryPage != null && _victoryPage.activeInHierarchy)
            {
                _accessibility.SetPageScope(_victoryPage,
                    _victoryRestartButton != null ? _victoryRestartButton : _victoryMenuButton,
                    null, "结算摘要不依赖颜色，所有关键数据均以文字列出。", true);
            }
        }

        private bool CancelMapSelection()
        {
            if (_mapPageView == null || !_mapPageView.CancelSelection()) return false;
            _accessibility?.RefreshPageScope(_mapPageView.PreferredButton);
            return true;
        }

        private bool CancelEventSelection()
        {
            if (RunSession.PendingEventChoice == EventOptionChoiceKind.None) return false;
            CancelPendingEventChoice();
            return true;
        }

        private bool CancelCampSelection()
        {
            if (_campMode == CampPageMode.None) return false;
            _campMode = CampPageMode.None;
            ShowCampPage("已取消当前选择，战役状态未改变。");
            return true;
        }

        private void RefreshSaveUi()
        {
            if (_continueButton != null) _continueButton.interactable = CampaignSaveService.HasValidSave;
            if (_saveStatusText != null) _saveStatusText.text = CampaignSaveService.StatusMessage;
        }

        private void ShowPage(string title, string description)
        {
            _ = title;
            _ = description;

            if (_menuPanel != null) _menuPanel.SetActive(false);
            HidePrefabPages();

            bool shown = false;
            if (RunSession.CurrentState == GameState.Combat && CombatManager.IsActive && _battleView != null)
            {
                _battleView.Show();
                _battleView.Refresh();
                shown = true;
            }
            else if (RunSession.CurrentState == GameState.Map && RegionMap.IsGenerated && _mapPageView != null)
            {
                _mapPageView.gameObject.SetActive(true);
                RefreshMapPage();
                shown = true;
            }
            else if (RunSession.CurrentState == GameState.Event && RunSession.CurrentEvent != null && _eventPageView != null)
            {
                _eventPageView.gameObject.SetActive(true);
                RefreshEventOptions();
                shown = true;
            }
            else if (RunSession.CurrentState == GameState.Camp && _campOptionContainer != null)
            {
                _campOptionContainer.gameObject.SetActive(true);
                if (_campLayoutRoot != null) _campLayoutRoot.SetActive(true);
                shown = true;
            }
            else if (RunSession.CurrentState == GameState.Settlement)
            {
                bool failure = RunSession.LastSettlement != null
                    && RunSession.LastSettlement.Result == "失败";
                if (failure && _failurePageView != null)
                {
                    _failurePageView.gameObject.SetActive(true);
                    shown = true;
                }
                else if (!failure && _victoryPage != null)
                {
                    _victoryPage.SetActive(true);
                    shown = true;
                }
            }
            else if (RegionMap.IsGenerated && _mapPageView != null)
            {
                _mapPageView.gameObject.SetActive(true);
                RefreshMapPage();
                shown = true;
            }

            if (!shown)
                Debug.LogWarning("[GameUi] 当前状态没有可显示的页面 Prefab：" + RunSession.CurrentState, this);

            RefreshConfigUi();
            if (shown)
            {
                ApplyAccessibilityScope();
                _tutorialCoordinator?.EnqueueForState(RunSession.CurrentState);
                if (RunSession.CurrentState == GameState.Map && RunSession.NewPartnerId != null && _formationPrefab != null)
                    OpenFormation();
            }
        }

        private void OnStartNewGame()
        {
            TutorialProgressService.BeginNewRun();
            RunSession.StartNewGame();
            ShowPage("地图（新游戏入口）", BuildMapDescription());
        }

        private void StartFreshGameFromFailure()
        {
            RunSession.Reset();
            OnStartNewGame();
        }

        private void OnContinueGame()
        {
            if (!RunSession.TryContinue(out string message))
            {
                RefreshSaveUi();
                return;
            }

            switch (RunSession.CurrentState)
            {
                case GameState.Combat:
                    ShowPage("战斗（继续游戏）", BuildCombatDescription());
                    break;
                case GameState.Event:
                    ShowEventPage();
                    break;
                case GameState.Camp:
                    _campMode = CampPageMode.None;
                    ShowCampPage(RunSession.TakeRelicUnlockNotice() ?? message);
                    break;
                default:
                    ShowPage("地图（继续游戏）", BuildMapDescription() + "\n" + message);
                    break;
            }
        }

        private void OnStartWithSeed()
        {
            // A2-24：结算页的「同种子重开」——直接用本局种子重开
            if (RunSession.CurrentState == GameState.Settlement)
            {
                RestartWithSameSeed();
                return;
            }

            int? seed = null;
            if (_seedInput != null && int.TryParse(_seedInput.text, out int parsed))
            {
                seed = parsed;
            }

            TutorialProgressService.BeginNewRun();
            RunSession.StartNewGame(seed);
            ShowPage("地图（指定种子）",
                "新游戏会话已创建（" + (seed.HasValue ? "种子 " + seed.Value : "随机种子") + "）。\n" + BuildMapDescription());
        }

        private void OnEnterTestPage(GameState page)
        {
            RunSession.EnterTestPage(page);
            string desc;
            if (page == GameState.Combat)
            {
                desc = "遭遇：" + RunSession.CurrentEncounterLabel() + "\n";
                desc += CombatManager.IsActive ? BuildCombatDescription() : "点击「上一组 / 下一组」切换敌人，返回主菜单再次进入测试。";
            }
            else if (page == GameState.Map)
            {
                desc = BuildMapDescription();
            }
            else if (page == GameState.Event)
            {
                desc = "事件测试入口：点击「上一组 / 下一组」在 E01-E20 间切换。\n";
                var evt = RunSession.CurrentEvent;
                if (evt != null)
                {
                    desc += evt.DisplayName + "（" + evt.Id + "）\n" + evt.Description;
                    desc += "\n" + BuildResourceLine();
                }
            }
            else if (page == GameState.Camp)
            {
                _campMode = CampPageMode.None;
                ShowCampPage("");
                return;
            }
            else
            {
                desc = "当前为占位页面，用于验证测试入口与退出清理。后续步骤将在此实现" + RunSession.DisplayName(page) + "流程。";
            }

            ShowPage("测试入口：" + RunSession.DisplayName(page), desc);
        }

        /// <summary>显示由 Prefab 承载的胜利或失败结算页。</summary>
        public void ShowSettlement()
        {
            var s = RunSession.LastSettlement;
            if (s == null)
            {
                Debug.LogWarning("[GameUi] 无结算数据，返回主菜单", this);
                ReturnToMenu();
                return;
            }

            if (s.Result == "失败" && _failurePageView != null)
            {
                _failurePageView.SetFailure(s, StartFreshGameFromFailure);
                ShowPage("失败", string.Empty);
                return;
            }

            SetVictoryPage(s);
            ShowPage("胜利", string.Empty);
        }

        private void SetVictoryPage(RunSession.SettlementSummary summary)
        {
            if (_victoryTitleText != null) _victoryTitleText.text = "旅途凯旋";
            if (_victoryReasonText != null)
                _victoryReasonText.text = string.IsNullOrEmpty(summary.Reason) ? "你完成了本次远征" : summary.Reason;
            if (_victoryDetailText != null)
            {
                _victoryDetailText.text = "抵达 " + summary.RegionProgress
                    + "  ·  用时 " + summary.ElapsedSeconds + " 秒"
                    + "\n牌组 " + summary.Deck + "  ·  伙伴 " + summary.Partners
                    + "\n资源 " + summary.Resources
                    + "\n建筑 " + summary.Buildings + "  ·  遗物 " + summary.Relics
                    + "\n随机种子：" + summary.Seed;
            }
            if (_victoryRestartText != null) _victoryRestartText.text = "同种子重开";
        }

        private void OnPrevEncounter()
        {
            if (RunSession.CurrentState != GameState.Event) return;
            RunSession.PrevEvent();
            ShowEventPage();
        }

        private void OnNextEncounter()
        {
            if (RunSession.CurrentState != GameState.Event) return;
            RunSession.NextEvent();
            ShowEventPage();
        }

        public void ReturnToMenu()
        {
            RunSession.Reset();
            ShowMenu();
        }

        /// <summary>结算页「同种子重开」：用当前局种子重新开始（新局清空战役进度）。</summary>
        public void RestartWithSameSeed()
        {
            int seed = RunSession.Seed;
            TutorialProgressService.BeginNewRun();
            RunSession.Reset();
            RunSession.StartNewGame(seed);
            ShowPage("地图（同种子重开）", BuildMapDescription());
        }

        /// <summary>返回地图页（A2-23：奖励结算/区域切换后继续地图）。</summary>
        public void ReturnToMap()
        {
            if (RunSession.CurrentState == GameState.Reward)
            {
                if (!RunSession.CompleteRewardAndReturnToMap(out _))
                {
                    _battleView?.ShowRewardPage();
                    return;
                }
            }
            else
            {
                CombatManager.End();
                if (GameFlow.TryTransition(GameState.Map, "返回地图"))
                    RunSession.SaveMapCheckpoint(out _);
            }
            ShowPage("地图", BuildMapDescription());
        }

        private void OnQuit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Refresh()
        {
            foreach (var button in _relicButtons)
                if (button != null && button.activeSelf != RunSession.RelicManagementUnlocked)
                    button.SetActive(RunSession.RelicManagementUnlocked);

            // 首领解锁建筑会在生成奖励前触发 Changed。等战役离开 Combat 再构建胜利页。
            bool settlingVictory = CombatManager.Phase == CombatPhase.Victory
                && RunSession.CurrentState == GameState.Combat;
            if (_battleView != null && CombatManager.IsActive && !settlingVictory)
            {
                _battleView.Refresh();
            }

            if (_hudText == null)
            {
                return;
            }

            var last = RunSession.LastResolution;
            string lastText = last.HasValue
                ? last.Value.Source + "：" + last.Value.Description + " → " + last.Value.Result
                : "暂无";

            var log = GameFlow.Log;
            string lastTransitionText;
            if (log.Count == 0)
            {
                lastTransitionText = "暂无";
            }
            else
            {
                int start = Math.Max(0, log.Count - 3);
                var lines = new string[log.Count - start];
                for (int i = start; i < log.Count; i++)
                {
                    var t = log[i];
                    lines[i - start] = RunSession.DisplayName(t.From) + " → " + RunSession.DisplayName(t.To) + "（" + t.Reason + "）";
                }

                lastTransitionText = string.Join("\n", lines);
            }

            string validationText = ContentRegistry.HasBlockingIssues
                ? "内容校验：" + ContentRegistry.Issues.Count + " 个问题（首个：" + ContentRegistry.Issues[0] + "）"
                : "内容校验：OK";

            int recordCount = RunRecord.Count;
            string recordText;
            if (recordCount == 0)
            {
                recordText = "本局记录：暂无";
            }
            else
            {
                var lastEntry = RunRecord.Entries[recordCount - 1];
                recordText = "本局记录：" + recordCount + " 条（最新：" + RunRecordEntry.CategoryName(lastEntry.Category) + " #" + lastEntry.Index + "）";
            }

            _hudText.text = string.Format(
                "随机种子：{0}\n当前状态：{1}\n当前配置：{2}\n最近一次规则结算：{3}\n最近状态切换：{4}\n{5}\n{6}",
                RunSession.Seed,
                RunSession.DisplayName(RunSession.CurrentState),
                GameConfigProvider.Mode,
                lastText,
                lastTransitionText,
                validationText,
                recordText);
        }

        private void RefreshConfigUi()
        {
            var config = GameConfigProvider.Active;
            bool showTestTools = GameConfigProvider.TestToolsEnabled;

            SetElementsActive(_testEntryElements, showTestTools);
            SetElementsActive(_modeSwitchElements, showTestTools);
            if (_hudText != null) _hudText.gameObject.SetActive(config != null && config.ShowTestHud);

            bool isMenu = _menuPanel != null && _menuPanel.activeSelf;
            if (_seedInput != null) _seedInput.gameObject.SetActive(showTestTools && isMenu);
            if (_startWithSeedButton != null) _startWithSeedButton.gameObject.SetActive(showTestTools && isMenu);

            bool showEventTools = showTestTools
                && _eventPageView != null
                && _eventPageView.gameObject.activeSelf
                && RunSession.CurrentState == GameState.Event;
            if (_eventPreviousButton != null) _eventPreviousButton.gameObject.SetActive(showEventTools);
            if (_eventNextButton != null) _eventNextButton.gameObject.SetActive(showEventTools);

            if (_menuContent != null && _menuContent.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_menuContent.transform);

            Refresh();
        }

        private void RefreshMapPage()
        {
            if (_mapPageView == null) return;

            bool showMap = RunSession.CurrentState == GameState.Map && RegionMap.IsGenerated;
            _mapPageView.gameObject.SetActive(showMap);
            if (!showMap) return;

            string unlock = RunSession.TakeRelicUnlockNotice();
            _mapPageView.SetMap(
                RegionMap.Region,
                RegionMap.Nodes,
                RegionMap.Path,
                RegionMap.CurrentNodeIndex,
                RegionMap.VisitedIndexes,
                RegionMap.ReachableNext(),
                BuildResourceLine(compact: unlock != null) + $"   旅人 {RunSession.PlayerHp}/{RunSession.PlayerMaxHp}"
                    + (RunSession.SharpenPending ? " · 已打磨" : "")
                    + (RunSession.EquipPending ? " · 已整备" : "")
                    + (unlock == null ? "" : $"   <color=#FFDC75>{unlock}</color>"),
                BuildMapRiskHint(),
                OnMapNodeClicked);
            ApplyAccessibilityScope();
        }

        private void OnMapNodeClicked(int nodeIndex)
        {
            string result = RunSession.TryMoveToNode(nodeIndex);

            if (RunSession.CurrentState == GameState.Map)
            {
                ShowPage("地图", BuildMapDescription());
                return;
            }

            // 移动成功：按节点类型进入内容
            var node = RegionMap.Nodes[nodeIndex];
            if (node.Type == NodeType.Event)
            {
                // 事件节点：伏击优先（§9.1）
                if (RunSession.AmbushPending && RunSession.StartAmbushCombat())
                {
                    ShowPage("地图", BuildMapDescription() + "\n触发危机伏击！");
                    return;
                }

                RunSession.StartEventFromNode(node);
                ShowEventPage();
                return;
            }

            if (node.Type == NodeType.Camp)
            {
                // A2-21：营地节点进入（风险 -2 + B01 首次粮食）；移动状态 → 营地状态
                GameFlow.TryTransition(GameState.Camp, "进入营地节点");
                _campMode = CampPageMode.None;
                ShowCampPage(RunSession.EnterCampNode());
                return;
            }

            // 战斗/精英/首领节点：进入节点战斗（A2-23）
            if (RunSession.StartNodeCombat(node))
            {
                ShowPage("地图", BuildMapDescription() + "\n" + result);
                return;
            }

            // 初始化失败：停留在地图展示结算
            ShowPage("地图", BuildMapDescription() + "\n" + result);
        }

        /// <summary>四资源显示行（含上限），地图/事件页共用。</summary>
        private static string BuildResourceLine(bool compact = false)
        {
            string separator = compact ? "  " : " / ";
            return (compact ? "" : "资源：") + $"粮食 {RunSession.Food}/{GameStartParameters.MaxFood}"
                + separator + $"财富 {RunSession.Wealth}/{GameStartParameters.MaxWealth}"
                + separator + $"声望 {RunSession.Reputation}/{GameStartParameters.MaxReputation}"
                + separator + $"建材 {RunSession.Materials}/{GameStartParameters.MaxBuildingMaterials}";
        }

        // === 营地页（A2-21）===

        private void ShowCampPage(string result)
        {
            if (_campTitleText != null) _campTitleText.text = "营地整备";
            if (_campResourceText != null) _campResourceText.text = BuildResourceLine();
            if (_campFeedbackText != null)
            {
                _campFeedbackText.text = string.IsNullOrEmpty(result)
                    ? "每次到访可免费行动一次。建造、治疗疾病和查看牌组不消耗行动。"
                    : "最近结算：" + result;
            }

            ShowPage("营地整备", string.Empty);
            RefreshCampButtons();
        }

        private static string CampCostText(BuildingDef b)
        {
            var costs = new System.Collections.Generic.List<string>();
            if (b.CostWealth > 0) costs.Add(b.CostWealth + " 财");
            if (b.CostMaterial > 0) costs.Add(b.CostMaterial + " 建材");
            if (b.CostReputation > 0) costs.Add(b.CostReputation + " 声望");
            return costs.Count > 0 ? string.Join("+", costs) : "无成本";
        }

        private void RequestBuildConfirmation(BuildingDef building)
        {
            if (building == null) return;
            Action confirm = () =>
            {
                string result = RunSession.TryBuildBuilding(building.Id);
                ShowCampPage(result);
            };

            if (_accessibility != null && _accessibility.RequestConfirmation(
                "确认建设 " + building.DisplayName,
                AccessibilityCopy.BuildingConfirmation(building),
                "确认建设",
                confirm))
            {
                return;
            }

            confirm();
        }

        private void RequestCampUpgradeConfirmation(string cardId)
        {
            CardDef card = CardCatalog.Find(cardId);
            string cardName = card != null ? card.DisplayName : cardId;
            string effect = CardCatalog.Upgraded(cardId).EffectText;
            Action confirm = () =>
            {
                string result = RunSession.CampCardService(cardId, false);
                _campMode = CampPageMode.None;
                ShowCampPage(result);
            };

            string detail = "最终操作：升级所有同名《" + cardName + "》"
                + (RunSession.FreeUpgradePending ? "\n首次免费" : $"\n花费 {RunSession.UpgradeCost} 财富，当前 {RunSession.Wealth}")
                + "\n升级后效果：" + effect
                + "\n\n确认后本局内无法撤销；取消不会消耗升级机会。";
            if (_accessibility != null && _accessibility.RequestConfirmation(
                "确认升级卡牌", detail, "确认升级", confirm))
            {
                return;
            }

            ShowCampPage("无法打开确认窗口，未升级或扣费");
        }

        private void RefreshCampButtons()
        {
            ResolveCampLayoutRefs();
            if (_campTeamContainer == null || _campFacilityContainer == null) return;
            if (_campTeamCardPrefab == null || _campFacilityCardPrefab == null)
            {
                Debug.LogError("[GameUi] 营地卡片 Prefab 引用缺失", this);
                return;
            }

            ClearChildren(_campTeamContainer);
            ClearChildren(_campFacilityContainer);
            _campPreferredButton = null;
            if (_campLayoutRoot != null) _campLayoutRoot.SetActive(true);

            RenderCampTeamRoster();

            if (_campFacilityTitleText != null) _campFacilityTitleText.text = CampModeTitle();
            if (_campMode == CampPageMode.None)
            {
                RenderCampMainFacilities();
            }
            else if (_campMode == CampPageMode.Upgrade)
            {
                RenderCampUpgradeCards();
            }
            else
            {
                RenderCampSelectionPrompt();
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_campTeamContainer);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_campFacilityContainer);
            ApplyAccessibilityScope();
        }

        private void AddCampAction(CampAction action, string title, string detail)
        {
            string block = RunSession.CampActionBlockReason(action);
            string status = RunSession.UsedCampAction == action ? "已选择" : block ?? "免费行动";
            var entry = MakeCampFacilityButton(title, status + "\n" + detail, block != null,
                new Color(0.42f, 0.30f, 0.20f));
            if (block != null) return;
            entry.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (action == CampAction.Rest)
                {
                    _campMode = CampPageMode.Rest;
                    ShowCampPage("");
                    return;
                }
                ConfirmCampAction(action, title, detail);
            });
        }

        private void ConfirmCampAction(CampAction action, string title, string detail, string unitId = null)
        {
            Action confirm = () =>
            {
                _campMode = CampPageMode.None;
                ShowCampPage(RunSession.UseCampAction(action, unitId));
            };
            if (_accessibility != null && _accessibility.RequestConfirmation(title,
                detail + "\n\n确认后将用掉本次营地唯一的免费行动。仍可建造和使用设施。",
                "确认行动", confirm)) return;
            confirm();
        }

        private void RenderCampMainFacilities()
        {
            AddCampAction(CampAction.Rest, "篝火休整",
                $"一人恢复最大生命的 {GameStartParameters.CampRestPercent}%，移除 1 层疲劳");
            AddCampAction(CampAction.Sharpen, "打磨武器",
                $"下场战斗首次普通伤害 +{GameStartParameters.CampSharpenDamage}");
            AddCampAction(CampAction.Equip, "整备装备",
                $"下场战斗全队初始护甲 +{GameStartParameters.CampEquipArmor}");
            AddCampAction(CampAction.Gather, "搜集物资",
                $"粮食 +{GameStartParameters.CampGatherFood}，建材 +{GameStartParameters.CampGatherMaterials}，不超过上限");

            var deck = MakeCampFacilityButton("牌组管理",
                "调整出战、永久删牌 · " + (RunSession.CampaignDeck != null ? RunSession.CampaignDeck.Count : 0) + " 张",
                RunSession.CampaignDeck == null, new Color(0.25f, 0.34f, 0.48f));
            if (RunSession.CampaignDeck != null)
                deck.GetComponent<Button>().onClick.AddListener(() => OpenInventory(false));

            var leave = MakeCampFacilityButton("离开营地", RunSession.UsedCampAction == CampAction.None
                ? "尚未行动，离开后本次机会失效" : "返回区域地图，继续旅程", false,
                new Color(0.42f, 0.24f, 0.22f));
            leave.GetComponent<Button>().onClick.AddListener(OnCampLeave);

            foreach (var building in BuildingCatalog.All)
            {
                bool built = RunSession.HasBuilding(building.Id);
                if (!built)
                {
                    string block = RunSession.BuildBlockReason(building.Id);
                    string detail = "未建设 · " + CampCostText(building) + "\n" + building.EffectText;
                    if (block != null) detail += "\n锁定：" + block;
                    var build = MakeCampFacilityButton(building.DisplayName, detail, block != null,
                        new Color(0.30f, 0.38f, 0.48f));
                    if (block == null)
                    {
                        BuildingDef captured = building;
                        build.GetComponent<Button>().onClick.AddListener(() => RequestBuildConfirmation(captured));
                    }
                    continue;
                }

                bool serviceAvailable = false;
                string builtDetail = "已建成\n" + building.EffectText;
                CampPageMode nextMode = CampPageMode.None;
                if (building.Id == "B02")
                {
                    serviceAvailable = RunSession.PlayerDisease > 0 || AnyCampPartnerWith(p => p.Disease > 0);
                    nextMode = CampPageMode.ClinicCamp;
                    builtDetail = $"已建成 · 进营地全队恢复 {BuildingCatalog.ClinicHealing} 生命\n"
                        + (serviceAvailable ? "选择一名队员移除 1 层疾病" : "暂无患病队员");
                }
                else if (building.Id == "B03")
                {
                    serviceAvailable = RunSession.Wealth >= RunSession.UpgradeCost;
                    nextMode = CampPageMode.Upgrade;
                    builtDetail = RunSession.FreeUpgradePending ? "已建成 · 首次免费升级" :
                        $"升级所有同名卡 · {RunSession.UpgradeCost} 财富" + (serviceAvailable ? "" : "（财富不足）");
                }
                else if (building.Id == "B04")
                {
                    serviceAvailable = true;
                    nextMode = CampPageMode.ClinicTown;
                    builtDetail = "已建成 · 可使用\n选择一名队员移除疾病或疲劳";
                }

                var builtEntry = MakeCampFacilityButton(building.DisplayName, builtDetail, !serviceAvailable,
                    new Color(0.25f, 0.42f, 0.32f));
                if (serviceAvailable)
                {
                    CampPageMode capturedMode = nextMode;
                    builtEntry.GetComponent<Button>().onClick.AddListener(() => { _campMode = capturedMode; ShowCampPage(""); });
                }
            }

            if (RunSession.IsEquipped("R04"))
            {
                bool available = RunSession.CanUseRelicClinic;
                var relic = MakeCampFacilityButton("医师药箱（遗物）",
                    available ? "本区域可使用一次\n选择队员移除疾病或疲劳"
                        : RunSession.RelicClinicAvailable ? "暂无队员需要治疗" : "本区域已经使用",
                    !available, new Color(0.48f, 0.38f, 0.20f));
                if (available)
                    relic.GetComponent<Button>().onClick.AddListener(() => { _campMode = CampPageMode.ClinicRelic; ShowCampPage(""); });
            }
        }

        private void RenderCampSelectionPrompt()
        {
            MakeCampFacilityButton(CampModeTitle(), CampModeInstruction(), true,
                new Color(0.28f, 0.32f, 0.40f));
            var back = MakeCampFacilityButton("返回设施列表", "取消当前选择", false,
                new Color(0.25f, 0.34f, 0.48f));
            back.GetComponent<Button>().onClick.AddListener(() => { _campMode = CampPageMode.None; ShowCampPage(""); });
        }

        private string CampModeTitle()
        {
            switch (_campMode)
            {
                case CampPageMode.Rest: return "篝火休整";
                case CampPageMode.ClinicCamp: return "野战医棚";
                case CampPageMode.ClinicTown: return "医馆服务";
                case CampPageMode.ClinicRelic: return "医师药箱";
                case CampPageMode.Upgrade: return RunSession.FreeUpgradePending ? "铁匠铺 · 免费升级" : $"铁匠铺 · 升级 {RunSession.UpgradeCost} 财富";
                default: return RunSession.UsedCampAction == CampAction.None
                    ? "免费行动 · 四选一     |     设施与建筑"
                    : "本次行动已用     |     设施与建筑";
            }
        }

        private string CampModeInstruction()
        {
            switch (_campMode)
            {
                case CampPageMode.Rest: return "请在左侧选择生命未满或有疲劳的存活成员。";
                case CampPageMode.ClinicCamp: return "请在左侧队伍中选择有疾病的成员。";
                case CampPageMode.ClinicTown:
                case CampPageMode.ClinicRelic: return "请在左侧选择队员，并选择移除疲劳或疾病。";
                default: return "请选择操作。";
            }
        }

        private void RenderCampTeamRoster()
        {
            var ids = PartnerRoster.FormationIds();
            foreach (var p in PartnerRoster.All)
                if (p.IsRecruited && !p.IsInActiveTeam) ids.Add(p.Def.Id);

            for (int i = 0; i < ids.Count; i++)
            {
                string position = i == 0 ? "前排" : "第 " + (i + 1) + " 位";
                if (ids[i] == PartnerRoster.PlayerId)
                {
                    MakeCampTeamCard(ids[i], "旅人", $"{position} · 主角 · HP {RunSession.PlayerHp}/{RunSession.PlayerMaxHp}",
                        true, RunSession.PlayerFatigue, RunSession.PlayerDisease);
                    continue;
                }

                var partner = PartnerRoster.Find(ids[i]);
                if (!partner.IsInActiveTeam) position = partner.IsAlive ? "后备" : "阵亡";
                string detail = position + " · " + partner.Def.Role
                    + " · HP " + partner.CurrentHp + "/" + partner.EffectiveMaxHp
                    + " · 忠诚 " + partner.Loyalty;
                MakeCampTeamCard(partner.Def.Id, partner.Def.DisplayName, detail,
                    partner.IsAlive, partner.Fatigue, partner.Disease);
            }
        }

        private void MakeCampTeamCard(string unitId, string displayName, string detail,
            bool alive, int fatigue, int disease)
        {
            var view = Instantiate(_campTeamCardPrefab, _campTeamContainer);
            view.name = "CampDynamic_Team_" + unitId;
            view.SetContent(displayName, detail, alive, fatigue, disease);

            bool canRest = _campMode == CampPageMode.Rest && RunSession.CanRest(unitId);
            bool canFatigue = alive && fatigue > 0
                && (_campMode == CampPageMode.ClinicTown || _campMode == CampPageMode.ClinicRelic);
            bool canDisease = alive && disease > 0
                && (_campMode == CampPageMode.ClinicCamp || _campMode == CampPageMode.ClinicTown || _campMode == CampPageMode.ClinicRelic);

            if (canRest || canFatigue)
            {
                string captured = unitId;
                view.SetPrimaryAction(
                    _campMode == CampPageMode.Rest ? "休整" : "减疲劳",
                    new Color(0.42f, 0.30f, 0.20f),
                    () => CampServiceChosen(captured, false));
            }

            if (canDisease)
            {
                string captured = unitId;
                view.SetSecondaryAction("治病", new Color(0.25f, 0.42f, 0.32f),
                    () => CampServiceChosen(captured, true));
            }

            if (_campPreferredButton == null)
            {
                if (canRest || canFatigue) _campPreferredButton = view.PrimaryActionButton;
                else if (canDisease) _campPreferredButton = view.SecondaryActionButton;
            }
        }

        private void CampServiceChosen(string unitId, bool removeDisease)
        {
            string result;
            if (_campMode == CampPageMode.Rest)
            {
                string name = unitId == "PLAYER" ? "旅人" : PartnerRoster.Find(unitId).Def.DisplayName;
                ConfirmCampAction(CampAction.Rest, "篝火休整",
                    $"为{name}恢复最大生命的 {GameStartParameters.CampRestPercent}%（不超过上限），并移除 1 层疲劳。", unitId);
                return;
            }
            if (_campMode == CampPageMode.ClinicCamp) result = RunSession.CampClinic(unitId);
            else if (_campMode == CampPageMode.ClinicRelic) result = RunSession.RelicClinic(unitId, removeDisease);
            else result = RunSession.TownClinic(unitId, removeDisease);
            _campMode = CampPageMode.None;
            ShowCampPage(result);
        }

        private void RenderCampUpgradeCards()
        {
            bool any = false;
            if (RunSession.CampaignDeck != null)
            {
                var seen = new HashSet<string>();
                foreach (var id in RunSession.CampaignDeck.Cards)
                {
                    if (!seen.Add(id) || RunSession.CampaignDeck.UpgradedCards.Contains(id)) continue;
                    var card = CardCatalog.Upgraded(id);
                    string displayName = card != null ? card.DisplayName : id;
                    var go = MakeCampFacilityButton("升级 " + displayName,
                        card != null ? card.EffectText : id, false, new Color(0.30f, 0.38f, 0.48f));
                    string captured = id;
                    go.GetComponent<Button>().onClick.AddListener(() => RequestCampUpgradeConfirmation(captured));
                    any = true;
                }
            }

            if (!any)
                MakeCampFacilityButton("没有可升级卡牌", "牌组中的卡牌均已升级或牌组不可用", true,
                    new Color(0.22f, 0.24f, 0.28f));
            AddCampBackButton();
        }

        /// <summary>营地牌组管理：右侧设施区列出战役牌组全部卡牌（含数量）与升级标记。</summary>
        private void AddCampBackButton()
        {
            var back = MakeCampFacilityButton("返回设施列表", "返回营地主界面", false,
                new Color(0.25f, 0.34f, 0.48f));
            back.GetComponent<Button>().onClick.AddListener(() => { _campMode = CampPageMode.None; ShowCampPage(""); });
        }

        private static bool AnyCampPartnerWith(System.Func<PartnerState, bool> pred)
        {
            foreach (var p in PartnerRoster.All)
            {
                if (p.IsRecruited && p.IsAlive && pred(p)) return true;
            }

            return false;
        }

        private void OnCampLeave()
        {
            if (RegionMap.IsGenerated)
            {
                if (RunSession.LeaveCamp()) ShowPage("地图", BuildMapDescription());
            }
            else
            {
                ReturnToMenu();
            }
        }

        private GameObject MakeCampFacilityButton(string title, string detail, bool disabled, Color color)
        {
            var view = Instantiate(_campFacilityCardPrefab, _campFacilityContainer);
            view.name = "CampDynamic_Facility_" + title;
            view.SetContent(title, detail, disabled, color);
            if (!disabled && _campPreferredButton == null) _campPreferredButton = view.Button;
            return view.gameObject;
        }

        private void ResolveCampLayoutRefs()
        {
            if (_campOptionContainer == null) return;
            var layout = _campOptionContainer.Find("CampLayout");
            if (_campLayoutRoot == null && layout != null) _campLayoutRoot = layout.gameObject;
            if (_campTeamContainer == null && layout != null)
                _campTeamContainer = layout.Find("TeamPanel/TeamScroll/Viewport/TeamList");
            if (_campFacilityContainer == null && layout != null)
                _campFacilityContainer = layout.Find("FacilityPanel/FacilityScroll/Viewport/FacilityGrid");
            if (_campFacilityTitleText == null && layout != null)
                _campFacilityTitleText = layout.Find("FacilityPanel/Title")?.GetComponent<TMP_Text>();
        }

        private void ClearChildren(Transform container)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                var child = container.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        private void ShowEventPage(string feedback = null)
        {
            var evt = RunSession.CurrentEvent;
            if (evt == null)
            {
                _eventFeedback = null;
                ShowPage("事件", "没有进行中的事件。");
                return;
            }

            _eventFeedback = feedback;
            ShowPage("事件", string.Empty);
        }

        private void RefreshEventOptions()
        {
            if (_eventPageView == null) return;

            var evt = RunSession.CurrentEvent;
            bool showEvents = evt != null && RunSession.CurrentState == GameState.Event;
            _eventPageView.gameObject.SetActive(showEvents);
            if (!showEvents) return;

            _eventPageView.ClearOptions();
            _eventPageView.SetEvent(evt, BuildResourceLine(), EventPromptText());

            if (RunSession.PendingEventChoice != EventOptionChoiceKind.None)
            {
                RenderEventChoiceOptions();
            }
            else
            {
                _eventPageView.SetOptionTitle("可选行动");
                for (int i = 0; i < evt.Options.Length; i++)
                {
                    var option = evt.Options[i];
                    string block = RunSession.EventOptionBlockReason(option);
                    var card = _eventPageView.AddOption(
                        EventOptionBadge(option),
                        option.Label,
                        EventOptionConditionText(option),
                        RunSession.EventResultPreview(option),
                        block,
                        EventOptionColor(option));
                    if (block == null)
                    {
                        int index = i;
                        card.Button.onClick.AddListener(() => OnEventOptionClicked(index));
                    }
                }
            }

            _eventPageView.RebuildLayout();
            ApplyAccessibilityScope();
        }

        private static string PendingEventCostText()
        {
            if (RunSession.CurrentEvent == null || RunSession.PendingEventOptionIndex < 0
                || RunSession.PendingEventOptionIndex >= RunSession.CurrentEvent.Options.Length)
                return "无资源消耗";

            EventOptionDef option = RunSession.CurrentEvent.Options[RunSession.PendingEventOptionIndex];
            return AccessibilityCopy.FormatCosts(option.CostFood, option.CostWealth, option.CostReputation, 0);
        }

        private string EventPromptText()
        {
            if (!string.IsNullOrEmpty(_eventFeedback)) return _eventFeedback;
            string cost = PendingEventCostText();
            switch (RunSession.PendingEventChoice)
            {
                case EventOptionChoiceKind.RemoveCard: return "选择一张要移除的卡牌。最终确认后支付：" + cost + "；可取消返回。";
                case EventOptionChoiceKind.UpgradeCard: return "选择一张要升级的卡牌。最终确认后支付：" + cost + "；可取消返回。";
                case EventOptionChoiceKind.StatusFatigue: return "选择一名队员移除疲劳。最终确认后支付：" + cost + "；可取消返回。";
                case EventOptionChoiceKind.StatusDiseaseOrFatigue: return "选择队员和要移除的状态。最终确认后支付：" + cost + "；可取消返回。";
                default: return "选择一个行动。锁定选项会显示具体原因。";
            }
        }

        private void RenderEventChoiceOptions()
        {
            switch (RunSession.PendingEventChoice)
            {
                case EventOptionChoiceKind.RemoveCard:
                {
                    _eventPageView.SetOptionTitle("选择要移除的卡牌");
                    var cards = RunSession.CampaignDeck != null ? RunSession.CampaignDeck.RemoveableCards() : new List<string>();
                    if (cards.Count == 0)
                    {
                        RunSession.RecordResolution("事件", "移除卡", "没有可移除的卡牌");
                        RunSession.CancelEventChoice();
                        ShowEventPage("没有可移除的卡牌。");
                        return;
                    }

                    foreach (string id in cards)
                    {
                        var definition = CardCatalog.ForCampaign(id);
                        var card = _eventPageView.AddOption(
                            "牌",
                            "移除 " + (definition != null ? definition.DisplayName : id),
                            "牌组调整",
                            definition != null ? definition.EffectText : id,
                            null,
                            new Color(0.34f, 0.30f, 0.43f));
                        string captured = id;
                        card.Button.onClick.AddListener(() => OnEventCardChosen(captured));
                    }
                    break;
                }

                case EventOptionChoiceKind.UpgradeCard:
                {
                    _eventPageView.SetOptionTitle("选择要升级的卡牌");
                    if (RunSession.CampaignDeck == null) return;
                    var seen = new HashSet<string>();
                    foreach (string id in RunSession.CampaignDeck.Cards)
                    {
                        if (!seen.Add(id)) continue;
                        var definition = CardCatalog.Upgraded(id);
                        bool upgraded = RunSession.CampaignDeck.UpgradedCards.Contains(id);
                        var card = _eventPageView.AddOption(
                            "升",
                            "升级 " + (definition != null ? definition.DisplayName : id),
                            upgraded ? "该卡已经升级" : "牌组调整",
                            definition != null ? definition.EffectText : id,
                            upgraded ? "该卡已经升级" : null,
                            new Color(0.30f, 0.38f, 0.50f));
                        if (!upgraded)
                        {
                            string captured = id;
                            card.Button.onClick.AddListener(() => OnEventCardChosen(captured));
                        }
                    }
                    break;
                }

                case EventOptionChoiceKind.StatusFatigue:
                    _eventPageView.SetOptionTitle("选择要休整的队员");
                    RenderStatusUnitOptions(false);
                    break;

                case EventOptionChoiceKind.StatusDiseaseOrFatigue:
                    _eventPageView.SetOptionTitle("选择队员与治疗项目");
                    RenderStatusUnitOptions(true);
                    break;
            }

            AddEventChoiceCancelOption();
        }

        private void AddEventChoiceCancelOption()
        {
            var cancel = _eventPageView.AddOption(
                "返",
                "取消并返回事件选项",
                "不支付资源",
                "保留牌组、队伍与当前事件状态",
                null,
                new Color(0.25f, 0.34f, 0.48f));
            cancel.Button.onClick.AddListener(CancelPendingEventChoice);
        }

        private void RenderStatusUnitOptions(bool includeDisease)
        {
            AddStatusUnitOptions("PLAYER", "主角", RunSession.PlayerFatigue, RunSession.PlayerDisease, includeDisease);
            foreach (var partner in PartnerRoster.All)
            {
                if (!partner.IsRecruited || !partner.IsAlive) continue;
                AddStatusUnitOptions(partner.Def.Id, partner.Def.DisplayName, partner.Fatigue, partner.Disease, includeDisease);
            }
        }

        private void AddStatusUnitOptions(string unitId, string displayName, int fatigue, int disease, bool includeDisease)
        {
            string condition = "疲劳 " + fatigue + " / 疾病 " + disease;
            if (fatigue > 0)
            {
                var fatigueCard = _eventPageView.AddOption(displayName, displayName + " · 移除疲劳",
                    condition, "移除 1 层疲劳", null, new Color(0.35f, 0.31f, 0.23f));
                string captured = unitId;
                fatigueCard.Button.onClick.AddListener(() => OnEventUnitChosen(captured, false));
            }

            if (includeDisease && disease > 0)
            {
                var diseaseCard = _eventPageView.AddOption(displayName, displayName + " · 移除疾病",
                    condition, "移除 1 层疾病", null, new Color(0.24f, 0.39f, 0.31f));
                string captured = unitId;
                diseaseCard.Button.onClick.AddListener(() => OnEventUnitChosen(captured, true));
            }
        }

        private static string EventOptionBadge(EventOptionDef option)
        {
            if (!string.IsNullOrEmpty(option.RequirePartnerId)) return EventPartnerName(option.RequirePartnerId);
            if (!string.IsNullOrEmpty(option.RecruitPartnerId)) return EventPartnerName(option.RecruitPartnerId);
            if (option.CombatEnemyIds != null && option.CombatEnemyIds.Length > 0) return "战";
            if (option.RemoveCard || option.UpgradeCard) return "牌";
            if (option.StatusChoice != EventStatusChoice.None) return "疗";
            if (option.CostFood > 0 || option.CostWealth > 0 || option.CostReputation > 0) return "资";
            return "行";
        }

        private static string EventOptionConditionText(EventOptionDef option)
        {
            var parts = new List<string>();
            switch (option.Condition)
            {
                case EventOptionCondition.PayResource:
                {
                    var costs = new List<string>();
                    if (option.CostFood > 0) costs.Add(option.CostFood + " 粮食");
                    if (option.CostWealth > 0) costs.Add(option.CostWealth + " 财富");
                    if (option.CostReputation > 0) costs.Add(option.CostReputation + " 声望");
                    parts.Add(costs.Count > 0 ? "消耗：" + string.Join(" + ", costs) : "无消耗");
                    break;
                }
                case EventOptionCondition.HasPartnerAndReputation:
                    parts.Add("需要：" + EventPartnerName(option.RequirePartnerId) + " 且声望 " + option.RequireReputation);
                    break;
                case EventOptionCondition.HasPartnerOrReputation:
                    parts.Add("需要：" + EventPartnerName(option.RequirePartnerId) + " 或声望 " + option.RequireReputation);
                    break;
                case EventOptionCondition.HasPartnerOrCard:
                    parts.Add("需要：" + EventPartnerName(option.RequirePartnerId) + " 或卡牌 " + EventCardName(option.RequireCardId));
                    break;
                case EventOptionCondition.HasPartnerOrPartner:
                    parts.Add("需要：" + EventPartnerName(option.RequirePartnerId) + " 或 " + EventPartnerName(option.RequirePartnerId2));
                    break;
                case EventOptionCondition.ReputationAtLeast:
                    parts.Add("需要：声望 " + option.RequireReputation);
                    break;
                case EventOptionCondition.HasRemoveableCard:
                    parts.Add("需要：牌组中存在可移除卡牌");
                    break;
                case EventOptionCondition.HasPartner:
                    parts.Add("需要：" + EventPartnerName(option.RequirePartnerId));
                    break;
            }

            if (!string.IsNullOrEmpty(option.RecruitPartnerId))
                parts.Add("伙伴互动：" + EventPartnerName(option.RecruitPartnerId));
            if (option.CombatEnemyIds != null && option.CombatEnemyIds.Length > 0)
                parts.Add("后续：战斗 · " + option.CombatLabel);
            if (option.RemoveCard) parts.Add("后续：选择要移除的卡牌");
            if (option.UpgradeCard) parts.Add("后续：选择要升级的卡牌");
            if (option.StatusChoice != EventStatusChoice.None) parts.Add("后续：选择队员");

            return parts.Count > 0 ? string.Join("；", parts) : "无条件";
        }

        private static Color EventOptionColor(EventOptionDef option)
        {
            if (option.CombatEnemyIds != null && option.CombatEnemyIds.Length > 0)
                return new Color(0.40f, 0.24f, 0.23f);
            if (option.StatusChoice != EventStatusChoice.None)
                return new Color(0.24f, 0.39f, 0.31f);
            if (!string.IsNullOrEmpty(option.RequirePartnerId) || !string.IsNullOrEmpty(option.RecruitPartnerId))
                return new Color(0.23f, 0.37f, 0.40f);
            if (option.Condition == EventOptionCondition.PayResource)
                return new Color(0.39f, 0.32f, 0.22f);
            return new Color(0.27f, 0.36f, 0.50f);
        }

        private static string EventPartnerName(string partnerId)
        {
            var partner = PartnerRoster.Find(partnerId);
            return partner != null ? partner.Def.DisplayName : partnerId;
        }

        private static string EventCardName(string cardId)
        {
            var card = CardCatalog.Find(cardId);
            return card != null ? card.DisplayName : cardId;
        }

        private void OnEventOptionClicked(int optionIndex)
        {
            string result = RunSession.ChooseEventOption(optionIndex);

            if (RunSession.PendingEventChoice != EventOptionChoiceKind.None)
            {
                // 进入子选择
                ShowEventPage(result);
                return;
            }

            if (RunSession.CurrentState == GameState.Combat)
            {
                // 事件触发战斗：显示战斗页
                ShowPage("测试入口：战斗", BuildCombatDescription());
                return;
            }

            if (RunSession.CurrentEvent != null)
            {
                // 仍在事件中（测试入口无地图），显示结算
                ShowEventPage(result);
                return;
            }

            // 事件结束回地图
            if (RegionMap.IsGenerated)
            {
                ShowPage("地图", BuildMapDescription() + "\n事件结算：" + result);
            }
            else
            {
                ShowPage("事件", "事件已结算：" + result);
            }
        }

        private void OnEventCardChosen(string cardId)
        {
            EventOptionDef option = null;
            if (RunSession.CurrentEvent != null && RunSession.PendingEventOptionIndex >= 0
                && RunSession.PendingEventOptionIndex < RunSession.CurrentEvent.Options.Length)
                option = RunSession.CurrentEvent.Options[RunSession.PendingEventOptionIndex];

            bool remove = RunSession.PendingEventChoice == EventOptionChoiceKind.RemoveCard;
            bool upgrade = RunSession.PendingEventChoice == EventOptionChoiceKind.UpgradeCard;
            CardDef card = CardCatalog.Find(cardId);
            Action complete = () => CompleteEventCardChoice(cardId);

            if ((remove || upgrade) && _accessibility != null
                && _accessibility.RequestConfirmation(
                    remove ? "确认移除卡牌" : "确认升级卡牌",
                    AccessibilityCopy.EventCardConfirmation(option, card, remove),
                    remove ? "确认移除" : "确认升级",
                    complete))
            {
                return;
            }

            complete();
        }

        private void CompleteEventCardChoice(string cardId)
        {
            string result = RunSession.ChooseEventCard(cardId);
            AfterEventChoice(result);
        }

        private void OnEventUnitChosen(string unitId, bool removeDisease)
        {
            string result = RunSession.ChooseEventStatusUnit(unitId, removeDisease);
            AfterEventChoice(result);
        }

        private void CancelPendingEventChoice()
        {
            string result = RunSession.CancelEventChoice();
            ShowEventPage(result);
        }

        private void AfterEventChoice(string result)
        {
            if (RunSession.CurrentEvent != null)
            {
                ShowEventPage(result);
                return;
            }

            if (RegionMap.IsGenerated)
            {
                ShowPage("地图", BuildMapDescription() + "\n事件结算：" + result);
            }
            else
            {
                ShowPage("事件", "事件已结算：" + result);
            }
        }

        private static string BuildMapRiskHint()
        {
            bool jungle = RegionMap.Region == ContentRegion.Jungle;
            int gain = jungle ? GameStartParameters.ForestMoveRisk : GameStartParameters.GrasslandMoveRisk;
            string ambush = jungle ? "伏匪+毒丝蛛" : "路匪+野犬";
            string risk = $"{RunSession.Risk}/{GameStartParameters.RiskThreshold}";
            if (RunSession.AmbushPending)
                return $"下次移动触发危机伏击（{ambush}，精英奖励） · 风险 {risk}";
            return $"{risk}  ·  移动 +{gain}  ·  精英额外 +{GameStartParameters.EliteMoveRiskExtra}"
                + $"  ·  满值触发伏击（{ambush}，精英奖励）";
        }

        private static string BuildMapDescription()
        {
            if (!RegionMap.IsGenerated) return "地图尚未生成。";

            bool jungle = RegionMap.Region == ContentRegion.Jungle;
            string regionName = jungle ? "密林" : "草原";
            string desc = regionName + "地图（共 " + RegionMap.LayerCount + " 层）\n";
            desc += "当前位置：" + (RegionMap.CurrentNodeIndex < 0 ? "起点" : RegionMap.Nodes[RegionMap.CurrentNodeIndex].DisplayName)
                + "（第 " + RegionMap.CurrentLayer + " 层）";
            desc += " | 剩余层数：" + RegionMap.RemainingLayers + "\n";

            if (RegionMap.Path.Count > 0)
            {
                desc += "当前路径：起点";
                for (int i = 0; i < RegionMap.Path.Count; i++)
                {
                    desc += " → " + RegionMap.Nodes[RegionMap.Path[i]].DisplayName;
                }
                desc += "\n";
            }

            desc += BuildResourceLine();
            if (RunSession.Risk > 0) desc += " | 风险 " + RunSession.Risk;
            desc += "\n";
            desc += "风险提示：" + (jungle ? "密林每次移动风险 +2" : "草原每次移动风险 +1")
                + "，精英节点额外 +1；达到 " + GameStartParameters.RiskThreshold
                + " 触发危机伏击（" + (jungle ? "伏匪+毒丝蛛" : "路匪+野犬") + "，按精英奖励结算）。\n";
            if (RunSession.AmbushPending) desc += "⚠ 危机伏击将触发！\n";

            desc += "可移动节点：";
            var reachable = RegionMap.ReachableNext();
            if (reachable.Count == 0)
            {
                desc += "无（已到达终点或地图未生成）";
            }
            else
            {
                for (int i = 0; i < reachable.Count; i++)
                {
                    var node = RegionMap.Nodes[reachable[i]];
                    if (i > 0) desc += "、";
                    desc += node.DisplayName + "（" + RegionMapNode.NodeTypeName(node.Type) + "）";
                }
            }

            return desc;
        }

        private static string BuildCombatDescription()
        {
            if (!CombatManager.IsActive) return "战斗未激活";

            string desc = "回合 " + CombatManager.TurnNumber
                + " | 能量 " + CombatManager.Energy + "/" + CombatManager.MaxEnergy
                + " | 士气 " + CombatManager.Morale + "/" + CombatStatus.MaxMorale
                + " | 战斗：" + CombatManager.Phase
                + " | 阶段：" + CombatManager.CurrentTurnPhase
                + " | 可行动：" + CombatManager.CanPlayerAct;

            desc += "\n玩家队伍：";
            if (CombatManager.PlayerTeam != null)
            {
                foreach (var u in CombatManager.PlayerTeam)
                {
                    string alive = u.IsAlive ? "" : " [阵亡]";
                    desc += "\n  " + u.DisplayName + " HP:" + u.CurrentHp + "/" + u.EffectiveMaxHp + " 护甲:" + u.Armor + "/" + u.EffectiveArmorCap
                        + " 流血:" + u.Bleed + " 疾病:" + u.Disease + " 疲劳:" + u.Fatigue + alive;
                }
            }

            desc += "\n敌人队伍：";
            if (CombatManager.EnemyTeam != null)
            {
                foreach (var e in CombatManager.EnemyTeam)
                {
                    string alive = e.IsAlive ? "" : " [阵亡]";
                    string intentText = "";
                    if (e.IsAlive && e is EnemyUnit eu && eu.CurrentIntent != null)
                    {
                        intentText = " | 意图：" + eu.CurrentIntent.Describe();
                    }

                    desc += "\n  " + e.DisplayName + " HP:" + e.CurrentHp + "/" + e.EffectiveMaxHp + " 护甲:" + e.Armor + "/" + e.EffectiveArmorCap
                        + " 流血:" + e.Bleed + " 疾病:" + e.Disease + " 疲劳:" + e.Fatigue + alive + intentText;
                }

                if (CombatManager.Plunder > 0)
                {
                    desc += "\n掠夺：" + CombatManager.Plunder + " 层（胜利时每层 -2 财富）";
                }
            }

            if (CombatManager.Deck != null)
            {
                desc += "\n手牌：" + CombatManager.Deck.HandSize + " 张";
                if (CombatManager.Deck.HandSize > 0)
                {
                    desc += " [";
                    for (int i = 0; i < CombatManager.Deck.HandSize; i++)
                    {
                        if (i > 0) desc += ", ";
                        string cid = CombatManager.Deck.Hand[i];
                        var cd = CardCatalog.Find(cid);
                        desc += cd != null ? cd.DisplayName : cid;
                    }
                    desc += "]";
                }

                desc += "\n牌堆：抽牌堆 " + CombatManager.Deck.DrawPileCount
                    + " / 弃牌堆 " + CombatManager.Deck.DiscardPileCount
                    + " / 消耗区 " + CombatManager.Deck.ExhaustedCount;
            }

            return desc;
        }

        private static void SetElementsActive(List<GameObject> elements, bool active)
        {
            for (int i = 0; i < elements.Count; i++)
            {
                elements[i].SetActive(active);
            }
        }
    }
}

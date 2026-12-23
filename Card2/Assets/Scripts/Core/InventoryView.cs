using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OneJourney.Core
{
    /// <summary>战役牌组与遗物共用草稿。仅确认时向会话提交，浏览不影响牌堆。</summary>
    public sealed class InventoryView : MonoBehaviour
    {
        private RelicPanelView _collection;
        private DeckPanelView _deck;
        private bool _relics;
        private Action<bool> _openService;
        private Action<string> _applied;
        private List<string> _active;
        private List<string> _equipped;
        private string _notice;
        private bool Dirty => RunSession.CanEditInventory &&
            (!_active.SequenceEqual(RunSession.CampaignDeck.Active) || !_equipped.SequenceEqual(RunSession.EquippedRelics));
        private static JourneyRules Rules => JourneyRules.Current;

        private void Awake()
        {
            _deck = GetComponentInChildren<DeckPanelView>(true);
            _collection = GetComponentInChildren<RelicPanelView>(true);
            _deck.Initialize(() => SwitchTab(true), Close, Apply, RequestDelete, OpenService, DraftChanged);
            _collection.Initialize(() => SwitchTab(false), Close, Apply, OpenService, DraftChanged);
        }

        private void Apply()
        {
            if (!Dirty)
            {
                Close();
                return;
            }
            if (RunSession.TryApplyLoadout(_active, _equipped, out string result))
            {
                Close();
                _applied(result);
                return;
            }
            _notice = result;
            Refresh();
        }

        private void RequestDelete(string id)
        {
            var deck = RunSession.CampaignDeck;
            if (Dirty || !RunSession.CanEditInventory || RunSession.CurrentState != GameState.Camp) return;
            var preview = deck.Clone();
            if (!preview.RemoveCard(id)) return;
            var extra = preview.CloneCardList();
            foreach (var active in deck.Active) extra.Remove(active);
            string replacement = extra.Count == 0 ? "" : "\n将自动补入 " + CardCatalog.Find(extra[0]).DisplayName;
            var name = CardCatalog.Find(id).DisplayName;
            var detail = $"永久移除 1 张《{name}》，同名优先移除备用。\n花费 {Rules.DeletePrice} 财富，当前 {RunSession.Wealth}。"
                + $"\n剩余 {preview.Count} 张，出战 {preview.Active.Count} 张。" + replacement;
            if (AccessibilityInputController.Instance?.RequestConfirmation("确认永久删牌", detail, "确认删牌", () =>
            {
                string result = RunSession.CampCardService(id, true);
                Close();
                _applied(result);
            }) != true)
            {
                _notice = "无法打开确认窗口，未扣费";
                Refresh();
            }
        }

        public void Show(bool relics, Action<bool> openService, Action<string> applied)
        {
            _active = RunSession.CampaignDeck?.CloneCardList() ?? new List<string>();
            _equipped = new List<string>(RunSession.EquippedRelics);
            _applied = applied;
            _openService = openService;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            OnRectTransformDimensionsChange();
            _deck.ResetDraft(_active);
            _collection.ResetDraft(_equipped);
            SwitchTab(relics);
            AccessibilityInputController.Instance?.PushModal(gameObject, _relics ? _collection.CloseButton : _deck.CloseButton,
                () =>
                {
                    if (!(_relics ? _collection.CancelSelection() : _deck.CancelSelection())) Close();
                    return true;
                }, "Esc 关闭，返回旅程。");
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_collection == null || _deck == null) return;
            Rect rect = ((RectTransform)transform).rect;
            _deck.Fit(rect);
            _collection.Fit(rect);
        }

        public void Close()
        {
            if (!gameObject.activeSelf) return;
            _deck.EndSelection();
            gameObject.SetActive(false);
            AccessibilityInputController.Instance?.PopModal(gameObject);
        }

        private void SwitchTab(bool relics)
        {
            _notice = null;
            _deck.EndSelection();
            _collection.EndSelection();
            relics = relics && RunSession.RelicManagementUnlocked;
            _collection.gameObject.SetActive(relics);
            _deck.gameObject.SetActive(!relics);
            _relics = relics;
            Refresh();
        }

        private bool ServiceAvailable()
        {
            if (RunSession.CurrentState != GameState.Camp || Dirty || !RunSession.CanEditInventory) return false;
            if (_relics) return RunSession.CanUseRelicClinic;
            var deck = RunSession.CampaignDeck;
            return RunSession.HasBuilding("B03") && deck.Cards.Any(id => !deck.UpgradedCards.Contains(id));
        }

        private void OpenService()
        {
            if (!ServiceAvailable()) return;
            Close();
            _openService(_relics);
        }

        private void Refresh()
        {
            if (_relics) _collection.Render(Dirty, ServiceAvailable(), _notice);
            else _deck.Render(Dirty, ServiceAvailable(), _notice);
        }

        private void DraftChanged()
        {
            _notice = null;
            Refresh();
        }
    }
}

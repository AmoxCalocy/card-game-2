using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>每个格子对应草稿中的一份副本，排序和筛选只改变显示顺序。</summary>
    public sealed class DeckPanelView : MonoBehaviour
    {
        [Serializable]
        private class CardArt
        {
            public string Id;
            public Sprite Thumbnail;
            public Sprite Illustration;
        }

        private static readonly string[] Options =
        {
            "按类型", "获得顺序", "低费优先", "高费优先", "攻击", "防御", "策略", "战术", "后勤"
        };

        [SerializeField] private CardArt[] _art;
        private DeckCardTile[] _activeTiles;
        private DeckCardTile[] _spareTiles;
        private List<string> _active;
        private readonly List<string> _spare = new List<string>();
        private int _activeSort;
        private int _spareSort;
        private bool _menuActiveSide;
        private bool _activeSide;
        private int _index;
        private bool _exchanging;
        private Action _refresh;
        private GameObject _menu;
        private static JourneyRules Rules => JourneyRules.Current;
        private List<string> Selection => _activeSide ? _active : _spare;
        private string SelectedId => _index >= 0 && _index < Selection.Count ? Selection[_index] : null;
        internal Button CloseButton => At("Close");

        internal void Initialize(Action relics, Action close, Action apply, Action<string> delete,
            Action upgrade, Action refresh)
        {
            _refresh = refresh;
            _activeTiles = CreateTiles(true, Rules.ActiveLimit);
            _spareTiles = CreateTiles(false, Rules.ReserveLimit);
            _menu = transform.Find("Menu").gameObject;
            At("Active/Sort").onClick.AddListener(() => OpenMenu(true));
            At("Reserve/Sort").onClick.AddListener(() => OpenMenu(false));
            At("Menu/Outside").onClick.AddListener(CloseMenu);
            var template = At("Menu/Options/Option");
            for (int i = 0; i < Options.Length; i++)
            {
                int option = i;
                var button = Instantiate(template, template.transform.parent);
                button.name = "Option" + i;
                ((RectTransform)button.transform).anchoredPosition = new Vector2(5, -5 - i * 43);
                Label(button.transform, "Text", Options[i]);
                button.onClick.AddListener(() => ChooseOrder(option));
                button.gameObject.SetActive(true);
            }

            At("RelicTab").onClick.AddListener(() => relics());
            CloseButton.onClick.AddListener(() => close());
            At("Cancel").onClick.AddListener(() => close());
            At("Apply").onClick.AddListener(() => apply());
            At("Detail/Delete").onClick.AddListener(() => delete(SelectedId));
            At("Detail/Service").onClick.AddListener(() => upgrade());
            At("Move").onClick.AddListener(() =>
            {
                if (CanMove(_activeSide)) Transfer(_activeSide, _index, -1);
                else ToggleExchange();
            });
            At("Detail/Exchange").onClick.AddListener(ToggleExchange);
        }

        private void ToggleExchange()
        {
            if (_spare.Count == 0)
            {
                Transfer(_activeSide, _index, -1);
                return;
            }
            _exchanging = !_exchanging;
            _refresh();
        }

        private DeckCardTile[] CreateTiles(bool active, int capacity)
        {
            var grid = transform.Find(active ? "Active/Grid" : "Reserve/Grid");
            var template = transform.Find("Tile").GetComponent<DeckCardTile>();
            var tiles = new DeckCardTile[capacity];
            for (int i = 0; i < capacity; i++)
            {
                var tile = Instantiate(template, grid);
                tile.name = "Card" + (i + 1);
                ((RectTransform)tile.transform).anchoredPosition = new Vector2(49 + 116 * (i % 3), -9 - 136 * (i / 3));
                tile.Initialize(this, active);
                tiles[i] = tile;
            }
            return tiles;
        }

        internal void Fit(Rect bounds)
        {
            var panel = (RectTransform)transform;
            panel.localScale = Vector3.one * Mathf.Min(bounds.width / panel.rect.width, bounds.height / panel.rect.height);
        }

        internal void ResetDraft(List<string> active)
        {
            _active = active;
            _activeSort = _spareSort = 0;
            _activeSide = true;
            _index = 0;
        }

        private void OpenMenu(bool active)
        {
            _menuActiveSide = active;
            var options = (RectTransform)_menu.transform.Find("Options");
            options.anchoredPosition = new Vector2(active ? 413 : 837, -133);
            transform.Find("Active").GetComponent<CanvasGroup>().blocksRaycasts = false;
            transform.Find("Reserve").GetComponent<CanvasGroup>().blocksRaycasts = false;
            _menu.SetActive(true);
            AccessibilityInputController.Instance?.PushModal(_menu,
                At("Menu/Options/Option" + (active ? _activeSort : _spareSort)),
                () => { CloseMenu(); return true; }, "Esc 关闭排序菜单");
        }

        private void CloseMenu()
        {
            if (!_menu.activeSelf) return;
            _menu.SetActive(false);
            transform.Find("Active").GetComponent<CanvasGroup>().blocksRaycasts = true;
            transform.Find("Reserve").GetComponent<CanvasGroup>().blocksRaycasts = true;
            AccessibilityInputController.Instance?.PopModal(_menu);
        }

        private void ChooseOrder(int option)
        {
            if (_menuActiveSide) _activeSort = option;
            else _spareSort = option;
            if (_menuActiveSide == _activeSide && option >= 4)
            {
                _index = Selection.FindIndex(id => CardCatalog.ForCampaign(id).RoleName == Options[option]);
                _exchanging = false;
            }
            else if (_menuActiveSide == _activeSide && _index < 0) _index = 0;
            CloseMenu();
            _refresh();
        }

        internal void EndSelection()
        {
            CloseMenu();
            _exchanging = false;
        }

        internal bool CancelSelection()
        {
            if (!_exchanging) return false;
            _exchanging = false;
            _refresh();
            return true;
        }

        internal void Select(DeckCardTile tile)
        {
            if (_exchanging && tile.ActiveSide != _activeSide)
            {
                Transfer(_activeSide, _index, tile.Index);
                return;
            }
            _activeSide = tile.ActiveSide;
            _index = tile.Index;
            _refresh();
        }

        internal void Drop(DeckCardTile source, Transform hit)
        {
            var opposite = transform.Find(source.ActiveSide ? "Reserve/Grid" : "Active/Grid");
            if (!hit.IsChildOf(opposite)) return;
            var target = hit.GetComponentInParent<DeckCardTile>();
            Transfer(source.ActiveSide, source.Index, target != null ? target.Index : -1);
        }

        private bool CanMove(bool fromActive)
        {
            return fromActive
                ? _active.Count > GameStartParameters.MinDeckSize && _spare.Count < Rules.ReserveLimit
                : _active.Count < Rules.ActiveLimit;
        }

        // 直接替换出战列表中的一份副本，双栏满员时也不需要临时超限。
        private void Transfer(bool fromActive, int from, int target)
        {
            if (!RunSession.CanEditInventory) return;
            var source = fromActive ? _active : _spare;
            var destination = fromActive ? _spare : _active;
            if (from < 0 || from >= source.Count || target >= destination.Count) return;
            string id = source[from];
            if (target >= 0)
            {
                int active = fromActive ? from : target;
                int spare = fromActive ? target : from;
                _active[active] = _spare[spare];
                _index = active;
            }
            else
            {
                if (!CanMove(fromActive)) return;
                if (fromActive) _active.RemoveAt(from);
                else _active.Add(id);
                _index = _active.Count - 1;
            }

            _activeSide = !fromActive;
            if (fromActive)
            {
                RebuildReserve();
                _index = _spare.IndexOf(id);
            }
            if (_activeSide && _activeSort >= 4) _activeSort = 0;
            if (!_activeSide && _spareSort >= 4) _spareSort = 0;
            _exchanging = false;
            _refresh();
        }

        private void RebuildReserve()
        {
            _spare.Clear();
            if (RunSession.CampaignDeck == null) return;
            _spare.AddRange(RunSession.CampaignDeck.Cards);
            foreach (string id in _active) _spare.Remove(id);
        }

        internal void Render(bool dirty, bool service, string notice)
        {
            RebuildReserve();
            bool editable = RunSession.CanEditInventory;
            bool camp = editable && RunSession.CurrentState == GameState.Camp;
            var deck = RunSession.CampaignDeck;
            Label(transform, "Summary", $"持有  {deck?.Count ?? 0}/{GameStartParameters.MaxDeckSize}");
            Label(transform, "Location", RunSession.RegionDisplayName() + (camp ? "营地" : "旅途"));
            SetVisible("RelicTab", RunSession.RelicManagementUnlocked);
            RenderColumn(true, _activeTiles, _active, _activeSort);
            RenderColumn(false, _spareTiles, _spare, _spareSort);
            bool selected = SelectedId != null;
            SetVisible("Detail/Face", selected);
            SetVisible("Detail/Count", selected);
            SetVisible("Detail/NoCard", !selected);
            SetVisible("Move", editable && selected && !_exchanging && (CanMove(_activeSide) || _spare.Count > 0));
            SetVisible("Apply", editable);
            Label(transform, "Cancel/Text", editable ? "取消" : "关闭");
            if (selected)
            {
                var card = CardCatalog.ForCampaign(SelectedId);
                ShowFace(transform.Find("Detail/Face"), card, true);
                Label(transform, "Detail/Count", $"同名卡    出战 {_active.Count(id => id == card.Id)}   |   备用 {_spare.Count(id => id == card.Id)}");
                Label(transform, "Move/Text", !CanMove(_activeSide) ? "" : _activeSide ? "→" : "←");
                SetVisible("Move/Swap", !CanMove(_activeSide));
            }

            bool single = _spare.Count == 0;
            SetVisible("Detail/Exchange", editable && selected);
            Enable("Detail/Exchange", !single || CanMove(true));
            Label(transform, "Detail/Exchange/Text", _exchanging ? "取消交换" : single ? "移至备用" : "交换卡牌");
            SetVisible("Detail/Delete", camp && selected);
            Enable("Detail/Delete", !dirty && !_exchanging && deck != null &&
                deck.Count > GameStartParameters.MinDeckSize && RunSession.Wealth >= Rules.DeletePrice);
            Label(transform, "Detail/Delete/Price", Rules.DeletePrice.ToString());
            SetVisible("Detail/Service", service && !_exchanging);
            Enable("Detail/Service", RunSession.Wealth >= RunSession.UpgradeCost);
            Label(transform, "Detail/Service/Text", RunSession.FreeUpgradePending
                ? "铁匠铺 · 首次免费" : $"铁匠铺 · {RunSession.UpgradeCost} 财富");

            var battle = CombatManager.Deck;
            string hint = "拖动两张卡牌互换      调整牌组不消耗营地行动";
            if (!editable) hint = RunSession.CurrentState == GameState.Combat && battle != null
                ? $"手牌 {battle.HandSize}/{GameStartParameters.MaxHandSize}    抽牌堆 {battle.DrawPileCount}    弃牌堆 {battle.DiscardPileCount}    耗尽 {battle.ExhaustedCount}"
                : "当前仅可查看，回到地图或营地后可调整配置";
            else if (_exchanging) hint = _activeSide ? "选择一张备用牌交换，Esc 取消交换" : "选择一张出战牌交换，Esc 取消交换";
            else if (dirty) hint = RunSession.RelicManagementUnlocked
                ? "确认将同时保存牌组和遗物，取消放弃两页修改" : "确认保存牌组，取消放弃修改";
            else if (single && !CanMove(true)) hint = $"至少保留 {GameStartParameters.MinDeckSize} 张出战牌，获得新牌后可调整";
            else if (CanMove(_activeSide)) hint = "点击中间箭头移动单张，或拖到另一栏交换";
            if (camp && !dirty && !_exchanging && RunSession.Wealth < Rules.DeletePrice)
                hint = $"永久移除需 {Rules.DeletePrice} 财富，当前拥有 {RunSession.Wealth}";
            Label(transform, "Hint", notice ?? hint);
            double average = _active.Count == 0 ? 0 : _active.Average(id => CardCatalog.ForCampaign(id).Cost);
            Label(transform, "Average", $"出战均费  {average:0.0}");
            AccessibilityInputController.Instance?.RefreshModalScope(transform.parent.gameObject, CloseButton);
        }

        private void RenderColumn(bool active, DeckCardTile[] tiles, List<string> ids, int order)
        {
            var column = transform.Find(active ? "Active" : "Reserve");
            Label(column, "Title", (active ? "出战牌" : "备用牌") + $"  {ids.Count}/{tiles.Length}");
            Label(column, "Sort/Text", Options[order]);
            var indices = Enumerable.Range(0, ids.Count);
            switch (order)
            {
                case 0: indices = indices.OrderBy(i => ids[i], StringComparer.Ordinal); break;
                case 1: break;
                case 2: indices = indices.OrderBy(i => CardCatalog.ForCampaign(ids[i]).Cost); break;
                case 3: indices = indices.OrderByDescending(i => CardCatalog.ForCampaign(ids[i]).Cost); break;
                default: indices = indices.Where(i => CardCatalog.ForCampaign(ids[i]).RoleName == Options[order]); break;
            }
            int position = 0;
            foreach (int index in indices)
            {
                var tile = tiles[position++];
                tile.Index = index;
                tile.gameObject.SetActive(true);
                tile.transform.Find("Selected").gameObject.SetActive(active == _activeSide && index == _index);
                ShowFace(tile.transform.Find("Face"), CardCatalog.ForCampaign(ids[index]), false);
            }
            for (int i = position; i < tiles.Length; i++) tiles[i].gameObject.SetActive(false);
            Label(column, "Empty", position > 0 ? "" : ids.Count == 0 ? "暂无备用牌" : "暂无此类卡牌");
        }

        private void ShowFace(Transform face, CardDef card, bool large)
        {
            var art = Array.Find(_art, entry => entry.Id == card.Id);
            face.Find("Art").GetComponent<Image>().sprite = large ? art.Illustration : art.Thumbnail;
            bool upgraded = RunSession.CampaignDeck.UpgradedCards.Contains(card.Id);
            Label(face, "Cost", card.Cost.ToString());
            Label(face, "Name", card.DisplayName + (upgraded ? "+" : ""));
            var color = RoleColor(card.RoleName);
            face.Find("Badge").GetComponent<Image>().color = color;
            face.Find("Ribbon").GetComponent<Image>().color = color;
            if (!large) return;
            Label(face, "Role", card.RoleName + " · " + card.RarityName);
            Label(face, "Effect", card.EffectText);
            bool initial = CampaignDeck.IsInitialLockedCard(card.Id);
            face.Find("StatusBack").gameObject.SetActive(initial || upgraded);
            Label(face, "Status", (initial ? "初始 " : "") + (upgraded ? "已升级" : ""));
        }

        private static Color RoleColor(string role)
        {
            switch (role)
            {
                case "攻击": return new Color32(88, 24, 13, 255);
                case "防御": return new Color32(10, 51, 91, 255);
                case "策略": return new Color32(55, 32, 83, 255);
                case "战术": return new Color32(98, 51, 12, 255);
                default: return new Color32(9, 67, 35, 255);
            }
        }

        private Button At(string path) => transform.Find(path).GetComponent<Button>();
        private void SetVisible(string path, bool show) => transform.Find(path).gameObject.SetActive(show);

        private void Enable(string path, bool enabled)
        {
            var button = At(path);
            button.interactable = enabled;
            button.GetComponent<CanvasGroup>().alpha = enabled ? 1 : 0.48f;
        }

        private static void Label(Transform root, string path, string text)
        {
            root.Find(path).GetComponent<TMP_Text>().text = text;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    public sealed class RelicPanelView : MonoBehaviour
    {
        [Serializable]
        private class RelicArt
        {
            public string Id;
            public Sprite Icon;
            public Sprite Pedestal;
            public Sprite Detail;
            public Sprite Symbol;
            public string Timing;
            public string Title;
        }

        [SerializeField] private RelicArt[] _art;
        private const int PageSize = 6;
        private const int DisplaySlotCount = 3;
        private static readonly string[] Filters = { "未装备", "探索", "战斗" };
        private readonly RelicTile[] _items = new RelicTile[PageSize];
        private RelicTile[] _slots;
        private List<string> _equipped;
        private string _selected;
        private bool _replacing;
        private int _filter;
        private int _page;
        private Action _refresh;
        internal Button CloseButton => At("Close");
        private bool SelectedSlot => _equipped.Contains(_selected);
        private int SpareCount => RunSession.Relics.Count - _equipped.Count;

        internal void Initialize(Action cards, Action close, Action apply, Action clinic, Action refresh)
        {
            _refresh = refresh;
            At("DeckTab").onClick.AddListener(() => cards());
            At("Cancel").onClick.AddListener(() => close());
            CloseButton.onClick.AddListener(() => close());
            At("Apply").onClick.AddListener(() => apply());
            At("Service").onClick.AddListener(() => clinic());
            At("Detail/Replace").onClick.AddListener(ReplaceOrEquip);
            At("Detail/Remove").onClick.AddListener(() => Unequip(_selected));
            At("Filter").onClick.AddListener(() => Browse((_filter + 1) % Filters.Length, 0));
            At("Prev").onClick.AddListener(() => Browse(_filter, _page - 1));
            At("Next").onClick.AddListener(() => Browse(_filter, _page + 1));

            _slots = new RelicTile[DisplaySlotCount];
            for (int i = 0; i < _slots.Length; i++)
                _slots[i] = Create("Slots", "Slot", i, i * 285, 0, i);
            for (int i = 0; i < PageSize; i++)
                _items[i] = Create("Items", "Item", i, 293 * (i % 3), 145 * (i / 3), -1);
        }

        private RelicTile Create(string parent, string name, int index, int x, int y, int slot)
        {
            var grid = transform.Find(parent);
            var tile = Instantiate(grid.Find(name).GetComponent<RelicTile>(), grid);
            tile.name = name + (index + 1);
            ((RectTransform)tile.transform).anchoredPosition = new Vector2(x, -y);
            tile.Initialize(this, slot);
            return tile;
        }

        internal void Fit(Rect bounds)
        {
            var panel = (RectTransform)transform;
            panel.localScale = Vector3.one * Mathf.Min(bounds.width / panel.rect.width, bounds.height / panel.rect.height);
        }

        internal void ResetDraft(List<string> equipped)
        {
            _equipped = equipped;
            _filter = _page = 0;
            _selected = RunSession.CurrentState == GameState.Camp && equipped.Contains("R04")
                ? "R04" : equipped.FirstOrDefault() ?? RunSession.Relics.FirstOrDefault();
        }

        internal void EndSelection() => _replacing = false;

        internal bool CancelSelection()
        {
            if (!_replacing) return false;
            EndSelection();
            _refresh();
            return true;
        }

        private List<string> Collection()
        {
            return RunSession.Relics.Where(id => !_equipped.Contains(id) &&
                (_filter == 0 || Group(id) == Filters[_filter])).ToList();
        }

        private void Browse(int filter, int page)
        {
            _filter = filter;
            _page = page;
            if (!SelectedSlot)
            {
                _selected = Collection().Skip(_page * PageSize).FirstOrDefault() ?? _equipped.FirstOrDefault();
                EndSelection();
            }
            _refresh();
        }

        internal void Select(RelicTile tile)
        {
            if (_replacing && SelectedSlot && tile.Slot < 0)
                Equip(tile.Id, _equipped.IndexOf(_selected));
            else if (tile.Slot >= 0 && !SelectedSlot && (_replacing || tile.Id == null))
                Equip(_selected, tile.Slot);
            else if (tile.Id != null)
            {
                _selected = tile.Id;
                _refresh();
            }
        }

        private void ReplaceOrEquip()
        {
            if (!RunSession.CanEditInventory || _selected == null) return;
            if (CancelSelection()) return;
            if (!SelectedSlot && _equipped.Count < RunSession.RelicSlots)
            {
                Equip(_selected, _equipped.Count);
                return;
            }
            if (SelectedSlot && SpareCount == 0) return;
            if (SelectedSlot && Collection().Count == 0) _filter = _page = 0;
            _replacing = true;
            _refresh();
        }

        internal void Drop(RelicTile source, Transform hit)
        {
            if (!RunSession.CanEditInventory) return;
            var tile = hit.GetComponentInParent<RelicTile>();
            if (tile != null && tile.Slot >= 0)
                Equip(source.Id, tile.Slot);
            else if (source.Slot >= 0 && tile != null)
                Equip(tile.Id, source.Slot);
            else if (source.Slot >= 0 && hit.IsChildOf(transform.Find("Items")))
                Unequip(source.Id);
        }

        // 槽位按顺序紧密排列，卸下时后面的装备自动前移。
        private void Equip(string id, int slot)
        {
            if (!RunSession.CanEditInventory || slot < 0 || slot >= RunSession.RelicSlots ||
                id == null || !RunSession.HasRelic(id)) return;

            int previous = _equipped.IndexOf(id);
            if (previous >= 0)
            {
                if (slot >= _equipped.Count || previous == slot) return;
                _equipped[previous] = _equipped[slot];
            }
            if (slot < _equipped.Count) _equipped[slot] = id;
            else _equipped.Add(id);
            _selected = id;
            EndSelection();
            _refresh();
        }

        private void Unequip(string id)
        {
            if (!RunSession.CanEditInventory || !_equipped.Remove(id)) return;
            _selected = id;
            _filter = 0;
            _page = Collection().IndexOf(id) / PageSize;
            EndSelection();
            _refresh();
        }

        internal void Render(bool dirty, bool service, string notice)
        {
            bool editable = RunSession.CanEditInventory;
            Label(transform, "Summary", $"持有  {RunSession.Relics.Count}/{RelicCatalog.All.Length}");
            Label(transform, "Location", RunSession.RegionDisplayName() +
                (RunSession.CurrentState == GameState.Camp ? "营地" : "旅途"));
            Label(transform, "EquippedTitle", $"已装备  {_equipped.Count}/{RunSession.RelicSlots}");
            Label(transform, "CollectionTitle", $"遗物收藏  {SpareCount}");
            Label(transform, "Filter/Text", Filters[_filter]);
            for (int i = 0; i < _slots.Length; i++) RenderSlot(_slots[i], i);
            RenderCollection();
            Visible("Detail/Body", _selected != null);
            Visible("Detail/Empty", _selected == null);
            if (_selected != null) RenderDetails(editable);
            else
            {
                Visible("Detail/Replace", false);
                Visible("Detail/Remove", false);
            }
            Visible("Service", service && !_replacing);
            Visible("Apply", editable);
            Label(transform, "Cancel/Text", editable ? "取消" : "关闭");
            string hint = !editable ? "仅查看，地图或营地可换装" :
                _replacing ? SelectedSlot ? "请选择一件收藏遗物" : "请选择要替换的装备" :
                dirty ? "确认后同时保存牌组和遗物" : "拖动遗物更换装备";
            if (!dirty && !_replacing && editable)
            {
                if (_selected == null) hint = "精英战和首领战可获得遗物";
                else if (_selected == "R04" && RunSession.CurrentState == GameState.Camp &&
                    RunSession.RelicClinicAvailable && !service) hint = "暂无需要治疗的队员";
            }
            Label(transform, "Hint", notice ?? hint);
            AccessibilityInputController.Instance?.RefreshModalScope(transform.parent.gameObject, CloseButton);
        }

        private void RenderSlot(RelicTile tile, int index)
        {
            string id = index < _equipped.Count ? _equipped[index] : null;
            bool locked = index >= RunSession.RelicSlots;
            bool selected = id != null && id == _selected;
            var art = id != null ? Art(id) : null;
            var root = tile.transform;
            tile.gameObject.SetActive(true);
            tile.Bind(id, art?.Icon, selected);
            tile.GetComponent<Button>().interactable = !locked && (id != null ||
                (RunSession.CanEditInventory && !SelectedSlot && _selected != null));
            root.Find("Lock").gameObject.SetActive(locked);
            var pedestal = ImageAt(root, "Pedestal");
            pedestal.sprite = art?.Pedestal;
            // 带高亮底座的插画仅在选中时使用，其他状态复用普通底座。
            pedestal.enabled = pedestal.sprite != null && (art.Detail == null || selected);
            root.Find("Base").gameObject.SetActive(!locked && !pedestal.enabled);
            pedestal.color = selected ? Color.white : new Color32(221, 221, 221, 255);
            ImageAt(root, "Icon").enabled = id != null && !pedestal.enabled;
            string lockText = index == 1 ? RunSession.SecondSlotHint : "暂未开放";
            var nameLabel = root.Find("Name").GetComponent<TMP_Text>();
            nameLabel.fontSizeMin = locked && index == 1 ? 15f : 18.9f;
            Label(root, "Name", locked ? lockText : id == null ? "空槽" : RelicCatalog.Find(id).DisplayName);
            nameLabel.color = selected
                ? new Color32(255, 218, 122, 255) : new Color32(255, 241, 208, 255);
        }

        private void RenderCollection()
        {
            var ids = Collection();
            int last = Mathf.Max(0, (ids.Count - 1) / PageSize);
            _page = Mathf.Clamp(_page, 0, last);
            Visible("Prev", last > 0);
            Visible("Next", last > 0);
            At("Prev").interactable = _page > 0;
            At("Next").interactable = _page < last;
            Label(transform, "Page", last == 0 ? "" : $"{_page + 1}/{last + 1}");
            Label(transform, "Empty", ids.Count != 0 ? "" : RunSession.Relics.Count == 0 ? "尚未获得遗物" :
                SpareCount == 0 ? "持有的遗物均已装备" : "此分类暂无收藏");
            for (int i = 0; i < PageSize; i++)
            {
                int pos = _page * PageSize + i;
                var tile = _items[i];
                tile.gameObject.SetActive(pos < ids.Count);
                if (pos >= ids.Count) continue;
                string id = ids[pos];
                var art = Art(id);
                tile.Bind(id, art.Icon, id == _selected);
                Label(tile.transform, "Name", RelicCatalog.Find(id).DisplayName);
                Label(tile.transform, "Timing", art.Timing);
                ImageAt(tile.transform, "Symbol").sprite = art.Symbol;
            }
        }

        private void RenderDetails(bool editable)
        {
            var def = RelicCatalog.Find(_selected);
            var art = Art(_selected);
            var body = transform.Find("Detail/Body");
            var image = ImageAt(body, "Art");
            image.sprite = art.Detail != null ? art.Detail : art.Icon;
            image.rectTransform.localScale = Vector3.one * (art.Detail == null ? 0.74f : 1f);
            body.Find("Halo").gameObject.SetActive(art.Detail == null);
            Label(body, "Name", def.DisplayName);
            Label(body, "State", SelectedSlot ? RunSession.IsEquipped(_selected) ? "已装备" : "待确认装备" :
                RunSession.IsEquipped(_selected) ? "待确认卸下" : "未装备");
            body.Find("State").GetComponent<TMP_Text>().color = SelectedSlot
                ? new Color32(174, 238, 128, 255) : new Color32(223, 194, 136, 255);
            body.Find("Check").gameObject.SetActive(SelectedSlot);
            ImageAt(body, "Symbol").sprite = art.Symbol;
            Label(body, "Title", art.Title);
            Label(body, "Effect", def.EffectText);
            bool? used = RegionUsed(_selected);
            bool regional = used.HasValue;
            Label(body, "Status", regional ? "本区域剩余" :
                SelectedSlot && !RunSession.IsEquipped(_selected) ? "确认后生效" : RelicStatus(_selected));
            Label(body, "Remaining", regional ? (used.Value ? "0 次" : "1 次") : "");
            Label(body, "Note", regional ? "重新装备不会重置次数" :
                def.BossOnly ? "首领专属遗物" : "只有装备的遗物生效");
            Visible("Detail/Replace", editable);
            Visible("Detail/Remove", editable && SelectedSlot && !_replacing);
            var replace = At("Detail/Replace");
            replace.interactable = !SelectedSlot || SpareCount > 0;
            replace.GetComponent<CanvasGroup>().alpha = replace.interactable ? 1 : 0.45f;
            Label(replace.transform, "Text", _replacing ? "取消替换" :
                !SelectedSlot && _equipped.Count < RunSession.RelicSlots ? "装备" : "替换");
        }

        private static string Group(string id)
        {
            switch (id)
            {
                case "R03": case "R06": case "R07": case "R08": return "战斗";
                default: return "探索";
            }
        }

        private static bool? RegionUsed(string id)
        {
            switch (id)
            {
                case "R02": return RunSession.RelicCampFoodUsed;
                case "R04": return RunSession.RelicClinicUsed;
                case "R05": return RunSession.RelicEventWealthUsed;
                default: return null;
            }
        }

        private static string RelicStatus(string id)
        {
            if (!RunSession.IsEquipped(id)) return "未生效";
            bool combat = RunSession.CurrentState == GameState.Combat;
            switch (id)
            {
                case "R03": return combat ? "本场已触发" : "开战时触发";
                case "R06": return !combat ? "每场战斗一次" : CombatManager.RelicWolfUsedThisCombat ? "本场已触发" : "本场待触发";
                case "R07": return !combat ? "每场战斗一次" : CombatManager.RelicFlagUsedThisCombat ? "本场已触发" : "本场待触发";
                case "R08": return combat && CombatManager.CurrentEncounterType == EncounterConfig.EncounterType.Boss
                    ? "本场已触发" : "首领战触发";
                default: return "持续生效";
            }
        }

        private RelicArt Art(string id) => Array.Find(_art, art => art.Id == id);
        private Button At(string path) => transform.Find(path).GetComponent<Button>();
        private void Visible(string path, bool value) => transform.Find(path).gameObject.SetActive(value);
        private static Image ImageAt(Transform parent, string path) => parent.Find(path).GetComponent<Image>();

        private static void Label(Transform parent, string path, string text)
        {
            parent.Find(path).GetComponent<TMP_Text>().text = text;
        }
    }
}

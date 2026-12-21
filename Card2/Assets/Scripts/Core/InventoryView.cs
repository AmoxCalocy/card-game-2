using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>战役牌组与遗物共用草稿。仅确认时向会话提交，浏览不影响牌堆。</summary>
    public sealed class InventoryView : MonoBehaviour
    {
        private const int PageSize = 8;
        private static readonly string[] CardFilters = { "全部", "攻击", "防御", "策略", "战术", "后勤" };
        private static readonly string[] RelicFilters = { "全部", "探索", "战斗" };
        private static readonly string[] SortNames = { "获得顺序", "费用从低到高", "费用从高到低" };
        private static readonly Color Selected = new Color32(145, 99, 50, 255);
        private static readonly Color Normal = new Color32(50, 70, 93, 255);

        private RectTransform _panel;
        private readonly Button[] _filters = new Button[CardFilters.Length];
        private readonly Transform[] _rows = new Transform[PageSize];
        private Button[] _slots;
        private bool _relics;
        private int _filter;
        private int _sort;
        private int _page;
        private Action<bool> _openService;
        private Action<string> _applied;
        private List<string> _active;
        private List<string> _equipped;
        private int _scope;
        private bool _deleting;
        private string _notice;
        private bool Dirty => RunSession.CanEditInventory &&
            (!_active.SequenceEqual(RunSession.CampaignDeck.Active) || !_equipped.SequenceEqual(RunSession.EquippedRelics));
        private static JourneyRules Rules => JourneyRules.Current;

        private void Awake()
        {
            _panel = (RectTransform)transform.Find("Panel");
            ButtonAt("DeckTab").onClick.AddListener(() => SwitchTab(false));
            ButtonAt("RelicTab").onClick.AddListener(() => SwitchTab(true));
            ButtonAt("Close").onClick.AddListener(Close);
            ButtonAt("Prev").onClick.AddListener(() => { _page--; Refresh(); });
            ButtonAt("Next").onClick.AddListener(() => { _page++; Refresh(); });
            ButtonAt("Sort").onClick.AddListener(() =>
            {
                _sort = (_sort + 1) % SortNames.Length;
                _page = 0;
                Refresh();
            });
            ButtonAt("Service").onClick.AddListener(OpenService);

            var filter = ButtonAt("Filters/Filter");
            for (int i = 0; i < _filters.Length; i++)
            {
                int index = i;
                var button = Instantiate(filter, filter.transform.parent);
                button.name = "Filter" + i;
                ((RectTransform)button.transform).anchoredPosition = new Vector2(i * 152, 0);
                button.onClick.AddListener(() => { _filter = index; _page = 0; Refresh(); });
                _filters[i] = button;
            }

            MakeButton(_panel, "Apply", 984, 819, 230, 56, "确认调整", Apply);
            MakeButton(_panel, "Delete", 342, 819, 182, 56, "永久删牌", () =>
            {
                _deleting = !_deleting;
                _notice = null;
                Refresh();
            });
            MakeButton(_panel, "Scope", 968, 165, 200, 48, "", () =>
            {
                _scope = (_scope + 1) % 3;
                _filter = _page = 0;
                Refresh();
            });
            _slots = new Button[Rules.UnlockedSlots];
            int slotWidth = 912 / _slots.Length;
            for (int i = 0; i < _slots.Length; i++)
            {
                int index = i;
                _slots[i] = MakeButton(_panel, "Slot" + (i + 1), 536 + i * slotWidth, 165, slotWidth - 12, 48, "", () =>
                {
                    _equipped.RemoveAt(index);
                    DraftChanged();
                });
            }
            var item = _panel.Find("Items/Item");
            for (int i = 0; i < PageSize; i++)
            {
                var row = (RectTransform)Instantiate(item, item.parent);
                row.name = "Item" + (i + 1);
                row.anchoredPosition = new Vector2(i % 2 * 704, -(i / 2) * 140);
                _rows[i] = row;
                Resize(row, "Name", 125, 9, 215, 39);
                Resize(row, "Status", 333, 10, 211, 36);
                Resize(row, "Effect", 125, 49, 408, 72);
                MakeButton(row, "Add", 550, 12, 122, 48, "", null);
                MakeButton(row, "Remove", 550, 68, 122, 48, "", null);
            }
        }

        private static void Resize(Transform root, string path, int x, int y, int width, int height)
        {
            var text = root.Find(path).GetComponent<TMP_Text>();
            text.rectTransform.anchoredPosition = new Vector2(x, -y);
            text.rectTransform.sizeDelta = new Vector2(width, height);
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = 15;
        }

        private Button MakeButton(Transform parent, string name, int x, int y, int width, int height,
            string caption, UnityEngine.Events.UnityAction action)
        {
            var button = Instantiate(ButtonAt("Filters/Filter"), parent);
            button.name = name;
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            Resize(rect, "Text", 0, 0, width, height);
            Label(rect, "Text", caption);
            if (action != null) button.onClick.AddListener(action);
            button.gameObject.SetActive(true);
            return button;
        }

        private void Apply()
        {
            if (!Dirty) return;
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
            _scope = 0;
            _openService = openService;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            OnRectTransformDimensionsChange();
            _sort = 0;
            SwitchTab(relics);
            AccessibilityInputController.Instance?.PushModal(gameObject, ButtonAt("Close"),
                () => { Close(); return true; }, "Esc 关闭，返回旅程。");
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_panel == null) return;
            Rect rect = ((RectTransform)transform).rect;
            _panel.localScale = Vector3.one * Mathf.Min(1f, rect.width / _panel.rect.width, rect.height / _panel.rect.height);
        }

        public void Close()
        {
            if (!gameObject.activeSelf) return;
            gameObject.SetActive(false);
            AccessibilityInputController.Instance?.PopModal(gameObject);
        }

        private void SwitchTab(bool relics)
        {
            _notice = null;
            _deleting = false;
            _relics = relics;
            _filter = 0;
            _page = 0;
            Refresh();
        }

        private bool ServiceAvailable()
        {
            if (RunSession.CurrentState != GameState.Camp || Dirty || _deleting || !RunSession.CanEditInventory) return false;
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
            ButtonAt("DeckTab").image.color = _relics ? Normal : Selected;
            ButtonAt("RelicTab").image.color = _relics ? Selected : Normal;
            ButtonAt("Sort").gameObject.SetActive(!_relics);
            bool service = ServiceAvailable();
            ButtonAt("Service").gameObject.SetActive(service);
            bool camp = RunSession.CurrentState == GameState.Camp && RunSession.CanEditInventory;
            bool delete = camp && !_relics && !Dirty;
            ButtonAt("Scope").gameObject.SetActive(!_relics);
            ButtonAt("Delete").gameObject.SetActive(delete);
            Label(_panel, "Delete/Text", _deleting ? "退出删牌" : "永久删牌");
            _panel.Find("Footer").gameObject.SetActive(!service && !delete);
            Label(_panel, "Service/Text", _relics ? "医师药箱 · 选择队员" :
                RunSession.FreeUpgradePending ? "铁匠铺 · 首次免费" : $"铁匠铺 · {RunSession.UpgradeCost} 财富");
            ButtonAt("Service").interactable = _relics || RunSession.Wealth >= RunSession.UpgradeCost;
            Label(_panel, "Close/Text", Dirty ? "取消调整" : "关闭");
            ButtonAt("Apply").gameObject.SetActive(RunSession.CanEditInventory && !_deleting);
            ButtonAt("Apply").interactable = Dirty;
            ButtonAt("Apply").image.color = Dirty ? Selected : Normal;

            foreach (var slot in _slots) slot.gameObject.SetActive(_relics);
            if (_relics) RenderRelics();
            else RenderDeck();
            if (!string.IsNullOrEmpty(_notice)) Label(_panel, "Hint", _notice);
            AccessibilityInputController.Instance?.RefreshModalScope(gameObject);
        }

        private void SetFilters(string[] names, IEnumerable<string> groups)
        {
            var counts = groups.ToLookup(group => group);
            for (int i = 0; i < _filters.Length; i++)
            {
                var button = _filters[i];
                button.gameObject.SetActive(i < names.Length);
                if (i >= names.Length) continue;
                int count = i == 0 ? counts.Sum(group => group.Count()) : counts[names[i]].Count();
                button.interactable = count > 0;
                button.image.color = i == _filter ? Selected : Normal;
                Label(button.transform, "Text", names[i] + "  " + count);
            }
        }

        private void RenderDeck()
        {
            var deck = RunSession.CampaignDeck;
            var reserve = deck == null ? new List<string>() : new List<string>(deck.Cards);
            foreach (var id in _active) reserve.Remove(id);
            var ids = _scope == 1 ? _active : _scope == 2 ? reserve : deck?.Cards ?? new List<string>();
            var cards = ids.Select(CardCatalog.ForCampaign).ToList();
            Label(_panel, "Scope/Text", _scope == 0 ? "范围 · 全部" : _scope == 1 ? "范围 · 出战" : "范围 · 备用");
            if (_filter != 0 && !cards.Any(c => c.RoleName == CardFilters[_filter])) _filter = 0;
            SetFilters(CardFilters, cards.Select(c => c.RoleName));
            var groups = cards.GroupBy(c => c.Id).Where(g => _filter == 0 || g.First().RoleName == CardFilters[_filter]);
            if (_sort == 1) groups = groups.OrderBy(g => g.First().Cost);
            if (_sort == 2) groups = groups.OrderByDescending(g => g.First().Cost);
            var visible = groups.ToList();
            var average = _active.Count == 0 ? 0 : _active.Average(id => CardCatalog.Find(id).Cost);
            Label(_panel, "Summary", $"共 {deck?.Count ?? 0} / {GameStartParameters.MaxDeckSize} 张    ·    出战 {_active.Count}/{Rules.ActiveLimit}    ·    备用 {reserve.Count}/{Rules.ReserveLimit}    ·    平均费用 {average:0.0}");
            Label(_panel, "Sort/Text", "排序 · " + SortNames[_sort]);
            var battle = CombatManager.Deck;
            string hint = RunSession.CurrentState == GameState.Combat && battle != null
                ? $"本场战斗    手牌 {battle.HandSize}/{GameStartParameters.MaxHandSize}    抽牌堆 {battle.DrawPileCount}    弃牌堆 {battle.DiscardPileCount}    耗尽 {battle.ExhaustedCount}"
                : RunSession.CanEditInventory
                    ? $"出战 {GameStartParameters.MinDeckSize} 至 {Rules.ActiveLimit} 张。新卡优先出战，同名上限 {Rules.CopyLimit} 张（初始牌除外）。可先移出再加入，确认后保存。"
                    : "当前仅可查看，回到地图或营地后可调整出战。";
            if (_deleting)
                hint = $"永久删牌 · 每张 {Rules.DeletePrice} 财富，当前 {RunSession.Wealth}。至少保留 {GameStartParameters.MinDeckSize} 张，同名优先删备用。";
            else if (Dirty) hint = CampaignDeck.ValidateActive(deck.Cards, _active) ?? "调整尚未保存。确认会同时保存牌组和遗物，取消放弃全部调整。";
            Label(_panel, "Hint", hint);
            Label(_panel, "Footer", Dirty ? "关闭或 Esc 放弃两页的修改。" : "只抽出战牌，排序不影响战斗。");
            SetPage(visible.Count, _scope == 2 ? "暂无备用牌" : "暂无卡牌");
            for (int i = 0; i < PageSize && _page * PageSize + i < visible.Count; i++)
            {
                var group = visible[_page * PageSize + i];
                var card = group.First();
                int count = _active.Count(id => id == card.Id);
                int spare = reserve.Count(id => id == card.Id);
                string status = card.RoleName + " · " + card.RarityName;
                if (CampaignDeck.IsInitialLockedCard(card.Id)) status += " · 初始";
                if (deck.UpgradedCards.Contains(card.Id)) status += " · 已升级";
                SetRow(_rows[i], card.Cost.ToString(), "能量", card.DisplayName + " ×" + group.Count(),
                    status, $"<color=#E9BD5A>出战 {count}   备用 {spare}</color>\n" + card.EffectText, RoleColor(card.RoleName));
                var id = card.Id;
                RowButton(i, "Add", _deleting ? "永久删除" : "加入出战",
                    _deleting ? deck.Count > GameStartParameters.MinDeckSize && RunSession.Wealth >= Rules.DeletePrice : spare > 0,
                    () =>
                    {
                        if (_deleting)
                        {
                            RequestDelete(id);
                            return;
                        }
                        _active.Add(id);
                        DraftChanged();
                    });
                RowButton(i, "Remove", "移至备用", count > 0, () =>
                {
                    _active.Remove(id);
                    DraftChanged();
                }, !_deleting);
            }
        }

        private void RowButton(int index, string name, string caption, bool enabled,
            UnityEngine.Events.UnityAction action, bool show = true)
        {
            var button = _rows[index].Find(name).GetComponent<Button>();
            button.gameObject.SetActive(show && RunSession.CanEditInventory);
            button.interactable = enabled;
            button.image.color = enabled ? Selected : Normal;
            Label(button.transform, "Text", caption);
            button.onClick.RemoveAllListeners();
            if (action != null) button.onClick.AddListener(action);
        }

        private void DraftChanged()
        {
            _notice = null;
            Refresh();
        }

        private void RenderRelics()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                bool filled = i < _equipped.Count;
                _slots[i].interactable = filled && RunSession.CanEditInventory;
                _slots[i].image.color = filled ? Selected : Normal;
                string title = filled ? RelicCatalog.Find(_equipped[i]).DisplayName
                    : i < RunSession.RelicSlots ? "空槽" : "未解锁";
                Label(_slots[i].transform, "Text", $"{i + 1}  ·  {title}" + (_slots[i].interactable ? "  卸下" : ""));
            }
            var owned = RunSession.Relics.Select(RelicCatalog.Find).Where(r => r != null).ToList();
            SetFilters(RelicFilters, owned.Select(Group));
            var visible = owned.Where(r => _filter == 0 || Group(r) == RelicFilters[_filter]).ToList();
            string unlocked = RunSession.GrasslandBossDefeated ? "全部槽位已解锁" : "击败草原首领解锁第 " + Rules.UnlockedSlots + " 槽";
            Label(_panel, "Summary", $"持有 {owned.Count} 件    ·    已装备 {_equipped.Count}/{RunSession.RelicSlots}    ·    {unlocked}");
            Label(_panel, "Hint", !RunSession.CanEditInventory ? "当前仅可查看，回到地图或营地后可换装。" :
                Dirty ? "确认会同时保存牌组和遗物。换装不重置区域使用次数。" :
                "只有装备的遗物生效。槽满时先卸下再装备，换装不重置次数。医师药箱在营地使用。");
            Label(_panel, "Footer", RunSession.RelicClinicAvailable && RunSession.CurrentState == GameState.Camp && !Dirty
                ? "暂无队员需要治疗，药箱次数已保留。" : $"重复获得时转为 {Rules.DuplicateWealth} 财富。");
            SetPage(visible.Count, "尚未获得遗物\n可通过旅途事件、精英战和首领战获得。");
            for (int i = 0; i < PageSize && _page * PageSize + i < visible.Count; i++)
            {
                var relic = visible[_page * PageSize + i];
                bool equipped = _equipped.Contains(relic.Id);
                SetRow(_rows[i], relic.DisplayName.Substring(0, 1), equipped ? "已装备" : "收藏", relic.DisplayName,
                    equipped ? RelicStatus(relic.Id) : "未生效", Group(relic) + " · " + relic.EffectText,
                    equipped ? new Color32(221, 181, 116, 255) : Normal);
                RowButton(i, "Add", equipped ? "卸下" : "装备", equipped || _equipped.Count < RunSession.RelicSlots, () =>
                {
                    if (!_equipped.Remove(relic.Id)) _equipped.Add(relic.Id);
                    DraftChanged();
                });
                RowButton(i, "Remove", "", false, null, false);
            }
        }

        private void SetPage(int count, string emptyText)
        {
            int pages = Mathf.Max(1, (count + PageSize - 1) / PageSize);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            ButtonAt("Prev").interactable = _page > 0;
            ButtonAt("Next").interactable = _page + 1 < pages;
            Label(_panel, "Page", $"{_page + 1} / {pages}");
            Label(_panel, "Empty", count == 0 ? emptyText : "");
            for (int i = 0; i < PageSize; i++)
                _rows[i].gameObject.SetActive(_page * PageSize + i < count);
        }

        private static string Group(RelicDef relic)
        {
            switch (relic.Id)
            {
                case "R03": case "R06": case "R07": case "R08": return "战斗";
                default: return "探索";
            }
        }

        private static string RelicStatus(string id)
        {
            bool combat = RunSession.CurrentState == GameState.Combat;
            switch (id)
            {
                case "R02": return RunSession.RelicCampFoodUsed ? "本区域已触发" : "下次入营触发";
                case "R03": return combat ? "本场已触发" : "开战时触发";
                case "R04":
                    if (RunSession.RelicClinicUsed) return "本区域已使用";
                    if (!RunSession.IsEquipped(id)) return "待确认装备";
                    return RunSession.CurrentState == GameState.Camp && !RunSession.CanUseRelicClinic
                        ? "暂无治疗目标" : "本区域可用";
                case "R05": return RunSession.RelicEventWealthUsed ? "本区域已触发" : "本区域待触发";
                case "R06": return !combat ? "每场战斗一次" : CombatManager.RelicWolfUsedThisCombat ? "本场已触发" : "本场待触发";
                case "R07": return !combat ? "每场战斗一次" : CombatManager.RelicFlagUsedThisCombat ? "本场已触发" : "本场待触发";
                case "R08": return combat && CombatManager.CurrentEncounterType == EncounterConfig.EncounterType.Boss
                    ? "本场已触发" : "首领战触发";
                default: return "持续生效";
            }
        }

        private static Color RoleColor(string role)
        {
            switch (role)
            {
                case "攻击": return new Color32(230, 115, 101, 255);
                case "防御": return new Color32(111, 170, 236, 255);
                case "策略": return new Color32(177, 139, 222, 255);
                case "战术": return new Color32(230, 187, 102, 255);
                default: return new Color32(97, 202, 162, 255);
            }
        }

        private static void SetRow(Transform row, string value, string unit, string name, string status, string effect, Color stripe)
        {
            Label(row, "Value", value);
            Label(row, "Unit", unit);
            Label(row, "Name", name);
            Label(row, "Status", status);
            Label(row, "Effect", effect);
            row.Find("Stripe").GetComponent<Image>().color = stripe;
        }

        private Button ButtonAt(string path) => _panel.Find(path).GetComponent<Button>();

        private static void Label(Transform root, string path, string text)
        {
            root.Find(path).GetComponent<TMP_Text>().text = text;
        }
    }
}

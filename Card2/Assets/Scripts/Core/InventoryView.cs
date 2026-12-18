using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>战役牌组与遗物的浏览窗口。筛选、排序和翻页仅作用于展示副本。</summary>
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
        private bool _relics;
        private int _filter;
        private int _sort;
        private int _page;
        private Action<bool> _openService;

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

            var item = _panel.Find("Items/Item");
            for (int i = 0; i < PageSize; i++)
            {
                var row = (RectTransform)Instantiate(item, item.parent);
                row.name = "Item" + (i + 1);
                row.anchoredPosition = new Vector2(i % 2 * 704, -(i / 2) * 140);
                _rows[i] = row;
            }
        }

        public void Show(bool relics, Action<bool> openService)
        {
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
            _relics = relics;
            _filter = 0;
            _page = 0;
            Refresh();
        }

        private bool ServiceAvailable()
        {
            if (RunSession.CurrentState != GameState.Camp) return false;
            if (_relics) return RunSession.CanUseRelicClinic;
            var deck = RunSession.CampaignDeck;
            return RunSession.FreeUpgradePending && deck != null && deck.Cards.Any(id => !deck.UpgradedCards.Contains(id));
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
            _panel.Find("Footer").gameObject.SetActive(!service);
            Label(_panel, "Service/Text", _relics ? "医师药箱 · 选择队员" : "铁匠铺 · 选择升级卡牌");

            if (_relics) RenderRelics();
            else RenderDeck();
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
            var cards = deck == null ? new List<CardDef>() : deck.Cards.Select(CardCatalog.Find).ToList();
            SetFilters(CardFilters, cards.Select(c => c.RoleName));
            var groups = cards.GroupBy(c => c.Id).Where(g => _filter == 0 || g.First().RoleName == CardFilters[_filter]);
            if (_sort == 1) groups = groups.OrderBy(g => g.First().Cost);
            if (_sort == 2) groups = groups.OrderByDescending(g => g.First().Cost);
            var visible = groups.ToList();
            int upgraded = cards.Count(c => deck.UpgradedCards.Contains(c.Id));
            Label(_panel, "Summary", $"共 {cards.Count} / {GameStartParameters.MaxDeckSize} 张    ·    已升级 {upgraded} 张");
            Label(_panel, "Sort/Text", "排序 · " + SortNames[_sort]);
            var battle = CombatManager.Deck;
            string hint = RunSession.CurrentState == GameState.Combat && battle != null
                ? $"本场战斗    手牌 {battle.HandSize}/{GameStartParameters.MaxHandSize}    抽牌堆 {battle.DrawPileCount}    弃牌堆 {battle.DiscardPileCount}    耗尽 {battle.ExhaustedCount}    ·    下方展示完整战役牌组"
                : "同名卡合并显示。排序不会改变抽牌顺序。可通过事件移除非初始卡，或在事件和铁匠铺升级卡牌。";
            Label(_panel, "Hint", hint);
            Label(_panel, "Footer", RunSession.FreeUpgradePending ? "铁匠铺有一次升级机会，入营后可用。" : "初始卡无法通过事件移除。");
            SetPage(visible.Count, "暂无战役卡牌");
            for (int i = 0; i < PageSize && _page * PageSize + i < visible.Count; i++)
            {
                var group = visible[_page * PageSize + i];
                var card = group.First();
                string status = card.RoleName + " · " + card.RarityName;
                if (CampaignDeck.IsInitialLockedCard(card.Id)) status += " · 初始";
                if (deck.UpgradedCards.Contains(card.Id)) status += " · 已升级";
                SetRow(_rows[i], card.Cost.ToString(), "能量", card.DisplayName + " ×" + group.Count(),
                    status, card.EffectText, RoleColor(card.RoleName));
            }
        }

        private void RenderRelics()
        {
            var owned = RunSession.Relics.Select(RelicCatalog.Find).Where(r => r != null).ToList();
            SetFilters(RelicFilters, owned.Select(Group));
            var visible = owned.Where(r => _filter == 0 || Group(r) == RelicFilters[_filter]).ToList();
            Label(_panel, "Summary", $"持有 {owned.Count} 件    ·    {RunSession.RegionDisplayName()}");
            Label(_panel, "Hint", "遗物获得后自动生效。医师药箱需要在营地选择一名队员使用。");
            Label(_panel, "Footer", RunSession.RelicClinicAvailable && RunSession.CurrentState == GameState.Camp
                ? "暂无队员需要治疗，药箱次数已保留。" : "每件遗物只能持有一件。");
            SetPage(visible.Count, "尚未获得遗物\n可通过旅途事件、精英战和首领战获得。");
            for (int i = 0; i < PageSize && _page * PageSize + i < visible.Count; i++)
            {
                var relic = visible[_page * PageSize + i];
                SetRow(_rows[i], relic.DisplayName.Substring(0, 1), Group(relic), relic.DisplayName,
                    RelicStatus(relic.Id), relic.EffectText, new Color32(221, 181, 116, 255));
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
                    if (!RunSession.RelicClinicAvailable) return "本区域已使用";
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

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    public sealed class FormationView : MonoBehaviour
    {
        [Serializable]
        private class MemberArt
        {
            public string Id;
            public Sprite Portrait;
            public Sprite ReservePortrait;
            public Sprite RoleIcon;
        }

        private const int PageSize = 5;
        [SerializeField] private MemberArt[] _art;
        private readonly List<string> _reserve = new List<string>();
        private List<string> _draft;
        private RectTransform _panel;
        private FormationCard[] _slots;
        private FormationCard[] _rows;
        private int _page;
        private string _selected;
        private string _newPartnerId;
        private bool _swapping;
        private bool _editable;
        private Action _onApplied;

        private void Awake()
        {
            _panel = (RectTransform)transform.Find("Panel");
            _slots = CreateCards("Active/Slot", GameStartParameters.MaxPartySize, 265);
            _rows = CreateCards("Reserve/Row", PageSize, 216);
            ButtonAt("Close").onClick.AddListener(Close);
            ButtonAt("Cancel").onClick.AddListener(Close);
            ButtonAt("Apply").onClick.AddListener(Apply);
            ButtonAt("Previous").onClick.AddListener(() => ChangePage(-1));
            ButtonAt("Next").onClick.AddListener(() => ChangePage(1));
            ButtonAt("Detail/Swap").onClick.AddListener(() =>
            {
                _swapping = !_swapping;
                Refresh();
            });
            ButtonAt("Detail/Toggle").onClick.AddListener(ToggleMember);
        }

        private FormationCard[] CreateCards(string path, int count, int step)
        {
            var template = _panel.Find(path).GetComponent<FormationCard>();
            var cards = new FormationCard[count];
            for (int i = 0; i < count; i++)
            {
                var card = Instantiate(template, template.transform.parent);
                card.name = template.name + (i + 1);
                ((RectTransform)card.transform).anchoredPosition = Vector2.right * (i * step);
                cards[i] = card;
            }
            return cards;
        }

        public void Show(string newPartnerId, Action onApplied)
        {
            _draft = PartnerRoster.FormationIds();
            _newPartnerId = newPartnerId;
            _onApplied = onApplied;
            _editable = RunSession.CanEditFormation;
            _swapping = false;
            _page = 0;
            _selected = newPartnerId ?? _draft[0];
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            OnRectTransformDimensionsChange();
            Label(_panel, "Location", RunSession.RegionDisplayName() +
                (RunSession.CurrentState == GameState.Camp ? "营地" : "旅途"));
            Label(_panel, "Cancel/Text", _editable ? "取消" : "关闭");
            Label(_panel, "Hint", _editable ? "拖动上阵卡牌调整站位" : "当前仅可查看队伍");
            Label(_panel, "Mode", _editable ? "编队不消耗营地行动" : "可在地图或营地调整编队");
            Visible(_panel, "Apply", _editable);
            Refresh();
            AccessibilityInputController.Instance?.PushModal(gameObject, ButtonAt("Cancel"), Cancel, "Esc 取消");
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_panel == null) return;
            var bounds = ((RectTransform)transform).rect;
            _panel.localScale = Vector3.one * Mathf.Min(bounds.width / _panel.rect.width, bounds.height / _panel.rect.height);
        }

        private bool Cancel()
        {
            if (_swapping)
            {
                _swapping = false;
                Refresh();
            }
            else Close();
            return true;
        }

        public void Close()
        {
            if (!gameObject.activeSelf) return;
            gameObject.SetActive(false);
            AccessibilityInputController.Instance?.PopModal(gameObject);
        }

        private void Apply()
        {
            if (!RunSession.TryApplyFormation(_draft, out string message))
            {
                Label(_panel, "Notice", message);
                return;
            }
            Close();
            _onApplied?.Invoke();
        }

        internal void SelectMember(string id)
        {
            if (id == null) return;
            if (_swapping)
            {
                Swap(_selected, id);
                return;
            }
            _selected = id;
            Refresh();
        }

        internal void Swap(string from, string to)
        {
            int a = _draft.IndexOf(from);
            int b = _draft.IndexOf(to);
            if (!_editable || a < 0 || b < 0) return;
            _draft[a] = to;
            _draft[b] = from;
            _selected = from;
            _swapping = false;
            Refresh();
        }

        private void ToggleMember()
        {
            var partner = PartnerRoster.Find(_selected);
            if (!_editable || partner == null || !partner.IsAlive || _swapping) return;
            if (_draft.Contains(_selected)) _draft.Remove(_selected);
            else if (_draft.Count < GameStartParameters.MaxPartySize) _draft.Add(_selected);
            Refresh();
        }

        private void ChangePage(int step)
        {
            int first = (_page + step) * PageSize;
            if (first < 0 || first >= _reserve.Count || _swapping) return;
            SelectMember(_reserve[first]);
        }

        private void Refresh()
        {
            _reserve.Clear();
            foreach (var p in PartnerRoster.All)
                if (p.IsRecruited && !_draft.Contains(p.Def.Id)) _reserve.Add(p.Def.Id);

            int last = Mathf.Max(0, (_reserve.Count - 1) / PageSize);
            int index = _reserve.IndexOf(_selected);
            _page = index >= 0 ? index / PageSize : Mathf.Min(last, _page);
            ButtonAt("Previous").interactable = _page > 0 && !_swapping;
            ButtonAt("Next").interactable = _page < last && !_swapping;
            Label(_panel, "ActiveTitle", $"上阵队伍  {_draft.Count}/{GameStartParameters.MaxPartySize}");
            Label(_panel, "BenchTitle", $"后备伙伴  {_reserve.Count}");
            Label(_panel, "Page", last == 0 ? "" : $"{_page + 1}/{last + 1}");
            Visible(_panel, "Empty", _reserve.Count == 0);
            bool front = true;
            for (int i = 0; i < _slots.Length; i++)
            {
                var card = _slots[i];
                string id = i < _draft.Count ? _draft[i] : null;
                card.gameObject.SetActive(true);
                Visible(card.transform, "Empty", id == null);
                Visible(card.transform, "Member", id != null);
                card.GetComponent<Button>().interactable = id != null;
                card.CanDrag = id != null && _editable && !_swapping;
                card.MemberId = id;
                if (id == null) continue;
                bool alive = ShowMember(card, true);
                var member = card.transform.Find("Member");
                Label(member, "Number", (i + 1).ToString());
                Label(member, "Position", front && alive ? "前排" : "上阵");
                Visible(member, "Front", front && alive);
                member.Find("Position").GetComponent<TMP_Text>().color = front && alive
                    ? new Color32(42, 29, 12, 255) : new Color32(246, 222, 181, 255);
                if (alive) front = false;
            }

            for (int i = 0; i < PageSize; i++)
            {
                int pos = _page * PageSize + i;
                var card = _rows[i];
                card.gameObject.SetActive(pos < _reserve.Count);
                if (pos >= _reserve.Count) continue;
                card.MemberId = _reserve[pos];
                card.GetComponent<Button>().interactable = !_swapping;
                ShowMember(card, false);
            }

            bool full = _draft.Count == GameStartParameters.MaxPartySize;
            string notice = "";
            if (_swapping) notice = "选择另一名上阵队员交换位置";
            else if (!_editable) notice = "当前仅可查看";
            else if (full && _reserve.Count > 0) notice = "队伍已满，请先下阵一名伙伴";
            else if (_newPartnerId != null && _reserve.Contains(_newPartnerId))
                notice = PartnerRoster.Find(_newPartnerId).Def.DisplayName + " 已加入后备";
            Label(_panel, "Notice", notice);
            AccessibilityInputController.Instance?.RefreshModalScope(gameObject);
        }

        private bool ShowMember(FormationCard card, bool active)
        {
            string id = card.MemberId;
            var p = PartnerRoster.Find(id);
            var unit = active && RunSession.CurrentState == GameState.Combat
                ? CombatManager.PlayerTeam?.Find(u => u.Id == id) : null;
            int hp = unit?.CurrentHp ?? p?.CurrentHp ?? RunSession.PlayerHp;
            int max = unit?.EffectiveMaxHp ?? p?.EffectiveMaxHp ?? RunSession.PlayerMaxHp;
            string displayName = p?.Def.DisplayName ?? "旅人";
            var member = card.transform.Find("Member");
            var art = Array.Find(_art, a => a.Id == id);
            var portrait = member.Find("Crop/Portrait").GetComponent<Image>();
            portrait.sprite = !active && art.ReservePortrait != null ? art.ReservePortrait : art.Portrait;
            portrait.color = hp > 0 ? Color.white : Color.gray;
            var area = ((RectTransform)portrait.transform.parent).rect;
            Vector2 size = portrait.sprite.rect.size;
            portrait.rectTransform.sizeDelta = size * Mathf.Max(area.width / size.x, area.height / size.y);
            member.Find("Icon").GetComponent<Image>().sprite = art.RoleIcon;
            Label(member, "Name", displayName);
            if (active) Label(member, "Role", p?.Def.Role ?? "必上阵");
            Visible(member, "New", id == _newPartnerId);
            Visible(member, "Selected", id == _selected);
            Meter(member, "Health", hp, max);
            if (hp <= 0) Label(member, "Health/Value", "阵亡");
            if (id != _selected) return hp > 0;

            var detail = _panel.Find("Detail");
            Label(detail, "Name", displayName);
            Label(detail, "Role", p == null ? "主角  ·  必上阵" : p.Def.Trait + "  ·  " + p.Def.Role);
            Meter(detail, "Health", hp, max);
            Visible(detail, "Loyalty", p != null);
            Visible(detail, "Required", p == null);
            if (p != null) Meter(detail, "Loyalty", p.Loyalty, 100);
            int fatigue = unit?.Fatigue ?? p?.Fatigue ?? RunSession.PlayerFatigue;
            int disease = unit?.Disease ?? p?.Disease ?? RunSession.PlayerDisease;
            var states = new List<string>();
            if (fatigue > 0) states.Add($"疲劳 ×{fatigue}");
            if (disease > 0) states.Add($"疾病 ×{disease}");
            if (unit != null && unit.Bleed > 0) states.Add($"流血 ×{unit.Bleed}");
            Label(detail, "Status", hp <= 0 ? "已阵亡" : states.Count == 0 ? "状态良好" : string.Join("   ", states));
            Label(detail, "Trait", p?.Def.Trait ?? "旅人");
            Label(detail, "Effect", p?.Def.PassiveText ?? "可自由换位，也可独自出战。");
            detail.Find("Emblem").GetComponent<Image>().sprite = art.RoleIcon;
            Visible(detail, "Swap", _editable && active);
            SetEnabled("Detail/Swap", _draft.Count > 1);
            Label(detail, "Swap/Text", _swapping ? "取消换位" : "换位");
            Visible(detail, "Toggle", _editable && p != null);
            SetEnabled("Detail/Toggle", hp > 0 && !_swapping &&
                (active || _draft.Count < GameStartParameters.MaxPartySize));
            Label(detail, "Toggle/Text", active ? "下阵" : "上阵");
            detail.Find("Toggle/Arrow").localScale = new Vector3(1, active ? 1 : -1, 1);
            return hp > 0;
        }

        private static void Meter(Transform parent, string path, int value, int max)
        {
            var meter = parent.Find(path);
            Label(meter, "Value", $"{value}/{max}");
            meter.Find("Fill").GetComponent<Image>().fillAmount = Mathf.Clamp01((float)value / max);
        }

        private static void Label(Transform parent, string path, string value)
        {
            parent.Find(path).GetComponent<TMP_Text>().text = value;
        }

        private static void Visible(Transform parent, string path, bool visible)
        {
            parent.Find(path).gameObject.SetActive(visible);
        }

        private void SetEnabled(string path, bool enabled)
        {
            var button = ButtonAt(path);
            button.interactable = enabled;
            button.GetComponent<CanvasGroup>().alpha = enabled ? 1 : 0.45f;
        }

        private Button ButtonAt(string path)
        {
            return _panel.Find(path).GetComponent<Button>();
        }
    }
}

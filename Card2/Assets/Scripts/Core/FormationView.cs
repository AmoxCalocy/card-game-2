using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    public sealed class FormationView : MonoBehaviour
    {
        private readonly List<Transform> _slots = new List<Transform>();
        private readonly List<Transform> _rows = new List<Transform>();
        private readonly List<string> _reserve = new List<string>();
        private List<string> _draft;
        private Transform _panel;
        private Button _apply;
        private Button _cancel;
        private bool _editable;
        private string _newPartnerId;
        private Action _onApplied;

        private void Awake()
        {
            _panel = transform.Find("Panel");
            _cancel = ButtonAt(_panel, "Cancel");
            _apply = ButtonAt(_panel, "Apply");
            _cancel.onClick.AddListener(Close);
            _apply.onClick.AddListener(Apply);

            var slot = _panel.Find("Active/Slot");
            for (int i = 0; i < GameStartParameters.MaxPartySize; i++)
            {
                int index = i;
                var row = CopyRow(slot, i, 146);
                _slots.Add(row);
                ButtonAt(row, "Earlier").onClick.AddListener(() => Move(index, -1));
                ButtonAt(row, "Later").onClick.AddListener(() => Move(index, 1));
                ButtonAt(row, "Bench").onClick.AddListener(() =>
                {
                    _draft.RemoveAt(index);
                    RefreshRows();
                });
            }

            var reserve = _panel.Find("Reserve/Row");
            for (int i = 0; i < PartnerRoster.All.Count; i++)
            {
                int index = i;
                var row = CopyRow(reserve, i, 73);
                _rows.Add(row);
                ButtonAt(row, "Deploy").onClick.AddListener(() =>
                {
                    _draft.Add(_reserve[index]);
                    RefreshRows();
                });
            }
        }

        private static Transform CopyRow(Transform template, int index, int spacing)
        {
            var row = (RectTransform)Instantiate(template, template.parent);
            row.name = template.name + (index + 1);
            row.anchoredPosition = Vector2.down * (index * spacing);
            return row;
        }

        public void Show(string newPartnerId, Action onApplied)
        {
            _draft = PartnerRoster.FormationIds();
            _newPartnerId = newPartnerId;
            _onApplied = onApplied;
            _editable = RunSession.CanEditFormation;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            FitPanel();
            _apply.gameObject.SetActive(_editable);
            Label(_cancel.transform, "Text", _editable ? "取消" : "关闭");
            Label(_panel, "Mode", _editable ? "确认后生效" : "仅查看 · 可在地图或营地调整");
            RefreshRows();
            AccessibilityInputController.Instance?.PushModal(gameObject, _cancel,
                () => { Close(); return true; }, _editable ? "确认编成后生效，Esc 取消修改。" : "Esc 关闭队伍。");
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_panel != null) FitPanel();
        }

        private void FitPanel()
        {
            var bounds = ((RectTransform)transform).rect;
            var panel = ((RectTransform)_panel).rect;
            float scale = Mathf.Min(1f, bounds.width / panel.width, bounds.height / panel.height);
            _panel.localScale = Vector3.one * scale;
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

        private void Move(int index, int offset)
        {
            string id = _draft[index];
            _draft.RemoveAt(index);
            _draft.Insert(index + offset, id);
            RefreshRows();
        }

        private void RefreshRows()
        {
            bool full = _draft.Count >= GameStartParameters.MaxPartySize;
            _reserve.Clear();
            foreach (var p in PartnerRoster.All)
                if (p.IsRecruited && !_draft.Contains(p.Def.Id)) _reserve.Add(p.Def.Id);

            Label(_panel, "ActiveTitle", $"出战顺序    {_draft.Count} / {GameStartParameters.MaxPartySize}");
            Label(_panel, "BenchTitle", $"后备队员    {_reserve.Count}");
            _panel.Find("Empty").gameObject.SetActive(_reserve.Count == 0);
            bool front = true;
            for (int i = 0; i < _slots.Count; i++)
            {
                var row = _slots[i];
                row.gameObject.SetActive(i < _draft.Count);
                if (i >= _draft.Count) continue;
                string id = _draft[i];
                bool alive = ShowMember(row, id, true);
                Label(row, "Position", front && alive ? "前排" : (i + 1).ToString("00"));
                row.Find("Stripe").GetComponent<Image>().color = front && alive
                    ? new Color(0.93f, 0.73f, 0.41f) : new Color(0.40f, 0.52f, 0.65f);
                if (alive) front = false;
                SetAction(row, "Earlier", _editable, i > 0);
                SetAction(row, "Later", _editable, i < _draft.Count - 1);
                SetAction(row, "Bench", _editable && id != PartnerRoster.PlayerId, true);
                row.Find("Required").gameObject.SetActive(id == PartnerRoster.PlayerId);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                row.gameObject.SetActive(i < _reserve.Count);
                if (i >= _reserve.Count) continue;
                bool alive = ShowMember(row, _reserve[i], false);
                SetAction(row, "Deploy", _editable && alive, !full);
            }

            string notice = _editable ? "上阵和换位不消耗营地行动。" : "战斗、事件和奖励结算期间不能换位。";
            if (_editable && full && _reserve.Count > 0) notice = "队伍已满，请先让一名伙伴下阵。";
            if (_newPartnerId != null)
            {
                string state = _draft.Contains(_newPartnerId) ? " 已排入出战队伍。" : " 已加入后备，可选择上阵。";
                notice = PartnerRoster.Find(_newPartnerId).Def.DisplayName + state + "  " + notice;
            }
            Label(_panel, "Notice", notice);
            AccessibilityInputController.Instance?.RefreshModalScope(gameObject);
        }

        private bool ShowMember(Transform row, string id, bool active)
        {
            bool player = id == PartnerRoster.PlayerId;
            var p = player ? null : PartnerRoster.Find(id);
            var unit = active && RunSession.CurrentState == GameState.Combat
                ? CombatManager.PlayerTeam?.Find(u => u.Id == id) : null;
            int hp = unit?.CurrentHp ?? p?.CurrentHp ?? RunSession.PlayerHp;
            int max = unit?.EffectiveMaxHp ?? p?.EffectiveMaxHp ?? RunSession.PlayerMaxHp;
            int fatigue = unit?.Fatigue ?? p?.Fatigue ?? RunSession.PlayerFatigue;
            int disease = unit?.Disease ?? p?.Disease ?? RunSession.PlayerDisease;
            string name = player ? "旅人" : p.Def.DisplayName;
            Label(row, "Name", id == _newPartnerId ? name + " · 新" : name);
            Label(row, "Role", player ? "主角" : p.Def.Role + " · " + p.Def.Trait);
            Label(row, "Health", hp > 0 ? $"生命 {hp}/{max}" : "阵亡");
            Label(row, "Status", $"疲劳 {fatigue}   疾病 {disease}" + (player ? "" : $"   忠诚 {p.Loyalty}"));
            if (active)
            {
                var track = (RectTransform)row.Find("Track");
                var fill = (RectTransform)track.Find("Fill");
                fill.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, track.rect.width * Mathf.Clamp01((float)hp / max));
            }
            return hp > 0;
        }

        private static void Label(Transform row, string path, string value)
        {
            row.Find(path).GetComponent<TMP_Text>().text = value;
        }

        private static Button ButtonAt(Transform row, string path)
        {
            return row.Find(path).GetComponent<Button>();
        }

        private static void SetAction(Transform row, string path, bool visible, bool enabled)
        {
            var button = ButtonAt(row, path);
            button.gameObject.SetActive(visible);
            button.interactable = enabled;
        }
    }
}

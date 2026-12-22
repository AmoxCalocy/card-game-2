using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OneJourney.Core
{
    [RequireComponent(typeof(Button))]
    public sealed class RelicTile : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal string Id { get; private set; }
        internal int Slot { get; private set; }
        private RelicPanelView _panel;
        private Image _icon;
        private Image _preview;

        internal void Initialize(RelicPanelView panel, int slot)
        {
            _panel = panel;
            Slot = slot;
            _icon = transform.Find("Icon").GetComponent<Image>();
            GetComponent<Button>().onClick.AddListener(() => _panel.Select(this));
        }

        internal void Bind(string id, Sprite sprite, bool selected)
        {
            Id = id;
            _icon.sprite = sprite;
            _icon.enabled = sprite != null;
            transform.Find("Selected").gameObject.SetActive(selected);
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (!RunSession.CanEditInventory || Id == null || data.button != PointerEventData.InputButton.Left) return;
            data.eligibleForClick = false;
            _preview = Instantiate(_icon, _panel.transform);
            _preview.enabled = true;
            _preview.raycastTarget = false;
            _preview.rectTransform.pivot = Vector2.one * 0.5f;
            _preview.rectTransform.sizeDelta = new Vector2(135, 110);
            _preview.color = new Color(1, 1, 1, 0.86f);
            OnDrag(data);
        }

        public void OnDrag(PointerEventData data)
        {
            if (_preview == null) return;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)_panel.transform,
                data.position, data.pressEventCamera, out var point))
                _preview.transform.position = point;
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (_preview == null) return;
            ClearPreview();
            var hit = data.pointerCurrentRaycast.gameObject;
            if (hit != null) _panel.Drop(this, hit.transform);
        }

        private void OnDisable()
        {
            ClearPreview();
        }

        private void ClearPreview()
        {
            if (_preview != null) Destroy(_preview.gameObject);
            _preview = null;
        }
    }
}

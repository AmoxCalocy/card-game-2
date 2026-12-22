using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OneJourney.Core
{
    [RequireComponent(typeof(Button))]
    public sealed class DeckCardTile : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal bool ActiveSide { get; private set; }
        internal int Index { get; set; }
        private DeckPanelView _panel;
        private RectTransform _preview;

        internal void Initialize(DeckPanelView panel, bool active)
        {
            _panel = panel;
            ActiveSide = active;
            GetComponent<Button>().onClick.AddListener(() => _panel.Select(this));
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (!RunSession.CanEditInventory || data.button != PointerEventData.InputButton.Left) return;
            data.eligibleForClick = false;
            _preview = (RectTransform)Instantiate(transform.Find("Face"), _panel.transform);
            _preview.pivot = Vector2.one * 0.5f;
            var group = _preview.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0.88f;
            OnDrag(data);
        }

        public void OnDrag(PointerEventData data)
        {
            if (_preview == null) return;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)_panel.transform,
                data.position, data.pressEventCamera, out Vector3 point))
                _preview.position = point;
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (_preview == null) return;
            ClearPreview();
            var target = data.pointerCurrentRaycast.gameObject;
            if (target != null) _panel.Drop(this, target.transform);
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

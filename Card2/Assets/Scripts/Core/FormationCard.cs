using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OneJourney.Core
{
    [RequireComponent(typeof(CanvasGroup), typeof(Button))]
    public sealed class FormationCard : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal string MemberId { get; set; }
        internal bool CanDrag { get; set; }
        private FormationView _view;
        private Vector3 _origin;
        private Vector3 _pressPoint;
        private int _sibling;
        private bool _dragging;

        private void Awake()
        {
            _view = GetComponentInParent<FormationView>();
            GetComponent<Button>().onClick.AddListener(() => _view.SelectMember(MemberId));
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (!CanDrag || data.button != PointerEventData.InputButton.Left) return;
            if (!RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)transform.parent,
                data.pressPosition, data.pressEventCamera, out _pressPoint)) return;
            data.eligibleForClick = false;
            _origin = transform.position;
            _sibling = transform.GetSiblingIndex();
            transform.SetAsLastSibling();
            GetComponent<CanvasGroup>().blocksRaycasts = false;
            _dragging = true;
        }

        public void OnDrag(PointerEventData data)
        {
            if (!_dragging) return;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)transform.parent,
                data.position, data.pressEventCamera, out var point))
                transform.position = _origin + point - _pressPoint;
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (!_dragging) return;
            Restore();
            var target = data.pointerCurrentRaycast.gameObject?.GetComponentInParent<FormationCard>();
            if (target != null && target.CanDrag) _view.Swap(MemberId, target.MemberId);
        }

        private void OnDisable()
        {
            if (_dragging) Restore();
        }

        private void Restore()
        {
            _dragging = false;
            transform.position = _origin;
            if (transform.parent.gameObject.activeInHierarchy) transform.SetSiblingIndex(_sibling);
            GetComponent<CanvasGroup>().blocksRaycasts = true;
        }
    }
}

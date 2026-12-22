using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>可缩放的切角边框或渐变底色，避免放大占位图的边缘。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FormationFrame : MaskableGraphic
    {
        [SerializeField] private Color _bottom = Color.white;
        [SerializeField] private float _corner = 9f;
        [SerializeField] private float _stroke = 2f;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float cut = Mathf.Min(_corner, Mathf.Min(rect.width, rect.height) / 2);
            AddRing(mesh, rect, cut);
            if (_stroke <= 0)
            {
                for (int i = 1; i < 7; ++i) mesh.AddTriangle(0, i, i + 1);
                return;
            }

            rect.xMin += _stroke;
            rect.yMin += _stroke;
            rect.xMax -= _stroke;
            rect.yMax -= _stroke;
            AddRing(mesh, rect, Mathf.Max(0, cut - _stroke * 0.586f));
            for (int i = 0; i < 8; ++i)
            {
                int next = (i + 1) % 8;
                mesh.AddTriangle(i, next, i + 8);
                mesh.AddTriangle(next, next + 8, i + 8);
            }
        }

        private void AddRing(VertexHelper mesh, Rect r, float cut)
        {
            Add(r.xMin, r.yMax - cut);
            Add(r.xMin + cut, r.yMax);
            Add(r.xMax - cut, r.yMax);
            Add(r.xMax, r.yMax - cut);
            Add(r.xMax, r.yMin + cut);
            Add(r.xMax - cut, r.yMin);
            Add(r.xMin + cut, r.yMin);
            Add(r.xMin, r.yMin + cut);

            void Add(float x, float y)
            {
                var tint = Color.Lerp(_bottom, color, Mathf.InverseLerp(r.yMin, r.yMax, y));
                mesh.AddVert(new Vector3(x, y), tint, Vector2.zero);
            }
        }
    }
}

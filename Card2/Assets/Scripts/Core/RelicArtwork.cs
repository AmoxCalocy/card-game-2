using UnityEngine;
using UnityEngine.UI;

namespace OneJourney.Core
{
    /// <summary>让矩形占位插画的边缘融入展台。适用于简单 Image 四边形。</summary>
    public sealed class RelicArtwork : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount != 4) return;
            var lower = UIVertex.simpleVert;
            var upper = UIVertex.simpleVert;
            mesh.PopulateUIVertex(ref lower, 0);
            mesh.PopulateUIVertex(ref upper, 2);
            mesh.Clear();
            const float fade = 0.09f;
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    var t = new Vector2(Fraction(x), Fraction(y));
                    var vertex = lower;
                    vertex.position += Vector3.Scale(upper.position - lower.position, t);
                    vertex.uv0 += Vector4.Scale(upper.uv0 - lower.uv0, t);
                    if (x == 0 || x == 3 || y == 0 || y == 3) vertex.color.a = 0;
                    mesh.AddVert(vertex);
                    if (x == 0 || y == 0) continue;
                    int i = y * 4 + x;
                    mesh.AddTriangle(i - 5, i - 1, i);
                    mesh.AddTriangle(i - 5, i, i - 4);
                }
            }

            float Fraction(int i) => i == 0 ? 0 : i == 1 ? fade : i == 2 ? 1 - fade : 1;
        }
    }
}

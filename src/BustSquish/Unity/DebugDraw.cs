using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>GL lines after the main camera renders: region points (green = moved) and the shapes in reach.</summary>
    internal sealed class DebugDraw : MonoBehaviour
    {
        private Material? _mat;

        private void OnEnable() => Camera.onPostRender += Draw;
        private void OnDisable() => Camera.onPostRender -= Draw;

        private void Draw(Camera cam)
        {
            if (!Plugin.Cfg.DebugDraw || cam != Camera.main) return;
            if (_mat == null)
            {
                _mat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                _mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
            _mat.SetPass(0);
            GL.PushMatrix();
            GL.Begin(GL.LINES);
            foreach (var c in SquishController.All)
            {
                if (c == null || c.Body == null) continue;
                var pos = c.LastPositions;
                var off = c.CurrentOffsets;
                for (int i = 0; i < pos.Length && i < off.Length; i++)
                {
                    var p = pos[i] + off[i];
                    GL.Color(off[i] == Vector3.zero ? new Color(1f, 1f, 0f, 0.5f) : Color.green);
                    GL.Vertex(p - Vector3.right * 0.005f); GL.Vertex(p + Vector3.right * 0.005f);
                }
                foreach (var a in c.Areas)
                {
                    if (!a.Built) continue;
                    var ap = a.Positions; var ao = a.Offsets;
                    for (int i = 0; i < ap.Length && i < ao.Length; i++)
                    {
                        var p = ap[i] + ao[i];
                        GL.Color(ao[i] == Vector3.zero ? new Color(1f, 0.5f, 0f, 0.5f) : Color.green);
                        GL.Vertex(p - Vector3.right * 0.005f); GL.Vertex(p + Vector3.right * 0.005f);
                    }
                    GL.Color(Color.magenta);
                    foreach (var s in a.Shapes) DrawShape(s);
                }
                GL.Color(Color.cyan);
                foreach (var s in c.LastShapes) DrawShape(s);
            }
            GL.End();
            GL.PopMatrix();
        }

        private static void DrawShape(Shape s)
        {
            switch (s)
            {
                case SphereShape sp: Circles(sp.Center, sp.Radius); break;
                case CapsuleShape cp:
                    Circles(cp.A, cp.Radius); Circles(cp.B, cp.Radius);
                    foreach (var d in new[] { Vector3.right, Vector3.up, Vector3.forward })
                    {
                        GL.Vertex(cp.A + d * cp.Radius); GL.Vertex(cp.B + d * cp.Radius);
                        GL.Vertex(cp.A - d * cp.Radius); GL.Vertex(cp.B - d * cp.Radius);
                    }
                    break;
                case BoxShape bx:
                    for (int i = 0; i < 8; i++)
                        for (int bit = 1; bit < 8; bit <<= 1)
                            if ((i & bit) == 0) { GL.Vertex(bx.Corner(i)); GL.Vertex(bx.Corner(i | bit)); }
                    break;
                default:
                    var b = s.Bounds;
                    var box = new BoxShape((b.Min + b.Max) * 0.5f, Vector3.right, Vector3.up, Vector3.forward, (b.Max - b.Min) * 0.5f);
                    DrawShape(box);
                    break;
            }
        }

        private static void Circles(Vector3 c, float r)
        {
            const int n = 16;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n, a1 = Mathf.PI * 2f * (i + 1) / n;
                float c0 = Mathf.Cos(a0) * r, s0 = Mathf.Sin(a0) * r, c1 = Mathf.Cos(a1) * r, s1 = Mathf.Sin(a1) * r;
                GL.Vertex(c + new Vector3(c0, s0, 0)); GL.Vertex(c + new Vector3(c1, s1, 0));
                GL.Vertex(c + new Vector3(c0, 0, s0)); GL.Vertex(c + new Vector3(c1, 0, s1));
                GL.Vertex(c + new Vector3(0, c0, s0)); GL.Vertex(c + new Vector3(0, c1, s1));
            }
        }
    }
}

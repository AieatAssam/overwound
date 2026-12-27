using System.Collections.Generic;
using UnityEngine;

namespace Overwound
{
    /// <summary>Builds the machine's parts. Front faces look along -Z. Vertex colour R is ambient occlusion, G an emission mask.</summary>
    public sealed class MeshKit
    {
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector3> _n = new List<Vector3>();
        readonly List<Color> _c = new List<Color>();
        readonly List<int> _t = new List<int>();

        public Mesh Build(string name) => Build(new Mesh { name = name });

        /// <summary>Refills an existing mesh, for parts that change shape while they move.</summary>
        public Mesh Build(Mesh m)
        {
            m.Clear(); m.indexFormat = _v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(_v); m.SetNormals(_n); m.SetColors(_c); m.SetTriangles(_t, 0); m.RecalculateBounds();
            _v.Clear(); _n.Clear(); _c.Clear(); _t.Clear();
            return m;
        }

        public struct P { public float R, H, Ao; public P(float r, float h, float ao = 1) { R = r; H = h; Ao = ao; } }

        /// <summary>
        /// Revolves a profile (radius, height towards the viewer). Corners sharper than the crease angle get their own
        /// chamfer, because a real edge always catches a line of light.
        /// </summary>
        public MeshKit Lathe(IReadOnlyList<P> profile, int segments, float chamfer = 0.006f, Vector2 centre = default)
        {
            var pts = Chamfer(profile, chamfer);
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                P a = pts[k], b = pts[k + 1];
                Vector2 d = new Vector2(b.R - a.R, b.H - a.H);
                if (d.sqrMagnitude < 1e-12f) continue;
                Vector2 nn = new Vector2(-d.y, d.x).normalized; // outward for a profile walked from the inside out
                int start = _v.Count;
                for (int s = 0; s <= segments; s++)
                {
                    float t = s * Mathf.PI * 2 / segments; float cs = Mathf.Cos(t), sn = Mathf.Sin(t);
                    var normal = new Vector3(cs * nn.x, sn * nn.x, -nn.y);
                    _v.Add(new Vector3(centre.x + cs * a.R, centre.y + sn * a.R, -a.H)); _n.Add(normal); _c.Add(new Color(a.Ao, 1, 0));
                    _v.Add(new Vector3(centre.x + cs * b.R, centre.y + sn * b.R, -b.H)); _n.Add(normal); _c.Add(new Color(b.Ao, 1, 0));
                    if (s == segments) break;
                    int i = start + s * 2;
                    _t.Add(i); _t.Add(i + 2); _t.Add(i + 1); _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 3);
                }
            }
            return this;
        }

        static List<P> Chamfer(IReadOnlyList<P> p, float size)
        {
            var o = new List<P> { p[0] };
            for (int i = 1; i + 1 < p.Count; i++)
            {
                Vector2 a = new Vector2(p[i - 1].R - p[i].R, p[i - 1].H - p[i].H), b = new Vector2(p[i + 1].R - p[i].R, p[i + 1].H - p[i].H);
                float la = a.magnitude, lb = b.magnitude;
                if (la < 1e-6f || lb < 1e-6f || Vector2.Angle(-a, b) < 12f) { o.Add(p[i]); continue; }
                float sz = Mathf.Min(size, Mathf.Min(la, lb) * .4f);
                Vector2 q0 = a / la * sz, q1 = b / lb * sz;
                // Three facets make the corner read as rounded.
                Vector2 c = new Vector2(p[i].R, p[i].H);
                for (int k = 0; k <= 3; k++)
                {
                    float t = k / 3f; Vector2 e = (1 - t) * (1 - t) * (c + q0) + 2 * t * (1 - t) * c + t * t * (c + q1);
                    o.Add(new P(e.x, e.y, p[i].Ao));
                }
            }
            o.Add(p[p.Count - 1]);
            return o;
        }

        /// <summary>A plate with rounded corners and a rounded front edge. Origin at its centre, back at height 0.</summary>
        public MeshKit Plate(Vector2 size, float radius, float height, float bevel, float ao = 1, Vector2 centre = default, float baseHeight = 0, float skirtAo = .5f)
        {
            radius = Mathf.Min(radius, Mathf.Min(size.x, size.y) * .5f - 1e-4f);
            bevel = Mathf.Min(bevel, radius);
            const int corner = 10, round = 4;
            var outline = new List<Vector2>(); var dir = new List<Vector2>();
            Vector2 h = size * .5f - Vector2.one * radius;
            for (int q = 0; q < 4; q++)
                for (int k = 0; k <= corner; k++)
                {
                    float t = (q * 90 + k * 90f / corner) * Mathf.Deg2Rad; var d = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
                    var o = new Vector2(q == 0 || q == 3 ? h.x : -h.x, q < 2 ? h.y : -h.y);
                    outline.Add(o); dir.Add(d);
                }
            int n = outline.Count, first = _v.Count;
            void Row(float inset, float z, float nz, float a)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector2 xy = centre + outline[i] + dir[i] * (radius - inset);
                    _v.Add(new Vector3(xy.x, xy.y, -(baseHeight + z)));
                    _n.Add(new Vector3(dir[i].x * Mathf.Sqrt(1 - nz * nz), dir[i].y * Mathf.Sqrt(1 - nz * nz), -nz)); _c.Add(new Color(a, 1, 0));
                }
            }
            Row(0, 0, 0, skirtAo);
            for (int k = 0; k <= round; k++) { float t = k * Mathf.PI * .5f / round; Row(bevel * (1 - Mathf.Cos(t)), height - bevel + bevel * Mathf.Sin(t), Mathf.Sin(t), ao); }
            for (int r = 0; r <= round; r++)
                for (int i = 0; i < n; i++)
                {
                    int a = first + r * n + i, b = first + r * n + (i + 1) % n, c = a + n, d = b + n;
                    _t.Add(a); _t.Add(c); _t.Add(b); _t.Add(b); _t.Add(c); _t.Add(d);
                }
            int cap = _v.Count;
            _v.Add(new Vector3(centre.x, centre.y, -(baseHeight + height))); _n.Add(Vector3.back); _c.Add(new Color(ao, 1, 0));
            int last = first + (round + 1) * n;
            for (int i = 0; i < n; i++) { _t.Add(cap); _t.Add(last + (i + 1) % n); _t.Add(last + i); }
            return this;
        }

        /// <summary>A raised rim around a rounded rectangle whose opening is <paramref name="size"/>. The profile rises from the inside, crowns and falls to the outside.</summary>
        public MeshKit Frame(Vector2 size, float radius, float width, float height)
        {
            const int corner = 10; const int prof = 9; int first = _v.Count, n = 4 * (corner + 1);
            Vector2 h = size * .5f - Vector2.one * radius;
            for (int r = 0; r < prof; r++)
            {
                float t = r / (prof - 1f), th = Mathf.PI * (1 - t);       // half an ellipse
                float o = (1 + Mathf.Cos(th)) * .5f * width, z = Mathf.Sin(th) * height; var nn = new Vector2(Mathf.Cos(th) * height, Mathf.Sin(th) * width * .5f).normalized;
                for (int q = 0; q < 4; q++)
                    for (int k = 0; k <= corner; k++)
                    {
                        float a = (q * 90 + k * 90f / corner) * Mathf.Deg2Rad; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        Vector2 c = new Vector2(q == 0 || q == 3 ? h.x : -h.x, q < 2 ? h.y : -h.y) + d * (radius + o);
                        _v.Add(new Vector3(c.x, c.y, -z)); _n.Add(new Vector3(d.x * nn.x, d.y * nn.x, -nn.y)); _c.Add(new Color(r == 0 ? .5f : 1, 1, 0));
                    }
            }
            for (int r = 0; r + 1 < prof; r++)
                for (int i = 0; i < n; i++)
                {
                    int a = first + r * n + i, b = first + r * n + (i + 1) % n, c = a + n, d = b + n;
                    _t.Add(a); _t.Add(b); _t.Add(c); _t.Add(b); _t.Add(d); _t.Add(c);
                }
            return this;
        }

        /// <summary>A flat annulus sector used for inlays: slots, ticks and lamps.</summary>
        public MeshKit Sector(float r0, float r1, float angle, float halfWidth, float z, float ao = 1, float mask = 1)
        {
            var c = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)); var s = new Vector2(-c.y, c.x) * halfWidth;
            int i = _v.Count;
            void Add(Vector2 p) { _v.Add(new Vector3(p.x, p.y, -z)); _n.Add(Vector3.back); _c.Add(new Color(ao, mask, 0)); }
            Add(c * r0 - s); Add(c * r0 + s); Add(c * r1 - s); Add(c * r1 + s);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2); _t.Add(i + 1); _t.Add(i + 3); _t.Add(i + 2);
            return this;
        }

        public MeshKit Capsule(Vector2 a, Vector2 b, float radius, float z, float ao = 1)
        {
            Vector2 d = (b - a).normalized; const int k = 10; int i0 = _v.Count;
            float ang = Mathf.Atan2(d.y, d.x);
            _v.Add(new Vector3((a.x + b.x) / 2, (a.y + b.y) / 2, -z)); _n.Add(Vector3.back); _c.Add(new Color(ao, 1, 0));
            for (int e = 0; e < 2; e++)
                for (int j = 0; j <= k; j++)
                {
                    float t = ang + (e == 0 ? -90 : 90) * Mathf.Deg2Rad + j * Mathf.PI / k; Vector2 p = (e == 0 ? b : a) + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * radius;
                    _v.Add(new Vector3(p.x, p.y, -z)); _n.Add(Vector3.back); _c.Add(new Color(ao, 0, 0));
                }
            int m = 2 * (k + 1);
            for (int j = 0; j < m; j++) { _t.Add(i0); _t.Add(i0 + 1 + (j + 1) % m); _t.Add(i0 + 1 + j); }
            return this;
        }
    }
}

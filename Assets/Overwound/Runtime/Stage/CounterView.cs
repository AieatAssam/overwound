using UnityEngine;

namespace Overwound
{
    /// <summary>A recessed window with number wheels, or with glowing digits. Values up to 999,999 are shown in full, larger ones as 123.456 with a letter.</summary>
    public sealed class CounterView : MonoBehaviour
    {
        Material _mat; int _digits, _suffixes; bool _lit; Transform _face; GameObject _rim; MeshKit _kit;
        readonly float[] _pos = new float[12], _blur = new float[12], _dim = new float[12]; double _shown = -1, _last; int _group; float _suffix; Vector2 _size;
        static readonly int Pos = Shader.PropertyToID("_Pos"), Blur = Shader.PropertyToID("_Blur"), Dim = Shader.PropertyToID("_Dim"), Mark = Shader.PropertyToID("_Mark"), Shape = Shader.PropertyToID("_Shape");

        public static Mesh Quad()
        {
            var m = new Mesh { name = "Quad" };
            m.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }; m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; m.RecalculateBounds(); return m;
        }

        public void Init(StageAssets a, Material rim, MeshKit kit, int digits, int suffixes, bool lit)
        {
            _digits = digits; _suffixes = suffixes; _lit = lit; _kit = kit;
            _mat = new Material(a.drum); _mat.SetTexture("_Digits", a.drumDigits); _mat.SetTexture("_Suffix", a.drumSuffix); _mat.SetFloat("_Lit", lit ? 1 : 0);
            if (lit) _mat.SetColor("_Ink", new Color(3.2f, .60f, .04f)); else _mat.SetColor("_Ink", new Color(.86f, .78f, .62f));
            _rim = new GameObject("Rim"); _rim.transform.SetParent(transform, false); _rim.AddComponent<MeshFilter>(); _rim.AddComponent<MeshRenderer>().sharedMaterial = rim;
            var f = new GameObject("Face"); f.transform.SetParent(transform, false); f.AddComponent<MeshFilter>().sharedMesh = Quad(); f.AddComponent<MeshRenderer>().sharedMaterial = _mat; _face = f.transform;
        }

        public void Place(Vector2 centre, Vector2 size, float plate)
        {
            transform.localPosition = StageRig.At(centre.x, centre.y, -plate / StageRig.Unit);
            _face.localPosition = new Vector3(0, 0, -.004f); _face.localScale = new Vector3(size.x / 100, size.y / 100, 1);
            if (size == _size) return; _size = size;
            var rim = _rim.GetComponent<MeshFilter>(); if (rim.sharedMesh) { if (Application.isPlaying) Destroy(rim.sharedMesh); else DestroyImmediate(rim.sharedMesh); }
            rim.sharedMesh = _kit.Frame(size / 100, .045f, .022f, .014f).Build("Rim");
            _mat.SetVector(Shape, new Vector4(size.x / size.y, .12f, _digits, _suffixes));
        }

        public void Set(double value, float dt, bool instant)
        {
            if (_shown < 0 || instant || value < _shown * .5) _shown = value; else _shown += (value - _shown) * (1 - System.Math.Exp(-dt * 16));
            if (System.Math.Abs(value - _shown) < .02) _shown = value; // an easing never arrives by itself, and 224.99 would read 224
            double v = _lit ? System.Math.Round(_shown) : _shown; int group = 0;
            if (!_lit) while (v >= 999999.5 || (group > 0 && v >= 999.9995)) { v /= group == 0 ? 1e6 : 1e3; group++; if (group > 14) break; }
            if (group > 0) v *= 1000; // three decimals
            bool same = group == _group; double unit = 1; bool leading = true;
            for (int i = _digits - 1; i >= 0; i--)
            {
                double x = v / unit, whole = System.Math.Floor(x), f = x - whole;
                // Every wheel but the last only turns while the one to its right goes from 9 to 0.
                double roll = i == _digits - 1 ? (group == 0 ? Settle(f) : f) : System.Math.Max(0, (f - (1 - 1.0 / unit)) * unit);
                if (_lit) roll = 0;
                float next = (float)(whole % 10 + System.Math.Min(1, roll));
                float d = same ? (float)System.Math.Min(9, System.Math.Abs(v - _last) / unit) : 0; if (i < _digits - 1 && d < 1) d = 0; _blur[i] = instant ? 0 : Mathf.Clamp01(Mathf.Max(0, d - .06f) * 1.6f);
                _pos[i] = next; unit *= 10;
            }
            _last = v; _group = group;
            for (int i = 0; i < _digits; i++) { if (Mathf.FloorToInt(_pos[i]) != 0 || i == _digits - 1) leading = false; _dim[i] = leading ? 1 : 0; }
            float target = group == 0 ? 0 : group + 1; _suffix = instant ? target : Mathf.MoveTowards(_suffix, target, dt * 5);
            _pos[_digits] = _suffix; _blur[_digits] = 0; _dim[_digits] = 0;
            _mat.SetFloatArray(Pos, _pos); _mat.SetFloatArray(Blur, _blur); _mat.SetFloatArray(Dim, _dim);
            _mat.SetVector(Mark, new Vector4(3, _lit ? 0 : group > 0 ? 2 : v >= 1000 ? 1 : 0, 0, 0));
        }

        // Below a million the last wheel rests on whole numbers instead of standing between two.
        static double Settle(double f) { f = System.Math.Max(0, (f - .7) / .3); return f * f * (3 - 2 * f); }
    }
}

using Elapsong.Core;
using UnityEngine;

namespace Elapsong
{
    /// <summary>Feeds the scope. Each row is one moment of sound, built from the hits themselves, so it also works with the volume off.</summary>
    public sealed class WaterfallView : MonoBehaviour
    {
        const int Rows = 72, Columns = 128; const float RowSeconds = 1f / 24;
        Material _mat; Texture2D _history; readonly float[] _row = new float[Columns * 2]; readonly Color[] _pixels = new Color[Columns];
        readonly float[] _level = new float[16], _bright = new float[16]; float _align, _clock; int _head;
        static readonly int Scroll = Shader.PropertyToID("_Scroll"), Rect = Shader.PropertyToID("_Rect");
        // Where each voice sits across the window, low to high, and how wide and long it rings.
        static readonly float[] Place = { .56f, .10f, .70f, .90f, .44f, .27f, .80f, .18f }, Width = { .030f, .050f, .022f, .060f, .024f, .040f, .020f, .045f }, Ring = { 7f, 5f, 11f, 13f, 3.6f, 4.5f, 2.6f, 4f };

        public Material Material => _mat;

        public void Init(StageAssets a)
        {
            _mat = new Material(a.waterfall);
            _history = new Texture2D(Columns, Rows, TextureFormat.RGHalf, false, true) { filterMode = FilterMode.Bilinear, wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat };
            _history.SetPixels(new Color[Columns * Rows]); _history.Apply(false);
            _mat.SetTexture("_History", _history);
            const int nx = 192, ny = 96; var uv = new Vector2[nx * ny]; var tri = new int[(nx - 1) * (ny - 1) * 6];
            for (int y = 0, i = 0; y < ny; y++) for (int x = 0; x < nx; x++, i++) uv[i] = new Vector2(x / (nx - 1f), y / (ny - 1f));
            for (int y = 0, t = 0; y < ny - 1; y++) for (int x = 0; x < nx - 1; x++) { int b = y * nx + x; tri[t++] = b; tri[t++] = b + nx; tri[t++] = b + 1; tri[t++] = b + 1; tri[t++] = b + nx; tri[t++] = b + nx + 1; }
            var m = new Mesh { name = "Waterfall" }; m.vertices = new Vector3[uv.Length]; m.uv = uv; m.triangles = tri; m.bounds = new Bounds(Vector3.zero, Vector3.one * 100);
            gameObject.AddComponent<MeshFilter>().sharedMesh = m; gameObject.AddComponent<MeshRenderer>().sharedMaterial = _mat;
        }

        public void Hit(int ring, bool echo, float strength) { int i = ring + (echo ? 8 : 0); _level[i] = Mathf.Max(_level[i], (echo ? .45f : 1) * strength); _bright[i] = 1; }
        public void Align(float strength) => _align = Mathf.Max(_align, strength);

        public void Pose(Vector2 centre, Vector2 half, float dt)
        {
            _clock += dt;
            int guard = 0;
            while (_clock >= RowSeconds && guard++ < Rows) { _clock -= RowSeconds; WriteRow(); }
            if (guard >= Rows) _clock = 0;
            if (guard > 0) _history.Apply(false);
            _mat.SetVector(Rect, new Vector4(centre.x, centre.y, half.x, half.y));
            _mat.SetVector(Scroll, new Vector4(_head, _clock / RowSeconds, Rows, Columns));
        }

        void WriteRow()
        {
            for (int c = 0; c < Columns; c++)
            {
                float u = c / (Columns - 1f), h = .018f * Mathf.PerlinNoise(u * 21, _head * .31f);
                for (int i = 0; i < 16; i++)
                {
                    if (_level[i] < .004f) continue;
                    int r = i & 7; float x = u - (Place[r] + (i > 7 ? .055f : 0)), w = Width[r];
                    float g = Mathf.Exp(-x * x / (2 * w * w));
                    float x2 = u - (Place[r] * .55f + .46f), g2 = Mathf.Exp(-x2 * x2 / (w * w * 1.1f)) * .30f * _bright[i]; // overtones die first
                    h += _level[i] * (g * .62f + g2);
                }
                _pixels[c] = new Color(h / (1 + h * .35f), _align, 0, 0);
            }
            for (int i = 0; i < 16; i++) { _level[i] *= Mathf.Exp(-RowSeconds * Ring[i & 7]); _bright[i] *= Mathf.Exp(-RowSeconds * 14); }
            _align *= Mathf.Exp(-RowSeconds * 3.2f);
            _history.SetPixels(0, _head, Columns, 1, _pixels);
            _head = (_head + 1) % Rows;
        }
    }
}

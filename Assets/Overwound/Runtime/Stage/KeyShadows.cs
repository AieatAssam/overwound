using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Overwound
{
    /// <summary>
    /// The shadow map of the key light, fitted to the panel. The built-in one covers the whole camera volume, which here is mostly
    /// empty air, and leaves visible steps along every round part.
    /// </summary>
    public sealed class KeyShadows : MonoBehaviour
    {
        const int Size = 2048; const float Above = 3.2f, Below = .2f;
        RenderTexture _map; CommandBuffer _cmd; Camera _cam; readonly List<MeshRenderer> _parts = new List<MeshRenderer>(); readonly Dictionary<Shader, int> _pass = new Dictionary<Shader, int>();
        Matrix4x4 _view, _proj;
        static readonly int Map = Shader.PropertyToID("_KeyMap"), World = Shader.PropertyToID("_KeyMatrix"), Info = Shader.PropertyToID("_KeyInfo"), R = Shader.PropertyToID("_KeyRight"), U = Shader.PropertyToID("_KeyUp"), L = Shader.PropertyToID("_KeyTo"), Dir = Shader.PropertyToID("_LightDirection"), Bias = Shader.PropertyToID("_ShadowBias");

        public void Init(Camera cam)
        {
            _cam = cam; _cmd = new CommandBuffer { name = "Key shadows" };
            _map = new RenderTexture(Size, Size, 32, RenderTextureFormat.Shadowmap) { name = "Key shadows", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; _map.Create();
            Shader.SetGlobalTexture(Map, _map);
        }
        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;
        void OnDestroy() { if (_map) { _map.Release(); if (Application.isPlaying) Destroy(_map); else DestroyImmediate(_map); } _cmd?.Release(); }

        /// <param name="from">Direction from the panel towards the light.</param>
        public void Aim(Vector3 from, Vector2 size)
        {
            Quaternion q = Quaternion.LookRotation(-from); Vector3 r = q * Vector3.right, u = q * Vector3.up, f = q * Vector3.forward;
            Vector3 lo = Vector3.one * 1e6f, hi = -lo;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? -.1f : size.x + .1f, (i & 2) == 0 ? .1f : -size.y - .1f, (i & 4) == 0 ? Below : 0);
                var a = new Vector3(Vector3.Dot(p, r), Vector3.Dot(p, u), Vector3.Dot(p, f)); lo = Vector3.Min(lo, a); hi = Vector3.Max(hi, a);
            }
            lo.z -= Above; float depth = hi.z - lo.z;
            var world = Matrix4x4.identity; world.SetRow(0, new Vector4(r.x, r.y, r.z, 0)); world.SetRow(1, new Vector4(u.x, u.y, u.z, 0)); world.SetRow(2, new Vector4(-f.x, -f.y, -f.z, 0));
            _view = world; _proj = Matrix4x4.Ortho(lo.x, hi.x, lo.y, hi.y, lo.z, hi.z);
            Matrix4x4 p2 = _proj; if (SystemInfo.usesReversedZBuffer) for (int c = 0; c < 4; c++) p2[2, c] = -p2[2, c];
            var half = Matrix4x4.identity; half.m00 = half.m11 = half.m22 = half.m03 = half.m13 = half.m23 = .5f;
            Shader.SetGlobalMatrix(World, half * p2 * _view);
            Shader.SetGlobalVector(Info, new Vector4(1 / (hi.x - lo.x), 1 / (hi.y - lo.y), (SystemInfo.usesReversedZBuffer ? 1 : -1) / depth, 1f / Size));
            Shader.SetGlobalVector(R, r); Shader.SetGlobalVector(U, u); Shader.SetGlobalVector(L, -f); Shader.SetGlobalVector(Dir, -f); Shader.SetGlobalVector(Bias, Vector4.zero);
        }

        void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (cam != _cam || _map == null) return;
            GetComponentsInChildren(false, _parts); _cmd.Clear(); _cmd.SetRenderTarget(_map); _cmd.ClearRenderTarget(true, false, Color.clear); _cmd.SetViewProjectionMatrices(_view, _proj);
            foreach (MeshRenderer m in _parts)
            {
                Material mat = m.sharedMaterial; if (!mat || !m.enabled) continue;
                if (!_pass.TryGetValue(mat.shader, out int pass)) _pass[mat.shader] = pass = mat.FindPass("ShadowCaster");
                if (pass >= 0) _cmd.DrawRenderer(m, mat, 0, pass);
            }
            _cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix); context.ExecuteCommandBuffer(_cmd); context.Submit();
        }
    }
}

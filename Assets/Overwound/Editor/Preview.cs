using System;
using System.IO;
using Overwound.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Overwound.EditorTools
{
    /// <summary>
    /// Renders the machine without play mode, for quick looks. Arguments: shots=name:w,h,scale,rings,beat[,detent];... and out=dir
    /// </summary>
    public static class Preview
    {

        public static void Run()
        {
            string dir = PreviewServer.Arg("out", "Builds/preview"); Directory.CreateDirectory(dir);
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            var stage = new GameObject("Stage").AddComponent<StageView>(); stage.Init(cam, StageAssets.Load());
            foreach (string shot in PreviewServer.Arg("shots", "phone:402,874,3,6,13.0").Split(';'))
            {
                string name = shot.Split(':')[0]; string[] p = shot.Split(':')[1].Split(',');
                float w = float.Parse(p[0]), h = float.Parse(p[1]), scale = float.Parse(p[2]); int rings = int.Parse(p[3]); double beat = double.Parse(p[4]);
                Balance b = Balance.Default(); var s = new GameState(b.rings.Length);
                for (int i = 0; i < rings; i++) { s.Rings[i].Level = 5; s.Rings[i].Echoes = i < 2 ? 2 : i < 4 ? 1 : 0; }
                Layout l = LayoutSolver.Solve(new LayoutInput { Width = w, Height = h, SafeTop = w < 600 ? 62 : 24, SafeBottom = w < 600 ? 34 : 20, DrawerHeight = -1, Detent = p.Length > 5 ? (Detent)int.Parse(p[5]) : Detent.Half, ShowWaterfall = true, ShowConsole = true, ShowMeter = true, TextScale = 1 });
                stage.Rig.Frame(new Vector2(w, h), Vector2.zero, 1, 0);
                stage.Arrange(l, new Vector2(w, h), 0); stage.ShowMeter(true, 1); stage.Dial.Sync(s, b, true);
                // Run the last few seconds so the scope, lamps and light are in the state they would really have.
                var eco = new Economy(b, s); int big = eco.BigEvent(); const float dt = 1f / 60; double bps = 2;
                for (double t = beat - 8; t < beat; t += dt * bps)
                {
                    long now = (long)Math.Floor(t + dt * bps);
                    if (now != (long)Math.Floor(t))
                    {
                        eco.Hits(now, out int primes, out int echoes); int k = 0;
                        for (int i = 0; i < 8; i++)
                        {
                            if ((primes >> i & 1) != 0) { stage.Dial.Hit(i, 0); stage.Waterfall.Hit(i, false, 1); k++; }
                            else if ((echoes >> i & 1) != 0) { stage.Dial.Hit(i, now % b.rings[i].prime == b.rings[i].echo1Beat ? 1 : 2); stage.Waterfall.Hit(i, true, 1); k++; }
                        }
                        if (k >= big) { stage.Celebrate(1 + (k - 3) * .25f, k >= 5 ? 1 : 0); stage.Waterfall.Align(1); }
                    }
                    stage.Pose(t + dt * bps, s, b, .82f, dt, 1, 0);
                }
                stage.Pulses.Set(p.Length > 6 ? double.Parse(p[6]) : 12480.95, 0, true); stage.Bpm.Set(120, 0, true);
                Shot(cam, (int)(w * scale), (int)(h * scale), Path.Combine(dir, name + ".png"));
            }
            var st = VolumeManager.instance.stack; var bl = st?.GetComponent<UnityEngine.Rendering.Universal.Bloom>(); var tm = st?.GetComponent<UnityEngine.Rendering.Universal.Tonemapping>();
            var add = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            Debug.Log($"[Overwound] post={add.renderPostProcessing} bloom={bl?.intensity.value} tone={tm?.mode.value} hdr={cam.allowHDR} vols={VolumeManager.instance.GetVolumes(1).Length} init={VolumeManager.instance.isInitialized}");
            Debug.Log("[Overwound] preview done");
        }

        static void Shot(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 };
            var req = new RenderPipeline.StandardRequest { destination = rt };
            cam.aspect = (float)w / h;
            for (int i = 0; i < 2; i++) RenderPipeline.SubmitRenderRequest(cam, req);
            var srgb = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(rt, srgb); // a half-float target keeps the HDR range the screen path has
            RenderTexture.active = srgb; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG()); RenderTexture.active = null; Object.DestroyImmediate(t); rt.Release();
        }
    }
}

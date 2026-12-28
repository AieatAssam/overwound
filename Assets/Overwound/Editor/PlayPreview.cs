using System;
using System.IO;
using Overwound.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Overwound.EditorTools
{
    /// <summary>
    /// Runs the real game in play mode on a pretend device and saves whole frames, machine and interface together.
    /// Arguments: device=w,h,scale,safeL,safeT,safeR,safeB  scenario=name  frames=first,count,step  fps=60  do=tab:1;settings;workshop;detent:2  name=file
    /// </summary>
    public static class PlayPreview
    {
        const string Key = "overwound.play";
        public static void Run()
        {
            SessionState.SetString(Key, string.Join("\n", PreviewServer.Args)); PreviewServer.Defer = true;
            EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            PreviewServer.Args = SessionState.GetString(Key, "").Split('\n'); Prepare();
            EditorApplication.playModeStateChanged -= Changed; EditorApplication.playModeStateChanged += Changed; EditorApplication.EnterPlaymode();
        }
        static RenderTexture _frame, _panel;

        static float[] Floats(string s) => Array.ConvertAll(s.Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture));

        static void Prepare()
        {
            float[] d = Floats(PreviewServer.Arg("device", "402,874,2,0,62,0,34")); int w = (int)(d[0] * d[2]), h = (int)(d[1] * d[2]);
            _panel = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); _panel.hideFlags = HideFlags.HideAndDontSave; _panel.Create();
            _frame = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 }; _frame.hideFlags = HideFlags.HideAndDontSave; _frame.Create();
            AppRoot.Device = new AppRoot.VirtualDevice { Points = new Vector2(d[0], d[1]), Scale = d[2], Safe = new Vector4(d[3], d[4], d[5], d[6]), Panel = _panel, Save = Scenarios.Make(PreviewServer.Arg("scenario", "six")) };
            Time.captureFramerate = int.Parse(PreviewServer.Arg("fps", "60"));
        }

        static void Changed(PlayModeStateChange c)
        {
            if (c == PlayModeStateChange.EnteredPlayMode) Runner.Begin();
            if (c == PlayModeStateChange.EnteredEditMode) { AppRoot.Device = null; Time.captureFramerate = 0; EditorApplication.playModeStateChanged -= Changed; PreviewServer.Finish(Runner.Result); }
        }

        static class Runner
        {
            public static string Result;
            static int _i, _first, _count, _step, _last; static AppRoot _app; static string _name, _dir;

            public static void Begin()
            {
                Result = "ok"; Time.captureFramerate = int.Parse(PreviewServer.Arg("fps", "60")); float[] f = Floats(PreviewServer.Arg("frames", "240,1,1")); _first = (int)f[0]; _count = (int)f[1]; _step = (int)f[2];
                _name = PreviewServer.Arg("name", "play"); _dir = PreviewServer.Arg("out", "Builds/preview"); Directory.CreateDirectory(_dir);
                _i = -3; _last = -1; _app = null; EditorApplication.update += Step;
            }

            // Batch mode has no end-of-frame callback, so each editor tick looks at the frame the player loop has just finished.
            static void Step()
            {
                if (Time.frameCount == _last) return; _last = Time.frameCount;
                try
                {
                    if (_app == null) { _app = UnityEngine.Object.FindAnyObjectByType<AppRoot>(); Camera.main.targetTexture = _frame; }
                    _i++; if (_i < 0) return;
                    if (_i == 0) foreach (string a in PreviewServer.Arg("do", "").Split('+')) Act(_app, a);
                    if (_i >= _first && (_i - _first) % _step == 0) Save(Path.Combine(_dir, _count == 1 ? _name + ".png" : $"{_name}_{(_i - _first) / _step:000}.png"));
                    foreach (string a in PreviewServer.Arg("at" + _i, "").Split('+')) Act(_app, a);
                    if (_i < _first + (_count - 1) * _step) return;
                    Debug.Log($"[Overwound] beat {_app.Session.Beat:F3} pulses {_app.Session.S.Pulses:F0} class {_app.Layout.Class} dial {_app.Layout.Dial.W:F0} fall {_app.Layout.Waterfall.H:F0}");
                }
                catch (Exception e) { Result = e.ToString(); }
                EditorApplication.update -= Step; EditorApplication.ExitPlaymode();
            }

            static void Act(AppRoot app, string a)
            {
                string[] p = a.Split(':');
                switch (p[0])
                {
                    case "tab": app.Interface.Select(int.Parse(p[1])); break;
                    case "auto": app.Interface.OpenAutoBuy(); break;
                    case "settings": app.Interface.OpenSettings(); break;
                    case "guide": app.Interface.OpenGuide(); break;
                    case "workshop": app.Interface.OpenWorkshop(); break;
                    case "away": app.Interface.OpenAway(new AwayReport { Seconds = 40000, Counted = 28800, Earned = 48230000, HealthBefore = .92, HealthAfter = .41 }); break;
                    case "detent": app.SetDetent((Detent)int.Parse(p[1])); break;
                    case "buy": app.Session.S.Pulses += 1e7; app.Session.BuyLevels(int.Parse(p[1]), 1); break;
                    case "speed": app.Session.S.Pulses += 1e7; app.Session.BuyBpm(); break;
                    case "bounce": app.Session.Prestige(0); break;
                    case "tap": app.TapForPreview(); break;
                    case "touch": // touch:0 down, 1 move, 3 up, then x and y in points, then where the finger landed if that differs
                    {
                        var root = UnityEngine.Object.FindAnyObjectByType<UnityEngine.UIElements.UIDocument>().rootVisualElement; var at = new Vector2(float.Parse(p[2]), float.Parse(p[3]));
                        var t = new Touch { fingerId = 0, phase = (TouchPhase)int.Parse(p[1]), position = at, deltaTime = .016f, tapCount = 1, pressure = 1 }; UnityEngine.UIElements.EventBase e = t.phase == TouchPhase.Began ? UnityEngine.UIElements.PointerDownEvent.GetPooled(t) : t.phase == TouchPhase.Moved ? UnityEngine.UIElements.PointerMoveEvent.GetPooled(t) : (UnityEngine.UIElements.EventBase)UnityEngine.UIElements.PointerUpEvent.GetPooled(t);
                        Vector2 land = p.Length > 5 ? new Vector2(float.Parse(p[4]), float.Parse(p[5])) : at; app.Interface.Landed = _ => land * root.panel.scaledPixelsPerPoint;
                        var hit = root.panel.Pick(at); using (e) root.panel.visualTree.SendEvent(e); Debug.Log($"[Overwound] touch {t.phase} {at} over {hit?.GetType().Name} {string.Join(" ", hit?.GetClasses() ?? new string[0])} captured {UnityEngine.UIElements.PointerCaptureHelper.GetCapturingElement(root.panel, UnityEngine.UIElements.PointerId.touchPointerIdBase)} drawer {app.Layout.Console.H:F0} top {app.Layout.Console.Y:F0}"); break;
                    }
                    case "close": app.Interface.CloseSheet(); break;
                }
            }

            static Material _over;
            static void Save(string path)
            {
                var o = new RenderTexture(_frame.width, _frame.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(_frame, o);
                if (_over == null) _over = new Material(Shader.Find("Hidden/Overwound/Over")); Graphics.Blit(_panel, o, _over);
                RenderTexture.active = o; var t = new Texture2D(o.width, o.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, o.width, o.height), 0, 0); t.Apply(); File.WriteAllBytes(path, t.EncodeToPNG()); RenderTexture.active = null; UnityEngine.Object.Destroy(t); o.Release();
            }
        }
    }

    static class Scenarios
    {
        public static SaveFile Make(string name)
        {
            Balance b = Balance.Default(); var s = new GameState(b.rings.Length); var f = new SaveFile { State = s };
            void Rings(int n, int level, int echoes) { for (int i = 0; i < n; i++) { s.Rings[i].Level = Math.Max(1, level - i * 3); s.Rings[i].Echoes = i < 2 ? echoes : Math.Max(0, echoes - 1); } }
            void Reels(int n) { for (int i = 0; i < n; i++) s.Reels.Add(new GhostReel { Number = i + 1, Bpm = 90 + i * 10, Health = .8 - i * .05, Pulses = 2.1e7 * Math.Pow(3, i), BestEvent = Math.Min(6, 3 + i), Primes = new[] { 3, 5, 7, 11, 13 }, Echoes = new[] { 2, 1, 1, 0, 0 }, Seed = 5, Muted = i % 2 == 1 }); s.GhostReelCount = n; s.TierCount[0] = n; }
            void At(double beat) { s.Beat = beat; s.LastPaidBeat = (long)beat; }
            string[] p = name.Split('@'); double at = p.Length > 1 ? double.Parse(p[1]) : 0;
            switch (p[0])
            {
                case "new": break;
                case "two": Rings(2, 4, 0); s.Pulses = s.LifetimePulses = s.RunPulses = 61; At(5); break;
                case "three": Rings(3, 14, 1); s.Pulses = 12480; s.LifetimePulses = s.RunPulses = 42000; s.WearBeats = 180; s.BpmSteps = 3; At(98); s.FirstTapUsed = true; break;
                case "six": Rings(6, 48, 2); s.Pulses = 28640123; s.LifetimePulses = s.RunPulses = 4.2e8; s.WearBeats = 520; s.BpmSteps = 6; s.Preservation = 2; s.RunSeconds = 4000; At(200); s.FirstTapUsed = true; Reels(3); s.Currency[0] = 42; break;
                case "eight": Rings(8, 90, 2); s.Pulses = 3.14e14; s.LifetimePulses = s.RunPulses = 4.2e15; s.WearBeats = 1500; s.BpmSteps = 14; s.Preservation = 5; s.RunSeconds = 9000; At(1000); s.FirstTapUsed = true; Reels(6); s.TierCount[1] = 4; s.TierCount[2] = 2; s.Currency[0] = 420; s.Currency[1] = 18; s.Currency[2] = 3; break;
            }
            if (p[0] == "press") { Rings(6, 48, 2); Reels(4); s.Currency[0] = 23; s.RunSeconds = 400; s.Pulses = s.LifetimePulses = s.RunPulses = 4.2e8; At(200); }
            if (p[0] == "auto") { Rings(4, 25, 2); Reels(5); s.TierCount[1] = 2; s.LifetimeAcetate = s.Currency[1] = 3; s.AutoBuyMask = 3; s.LifetimePulses = 1e10; At(200); }
            if (PreviewServer.Arg("echoes", "") == "max")
                for (int i = 0; i < s.Rings.Length; i++)
                    if (s.Rings[i].Owned) s.Rings[i].Echoes = b.rings[i].EchoCapacity;
            if (at > 0) At(at);
            if (PreviewServer.Arg("face", "") != "") { s.Faceplate = PreviewServer.Arg("face", ""); s.Owned.Add(s.Faceplate); }
            if (PreviewServer.Arg("theme", "") != "") { s.Theme = PreviewServer.Arg("theme", ""); s.Owned.Add(s.Theme); }
            Catalog.Grant(s); f.Settings.LeftHanded = PreviewServer.Arg("left", "") != ""; return f;
        }
    }
}

using System;
using System.IO;
using System.Threading.Tasks;
using Overwound.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Overwound
{
    /// <summary>Starts everything and carries events between the rules, the machine, the interface and the device.</summary>
    public sealed class AppRoot : MonoBehaviour
    {
        /// <summary>Lets the preview tools stand in for a device.</summary>
        public sealed class VirtualDevice { public Vector2 Points; public float Scale = 2; public Vector4 Safe; public SaveFile Save; public RenderTexture Panel; }
        public static VirtualDevice Device;

        public Session Session { get; private set; }
        public StageView Stage { get; private set; }
        public GameUi Interface { get; private set; }
        public Layout Layout { get; private set; }

        SaveStore _store; AudioDriver _audio; UIDocument _doc; PanelSettings _panel;
        Vector2 _window; Rect _safe; float _scale = 1, _drawer = -1, _dragFrom, _drawerV; bool _dragging, _placed; Detent _detent = Detent.Half;
        Vector2 _tilt, _rest; float _saveIn = 15, _meterSlide, _keyGlow, _lastFlash = -9; int _ghostJob; bool _reduceMotion, _dim, _paused; int _layoutKey; double _hostAtPause;

        void Start()
        {
            Application.targetFrameRate = 60; UnityEngine.Input.multiTouchEnabled = true;
            Balance b = Balance.Default(); var custom = Resources.Load<GameBalanceConfig>("GameBalance"); if (custom != null) b = custom.balance;
            SaveFile file = Device?.Save;
            if (Device == null) { _store = new SaveStore(Path.Combine(Application.persistentDataPath, "save"), b.rings.Length); file = _store.Load(); }
            if (file == null) file = new SaveFile { State = new GameState(b.rings.Length) };
            ApplyAudioMode(file.Settings);
            Session = new Session(b, file, AudioSettings.outputSampleRate, Utc, NativeBridge.MonotonicSeconds);

            Camera cam = Camera.main; _audio = cam.gameObject.AddComponent<AudioDriver>(); if (Device == null) _audio.Attach(Session.Synth); // previews run on frame time, not on the sound card
            Stage = new GameObject("Machine").AddComponent<StageView>(); Stage.Init(cam, StageAssets.Load()); Stage.Dial.Sync(Session.S, b, true); ApplyLook();

            _panel = Instantiate(Resources.Load<PanelSettings>("UI/Panel")); _doc = gameObject.AddComponent<UIDocument>(); _doc.panelSettings = _panel;
            if (Device != null) { _panel.targetTexture = Device.Panel; _panel.clearColor = true; _panel.colorClearValue = Color.clear; }
            Interface = new GameUi(_doc.rootVisualElement, Session) { OnTap = Tap, OnDrag = Drag, OnDragEnd = DragEnd, OnSettings = ApplySettings, OnLook = ApplyLook, OnFeel = Haptics.Play };
            Session.OnBeat += Beat; Session.OnUnlock += Unlocked; Session.OnPurchase += () => Stage.Dial.Sync(Session.S, Session.B, false); Session.OnPrestige += Prestiged; Session.OnReelsChanged += RenderReels; Session.OnGrant += i => _pendingGrant = i;
            ApplySettings(); Haptics.Prepare(); RenderReels(); if (Session.S.Has(UnlockFlag.Meter)) _meterSlide = 1;
            Place(true);
            if (Session.Away.Any && Session.Away.Counted >= 60) Interface.OpenAway(Session.Away); Session.ClearAway();
        }
        CatalogItem _pendingGrant;

        static long Utc => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        static float Dt => Device != null ? Time.deltaTime : Time.unscaledDeltaTime;
        static double Host => Time.unscaledTimeAsDouble;

        // ---- frame ----
        void Update()
        {
            float dt = Mathf.Min(Dt, .1f);
            Session.Tick(Device != null ? Time.timeAsDouble : Host, AudioSettings.dspTime, Dt);
            Place(false);
            if (!_reduceMotion && SystemInfo.supportsAccelerometer)
            {
                Vector3 a = UnityEngine.Input.acceleration; var now = new Vector2(a.x, a.y); if (_rest == Vector2.zero) _rest = now;
                _rest = Vector2.Lerp(_rest, now, dt * .25f); _tilt = Vector2.Lerp(_tilt, Vector2.ClampMagnitude((now - _rest) * 1.8f, 1), 1 - Mathf.Exp(-dt * 7));
            }
            else _tilt = Vector2.Lerp(_tilt, Vector2.zero, dt * 5);
            Stage.Rig.Frame(_window, _tilt, 1, Time.time);
            bool meter = Session.S.Has(UnlockFlag.Meter); if (meter) _meterSlide = Mathf.MoveTowards(_meterSlide, 1, dt * 2); Stage.ShowMeter(meter, 1 - Mathf.Pow(1 - _meterSlide, 3));
            _keyGlow *= Mathf.Exp(-dt * 7);
            if (_landIn > 0 && (_landIn -= dt) <= 0) Haptics.Play(HapticKind.Thump, 1);
            Stage.Pose(Session.Beat, Session.S, Session.B, (float)Session.Eco.Health, dt, Session.Eco.StreakLevel, _keyGlow);
            Stage.Pulses.Set(Math.Floor(Session.S.Pulses + 1e-6), dt, false); Stage.Bpm.Set(Session.Eco.Bpm, dt, false);
            Interface.Tick(dt);
            _saveIn -= dt; if (_saveIn <= 0) Save();
        }

        void Place(bool force)
        {
            float scale = Device?.Scale ?? NativeBridge.ScreenScale; Vector2 px = Device != null ? Device.Points * Device.Scale : new Vector2(Screen.width, Screen.height); Rect sa = Device != null ? default : Screen.safeArea;
            GameState s = Session.S; bool console = s.Has(UnlockFlag.OfferRing2);
            LayoutInput i = new LayoutInput { Width = px.x / scale, Height = px.y / scale, Detent = _detent, DrawerHeight = -1, LeftHanded = Session.Settings.LeftHanded, ShowConsole = console, ShowWaterfall = s.Has(UnlockFlag.Waterfall), ShowMeter = true, TextScale = 1 };
            if (Device != null) { i.SafeLeft = Device.Safe.x; i.SafeTop = Device.Safe.y; i.SafeRight = Device.Safe.z; i.SafeBottom = Device.Safe.w; }
            else { i.SafeLeft = sa.xMin / scale; i.SafeRight = (px.x - sa.xMax) / scale; i.SafeTop = (px.y - sa.yMax) / scale; i.SafeBottom = sa.yMin / scale; }
            if (!console) i.Detent = Detent.Peek;
            Layout rest = LayoutSolver.Solve(i); float want = i.Detent == Detent.Peek ? rest.DrawerPeek : i.Detent == Detent.Half ? rest.DrawerHalf : rest.DrawerFull;
            if (_drawer < 0 || !_placed || rest.ConsoleIsPanel || _window != new Vector2(i.Width, i.Height)) _drawer = want;
            else if (!_dragging && _drawer != want) { float dt = Mathf.Min(Dt, .05f); _drawer = Mathf.SmoothDamp(_drawer, want, ref _drawerV, .11f, 9999, dt); if (Mathf.Abs(_drawer - want) < .3f) { _drawer = want; _drawerV = 0; } }
            int key = HashCode.Combine(px, scale, i.SafeTop + i.SafeBottom * 7 + i.SafeLeft * 31, _drawer, HashCode.Combine(console, i.ShowWaterfall, i.LeftHanded, s.Has(UnlockFlag.Meter), s.Has(UnlockFlag.Tabs), Session.Eco.AutoUnlocked(0)));
            if (!force && _placed && key == _layoutKey) return;
            _layoutKey = key; _placed = true; _scale = scale; _window = new Vector2(i.Width, i.Height); _panel.scaleMode = PanelScaleMode.ConstantPixelSize; _panel.scale = scale;
            i.DrawerHeight = _drawer; Layout = LayoutSolver.Solve(i);
            Stage.Arrange(Layout, _window, i.SafeTop, i.LeftHanded); Stage.ShowMeter(s.Has(UnlockFlag.Meter), 1);
            Interface.Arrange(Layout, _window, Stage.CounterBox, Stage.BpmBox, Stage.MeterBox, Stage.KeyShift, Stage.Lift); Interface.ShowConsole(console, s.Has(UnlockFlag.Tabs)); Interface.Refresh();
        }

        public void SetDetent(Detent d) => _detent = d;
        public void TapForPreview() { Tap(true); Tap(false); }

        // ---- input ----
        void Drag(float up) { if (!_dragging) { _dragging = true; _dragFrom = _drawer; } _drawer = Mathf.Clamp(_dragFrom + up, Layout.DrawerPeek, Layout.DrawerFull); }
        void DragEnd(float up)
        {
            _dragging = false; float goal = _drawer + Mathf.Sign(up) * 40; float a = Mathf.Abs(goal - Layout.DrawerPeek), b = Mathf.Abs(goal - Layout.DrawerHalf), c = Mathf.Abs(goal - Layout.DrawerFull);
            _detent = a <= b && a <= c ? Detent.Peek : b <= c ? Detent.Half : Detent.Full; Haptics.Play(HapticKind.Detent, .7f);
        }

        void Tap(bool down)
        {
            Stage.PressKey(down); if (!down) return;
            Session.TapOutcome o = Session.Tap(); bool miss = o.Grade == Economy.TapGrade.Miss;
            Haptics.Play(miss ? HapticKind.Thump : HapticKind.Press, miss ? .8f : o.InTime ? 1 : .45f); if (o.InTime) _keyGlow = 1; if (miss) { _keyGlow = 0; Stage.Miss(); }
            if (o.Sync == Economy.SyncResult.Hit) Interface.Badge("IN SYNC", "+" + Format.Number(o.Bonus), 1.6f);
            else if (o.InTime) Interface.Badge($"IN TIME ×{Session.Eco.StreakBonus:0.0}", Session.Eco.TapRun >= 3 ? $"{Session.Eco.TapRun} in a row" : $"for {Session.B.streakBeats} beats", 1.1f);
            else if (miss) Interface.Badge(o.Offset < 0 ? "TOO EARLY" : o.Offset > 0 ? "TOO LATE" : "OFF BEAT", o.Lost >= 1 ? "−" + Format.Number(o.Lost) + " pulses" : Session.S.FirstTapUsed ? "Streak lost" : "Tap as a lamp meets the needle", 1.3f);
        }

        // ---- events ----
        void Beat(BeatResult r)
        {
            Balance b = Session.B; int big = Session.Big; if (r.Count > 0) Stage.Pulse();
            for (int i = 0; i < b.rings.Length; i++)
            {
                bool prime = (r.PrimeMask >> i & 1) != 0, echo = (r.EchoMask >> i & 1) != 0; if (!prime && !echo) continue;
                Stage.Dial.Hit(i, (int)(r.Beat % b.rings[i].prime)); if (!Session.S.Rings[i].Muted) Stage.Waterfall.Hit(i, echo, 1);
            }
            if (r.Count >= 2 && r.Count < big) Haptics.Play(HapticKind.Tick, .5f);
            if (r.Count < big) return;
            float strength = _dim ? .35f : Mathf.Min(1.6f, .75f + .25f * (r.Count - 2));
            if (_landIn <= 0 && (Host - _lastFlash >= 1 || Device != null)) { _lastFlash = (float)Host; Stage.Celebrate(strength, r.Count >= 5 && !_dim ? 1 : 0); }
            Stage.Waterfall.Align(1);
            Haptics.Play(r.Count >= 6 ? HapticKind.Grand : r.Count >= 4 ? HapticKind.Swell : HapticKind.Thump, 1);
            Interface.Badge($"{EventNames.Of(r.Count).ToUpperInvariant()} ×{Format.Number(Session.Eco.EventMultiplier(r.Count))}", "+" + Format.Number(r.Payout), 1.8f);
        }

        void Unlocked(UnlockFlag f) { if ((f & UnlockFlag.Meter) != 0) _meterSlide = 0; Interface.Refresh(); Haptics.Play(HapticKind.Detent, .6f); }

        void Prestiged(int tier, GhostReel reel)
        {
            _landIn = Stage.Bounce(_dim ? .4f : 1.5f, _dim ? 0 : 1, _reduceMotion); Stage.Dial.Sync(Session.S, Session.B, false); Haptics.Play(HapticKind.Grand, 1); Save();
            Interface.Badge(tier == 0 ? $"REEL {reel.Number:00}" : Session.B.tiers[tier].name.ToUpperInvariant(), _pendingGrant != null ? _pendingGrant.Name + " unlocked" : "Archived", 3); _pendingGrant = null;
        }

        float _landIn = -1;

        void RenderReels()
        {
            int job = ++_ghostJob; var reels = new System.Collections.Generic.List<GhostReel>(Session.S.Reels); DrumKit kit = Session.CurrentKit; Balance b = Session.B; PolyrhythmSynth synth = Session.Synth;
            Task.Run(() => { GhostTape t = GhostTape.Render(reels, b, kit); if (job == _ghostJob) synth.SetGhosts(t); });
        }

        // ---- settings, saving ----
        void ApplyAudioMode(Settings s) { if (Device == null) NativeBridge.SetAudioSessionMode(s.SoloAudio ? AudioSessionMode.Solo : AudioSessionMode.Mix); }
        bool _solo;
        void ApplySettings()
        {
            Settings s = Session.Settings; if (s.SoloAudio != _solo) { _solo = s.SoloAudio; ApplyAudioMode(s); }
            Haptics.Enabled = s.Haptics; Screen.sleepTimeout = s.KeepAwake ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
            _reduceMotion = NativeBridge.ReduceMotion; _dim = s.ReduceFlashes || NativeBridge.DimFlashingLights || _reduceMotion;
            Application.targetFrameRate = s.HighFrameRate && !NativeBridge.LowPowerMode ? 120 : 60;
            MeasureLatency(); _saveIn = Mathf.Min(_saveIn, 2);
        }
        void ApplyLook() { Stage.ApplyLook(Session.S.Faceplate, Session.S.Theme); _saveIn = Mathf.Min(_saveIn, 2); }

        void Save()
        {
            _saveIn = 15; if (_store == null) return; Session.Stamp(Utc, NativeBridge.MonotonicSeconds);
            try { _store.Write(Session.File); } catch (Exception e) { Debug.LogWarning("[Overwound] save failed: " + e.Message); }
        }

        void OnApplicationPause(bool paused)
        {
            if (Session == null || Device != null) return;
            _paused = paused; if (paused) { Save(); return; }
            Session.Resume(Utc, NativeBridge.MonotonicSeconds, Host); ApplySettings(); Haptics.Prepare(); _rest = Vector2.zero;
            if (Session.Away.Any && Session.Away.Counted >= 60 && !Interface.ModalOpen) Interface.OpenAway(Session.Away); Session.ClearAway();
        }
        void OnApplicationQuit() { if (Session != null && !_paused) Save(); }
        void OnEnable() => AudioSettings.OnAudioConfigurationChanged += RouteChanged;
        void OnDisable() => AudioSettings.OnAudioConfigurationChanged -= RouteChanged;
        void RouteChanged(bool device) { if (Session != null && Device == null) MeasureLatency(); }
        void MeasureLatency() { AudioSettings.GetDSPBufferSize(out int size, out _); Session.OutputLatency = NativeBridge.OutputLatencySeconds + (double)size / AudioSettings.outputSampleRate; Debug.Log($"[Overwound] audio block {size} at {AudioSettings.outputSampleRate} Hz, latency {Session.OutputLatency * 1000:0} ms"); }
    }
}

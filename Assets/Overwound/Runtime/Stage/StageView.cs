using System.Collections.Generic;
using Overwound.Core;
using UnityEngine;

namespace Overwound
{
    /// <summary>The physical machine: panel, plates, dial, scope, meter, counter and key, arranged from a <see cref="Layout"/>.</summary>
    public sealed class StageView : MonoBehaviour
    {
        public StageRig Rig { get; private set; }
        public DialView Dial { get; private set; }
        public WaterfallView Waterfall { get; private set; }
        public CounterView Pulses { get; private set; }
        public CounterView Bpm { get; private set; }
        public Box MeterBox { get; private set; }
        public Box CounterBox { get; private set; }
        public Box BpmBox { get; private set; }

        public void ApplyLook(string faceplate, string theme) { Looks.Panel(_wood.GetComponent<MeshRenderer>().sharedMaterial, faceplate); Looks.Scope(Waterfall.Material, theme); }

        Materials _m; StageAssets _a; readonly MeshKit _kit = new MeshKit();
        Material _gunmetal, _champagne, _black, _screw, _glow, _meterMat, _keyCap, _glass;
        GameObject _wood, _hud, _console, _scope, _scopeGlass, _meter, _meterFace, _glowQuad, _key, _keyRing;
        readonly List<GameObject> _screws = new List<GameObject>(); int _screwsUsed; Mesh _screwMesh, _slotMesh;
        /// <summary>How far the printed legend has to move to sit on the raised key, in points.</summary>
        public Vector2 KeyShift { get; private set; }
        /// <summary>0 with the drawer flush, 1 when it rides over the dial.</summary>
        public float Lift { get; private set; }
        Material _collar; float _pulse;
        Transform _deck; Box _fall; Layout _layout; Vector2 _window;
        float _age = 9, _strength, _rays, _needle = 1, _needleV, _press;
        static readonly int Align = Shader.PropertyToID("_StudioAlign"), State = Shader.PropertyToID("_State"), Value = Shader.PropertyToID("_Value"), Emission = Shader.PropertyToID("_Emission");
        static readonly Color Cyan = new Color(.35f, 2.0f, 2.2f), Coral = new Color(2.3f, .46f, .22f);

        public void Init(Camera cam, StageAssets assets)
        {
            _a = assets; _m = new Materials(assets);
            Rig = gameObject.AddComponent<StageRig>(); Rig.Init(cam);
            _gunmetal = _m.Make(Finish.Gunmetal); _champagne = _m.Make(Finish.Champagne); _black = _m.Make(Finish.Paint); _screw = _m.Make(Finish.Steel); _screw.SetFloat("_GrainDepth", .15f);
            Material trim = _m.Make(Finish.Polished); trim.SetColor("_BaseColor", new Color(.90f, .80f, .64f)); _champagne = trim;
            _deck = new GameObject("Drawer").transform; _deck.SetParent(transform, false);
            _wood = Part("Panel", _kit.Plate(Vector2.one, .001f, .01f, .0005f).Build("Panel"), _m.Make(Finish.Wood));
            _hud = Part("Header plate", new Mesh(), _gunmetal); _console = Part("Console plate", new Mesh(), _gunmetal);
            _scope = Part("Scope frame", new Mesh(), _champagne);
            _glass = _m.Make(Finish.Paint); _glass.SetColor("_BaseColor", new Color(.012f, .010f, .009f)); _glass.SetFloat("_Bump", 0); _glass.SetFloat("_Roughness", .5f); _glass.SetFloat("_Lift", .30f);
            _scopeGlass = Part("Scope well", new Mesh(), _glass);
            Dial = Child<DialView>("Dial"); Dial.Init(_m);
            Waterfall = Child<WaterfallView>("Waterfall"); Waterfall.Init(assets);
            Pulses = Child<CounterView>("Pulse counter"); Pulses.Init(assets, _black, _kit, 6, 1, false);
            Bpm = Child<CounterView>("BPM readout"); Bpm.Init(assets, _black, _kit, 3, 0, true);

            _meter = Part("Meter case", new Mesh(), _black);
            _meterMat = new Material(assets.meter); _meterMat.SetTexture("_Face", assets.meterFace);
            _meterFace = Part("Meter face", CounterView.Quad(), _meterMat); _meterFace.transform.SetParent(_meter.transform, false);

            _glow = new Material(assets.glow); _glow.SetColor("_Color", Cyan);
            _glowQuad = Part("Alignment light", CounterView.Quad(), _glow);

            _keyRing = Part("Key collar", _kit.Lathe(new[] { new MeshKit.P(.80f, .02f, .3f), new MeshKit.P(.80f, .16f), new MeshKit.P(.86f, .20f), new MeshKit.P(.97f, .20f), new MeshKit.P(1, .15f), new MeshKit.P(1, 0, .4f) }, 128, .012f).Build("Collar"), _collar = _m.Make(Finish.Champagne));
            _keyCap = _m.Make(Finish.Ivory); _keyCap.SetFloat("_Lift", 1.65f);
            var cap = new List<MeshKit.P>(); for (int i = 0; i <= 10; i++) { float t = i / 10f; cap.Add(new MeshKit.P(.70f * t, .20f + .07f * t * t)); }
            cap.Add(new MeshKit.P(.765f, .25f)); cap.Add(new MeshKit.P(.775f, .21f)); cap.Add(new MeshKit.P(.775f, 0, .3f));
            _key = Part("Key", _kit.Lathe(cap, 128, .01f).Build("Key"), _keyCap);

            _console.transform.SetParent(_deck, false); _key.transform.SetParent(_deck, false); _keyRing.transform.SetParent(_deck, false);
            _screwMesh = DialView.ScrewMesh(_kit); _slotMesh = _kit.Sector(-.66f, .66f, 0, .11f, .47f, .1f).Build("Slot");
        }

        T Child<T>(string n) where T : Component { var g = new GameObject(n); g.transform.SetParent(transform, false); return g.AddComponent<T>(); }

        GameObject Part(string n, Mesh m, Material mat)
        {
            var g = new GameObject(n); g.transform.SetParent(transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = mat; return g;
        }

        static void Swap(GameObject g, Mesh m) { var f = g.GetComponent<MeshFilter>(); if (f.sharedMesh) { if (Application.isPlaying) Destroy(f.sharedMesh); else DestroyImmediate(f.sharedMesh); } f.sharedMesh = m; }

        readonly Dictionary<GameObject, Vector4> _sizes = new Dictionary<GameObject, Vector4>();
        void PlatePart(GameObject g, Box b, float radius, float height, float bevel, float skirt = .5f)
        {
            var size = new Vector4(b.W, b.H, radius, height); if (_sizes.TryGetValue(g, out Vector4 was) && was == size) { g.transform.localPosition = StageRig.At(b.Cx, b.Cy); return; } _sizes[g] = size;
            Swap(g, _kit.Plate(new Vector2(b.W, b.H) / StageRig.Unit, radius / StageRig.Unit, height / StageRig.Unit, bevel / StageRig.Unit, 1, default, 0, skirt).Build(g.name));
            g.transform.localPosition = StageRig.At(b.Cx, b.Cy);
        }

        void Screw(float x, float y, float z, float r)
        {
            int i = _screwsUsed++; bool made = i >= _screws.Count; if (made) _screws.Add(Part("Screw", _screwMesh, _screw)); GameObject s = _screws[i]; s.SetActive(true); s.transform.SetParent(z > 8 ? _deck : transform, false);
            s.transform.localPosition = StageRig.At(x, y, -z / StageRig.Unit); s.transform.localScale = Vector3.one * r / StageRig.Unit;
            s.transform.localRotation = Quaternion.Euler(0, 0, 23 + i * 67);
            if (!made) return; var slot = Part("Slot", _slotMesh, _glass); slot.transform.SetParent(s.transform, false);
        }

        public void Arrange(in Layout l, Vector2 window, float safeTop, bool leftHanded = false)
        {
            _layout = l; _window = window; Rig.Focus = l.Dial.W > 0 ? new Vector2(l.Dial.Cx, -l.Dial.Cy) / StageRig.Unit : new Vector2(window.x, -window.y) / (2 * StageRig.Unit);
            _wood.transform.localPosition = StageRig.At(window.x / 2, window.y / 2, .01f);
            _wood.transform.localScale = new Vector3(window.x / StageRig.Unit + 4, window.y / StageRig.Unit + 4, 1);
            foreach (GameObject s in _screws) s.SetActive(false); _screwsUsed = 0;

            const float plate = 7, over = 30; // plates run past the edges of the glass
            Box h = l.Hud; float left = h.X, right = h.Right;
            if (left < 80 && !(l.ConsoleIsPanel && leftHanded)) left = -over; if (window.x - right < 40 && !(l.ConsoleIsPanel && !leftHanded)) right = window.x + over;
            PlatePart(_hud, new Box(left, -over, right - left, h.Bottom + over), 5, plate, 1.6f);
            Box c = l.Console; float cl = c.X < 80 ? -over : c.X, cr = window.x - c.Right < 40 ? window.x + over : c.Right, ct = l.ConsoleIsPanel ? -over : c.Y;
            PlatePart(_console, new Box(cl, ct, cr - cl, window.y + over * 2), 5, plate + 3, 1.8f);
            // A drawer opened over the dial rides in front of it, shrunk just enough to stay on the interface grid.
            float lift = l.ConsoleIsPanel || l.Dial.W <= 0 ? 0 : .8f * Mathf.SmoothStep(0, 1, (l.Dial.Bottom + 60 - c.Y) / 50), shrink = 1 - lift / StageRig.Distance;
            Vector3 mid = Rig.Focus; Lift = lift / .8f; _deck.localScale = new Vector3(shrink, shrink, 1); _deck.localPosition = new Vector3(mid.x * (1 - shrink), mid.y * (1 - shrink), -lift);
            float sr = l.Class == LayoutClass.Regular || window.x >= 900 ? 5.5f : 4.2f, inset = sr + 6;
            Screw(h.X + inset, h.Bottom - inset, plate, sr); Screw(h.Right - inset, h.Bottom - inset, plate, sr);
            if (!l.ConsoleIsPanel) { Screw(c.X + inset, c.Y + inset, plate + 3, sr); Screw(c.Right - inset, c.Y + inset, plate + 3, sr); }
            else { Screw(c.X + inset, Mathf.Max(c.Y, 6) + inset, plate + 3, sr); Screw(c.Right - inset, Mathf.Max(c.Y, 6) + inset, plate + 3, sr); Screw(c.X + inset, c.Bottom - inset, plate + 3, sr); Screw(c.Right - inset, c.Bottom - inset, plate + 3, sr); }

            float kh = (Inside(l.Tap, l.Console) ? .10f : 0) + l.Tap.W / 200 * .26f; KeyShift = (new Vector2(l.Tap.Cx, l.Tap.Cy) - new Vector2(Rig.Focus.x, -Rig.Focus.y) * StageRig.Unit) * (kh / (StageRig.Distance - kh));
            Dial.gameObject.SetActive(l.Dial.W > 0);
            if (l.Dial.W > 0) Dial.Place(new Vector2(l.Dial.Cx, l.Dial.Cy), l.Dial.W);
            _glowQuad.SetActive(l.Dial.W > 0);
            _glowQuad.transform.localPosition = StageRig.At(l.Dial.Cx, l.Dial.Cy, -.6f); _glowQuad.transform.localScale = Vector3.one * (l.Dial.W / StageRig.Unit * 1.9f);

            bool fall = l.Waterfall.W > 0; _scope.SetActive(fall); _scopeGlass.SetActive(fall); Waterfall.gameObject.SetActive(fall);
            if (fall)
            {
                float m = window.x >= 700 ? 22 : 14; Box w = l.Waterfall; _fall = new Box(w.X + m, w.Y + 4, w.W - m * 2, w.H - 16);
                var fs = new Vector4(_fall.W, _fall.H, 1, 1);
                if (!_sizes.TryGetValue(_scope, out Vector4 old) || old != fs) { _sizes[_scope] = fs; Swap(_scope, _kit.Frame(new Vector2(_fall.W, _fall.H) / StageRig.Unit, .10f, .045f, .035f).Build("Scope frame")); Swap(_scopeGlass, _kit.Plate(new Vector2(_fall.W, _fall.H) / StageRig.Unit, .10f, .004f, .001f).Build("Scope well")); }
                _scope.transform.localPosition = StageRig.At(_fall.Cx, _fall.Cy);
                _scopeGlass.transform.localPosition = StageRig.At(_fall.Cx, _fall.Cy);
            }

            float ch = Mathf.Min(38, h.H * .50f); if (l.Class == LayoutClass.Regular || (l.ConsoleIsPanel && window.y > 600)) ch = 44;
            float cy = h.Y + (h.H < 60 ? h.H * .38f : h.H * (l.ConsoleIsPanel ? .34f : .40f));
            CounterBox = new Box(h.X + 16, cy - ch / 2, ch * 4.3f, ch); BpmBox = new Box(h.Right - 16 - ch * 1.9f, cy - ch / 2, ch * 1.9f, ch);
            Pulses.Place(new Vector2(CounterBox.Cx, cy), new Vector2(CounterBox.W, ch), plate); Bpm.Place(new Vector2(BpmBox.Cx, cy), new Vector2(BpmBox.W, ch), plate);
        }

        /// <summary>Puts the meter in the shelf below the dial.</summary>
        public void ShowMeter(bool on, float slide)
        {
            on &= _layout.Shelf.W > 0; _meter.SetActive(on); if (!on) return;
            bool big = _window.x >= 700 && _window.y >= 700; float mw = big ? 148 : 92, mh = big ? 88 : 56;
            float x = _layout.Shelf.X + 2, y = _layout.Shelf.Bottom - mh - 6;
            var b = new Box(x - (1 - slide) * 200, y, mw, mh);
            if (b.W != MeterBox.W || b.H != MeterBox.H || b.X != MeterBox.X || b.Y != MeterBox.Y)
            {
                MeterBox = b; PlatePart(_meter, b, 7, 9, 2.4f);
                _meterFace.transform.localPosition = new Vector3(0, 0, -.092f); _meterFace.transform.localScale = new Vector3((mw - 11) / 100, (mh - 11) / 100, 1);
                _meterMat.SetFloat("_Aspect", (mw - 11) / (mh - 11));
            }
        }

        /// <summary>Starts the light of an alignment. Strength 1 is an ordinary Triad.</summary>
        public void Celebrate(float strength, float rays) { _age = 0; _strength = strength; _rays = rays; Tint(Cyan); }
        /// <summary>Winds the finished run in, then answers with a coral wave as fresh tape lands. Cyan stays reserved for alignments.</summary>
        public float Bounce(float strength, float rays, bool still)
        {
            float wait = still ? 0 : Dial.WindIn(); _age = -wait - (still ? 0 : .30f); _strength = strength; _rays = rays; Tint(Coral); return -_age;
        }
        void Tint(Color c) { _light = c; _glow.SetColor("_Color", c); }
        Color _light = Cyan;
        /// <summary>A lamp is under the needle: the key collar answers, which shows when to tap.</summary>
        public void Pulse() => _pulse = 1;
        /// <summary>A tap out of time: the collar flares coral.</summary>
        public void Miss() => _miss = 1;
        float _miss;
        public void PressKey(bool down) => _press = down ? 1 : Mathf.Min(_press, .99f);

        public void Pose(double beat, GameState s, Balance b, float health, float dt, int streak, float keyGlow)
        {
            Dial.Pose(beat, s, b, dt);
            if (_layout.Waterfall.W > 0) { Vector3 c = StageRig.At(_fall.Cx, _fall.Cy); Waterfall.Pose(new Vector2(c.x, c.y), new Vector2(_fall.W - 6, _fall.H - 6) / 200, dt); }

            _age += dt; float k = _strength * Mathf.Exp(-Mathf.Max(0, _age - .05f) * 5.5f) * Mathf.Clamp01(_age * 20);
            Shader.SetGlobalVector(Align, new Vector4(_light.r, _light.g, _light.b, k * 1.1f));
            _glow.SetVector(State, new Vector4(Mathf.Max(0, _age), _age < 3 ? _strength : 0, _rays, 1.9f)); _glowQuad.SetActive(_layout.Dial.W > 0 && _age >= 0 && _age < 3 && _strength > 0);

            // The meter movement is a damped spring with a little overshoot, like the real thing.
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f) { float st = Mathf.Min(left, .008f); _needleV += ((health - _needle) * 110 - _needleV * 13) * st; _needle += _needleV * st; }
            _meterMat.SetFloat(Value, Mathf.Clamp(_needle, -.03f, 1.03f));

            if (_press < 1) _press = Mathf.Max(0, _press - dt * 9);
            Box t = _layout.Tap; float r = t.W / 200, base0 = (_layout.Console.W > 0 && Inside(t, _layout.Console) ? 10 : 0) / StageRig.Unit;
            Vector3 at = StageRig.At(t.Cx, t.Cy, -base0);
            _keyRing.transform.localPosition = at; _keyRing.transform.localScale = Vector3.one * r;
            _key.transform.localPosition = at + new Vector3(0, 0, _press * r * .10f); _key.transform.localScale = Vector3.one * r;
            _pulse *= Mathf.Exp(-dt * 8); _miss *= Mathf.Exp(-dt * 5); _collar.SetColor(Emission, new Color(1, .42f, .08f, 0) * ((.75f * _pulse + .8f * keyGlow) * (1 - _miss)) + new Color(1, .10f, .05f, 0) * (1.1f * _miss));
            _keyCap.SetColor(Emission, new Color(.95f, .40f, .08f, 0) * (.10f * streak + .55f * keyGlow + .10f * _press));
        }

        static bool Inside(in Box a, in Box b) => a.Cx > b.X && a.Cx < b.Right && a.Cy > b.Y && a.Cy < b.Bottom;
        public void ShowKey(bool on) { _key.SetActive(on); _keyRing.SetActive(on); }
    }
}

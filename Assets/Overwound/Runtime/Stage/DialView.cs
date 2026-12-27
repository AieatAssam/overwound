using System.Collections.Generic;
using Overwound.Core;
using UnityEngine;
using P = Overwound.MeshKit.P;

namespace Overwound
{
    /// <summary>The dial: a champagne bezel, one machined reel per owned ring, a black hub and a fixed brass needle. Built at radius 1.</summary>
    public sealed class DialView : MonoBehaviour
    {
        public const float Inner = .235f, Outer = .868f;
        const float RingHeight = .060f, RingBase = .018f;

        sealed class Reel
        {
            public int Index, Prime; public GameObject Go; public Material Mat; public Mesh Mesh; public float R0, R1, Drop = 1, Lamp, Eye1, Eye2; public float BuiltR0 = -1, BuiltR1 = -1; public int Echoes; public bool Unwinds; public float From0, From1, Wait;
        }

        Materials _materials;
        readonly List<Reel> _reels = new List<Reel>(), _leaving = new List<Reel>(); float _wind = -1, _windEnd;
        const float Stagger = .075f, Travel = .62f;
        static readonly int Radii = Shader.PropertyToID("_Radii"), Plate = Shader.PropertyToID("_Plate"), Beats = Shader.PropertyToID("_Beats"), Lamp = Shader.PropertyToID("_Lamp"), Needle = Shader.PropertyToID("_StudioNeedle");
        public float Radius { get; private set; } = 1;

        GameObject Part(string n, Mesh m, Material mat, Transform parent = null)
        {
            var g = new GameObject(n); g.transform.SetParent(parent ? parent : transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return g;
        }

        public void Init(Materials m)
        {
            _materials = m; var k = new MeshKit();
            Material champagne = m.Make(Finish.Champagne), black = m.Make(Finish.Black), brass = m.Make(Finish.Brass), tape = m.Make(Finish.Tape), steel = m.Make(Finish.Steel);

            tape.SetColor("_BaseColor", new Color(.17f, .13f, .11f)); // the deck stays darker than the tape seen through the reels, so each ring reads as one object
            Part("Bezel", k.Lathe(new[] { new P(.930f, .020f, .5f), new P(.930f, .074f), new P(.945f, .092f), new P(.984f, .092f), new P(1, .072f), new P(1, 0, .5f) }, 256, .005f).Build("Bezel"), champagne);
            Part("Tape pack", k.Lathe(new[] { new P(0, .004f, .8f), new P(.55f, .004f, .8f), new P(.90f, .004f, .45f) }, 256, 0).Build("Pack"), tape);
            Part("Scale", k.Lathe(new[] { new P(.872f, .004f, .4f), new P(.872f, .030f, .9f), new P(.931f, .030f, .55f) }, 256, .004f).Build("Scale"), black);

            for (int i = 0; i < 60; i++)
            {
                bool major = i % 5 == 0;
                k.Sector(major ? .884f : .897f, .916f, Mathf.PI * .5f + i * Mathf.PI / 30, major ? .0032f : .0017f, .0312f);
            }
            Material ink = m.Make(Finish.Paint); ink.SetColor("_BaseColor", new Color(.80f, .74f, .62f)); ink.SetFloat("_Bump", 0);
            Part("Ticks", k.Build("Ticks"), ink);

            Part("Hub", k.Lathe(new[] { new P(.062f, .100f, .6f), new P(.120f, .100f), new P(.128f, .092f), new P(.178f, .092f), new P(.205f, .080f), new P(.205f, .004f, .4f) }, 160, .004f).Build("Hub"), black);
            for (int i = 0; i < 3; i++)
            {
                float a = (30 + i * 120) * Mathf.Deg2Rad;
                GameObject s = Part("Screw", ScrewMesh(k), steel); s.transform.localPosition = new Vector3(Mathf.Cos(a) * .153f, Mathf.Sin(a) * .153f, -.092f);
                s.transform.localScale = Vector3.one * .0135f; s.transform.localRotation = Quaternion.Euler(0, 0, 17 + i * 71);
                Part("Slot", k.Sector(-.62f, .62f, 0, .13f, .47f, .15f).Build("Slot"), black, s.transform);
            }
            Material needle = m.Make(Finish.Polished); needle.SetFloat("_Roughness", .30f); needle.SetFloat("_Lift", .92f); needle.SetFloat("_Anchor", 1); needle.SetColor("_BaseColor", new Color(1, .80f, .47f));
            // The needle pivots under the cap and reaches over the rings to the scale.
            Part("Needle", NeedleMesh(k), needle);
            Part("Cap", k.Lathe(Dome(.074f, .100f, .176f), 96, .003f).Build("Cap"), brass);
        }

        static List<P> Dome(float r, float baseH, float topH)
        {
            var o = new List<P> { new P(0, topH) };
            float side = topH - .022f;
            for (int i = 1; i <= 10; i++) { float t = i / 10f; o.Add(new P(r * .80f * t, topH - .006f * t * t)); }
            o.Add(new P(r * .93f, side + .010f)); o.Add(new P(r, side)); o.Add(new P(r, baseH, .4f));
            return o;
        }

        public static Mesh ScrewMesh(MeshKit k) => k.Lathe(new[] { new P(0, .46f), new P(.5f, .42f), new P(.86f, .26f), new P(1, .1f), new P(1, 0, .4f) }, 32, .05f).Build("Screw");

        static Mesh NeedleMesh(MeshKit k)
        {
            // A ridged blade: two facets meeting along the spine, so it always splits light from dark.
            var m = new Mesh { name = "Needle" }; var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>(); var c = new List<Color>();
            float[] y = { -.02f, .80f, .845f, .905f, .952f }; float[] w = { .0082f, .0082f, .0082f, .026f, .026f }; const float z = .128f, h = .016f;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i + 1 < y.Length; i++)
                {
                    int b = v.Count;
                    v.Add(new Vector3(0, y[i], -z - h)); v.Add(new Vector3(side * w[i], y[i], -z)); v.Add(new Vector3(0, y[i + 1], -z - h)); v.Add(new Vector3(side * w[i + 1], y[i + 1], -z));
                    for (int q = 0; q < 4; q++) { c.Add(Color.white); n.Add(new Vector3(side * .20f, Mathf.Lerp(.27f, .11f, y[i + q / 2]), -1).normalized); }
                    if (side > 0) t.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 }); else t.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });
                }
            // Pointer tip.
            for (int side = -1; side <= 1; side += 2)
            {
                int b = v.Count; var nn = new Vector3(side * .20f, .11f, -1).normalized;
                v.Add(new Vector3(0, .952f, -z - h)); v.Add(new Vector3(side * .026f, .952f, -z)); v.Add(new Vector3(0, .982f, -z));
                for (int q = 0; q < 3; q++) { n.Add(nn); c.Add(Color.white); }
                if (side > 0) t.AddRange(new[] { b, b + 2, b + 1 }); else t.AddRange(new[] { b, b + 1, b + 2 });
            }
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
        }

        public void Place(Vector2 centrePoints, float diameterPoints)
        {
            Radius = diameterPoints * .5f / StageRig.Unit;
            transform.localPosition = StageRig.At(centrePoints.x, centrePoints.y); transform.localScale = Vector3.one * Radius;
            Shader.SetGlobalVector(Needle, new Vector4(transform.localPosition.x, transform.localPosition.y, Radius, 0));
        }

        /// <summary>The run is over: every reel spins back and winds in under the hub, innermost first. Returns the seconds until fresh tape drops in.</summary>
        public float WindIn()
        {
            foreach (Reel r in _leaving) Remove(r); _leaving.Clear();
            for (int i = 0; i < _reels.Count; i++) { Reel r = _reels[i]; r.From0 = r.R0; r.From1 = r.R1; r.Wait = .18f + i * Stagger; r.Drop = 0; _leaving.Add(r); }
            _reels.Clear(); _wind = 0; return _windEnd = .18f + Mathf.Max(0, _leaving.Count - 1) * Stagger + Travel;
        }
        static void Remove(Reel r) { Kill(r.Go); Kill(r.Mat); Kill(r.Mesh); }

        /// <summary>Makes the reels match what is owned. New ones rise out of the deck, clear of the needle, while the others make room.</summary>
        public void Sync(GameState s, Balance b, bool instant)
        {
            for (int i = _reels.Count - 1; i >= 0; i--)
                if (!s.Rings[_reels[i].Index].Owned) { Remove(_reels[i]); _reels.RemoveAt(i); }
            for (int i = 0; i < s.Rings.Length; i++)
            {
                if (!s.Rings[i].Owned || _reels.Exists(r => r.Index == i)) continue;
                var mat = _materials.Ring();
                var reel = new Reel { Lamp = instant ? 0 : 1, Index = i, Prime = b.rings[i].prime, Mat = mat, Mesh = new Mesh(), Drop = instant ? 0 : _wind >= 0 ? 1 + Mathf.Max(0, _windEnd - _wind - .12f) / .55f : 1 };
                if (!instant && _wind >= 0) { reel.Unwinds = true; reel.R0 = .085f; reel.R1 = .195f; }
                reel.Go = Part("Ring " + reel.Prime, reel.Mesh, mat); _reels.Add(reel);
            }
            _reels.Sort((x, y) => x.Index.CompareTo(y.Index));
            if (instant) Step(100);
        }

        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void Step(float dt)
        {
            int lanes = Mathf.Max(3, _reels.Count); float pitch = (Outer - Inner) / lanes, gap = Mathf.Lerp(.040f, .018f, Mathf.InverseLerp(3, 8, lanes));
            float ease = 1 - Mathf.Exp(-dt * 7);
            for (int i = 0; i < _reels.Count; i++)
            {
                Reel r = _reels[i]; if (r.Unwinds && r.Drop > 1) { r.Drop -= dt / .55f; continue; }
                float r0 = Inner + pitch * i + gap * .5f, r1 = r0 + pitch - gap;
                bool fresh = r.R1 == 0;
                r.R0 = fresh ? r0 : Mathf.Lerp(r.R0, r0, ease); r.R1 = fresh ? r1 : Mathf.Lerp(r.R1, r1, ease);
                if (Mathf.Abs(r.R0 - r0) < .0003f) r.R0 = r0; if (Mathf.Abs(r.R1 - r1) < .0003f) r.R1 = r1;
                r.Drop = Mathf.Max(0, r.Drop - dt / .55f);
                if (r.R0 != r.BuiltR0 || r.R1 != r.BuiltR1) Rebuild(r);
            }
        }

        static readonly MeshKit Shaper = new MeshKit(); static readonly P[] Profile = new P[5];
        static void Rebuild(Reel r)
        {
            r.BuiltR0 = r.R0; r.BuiltR1 = r.R1;
            Profile[0] = new P(r.R0, 0, .35f); Profile[1] = new P(r.R0, RingHeight); Profile[2] = new P((r.R0 + r.R1) * .5f, RingHeight); Profile[3] = new P(r.R1, RingHeight); Profile[4] = new P(r.R1, 0, .35f);
            Shaper.Lathe(Profile, 192, .0065f).Build(r.Mesh);
        }

        /// <summary>Lights a ring's lamp after a hit.</summary>
        public void Hit(int ring, int which) { foreach (Reel r in _reels) if (r.Index == ring) { if (which == 0) r.Lamp = 1; else if (which == 1) r.Eye1 = 1; else r.Eye2 = 1; } }

        public void Pose(double beat, GameState s, Balance b, float dt)
        {
            Step(dt); Wind(dt);
            float decay = Mathf.Exp(-dt * 6.5f);
            foreach (Reel r in _reels)
            {
                bool waiting = r.Drop > 1; if (r.Go.activeSelf == waiting) r.Go.SetActive(!waiting); r.Echoes = s.Rings[r.Index].Echoes;
                Dress(r, beat, 0, b, s.Rings[r.Index].Muted, decay);
            }
            float back = _wind < 0 ? 0 : _wind / _windEnd; back = back * back * (1.6f - .6f * back) * 540;
            foreach (Reel r in _leaving) Dress(r, beat, back / (1 + r.Index * .22f), b, false, decay);
        }

        void Wind(float dt)
        {
            if (_wind < 0) return; _wind += dt;
            for (int i = _leaving.Count - 1; i >= 0; i--)
            {
                Reel r = _leaving[i]; float u = Mathf.Clamp01((_wind - r.Wait) / Travel); u = u * u * (2.2f - 1.2f * u);
                if (u >= 1) { Remove(r); _leaving.RemoveAt(i); continue; }
                r.R0 = Mathf.Lerp(r.From0, .085f, u); r.R1 = Mathf.Lerp(r.From1, .195f, u); if (u > 0) Rebuild(r);
            }
            if (_wind >= _windEnd && _leaving.Count == 0) _wind = -1;
        }

        void Dress(Reel r, double beat, float turned, Balance b, bool muted, float decay)
        {
            {
                double phase = beat / r.Prime; phase -= System.Math.Floor(phase);
                float drop = r.Unwinds ? 0 : Mathf.Min(1, r.Drop); drop *= drop * drop;
                r.Go.transform.localRotation = Quaternion.Euler(0, 0, (float)(-360 * phase) + turned);
                r.Go.transform.localPosition = new Vector3(0, 0, -RingBase + drop * .085f);
                r.Lamp *= decay; r.Eye1 *= decay; r.Eye2 *= decay;
                float mid = (r.R0 + r.R1) * .5f, half = (r.R1 - r.R0) * .5f;
                float spoke = Mathf.Min(mid * Mathf.PI / r.Prime * .46f, half * .62f);
                RingSpec spec = b.rings[r.Index];
                // The prime is engraved on the free spoke nearest the far side, which is made wide enough to carry it.
                float point = 1 / Mathf.Max(1e-4f, Radius * StageRig.Unit), tall = Mathf.Min(half * .66f, 11 * point); int free = -1;
                for (int k = 1; k < r.Prime; k++) if (!(r.Echoes > 0 && k == spec.echo1Beat) && !(r.Echoes > 1 && k == spec.echo2Beat) && (free < 0 || Mathf.Abs(k - r.Prime * .5f) < Mathf.Abs(free - r.Prime * .5f))) free = k;
                if (tall < 2.2f * point) free = -1;
                r.Mat.SetVector(Radii, new Vector4(r.R0, r.R1, spoke, r.Index));
                r.Mat.SetVector(Plate, new Vector4(free, Mathf.Max(spoke, tall * (r.Prime > 9 ? .98f : .72f)), tall, point));
                r.Mat.SetVector(Beats, new Vector4(r.Prime, spec.echo1Beat, spec.echo2Beat, r.Echoes));
                float idle = muted ? .10f : .55f, peak = muted ? .3f : 2.4f;
                r.Mat.SetVector(Lamp, new Vector4(idle + peak * r.Lamp, idle * .75f + peak * .7f * r.Eye1, idle * .75f + peak * .7f * r.Eye2, 1));
            }
        }
    }
}

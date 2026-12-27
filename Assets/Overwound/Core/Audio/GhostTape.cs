using System;
using System.Collections.Generic;

namespace Overwound.Core
{
    /// <summary>
    /// The archived runs as audible loops. Each reel is rendered again from its recipe, at its own tempo and wear, away from the audio
    /// thread. The finished object is handed over whole and only read from then on.
    /// </summary>
    public sealed class GhostTape
    {
        public const int Rate = 12000, Beats = 32;
        readonly float[][] _loops; readonly double[] _at; readonly float _gain;

        GhostTape(List<float[]> loops)
        {
            _loops = loops.ToArray(); _at = new double[_loops.Length];
            _gain = _loops.Length == 0 ? 0 : (float)(0.34 / Math.Sqrt(_loops.Length));
        }

        /// <summary>Slow: call from a worker thread. Only the newest reels play, and of those the ones that are not muted.</summary>
        public static GhostTape Render(IReadOnlyList<GhostReel> reels, Balance b, DrumKit kit)
        {
            var loops = new List<float[]>();
            for (int i = reels.Count - 1; i >= Math.Max(0, reels.Count - b.ghostsPlaying); i--) if (!reels[i].Muted) loops.Add(Loop(reels[i], b, kit));
            return new GhostTape(loops);
        }

        static float[] Loop(GhostReel g, Balance b, DrumKit kit)
        {
            double perBeat = Rate * 60.0 / Math.Max(30, g.Bpm); int length = (int)(perBeat * Beats);
            var o = new float[length];
            for (int beat = 1; beat <= Beats; beat++)
                for (int r = 0; r < g.Primes.Length; r++)
                {
                    int index = Array.FindIndex(b.rings, s => s.prime == g.Primes[r]); if (index < 0) continue;
                    RingSpec spec = b.rings[index]; int phase = beat % spec.prime;
                    bool echo = (g.Echoes[r] >= 1 && phase == spec.echo1Beat) || (g.Echoes[r] >= 2 && phase == spec.echo2Beat);
                    if (phase != 0 && !echo) continue;
                    var v = new PercussionVoice(); v.Trigger((VoiceKind)index, echo, 0.5f, Rate, g.Seed + (uint)(beat * 131 + r), kit);
                    int at = (int)(perBeat * (beat - 1));
                    for (int n = 0; n < Rate * 2 && v.Active; n++) o[(at + n) % length] += v.Next(); // tails wrap round the splice
                }
            // Worn reels are duller still.
            double k = 1 - Math.Exp(-2 * Math.PI * (900 + 3500 * g.Health) / Rate), lp = 0;
            for (int pass = 0; pass < 2; pass++) for (int n = 0; n < length; n++) { lp += k * (o[n] - lp); if (pass == 1) o[n] = (float)lp; }
            return o;
        }

        internal float Next(double sampleRate)
        {
            float sum = 0; double step = Rate / sampleRate;
            for (int i = 0; i < _loops.Length; i++)
            {
                float[] l = _loops[i]; double at = _at[i]; int a = (int)at, c = a + 1 == l.Length ? 0 : a + 1; float t = (float)(at - a);
                sum += l[a] + (l[c] - l[a]) * t;
                at += step; if (at >= l.Length) at -= l.Length; _at[i] = at;
            }
            return sum * _gain;
        }
    }
}

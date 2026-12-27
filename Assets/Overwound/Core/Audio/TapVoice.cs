using System;

namespace Overwound.Core
{
    /// <summary>What the machine answers when the player presses TAP.</summary>
    public enum TapSound { Click, Good, Sync, Miss }

    /// <summary>
    /// The player's own voice. It skips the tape, so it answers in the same audio block as the press and stays clear however worn the tape is.
    /// </summary>
    public struct TapVoice
    {
        const double Tau = 2 * Math.PI;
        // A minor pentatonic from E5, the key the pitched rings sit in. Every tap in time climbs a step; at the top it keeps moving.
        static readonly double[] Ladder = { 659.26, 783.99, 880.00, 1046.50, 1174.66, 1318.51, 1567.98, 1760.00 };
        static readonly int[] Top = { 5, 7, 4, 6 };
        public static double Pitch(int step) => step < 0 ? Ladder[0] : step < 8 ? Ladder[step] : Ladder[Top[(step - 8) & 3]];

        bool _active, _miss; int _wait;
        double _p1, _p2, _p3, _pk, _i1, _i2, _i3, _ik, _bend, _bendTo;
        float _a1, _a2, _a3, _ak, _an, _d1, _d2, _d3, _dk, _dn, _lp, _lpCoef, _in, _inStep, _last; uint _rng;
        public bool Active => _active;
        public void Stop() => _active = false;

        static float Decay(double seconds, double fs) => (float)Math.Exp(-6.9078 / (seconds * fs)); // to -60 dB

        void Begin(double fs, double wait, uint seed)
        {
            _active = true; _miss = false; _wait = (int)(wait * fs); _p1 = _p2 = _p3 = _pk = 0; _a1 = _a2 = _a3 = _ak = _an = 0; _d1 = _d2 = _d3 = _dk = _dn = 0;
            _ik = 0; _bend = _bendTo = 1; _lp = _last = 0; _in = 0; _inStep = (float)(1 / (0.0006 * fs)); _rng = seed | 1u;
        }

        /// <summary>The key itself: a dry wooden knock.</summary>
        public void Knock(double fs, float gain, uint seed)
        {
            Begin(fs, 0, seed); _ik = 210 / fs; _ak = .40f * gain; _dk = Decay(.07, fs); _an = .16f * gain; _dn = Decay(.012, fs);
        }

        /// <summary>A struck brass tine with the knock under it.</summary>
        public void Chime(double fs, double hz, float gain, double wait, double ring, bool knock, uint seed)
        {
            Begin(fs, wait, seed); _i1 = hz / fs; _i2 = hz * 2.003 / fs; _i3 = Math.Min(hz * 5.42, fs * .4) / fs;
            _a1 = .34f * gain; _a2 = .20f * gain; _a3 = .13f * gain; _d1 = Decay(.75 * ring, fs); _d2 = Decay(.42 * ring, fs); _d3 = Decay(.09, fs);
            _an = .10f * gain; _dn = Decay(.008, fs); if (knock) { _ik = 210 / fs; _ak = .22f * gain; _dk = Decay(.06, fs); }
        }

        /// <summary>The tape snags: two notes a tritone apart sag in pitch over a scrape.</summary>
        public void Snag(double fs, float gain, uint seed)
        {
            Begin(fs, 0, seed); _miss = true; _i1 = 233 / fs; _i2 = 233 * 1.4142 / fs; _a1 = .30f * gain; _a2 = .24f * gain; _d1 = _d2 = Decay(.42, fs);
            _an = .22f * gain; _dn = Decay(.16, fs); _bendTo = Math.Exp(-1.0 / (0.30 * fs)); _lpCoef = (float)(1 - Math.Exp(-Tau * 2200 / fs));
        }

        public float Next()
        {
            if (!_active) return 0;
            if (_wait > 0) { _wait--; return 0; }
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5; float n = (_rng & 0xFFFFFF) * (2f / 0xFFFFFF) - 1f, x;
            float s1 = (float)Math.Sin(Tau * _p1), s2 = (float)Math.Sin(Tau * _p2);
            if (_miss)
            {
                x = (float)Math.Tanh(s1 * 3) * _a1 + (float)Math.Tanh(s2 * 3) * _a2 + n * _an; _lp += _lpCoef * (x - _lp); x = _lp;
                _bend *= _bendTo;
            }
            else x = s1 * _a1 + s2 * _a2 + (float)Math.Sin(Tau * _p3) * _a3 + (float)Math.Sin(Tau * _pk) * _ak + (n - _last) * _an;
            _last = n;
            _p1 += _i1 * _bend; if (_p1 >= 1) _p1 -= 1; _p2 += _i2 * _bend; if (_p2 >= 1) _p2 -= 1; _p3 += _i3; if (_p3 >= 1) _p3 -= 1; _pk += _ik; if (_pk >= 1) _pk -= 1;
            _a1 *= _d1; _a2 *= _d2; _a3 *= _d3; _ak *= _dk; _an *= _dn;
            if (_in < 1) { _in = Math.Min(1, _in + _inStep); x *= _in; }
            if (_a1 + _a2 + _a3 + _ak + _an < 1e-5f) _active = false;
            return x;
        }
    }
}

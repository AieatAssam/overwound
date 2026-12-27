using System;

namespace Overwound.Core
{
    public enum VoiceKind { Woodblock, SubKick, Rimshot, BrushedHat, GlassMarimba, AnalogPulse, TapeBell, LowReed }
    public enum DrumKit { Studio, Modular, Glass, Mellotron }

    /// <summary>One procedural percussion voice. All coefficients are set on trigger; Next() is per sample.</summary>
    public struct PercussionVoice
    {
        const double Tau = 2 * Math.PI;

        bool _active;
        double _p1, _p2, _i1, _i2;      // phases and increments, in turns
        double _sweep, _sweepMul;       // extra pitch on p1, decaying
        float _a1, _a2, _d1, _d2;       // partial amplitudes and per-sample decays
        float _noise, _noiseDecay;
        float _hpCoef, _hpX, _hpY, _lpCoef, _lp;
        float _attack, _attackStep, _drive, _snap, _snapMul;
        uint _rng;

        public bool Active => _active;

        static float Decay(double seconds, double fs) => (float)Math.Exp(-6.9078 / (seconds * fs)); // to -60 dB

        public void Trigger(VoiceKind kind, bool echo, float gain, double fs, uint seed, DrumKit kit = DrumKit.Studio)
        {
            double pitch = echo ? 2.0 : 1.0;           // echoes sit an octave up
            float g = echo ? gain * 0.5f : gain;       // and 6 dB down
            double len = echo ? 0.6 : 1.0;
            double f1, f2 = 0, t1, t2 = 0.01, sweep = 0, sweepT = 0.01, noiseT = 0.01, hp = 20, lp = 0.45 * fs;
            float a1, a2 = 0, noise = 0, drive = 0;
            switch (kind)
            {
                case VoiceKind.Woodblock:
                    f1 = 1180; f2 = 1900; a1 = 0.75f; a2 = 0.42f; t1 = 0.110; t2 = 0.055; sweep = 380; sweepT = 0.012; noise = 0.20f; noiseT = 0.006; drive = 1.2f; break;
                case VoiceKind.SubKick:
                    f1 = 55; f2 = 165; sweep = 190; sweepT = 0.085; a1 = 0.95f; a2 = 0.30f; t1 = 0.36; t2 = 0.16; noise = 0.22f; noiseT = 0.008; drive = 2.2f; lp = 4200; break; // small speakers drop 55 Hz: the overtones and the beater carry it
                case VoiceKind.Rimshot:
                    f1 = 860; f2 = 1720; a1 = 0.45f; a2 = 0.35f; t1 = 0.110; t2 = 0.070; noise = 0.50f; noiseT = 0.060; hp = 350; lp = 8000; drive = 1.6f; break;
                case VoiceKind.BrushedHat:
                    f1 = 0; a1 = 0; t1 = 0.01; noise = 0.89f; noiseT = 0.155; hp = echo ? 6500 : 4200; lp = 10000; break;
                case VoiceKind.GlassMarimba:
                    f1 = 660; f2 = 2640; a1 = 0.6f; a2 = 0.22f; t1 = 0.42; t2 = 0.12; break;
                case VoiceKind.TapeBell:
                    f1 = 784; f2 = 2163; a1 = 0.53f; a2 = 0.32f; t1 = 0.95; t2 = 0.46; noise = 0.04f; noiseT = 0.003; break;
                case VoiceKind.LowReed:
                    f1 = 98; a1 = 0.38f; t1 = 0.60; drive = 2.1f; lp = 3300; break;
                default: // AnalogPulse
                    f1 = 130; a1 = 0.40f; t1 = 0.42; sweep = 195; sweepT = 0.045; drive = 2.6f; lp = 3600; break;
            }
            double attack = 0.0005;
            bool tonal = f1 > 0;
            switch (kit)
            {
                case DrumKit.Modular: // short, bright, driven
                    drive = Math.Max(drive, 2.2f); a1 *= 0.72f; a2 *= 0.8f; f2 = f2 > 0 ? f1 * 1.5 : 0; sweep += tonal ? f1 * 0.7 : 0; sweepT = Math.Max(sweepT, 0.03); t1 *= 1.15; break;
                case DrumKit.Glass: // struck glass and stoneware: long, inharmonic, little noise
                    if (tonal) { f1 = Math.Max(f1, 220); f2 = f1 * 2.76; a1 *= 0.75f; a2 = 0.24f; t1 = Math.Max(0.30, t1 * 1.6); t2 = 0.12; sweep = 0; lp = 0.45 * fs; } noise *= 0.5f; break;
                case DrumKit.Mellotron: // every note is itself a worn tape loop
                    if (tonal) { f2 = f1 * 1.004; a2 = a1 * 0.7f; t1 = Math.Max(0.22, t1 * 1.35); t2 = t1; sweep = 0; } attack = 0.012; lp = Math.Min(lp, 2600); noise *= 0.7f;
                    if (!tonal) { hp = echo ? 2400 : 1700; lp = 5200; noise *= 2.4f; noiseT = 0.13; attack = 0.006; } break; // a brush as an old tape would keep it: duller, not gone
            }
            // Keep the bass voices distinct on small speakers, even in kits that
            // replace the second oscillator with a near-unison or a low fifth.
            if (kind == VoiceKind.AnalogPulse || kind == VoiceKind.LowReed)
            {
                bool reed = kind == VoiceKind.LowReed;
                f2 = (reed ? 490 : 391) * (kit == DrumKit.Mellotron ? 1.004 : 1);
                a2 = reed ? .68f : .62f;
                t2 = reed ? .54 : .32;
            }
            double ny = 0.45 * fs;
            _p1 = 0; _p2 = 0;
            _i1 = Math.Min(f1 * pitch, ny) / fs; _i2 = Math.Min(f2 * pitch, ny) / fs;
            _sweep = sweep * pitch / fs; _sweepMul = Math.Exp(-6.9078 / (sweepT * fs));
            _a1 = a1 * g; _a2 = a2 * g; _d1 = Decay(t1 * len, fs); _d2 = Decay(t2 * len, fs);
            _noise = noise * g; _noiseDecay = Decay(noiseT * len, fs);
            _hpCoef = (float)Math.Exp(-Tau * Math.Min(hp, ny) / fs);
            _lpCoef = (float)(1 - Math.Exp(-Tau * Math.Min(lp * (echo ? 1.5 : 1), ny) / fs));
            _hpX = _hpY = _lp = 0;
            _attack = 0; _attackStep = (float)(1.0 / Math.Max(1, attack * fs)); // never less than 0.5 ms, so no click
            _drive = drive;
            _snap = kit == DrumKit.Mellotron ? 0.25f : kind == VoiceKind.BrushedHat ? 0.45f : 0.8f; _snapMul = (float)Math.Exp(-1 / (0.007 * fs)); // the first milliseconds stand out: that is the punch
            _rng = seed | 1u;
            _active = true;
        }

        public void Stop() => _active = false;

        public float Next()
        {
            if (!_active) return 0f;
            float s1 = (float)Math.Sin(Tau * _p1), s2 = (float)Math.Sin(Tau * _p2);
            if (_drive > 0) { s1 = (float)Math.Tanh(s1 * _drive); s2 = (float)Math.Tanh(s2 * _drive); }
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            float n = (_rng & 0xFFFFFF) * (2f / 0xFFFFFF) - 1f;
            float x = s1 * _a1 + s2 * _a2 + n * _noise;

            _p1 += _i1 + _sweep; if (_p1 >= 1) _p1 -= 1;
            _p2 += _i2; if (_p2 >= 1) _p2 -= 1;
            _sweep *= _sweepMul;
            _a1 *= _d1; _a2 *= _d2; _noise *= _noiseDecay;

            float hp = _hpCoef * (_hpY + x - _hpX); _hpX = x; _hpY = hp;
            _lp += _lpCoef * (hp - _lp);
            float y = _lp * (1 + _snap); _snap *= _snapMul;
            if (_attack < 1f) { _attack += _attackStep; y *= Math.Min(1f, _attack); }
            if (_a1 + _a2 + _noise < 1e-5f) _active = false;
            return y;
        }
    }
}

using System;
using System.Runtime.CompilerServices;

namespace Overwound.Core
{
    /// <summary>
    /// The ageing tape between the dry synth and the speakers: wow and flutter, dropouts, high-frequency loss and
    /// hiss, then the ghost bus, a small wooden room, a bus compressor and a limiter.
    /// Everything it is given, ghosts, room and ducking included, comes out <see cref="CentreDelaySeconds"/> later.
    /// Configure and Process belong to the audio thread. SetWear, Duck and the meters are safe from any thread.
    /// Nothing here allocates after construction.
    /// </summary>
    public sealed class TapeChain
    {
        /// <summary>Latency of the whole chain. Wow and flutter move the tape's read heads around this point.</summary>
        public const double CentreDelaySeconds = 0.020;
        /// <summary>The most worn a tape gets; wear is 1 - H.</summary>
        public const float MaxWear = 0.85f;

        const double Tau = 2 * Math.PI;
        const double Bias = 1e-18;              // keeps decaying float buffers out of the denormal range
        const double DbToNeper = 0.11512925464970229; // ln(10) / 20
        const double Butterworth = 1.4142135623730951; // 1/Q
        const int Tick = 16;                    // control period in samples; everything it drives is interpolated

        const double MaxDelaySeconds = 0.050;
        const double WowHz = 0.55, WowSeconds = 0.0043, FlutterHz = 6.2, FlutterSeconds = 0.0011;
        const double WowOffset = 0.006, FlutterOffset = 0.015; // right channel behind left, in turns
        const double WowWander = 0.2;           // the wow rate drifts by up to this fraction; its depth does not
        const double DepthCurve = 2.5;
        const double MaxDepthBend = 0.002;      // pitch bend allowed while the depth follows the wear
        const double DropoutFrom = 0.60, DropoutRate = 0.35, DropoutFloor = 0.05;
        const double HissRms = 0.0697;          // of Kellet's pink noise (scaled by 0.11) through the band-pass, at 44.1 kHz

        const double RoomSeconds = 0.9, RoomTrebleSeconds = 0.42, RoomTrebleHz = 4000;
        const double RoomTail = 0.094, RoomEarly = 0.15;
        const double RoomDriftHz = 0.63, RoomDriftSeconds = 0.00015; // slow movement that stops the tail from ringing
        const int Lines = 8, LineSize = 4096;   // 41 ms at 96 kHz fits
        const int ShortSize = 1024, EarlySize = 2048, TapeSize = 8192, SendSize = 4096, DuckSize = 256;
        static readonly double[] LineMs = { 11.3, 14.1, 17.3, 21.1, 25.7, 30.3, 35.3, 40.1 };
        static readonly double[] EarlyMs = { 5.3, 11.9, 6.7, 14.3 }; // left, left, right, right

        /// <summary>State variable filter with fixed coefficients.</summary>
        struct Svf
        {
            double _k, _a1, _a2, _a3, _s1, _s2;

            public void Configure(double hz, double k, double fs)
            {
                double g = Math.Tan(Math.PI * Math.Min(hz, 0.45 * fs) / fs);
                _k = k; _a1 = 1 / (1 + g * (g + k)); _a2 = g * _a1; _a3 = g * _a2;
                _s1 = _s2 = 0;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Next(double x, out double low, out double band, out double high)
            {
                double v3 = x - _s2, v1 = _a1 * _s1 + _a2 * v3, v2 = _s2 + _a2 * _s1 + _a3 * v3;
                _s1 = 2 * v1 - _s1; _s2 = 2 * v2 - _s2;
                low = v2; band = _k * v1; high = x - _k * v1 - v2; // the band peaks at unity
            }

            public void Flush() { _s1 = Small(_s1); _s2 = Small(_s2); }
        }

        /// <summary>One channel of hiss: Xorshift32, Paul Kellet's pink filter, then a band-pass.</summary>
        struct HissVoice
        {
            Svf _band;
            double _b0, _b1, _b2, _b3, _b4, _b5, _b6;
            uint _rng;

            public void Configure(double fs, uint seed)
            {
                _band.Configure(3600, 1 / 0.9, fs);
                _b0 = _b1 = _b2 = _b3 = _b4 = _b5 = _b6 = 0;
                _rng = seed;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double Shape(double white)
            {
                _b0 = 0.99886 * _b0 + white * 0.0555179;
                _b1 = 0.99332 * _b1 + white * 0.0750759;
                _b2 = 0.96900 * _b2 + white * 0.1538520;
                _b3 = 0.86650 * _b3 + white * 0.3104856;
                _b4 = 0.55000 * _b4 + white * 0.5329522;
                _b5 = -0.7616 * _b5 - white * 0.0168980;
                double pink = _b0 + _b1 + _b2 + _b3 + _b4 + _b5 + _b6 + white * 0.5362;
                _b6 = white * 0.115926;
                _band.Next(pink, out _, out double y, out _);
                return y;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double Next()
            {
                _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
                return Shape((int)_rng * (1.0 / 2147483648.0));
            }
        }

        readonly float[] _tape = new float[TapeSize];
        readonly float[] _roomSend = new float[SendSize], _ghostSend = new float[SendSize];
        readonly float[] _ghostLine = new float[ShortSize];
        readonly float[] _diffA = new float[ShortSize], _diffB = new float[ShortSize];
        readonly float[] _early = new float[EarlySize];
        readonly float[] _room = new float[Lines * LineSize];
        readonly bool[] _duckAt = new bool[DuckSize]; // by control tick
        readonly int[] _len = new int[Lines], _earlyLen = new int[4];
        readonly double[] _gain = new double[Lines], _pole = new double[Lines], _damp = new double[Lines];
        int _pos, _sendLen, _diffALen, _diffBLen, _ghostLen;

        double _fs;
        volatile float _wearTarget;
        double _wear, _wearCoef, _shapedWear;
        int _untilTick, _tick;
        uint _rng;

        // Values interpolated between control ticks, with their per-sample steps.
        double _delayL, _delayLStep, _delayR, _delayRStep, _drop, _dropStep;
        double _b, _bStep, _a1, _a1Step, _a2, _a2Step;
        double _hiss, _hissStep, _ghostGain, _ghostStep;
        double _bTo, _a1To, _a2To, _hissTo, _depthTo;

        double _wowPhase, _flutterPhase, _wowDepth, _flutterDepth, _wanderFrom, _wanderTo, _wanderAt;
        double _dropPhase, _dropRate, _dropBlocked;
        double _lossL1, _lossL2, _lossR1, _lossR2;
        HissVoice _hissL, _hissR;
        double _hissNorm;
        volatile float _hissLevel = 1;
        volatile bool _duckAsked;
        bool _duckRising;
        double _duck;

        Svf _ghostHp, _ghostLp, _roomHp;
        double _roomLp, _roomLpCoef, _driftPhase, _driftA, _driftAStep, _driftB, _driftBStep;

        double _attack, _release, _held, _reduction;
        double _fade, _fadeStep;

        double _meanSquare, _meterCoef, _meterSum, _peakNow, _peak, _peakLeft, _peakFall;
        volatile float _levelRms, _peakHold, _wowOut;

        public TapeChain(double sampleRate) => Configure(sampleRate);

        /// <summary>Output level, linear full scale: an RMS that settles to 99% in 300 ms, like a VU needle.</summary>
        public float LevelRms => _levelRms;
        /// <summary>Output peak, linear full scale: held for one second, then falling 20 dB per second.</summary>
        public float PeakHold => _peakHold;
        /// <summary>Wow position in turns, 0 to 1. The pitch is lowest at 0 and highest at 0.5.</summary>
        public float WowPhase => _wowOut;

        /// <summary>Tape wear, 1 - H, from 0 to 0.85. Settles to 95% in 200 ms; the wow depth takes up to 2.2 s.</summary>
        public void SetWear(float w)
        {
            if (!(w > 0f)) w = 0f; // also catches NaN
            _wearTarget = w > MaxWear ? MaxWear : w;
        }

        /// <summary>
        /// Call on a hit. When that hit comes out of the tape, hiss and ghosts step back 4 dB, and no dropout
        /// touches its first 20 ms.
        /// </summary>
        public void Duck() => _duckAsked = true;

        /// <summary>The listener's own hiss level, 0 to 2. Heard at the next wear change.</summary>
        public void SetHissLevel(float level) => _hissLevel = Math.Max(0, Math.Min(2, level));

        /// <summary>Recomputes everything for a sample rate, clears all sound and, once new sound arrives, fades in over 20 ms.</summary>
        public void Configure(double sampleRate)
        {
            double fs = sampleRate >= 8000 && sampleRate <= 192000 ? sampleRate : 48000;
            _fs = fs;

            Array.Clear(_tape, 0, _tape.Length);
            Array.Clear(_roomSend, 0, _roomSend.Length);
            Array.Clear(_ghostSend, 0, _ghostSend.Length);
            Array.Clear(_ghostLine, 0, _ghostLine.Length);
            Array.Clear(_diffA, 0, _diffA.Length);
            Array.Clear(_diffB, 0, _diffB.Length);
            Array.Clear(_early, 0, _early.Length);
            Array.Clear(_room, 0, _room.Length);
            Array.Clear(_duckAt, 0, _duckAt.Length);
            _pos = 0; _tick = 0;
            _rng = 0x51F15EEDu;
            _sendLen = (int)Math.Round(CentreDelaySeconds * fs);

            _lossL1 = _lossL2 = _lossR1 = _lossR2 = 0;

            // Kellet's filter is tuned for 44.1 kHz. Measuring its energy here keeps the hiss level equal at any rate.
            _hissL.Configure(fs, 0x9E3779B9u); _hissR.Configure(fs, 0x7F4A7C15u);
            HissVoice probe = _hissL;
            double energy = 0;
            for (int i = 0, n = (int)(0.03 * fs); i < n; i++) { double y = probe.Shape(i == 0 ? 1 : 0); energy += y * y; }
            _hissNorm = HissRms / Math.Sqrt(energy / 3); // a uniform source has a variance of 1/3

            _ghostHp.Configure(250, Butterworth, fs); _ghostLp.Configure(3500, Butterworth, fs);
            _ghostLen = Samples(8.7, ShortSize);

            _roomHp.Configure(130, Butterworth, fs);
            _driftPhase = 0; _driftA = 0; _driftB = RoomDriftSeconds * fs; _driftAStep = _driftBStep = 0;
            _roomLp = 0; _roomLpCoef = 1 - Math.Exp(-Tau * 6000 / fs);
            _diffALen = Samples(3.1, ShortSize); _diffBLen = Samples(5.3, ShortSize);
            for (int i = 0; i < _earlyLen.Length; i++) _earlyLen[i] = Samples(EarlyMs[i], EarlySize);
            double cos = Math.Cos(Tau * Math.Min(RoomTrebleHz, 0.45 * fs) / fs);
            for (int i = 0; i < Lines; i++)
            {
                int n = Samples(LineMs[i], LineSize);
                _len[i] = n;
                _gain[i] = Math.Pow(10, -3 * n / (RoomSeconds * fs)) / Math.Sqrt(Lines);
                // One pole, so that the line also decays at the shorter treble time.
                double r = Math.Pow(10, -3 * n / fs * (1 / RoomTrebleSeconds - 1 / RoomSeconds)), r2 = r * r;
                double b = (1 - r2 * cos) / (1 - r2);
                _pole[i] = b - Math.Sqrt(b * b - 1);
                _damp[i] = 0;
            }

            _attack = 1 - Math.Exp(-1 / (0.010 * fs)); _release = Math.Exp(-1 / (0.150 * fs));
            _held = _reduction = 0;
            _fadeStep = 1 / (0.020 * fs); _fade = -CentreDelaySeconds / 0.020; // silent until the first sound arrives

            _wearCoef = 1 - Math.Exp(-3.0 * Tick / (0.200 * fs));
            _wear = _wearTarget;
            _wowPhase = _flutterPhase = 0;
            _wanderFrom = 0; _wanderTo = Random() * 2 - 1; _wanderAt = 0;
            _dropPhase = _dropRate = _dropBlocked = 0;
            _duck = 0; _duckRising = false; _duckAsked = false;

            Shape();
            _wowDepth = WowSeconds * _depthTo; _flutterDepth = FlutterSeconds * _depthTo;
            _b = _bTo; _a1 = _a1To; _a2 = _a2To; _hiss = _hissTo;
            _delayL = Delay(0, 0) * fs; _delayR = Delay(-WowOffset, -FlutterOffset) * fs;
            _drop = 1; _ghostGain = 1;
            _untilTick = 0;

            _meterCoef = 1 - Math.Exp(-Tick / (0.0766 * fs)); // 99% of the amplitude in 300 ms
            _peakFall = Math.Exp(-DbToNeper * 20 * Tick / fs);
            _meanSquare = _meterSum = _peakNow = _peak = _peakLeft = 0;
            _levelRms = 0; _peakHold = 0; _wowOut = 0;
        }

        public void Process(float input, float roomSend, float ghost, out float left, out float right)
        {
            if (_untilTick == 0) { Control(); _untilTick = Tick; }
            _untilTick--;
            int pos = _pos;
            _pos = (pos + 1) & 0x3FFFFFFF;

            // 1. Wow and flutter: two moving read heads on one tape
            _tape[pos & (TapeSize - 1)] = (float)(Clean(input) + Bias);
            _delayL += _delayLStep; _delayR += _delayRStep;
            double l = Read(pos, _delayL), r = Read(pos, _delayR);

            // 2. Dropouts
            _drop += _dropStep;
            l *= _drop; r *= _drop;

            // 3. High-frequency loss, direct form II transposed. b1 = 2 b0 and b2 = b0.
            _b += _bStep; _a1 += _a1Step; _a2 += _a2Step;
            double b = _b, a1 = _a1, a2 = _a2;
            double y = b * l + _lossL1; _lossL1 = 2 * b * l - a1 * y + _lossL2; _lossL2 = b * l - a2 * y; l = y;
            y = b * r + _lossR1; _lossR1 = 2 * b * r - a1 * y + _lossR2; _lossR2 = b * r - a2 * y; r = y;

            // 4. Hiss
            _hiss += _hissStep;
            l += _hiss * _hissL.Next(); r += _hiss * _hissR.Next();

            // 5. Ghosts and room, delayed to meet the tape
            int late = (pos - _sendLen) & (SendSize - 1), now = pos & (SendSize - 1);
            _ghostSend[now] = (float)Clean(ghost); _roomSend[now] = (float)Clean(roomSend);
            _ghostGain += _ghostStep;
            _ghostHp.Next(_ghostSend[late], out _, out _, out double gh);
            _ghostLp.Next(gh * _ghostGain, out gh, out _, out _);
            // The second copy has opposite signs left and right, so it widens in stereo and vanishes in mono.
            double wide = 0.3 * _ghostLine[(pos - _ghostLen) & (ShortSize - 1)];
            _ghostLine[pos & (ShortSize - 1)] = (float)(gh + Bias);
            l += gh + wide; r += gh - wide;
            Room(_roomSend[late], pos, ref l, ref r);

            // Compressor and limiter
            double level = Math.Max(Math.Abs(l), Math.Abs(r)), want = 0;
            if (level > 0.14125375446227545) // -17 dBFS, the foot of the knee
            {
                double over = Math.Log(level) / DbToNeper + 14;
                want = 0.6 * (over >= 3 ? over : (over + 3) * (over + 3) / 12);
            }
            _held = Math.Max(want, _held * _release + want * (1 - _release));
            _reduction += _attack * (_held - _reduction);
            double gain = _reduction > 1e-6 ? Math.Exp(-DbToNeper * _reduction) : 1;
            if (_fade < 1) _fade = Math.Min(1, _fade + _fadeStep);
            double fade = 0.98 * Math.Max(0, _fade);
            l = fade * Math.Tanh(l * gain / 0.98);
            r = fade * Math.Tanh(r * gain / 0.98);

            _meterSum += l * l + r * r;
            _peakNow = Math.Max(_peakNow, Math.Max(Math.Abs(l), Math.Abs(r)));
            left = (float)l; right = (float)r;
        }

        /// <summary>The tape at a fractional delay, by cubic interpolation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        double Read(int pos, double delay)
        {
            float[] tape = _tape;
            int whole = (int)delay, at = pos - whole;
            double t = delay - whole;
            double p0 = tape[(at + 1) & (TapeSize - 1)], p1 = tape[at & (TapeSize - 1)];
            double p2 = tape[(at - 1) & (TapeSize - 1)], p3 = tape[(at - 2) & (TapeSize - 1)];
            return p1 + 0.5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)));
        }

        /// <summary>
        /// Eight damped delay lines mixed by a Hadamard matrix, fed through two diffusers so a dry click arrives
        /// as a soft burst, plus four early reflections.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Room(double x, int pos, ref double left, ref double right)
        {
            _roomHp.Next(x, out _, out _, out x);
            _roomLp += _roomLpCoef * (x - _roomLp);
            x = _roomLp + Bias;

            float[] early = _early;
            early[pos & (EarlySize - 1)] = (float)x;
            double earlyL = 0.8 * early[(pos - _earlyLen[0]) & (EarlySize - 1)] - 0.5 * early[(pos - _earlyLen[1]) & (EarlySize - 1)];
            double earlyR = 0.9 * early[(pos - _earlyLen[2]) & (EarlySize - 1)] - 0.55 * early[(pos - _earlyLen[3]) & (EarlySize - 1)];

            x = Diffuse(_diffA, pos, _diffALen, x);
            x = Diffuse(_diffB, pos, _diffBLen, x);

            _driftA += _driftAStep; _driftB += _driftBStep;
            double a = Line(0, pos, _driftA), b = Line(1, pos, _driftB), c = Line(2, pos, -_driftA), d = Line(3, pos, -_driftB);
            double e = Line(4, pos, _driftB), f = Line(5, pos, _driftA), g = Line(6, pos, -_driftB), h = Line(7, pos, -_driftA);

            double both = b - c + d + e - f - g, side = a - h; // six lines of eight in common: gently wide
            left += RoomEarly * earlyL + RoomTail * (both + side);
            right += RoomEarly * earlyR + RoomTail * (both - side);

            double t = a; a = t + b; b = t - b; t = c; c = t + d; d = t - d;
            t = e; e = t + f; f = t - f; t = g; g = t + h; h = t - h;
            t = a; a = t + c; c = t - c; t = b; b = t + d; d = t - d;
            t = e; e = t + g; g = t - g; t = f; f = t + h; h = t - h;
            Feed(0, pos, x + a + e); Feed(1, pos, x + b + f); Feed(2, pos, x + c + g); Feed(3, pos, x + d + h);
            Feed(4, pos, x + a - e); Feed(5, pos, x + b - f); Feed(6, pos, x + c - g); Feed(7, pos, x + d - h);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        double Line(int i, int pos, double drift)
        {
            double delay = _len[i] + drift;
            int whole = (int)delay, at = pos - whole, start = i * LineSize;
            double near = _room[start + (at & (LineSize - 1))], far = _room[start + ((at - 1) & (LineSize - 1))];
            double y = _gain[i] * (near + (delay - whole) * (far - near));
            return _damp[i] = y + _pole[i] * (_damp[i] - y);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Feed(int i, int pos, double x) => _room[i * LineSize + (pos & (LineSize - 1))] = (float)x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Diffuse(float[] line, int pos, int length, double x)
        {
            double late = line[(pos - length) & (ShortSize - 1)], v = x + 0.6 * late;
            line[pos & (ShortSize - 1)] = (float)v;
            return late - 0.6 * v;
        }

        /// <summary>Runs every 16 samples: moves the slow state and aims every interpolated value at its next point.</summary>
        void Control()
        {
            double dt = Tick / _fs;
            const double step = 1.0 / Tick;

            double target = _wearTarget;
            _wear += _wearCoef * (target - _wear);
            if (Math.Abs(target - _wear) < 1e-5) _wear = target;
            if (_wear != _shapedWear) Shape();
            _bStep = (_bTo - _b) * step; _a1Step = (_a1To - _a1) * step; _a2Step = (_a2To - _a2) * step;

            // The wow rate wanders between random points, so its pitch error is irregular too.
            _wanderAt += dt / 1.7;
            if (_wanderAt >= 1) { _wanderAt -= 1; _wanderFrom = _wanderTo; _wanderTo = Random() * 2 - 1; }
            double wander = _wanderFrom + (_wanderTo - _wanderFrom) * _wanderAt * _wanderAt * (3 - 2 * _wanderAt);
            _wowPhase += dt * WowHz * (1 + WowWander * wander); if (_wowPhase >= 1) _wowPhase -= 1;
            _flutterPhase += dt * FlutterHz; if (_flutterPhase >= 1) _flutterPhase -= 1;
            _wowDepth = Toward(_wowDepth, WowSeconds * _depthTo, MaxDepthBend * dt);
            _flutterDepth = Toward(_flutterDepth, FlutterSeconds * _depthTo, MaxDepthBend * dt);
            _delayLStep = (Delay(0, 0) * _fs - _delayL) * step;
            _delayRStep = (Delay(-WowOffset, -FlutterOffset) * _fs - _delayR) * step;
            _wowOut = (float)_wowPhase;

            _driftPhase += dt * RoomDriftHz; if (_driftPhase >= 1) _driftPhase -= 1;
            _driftAStep = (RoomDriftSeconds * _fs * Math.Sin(Tau * _driftPhase) - _driftA) * step;
            _driftBStep = (RoomDriftSeconds * _fs * Math.Cos(Tau * _driftPhase) - _driftB) * step;

            // A duck waits as long as the hit that asked for it. Dropouts look ahead, to be out of the way in time.
            int hitTicks = _sendLen / Tick, clearTicks = (int)(0.015 / dt);
            _tick = (_tick + 1) & (DuckSize - 1);
            bool asked = _duckAsked;
            if (asked) _duckAsked = false;
            _duckAt[_tick] = asked;
            if (_duckAt[(_tick - hitTicks) & (DuckSize - 1)]) _duckRising = true;
            if (_duckRising) { _duck += dt / 0.005; if (_duck >= 1) { _duck = 1; _duckRising = false; } }
            else _duck = Math.Max(0, _duck - dt / 0.120);
            double duck = Math.Exp(-4 * DbToNeper * _duck);
            _ghostStep = (duck - _ghostGain) * step;
            _hissStep = (duck * _hissTo - _hiss) * step;

            // Draw both numbers every time, so the dropout pattern depends only on the seed and the wear.
            double chance = Random(), length = Random();
            double rate = DropoutRate * (_wear - DropoutFrom) / (MaxWear - DropoutFrom);
            if (_duckAt[(_tick - hitTicks + clearTicks) & (DuckSize - 1)]) _dropBlocked = 0.015 + 0.0055 + 0.020;
            if (_dropBlocked > 0)
            {
                _dropBlocked -= dt;
                if (_dropPhase > 0 && _dropRate < 0.5 / 0.008)
                {
                    if (_dropPhase < 0.5) _dropPhase = 1 - _dropPhase; // same gain, on the way out
                    _dropRate = 0.5 / 0.008;
                }
            }
            else if (_dropPhase <= 0 && chance < rate * dt) { _dropRate = 1 / (0.030 + 0.050 * length); _dropPhase = 1e-9; }
            if (_dropPhase > 0) { _dropPhase += _dropRate * dt; if (_dropPhase >= 1) _dropPhase = 0; }
            _dropStep = (1 - (1 - DropoutFloor) * 0.5 * (1 - Math.Cos(Tau * _dropPhase)) - _drop) * step;

            _meanSquare = Small(_meanSquare + _meterCoef * (_meterSum / (2 * Tick) - _meanSquare));
            _meterSum = 0;
            _levelRms = (float)Math.Sqrt(_meanSquare);
            if (_peakNow >= _peak) { _peak = _peakNow; _peakLeft = 1.0; }
            else if (_peakLeft > 0) _peakLeft -= dt;
            else _peak = Math.Max(_peakNow, Small(_peak * _peakFall));
            _peakNow = 0;
            _peakHold = (float)_peak;

            _lossL1 = Small(_lossL1); _lossL2 = Small(_lossL2); _lossR1 = Small(_lossR1); _lossR2 = Small(_lossR2);
            _ghostHp.Flush(); _ghostLp.Flush(); _roomHp.Flush(); _roomLp = Small(_roomLp);
            _held = Small(_held); _reduction = Small(_reduction);
        }

        /// <summary>Everything that depends only on the wear and the sample rate.</summary>
        void Shape()
        {
            double w = _shapedWear = _wear, worn = w / MaxWear;
            _depthTo = Math.Pow(worn, DepthCurve);
            double hz = Math.Min(18000 * Math.Pow(2200.0 / 18000, worn), 0.45 * _fs);
            double omega = Tau * hz / _fs, cos = Math.Cos(omega), alpha = Math.Sin(omega) / (2 * (0.707 + 0.18 * w));
            _bTo = (1 - cos) / 2 / (1 + alpha); _a1To = -2 * cos / (1 + alpha); _a2To = (1 - alpha) / (1 + alpha);
            _hissTo = _hissLevel * _hissNorm * (0.004 + 0.045 * Math.Pow(w, 1.4));
        }

        double Delay(double wowOffset, double flutterOffset) => Math.Min(MaxDelaySeconds, CentreDelaySeconds
            + _wowDepth * Math.Sin(Tau * (_wowPhase + wowOffset)) + _flutterDepth * Math.Sin(Tau * (_flutterPhase + flutterOffset)));

        double Random()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            return _rng * (1.0 / 4294967296.0);
        }

        /// <summary>A prime number of samples, so no two lines share an echo pattern.</summary>
        int Samples(double ms, int capacity)
        {
            int n = Math.Min((int)(ms * 0.001 * _fs), capacity - 40);
            for (; ; n++)
            {
                bool prime = true;
                for (int d = 2; d * d <= n && prime; d++) prime = n % d != 0;
                if (prime) return n;
            }
        }

        static double Toward(double from, double to, double max) => from + Math.Max(-max, Math.Min(max, to - from));
        static double Small(double x) => x < 1e-20 && x > -1e-20 ? 0 : x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Clean(float x)
        {
            if (x > -16f && x < 16f) return x;
            return x >= 16f ? 16 : x <= -16f ? -16 : 0; // NaN fails every comparison
        }
    }
}

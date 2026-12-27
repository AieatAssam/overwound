using System;
using System.Threading;

namespace Overwound.Core
{
    public enum SynthCommandKind : byte { SetRing, SetBpm, Seek, SetVolume, SetWear, SetKit, SetMix, Tap }

    public struct SynthCommand
    {
        public SynthCommandKind Kind;
        public int Ring, Prime, Echo1, Echo2; // echo offset 0 means "no echo"
        public bool Enabled;
        public double Value;
        public int Serial;

        public static SynthCommand Bpm(double bpm) => new SynthCommand { Kind = SynthCommandKind.SetBpm, Value = bpm };
        public static SynthCommand SeekTo(double beat, int serial) => new SynthCommand { Kind = SynthCommandKind.Seek, Value = beat, Serial = serial };
        public static SynthCommand Volume(double v) => new SynthCommand { Kind = SynthCommandKind.SetVolume, Value = v };
        public static SynthCommand Wear(double w) => new SynthCommand { Kind = SynthCommandKind.SetWear, Value = w };
        public static SynthCommand Kit(DrumKit k) => new SynthCommand { Kind = SynthCommandKind.SetKit, Ring = (int)k };
        /// <summary>Levels of the hiss (0 to 2) and of the ghost reels (0 to 1).</summary>
        public static SynthCommand Mix(double hiss, double reels) => new SynthCommand { Kind = SynthCommandKind.SetMix, Value = hiss, Prime = (int)(reels * 1000) };
        /// <summary>The answer to a press of TAP. Good taps climb a scale, one step for each in a row.</summary>
        public static SynthCommand Tap(TapSound sound, int step) => new SynthCommand { Kind = SynthCommandKind.Tap, Ring = (int)sound, Prime = step };
        public static SynthCommand SetRing(int ring, int prime, bool enabled, int echo1, int echo2) =>
            new SynthCommand { Kind = SynthCommandKind.SetRing, Ring = ring, Prime = prime, Enabled = enabled, Echo1 = echo1, Echo2 = echo2 };
    }

    /// <summary>A beat as it was rendered. Diagnostic only: currency never depends on it.</summary>
    public struct OnsetEvent
    {
        public long Beat, Sample;
        public int PrimeMask, EchoMask;
    }

    /// <summary>
    /// Schedules and renders the rings, sample-accurately, inside the audio callback. Commands come in and
    /// snapshots go out without locks. Nothing here allocates after construction.
    /// </summary>
    public sealed class PolyrhythmSynth
    {
        public const int MaxRings = 8;

        struct Ring { public bool Enabled; public int Prime, Echo1, Echo2; }

        readonly Ring[] _rings = new Ring[MaxRings];
        readonly PercussionVoice[] _voices = new PercussionVoice[MaxRings * 2];
        readonly SpscQueue<SynthCommand> _commands = new SpscQueue<SynthCommand>(256);
        readonly SpscQueue<OnsetEvent> _onsets = new SpscQueue<OnsetEvent>(1024);

        BeatSegment _segment;
        long _sample, _nextBeat, _blocks;
        double _pendingBpm;
        int _seekSerial;
        float _volume = 0.8f, _volumeNow = 0.8f;

        readonly TapVoice[] _taps = new TapVoice[8]; int _nextTap; uint _tapSeed = 77;
        double _dip, _dipNow, _dipMul = 1; // the machine steps back for a moment, so the player's own sound is heard

        readonly TapeChain _tape;
        GhostTape _ghosts; // swapped whole by the main thread
        DrumKit _kit; float _reels = 0.7f, _reelsNow;

        int _version;
        ClockSnapshot _snapshot;

        public PolyrhythmSynth(double sampleRate, double bpm, double startBeat = 0)
        {
            _segment = new BeatSegment(0, startBeat, bpm, sampleRate);
            _nextBeat = FirstBeat(startBeat);
            _tape = new TapeChain(sampleRate);
        }

        public TapeChain Tape => _tape;
        public void SetGhosts(GhostTape g) => Volatile.Write(ref _ghosts, g);
        public double SampleRate => _segment.SampleRate;

        // ---- main thread ----
        public bool Send(in SynthCommand c) => _commands.TryEnqueue(c);
        public bool TryReadOnset(out OnsetEvent e) => _onsets.TryDequeue(out e);

        public ClockSnapshot ReadSnapshot()
        {
            while (true)
            {
                int v = Volatile.Read(ref _version);
                if ((v & 1) == 0)
                {
                    ClockSnapshot s = _snapshot;
                    Interlocked.MemoryBarrier();
                    if (Volatile.Read(ref _version) == v) return s;
                }
                Thread.SpinWait(8);
            }
        }

        // ---- audio thread ----
        /// <summary>Adds the rendered block onto <paramref name="data"/>. <paramref name="dspTime"/> is the time of its first sample.</summary>
        public void Render(float[] data, int channels, double dspTime, double sampleRate)
        {
            if (sampleRate != _segment.SampleRate) ChangeRate(sampleRate);
            while (_commands.TryDequeue(out SynthCommand c)) Apply(c);

            Publish(dspTime);

            int frames = data.Length / channels, frame = 0;
            while (frame < frames)
            {
                long onset = _segment.OnsetSampleOf(_nextBeat);
                int until = (int)Math.Min(frames, frame + Math.Max(0, onset - _sample));
                Mix(data, channels, frame, until);
                _sample += until - frame;
                frame = until;
                if (frame < frames) Trigger();
            }
        }

        void Trigger()
        {
            long beat = _nextBeat++;
            if (_pendingBpm > 0)
            {
                _segment = _segment.WithBpmAtBeat(beat, _pendingBpm);
                _pendingBpm = 0;
            }
            if (beat <= 0) return; // beat 0 aligns every ring and is not a hit
            int primes = 0, echoes = 0;
            float energy = 0;
            int lead = -1;
            for (int i = 0; i < MaxRings; i++)
            {
                Ring r = _rings[i];
                if (!r.Enabled) continue;
                int phase = (int)(beat % r.Prime);
                if (phase == 0) primes |= 1 << i;
                else if (phase == r.Echo1 || phase == r.Echo2) echoes |= 1 << i;
                else continue;
                if (phase == 0) lead = i;
                energy += phase == 0 ? 1f : .25f;
            }
            // Leave room for simultaneous attacks before the tape saturates.
            float gain = .5f / (float)Math.Sqrt(1 + .40 * Math.Max(0, energy - 1));
            for (int i = 0; i < MaxRings; i++)
            {
                if (((primes | echoes) & (1 << i)) == 0) continue;
                bool echo = (echoes & (1 << i)) != 0;
                // A rare primary strike gets the foreground. Leave echoes behind it.
                float level = (_kit == DrumKit.Mellotron ? TapeKitGain : VoiceGain)[i];
                if (lead >= 3 && i != lead) level *= echo ? .55f : .68f;
                uint seed = unchecked((uint)beat * 2654435761u + (uint)i * 40503u);
                _voices[echo ? i + MaxRings : i].Trigger((VoiceKind)i, echo, gain * level, _segment.SampleRate, seed, _kit);
            }
            int hits = 0; for (int m = primes | echoes; m != 0; m &= m - 1) hits++;
            if (hits >= 2) _tape.Duck();
            if ((primes | echoes) != 0)
                _onsets.TryEnqueue(new OnsetEvent { Beat = beat, Sample = _sample, PrimeMask = primes, EchoMask = echoes });
        }

        void Mix(float[] data, int channels, int from, int to)
        {
            GhostTape ghosts = Volatile.Read(ref _ghosts);
            for (int f = from; f < to; f++)
            {
                float dry = 0, room = 0;
                for (int v = 0; v < _voices.Length; v++)
                {
                    if (!_voices[v].Active) continue;
                    float x = _voices[v].Next();
                    dry += x; room += x * RoomSend[v & 7];
                }
                _reelsNow += (_reels - _reelsNow) * 0.0005f;
                float ghost = ghosts != null ? ghosts.Next(_segment.SampleRate) * _reelsNow : 0;
                float tap = 0; for (int v = 0; v < _taps.Length; v++) if (_taps[v].Active) tap += _taps[v].Next();
                _tape.Process(dry, room + tap * 0.35f, ghost, out float l, out float r);
                if (_dip > 1e-4) { _dip *= _dipMul; _dipNow += (_dip - _dipNow) * _dipIn; float open = (float)(1 - _dipNow); l *= open; r *= open; }
                l = l * RingGain + tap; r = r * RingGain + tap;
                _volumeNow += (_volume - _volumeNow) * 0.002f;
                l = Loud(l * _volumeNow); r = Loud(r * _volumeNow);
                int o = f * channels;
                if (channels == 1) data[o] += (l + r) * 0.5f;
                else { data[o] += l; data[o + 1] += r; }
            }
        }

        // Short percussion measures loud and sounds quiet, so the output is raised 6 dB; the tallest peaks round off instead of clipping.
        static float Loud(float x)
        {
            x *= 2; float a = Math.Abs(x); if (a <= 0.5f) return x;
            return Math.Sign(x) * (0.5f + 0.46f * (float)Math.Tanh((a - 0.5f) / 0.46f));
        }

        static readonly float[] VoiceGain = { .89f, .92f, .96f, 1.18f, 1.0f, 1.20f, 1.32f, 1.55f };
        // Detuned unisons in the tape kit reinforce the marimba and bell attacks.
        static readonly float[] TapeKitGain = { .89f, .92f, .96f, 1.18f, .72f, 1.48f, .92f, 1.85f };
        const float RingGain = 1.15f;
        const double DipSeconds = 0.0015;
        double _dipIn = 1 / (DipSeconds * 48000);

        void Tap(TapSound sound, int step)
        {
            double fs = _segment.SampleRate; double hz = TapVoice.Pitch(step); _dipIn = Math.Min(1, 1 / (DipSeconds * fs));
            switch (sound)
            {
                case TapSound.Good: NextTap().Chime(fs, hz, 1, 0, 1, true, _tapSeed += 2); Dip(.40, .10); break;
                case TapSound.Sync: // the chord opens upwards
                    NextTap().Chime(fs, hz / 2, 1, 0, 1.6, true, _tapSeed += 2); NextTap().Chime(fs, hz / 2 * 1.5, .8f, .06, 1.6, false, _tapSeed += 2); NextTap().Chime(fs, hz, .8f, .12, 1.8, false, _tapSeed += 2);
                    Dip(.45, .22); break;
                case TapSound.Miss: NextTap().Snag(fs, 1, _tapSeed += 2); Dip(.70, .20); break;
                default: NextTap().Knock(fs, 1, _tapSeed += 2); break;
            }
        }
        ref TapVoice NextTap() { _nextTap = (_nextTap + 1) & 7; return ref _taps[_nextTap]; }
        void Dip(double depth, double seconds) { _dip = depth; _dipMul = Math.Exp(-1 / (seconds * _segment.SampleRate)); }

        // How much of each voice reaches the room. The sub stays dry so the low end keeps its shape.
        static readonly float[] RoomSend = { 0.50f, 0.06f, 0.45f, 0.30f, 0.60f, 0.22f, 0.70f, 0.20f };

        void Apply(in SynthCommand c)
        {
            switch (c.Kind)
            {
                case SynthCommandKind.SetRing:
                    _rings[c.Ring] = new Ring { Enabled = c.Enabled && c.Prime > 0, Prime = c.Prime, Echo1 = c.Echo1, Echo2 = c.Echo2 };
                    break;
                case SynthCommandKind.SetBpm:
                    _pendingBpm = c.Value; // takes effect on the next beat, so the phase is continuous
                    break;
                case SynthCommandKind.Seek:
                    _segment = new BeatSegment(_sample, c.Value, _segment.Bpm, _segment.SampleRate);
                    _nextBeat = FirstBeat(c.Value);
                    _seekSerial = c.Serial;
                    break;
                case SynthCommandKind.Tap: Tap((TapSound)c.Ring, c.Prime); break;
                case SynthCommandKind.SetWear: _tape.SetWear((float)c.Value); break;
                case SynthCommandKind.SetKit: _kit = (DrumKit)c.Ring; break;
                case SynthCommandKind.SetMix: _tape.SetHissLevel((float)c.Value); _reels = c.Prime / 1000f; break;
                case SynthCommandKind.SetVolume:
                    _volume = (float)c.Value;
                    break;
            }
        }

        void ChangeRate(double rate)
        {
            double beat = _segment.BeatAt(_sample);
            _segment = new BeatSegment(_sample, beat, _segment.Bpm, rate);
            for (int v = 0; v < _voices.Length; v++) _voices[v].Stop();
            for (int v = 0; v < _taps.Length; v++) _taps[v].Stop();
            _tape.Configure(rate);
        }

        void Publish(double dspTime)
        {
            Volatile.Write(ref _version, _version + 1);
            Interlocked.MemoryBarrier();
            _snapshot = new ClockSnapshot
            {
                DspTime = dspTime, Beat = _segment.BeatAt(_sample), Bpm = _segment.Bpm, Blocks = ++_blocks, SeekSerial = _seekSerial,
            };
            Volatile.Write(ref _version, _version + 1);
        }

        static long FirstBeat(double beat) => (long)Math.Ceiling(beat - 1e-9);
    }
}

using System;
using System.Threading;

namespace Elapsong.Core
{
    public enum SynthCommandKind : byte { SetRing, SetBpm, Seek, SetVolume, SetWear, SetKit, SetMix }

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
            for (int i = 0; i < MaxRings; i++)
            {
                Ring r = _rings[i];
                if (!r.Enabled) continue;
                int phase = (int)(beat % r.Prime);
                if (phase == 0) primes |= 1 << i;
                else if (phase == r.Echo1 || phase == r.Echo2) echoes |= 1 << i;
                else continue;
                bool echo = phase != 0;
                uint seed = unchecked((uint)beat * 2654435761u + (uint)i * 40503u);
                _voices[echo ? i + MaxRings : i].Trigger((VoiceKind)i, echo, 0.5f, _segment.SampleRate, seed, _kit);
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
                _tape.Process(dry, room, ghost, out float l, out float r);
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
            x *= 2; float a = Math.Abs(x); if (a <= 0.6f) return x;
            return Math.Sign(x) * (0.6f + 0.36f * (float)Math.Tanh((a - 0.6f) / 0.36f));
        }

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

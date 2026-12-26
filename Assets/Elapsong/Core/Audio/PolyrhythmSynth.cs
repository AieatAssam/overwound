using System;
using System.Threading;

namespace Elapsong.Core
{
    public enum SynthCommandKind : byte { SetRing, SetBpm, Seek, SetVolume }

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

        int _version;
        ClockSnapshot _snapshot;

        public PolyrhythmSynth(double sampleRate, double bpm, double startBeat = 0)
        {
            _segment = new BeatSegment(0, startBeat, bpm, sampleRate);
            _nextBeat = FirstBeat(startBeat);
        }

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
                _voices[echo ? i + MaxRings : i].Trigger((VoiceKind)(i % 6), echo, 0.5f, _segment.SampleRate, seed);
            }
            if ((primes | echoes) != 0)
                _onsets.TryEnqueue(new OnsetEvent { Beat = beat, Sample = _sample, PrimeMask = primes, EchoMask = echoes });
        }

        void Mix(float[] data, int channels, int from, int to)
        {
            for (int f = from; f < to; f++)
            {
                float y = 0;
                for (int v = 0; v < _voices.Length; v++)
                    if (_voices[v].Active) y += _voices[v].Next();
                _volumeNow += (_volume - _volumeNow) * 0.002f;
                y *= _volumeNow;
                y = (float)(0.98 * Math.Tanh(y / 0.98));
                int o = f * channels;
                for (int c = 0; c < channels; c++) data[o + c] += y;
            }
        }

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

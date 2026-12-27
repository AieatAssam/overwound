using System;

namespace Overwound.Core
{
    /// <summary>
    /// A constant-tempo stretch of the timeline, anchored at a (fractional) sample and a beat.
    /// Every position is computed from the anchor, never accumulated, so it cannot drift.
    /// Tempo changes start a new segment at the same beat, so the phase never jumps.
    /// </summary>
    public readonly struct BeatSegment
    {
        public readonly double Sample0;
        public readonly double Beat0;
        public readonly double Bpm;
        public readonly double SampleRate;

        public BeatSegment(double sample0, double beat0, double bpm, double sampleRate)
        {
            if (!(bpm > 0)) throw new ArgumentOutOfRangeException(nameof(bpm));
            if (!(sampleRate > 0)) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            Sample0 = sample0; Beat0 = beat0; Bpm = bpm; SampleRate = sampleRate;
        }

        public double SamplesPerBeat => 60.0 * SampleRate / Bpm;
        public double BeatAt(double sample) => Beat0 + (sample - Sample0) / SamplesPerBeat;
        public double ExactSampleOf(double beat) => Sample0 + (beat - Beat0) * SamplesPerBeat;

        /// <summary>First whole sample at or after the beat. The epsilon absorbs rounding on exact hits.</summary>
        public long OnsetSampleOf(long beat) => (long)Math.Ceiling(ExactSampleOf(beat) - 1e-6);

        public BeatSegment WithBpmAtBeat(double beat, double bpm) => new BeatSegment(ExactSampleOf(beat), beat, bpm, SampleRate);
    }

    public static class RingMath
    {
        /// <summary>Turns in [0,1) travelled by a ring. The whole beat is reduced first to keep precision over long runs.</summary>
        public static double Turn(double beat, int prime)
        {
            double whole = Math.Floor(beat);
            long m = (long)whole % prime;
            if (m < 0) m += prime;
            return (m + (beat - whole)) / prime;
        }

        public static long BeatsUntil(long beat, int prime, int offset)
        {
            long r = (offset - beat) % prime;
            return r < 0 ? r + prime : r;
        }
    }
}

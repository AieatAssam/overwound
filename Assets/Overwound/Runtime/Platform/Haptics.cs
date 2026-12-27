namespace Overwound
{
    /// <summary>Game-facing haptics. Call from the main thread.</summary>
    public static class Haptics
    {
        // Sliding window over the last four ticks. Slightly under 1 s so frame jitter
        // does not drop ticks arriving at exactly 4 per second.
        const double TickWindow = 0.98;
        static readonly double[] TickTimes =
        {
            double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity
        };
        static int _oldestTick;

        public static bool Enabled { get; set; } = true;

        /// <summary>Warms up the engine; hits requested before it is running are dropped.</summary>
        public static void Prepare()
        {
            if (Enabled) NativeBridge.PrepareHaptics();
        }

        /// <param name="intensity">0 to 1.</param>
        public static void Play(HapticKind kind, float intensity = 1f)
        {
            if (!Enabled || !(intensity > 0f)) return; // also rejects NaN
            if (kind == HapticKind.Tick)
            {
                double now = NativeBridge.MonotonicSeconds;
                if (now - TickTimes[_oldestTick] < TickWindow) return;
                TickTimes[_oldestTick] = now;
                _oldestTick = (_oldestTick + 1) % TickTimes.Length;
            }
            NativeBridge.PlayHaptic(kind, intensity > 1f ? 1f : intensity);
        }
    }
}

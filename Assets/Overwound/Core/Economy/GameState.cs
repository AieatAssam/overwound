using System;

namespace Overwound.Core
{
    public sealed class RingState { public int Level; public int Echoes; public bool Muted; public bool Owned => Level > 0; }

    /// <summary>A bounced run: enough to describe it and to render it again as audio.</summary>
    public sealed class GhostReel
    {
        public int Number;
        public double Bpm, Health, Pulses;
        /// <summary>Pulses per second when the run ended. Reels from before this was kept get an estimate: a run usually makes about 200 seconds' worth of its last speed.</summary>
        public double Speed { get => _speed > 0 ? _speed : Pulses / 200; set => _speed = value; }
        double _speed;
        public int BestEvent;
        public bool Muted;
        public int[] Primes = Array.Empty<int>();
        public int[] Echoes = Array.Empty<int>();
        public uint Seed;
    }

    /// <summary>The complete, saveable state of a game. No engine types and no behaviour beyond resets.</summary>
    public sealed class GameState
    {
        public const int StartBeat = 1;

        // timeline
        public double Beat = StartBeat;
        public long LastPaidBeat = StartBeat;

        // this run
        public double Pulses, RunPulses, RunSeconds;
        // AutoBudget is a spending limit inside Pulses, never a second wallet.
        public double AutoBudget;
        public double WearBeats;
        public int BpmSteps, Preservation;
        public double Resonance;
        public int RunBestEvent;
        public RingState[] Rings;

        // kept across tiers. Currency[i] belongs to tier i + 1.
        public double[] Currency = new double[5];
        public double AcetateSinceDub, SealsSinceSignal, LifetimeAcetate;
        public int AutoBuyMask, LegacyBuyers;
        public int[] TierCount = new int[5];
        public int GhostReelCount;
        public System.Collections.Generic.List<GhostReel> Reels = new System.Collections.Generic.List<GhostReel>();

        // lifetime
        public double LifetimePulses, PlaySeconds;
        public long LifetimeBeats;
        public int BestEvent;
        public long[] EventCounts = new long[9];
        public bool FirstTapUsed;
        public int Unlocks;              // UnlockFlag bits
        public System.Collections.Generic.HashSet<string> Owned = new System.Collections.Generic.HashSet<string>();
        public string Faceplate = "walnut", Kit = "studio", Theme = "ribbon";

        public GameState(int rings)
        {
            Rings = new RingState[rings];
            for (int i = 0; i < rings; i++) Rings[i] = new RingState();
            Rings[0].Level = 1;
        }

        /// <summary>Clears a run. The beat keeps counting: resetting it would replay the alignment at beat 0.</summary>
        public void ResetRun()
        {
            Pulses = RunPulses = RunSeconds = WearBeats = Resonance = AutoBudget = 0;
            if (TierCount[3] == 0) BpmSteps = 0;
            Preservation = RunBestEvent = 0;
            for (int i = 0; i < Rings.Length; i++) { Rings[i].Level = 0; if (TierCount[4] == 0) Rings[i].Echoes = 0; Rings[i].Muted = false; }
            Rings[0].Level = 1;
        }

        public bool Has(UnlockFlag f) => (Unlocks & (int)f) != 0;
    }

    /// <summary>Interface pieces that appear at milestones and then stay.</summary>
    [Flags]
    public enum UnlockFlag
    {
        BuyRing1 = 1, OfferRing2 = 2, Waterfall = 4, Tabs = 8, TapeTab = 16, ReelTab = 32, Meter = 64, Workshop = 128, TapRetired = 256,
    }
}

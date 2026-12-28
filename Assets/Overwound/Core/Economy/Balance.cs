using System;

namespace Overwound.Core
{
    [Serializable]
    public sealed class RingSpec
    {
        public string name;
        public string voice;
        public int prime;
        public double unlockCost;
        public double baseCost;
        public double growth;
        public double baseYield;
        public double echo1Cost, echo2Cost;
        // Ordered to preserve the first two lamps on existing runs and ghost reels.
        public int[] echoBeats;
        public int EchoCapacity => echoBeats.Length;
        public int EchoMask(int count)
        {
            int mask = 0;
            for (int i = 0; i < count && i < EchoCapacity; i++) mask |= 1 << echoBeats[i];
            return mask;
        }
        /// <summary>Required prestige index, or -1 for a starter voice.</summary>
        public int unlockTier;
    }

    [Serializable]
    public sealed class TierSpec
    {
        public string name, currency, verb;
        /// <summary>Both the gate and the divisor of the reward formula, so passing the gate always pays at least 1.</summary>
        public double gate;
        public double exponent;
        public double bonusPerUnit;
    }

    /// <summary>Every tunable number. Plain data: the ScriptableObject wraps it, the tests use the defaults.</summary>
    [Serializable]
    public sealed class Balance
    {
        public RingSpec[] rings;
        public TierSpec[] tiers;
        /// <summary>Indexed by the number of rings hit together. Index 0 is unused.</summary>
        public double[] eventMultiplier;

        public int milestoneEvery = 25;
        public double echoYield = 0.5, extraEchoGrowth = 6;
        public int[] autoBuyTier = { 1, 1, 2, 2, 2, 2, 3, 3 };
        public double autoBuyShare = .20;
        public double backingHalfLevel = 110, backingCap = 0.40;

        public double startBpm = 90, bpmPerStep = 5;
        public int maxBpmSteps = 30;
        public double bpmCost = 1000, bpmGrowth = 1.48;

        public double wearPerBeat = 0.00038, preservationFactor = 0.82, healthFloor = 0.15;
        public int maxPreservation = 12;
        public double preservationCost = 3500, preservationGrowth = 2.15;

        public double ghostReelBonus = 0.25;
        /// <summary>How many of the newest reels are heard and push the run, and how hard: a reel that was ten times faster than the run multiplies income by 10^ghostPull.</summary>
        public int ghostsPlaying = 2;
        public double ghostPull = 0.10;
        public double bounceMinSeconds = 120;

        public double resonancePerCharge = 0.05, resonanceCap = 0.60, resonanceKeep = 0.875;

        public double tapWindowSeconds = 0.100, tapWindowBeats = 0.32;
        public double streak1 = 1.5, streak2 = 2.0;
        public int streakBeats = 6;
        /// <summary>A mistimed tap costs this many beats of income, never more than a share of what is held.</summary>
        public double missBeats = 2, missShare = 0.05;
        public double syncWindowSeconds = 0.080, syncBonus = 0.25;

        /// <summary>Large effects fire only for events that are at least this rare on average.</summary>
        public double bigEventMinMeanBeats = 32;
        public int telegraphBeats = 8;

        public double offlineCapHours = 8, offlineCapHoursExtended = 24;

        public static Balance Default() => new Balance
        {
            rings = new[]
            {
                Ring("Ring 1", "Woodblock", 3, 0, 80, 1.14, 2, 600, 6500, new[] { 1, 2 }),
                Ring("Ring 2", "Sub-Kick", 5, 6, 600, 1.15, 6, 900, 8100, new[] { 4, 2 }),
                Ring("Ring 3", "Rimshot", 7, 300, 3200, 1.16, 18, 11250, 81000, new[] { 4, 2, 6 }),
                Ring("Ring 4", "Brushed Hat", 11, 24e3, 22e3, 1.17, 55, 1.2e6, 8.64e6, new[] { 3, 7, 9, 5 }),
                Ring("Ring 5", "Glass Marimba", 13, 360e3, 180e3, 1.18, 180, 16.25e6, 117e6, new[] { 8, 4, 11, 2, 6 }),
                Ring("Ring 6", "Analog Pulse", 17, 9.5e6, 1.6e6, 1.19, 650, 237.5e6, 1.71e9, new[] { 12, 6, 3, 9, 15, 1 }),
                Ring("Ring 7", "Tape Bell", 19, 140e6, 15e6, 1.20, 2400, 3.5e9, 25.2e9, new[] { 12, 6, 16, 3, 9, 14, 18 }, 2),
                Ring("Ring 8", "Low Reed", 23, 2.2e9, 150e6, 1.21, 9000, 55e9, 396e9, new[] { 15, 7, 19, 11, 3, 5, 13, 21 }, 3),
            },
            tiers = new[]
            {
                new TierSpec { name = "Bounce to Tape", currency = "Oxide", verb = "Bounce", gate = 20e6, exponent = 0.30, bonusPerUnit = 0.35 },
                new TierSpec { name = "Press Acetate", currency = "Acetate", verb = "Press", gate = 25, exponent = 1, bonusPerUnit = 20 },
                new TierSpec { name = "Master Vault", currency = "Vault Seals", verb = "Seal", gate = 16, exponent = 1, bonusPerUnit = 420 },
                new TierSpec { name = "Lacquer Dubplate", currency = "Dubplates", verb = "Cut", gate = 128, exponent = 1, bonusPerUnit = 1600 },
                new TierSpec { name = "Archival Broadcast", currency = "Signal", verb = "Broadcast", gate = 96, exponent = 1, bonusPerUnit = 16000 },
            },
            eventMultiplier = new double[] { 0, 1, 4, 18, 90, 500, 3500, 25000, 200000 },
        };

        static RingSpec Ring(string name, string voice, int p, double unlock, double c0, double r, double b, double e1, double e2, int[] beats, int gate = -1) =>
            new RingSpec { name = name, voice = voice, prime = p, unlockCost = unlock, baseCost = c0, growth = r, baseYield = b, echo1Cost = e1, echo2Cost = e2, echoBeats = beats, unlockTier = gate };
    }

    public static class EventNames
    {
        static readonly string[] Names = { "", "Single", "Duet", "Triad", "Quartet", "Quintet", "Eclipse", "Septet Eclipse", "Grand Eclipse" };
        public static string Of(int k) => Names[Math.Max(0, Math.Min(k, Names.Length - 1))];
    }
}

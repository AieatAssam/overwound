using System;
using System.IO;
using Overwound.Core;
using NUnit.Framework;

namespace Overwound.Tests
{
    public class EconomyTests
    {
        static Economy New(params int[] levels)
        {
            Balance b = Balance.Default();
            var s = new GameState(b.rings.Length);
            for (int i = 0; i < levels.Length; i++) s.Rings[i].Level = levels[i];
            return new Economy(b, s);
        }

        [Test]
        public void FirstAlignmentsLandWhereTheDesignSays()
        {
            Economy e = New(1, 1, 1);
            Assert.AreEqual(15, e.NextEvent(1, 2, 200).Beat);
            Assert.AreEqual(105, e.NextEvent(1, 3, 200).Beat);
            e.S.Rings[3].Level = 1;
            Assert.AreEqual(1155, e.NextEvent(1, 4, 2000).Beat);
        }

        [Test]
        public void ANewPlayerCanOwnRing2InTimeForTheFirstDuet()
        {
            Economy e = New(1);
            bool bought = false; long duet = 0;
            for (long beat = 2; beat <= 15; beat++)
            {
                BeatResult r = e.PlayBeat(beat);
                if (!bought) bought = e.BuyLevels(1, 1);
                if (r.Count == 2) duet = beat;
            }
            Assert.IsTrue(bought);
            Assert.AreEqual(15, duet);
            Assert.Less((15 - GameState.StartBeat) * 60.0 / 90, 10);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MeanIncomeMatchesAFullCycleOfRealBeats(bool pressed)
        {
            Economy e = New(30, 12, 7, 3, 2);
            e.B.wearPerBeat = 0;
            e.B.resonancePerCharge = 0;
            if (pressed) e.S.TierCount[1] = 1;
            for (int i = 0; i < 5; i++) e.S.Rings[i].Echoes = e.B.rings[i].EchoCapacity;
            double sum = 0;
            for (long b = 1; b <= 15015; b++) sum += e.PlayBeat(b).Payout;
            Assert.AreEqual(sum / 15015, e.MeanPerBeat(), sum / 15015 * 1e-10);
            double parts = 0;
            for (int i = 0; i < 8; i++) parts += e.RingPerSecond(i);
            Assert.AreEqual(e.PulsesPerSecond, parts, parts * 1e-10);
        }

        [Test]
        public void EachRingBacksOnlyTheRawHitsOfLaterRings()
        {
            Economy e = New(50, 110, 1);
            double kick = e.RingYield(1), rim = e.RingYield(2);
            double sum = e.RingYield(0) + kick + rim + .125 * (kick + rim) + .20 * rim;
            Assert.AreEqual(sum * 18, e.PlayBeat(105).Payout, 1e-7);
        }

        [Test]
        public void EchoPurchasesFillDistinctSpokesAndSurviveSaving()
        {
            Economy e = New(1, 1, 1, 1, 1, 1, 1, 1);
            for (int i = 0; i < 8; i++)
            {
                RingSpec p = e.B.rings[i];
                Assert.AreEqual(Math.Max(2, (p.prime + 2) / 3), p.EchoCapacity);
                double lastCost = 0;
                for (int j = 1; j <= p.EchoCapacity; j++)
                {
                    double cost = e.EchoCost(i);
                    Assert.Greater(cost, lastCost);
                    lastCost = cost;
                    e.S.Pulses = cost;
                    double before = e.PulsesPerSecond, gain = e.GainPerSecond(i, 0, 1);
                    Assert.IsTrue(e.BuyEcho(i));
                    Assert.AreEqual(0, e.S.Pulses);
                    Assert.AreEqual(before + gain, e.PulsesPerSecond, before * 1e-9);
                    int hits = 0;
                    for (int beat = 1; beat <= p.prime; beat++)
                    {
                        e.Hits(beat, out _, out int mask);
                        if ((mask & (1 << i)) != 0) hits++;
                    }
                    Assert.AreEqual(j, hits);
                }
                e.S.Pulses = 1e30;
                Assert.IsFalse(e.BuyEcho(i));
                Assert.AreEqual(1e30, e.S.Pulses);
            }
            string saved = SaveCodec.Encode(new SaveFile { State = e.S });
            Assert.AreEqual(LoadStatus.Ok, SaveCodec.Decode(saved, 8, out SaveFile file));
            Assert.AreEqual(saved, SaveCodec.Encode(file));
        }

        [Test]
        public void EchoesStillPayHalfAfterPressingAndSealing()
        {
            Economy e = New(1, 1, 1, 1, 1, 1, 1, 1);
            e.S.TierCount[1] = 1;
            e.S.Rings[0].Echoes = e.S.Rings[1].Echoes = 1; // former blueprint
            e = new Economy(e.B, e.S);
            Assert.AreEqual(2, e.S.Rings[1].Echoes);
            Assert.IsFalse(e.BuyEcho(0));
            e.S.Currency[1] = e.B.tiers[2].gate;
            Assert.IsTrue(e.Prestige(2, out _));
            Assert.AreEqual(0, e.S.Currency[1]);
            Assert.AreEqual(.5, e.EchoYield);
            e.S.Rings[7].Level = 1;
            e.S.Rings[7].Echoes = 8;
            double pay = e.RingYield(0) + (1 + e.Backing(0)) * e.RingYield(7) * .5;
            Assert.AreEqual(pay * 4 * e.PrestigeMultiplier, e.PlayBeat(21).Payout, 1e-7);
        }

        [Test]
        public void OxidePaceOnlyCountsThisRunsWholeReward()
        {
            Economy e = New(1);
            e.S.Currency[0] = 50;
            Assert.AreEqual(0, e.OxidePerMinute);
            e.S.RunPulses = e.NeededForMore(0, 2);
            e.S.RunSeconds = 120;
            Assert.AreEqual(1.5, e.OxidePerMinute);
            Assert.IsTrue(e.Prestige(0, out _));
            Assert.AreEqual(0, e.OxidePerMinute);
        }

        [TestCase(25, 0)]
        [TestCase(49, 1)]
        [TestCase(154, 7)]
        [TestCase(500, 3)]
        public void PressKeepsChangeAndImprovesIncome(int oxide, int acetate)
        {
            Economy e = New(1);
            e.S.TierCount[0] = 1;
            e.S.Currency[0] = oxide;
            e.S.Currency[1] = acetate;
            e.S.GhostReelCount = 4;
            double before = e.PrestigeMultiplier;
            Assert.AreEqual(oxide % 25, e.OxideAfterPress);
            Assert.IsTrue(e.Prestige(1, out _));
            Assert.AreEqual(oxide % 25, e.S.Currency[0]);
            Assert.AreEqual(acetate + oxide / 25, e.S.Currency[1]);
            Assert.AreEqual(before + 11.25 * (oxide / 25), e.PrestigeMultiplier, 1e-8);
        }

        [TestCase(23, 2, 1)]
        [TestCase(24, 1, 1)]
        [TestCase(150, 5, 6)]
        [TestCase(25, 1, 1)]
        public void PressPreviewMatchesBothTransactions(int held, int pending, int expected)
        {
            Economy e = New(1);
            e.S.Currency[0] = held;
            e.S.TierCount[0] = 1;
            e.S.RunPulses = e.NeededForMore(0, pending - 1);
            e.S.RunSeconds = 120;
            Assert.AreEqual(held + pending, e.OxideAfterBounce);
            Assert.AreEqual(expected, e.AcetateAfterBounce);
            Assert.AreEqual(held, e.S.Currency[0]);
            Assert.IsTrue(e.Prestige(0, out _));
            Assert.AreEqual(expected, e.TierReward(1));
            Assert.IsTrue(e.Prestige(1, out _));
            Assert.AreEqual(expected, e.S.LifetimeAcetate);
        }

        [Test]
        public void NextAcetateUsesWholeOxideAndIncludesTheBounceDelay()
        {
            Economy e = New(1);
            e.S.Currency[0] = 24;
            e.S.RunPulses = 20e6 - 1;
            Assert.AreEqual(25, e.NextPressOxide);
            Assert.AreEqual(1, e.PulsesToNextPress);
            Assert.AreEqual(120, e.SecondsToNextPress);
            e.S.RunPulses++;
            Assert.AreEqual(1, e.AcetateAfterBounce);
            Assert.AreEqual(50, e.NextPressOxide);
            e.S.RunPulses += e.PulsesToNextPress;
            Assert.AreEqual(2, e.AcetateAfterBounce);
        }

        [Test]
        public void AutoBuyUnlocksByTierAndSurvivesEveryReset()
        {
            Economy e = New(1);
            e.S.TierCount[0] = 1;
            e.S.Currency[0] = 25 * 128;
            int[] counts = { 0, 2, 6, 8, 8 };
            for (int t = 1; t <= 4; t++)
            {
                if (t == 4) e.S.SealsSinceSignal = e.B.tiers[4].gate;
                Assert.IsTrue(e.Prestige(t, out _));
                Assert.AreEqual(t == 1 ? 105 : 120, e.Bpm);
                for (int i = 0; i < 8; i++)
                    Assert.AreEqual(i < counts[t], e.AutoUnlocked(i));
                e.SetAutoBuy(7, true);
                Assert.AreEqual(t >= 3, e.AutoEnabled(7));
            }
            var json = SaveCodec.Encode(new SaveFile { State = e.S });
            Assert.AreEqual(LoadStatus.Ok, SaveCodec.Decode(json, 8, out SaveFile loaded));
            var next = new Economy(e.B, loaded.State);
            Assert.IsTrue(next.AutoEnabled(7));
            Assert.IsFalse(next.AutoEnabled(6));
        }

        [Test]
        public void ManualTenDoesNotChangeAutoBuySize()
        {
            Economy e = New(1);
            e.S.TierCount[1] = 1;
            e.S.Pulses = 1e8;
            e.SetAutoBuy(0, true);
            Assert.IsTrue(e.BuyLevels(0, 10));
            Assert.AreEqual(11, e.S.Rings[0].Level);
            double before = e.S.Pulses, price = e.LevelCost(0);
            e.AutoBuy(1e7);
            Assert.AreEqual(12, e.S.Rings[0].Level);
            Assert.AreEqual(before - price, e.S.Pulses);
            Assert.IsTrue(e.BuyLevels(0, 10));
            Assert.AreEqual(22, e.S.Rings[0].Level);
        }

        [TestCase(2, 16, 100)]
        [TestCase(2, 51, 300)]
        [TestCase(3, 128, 1600)]
        [TestCase(3, 387, 4800)]
        [TestCase(4, 96, 16000)]
        [TestCase(4, 290, 48000)]
        public void HigherTiersKeepSurplusAndIncreaseIncome(int tier, int amount, double gain)
        {
            Economy e = New(1);
            var s = e.S;
            Array.Fill(s.TierCount, 2);
            s.GhostReelCount = 20;
            s.Currency = new double[] { 140, tier == 2 ? amount : 17, 9, 4, 2 };
            s.AcetateSinceDub = tier == 3 ? amount : 23;
            s.SealsSinceSignal = tier == 4 ? amount : 11;
            double expected = e.PrestigeMultiplier + gain;
            Assert.AreEqual(expected, e.MultiplierAfter(tier), 1e-8);
            Assert.IsTrue(e.Prestige(tier, out _));
            Assert.AreEqual(expected, e.PrestigeMultiplier, 1e-8);
            Assert.AreEqual(amount % e.B.tiers[tier].gate, e.TierCounter(tier));
            Assert.IsFalse(e.TierReady(tier));
            Assert.AreEqual(140, s.Currency[0]);
            Assert.AreEqual(20, s.GhostReelCount);
            if (tier != 2) Assert.AreEqual(17, s.Currency[1]);
            if (tier != 3) Assert.AreEqual(23, s.AcetateSinceDub);
            if (tier == 4) Assert.AreEqual(4, s.Currency[3]);
            if (tier == 3) Assert.AreEqual(11, s.SealsSinceSignal);
        }

        [Test]
        public void AutoBuyOnlyUsesItsShareOfLiveIncome()
        {
            Economy e = New(1);
            e.S.TierCount[1] = 1;
            e.S.Pulses = 10000;
            e.SetAutoBuy(1, true);
            e.SettleBeats(1000);
            double before = e.S.Pulses;
            Assert.AreEqual(0, e.AutoBuy(0));
            Assert.AreEqual(0, e.AutoBuy(25));
            Assert.AreEqual(2, e.AutoBuy(5));
            Assert.AreEqual(before - 6, e.S.Pulses);
            Assert.AreEqual(1, e.S.Rings[1].Level);
            Assert.AreEqual(0, e.S.Rings[1].Echoes);
            e.SetAutoBuy(1, false);
            e.AutoBuy(100000);
            Assert.AreEqual(1, e.S.Rings[1].Level);
            Assert.AreEqual(0, e.S.AutoBudget);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AllEightRingsContributeAtComparableUpgradeBudgets(bool full)
        {
            Economy e = New(1, 1, 1, 1, 1, 1, 1, 1);
            e.S.TierCount[1] = e.S.TierCount[2] = 1;
            for (int i = 0; i < 8; i++)
            {
                e.S.Pulses = 15e9; // Same level budget for each voice, echoes held separately.
                e.BuyLevels(i, int.MaxValue);
                e.S.Rings[i].Echoes = full ? e.B.rings[i].EchoCapacity : 2;
            }
            for (int i = 0; i < 8; i++)
            {
                double share = e.RingPerSecond(i) / e.PulsesPerSecond;
                TestContext.WriteLine($"{e.B.rings[i].voice} Lv {e.S.Rings[i].Level}: {share:P1}");
                Assert.That(share, Is.InRange(.08, .22));
                Assert.Greater(e.GainPerSecond(i, 1, 0), 0);
            }
        }

        [Test]
        public void NextUpgradeSkipsOwnedCosmeticsAndCompletedMilestones()
        {
            Economy e = New(1);
            var s = e.S;
            for (int i = 0; i < 5; i++) Assert.AreEqual(1, e.NextUpgrade(i).target);
            Array.Fill(s.TierCount, 1);
            s.TierCount[4] = 0;
            s.Currency[0] = 20;
            s.Currency[1] = 4;
            Catalog.Grant(s);
            s.Currency[0] = s.Currency[1] = 0;
            Assert.AreEqual(("Ivory", 25d), e.NextUpgrade(0));
            Assert.AreEqual(("Midnight Matte", 8d), e.NextUpgrade(1));
            s.Currency[2] = 3;
            s.Currency[3] = 2;
            Assert.AreEqual(4, e.NextUpgrade(2).target);
            Assert.AreEqual(("Permanent echo for Glass Marimba", 3d), e.NextUpgrade(3));
            s.Currency[2] = s.Currency[3] = 6;
            Assert.IsNull(e.NextUpgrade(2).name);
            Assert.IsNull(e.NextUpgrade(3).name);
        }

        [Test]
        public void BroadcastMilestonesWorkAcrossBulkClaimsAndReload()
        {
            Economy e = New(1);
            var s = e.S;
            s.TierCount[3] = 1;
            void Broadcast(int count)
            {
                s.SealsSinceSignal = count * e.B.tiers[4].gate;
                Assert.IsTrue(e.Prestige(4, out _));
            }
            Broadcast(1);
            Assert.AreEqual(2, e.NextUpgrade(4).target);
            Broadcast(2);
            Assert.AreEqual(48, e.AwayHours);
            Assert.AreEqual(4, e.NextUpgrade(4).target);
            Assert.AreEqual(90, e.EventMultiplier(4));
            Broadcast(1);
            Assert.AreEqual(18, e.EventMultiplier(3));
            Assert.AreEqual(180, e.EventMultiplier(4));
            Assert.AreEqual(400000, e.EventMultiplier(8));
            Assert.AreEqual(8, e.NextUpgrade(4).target);
            Broadcast(4);
            Assert.AreEqual(16, e.NextUpgrade(4).target);
            double expected = e.PulsesPerSecond * 172800;
            Assert.AreEqual(expected, e.SettleBeats(e.Bpm * 2880), expected * 1e-9);
            Assert.AreEqual(1, e.Health);
            Broadcast(8);
            Assert.IsNull(e.NextUpgrade(4).name);
            foreach (var ring in s.Rings) Assert.AreEqual(25, ring.Level);
            string json = SaveCodec.Encode(new SaveFile { State = s });
            Assert.AreEqual(LoadStatus.Ok, SaveCodec.Decode(json, 8, out SaveFile loaded));
            e = new Economy(e.B, loaded.State);
            e.S.RunSeconds = 30;
            e.S.RunPulses = e.B.tiers[0].gate;
            Assert.IsTrue(e.Prestige(0, out _));
            foreach (var ring in e.S.Rings) Assert.AreEqual(25, ring.Level);
            Assert.IsTrue(e.WearFree);
        }

        [Test]
        public void OfflineIsSplitInvariantAndCrossesTheHealthFloor()
        {
            Economy a = New(20, 10, 5), b = New(20, 10, 5);
            double whole = a.SettleBeats(50000), parts = 0;
            foreach (double n in new[] { 10.5, 2000, 1500.25, 6000, 40489.25 }) parts += b.SettleBeats(n);
            Assert.AreEqual(whole, parts, whole * 1e-9);
            Assert.AreEqual(a.B.healthFloor, a.Health, 1e-12);
        }

        [Test]
        public void EightHoursSettleInWellUnderTenMilliseconds()
        {
            Economy e = New(40, 30, 20, 10, 5, 2);
            e.SettleBeats(1);
            var w = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 100; i++) e.SettleBeats(8 * 3600 * 4);
            Assert.Less(w.Elapsed.TotalMilliseconds / 100, 1);
        }

        [Test]
        public void ResonanceChargesOnNeighbouringNotches()
        {
            Economy e = New(1, 1); // 5 and 6 are one beat apart
            for (long b = 1; b <= 5; b++) Assert.AreEqual(0, e.PlayBeat(b).NearB + 1);
            BeatResult r = e.PlayBeat(6);
            Assert.AreEqual(1, r.NearA); Assert.AreEqual(0, r.NearB);
            Assert.Greater(e.ResonanceBonus, 1.04);
        }

        [TestCase(-0.04)]
        [TestCase(0.04)]
        public void DuetSyncPaysOnceOnEitherSideOfTheBeat(double offset)
        {
            Economy e = New(1, 1);
            e.S.Resonance = 2;
            Upcoming duet = e.NextEvent(12, 2, 8);
            e.Announce(duet);
            BeatResult hit = offset > 0 ? e.PlayBeat(15) : default;
            Assert.IsTrue(e.Tap(15 + offset));
            Assert.AreEqual(Economy.SyncResult.Hit, e.TrySync(15 + offset, duet, hit, out double bonus));
            if (offset < 0) hit = e.PlayBeat(15);
            Assert.AreEqual(hit.Payout * e.B.syncBonus, bonus, 1e-8);
            Assert.AreEqual(Economy.SyncResult.None, e.TrySync(15.06, default, hit, out _));
            Assert.AreEqual(Economy.TapGrade.Ignored, e.Tap(15.4, out double lost));
            Assert.AreEqual(0, lost);
        }

        [Test]
        public void VaultAndLacquerUnlockSeparateVoices()
        {
            Economy e = New(1);
            e.S.TierCount[1] = 1;
            e.S.Currency[1] = 48;
            Assert.IsTrue(e.Prestige(2, out _));
            Assert.AreEqual(3, e.S.Preservation);
            for (int i = 1; i <= 6; i++) e.S.Rings[i].Level = 1;
            e.S.Pulses = 1e15;
            Assert.IsFalse(e.BuyLevels(7, 1));
            e.S.BpmSteps = 12;
            e.S.AcetateSinceDub = 256;
            Assert.IsTrue(e.Prestige(3, out _));
            Assert.AreEqual(12, e.S.BpmSteps);
            Assert.AreEqual(1, e.S.Rings[3].Echoes);
            Assert.AreEqual(0, e.S.Rings[4].Echoes);
            for (int i = 1; i <= 6; i++) e.S.Rings[i].Level = 1;
            e.S.Pulses = 1e15;
            Assert.IsTrue(e.BuyLevels(7, 1));
        }

        [Test]
        public void LateTierStartsPersistThroughBounces()
        {
            Economy e = New(1);
            e.S.AcetateSinceDub = 128;
            Assert.IsFalse(e.Prestige(3, out _));
            e.S.TierCount[2] = 1;
            Assert.IsTrue(e.Prestige(3, out _));
            Assert.AreEqual(60, e.BounceDelay);
            Assert.AreEqual(1, e.S.Rings[2].Echoes);
            e.S.BpmSteps = 19;
            e.S.SealsSinceSignal = 96;
            Assert.IsTrue(e.Prestige(4, out _));
            e.S.Rings[2].Echoes = 3;
            e.S.RunPulses = 20e6;
            e.S.RunSeconds = 30;
            Assert.IsTrue(e.Prestige(0, out _));
            Assert.IsTrue(e.S.Rings[2].Owned);
            Assert.AreEqual(e.B.maxPreservation, e.S.Preservation);
            Assert.AreEqual(30, e.BounceDelay);
            Assert.AreEqual(19, e.S.BpmSteps);
            Assert.AreEqual(3, e.S.Rings[2].Echoes);
        }

        [Test]
        public void TapStreakAndSyncRewardTimingNotMashing()
        {
            Economy e = New(1, 1, 1);
            Assert.IsFalse(e.Tap(2.0));
            Assert.IsTrue(e.Tap(3.05)); Assert.AreEqual(2, e.StreakLevel);
            Upcoming next = e.NextEvent(100, 3, 8);
            Assert.AreEqual(105, next.Beat);
            e.Announce(next);
            Assert.AreEqual(Economy.SyncResult.Miss, e.TrySync(103.5, next, default, out _));
            Assert.AreEqual(Economy.SyncResult.None, e.TrySync(105.0, next, default, out _), "one attempt only");
        }

        [Test]
        public void AMistimedTapCostsPulsesAndTheStreakButNeverBeforeTheFirstGoodOne()
        {
            Economy e = New(1, 1, 1); e.S.Pulses = 1e6;
            Assert.AreEqual(Economy.TapGrade.Miss, e.Tap(2.0, out double lost)); Assert.AreEqual(0, lost); Assert.AreEqual(1e6, e.S.Pulses);
            Assert.AreEqual(Economy.TapGrade.Good, e.Tap(3.05, out _)); Assert.AreEqual(Economy.TapGrade.Ignored, e.Tap(3.08, out _), "one lamp, one tap");
            Assert.IsTrue(e.Tap(5.0)); Assert.AreEqual(2, e.TapRun); double run = e.S.RunPulses;
            Assert.AreEqual(Economy.TapGrade.Miss, e.Tap(5.5, out lost)); Assert.Greater(lost, 0); Assert.AreEqual(1e6 - lost, e.S.Pulses, 1e-6); Assert.AreEqual(0, e.StreakLevel); Assert.AreEqual(0, e.TapRun); Assert.AreEqual(run, e.S.RunPulses);
            e.S.Pulses = 10; e.Tap(6.5, out lost); Assert.LessOrEqual(lost, 1.0001);
            Assert.Less(e.Offset(4.7), 0); Assert.Greater(e.Offset(5.3), 0);
        }

        [Test]
        public void KeepingTimeBeforeAnEventDoesNotSpendItsAttempt()
        {
            Economy e = New(1, 1, 1); Upcoming next = e.NextEvent(100, 3, 8); e.Announce(next);
            Assert.AreEqual(Economy.SyncResult.None, e.TrySync(102.02, next, default, out _)); Assert.AreEqual(Economy.SyncResult.Hit, e.TrySync(105.02, next, default, out _));
        }

        [Test]
        public void EveryRingsShareAddsUpAndTheQuotedGainIsWhatAPurchaseBrings()
        {
            Economy e = New(9, 7, 4, 2); e.S.Rings[0].Echoes = 1; e.S.Pulses = 1e12; double sum = 0; for (int i = 0; i < 8; i++) sum += e.RingPerSecond(i);
            Assert.AreEqual(e.PulsesPerSecond, sum, sum * 1e-9); Assert.AreEqual(0, e.RingPerSecond(5));
            void Same(double gain, Func<bool> buy) { double was = e.PulsesPerSecond; Assert.IsTrue(buy()); Assert.Greater(gain, 0); Assert.AreEqual(gain, e.PulsesPerSecond - was, gain * 1e-6); }
            Same(e.GainPerSecond(1, 10, 0), () => e.BuyLevels(1, 10)); Same(e.GainPerSecond(2, 0, 1), () => e.BuyEcho(2)); Same(e.GainPerSecond(4, 1, 0), () => e.BuyLevels(4, 1)); Same(e.BpmGainPerSecond, () => e.BuyBpm());
        }

        [Test]
        public void EveryTierDeliversTheMultiplierAndTheNextStepItPromised([Range(0, 4)] int t)
        {
            Economy e = New(5, 5, 5); GameState s = e.S; s.RunPulses = 9e8; s.RunSeconds = 999; Array.Fill(s.TierCount, 1); s.GhostReelCount = 3; s.Currency = new double[] { 70, 19, 4, 2, 1 }; s.AcetateSinceDub = 200; s.SealsSinceSignal = 130;
            double want = e.MultiplierAfter(t), r = e.TierReward(t), have = e.TierCounter(t), next = e.NeededForMore(t, r);
            Assert.Greater(next, have); Assert.GreaterOrEqual(Math.Floor(Math.Pow(next * 1.000001 / e.B.tiers[t].gate, e.B.tiers[t].exponent)), r + 1);
            Assert.IsTrue(e.Prestige(t, out _)); Assert.AreEqual(want, e.PrestigeMultiplier, want * 1e-9); Assert.AreEqual(t == 0 ? 4 : 3, s.GhostReelCount);
        }

        [Test]
        public void OnlyTheTwoNewestReelsPushAndTheyFadeAsTheRunCatchesUp()
        {
            Economy e = New(5, 5, 5); GameState s = e.S; double own = e.PulsesPerSecond;
            foreach (double x in new[] { 1e9, 1000, 10 }) s.Reels.Add(new GhostReel { Speed = own * x });
            Assert.AreEqual(Math.Pow(1000 * 10, e.B.ghostPull), e.GhostPush, 1e-9); Assert.AreEqual(own * e.GhostPush, e.PulsesPerSecond, own * 1e-9);
            double sum = 0; for (int i = 0; i < 3; i++) sum += e.RingPerSecond(i); Assert.AreEqual(e.PulsesPerSecond, sum, sum * 1e-9);
            double before = e.PulsesPerSecond, gain = e.GainPerSecond(1, 30, 0), push = e.GhostPush; s.Rings[1].Level += 30;
            Assert.Greater(gain, 0); Assert.AreEqual(before + gain, e.PulsesPerSecond, before * 1e-9); Assert.Less(e.GhostPush, push);
            for (int i = 0; i < 3; i++) s.Rings[i].Level += 200; Assert.AreEqual(1, e.GhostPush);
            s.RunPulses = 9e8; s.RunSeconds = 999; double now = e.PulsesPerSecond; e.Prestige(0, out GhostReel r); Assert.AreEqual(now, r.Speed, now * 1e-9); Assert.Greater(e.GhostPush, 1);
            Assert.AreEqual(1e6, new GhostReel { Pulses = 2e8 }.Speed, "an older reel gets an estimate");
        }

        [Test]
        public void LargeEffectsStayRare()
        {
            Economy e = New(1, 1, 1, 1, 1, 1);
            for (int i = 0; i < 6; i++) e.S.Rings[i].Echoes = 2;
            Assert.GreaterOrEqual(e.MeanBeatsBetween(e.BigEvent()), 32);
            Assert.AreEqual(3, New(1, 1, 1).BigEvent());
        }

        [Test]
        public void PrestigeGatesAlwaysPayAndResetWhatTheyShould()
        {
            Economy e = New(5, 5, 5);
            e.S.RunPulses = 20e6; e.S.RunSeconds = 60;
            Assert.IsFalse(e.TierReady(0), "the two-minute floor");
            e.S.RunSeconds = 120;
            Assert.IsTrue(e.Prestige(0, out GhostReel reel));
            Assert.AreEqual(1, e.S.Currency[0]); Assert.AreEqual(3, reel.Primes.Length);
            Assert.AreEqual(1, e.S.Rings[0].Level); Assert.IsFalse(e.S.Rings[1].Owned);
            Assert.AreEqual(1 + 0.35 + 0.25, e.PrestigeMultiplier, 1e-12);
            for (int t = 1; t < 5; t++)
            {
                if (t == 3) e.S.AcetateSinceDub = e.B.tiers[t].gate; else if (t == 4) e.S.SealsSinceSignal = e.B.tiers[t].gate; else e.S.Currency[t - 1] = e.B.tiers[t].gate;
                Assert.AreEqual(1, e.TierReward(t), $"tier {t + 1}");
                Assert.IsTrue(e.Prestige(t, out _));
                if (t <= 2) Assert.AreEqual(0, e.S.Currency[t - 1]);
                else Assert.AreEqual(1, e.S.Currency[t - 1]);
            }
            Assert.AreEqual(2, e.S.Rings[0].Echoes);
            Assert.AreEqual(.5, e.EchoYield);
        }

        [Test]
        public void SaveRoundTripsExactly()
        {
            Economy e = New(17, 3);
            e.S.Pulses = 1.2345678901234567e103; e.S.Beat = 123456789.123456; e.S.Rings[1].Echoes = 2; e.S.Owned.Add("ivory");
            e.S.RunPulses = 3e7; e.S.RunSeconds = 500; e.Prestige(0, out _); e.S.Pulses = 0.1 + 0.2;
            var f = new SaveFile { State = e.S, Stamp = new SaveStamp { UtcMs = 5, MaxUtcMs = 6, Monotonic = 7.25 } };
            string json = SaveCodec.Encode(f);
            Assert.AreEqual(LoadStatus.Ok, SaveCodec.Decode(json, 8, out SaveFile g));
            Assert.AreEqual(json, SaveCodec.Encode(g));
            Assert.AreEqual(0.1 + 0.2, g.State.Pulses);
        }

        [Test]
        public void DamagedNewerAndOldSavesAreHandled()
        {
            string json = SaveCodec.Encode(new SaveFile { State = New(9).S });
            Assert.AreEqual(LoadStatus.Corrupt, SaveCodec.Decode(json.Substring(0, json.Length / 2), 8, out _));
            Assert.AreEqual(LoadStatus.Corrupt, SaveCodec.Decode(json.Replace("\"level\":9", "\"level\":99"), 8, out _), "edited");
            Assert.AreEqual(LoadStatus.Newer, SaveCodec.Decode(json.Replace("\"schemaVersion\":2", "\"schemaVersion\":99"), 8, out _));
            Assert.AreEqual(LoadStatus.Migrated, SaveCodec.Decode(json.Replace("\"schemaVersion\":2", "\"schemaVersion\":1").Replace(",\"muted\":false", ""), 8, out SaveFile old));
            Assert.AreEqual(9, old.State.Rings[0].Level);
        }

        [Test]
        public void StoreRecoversFromACrashAtAnyStep()
        {
            string dir = Path.Combine(Path.GetTempPath(), "overwound-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new SaveStore(dir, 8);
                var f = new SaveFile { State = New(1).S };
                f.State.Rings[0].Level = 5; store.Write(f);
                f.State.Rings[0].Level = 6; store.Write(f);
                string main = Path.Combine(dir, "overwound.json");
                File.WriteAllText(main, "{ half a fi");
                Assert.AreEqual(5, new SaveStore(dir, 8).Load().State.Rings[0].Level, "falls back");
                File.Delete(main);
                Assert.AreEqual(5, new SaveStore(dir, 8).Load().State.Rings[0].Level, "crash between moves");
                Assert.IsTrue(File.Exists(main + ".corrupt"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void AwayTimeResistsClockChanges()
        {
            var saved = new SaveStamp { UtcMs = 1_000_000, MaxUtcMs = 1_000_000, Monotonic = 500 };
            Assert.AreEqual(3600, AwayTime.Seconds(saved, 1_000_000 + 3_600_000, 500 + 3600), 1e-6);
            Assert.AreEqual(3600, AwayTime.Seconds(saved, 1_000_000 + 3_600_000, 20), 1e-6, "reboot");
            Assert.AreEqual(0, AwayTime.Seconds(saved, 500_000, 20), 1e-6, "set back");
            var cheated = new SaveStamp { UtcMs = 2_000_000, MaxUtcMs = 90_000_000, Monotonic = 600 };
            Assert.AreEqual(0, AwayTime.Seconds(cheated, 50_000_000, 700), 1e-6, "forward, back, forward again");
        }
    }
}

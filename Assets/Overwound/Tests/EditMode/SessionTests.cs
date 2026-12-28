using System;
using Overwound.Core;
using NUnit.Framework;

namespace Overwound.Tests
{
    public class SessionTests
    {
        [Test]
        public void NumbersReadWell()
        {
            Assert.AreEqual("0", Format.Number(0)); Assert.AreEqual("999", Format.Number(999.9)); Assert.AreEqual("1.23K", Format.Number(1239)); Assert.AreEqual("12.4K", Format.Number(12480));
            Assert.AreEqual("142K", Format.Number(142800)); Assert.AreEqual("28.6M", Format.Number(28640123)); Assert.AreEqual("1.24K", Format.Price(1230.5)); Assert.AreEqual("6", Format.Price(6));
            Assert.AreEqual("1.00M", Format.Price(999999)); Assert.AreEqual("137", Format.Price(136.8));
        }

        static Session New(SaveFile f, long utc, double mono) => new Session(Balance.Default(), f, 24000, utc, mono);

        [Test]
        public void PlaysBuysAndSurvivesASaveWithoutAudio()
        {
            var f = new SaveFile { State = new GameState(8) }; Session s = New(f, 1000, 1); int beats = 0; s.OnBeat += _ => beats++;
            double t = 0; for (; t < 60; t += 1 / 60.0) { s.Tick(t, 0, 1 / 60.0); s.BuyLevels(1, 1); s.BuyLevels(0, 1); }
            Assert.That(beats, Is.InRange(88, 92)); Assert.IsTrue(s.S.Rings[1].Owned); Assert.Greater(s.S.LifetimePulses, 20);
            s.Stamp(61000, 61);
            Assert.AreEqual(LoadStatus.Ok, SaveCodec.Decode(SaveCodec.Encode(f), 8, out SaveFile g));
            Session later = New(g, 61000 + 3600000, 61 + 3600);
            Assert.AreEqual(3600, later.Away.Counted, .01); Assert.Greater(later.Away.Earned, 0); Assert.AreEqual(s.S.Beat + 5400, later.S.Beat, 40);
        }

        [Test]
        public void ReturningPlayerCanAutomateLowerRingsWithoutSpendingAwayIncome()
        {
            SaveFile f = Fresh();
            f.State.TierCount[0] = 5;
            f.State.TierCount[1] = 2;
            f.State.AcetateSinceDub = 3;
            f.State.Currency[1] = 3;
            Session s = New(f, 1000, 1);
            Assert.AreEqual(3, s.S.LifetimeAcetate);
            Assert.IsTrue(s.Eco.AutoUnlocked(1));
            Assert.IsFalse(s.Eco.AutoUnlocked(3));
            Assert.IsFalse(s.Eco.AutoEnabled(1));
            s.Eco.SetAutoBuy(1, true);
            s = New(f, 3601000, 3601);
            Assert.Greater(s.Away.Earned, 0);
            Assert.IsFalse(s.S.Rings[1].Owned);
            Assert.AreEqual(0, s.S.AutoBudget);
            int opened = 0;
            s.OnPurchase += () => opened++;
            Run(s, 0, 20);
            Assert.AreEqual(1, opened);
            Assert.IsTrue(s.S.Rings[1].Owned);
            Assert.GreaterOrEqual(s.S.Pulses, s.Away.Earned);
            Assert.IsFalse(s.S.Rings[2].Owned);
        }

        [Test]
        public void LooksAreEarnedOnceAndNeverSpent()
        {
            var s = new GameState(8); s.Currency[0] = 13; Assert.NotNull(Catalog.Grant(s)); Assert.IsTrue(s.Owned.Contains("aluminium")); Assert.AreEqual(13, s.Currency[0]);
            s.Currency[0] = 0; Assert.IsNull(Catalog.Grant(s)); Assert.IsTrue(Catalog.Owned(s, Catalog.Faceplates[1])); Assert.IsFalse(Catalog.Owned(s, Catalog.Faceplates[2]));
        }

        static SaveFile Fresh() => new SaveFile { State = new GameState(8) };
        static double Run(Session s, double t, double seconds) { double end = t + seconds; for (; t < end; t += 1 / 60.0) s.Tick(t, 0, 1 / 60.0); return t; }

        [TestCase(10.0, false)] [TestCase(3600.0, false)] [TestCase(10.0, true)] [TestCase(3600.0, true)]
        public void SleepIsPaidOnceWhateverTheFirstFrameReports(double away, bool longFrame)
        {
            Session s = New(Fresh(), 1000, 1); double t = Run(s, 0, 60); s.Stamp(61000, 61); double beat = s.S.Beat, run = s.S.RunSeconds;
            s.Resume(61000 + (long)(away * 1000), 61 + away, t); int burst = 0; s.OnBeat += _ => burst++;
            s.Tick(t + (longFrame ? away : 1 / 60.0), 0, longFrame ? away : 1 / 60.0);
            Assert.AreEqual(away * 1.5, s.S.Beat - beat, 1); Assert.AreEqual(away, s.S.RunSeconds - run, .1); Assert.LessOrEqual(burst, 1);
        }

        [Test]
        public void SoundCatchesUpWithPurchasesMadeInSilence()
        {
            Session s = New(Fresh(), 1000, 1); s.S.Pulses = 1e30; for (int i = 0; i < 40; i++) { s.BuyBpm(); s.BuyLevels(0, 1); }
            var buffer = new float[2048]; for (int i = 0; i < 60; i++) { s.Synth.Render(buffer, 2, i * 1024 / 24000.0, 24000); s.Tick(i / 24.0, i * 1024 / 24000.0, 1 / 24.0); }
            Assert.AreEqual(s.Eco.Bpm, s.Synth.ReadSnapshot().Bpm, .01);
        }

        [Test]
        public void ALateTapStillCountsForTheEventJustHeard()
        {
            Session s = New(Fresh(), 1000, 1); for (int i = 0; i < 4; i++) { s.S.Rings[i].Level = 1; s.S.Rings[i].Echoes = 2; }
            s.S.Pulses = 1e9; s.BuyLevels(0, 1); bool heard = false; int events = 0, hits = 0; s.OnBeat += r => heard |= r.Count >= Math.Max(3, s.Big);
            for (double t = 0; t < 600; t += 1 / 60.0) { heard = false; s.Tick(t, 0, 1 / 60.0); if (!heard) continue; events++; if (s.Tap().Sync == Economy.SyncResult.Hit) hits++; }
            Assert.Greater(events, 20); Assert.GreaterOrEqual(hits, events - 1, $"{hits} of {events}");
        }

        [Test]
        public void ThePrizeIsKnownWhenTheReelIsArchived()
        {
            Session s = New(Fresh(), 1000, 1); s.S.RunPulses = 1e12; s.S.RunSeconds = 9999; string order = ""; s.OnGrant += _ => order += "grant "; s.OnPrestige += (a, b) => order += "prestige";
            Assert.IsTrue(s.Prestige(0)); Assert.AreEqual("grant prestige", order);
        }
    }
}

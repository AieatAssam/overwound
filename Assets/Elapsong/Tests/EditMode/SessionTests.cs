using System;
using Elapsong.Core;
using NUnit.Framework;

namespace Elapsong.Tests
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
        public void LooksAreEarnedOnceAndNeverSpent()
        {
            var s = new GameState(8); s.Currency[0] = 13; Assert.NotNull(Catalog.Grant(s)); Assert.IsTrue(s.Owned.Contains("aluminium")); Assert.AreEqual(13, s.Currency[0]);
            s.Currency[0] = 0; Assert.IsNull(Catalog.Grant(s)); Assert.IsTrue(Catalog.Owned(s, Catalog.Faceplates[1])); Assert.IsFalse(Catalog.Owned(s, Catalog.Faceplates[2]));
        }
    }
}

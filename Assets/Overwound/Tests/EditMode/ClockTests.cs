using System;
using System.Collections.Generic;
using Overwound.Core;
using NUnit.Framework;

namespace Overwound.Tests
{
    public class ClockTests
    {
        static PolyrhythmSynth Synth(double rate, double bpm)
        {
            var s = new PolyrhythmSynth(rate, bpm, 0);
            int[] primes = { 3, 5, 7 };
            for (int i = 0; i < 3; i++) s.Send(SynthCommand.SetRing(i, primes[i], true, 0));
            return s;
        }

        [TestCase(44100, 256), TestCase(48000, 512), TestCase(48000, 1024), TestCase(24000, 480)]
        public void TenMinutesAt240BpmStaysWithinOneSample(int rate, int block)
        {
            var s = Synth(rate, 240);
            var buf = new float[block * 2];
            long total = 600L * rate, last = 0, seen = 0;
            for (long n = 0; n < total; n += block)
            {
                s.Render(buf, 2, n / (double)rate, rate);
                while (s.TryReadOnset(out OnsetEvent e))
                {
                    Assert.LessOrEqual(Math.Abs(e.Sample - e.Beat * 60.0 * rate / 240), 1.0, $"beat {e.Beat}");
                    Assert.Greater(e.Beat, last);
                    last = e.Beat; seen++;
                }
            }
            int expected = 0;
            for (int b = 1; b <= last; b++) if (b % 3 == 0 || b % 5 == 0 || b % 7 == 0) expected++;
            Assert.AreEqual(expected, seen);
            Assert.GreaterOrEqual(last, 2397); // the last hit before beat 2400
        }

        [Test]
        public void FullyEchoedAudioMatchesPaidHits()
        {
            const int rate = 24000;
            var b = Balance.Default();
            var file = new SaveFile { State = new GameState(8) };
            for (int i = 0; i < 8; i++)
            {
                file.State.Rings[i].Level = 1;
                file.State.Rings[i].Echoes = b.rings[i].EchoCapacity;
            }
            var session = new Session(b, file, rate, 1, 1);
            var audio = new float[512];
            int heard = 0;
            for (int block = 0; block < 800; block++)
            {
                Array.Clear(audio, 0, audio.Length);
                session.Synth.Render(audio, 1, block * 512.0 / rate, rate);
                while (session.Synth.TryReadOnset(out OnsetEvent hit))
                {
                    session.Eco.Hits(hit.Beat, out int prime, out int echo);
                    Assert.AreEqual(prime, hit.PrimeMask);
                    Assert.AreEqual(echo, hit.EchoMask);
                    if ((echo & 128) != 0) heard++;
                }
            }
            Assert.GreaterOrEqual(heard, 8);
        }

        [Test]
        public void TempoChangesNeverSkipOrRepeatABeat()
        {
            const int rate = 48000, block = 512;
            var s = new PolyrhythmSynth(rate, 90, 0);
            s.Send(SynthCommand.SetRing(0, 1, true, 0)); // every beat
            var buf = new float[block * 2];
            var rng = new Random(7);
            long expect = 1, lastSample = 0;
            double lastBeat = 0;
            for (int i = 0; i < 60 * rate / block; i++)
            {
                if (i % 97 == 50) s.Send(SynthCommand.Bpm(90 + 5 * rng.Next(31)));
                s.Render(buf, 2, i * block / (double)rate, rate);
                ClockSnapshot snap = s.ReadSnapshot();
                Assert.GreaterOrEqual(snap.Beat, lastBeat);
                Assert.Less(snap.Beat - lastBeat, 0.06); // no jump: one block at 240 BPM is 0.043 beats
                lastBeat = snap.Beat;
                while (s.TryReadOnset(out OnsetEvent e))
                {
                    Assert.AreEqual(expect++, e.Beat);
                    if (e.Beat > 1) Assert.That(e.Sample - lastSample, Is.InRange(rate / 4 - 1, rate * 2 / 3 + 1));
                    lastSample = e.Sample;
                }
            }
            Assert.Greater(expect, 90);
        }

        [Test]
        public void RenderingDoesNotAllocate()
        {
            var s = Synth(48000, 240);
            var buf = new float[1024];
            for (int i = 0; i < 200; i++) s.Render(buf, 2, i, 48000);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4000; i++) s.Render(buf, 2, i, 48000);
            // The runtime itself may allocate a few bytes once; anything per block would be thousands.
            Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 512);
        }

        [Test]
        public void SampleRateSwitchKeepsTheBeat()
        {
            var s = Synth(48000, 120);
            var buf = new float[1024];
            for (int i = 0; i < 300; i++) s.Render(buf, 2, i, 48000);
            double before = s.ReadSnapshot().Beat;
            s.Render(buf, 2, 300, 44100);
            Assert.AreEqual(before + 512 / 48000.0 * 2, s.ReadSnapshot().Beat, 1e-6);
        }

        [Test]
        public void GameClockSurvivesAudioLossWithoutGoingBackwards()
        {
            const int rate = 48000, block = 512;
            var s = Synth(rate, 120);
            var clock = new GameClock(0, 120);
            var buf = new float[block * 2];
            double host = 0, dsp = 0, last = 0, start = 0;
            for (int f = 0; f < 60 * 30; f++)
            {
                host += 1 / 60.0;
                bool audio = host < 8 || host > 14;            // six-second interruption
                while (audio && dsp + block / (double)rate <= host) { s.Render(buf, 2, dsp, rate); dsp += block / (double)rate; }
                if (host > 13.9 && dsp < host - 1) dsp = host;  // the device comes back with a new time base
                clock.Tick(host, dsp, s.ReadSnapshot());
                if (clock.SeekRequested) { s.Send(SynthCommand.SeekTo(clock.Beat, clock.SeekSerial)); clock.SeekSent(); }
                Assert.GreaterOrEqual(clock.Beat, last);
                Assert.Less(clock.Beat - last, 0.25);
                last = clock.Beat;
            }
            Assert.AreEqual(start + 60, last, 0.2); // 30 s at 120 BPM
            Assert.IsTrue(clock.FollowingAudio);
        }

        [Test]
        public void RingTurnIsExactOnLongRuns()
        {
            Assert.AreEqual(0, RingMath.Turn(255255L * 1000, 17), 1e-12);
            Assert.AreEqual(0.5 / 3, RingMath.Turn(3e9 + 0.5, 3), 1e-9);
        }
    }
}

namespace Overwound.Tests
{
    public class SynthOutputTests
    {
        [Test]
        public void LaterRingsHaveIncreasingSmallSpeakerPresence([Values] DrumKit kit)
        {
            const int rate = 48000, window = rate / 20;
            var balance = Balance.Default();
            double previous = -18;
            for (int i = 4; i < 8; i++)
            {
                int prime = balance.rings[i].prime;
                var synth = new PolyrhythmSynth(rate, 120, prime - 1);
                synth.Send(SynthCommand.Kit(kit));
                synth.Send(SynthCommand.Mix(0, 0));
                synth.Send(SynthCommand.SetRing(i, prime, true, 0));
                var mono = new float[rate];
                synth.Render(mono, 1, 0, rate);
                // Same two 200 Hz high-pass stages and strongest 50 ms as AudioRender.
                double k = Math.Exp(-2 * Math.PI * 200 / rate);
                double x1 = 0, y1 = 0, z1 = 0, y2 = 0, sum = 0, best = 0;
                var energy = new double[window];
                for (int n = 0; n < mono.Length; n++)
                {
                    y1 = k * (y1 + mono[n] - x1); x1 = mono[n];
                    y2 = k * (y2 + y1 - z1); z1 = y1;
                    sum += y2 * y2 - energy[n % window];
                    energy[n % window] = y2 * y2;
                    best = Math.Max(best, sum);
                }
                double db = 10 * Math.Log10(best / window);
                Assert.Greater(db, previous, $"{kit} {balance.rings[i].voice}");
                previous = db;
            }
        }

        [Test]
        public void EveryKitAndGhostsStayFiniteLoudEnoughAndBelowFullScale([Values] Overwound.Core.DrumKit kit)
        {
            var b = Overwound.Core.Balance.Default(); var s = new Overwound.Core.PolyrhythmSynth(24000, 240, 1);
            for (int i = 0; i < 8; i++) s.Send(Overwound.Core.SynthCommand.SetRing(i, b.rings[i].prime, true, b.rings[i].EchoMask(b.rings[i].EchoCapacity)));
            s.Send(Overwound.Core.SynthCommand.Kit(kit)); s.Send(Overwound.Core.SynthCommand.Wear(.4)); s.Send(Overwound.Core.SynthCommand.Volume(1));
            var reels = new System.Collections.Generic.List<Overwound.Core.GhostReel>();
            for (int i = 0; i < 3; i++) reels.Add(new Overwound.Core.GhostReel { Bpm = 100 + 20 * i, Health = .6, Primes = new[] { 3, 5, 7 }, Echoes = new[] { 2, 1, 0 }, Seed = 7 });
            s.SetGhosts(Overwound.Core.GhostTape.Render(reels, b, kit));
            var data = new float[2048]; float peak = 0; double sum = 0; int n = 0;
            for (int k = 0; k < 24000 * 8 / 1024; k++)
            {
                System.Array.Clear(data, 0, data.Length); s.Render(data, 2, k * 1024 / 24000.0, 24000);
                foreach (float x in data) { Assert.IsFalse(float.IsNaN(x) || float.IsInfinity(x)); peak = System.Math.Max(peak, System.Math.Abs(x)); sum += x * x; n++; }
            }
            double rms = 20 * System.Math.Log10(System.Math.Sqrt(sum / n));
            TestContext.WriteLine($"{kit}: peak {peak:F3}, rms {rms:F1} dB");
            Assert.Less(peak, .99f); Assert.That(rms, Is.InRange(-34, -9));
        }

        [Test]
        public void EveryTapSoundAnswersInTheSameBlock([Values] Overwound.Core.TapSound sound)
        {
            var s = new Overwound.Core.PolyrhythmSynth(48000, 90, 1); s.Send(Overwound.Core.SynthCommand.Mix(0, 0)); var data = new float[512];
            for (int k = 0; k < 40; k++) { System.Array.Clear(data, 0, 512); s.Render(data, 2, k * 256 / 48000.0, 48000); }
            s.Send(Overwound.Core.SynthCommand.Tap(sound, 20)); System.Array.Clear(data, 0, 512); s.Render(data, 2, 1, 48000);
            float peak = 0; foreach (float x in data) peak = System.Math.Max(peak, System.Math.Abs(x)); Assert.Greater(peak, .3f); Assert.Less(peak, .99f);
        }
    }
}

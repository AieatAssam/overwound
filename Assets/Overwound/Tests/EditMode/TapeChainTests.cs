using System;
using Overwound.Core;
using NUnit.Framework;

namespace Overwound.Tests
{
    public class TapeChainTests
    {
        const int Rate = 48000;
        const double Latency = TapeChain.CentreDelaySeconds;

        static TapeChain Chain(float wear, double rate = Rate)
        {
            var c = new TapeChain(rate);
            c.SetWear(wear);
            c.Configure(rate); // starts at that wear instead of gliding to it
            return c;
        }

        /// <summary>
        /// What the chain does to a signal, without its hiss: two identical chains, one fed silence, subtracted.
        /// Valid while the signal stays below the compressor's knee.
        /// </summary>
        static float[] WithoutHiss(TapeChain a, TapeChain b, int samples, Func<int, float> input, Action<int, TapeChain> each = null, bool room = false)
        {
            var y = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                each?.Invoke(i, a); each?.Invoke(i, b);
                float x = input(i);
                a.Process(room ? 0 : x, room ? x : 0, 0, out float signal, out _);
                b.Process(0, 0, 0, out float hiss, out _);
                y[i] = signal - hiss;
            }
            return y;
        }

        static float[] WithoutHiss(float wear, double seconds, Func<int, float> input, Action<int, TapeChain> each = null, bool room = false) =>
            WithoutHiss(Chain(wear), Chain(wear), (int)(seconds * Rate), input, each, room);

        static Func<int, float> Tone(double hz, double level = 0.05) => i => (float)(level * Math.Sin(2 * Math.PI * hz * i / Rate));

        // Hits this close together leave no room for a dropout.
        static void NoDropouts(int i, TapeChain c) { if (i % 480 == 0) c.Duck(); }

        static double Rms(float[] y, int from, int to)
        {
            double sum = 0;
            for (int i = from; i < to; i++) sum += (double)y[i] * y[i];
            return Math.Sqrt(sum / (to - from));
        }

        static double Db(double ratio) => 20 * Math.Log10(ratio);

        [Test]
        public void NothingIsAllocatedAfterConstruction()
        {
            var c = new TapeChain(Rate);
            float sum = 0;
            long allocated = 0;
            for (int pass = 0; pass < 2; pass++) // the first pass lets the runtime compile everything
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < Rate; i++)
                {
                    if (i % 1000 == 0) { c.SetWear(i / (float)Rate); c.Duck(); }
                    if (i == Rate / 2) c.Configure(96000);
                    c.Process(0.5f, 0.5f, 0.5f, out float l, out float r);
                    sum += l + r + c.LevelRms + c.PeakHold + c.WowPhase;
                }
                c.Configure(Rate);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before; // before any assert, which allocates
            }
            Assert.AreEqual(0, allocated);
            Assert.IsFalse(float.IsNaN(sum));
        }

        [TestCase(0f), TestCase(0.85f)]
        public void HotOrBrokenInputStaysBounded(float wear)
        {
            var c = Chain(wear);
            var random = new Random(1);
            for (int i = 0; i < 4 * Rate; i++)
            {
                float x = (float)(random.NextDouble() * 20 - 10);
                if (i % 5000 == 0) x = float.NaN;
                if (i % 7000 == 0) x = float.PositiveInfinity;
                if (i % 9000 == 0) x = float.MinValue;
                c.Process(x, x, x, out float l, out float r);
                Assert.IsTrue(Math.Abs(l) <= 0.98f && Math.Abs(r) <= 0.98f, $"sample {i}: {l}, {r}");
            }
            float tail = 0;
            for (int i = 0; i < 4 * Rate; i++)
            {
                c.Process(0, 0, 0, out float l, out _);
                if (i > 3 * Rate) tail = Math.Max(tail, Math.Abs(l));
            }
            Assert.Less(tail, 0.02f, "only hiss is left three seconds later");
        }

        /// <summary>The delay a 1 kHz tone went through, in seconds, from its phase.</summary>
        static double[] DelayOf(float[] y, double hz)
        {
            const int Window = Rate / 500; // two whole periods, applied twice
            int n = y.Length / Window;
            var delay = new double[n];
            double unwrapped = 0, last = 0;
            for (int k = 0; k < n - 1; k++)
            {
                double re = 0, im = 0;
                for (int i = 0; i < 2 * Window; i++)
                {
                    double weight = Window - Math.Abs(i - Window + 0.5), a = 2 * Math.PI * hz * (k * Window + i) / Rate;
                    re += weight * y[k * Window + i] * Math.Sin(a); im -= weight * y[k * Window + i] * Math.Cos(a);
                }
                double phase = Math.Atan2(im, re), step = phase - last;
                step -= 2 * Math.PI * Math.Round(step / (2 * Math.PI));
                unwrapped += step; last = phase;
                delay[k] = unwrapped / (2 * Math.PI * hz);
            }
            Array.Resize(ref delay, n - 1);
            return delay;
        }

        [Test]
        public void WowAndFlutterReachTheirDepthsAndNoMore()
        {
            double[] all = DelayOf(WithoutHiss(TapeChain.MaxWear, 14, Tone(1000), NoDropouts), 1000);
            const double rate = 500;
            int skip = (int)(0.1 * rate), n = (int)(12 * rate), period = (int)Math.Round(rate / 6.2);

            // Flutter: a fit at 6.2 Hz. Wow: what a moving average over one flutter period leaves.
            double mean = 0, re = 0, im = 0;
            for (int i = 0; i < n; i++) mean += all[skip + i] / n;
            double wowMin = 1, wowMax = -1, bend = 0;
            for (int i = 0; i < n; i++)
            {
                double wow = 0;
                for (int j = 0; j < period; j++) wow += all[skip + i + j] / period;
                wowMin = Math.Min(wowMin, wow); wowMax = Math.Max(wowMax, wow);
                double rest = all[skip + i + period / 2] - wow, a = 2 * Math.PI * 6.2 * i / rate, w = 1 - Math.Cos(2 * Math.PI * i / n);
                re += 2 * w * rest * Math.Cos(a) / n; im += 2 * w * rest * Math.Sin(a) / n;
                bend = Math.Max(bend, Math.Abs(all[skip + i + 1] - all[skip + i]) * rate);
            }
            double wowDepth = (wowMax - wowMin) / 2, flutterDepth = Math.Sqrt(re * re + im * im);
            TestContext.WriteLine($"wow {wowDepth * 1000:F2} ms, flutter {flutterDepth * 1000:F2} ms, pitch {bend * 100:F2}%");
            Assert.AreEqual(0.0043, wowDepth, 0.0002);
            Assert.AreEqual(0.0011, flutterDepth, 0.0001);
            // The slope of the delay is the pitch error: 1.2 x 2 pi 0.55 x 4.3 ms + 2 pi 6.2 x 1.1 ms.
            Assert.That(bend, Is.InRange(0.045, 0.062));
        }

        [TestCase(0f, 0.00001), TestCase(0.2f, 0.0003), TestCase(0.425f, 0.0012)]
        public void LightWearBarelyMovesThePitch(float wear, double most)
        {
            double[] delay = DelayOf(WithoutHiss(wear, 5, Tone(1000), NoDropouts), 1000);
            double min = 1, max = -1;
            for (int i = 50; i < delay.Length; i++) { min = Math.Min(min, delay[i]); max = Math.Max(max, delay[i]); }
            Assert.Less((max - min) / 2, most);
        }

        [Test]
        public void EverythingComesOutAfterTheCentreDelay()
        {
            for (int bus = 0; bus < 2; bus++)
            {
                var a = Chain(0); var b = Chain(0);
                int first = -1;
                for (int i = 0; i < Rate && first < 0; i++)
                {
                    float x = i >= Rate / 2 ? 0.1f : 0;
                    a.Process(bus == 0 ? x : 0, 0, bus == 1 ? x : 0, out float with, out _);
                    b.Process(0, 0, 0, out float without, out _);
                    if (Math.Abs(with - without) > 1e-4) first = i - Rate / 2;
                }
                Assert.AreEqual(Latency * Rate, first, 3, bus == 0 ? "tape" : "ghosts");
            }
        }

        [TestCase(0f), TestCase(0.425f), TestCase(0.85f)]
        public void HighFrequencyLossFollowsTheFilter(float wear)
        {
            double cutoff = 18000 * Math.Pow(2200.0 / 18000, wear / 0.85), q = 0.707 + 0.18 * wear;
            double reference = Loudness(200) / Response(200, cutoff, q);
            foreach (double ratio in new[] { 0.5, 1, 2 })
            {
                double hz = cutoff * ratio;
                if (hz > 20000) continue;
                double got = Db(Loudness(hz) / reference), want = Db(Response(hz, cutoff, q));
                TestContext.WriteLine($"w {wear}, {hz:F0} Hz: {got:F2} dB, filter alone {want:F2} dB");
                Assert.AreEqual(want, got, 1.5, $"{hz:F0} Hz");
            }

            double Loudness(double hz) => Rms(WithoutHiss(wear, 2.2, Tone(hz), NoDropouts), Rate / 5, (int)(2.2 * Rate));
        }

        /// <summary>Magnitude of the RBJ low-pass, straight from the cookbook.</summary>
        static double Response(double hz, double cutoff, double q)
        {
            double w0 = 2 * Math.PI * cutoff / Rate, alpha = Math.Sin(w0) / (2 * q), w = 2 * Math.PI * hz / Rate;
            double b = (1 - Math.Cos(w0)) / 2, a0 = 1 + alpha, a1 = -2 * Math.Cos(w0), a2 = 1 - alpha;
            double top = b * (2 + 2 * Math.Cos(w));
            double re = a0 + a1 * Math.Cos(w) + a2 * Math.Cos(2 * w), im = a1 * Math.Sin(w) + a2 * Math.Sin(2 * w);
            return top / Math.Sqrt(re * re + im * im);
        }

        [Test]
        public void HissHasItsLevelAtEveryRateAndIsWide(
            [Values(0f, 0.4f, 0.85f)] float wear, [Values(44100, 48000, 96000)] int rate)
        {
            var c = Chain(wear, rate);
            double ll = 0, rr = 0, lr = 0;
            int n = 2 * rate;
            for (int i = -rate / 20; i < n; i++)
            {
                c.Process(0, 0, 0, out float l, out float r);
                if (i < 0) continue;
                ll += (double)l * l; rr += (double)r * r; lr += (double)l * r;
            }
            // Kellet's pink noise, scaled by its usual 0.11, is 0.0697 RMS after the band-pass.
            double want = Db(0.0697 * (0.004 + 0.045 * Math.Pow(wear, 1.4)));
            TestContext.WriteLine($"w {wear} at {rate}: {Db(Math.Sqrt(ll / n)):F1} dBFS, wanted {want:F1}");
            Assert.AreEqual(want, Db(Math.Sqrt(ll / n)), 1.5);
            Assert.AreEqual(want, Db(Math.Sqrt(rr / n)), 1.5);
            Assert.Less(Math.Abs(lr) / Math.Sqrt(ll * rr), 0.05);
        }

        [Test]
        public void SweepingTheWearDoesNotClick()
        {
            // A click is a corner in a smooth wave, so it stands out in the second difference.
            double steady = Math.Max(Corner(WithoutHiss(0f, 2, Tone(500), NoDropouts)), Corner(WithoutHiss(0.85f, 2, Tone(500), NoDropouts)));
            double swept = Corner(WithoutHiss(0f, 4, Tone(500), (i, c) =>
            {
                NoDropouts(i, c);
                if (i % 9600 == 0) c.SetWear(i / 9600 % 2 == 0 ? 0.85f : 0f);
            }));
            TestContext.WriteLine($"steady {steady:E2}, swept {swept:E2}");
            Assert.Less(swept, 1.15 * steady);
        }

        [Test]
        public void DropoutsDoNotClick() =>
            Assert.Less(Corner(WithoutHiss(0.85f, 20, Tone(500))), 1.1 * Corner(WithoutHiss(0.85f, 20, Tone(500), NoDropouts)));

        static double Corner(float[] y)
        {
            double most = 0;
            for (int i = Rate / 10; i < y.Length; i++) most = Math.Max(most, Math.Abs((double)y[i] - 2.0 * y[i - 1] + y[i - 2]));
            return most;
        }

        [Test]
        public void ConfigureStartsCleanAtEachRate()
        {
            var used = Chain(0.5f);
            foreach (int rate in new[] { 44100, 48000, 44100 })
            {
                for (int i = 0; i < Rate / 3; i++)
                {
                    if (i % 5000 == 0) used.Duck();
                    used.Process(Tone(300, 0.9)(i), 0.9f, 0.9f, out _, out _);
                }
                used.Configure(rate);
                Assert.AreEqual(0, used.LevelRms);
                var fresh = Chain(0.5f, rate);
                float last = 0;
                for (int i = 0; i < rate / 2; i++)
                {
                    float x = Tone(300, 0.5)(i);
                    used.Process(x, x, x, out float l, out float r);
                    fresh.Process(x, x, x, out float fl, out float fr);
                    Assert.IsTrue(l == fl && r == fr, $"{rate}, sample {i}: something survived");
                    Assert.Less(Math.Abs(l - last), 0.1f, "no jump");
                    last = l;
                }
            }
        }

        [Test]
        public void SoundThatIsAlreadyPlayingFadesInAfterConfigure()
        {
            var c = Chain(0);
            c.Configure(Rate);
            float last = 0, step = 0;
            for (int i = 0; i < 0.06 * Rate; i++)
            {
                c.Process((float)(0.1 * Math.Cos(2 * Math.PI * 300 * i / Rate)), 0, 0, out float l, out _);
                step = Math.Max(step, Math.Abs(l - last)); last = l;
            }
            Assert.Less(step, 0.006f); // the tone itself moves by 0.004
        }

        [Test]
        public void RoomDecaysSmoothlyInAboutNineTenthsOfASecond()
        {
            // One soft broadband burst, then silence.
            var random = new Random(2);
            float[] y = WithoutHiss(0, 3, i => i >= 4800 && i < 5040 ? (float)(random.NextDouble() - 0.5) * 0.5f : 0, null, true);
            var left = new double[y.Length + 1];
            for (int i = y.Length - 1; i >= 0; i--) left[i] = left[i + 1] + (double)y[i] * y[i];
            int At(double db) { int i = 0; while (left[i] > left[0] * Math.Pow(10, db / 10)) i++; return i; }
            double t60 = 2.0 * (At(-40) - At(-10)) / Rate;
            TestContext.WriteLine($"T60 {t60:F2} s");
            Assert.That(t60, Is.InRange(0.65, 1.05));
            Assert.Less(Rms(y, 2 * Rate, 3 * Rate), 1e-6);
        }

        [Test]
        public void DropoutsComeOnlyWithHeavyWear([Values(0.2f, 0.6f, 0.85f)] float wear)
        {
            const int Block = Rate / 500; // two periods of the tone
            float[] y = WithoutHiss(wear, 40, Tone(1000));
            double normal = Rms(y, Rate / 10, y.Length), lowest = normal;
            int count = 0, run = 0, shortest = int.MaxValue, longest = 0;
            for (int at = Rate / 10; at + Block <= y.Length; at += Block)
            {
                double level = Rms(y, at, at + Block);
                lowest = Math.Min(lowest, level);
                if (level < 0.7 * normal) run++;
                else if (run > 0) { count++; shortest = Math.Min(shortest, run); longest = Math.Max(longest, run); run = 0; }
            }
            TestContext.WriteLine($"w {wear}: {count} dropouts, deepest {Db(lowest / normal):F1} dB, {shortest * 2} to {longest * 2} ms below -3 dB");
            if (wear <= 0.6f) { Assert.AreEqual(0, count); return; }
            Assert.That(count, Is.InRange(5, 26)); // 14 expected
            Assert.AreEqual(-26, Db(lowest / normal), 2);
            Assert.That(shortest * 2, Is.GreaterThanOrEqualTo(14)); // a raised cosine spends about 60% of its length there
            Assert.That(longest * 2, Is.LessThanOrEqualTo(56));
        }

        [Test]
        public void DropoutsKeepClearOfHits()
        {
            const int Gap = 9600;
            float[] y = WithoutHiss(0.85f, 40, Tone(1000), (i, c) => { if (i % Gap == 0) c.Duck(); });
            double normal = Rms(y, Rate / 10, y.Length), lowest = normal, between = normal;
            int late = (int)(Latency * Rate);
            for (int hit = Gap; hit + Gap <= y.Length; hit += Gap)
            {
                for (int at = 0; at < 960; at += 96) lowest = Math.Min(lowest, Rms(y, hit + late + at, hit + late + at + 96));
                for (int at = 2400; at < Gap; at += 96) between = Math.Min(between, Rms(y, hit + at, hit + at + 96));
            }
            Assert.Greater(lowest, 0.95 * normal);
            Assert.Less(between, 0.5 * normal, "there were dropouts to avoid");
        }

        [Test]
        public void DuckLowersTheHissByFourDecibelsWhenTheHitArrives()
        {
            var c = Chain(0.5f);
            const int Gap = 12000;
            double before = 0, during = 0, after = 0;
            for (int i = 0; i < 60 * Gap; i++)
            {
                int t = i % Gap;
                if (t == 0) c.Duck();
                c.Process(0, 0, 0, out float l, out _);
                if (i < Gap) continue;
                double e = (double)l * l;
                if (t < 940) before += e / 940;
                else if (t >= 1176 && t < 1368) during += e / 192; // 24.5 to 28.5 ms
                else if (t >= 7200) after += e / 4800;
            }
            Assert.AreEqual(-4, 10 * Math.Log10(during / before), 0.7);
            Assert.AreEqual(0, 10 * Math.Log10(after / before), 0.3);
        }

        [Test]
        public void CompressorAndMeterReadASteadyTone()
        {
            var c = Chain(0);
            double peak = 0, sum = 0;
            for (int i = 0; i < 2 * Rate; i++)
            {
                c.Process(Tone(1000, 0.5)(i), 0, 0, out float l, out _);
                if (i >= Rate) { peak = Math.Max(peak, Math.Abs(l)); sum += (double)l * l; }
            }
            // -6 dBFS is 8 dB over the threshold: 4.8 dB of reduction, then the limiter takes a little.
            double want = 0.98 * Math.Tanh(0.5 * Math.Pow(10, -4.8 / 20) / 0.98);
            Assert.AreEqual(Db(want), Db(peak), 0.5);
            Assert.AreEqual(Db(Math.Sqrt(sum / Rate)), Db(c.LevelRms), 0.2);
            Assert.AreEqual(peak, c.PeakHold, 0.02 * peak);
            for (int i = 0; i < 0.32 * Rate; i++) c.Process(0, 0, 0, out _, out _);
            Assert.Less(c.LevelRms, 0.2 * peak, "the needle falls back");
            Assert.AreEqual(peak, c.PeakHold, 0.02 * peak, "the peak stays");
        }

        [Test]
        public void EveryVoiceIsAudibleInEveryKit([Values] DrumKit kit, [Values] VoiceKind kind, [Values] bool echo)
        {
            var v = new PercussionVoice(); v.Trigger(kind, echo, 1, Rate, 7, kit); double peak = 0;
            for (int i = 0; i < Rate / 2; i++) peak = Math.Max(peak, Math.Abs(v.Next()));
            Assert.That(Db(peak), Is.InRange(echo ? -26.0 : -20.0, 6.1), $"{kit} {kind}"); // the rings play at half this gain, so under full scale going into the tape
        }
    }
}

using System; using System.IO; using System.Linq; using Overwound.Core;


/// <summary>Renders the sound engine to WAV and prints level, click and mono-compatibility figures. No Unity needed.</summary>
static class AudioRender
{
    public static void Run(string dir)
    {
        const int Rate = 48000; Directory.CreateDirectory(dir);
        int[] primes = { 3, 5, 7, 11, 13, 17, 19, 23 }, e1 = { 1, 4, 4, 3, 8, 12, 12, 15 }, e2 = { 2, 2, 2, 7, 4, 6, 6, 7 };

        float[] Render(double seconds, double bpm, double wear, int rings, bool echoes, DrumKit kit, int only = -1, double hiss = 1)
        {
            var s = new PolyrhythmSynth(Rate, bpm, 1); s.Send(SynthCommand.Kit(kit)); s.Send(SynthCommand.Wear(wear)); s.Send(SynthCommand.Mix(hiss, 0));
            for (int i = 0; i < 8; i++) s.Send(SynthCommand.SetRing(i, primes[i], only >= 0 ? i == only : i < rings, echoes ? e1[i] : 0, echoes ? e2[i] : 0));
            var o = new float[(int)(seconds * Rate) * 2]; var block = new float[512 * 2];
            for (int n = 0; n < o.Length; n += block.Length) { Array.Clear(block); s.Render(block, 2, n / 2 / (double)Rate, Rate); Array.Copy(block, 0, o, n, Math.Min(block.Length, o.Length - n)); }
            return o;
        }
        static double Db(double x) => 20 * Math.Log10(Math.Max(x, 1e-9));
        void Report(string name, float[] d)
        {
            double peak = 0, l2 = 0, r2 = 0, m2 = 0, jump = 0, dc = 0; bool bad = false; float last = 0;
            for (int i = 0; i < d.Length; i += 2) { double l = d[i], r = d[i + 1], m = (l + r) / 2; bad |= !double.IsFinite(l + r); peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r))); l2 += l * l; r2 += r * r; m2 += m * m; dc += m; jump = Math.Max(jump, Math.Abs(l - last)); last = d[i]; }
            int n = d.Length / 2; double stereo = Math.Sqrt((l2 + r2) / 2 / n);
            Console.WriteLine($"{name,-22} peak {Db(peak),6:0.0}  rms {Db(stereo),6:0.0}  mono {Db(Math.Sqrt(m2 / n)) - Db(stereo),6:0.0} dB  L-R balance {Db(Math.Sqrt(l2 / n)) - Db(Math.Sqrt(r2 / n)),5:0.0}  hit {Hit(d),6:0.0}  dc {dc / n:0.0000}  step {jump:0.00}{(bad ? "  NaN!" : "")}");
        }
        // Loudness as a tablet speaker gives it: everything under 200 Hz mostly gone, then the strongest 50 ms.
        static double Hit(float[] d)
        {
            double k = Math.Exp(-2 * Math.PI * 200 / Rate), y1 = 0, y2 = 0, x1 = 0, z1 = 0, sum = 0, best = 0; int w = Rate / 20; var q = new double[w];
            for (int i = 0; i < d.Length / 2; i++) { double x = (d[i * 2] + d[i * 2 + 1]) / 2; y1 = k * (y1 + x - x1); x1 = x; y2 = k * (y2 + y1 - z1); z1 = y1; double e = y2 * y2; sum += e - q[i % w]; q[i % w] = e; best = Math.Max(best, sum); }
            return Db(Math.Sqrt(best / w));
        }
        void Wav(string name, float[] d)
        {
            using var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".wav"))); int bytes = d.Length * 2;
            w.Write("RIFF"u8.ToArray()); w.Write(36 + bytes); w.Write("WAVEfmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8.ToArray()); w.Write(bytes);
            foreach (float f in d) w.Write((short)Math.Clamp(f * 32767, -32768, 32767));
        }
        foreach (DrumKit k in Enum.GetValues<DrumKit>()) { for (int v = 0; v < 8; v++) Report($"{k} voice {primes[v]}", Render(v < 5 ? 8 : 9, v < 5 ? 120 : 200, 0, 8, false, k, v, 0)); }
        Wav("analog-pulse", Render(10, 120, 0, 8, true, DrumKit.Studio, 5, 0));
        Wav("eight-rings", Render(24, 120, 0, 8, true, DrumKit.Studio));
        foreach (var (n, w) in new[] { ("fresh", 0.0), ("worn", .5), ("ruined", .85) }) { var d = Render(20, 120, w, 6, true, DrumKit.Studio); Report("six rings " + n, d); Wav("six-rings-" + n, d); }
        var first = Render(12, 90, 0, 2, false, DrumKit.Studio); Report("first minute", first); Wav("first-minute", first);
        // Someone tapping along: five in time, one miss, two more, then the chord. Alone, then over the rings.
        foreach (bool alone in new[] { true, false })
        {
            var s = new PolyrhythmSynth(Rate, 90, 1); if (alone) s.Send(SynthCommand.Mix(0, 0)); else for (int i = 0; i < 3; i++) s.Send(SynthCommand.SetRing(i, primes[i], true, 0, 0));
            var d = new float[14 * Rate * 2]; var block = new float[512]; int at = 0; (double, TapSound, int)[] taps = { (2, TapSound.Good, 0), (3.35, TapSound.Good, 1), (4.02, TapSound.Good, 2), (5.35, TapSound.Good, 3), (6.02, TapSound.Good, 4), (6.9, TapSound.Miss, 0), (8.7, TapSound.Good, 0), (9.4, TapSound.Good, 1), (10.7, TapSound.Sync, 2) };
            for (int n = 0; n < d.Length; n += 512) { if (at < taps.Length && n / 2 >= taps[at].Item1 * Rate) { s.Send(SynthCommand.Tap(taps[at].Item2, taps[at].Item3)); at++; } Array.Clear(block); s.Render(block, 2, n / 2 / (double)Rate, Rate); Array.Copy(block, 0, d, n, Math.Min(512, d.Length - n)); }
            Wav(alone ? "taps-alone" : "taps-with-rings", d); if (!alone) { Report("taps with rings", d); continue; }
            Report("tap good", d[(int)(1.9 * Rate * 2)..(int)(3.2 * Rate * 2)]); Report("tap good high", d[(int)(5.9 * Rate * 2)..(int)(6.8 * Rate * 2)]); Report("tap miss", d[(int)(6.8 * Rate * 2)..(int)(8.6 * Rate * 2)]); Report("tap sync", d[(int)(10.6 * Rate * 2)..]);
        }
        Report("eight rings 240", Render(12, 240, 0, 8, true, DrumKit.Studio)); Report("hiss only ruined", Render(6, 120, .85, 0, false, DrumKit.Studio));
    }
}

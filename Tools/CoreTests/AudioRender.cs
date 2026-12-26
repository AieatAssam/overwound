using System; using System.IO; using System.Linq; using Elapsong.Core;


/// <summary>Renders the sound engine to WAV and prints level, click and mono-compatibility figures. No Unity needed.</summary>
static class AudioRender
{
    public static void Run(string dir)
    {
        const int Rate = 48000; Directory.CreateDirectory(dir);
        int[] primes = { 3, 5, 7, 11, 13, 17, 19, 23 }, e1 = { 1, 4, 4, 3, 8, 12, 0, 0 }, e2 = { 2, 2, 2, 7, 4, 6, 0, 0 };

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
            Console.WriteLine($"{name,-22} peak {Db(peak),6:0.0}  rms {Db(stereo),6:0.0}  mono {Db(Math.Sqrt(m2 / n)) - Db(stereo),6:0.0} dB  L-R balance {Db(Math.Sqrt(l2 / n)) - Db(Math.Sqrt(r2 / n)),5:0.0}  dc {dc / n:0.0000}  step {jump:0.00}{(bad ? "  NaN!" : "")}");
        }
        void Wav(string name, float[] d)
        {
            using var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".wav"))); int bytes = d.Length * 2;
            w.Write("RIFF"u8.ToArray()); w.Write(36 + bytes); w.Write("WAVEfmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8.ToArray()); w.Write(bytes);
            foreach (float f in d) w.Write((short)Math.Clamp(f * 32767, -32768, 32767));
        }
        foreach (DrumKit k in Enum.GetValues<DrumKit>()) { for (int v = 0; v < 8; v++) Report($"{k} voice {primes[v]}", Render(v < 5 ? 8 : 9, v < 5 ? 120 : 200, 0, 8, false, k, v, 0)); }
        foreach (var (n, w) in new[] { ("fresh", 0.0), ("worn", .5), ("ruined", .85) }) { var d = Render(20, 120, w, 6, true, DrumKit.Studio); Report("six rings " + n, d); Wav("six-rings-" + n, d); }
        var first = Render(12, 90, 0, 2, false, DrumKit.Studio); Report("first minute", first); Wav("first-minute", first);
        Report("eight rings 240", Render(12, 240, 0, 8, true, DrumKit.Studio)); Report("hiss only ruined", Render(6, 120, .85, 0, false, DrumKit.Studio));
    }
}

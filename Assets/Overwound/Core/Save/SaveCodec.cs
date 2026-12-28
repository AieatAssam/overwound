using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Overwound.Core
{
    public struct SaveStamp
    {
        public long UtcMs, MaxUtcMs;
        public double Monotonic;
    }

    public sealed class Settings
    {
        public double Volume = 0.8, HissLevel = 1, ReelLevel = 0.7;
        public bool Haptics = true, SoloAudio, KeepAwake = true, ReduceFlashes, LeftHanded, HighFrameRate;
        public double LatencyOffsetMs;
    }

    public sealed class SaveFile
    {
        public GameState State;
        public Settings Settings = new Settings();
        public SaveStamp Stamp;
        public long Sequence;
    }

    public enum LoadStatus { Ok, Migrated, Corrupt, Newer }

    /// <summary>Versioned JSON. Fields are mapped by hand, so nothing depends on reflection surviving IL2CPP stripping.</summary>
    public static class SaveCodec
    {
        public const int SchemaVersion = 2;

        // ---- writing ----
        public static string Encode(SaveFile f)
        {
            GameState s = f.State;
            var rings = new JArray();
            foreach (RingState r in s.Rings) rings.Add(new JObject { ["level"] = r.Level, ["echoes"] = r.Echoes, ["muted"] = r.Muted });
            var reels = new JArray();
            foreach (GhostReel g in s.Reels)
                reels.Add(new JObject
                {
                    ["number"] = g.Number, ["bpm"] = D(g.Bpm), ["health"] = D(g.Health), ["pulses"] = D(g.Pulses), ["speed"] = D(g.Speed), ["best"] = g.BestEvent,
                    ["muted"] = g.Muted, ["primes"] = new JArray(g.Primes), ["echoes"] = new JArray(g.Echoes), ["seed"] = g.Seed,
                });
            var body = new JObject
            {
                ["clock"] = new JObject { ["utcMs"] = f.Stamp.UtcMs, ["maxUtcMs"] = f.Stamp.MaxUtcMs, ["mono"] = D(f.Stamp.Monotonic) },
                ["run"] = new JObject
                {
                    ["beat"] = D(s.Beat), ["lastPaidBeat"] = s.LastPaidBeat, ["pulses"] = D(s.Pulses), ["runPulses"] = D(s.RunPulses),
                    ["runSeconds"] = D(s.RunSeconds), ["autoBudget"] = D(s.AutoBudget), ["wearBeats"] = D(s.WearBeats), ["bpmSteps"] = s.BpmSteps, ["preservation"] = s.Preservation,
                    ["resonance"] = D(s.Resonance), ["best"] = s.RunBestEvent, ["rings"] = rings,
                },
                ["meta"] = new JObject
                {
                    ["currency"] = Doubles(s.Currency), ["tierCount"] = new JArray(s.TierCount), ["reelCount"] = s.GhostReelCount, ["reels"] = reels,
                    ["lifetimeAcetate"] = D(s.LifetimeAcetate), ["autoBuyMask"] = s.AutoBuyMask, ["legacyBuyers"] = s.LegacyBuyers,
                    ["acetateSinceDub"] = D(s.AcetateSinceDub), ["sealsSinceSignal"] = D(s.SealsSinceSignal),
                    ["lifetimePulses"] = D(s.LifetimePulses), ["lifetimeBeats"] = s.LifetimeBeats, ["playSeconds"] = D(s.PlaySeconds),
                    ["best"] = s.BestEvent, ["events"] = new JArray(s.EventCounts), ["firstTap"] = s.FirstTapUsed, ["unlocks"] = s.Unlocks,
                    ["owned"] = new JArray(Sorted(s.Owned)), ["faceplate"] = s.Faceplate, ["kit"] = s.Kit, ["theme"] = s.Theme,
                },
                ["settings"] = new JObject
                {
                    ["volume"] = D(f.Settings.Volume), ["hiss"] = D(f.Settings.HissLevel), ["reels"] = D(f.Settings.ReelLevel), ["haptics"] = f.Settings.Haptics,
                    ["solo"] = f.Settings.SoloAudio, ["keepAwake"] = f.Settings.KeepAwake, ["reduceFlashes"] = f.Settings.ReduceFlashes,
                    ["leftHanded"] = f.Settings.LeftHanded, ["highFrameRate"] = f.Settings.HighFrameRate, ["latencyMs"] = D(f.Settings.LatencyOffsetMs),
                },
            };
            string text = body.ToString(Formatting.None);
            return new JObject { ["schemaVersion"] = SchemaVersion, ["seq"] = f.Sequence, ["hash"] = Hash(text), ["data"] = body }.ToString(Formatting.None);
        }

        // ---- reading ----
        public static LoadStatus Decode(string json, int ringCount, out SaveFile file)
        {
            file = null;
            try
            {
                JObject root;
                using (var reader = new JsonTextReader(new System.IO.StringReader(json)) { DateParseHandling = DateParseHandling.None })
                    root = JObject.Load(reader);
                int version = (int)root["schemaVersion"];
                if (version > SchemaVersion) return LoadStatus.Newer;
                bool migrated = version < SchemaVersion;
                var data = (JObject)root["data"];
                if (!migrated && (string)root["hash"] != Hash(data.ToString(Formatting.None))) return LoadStatus.Corrupt;
                if (version < 1) return LoadStatus.Corrupt;
                if (version == 1) MigrateV1(data);

                var s = new GameState(ringCount);
                var run = (JObject)data["run"];
                s.Beat = N(run["beat"], GameState.StartBeat); s.LastPaidBeat = (long)run["lastPaidBeat"];
                s.Pulses = N(run["pulses"]); s.RunPulses = N(run["runPulses"]); s.RunSeconds = N(run["runSeconds"]);
                s.AutoBudget = Math.Max(0, Math.Min(s.Pulses, N(run["autoBudget"])));
                s.WearBeats = N(run["wearBeats"]); s.BpmSteps = (int)run["bpmSteps"]; s.Preservation = (int)run["preservation"];
                s.Resonance = N(run["resonance"]); s.RunBestEvent = (int)run["best"];
                var rings = (JArray)run["rings"];
                var specs = Balance.Default().rings;
                for (int i = 0; i < Math.Min(rings.Count, ringCount); i++)
                {
                    s.Rings[i].Level = Math.Max(0, (int)rings[i]["level"]);
                    s.Rings[i].Echoes = Math.Max(0, Math.Min(specs[i].EchoCapacity, (int)rings[i]["echoes"]));
                    s.Rings[i].Muted = (bool)rings[i]["muted"];
                }
                if (s.Rings[0].Level < 1) s.Rings[0].Level = 1;

                var meta = (JObject)data["meta"];
                Fill((JArray)meta["currency"], s.Currency, t => N(t));
                Fill((JArray)meta["tierCount"], s.TierCount, t => (int)t);
                Fill((JArray)meta["events"], s.EventCounts, t => (long)t);
                s.GhostReelCount = (int)meta["reelCount"];
                s.AcetateSinceDub = N(meta["acetateSinceDub"]); s.SealsSinceSignal = N(meta["sealsSinceSignal"]);
                s.AutoBuyMask = (int?)meta["autoBuyMask"] ?? 0;
                s.LifetimeAcetate = N(meta["lifetimeAcetate"]);
                // Keep buyer switches earned under the previous Acetate thresholds.
                double a = s.LifetimeAcetate;
                s.LegacyBuyers = (int?)meta["legacyBuyers"] ?? (a >= 16 ? 8 : a >= 8 ? 6 : a >= 3 ? 4 : a >= 1 ? 2 : 0);
                s.LifetimePulses = N(meta["lifetimePulses"]); s.LifetimeBeats = (long)meta["lifetimeBeats"]; s.PlaySeconds = N(meta["playSeconds"]);
                s.BestEvent = (int)meta["best"]; s.FirstTapUsed = (bool)meta["firstTap"]; s.Unlocks = (int)meta["unlocks"];
                foreach (JToken t in (JArray)meta["owned"]) s.Owned.Add((string)t);
                s.Faceplate = (string)meta["faceplate"]; s.Kit = (string)meta["kit"]; s.Theme = (string)meta["theme"];
                foreach (JToken t in (JArray)meta["reels"])
                    s.Reels.Add(new GhostReel
                    {
                        Number = (int)t["number"], Bpm = N(t["bpm"], 90), Health = N(t["health"], 1), Pulses = N(t["pulses"]), Speed = N(t["speed"]), BestEvent = (int)t["best"],
                        Muted = (bool)t["muted"], Primes = Ints((JArray)t["primes"]), Echoes = Ints((JArray)t["echoes"]), Seed = (uint)t["seed"],
                    });

                var clock = (JObject)data["clock"];
                var set = (JObject)data["settings"];
                file = new SaveFile
                {
                    State = s,
                    Sequence = (long)root["seq"],
                    Stamp = new SaveStamp { UtcMs = (long)clock["utcMs"], MaxUtcMs = (long)clock["maxUtcMs"], Monotonic = N(clock["mono"]) },
                    Settings = new Settings
                    {
                        Volume = N(set["volume"], 0.8), HissLevel = N(set["hiss"], 1), ReelLevel = N(set["reels"], 0.7), Haptics = (bool)set["haptics"],
                        SoloAudio = (bool)set["solo"], KeepAwake = (bool)set["keepAwake"], ReduceFlashes = (bool)set["reduceFlashes"],
                        LeftHanded = (bool)set["leftHanded"], HighFrameRate = (bool)set["highFrameRate"], LatencyOffsetMs = N(set["latencyMs"]),
                    },
                };
                return migrated ? LoadStatus.Migrated : LoadStatus.Ok;
            }
            catch (Exception e) when (e is JsonException || e is NullReferenceException || e is ArgumentException || e is FormatException
                                      || e is InvalidCastException || e is OverflowException)
            {
                file = null;
                return LoadStatus.Corrupt;
            }
        }

        /// <summary>Version 1 (development builds) had no reel levels, mute state or frame-rate setting.</summary>
        static void MigrateV1(JObject data)
        {
            foreach (JToken r in (JArray)data["run"]["rings"]) if (r["muted"] == null) r["muted"] = false;
            var set = (JObject)data["settings"];
            if (set["reels"] == null) set["reels"] = "0.7";
            if (set["highFrameRate"] == null) set["highFrameRate"] = false;
        }

        // Doubles travel as round-trip strings: exact, and independent of any JSON library's number formatting.
        static string D(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        static double N(JToken t, double fallback = 0)
        {
            if (t == null) return fallback;
            double v = double.Parse(t.Type == JTokenType.String ? (string)t : t.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture);
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new FormatException("non-finite number in save");
            return v;
        }
        static JArray Doubles(double[] a) { var j = new JArray(); foreach (double v in a) j.Add(D(v)); return j; }
        static int[] Ints(JArray a) { var r = new int[a.Count]; for (int i = 0; i < r.Length; i++) r[i] = (int)a[i]; return r; }
        static void Fill<T>(JArray a, T[] into, Func<JToken, T> read) { for (int i = 0; i < Math.Min(a.Count, into.Length); i++) into[i] = read(a[i]); }
        static List<string> Sorted(HashSet<string> set) { var l = new List<string>(set); l.Sort(StringComparer.Ordinal); return l; }

        static string Hash(string text)
        {
            using (SHA256 sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)), 0, 12);
        }
    }

    /// <summary>Decides how much time really passed while the game was away.</summary>
    public static class AwayTime
    {
        /// <summary>
        /// The monotonic clock is trusted when both clocks agree, which means the device did not reboot and nobody moved the date.
        /// Otherwise only time beyond the latest date ever seen counts, so moving the clock forward merely borrows from the future.
        /// </summary>
        public static double Seconds(in SaveStamp saved, long utcNowMs, double monotonicNow)
        {
            double mono = monotonicNow - saved.Monotonic;
            double utc = (utcNowMs - saved.UtcMs) / 1000.0;
            if (mono >= 0 && Math.Abs(utc - mono) < 5) return mono;
            return Math.Max(0, (utcNowMs - saved.MaxUtcMs) / 1000.0);
        }
    }
}

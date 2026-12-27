using System;

namespace Overwound.Core
{
    public struct BeatResult
    {
        public long Beat;
        public int PrimeMask, EchoMask;
        /// <summary>Number of distinct rings that hit.</summary>
        public int Count;
        public double Payout;
        /// <summary>Two rings whose prime notches fell exactly one beat apart, or -1.</summary>
        public int NearA, NearB;
        public int Mask => PrimeMask | EchoMask;
    }

    public struct Upcoming { public long Beat; public int Count; public int Mask; public bool Any => Count > 0; }

    /// <summary>All the rules. Every payout is a function of the state and a beat number, so the result never depends on frame rate or audio.</summary>
    public sealed class Economy
    {
        public readonly Balance B;
        public readonly GameState S;
        int _lastPrimeMask;

        // temporary boosts, not saved
        public int StreakLevel { get; private set; }
        public long StreakUntilBeat { get; private set; }
        /// <summary>Taps in time since the last miss or pause.</summary>
        public int TapRun { get; private set; }
        long _lastTap = -1;
        long _syncTarget = -1, _syncBefore = -1, _syncSpent = -1;

        public Economy(Balance balance, GameState state) { B = balance; S = state; }

        // ---- derived values ----
        public double Bpm => B.startBpm + B.bpmPerStep * S.BpmSteps;
        public double WearRate => B.wearPerBeat * Math.Pow(B.preservationFactor, S.Preservation);
        public double Health => HealthAt(S.WearBeats);
        public double HealthAt(double wearBeats) => Math.Max(B.healthFloor, Math.Exp(-WearRate * wearBeats));
        public double ResonanceBonus => ResonanceAt(S.Resonance);
        double ResonanceAt(double charge) => 1 + Math.Min(B.resonanceCap, B.resonancePerCharge * charge);
        public double StreakBonus => StreakLevel == 0 ? 1 : StreakLevel == 1 ? B.streak1 : B.streak2;

        public double PrestigeMultiplier => Collected(S.Currency[0], S.GhostReelCount, 1, 0);

        /// <summary>Income multiplier of a collection: oxide and reels add up, every later currency multiplies. Tiers below <paramref name="from"/> count as spent, tier from - 1 gains <paramref name="extra"/>.</summary>
        double Collected(double oxide, double reels, int from, double extra)
        {
            double g = 1 + B.tiers[0].bonusPerUnit * oxide + B.ghostReelBonus * reels;
            for (int i = 1; i < 5; i++) g *= 1 + B.tiers[i].bonusPerUnit * (i > from ? S.Currency[i] : i == from ? S.Currency[i] + extra : from > 1 ? 0 : S.Currency[i]);
            return g;
        }

        /// <summary>The multiplier right after a prestige done now.</summary>
        public double MultiplierAfter(int t)
        {
            double r = TierReward(t);
            return t == 0 ? Collected(S.Currency[0] + r, S.GhostReelCount + 1, 1, 0) : Collected(0, t == 1 ? S.GhostReelCount : 0, t, r);
        }

        /// <summary>How much of what the tier counts is needed for one more than <paramref name="reward"/>.</summary>
        public double NeededForMore(int t, double reward) => B.tiers[t].gate * Math.Pow(reward + 1, 1 / B.tiers[t].exponent);

        public double RingYield(int i) => RingYield(i, S.Rings[i].Level);
        public double RingYield(int i, int level) => level <= 0 ? 0 : B.rings[i].baseYield * level * Math.Pow(2, level / B.milestoneEvery);

        public double EventMultiplier(int k) => B.eventMultiplier[Math.Min(k, B.eventMultiplier.Length - 1)];

        // ---- beats ----
        public void Hits(long beat, out int primes, out int echoes)
        {
            primes = echoes = 0;
            for (int i = 0; i < S.Rings.Length; i++)
            {
                RingState r = S.Rings[i];
                if (r.Level <= 0) continue;
                RingSpec spec = B.rings[i];
                int phase = (int)(beat % spec.prime);
                if (phase == 0) primes |= 1 << i;
                else if ((r.Echoes >= 1 && phase == spec.echo1Beat) || (r.Echoes >= 2 && phase == spec.echo2Beat)) echoes |= 1 << i;
            }
        }

        double BasePayout(int primes, int echoes, out int count)
        {
            double sum = 0; count = 0;
            for (int i = 0; i < S.Rings.Length; i++)
            {
                int bit = 1 << i;
                if ((primes & bit) != 0) { sum += RingYield(i); count++; }
                else if ((echoes & bit) != 0) { sum += RingYield(i) * B.echoYield; count++; }
            }
            return count == 0 ? 0 : sum * EventMultiplier(count);
        }

        double NextResonance(int primes, out int nearA, out int nearB)
        {
            nearA = nearB = -1;
            double charge = S.Resonance * B.resonanceKeep;
            for (int i = 0; i < S.Rings.Length; i++)
            {
                if ((primes & (1 << i)) == 0) continue;
                for (int j = 0; j < S.Rings.Length; j++)
                    if (j != i && (_lastPrimeMask & (1 << j)) != 0) { charge++; nearA = j; nearB = i; }
            }
            return charge;
        }

        /// <summary>Plays one beat: wear, resonance, payout and statistics.</summary>
        public BeatResult PlayBeat(long beat)
        {
            Hits(beat, out int primes, out int echoes);
            double pay = BasePayout(primes, echoes, out int k);

            S.Resonance = NextResonance(primes, out int nearA, out int nearB);
            _lastPrimeMask = primes;

            if (StreakLevel > 0 && beat > StreakUntilBeat) { StreakLevel = 0; TapRun = 0; }

            if (pay > 0) pay *= Health * PrestigeMultiplier * GhostPush * ResonanceBonus * StreakBonus;
            S.WearBeats += 1;
            Earn(pay);

            S.LastPaidBeat = beat;
            S.LifetimeBeats++;
            if (k > 0) S.EventCounts[Math.Min(k, S.EventCounts.Length - 1)]++;
            if (k > S.BestEvent) S.BestEvent = k;
            if (k > S.RunBestEvent) S.RunBestEvent = k;
            return new BeatResult { Beat = beat, PrimeMask = primes, EchoMask = echoes, Count = k, Payout = pay, NearA = nearA, NearB = nearB };
        }

        void Earn(double amount)
        {
            if (!(amount > 0) || double.IsInfinity(amount)) return;
            S.Pulses += amount; S.RunPulses += amount; S.LifetimePulses += amount;
        }

        // ---- expectation ----
        /// <summary>Exact long-run income per beat at full health and no temporary boosts. The primes are coprime, so ring hits are independent.</summary>
        public double MeanPerBeat() => MeanPerBeat(-1);
        /// <summary>The part of it that one ring brings in, with its share of the meetings it takes part in. The parts add up to the whole.</summary>
        double MeanPerBeat(int only)
        {
            int n = S.Rings.Length;
            Span<double> p = stackalloc double[n];
            p.Clear(); // Locked rings must have zero probability even on an uncleared stack.
            Span<double> value = stackalloc double[n]; // probability-weighted yield
            Span<double> dist = stackalloc double[n + 1];
            for (int i = 0; i < n; i++)
            {
                int e = S.Rings[i].Echoes; double prime = B.rings[i].prime;
                if (S.Rings[i].Level <= 0) continue;
                p[i] = (1 + e) / prime;
                value[i] = RingYield(i) * (1 + e * B.echoYield) / prime;
            }
            double total = 0;
            for (int i = 0; i < n; i++)
            {
                if (p[i] == 0 || (only >= 0 && i != only)) continue;
                dist.Clear(); dist[0] = 1; // distribution of how many OTHER rings hit
                for (int j = 0; j < n; j++)
                {
                    if (j == i || p[j] == 0) continue;
                    for (int c = n; c >= 1; c--) dist[c] = dist[c] * (1 - p[j]) + dist[c - 1] * p[j];
                    dist[0] *= 1 - p[j];
                }
                double m = 0;
                for (int c = 0; c < n; c++) m += dist[c] * EventMultiplier(c + 1);
                total += value[i] * m;
            }
            return total;
        }

        /// <summary>Displayed income: averaged, including the current health.</summary>
        public double PulsesPerSecond { get { double own = OwnPerSecond; return own * PushAt(own); } }
        public double RingPerSecond(int i) => PerSecond(MeanPerBeat(i)) * GhostPush;
        double PerSecond(double perBeat) => perBeat * Health * PrestigeMultiplier * Bpm / 60.0;
        /// <summary>What the run makes without the ghosts, which is what they compare themselves with.</summary>
        double OwnPerSecond => PerSecond(MeanPerBeat());

        /// <summary>The newest reels play along and pull a slower run up towards their own speed. Each fades to ×1 as the run catches up with it.</summary>
        public double GhostPush => S.Reels.Count == 0 ? 1 : PushAt(OwnPerSecond);
        double PushAt(double own) { double m = 1; for (int i = Math.Max(0, S.Reels.Count - B.ghostsPlaying); i < S.Reels.Count; i++) m *= Push(S.Reels[i], own); return m; }
        double Push(GhostReel r, double own) => own > 0 && r.Speed > own ? Math.Pow(r.Speed / own, B.ghostPull) : 1;
        public double PushOf(GhostReel r) => Push(r, OwnPerSecond);
        /// <summary>The nth newest reel, if it is one of those that play.</summary>
        public GhostReel Playing(int n) => n < B.ghostsPlaying && n < S.Reels.Count ? S.Reels[S.Reels.Count - 1 - n] : null;

        /// <summary>How much the whole income a second would rise with these purchases, the meetings with other rings included.</summary>
        public double GainPerSecond(int ring, int levels, int echoes)
        {
            RingState r = S.Rings[ring]; int l = r.Level, e = r.Echoes; double now = PulsesPerSecond;
            S.Rings[ring].Level = l + levels; S.Rings[ring].Echoes = e + echoes;
            double then = PulsesPerSecond; S.Rings[ring].Level = l; S.Rings[ring].Echoes = e; return then - now;
        }
        public double BpmGainPerSecond { get { double own = OwnPerSecond, then = own * (1 + B.bpmPerStep / Bpm); return then * PushAt(then) - own * PushAt(own); } }

        /// <summary>Mean beats between events of at least k rings.</summary>
        public double MeanBeatsBetween(int k)
        {
            int n = S.Rings.Length;
            Span<double> dist = stackalloc double[n + 1];
            dist.Clear(); dist[0] = 1;
            for (int j = 0; j < n; j++)
            {
                if (S.Rings[j].Level <= 0) continue;
                double p = (1.0 + S.Rings[j].Echoes) / B.rings[j].prime;
                for (int c = n; c >= 1; c--) dist[c] = dist[c] * (1 - p) + dist[c - 1] * p;
                dist[0] *= 1 - p;
            }
            double at = 0;
            for (int c = k; c <= n; c++) at += dist[c];
            return at <= 0 ? double.PositiveInfinity : 1 / at;
        }

        /// <summary>The smallest event that still deserves the full treatment with the current rings, never below a Triad (or a Duet with two rings).</summary>
        public int BigEvent()
        {
            int owned = 0;
            foreach (RingState r in S.Rings) if (r.Owned) owned++;
            if (owned < 3) return 2;
            for (int k = 3; k < owned; k++) if (MeanBeatsBetween(k) >= B.bigEventMinMeanBeats) return k;
            return owned;
        }

        /// <summary>Next beat after <paramref name="beat"/> where at least k rings meet, within the horizon.</summary>
        public Upcoming NextEvent(long beat, int k, int horizon)
        {
            for (long b = beat + 1; b <= beat + horizon; b++)
            {
                Hits(b, out int p, out int e);
                int mask = p | e, c = 0;
                for (int m = mask; m != 0; m &= m - 1) c++;
                if (c >= k) return new Upcoming { Beat = b, Count = c, Mask = mask };
            }
            return default;
        }

        // ---- offline ----
        /// <summary>Income for a stretch of beats with no taps, resonance or purchases. Integrates the wear curve exactly.</summary>
        public double SettleBeats(double beats)
        {
            if (!(beats > 0)) return 0;
            double rate = WearRate, from = S.WearBeats, floorAt = -Math.Log(B.healthFloor) / rate;
            double decaying = Math.Max(0, Math.Min(beats, floorAt - from));
            double integral = decaying > 0 ? (Math.Exp(-rate * from) - Math.Exp(-rate * (from + decaying))) / rate : 0;
            integral += (beats - decaying) * B.healthFloor;
            double earned = MeanPerBeat() * PrestigeMultiplier * GhostPush * integral;
            S.WearBeats += beats;
            S.Resonance = 0;
            S.LifetimeBeats += (long)beats;
            S.Beat += beats;
            S.LastPaidBeat = (long)Math.Floor(S.Beat);
            _lastPrimeMask = 0;
            Earn(earned);
            return earned;
        }

        // ---- purchases ----
        public double LevelCost(int i) => S.Rings[i].Owned ? LevelCost(i, S.Rings[i].Level) : B.rings[i].unlockCost;
        public double LevelCost(int i, int level) => B.rings[i].baseCost * Math.Pow(B.rings[i].growth, level - 1);

        /// <summary>Cost of the next n levels, and how many of them are affordable when n is int.MaxValue.</summary>
        public double BulkCost(int i, int n, out int levels)
        {
            levels = 0;
            if (!S.Rings[i].Owned) { levels = 1; return B.rings[i].unlockCost; }
            double total = 0;
            for (int l = S.Rings[i].Level; levels < n && levels < 500; l++)
            {
                double c = LevelCost(i, l);
                if (n == int.MaxValue && total + c > S.Pulses) break;
                total += c; levels++;
            }
            if (levels == 0) { levels = 1; total = LevelCost(i); }
            return total;
        }

        public bool RingVisible(int i) => S.Rings[i].Owned || (S.TierCount[2] >= B.rings[i].vaultGate && (i == 0 || S.Rings[i - 1].Owned));
        public double EchoCost(int i) => S.Rings[i].Echoes == 0 ? B.rings[i].echo1Cost : B.rings[i].echo2Cost;
        public double BpmCost => B.bpmCost * Math.Pow(B.bpmGrowth, S.BpmSteps);
        public double PreservationCost => B.preservationCost * Math.Pow(B.preservationGrowth, S.Preservation);

        bool Spend(double cost)
        {
            if (S.Pulses < cost) return false;
            S.Pulses -= cost;
            return true;
        }

        public bool BuyLevels(int i, int n)
        {
            if (!RingVisible(i)) return false;
            double cost = BulkCost(i, n, out int levels);
            if (!Spend(cost)) return false;
            S.Rings[i].Level += levels;
            return true;
        }

        public bool BuyEcho(int i)
        {
            if (!S.Rings[i].Owned || S.Rings[i].Echoes >= 2 || !Spend(EchoCost(i))) return false;
            S.Rings[i].Echoes++;
            return true;
        }

        public bool BuyBpm()
        {
            if (S.BpmSteps >= B.maxBpmSteps || !Spend(BpmCost)) return false;
            S.BpmSteps++;
            return true;
        }

        public bool BuyPreservation()
        {
            if (S.Preservation >= B.maxPreservation || !Spend(PreservationCost)) return false;
            S.Preservation++;
            return true;
        }

        // ---- playing along ----
        /// <summary>A tap on the nudge key. <paramref name="beat"/> is the audible beat at touch-down. Returns true when it was in time.</summary>
        public bool Tap(double beat) => Tap(beat, out _) == TapGrade.Good;

        public enum TapGrade { Ignored, Good, Miss }

        /// <summary>A mistimed tap ends the streak and costs <paramref name="lost"/>. The first tap ever in time is free of that, so learning costs nothing.</summary>
        public TapGrade Tap(double beat, out double lost)
        {
            lost = 0;
            long near = (long)Math.Round(beat);
            if (near < 1 || near == _lastTap) return TapGrade.Ignored;
            if (!InTime(beat))
            {
                StreakLevel = 0; TapRun = 0;
                if (S.FirstTapUsed) { lost = Math.Min(MeanPerBeat() * Health * PrestigeMultiplier * GhostPush * B.missBeats, S.Pulses * B.missShare); S.Pulses -= lost; }
                return TapGrade.Miss;
            }
            _lastTap = near; TapRun++;
            if (!S.FirstTapUsed) { S.FirstTapUsed = true; StreakLevel = 2; }
            else StreakLevel = Math.Min(2, StreakLevel + 1);
            StreakUntilBeat = near + B.streakBeats;
            return TapGrade.Good;
        }

        bool InTime(double beat)
        {
            long near = (long)Math.Round(beat); if (near < 1) return false;
            Hits(near, out int p, out int e);
            return (p | e) != 0 && Math.Abs(beat - near) <= Math.Min(B.tapWindowSeconds * Bpm / 60.0, B.tapWindowBeats);
        }

        /// <summary>How far a tap was from the nearest beat with a lamp, in beats: below 0 early, above 0 late, 0 when none is within a beat.</summary>
        public double Offset(double beat)
        {
            double best = double.PositiveInfinity;
            for (long b = Math.Max(1, (long)Math.Floor(beat) - 1); b <= (long)Math.Floor(beat) + 2; b++)
            {
                Hits(b, out int p, out int e); double d = beat - b;
                if ((p | e) != 0 && Math.Abs(d) <= 1 && Math.Abs(d) < Math.Abs(best)) best = d;
            }
            return double.IsInfinity(best) ? 0 : best;
        }

        public enum SyncResult { None, Hit, Miss }

        /// <summary>One attempt per announced event. A miss spends the attempt.</summary>
        public SyncResult TrySync(double beat, in Upcoming next, in BeatResult last, out double bonus)
        {
            bonus = 0;
            double window = B.syncWindowSeconds * Bpm / 60.0;
            bool late = last.Count >= 2 && beat - last.Beat <= window && (last.Beat == _syncTarget || last.Beat == _syncBefore);
            long target = late ? last.Beat : next.Any ? next.Beat : -1;
            if (target < 0 || target == _syncSpent) return SyncResult.None;
            if ((long)Math.Round(beat) != target && InTime(beat)) return SyncResult.None; // keeping time on the way there does not spend it
            _syncSpent = target;
            if (Math.Abs(beat - target) > window) return SyncResult.Miss;
            int k; double pay;
            if (late) pay = last.Payout;
            else
            {
                Hits(target, out int p, out int e);
                pay = BasePayout(p, e, out k) * Health * PrestigeMultiplier * GhostPush * ResonanceAt(NextResonance(p, out _, out _)) * StreakBonus;
            }
            bonus = pay * B.syncBonus;
            Earn(bonus);
            return SyncResult.Hit;
        }

        /// <summary>Marks the event currently being counted down, which is the only one that accepts a sync.</summary>
        public void Announce(in Upcoming next) { if (next.Any && next.Beat != _syncTarget) { _syncBefore = _syncTarget; _syncTarget = next.Beat; } }

        // ---- prestige ----
        public double TierCounter(int t)
        {
            switch (t)
            {
                case 0: return S.RunPulses;
                case 1: return S.Currency[0];
                case 2: return S.Currency[1];
                case 3: return S.AcetateSinceDub;
                default: return S.SealsSinceSignal;
            }
        }

        public double TierReward(int t)
        {
            double c = TierCounter(t), gate = B.tiers[t].gate;
            return c < gate ? 0 : Math.Floor(Math.Pow(c / gate, B.tiers[t].exponent) + 1e-9);
        }

        public double BounceDelay => B.bounceMinSeconds / (S.TierCount[4] > 0 ? 4 : S.TierCount[3] > 0 ? 2 : 1);
        public bool TierReady(int t) => TierVisible(t) && TierReward(t) >= 1 && (t > 0 || S.RunSeconds >= BounceDelay);
        public bool TierVisible(int t) => t == 0 || S.TierCount[t - 1] > 0;

        /// <summary>Performs a prestige. Tier 0 also returns the reel it stamped.</summary>
        public bool Prestige(int t, out GhostReel reel)
        {
            reel = null;
            if (!TierReady(t)) return false;
            double reward = TierReward(t);
            if (t == 0) { reel = StampReel(); S.GhostReelCount++; S.Reels.Add(reel); }
            S.Currency[t] += reward;
            S.TierCount[t]++;
            if (t == 1) S.AcetateSinceDub += reward;
            if (t == 2) S.SealsSinceSignal += reward;
            for (int i = 0; i < t; i++) S.Currency[i] = 0;
            if (t >= 2) S.GhostReelCount = 0; // the reels survive the trade for Acetate
            if (t == 3) S.AcetateSinceDub = 0;
            if (t == 4) { S.SealsSinceSignal = 0; S.AcetateSinceDub = 0; }
            S.ResetRun(S.TierCount[1] > 0 ? 1 : 0);
            if (S.TierCount[3] > 0) S.Rings[1].Level = 1;
            if (S.TierCount[4] > 0) { S.Rings[2].Level = 1; S.Preservation = Math.Min(3, B.maxPreservation); }
            _syncSpent = _syncTarget = _syncBefore = -1;
            StreakLevel = 0; TapRun = 0; _lastTap = -1;
            _lastPrimeMask = 0;
            return true;
        }

        GhostReel StampReel()
        {
            int n = 0;
            foreach (RingState r in S.Rings) if (r.Owned) n++;
            var reel = new GhostReel
            {
                Number = S.TierCount[0] + 1, Bpm = Bpm, Health = Health, Speed = PulsesPerSecond, Pulses = S.RunPulses, BestEvent = S.RunBestEvent,
                Primes = new int[n], Echoes = new int[n], Seed = unchecked((uint)S.LastPaidBeat * 2654435761u) | 1u,
            };
            for (int i = 0, j = 0; i < S.Rings.Length; i++)
                if (S.Rings[i].Owned) { reel.Primes[j] = B.rings[i].prime; reel.Echoes[j++] = S.Rings[i].Echoes; }
            return reel;
        }

        // ---- milestones ----
        /// <summary>Applies milestone unlocks and returns the ones that are new.</summary>
        public UnlockFlag UpdateUnlocks()
        {
            int before = S.Unlocks, now = before;
            bool ring2 = S.Rings[1].Owned, ring3 = S.Rings[2].Owned;
            if (S.LifetimePulses >= 2) now |= (int)UnlockFlag.OfferRing2;
            if (ring2) now |= (int)(UnlockFlag.BuyRing1 | UnlockFlag.Waterfall);
            if (S.LifetimePulses >= 250) now |= (int)UnlockFlag.Tabs;
            if (Health <= 0.90 || S.LifetimePulses >= 1000) now |= (int)(UnlockFlag.TapeTab | UnlockFlag.Meter | UnlockFlag.Tabs);
            if (ring3 && S.RunPulses >= B.tiers[0].gate * 0.02) now |= (int)UnlockFlag.ReelTab;
            if (S.TierCount[0] > 0) now |= (int)(UnlockFlag.Workshop | UnlockFlag.ReelTab);
            S.Unlocks = now;
            return (UnlockFlag)(now & ~before);
        }
    }
}

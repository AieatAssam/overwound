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

        public Economy(Balance balance, GameState state)
        {
            B = balance; S = state;
            // Older saves tracked presses and resettable counters, not lifetime Acetate.
            // Infer a lower bound without adding overlapping reset periods together.
            if (S.LifetimeAcetate == 0 && S.TierCount[1] > 0)
                S.LifetimeAcetate = Math.Max(S.TierCount[1], Math.Max(
                    S.TierCount[2] * 8.0 + S.Currency[1],
                    S.TierCount[3] * 32.0 + S.AcetateSinceDub));
            ApplyPermanentUpgrades();
        }

        // Applies to old saves before offline settlement, and survives trading Acetate.
        void ApplyPermanentUpgrades()
        {
            int startingSteps = S.TierCount[2] > 0 ? 6 : S.TierCount[1] > 0 ? 3 : 0;
            S.BpmSteps = Math.Max(S.BpmSteps, Math.Min(startingSteps, B.maxBpmSteps));
            S.Preservation = Math.Max(S.Preservation, PermanentPreservation);
            for (int i = 2; i < S.Rings.Length && i - 2 < S.Currency[3]; i++)
                S.Rings[i].Echoes = Math.Max(1, S.Rings[i].Echoes);
            if (S.TierCount[1] == 0) return;
            for (int i = 0; i < Math.Min(2, S.Rings.Length); i++)
                S.Rings[i].Echoes = B.rings[i].EchoCapacity;
        }

        public int PermanentPreservation => S.TierCount[4] > 0 ? B.maxPreservation
            : (int)Math.Min(S.Currency[2], Math.Min(6, B.maxPreservation));

        const int ExtendedAway = 2, DoubleAlignments = 4, FreshTape = 8, FullStudio = 16;
        public double AwayHours => S.Currency[4] >= ExtendedAway ? 2 * B.offlineCapHoursExtended
            : S.TierCount[2] > 0 ? B.offlineCapHoursExtended : B.offlineCapHours;
        public bool WearFree => S.Currency[4] >= FreshTape;

        // Targets are holdings, not counts of reset actions. One reset can cross several.
        public (string name, double target) NextUpgrade(int t)
        {
            double held = S.Currency[t];
            if (S.TierCount[t] == 0)
            {
                switch (t)
                {
                    case 0: return ("Ghost reels and Workshop", 1);
                    case 1: return ("Two auto-buyers and 105 BPM starts", 1);
                    case 2: return ("Tape Bell and four more auto-buyers", 1);
                    case 3: return ("Low Reed and permanent motor upgrades", 1);
                    case 4: return ("Keep purchased echoes and max Preservation", 1);
                }
            }
            if (t <= 1)
            {
                var item = Catalog.Next(S, t);
                if (item != null) return (item.Name, item.Needs);
            }
            if (t == 2 && PermanentPreservation < Math.Min(6, B.maxPreservation))
                return ($"Permanent Preservation level {PermanentPreservation + 1}", held + 1);
            if (t == 3 && S.TierCount[4] == 0 && held < S.Rings.Length - 2)
                return ($"Permanent echo for {B.rings[2 + (int)held].voice}", held + 1);
            if (t == 4)
            {
                if (held < ExtendedAway) return ($"{2 * B.offlineCapHoursExtended:0} hours of away earnings", ExtendedAway);
                if (held < DoubleAlignments) return ("Double pay for alignments of 4+ rings", DoubleAlignments);
                if (held < FreshTape) return ("Tape stays at 100% health", FreshTape);
                if (held < FullStudio) return ($"Start every ring at level {B.milestoneEvery}", FullStudio);
            }
            return (null, 0);
        }

        public double EchoYield => B.echoYield;
        public double Backing(int i) => B.backingCap * S.Rings[i].Level / (B.backingHalfLevel + S.Rings[i].Level);

        // ---- derived values ----
        public double Bpm => B.startBpm + B.bpmPerStep * S.BpmSteps;
        public double WearRate => WearFree ? 0 : B.wearPerBeat * Math.Pow(B.preservationFactor, S.Preservation);
        public double Health => HealthAt(S.WearBeats);
        public double HealthAt(double wearBeats) => Math.Max(B.healthFloor, Math.Exp(-WearRate * wearBeats));
        public double ResonanceBonus => ResonanceAt(S.Resonance);
        double ResonanceAt(double charge) => 1 + Math.Min(B.resonanceCap, B.resonancePerCharge * charge);
        public double StreakBonus => StreakLevel == 0 ? 1 : StreakLevel == 1 ? B.streak1 : B.streak2;

        public double PrestigeMultiplier
        {
            get
            {
                double total = 1 + B.ghostReelBonus * S.GhostReelCount;
                for (int i = 0; i < S.Currency.Length; i++)
                    total += B.tiers[i].bonusPerUnit * S.Currency[i];
                return total;
            }
        }

        // Press and Vault convert whole batches. Cut and Broadcast draw on
        // independent earned totals, so neither can erase the other's progress.
        public double GainPerReward(int t) => B.tiers[t].bonusPerUnit
            - (t == 1 || t == 2 ? B.tiers[t].gate * B.tiers[t - 1].bonusPerUnit : 0);

        public double MultiplierAfter(int t) => PrestigeMultiplier
            + TierReward(t) * GainPerReward(t) + (t == 0 ? B.ghostReelBonus : 0);

        /// <summary>How much of what the tier counts is needed for one more than <paramref name="reward"/>.</summary>
        public double NeededForMore(int t, double reward) => B.tiers[t].gate * Math.Pow(reward + 1, 1 / B.tiers[t].exponent);

        public double RingYield(int i) => RingYield(i, S.Rings[i].Level);
        public double RingYield(int i, int level) => level <= 0 ? 0 : B.rings[i].baseYield * level * Math.Pow(2, level / B.milestoneEvery);

        public double EventMultiplier(int k) => B.eventMultiplier[Math.Min(k, B.eventMultiplier.Length - 1)]
            * (k >= 4 && S.Currency[4] >= DoubleAlignments ? 2 : 1);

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
                else if ((spec.EchoMask(r.Echoes) & (1 << phase)) != 0) echoes |= 1 << i;
            }
        }

        double BasePayout(int primes, int echoes, out int count)
        {
            // Each earlier voice earns a share of later voices on this beat.
            // Only raw hits feed the bonus, so backing never compounds with itself.
            double raw = 0, bonus = 0; count = 0;
            for (int i = S.Rings.Length - 1; i >= 0; i--)
            {
                int bit = 1 << i;
                if (((primes | echoes) & bit) == 0) continue;
                bonus += raw * Backing(i);
                raw += RingYield(i) * ((primes & bit) != 0 ? 1 : EchoYield);
                count++;
            }
            return (raw + bonus) * EventMultiplier(count);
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
            // Process later voices first, as in BasePayout. Each bin holds
            // probability and probability-weighted raw and credited income.
            Span<double> prob = stackalloc double[n + 1];
            Span<double> raw = stackalloc double[n + 1];
            Span<double> credit = stackalloc double[n + 1];
            prob.Clear(); raw.Clear(); credit.Clear(); prob[0] = 1;
            int active = 0;
            for (int i = n - 1; i >= 0; i--)
            {
                if (!S.Rings[i].Owned) continue;
                double prime = B.rings[i].prime;
                int echoes = S.Rings[i].Echoes;
                double hit = (1 + echoes) / prime, miss = 1 - hit;
                double value = RingYield(i) * (1 + echoes * EchoYield) / prime;
                double backing = Backing(i);
                for (int c = ++active; c >= 1; c--)
                {
                    double earned = prob[c - 1] * value;
                    double share = only < 0 || only == i ? earned + raw[c - 1] * hit * backing : 0;
                    credit[c] = credit[c] * miss + credit[c - 1] * hit + share;
                    raw[c] = raw[c] * miss + raw[c - 1] * hit + earned;
                    prob[c] = prob[c] * miss + prob[c - 1] * hit;
                }
                prob[0] *= miss;
            }
            double total = 0;
            for (int c = 1; c <= active; c++) total += credit[c] * EventMultiplier(c);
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
            double rate = WearRate, integral = beats;
            if (rate > 0)
            {
                double from = S.WearBeats, floorAt = -Math.Log(B.healthFloor) / rate;
                double decaying = Math.Max(0, Math.Min(beats, floorAt - from));
                integral = (Math.Exp(-rate * from) - Math.Exp(-rate * (from + decaying))) / rate
                    + (beats - decaying) * B.healthFloor;
            }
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

        public bool RingVisible(int i) => S.Rings[i].Owned || ((B.rings[i].unlockTier < 0 || S.TierCount[B.rings[i].unlockTier] > 0) && (i == 0 || S.Rings[i - 1].Owned));
        public double EchoCost(int i)
        {
            int owned = S.Rings[i].Echoes;
            RingSpec spec = B.rings[i];
            if (owned >= spec.EchoCapacity) return double.PositiveInfinity;
            return owned == 0 ? spec.echo1Cost : spec.echo2Cost * Math.Pow(B.extraEchoGrowth, owned - 1);
        }
        public double BpmCost => B.bpmCost * Math.Pow(B.bpmGrowth, S.BpmSteps);
        public double PreservationCost => B.preservationCost * Math.Pow(B.preservationGrowth, S.Preservation);

        bool Spend(double cost)
        {
            if (S.Pulses < cost) return false;
            S.Pulses -= cost;
            S.AutoBudget = Math.Min(S.AutoBudget, S.Pulses);
            return true;
        }

        public bool AutoUnlocked(int i) => i < S.LegacyBuyers || S.TierCount[B.autoBuyTier[i]] > 0;
        public bool AutoEnabled(int i) => AutoUnlocked(i) && (S.AutoBuyMask & (1 << i)) != 0;
        public void SetAutoBuy(int i, bool enabled)
        {
            if (enabled && AutoUnlocked(i)) S.AutoBuyMask |= 1 << i;
            else S.AutoBuyMask &= ~(1 << i);
            if (S.AutoBuyMask == 0) S.AutoBudget = 0;
        }

        // Only live beat payouts add allowance. At most one level per selected
        // voice per beat. Return newly opened rings so the session can start them.
        public int AutoBuy(double payout)
        {
            if (S.AutoBuyMask == 0) return 0;
            S.AutoBudget = Math.Min(S.Pulses, S.AutoBudget + payout * B.autoBuyShare);
            int opened = 0;
            for (int i = 0; i < S.Rings.Length; i++)
            {
                if (!AutoEnabled(i) || !RingVisible(i)) continue;
                double price = LevelCost(i);
                if (price > S.AutoBudget) continue;
                bool owned = S.Rings[i].Owned;
                double remaining = S.AutoBudget - price;
                if (!BuyLevels(i, 1)) continue;
                S.AutoBudget = remaining;
                if (!owned) opened |= 1 << i;
            }
            return opened;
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
            if (!S.Rings[i].Owned || S.Rings[i].Echoes >= B.rings[i].EchoCapacity || !Spend(EchoCost(i))) return false;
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
                if (S.FirstTapUsed) { lost = Math.Min(MeanPerBeat() * Health * PrestigeMultiplier * GhostPush * B.missBeats, S.Pulses * B.missShare); Spend(lost); }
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

        public double TierReward(int t) => RewardAt(t, TierCounter(t));

        double RewardAt(int t, double c)
        {
            double gate = B.tiers[t].gate;
            if (t > 0) return Math.Floor(c / gate);
            return c < gate ? 0 : Math.Floor(Math.Pow(c / gate, B.tiers[t].exponent) + 1e-9);
        }

        // Preview the same two transactions without spending or resetting anything.
        public double OxidePerMinute => 60 * TierReward(0) / Math.Max(1, S.RunSeconds);
        public double OxideAfterPress => S.Currency[0] % B.tiers[1].gate;
        public double OxideAfterBounce => S.Currency[0] + TierReward(0);
        public double AcetateAfterBounce => RewardAt(1, OxideAfterBounce);
        public double NextPressOxide => Math.Ceiling(NeededForMore(1, AcetateAfterBounce));
        public double PulsesToNextPress => Math.Max(0,
            NeededForMore(0, NextPressOxide - S.Currency[0] - 1) - S.RunPulses);
        public double SecondsToNextPress => Math.Max(BounceDelay - S.RunSeconds,
            PulsesToNextPress / PulsesPerSecond);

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
            if (t == 1) { S.AcetateSinceDub += reward; S.LifetimeAcetate += reward; }
            if (t == 2) S.SealsSinceSignal += reward;
            if (t == 1 || t == 2) S.Currency[t - 1] %= B.tiers[t].gate;
            if (t == 3) S.AcetateSinceDub %= B.tiers[t].gate;
            if (t == 4) S.SealsSinceSignal %= B.tiers[t].gate;
            S.ResetRun();
            ApplyPermanentUpgrades();
            if (S.Currency[4] >= FullStudio)
                foreach (var ring in S.Rings) ring.Level = B.milestoneEvery;
            else if (S.TierCount[4] > 0) S.Rings[1].Level = S.Rings[2].Level = 1;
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

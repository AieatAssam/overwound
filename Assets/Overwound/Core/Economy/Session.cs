using System;

namespace Overwound.Core
{
    public struct AwayReport { public double Seconds, Counted, Earned, HealthBefore, HealthAfter; public bool Any => Earned > 0; }

    /// <summary>One running game: clock, rules, sound commands and saving, with no engine types. The view listens to its events.</summary>
    public sealed class Session
    {
        public readonly Balance B; public readonly Economy Eco; public readonly PolyrhythmSynth Synth; public readonly SaveFile File;
        public GameState S => File.State;
        public Settings Settings => File.Settings;
        public readonly GameClock Clock;
        /// <summary>Seconds between a sample being rendered and the player hearing it.</summary>
        public double OutputLatency;
        /// <summary>The beat the player is hearing now. Pictures, pay and taps all use this one.</summary>
        public double Beat { get; private set; }
        public BeatResult Last { get; private set; }
        public Upcoming Next { get; private set; }
        public int Big { get; private set; } = 2;
        public AwayReport Away { get; private set; }

        public event Action<BeatResult> OnBeat;
        public event Action<UnlockFlag> OnUnlock;
        public event Action<CatalogItem> OnGrant;
        public event Action OnPurchase;
        public event Action<int, GhostReel> OnPrestige;
        public event Action OnReelsChanged;

        double _lastWear = -1; bool _woke;

        public Session(Balance b, SaveFile file, double sampleRate, long utcMs, double monotonic)
        {
            B = b; File = file; Eco = new Economy(b, S);
            if (file.Stamp.UtcMs > 0) SettleAway(utcMs, monotonic);
            Stamp(utcMs, monotonic);
            Beat = S.Beat;
            Clock = new GameClock(S.Beat + Lead, Eco.Bpm);
            Synth = new PolyrhythmSynth(sampleRate, Eco.Bpm, S.Beat + Lead);
            Eco.UpdateUnlocks(); Refresh(); SendAll();
        }

        double Lead => (OutputLatency + TapeChain.CentreDelaySeconds + Settings.LatencyOffsetMs / 1000) * Eco.Bpm / 60;

        void SettleAway(long utcMs, double monotonic)
        {
            double away = AwayTime.Seconds(File.Stamp, utcMs, monotonic);
            double cap = 3600 * Eco.AwayHours, counted = Math.Min(away, cap);
            if (counted < 1) return;
            double before = Eco.Health, earned = Eco.SettleBeats(counted * Eco.Bpm / 60);
            S.RunSeconds += counted;
            Away = new AwayReport { Seconds = away, Counted = counted, Earned = earned, HealthBefore = before, HealthAfter = Eco.Health };
        }

        public void ClearAway() => Away = default;

        public void Stamp(long utcMs, double monotonic) =>
            File.Stamp = new SaveStamp { UtcMs = utcMs, MaxUtcMs = Math.Max(utcMs, File.Stamp.MaxUtcMs), Monotonic = monotonic };

        /// <summary>Call after the app slept. Short sleeps play on, long ones are settled at once.</summary>
        public void Resume(long utcMs, double monotonic, double hostTime)
        {
            SettleAway(utcMs, monotonic); Stamp(utcMs, monotonic);
            _woke = true; Beat = S.Beat; Clock.JumpTo(S.Beat + Lead, hostTime); Refresh();
        }

        public void Tick(double hostTime, double dspTime, double dt)
        {
            if (_woke) { _woke = false; dt = 0; }
            Clock.Tick(hostTime, dspTime, Synth.ReadSnapshot());
            if (_resend) { _resend = false; SendAll(); }
            if (Clock.SeekRequested && Synth.Send(SynthCommand.SeekTo(Clock.Beat, Clock.SeekSerial))) Clock.SeekSent();
            Beat = Math.Max(Beat, Clock.Beat - Lead);
            S.Beat = Beat; S.PlaySeconds += dt; S.RunSeconds += dt;
            long now = (long)Math.Floor(Beat);
            // A long stall is settled as away time rather than played back in a burst.
            if (now - S.LastPaidBeat > 64) { double b = S.Beat; S.Beat = S.LastPaidBeat; Eco.SettleBeats(b - S.LastPaidBeat); S.Beat = b; S.LastPaidBeat = now; Refresh(); }
            while (S.LastPaidBeat < now)
            {
                Last = Eco.PlayBeat(S.LastPaidBeat + 1);
                Look();
                OnBeat?.Invoke(Last);
                int opened = Eco.AutoBuy(Last.Payout);
                if (opened != 0)
                {
                    for (int i = 0; i < S.Rings.Length; i++)
                        if ((opened & (1 << i)) != 0) SendRing(i);
                    Refresh();
                    OnPurchase?.Invoke();
                }
            }
            while (Synth.TryReadOnset(out _)) { }
            UnlockFlag fresh = Eco.UpdateUnlocks(); if (fresh != 0) OnUnlock?.Invoke(fresh);
            double wear = 1 - Eco.Health; if (Math.Abs(wear - _lastWear) > .002) { _lastWear = wear; Send(SynthCommand.Wear(wear)); }
        }

        bool _resend;
        /// <summary>The queue to the audio thread fills up while no audio is rendered. What did not fit is sent again later.</summary>
        void Send(in SynthCommand c) { if (!Synth.Send(c)) _resend = true; }

        void Look() { Next = Eco.NextEvent(S.LastPaidBeat, Math.Max(2, Big), B.telegraphBeats * 2); if (Next.Any && Next.Beat - S.LastPaidBeat <= B.telegraphBeats) Eco.Announce(Next); }

        void Refresh() { Big = Eco.BigEvent(); Look(); }

        void SendRing(int i)
        {
            RingState r = S.Rings[i]; RingSpec p = B.rings[i];
            Send(SynthCommand.SetRing(i, p.prime, r.Owned && !r.Muted, p.EchoMask(r.Echoes)));
        }

        public void SendAll()
        {
            for (int i = 0; i < S.Rings.Length; i++) SendRing(i);
            Clock.SetBpm(Eco.Bpm); Send(SynthCommand.Bpm(Eco.Bpm)); SendMix();
            Send(SynthCommand.Kit(CurrentKit)); _lastWear = -1;
        }

        public void SendMix() { Send(SynthCommand.Volume(Settings.Volume)); Send(SynthCommand.Mix(Settings.HissLevel, Settings.ReelLevel)); }
        public DrumKit CurrentKit => (DrumKit)Math.Max(0, Array.FindIndex(Catalog.Kits, k => k.Id == S.Kit));

        bool Bought(bool ok) { if (!ok) return false; Refresh(); SendAll(); OnPurchase?.Invoke(); return true; }
        public bool BuyLevels(int ring, int n) => Bought(Eco.BuyLevels(ring, n));
        public bool BuyEcho(int ring) => Bought(Eco.BuyEcho(ring));
        public bool BuyBpm() => Bought(Eco.BuyBpm());
        public bool BuyPreservation() => Bought(Eco.BuyPreservation());
        public void ToggleMute(int ring) { S.Rings[ring].Muted = !S.Rings[ring].Muted; SendRing(ring); }
        public void ToggleReel(GhostReel r) { r.Muted = !r.Muted; OnReelsChanged?.Invoke(); }
        public void SetKit(string id) { S.Kit = id; Send(SynthCommand.Kit(CurrentKit)); OnReelsChanged?.Invoke(); }

        public bool Prestige(int tier)
        {
            if (!Eco.Prestige(tier, out GhostReel reel)) return false;
            Last = default;
            CatalogItem fresh = Catalog.Grant(S);
            Refresh(); SendAll(); if (fresh != null) OnGrant?.Invoke(fresh);
            OnPrestige?.Invoke(tier, reel); OnReelsChanged?.Invoke();
            return true;
        }

        public struct TapOutcome { public Economy.TapGrade Grade; public Economy.SyncResult Sync; public double Bonus, Lost, Offset; public bool InTime => Grade == Economy.TapGrade.Good; }
        public TapOutcome Tap()
        {
            var o = new TapOutcome { Offset = Eco.Offset(Beat) };
            o.Grade = Eco.Tap(Beat, out o.Lost);
            if (o.Grade != Economy.TapGrade.Ignored)
                o.Sync = Eco.TrySync(Beat, Next.Any && Next.Beat - S.LastPaidBeat <= B.telegraphBeats ? Next : default, Last, out o.Bonus);
            TapSound sound = o.Sync == Economy.SyncResult.Hit ? TapSound.Sync : o.InTime ? TapSound.Good : o.Grade == Economy.TapGrade.Miss ? TapSound.Miss : TapSound.Click;
            Synth.Send(SynthCommand.Tap(sound, Eco.TapRun - 1)); return o;
        }
    }
}

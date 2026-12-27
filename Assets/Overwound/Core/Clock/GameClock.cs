using System;

namespace Overwound.Core
{
    /// <summary>What the audio thread last rendered: at <see cref="DspTime"/> the timeline was at <see cref="Beat"/>.</summary>
    public struct ClockSnapshot
    {
        public double DspTime;
        public double Beat;
        public double Bpm;
        public long Blocks;
        /// <summary>Seek commands applied so far. Lets the main thread ignore blocks rendered before its last seek.</summary>
        public int SeekSerial;
    }

    /// <summary>
    /// Main-thread view of the beat. Follows the DSP timeline while audio is running, and free-runs on the
    /// host clock when it is not, so silence, interruptions or a missing output device never stop the game.
    /// The beat never moves backwards.
    /// </summary>
    public sealed class GameClock
    {
        /// <summary>Audio is considered stopped after this long without a rendered block.</summary>
        public const double StallSeconds = 0.25;
        /// <summary>Beyond this the last block is too old to steer by, so the clock coasts.</summary>
        const double FreshSeconds = 0.08;
        const double MaxFollowError = 0.75; // beats

        double _lastHost;
        double _blockHost;
        long _blocks = -1;
        int _seekSerial;
        bool _started, _rebase;

        public double Beat { get; private set; }
        public double Bpm { get; private set; }
        public bool FollowingAudio { get; private set; }
        /// <summary>Set when audio must jump to <see cref="Beat"/>. The caller sends the seek with this serial.</summary>
        public bool SeekRequested { get; private set; }
        public int SeekSerial => _seekSerial;

        public GameClock(double beat, double bpm) { Beat = beat; Bpm = bpm; }

        public void SetBpm(double bpm) => Bpm = bpm;

        /// <summary>Jump after an offline settlement.</summary>
        public void JumpTo(double beat, double hostTime)
        {
            Beat = Math.Max(Beat, beat);
            _lastHost = hostTime; _rebase = true;
            RequestSeek();
        }

        public void SeekSent() => SeekRequested = false;

        public void Tick(double hostTime, double dspTime, in ClockSnapshot snap)
        {
            if (!_started) { _started = true; _lastHost = hostTime; _blockHost = hostTime; RequestSeek(); }
            // The first tick after a jump only finds its place: the engine may report the whole sleep as one long frame.
            if (_rebase) { _rebase = false; _lastHost = hostTime; }
            double dt = Math.Max(0, hostTime - _lastHost);
            _lastHost = hostTime;
            double free = Beat + dt * Bpm / 60.0;

            if (snap.Blocks != _blocks) { _blocks = snap.Blocks; _blockHost = hostTime; }
            bool audible = snap.Blocks > 0 && hostTime - _blockHost < StallSeconds;

            if (!audible)
            {
                FollowingAudio = false;
                Beat = free;
                return;
            }
            if (snap.SeekSerial != _seekSerial)
            {
                Beat = free; // our seek is still in flight
                return;
            }

            if (hostTime - _blockHost > FreshSeconds) { Beat = free; return; }

            double target = snap.Beat + (dspTime - snap.DspTime) * snap.Bpm / 60.0;
            double error = target - free;
            if (Math.Abs(error) > MaxFollowError)
            {
                // Audio was away (interruption or device change). The game kept time, so audio follows the game.
                Beat = free;
                RequestSeek();
                return;
            }
            FollowingAudio = true;
            // dspTime advances one mix block at a time. Free-run between steps and pull gently onto the DSP
            // line: this smooths the ring angle without ever letting the error build up.
            double pulled = free + error * (1.0 - Math.Exp(-dt * 12.0));
            Beat = Math.Max(Beat, pulled);
        }

        void RequestSeek() { _seekSerial++; SeekRequested = true; }
    }
}

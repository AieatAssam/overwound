# Overwound

**An idle rhythm game for iPhone and iPad.** Start with a woodblock that strikes every third beat. Add a kick every fifth beat. On beat fifteen they land together, and the machine pays four times as much.

[![Eight rings on the ivory faceplate, with the full upgrade bank alongside the dial](docs/screenshots/ipad-05-ivory.jpg)](store/app-store/screenshots/ipad/05-ivory.png)

[How to play](#how-to-play) · [Run from source](#run-from-source) · [App Store builds](store/README.md) · [Support](store/SUPPORT.md) · [Privacy](store/PRIVACY.md)

## How to play

Watch the brass needle at twelve o’clock. Each passing lamp plays a sound and earns pulses. Spend those pulses to change the rhythm.

| Build a loop | Catch a triad | Layer eight voices | Record a reel |
|---|---|---|---|
| ![Six rings on walnut](docs/screenshots/iphone-01-studio.jpg) | ![Countdown to a three-ring hit](docs/screenshots/iphone-02-triad.jpg) | ![Midnight faceplate and cyan scope](docs/screenshots/iphone-03-midnight.jpg) | ![Reel rewards before resetting](docs/screenshots/iphone-04-reel.jpg) |

- **Tap** when a lamp reaches the needle. Keep time for up to double income. Catch an announced alignment for another 25% of that hit.
- **Add an echo** to put another lamp on a ring. Echoes always pay half the normal hit value. In unlock order, the rings hold 2, 2, 3, 4, 5, 6, 7 and 8 echoes.
- **Level earlier rings** for a backing bonus. When voices coincide, each earlier ring earns a percentage of the later hits without reducing their payouts. A level 50 Woodblock adds 12.5% of the other hits, rising to 20% at level 110. Bonuses never multiply one another.
- **Choose NEXT** to buy the levels needed for the next doubling. Each ring doubles its output every 25 levels.
- **Listen to one part at a time.** Tap a numbered badge to mute that voice. It keeps earning pulses.

### The tape wears as it plays

Raise the tempo for more beats per minute. The faster you go, the faster the tape wears. Listen for the high end fading and the pitch starting to wander. Preservation slows that down.

| The instrument in landscape | Tempo and preservation |
|---|---|
| ![Ivory machine on iPhone](docs/screenshots/iphone-05-ivory.jpg) | ![Tape controls on brushed aluminium](docs/screenshots/iphone-06-tape.jpg) |

### Bring an old rhythm into a new run

A bounce records the rings, echoes, tempo and tape condition of a run. Your two newest ghost reels play alongside the next one. A faster reel helps a slower run catch up, so the rhythm you finish with matters.

| Reset | First reward | What changes |
|---|---|---|
| Bounce to Tape | 20 million pulses earned this run and 2 minutes elapsed initially | Earn Oxide and record a ghost reel. Spent pulses count. |
| Press Acetate | 25 Oxide | Unlock auto-buy for Woodblock and Sub-Kick. Both start with full echoes. Runs start at 105 BPM. |
| Master Vault | 16 Acetate | Unlock Tape Bell, four more buyers, 120 BPM starts and 24 hours of away income. Each of the first six Seals grants a permanent Preservation level. |
| Lacquer Dubplate | 128 Acetate earned per cut | Unlock Low Reed and the final two buyers. Keep motor upgrades and bounce after 60 seconds. Each of the first six Dubplates installs one permanent echo on the next ring, starting with Rimshot. |
| Archival Broadcast | 96 Vault Seals earned per broadcast | Keep all purchased echoes. Start with three rings and maximum Preservation. Bounce after 30 seconds. |

Each Reel card previews the next permanent unlock. Gold marks banked progress, cream shows the reward available on reset, and bronze shows progress toward the next whole unit. After the last unlock the card shows the repeat reward.

The Reel panel shows Oxide per minute for the current run and compares pressing now with pressing after a bounce. It includes the Oxide you already hold and the amount this run would earn. Bounce to bank that Oxide. Pressing ends the run and converts every full batch of 25 banked Oxide into 1 Acetate. You keep the remainder. Each batch replaces 8.75 points of the base income multiplier with 20, a net gain of 11.25.

### Permanent auto-buyers

Tap **AUTO** beside the workshop and settings buttons to choose individual voices. A gold rim marks each active ring’s level button. Switches start off and survive every reset. Older saves keep previously unlocked buyers.

| Milestone | Newly available buyers |
|---|---|
| Press Acetate | Woodblock and Sub-Kick |
| Master Vault | Rimshot, Brushed Hat, Glass Marimba and Analog Pulse |
| Lacquer Dubplate | Tape Bell and Low Reed |

The quantity selector controls manual purchases only. The buyers share up to 20% of new live beat payouts. They unlock eligible rings in order and buy up to one level per enabled ring per beat. Offline earnings, tape upgrades and echo purchases stay under your control.

### Later prestige rewards

All collection bonuses add together. Each reset restarts the run, so live earnings can dip while you rebuild rings. The collection multiplier always increases.

- **Master Vault** converts each 16 Acetate (+320) into a Seal (+420), gaining 100. You keep spare Acetate, Oxide and reel bonuses.
- **Lacquer Dubplate** adds 1,600 per 128 Acetate earned, including Acetate exchanged for Seals.
- **Archival Broadcast** adds 16,000 per 96 Seals earned.

Cutting and broadcasting keep all currencies. Both progress counters carry over excess credit independently.

### After the first Broadcast

Every 96 Seals earns another Signal. Each Signal adds 16,000 to the collection multiplier. Milestones depend on total Signal, so earning several at once grants every reward crossed.

| Signal | Permanent reward |
|---|---|
| 2 | Earn up to 48 hours of away income. |
| 4 | Double the payout of alignments involving four or more rings. |
| 8 | Tape stays at 100% health during play and while away. |
| 16 | Start each run with all eight rings at level 25. |

After 16 Signal, further Broadcasts keep increasing income. There are no additional unlocks beyond that point.

| Walnut | Three-ring pattern | Midnight | Reel collection |
|---|---|---|---|
| ![iPad studio](docs/screenshots/ipad-01-studio.jpg) | ![iPad triad](docs/screenshots/ipad-02-triad.jpg) | ![iPad late game](docs/screenshots/ipad-03-midnight.jpg) | ![iPad reset preview](docs/screenshots/ipad-04-reel.jpg) |

[![Brushed aluminium faceplate with the tape controls open on iPad](docs/screenshots/ipad-06-tape.jpg)](store/app-store/screenshots/ipad/06-tape.png)

[Browse all 12 full-resolution screenshots](store/app-store/screenshots)

## Releases

[Download the latest unsigned iOS build](https://github.com/AieatAssam/overwound/releases/latest). Sign the IPA before installing it. The [release workflow](.github/workflows/release.yml) tests each push to main, then uses the [configured credentials](store/README.md#continuous-delivery) to build the IPA and send a separate signed build to TestFlight.

## Run from source

1. Open this repository root in **Unity 6000.6.12f1**. Install iOS Build Support for device exports.
2. Open [Main.unity](Assets/Overwound/Scenes/Main.unity) and press Play. Use the Game view to try portrait and landscape.
3. For a device build on macOS, choose **Overwound → Export Xcode Project (Device)**. Open `Builds/ios-device/Unity-iPhone.xcodeproj` in Xcode, select the Unity-iPhone target, choose your development team and a bundle identifier you control, then run on the connected device.

For distribution use the [App Store build and submission guide](store/README.md). The device export above enables Unity development features.

## Tests and sound checks

With the .NET 11 SDK, run from the repository root. These commands need no Unity editor.

```sh
dotnet run --project Tools/CoreTests -- --noresult
dotnet run --project Tools/CoreTests -- audio Builds/audio
```

The second command renders WAVs of fresh and worn tape, taps and dense rhythms. It reports peaks, RMS, stereo balance and mono compatibility.

The [core](Assets/Overwound/Core) handles beats, payouts, save files and procedural audio. The [Unity runtime](Assets/Overwound/Runtime) draws the machine and handles touch input. Start with [Balance.cs](Assets/Overwound/Core/Economy/Balance.cs) to tune a run or [PercussionVoice.cs](Assets/Overwound/Core/Audio/PercussionVoice.cs) to change the instruments.

## License

The project's original code and assets are available under the [Apache License 2.0](LICENSE). Barlow Condensed and Barlow Semi Condensed are distributed under the [SIL Open Font License 1.1](Assets/Overwound/Fonts/OFL.txt). Unity and third-party packages retain their own terms.

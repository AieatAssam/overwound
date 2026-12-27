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
- **Add an echo** to put another lamp on a ring. It pays half the usual amount and gives the other rings another chance to line up.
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
| Press Acetate | 25 Oxide | Woodblock and Sub-Kick keep a free echo on future runs. |
| Master Vault | 8 Acetate | Unlock Tape Bell and Low Reed, and extend offline earnings from 8 to 24 hours. |
| Lacquer Dubplate | 32 Acetate earned since the last cut or broadcast | Start with two rings. The minimum bounce time falls to 60 seconds. |
| Archival Broadcast | 12 Vault Seals earned since the last broadcast | Start with three rings and Preservation 3. Bounce after 30 seconds. |

The Reel panel previews the trade before you slide to confirm. Higher tiers spend earlier currencies, so the displayed multiplier can drop on reset.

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

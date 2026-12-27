# Prepare Overwound for the App Store

[Listing and review notes](app-store/listing.md) · [iPhone screenshots](app-store/screenshots/iphone) · [iPad screenshots](app-store/screenshots/ipad) · [1024 px icon](../Assets/Overwound/Icon/icon.png)

## 1. Check the release

Use macOS, Xcode with the iOS SDK, the Unity version in [ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt) with iOS Build Support, and the .NET 11 SDK. Launch Unity and Xcode once to complete their setup. Close this project in Unity before running batch commands. Run everything below from the repository root.

```sh
dotnet run --project Tools/CoreTests -- --noresult
export MARKETING_VERSION=1.0
export BUILD_NUMBER=1
```

Choose a fresh positive build number for each upload. The marketing version defaults to Unity's bundle version. Both overrides apply only to the generated app. For Unity installations outside the standard Hub folder, set `UNITY` to the full path of the Unity executable. Set `DEVELOPER_DIR` if Xcode is outside /Applications/Xcode.app.

## 2. Create the release build

Choose one route. Both use the device SDK with Unity development features disabled. Neither uploads anything.

### Xcode Organizer

```sh
Tools/store_build.sh ios --project
open Builds/store/ios/Unity-iPhone.xcodeproj
```

Select the Unity-iPhone scheme, set the development team under Signing & Capabilities and check the bundle identifier. Select a generic iOS device and choose **Product → Archive**. In Organizer, validate the archive before distribution. Unity regenerates this project on export, so keep persistent changes in Unity.

### Signed IPA from the command line

Install the Apple Distribution certificate and matching private key in your keychain. Download an App Store distribution provisioning profile for `com.aieat.overwound`. Keep it outside the checkout.

```sh
Tools/store_build.sh ios "$HOME/Downloads/Overwound.mobileprovision"
```

The script installs the profile in Xcode's user profile directory, reads its team and UUID, archives the Release configuration, then exports with manual signing. Build number 1 produces these files.

- `Builds/store/Overwound-1.xcarchive` with the app and symbols
- `Builds/store/Overwound-1.ipa` for Transporter
- `Builds/store/unity.log` for export diagnostics

Keep the archive for crash reports. Never commit signing credentials or provisioning profiles. Upload the IPA with Transporter or use Organizer's distribution workflow. Wait for processing, test the build in TestFlight, then select the tested build in App Store Connect.

## 3. Prepare the product page

| Field | Suggested value |
|---|---|
| Platform | iOS, iPhone and iPad |
| Bundle ID | `com.aieat.overwound` |
| SKU | `overwound-ios` |
| Primary language | English (UK) |
| Category | Games · Music |
| Support URL | https://github.com/AieatAssam/overwound/blob/main/store/SUPPORT.md |
| Privacy policy URL | https://github.com/AieatAssam/overwound/blob/main/store/PRIVACY.md |

Confirm name availability, ownership, pricing, territories and copyright in the publisher account. Use the [listing](app-store/listing.md) for the version page. Enter private reviewer contact information directly in App Store Connect. Complete the age rating, content rights, accessibility, privacy and encryption questions against the actual archive. The game is offline and saves locally. Recheck SDK behaviour and Xcode's privacy report before declaring data collection.

## 4. Refresh the screenshots

```sh
Tools/store_shots.sh
```

The capture script runs the real Unity scene with seeded progress in play mode. It replaces six PNGs per device and rebuilds the smaller README images. Allow a few minutes and check `Builds/screenshots.log` for errors. The phone frames are 1320 × 2868 and the tablet frames are 2064 × 2752, reversed in landscape. Use the opaque PNGs in [app-store/screenshots](app-store/screenshots), following [Apple's screenshot specifications](https://developer.apple.com/help/app-store-connect/reference/app-information/screenshot-specifications/).

## 5. Before submitting for review

- Test a new install and an upgrade from the previous build on physical devices. Confirm saves, away income and settings survive a relaunch.
- Check the first duet, tap timing, muting, headset changes, interruptions, rotation and safe areas. Check that the store build has no development overlay.
- Confirm the screenshots match the selected build. Open both public URLs while signed out.
- Resolve validation warnings, complete the review information, choose the release timing and submit from App Store Connect.

#!/bin/bash
# Run from the repository root. No upload or Apple account changes.
set -euo pipefail
fail() { echo "$*" >&2; exit 1; }
[[ $# == 2 && $1 == ios ]] || fail "Usage: BUILD_NUMBER=1 Tools/store_build.sh ios --project|PROFILE"
[[ ${BUILD_NUMBER:-} =~ ^[1-9][0-9]*$ ]] || fail "Set BUILD_NUMBER to a positive integer."
export DEVELOPER_DIR=${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}
version=$(awk '/^m_EditorVersion:/{print $2}' ProjectSettings/ProjectVersion.txt)
unity=${UNITY:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}

out="$PWD/Builds/store"
project="$out/ios/Unity-iPhone.xcodeproj"
profile=$2
bundle=com.aieat.overwound
mkdir -p "$out"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
if [[ $profile != --project ]]; then
  [[ -f "$profile" ]] || fail "Missing App Store provisioning profile."
  security cms -D -i "$profile" > "$tmp/profile.plist"
  field() { plutil -extract "$1" raw "$tmp/profile.plist"; }
  team=$(field TeamIdentifier.0)
  uuid=$(field UUID)
  [[ $(field Entitlements.application-identifier) == *."$bundle" ]] || fail "Profile must match $bundle."
  [[ $(field Entitlements.get-task-allow) == false ]] || fail "Development profile supplied."
  if plutil -extract ProvisionedDevices xml1 -o - "$tmp/profile.plist" >/dev/null 2>&1 || [[ $(field ProvisionsAllDevices 2>/dev/null || true) == true ]]; then
    fail "Use an App Store distribution profile."
  fi
  profiles="$HOME/Library/Developer/Xcode/UserData/Provisioning Profiles"
  mkdir -p "$profiles"
  dest="$profiles/$uuid.mobileprovision"
  [[ "$profile" -ef "$dest" ]] || cp "$profile" "$dest"
fi
if [[ ${USE_EXPORTED_PROJECT:-0} == 1 ]]; then
  [[ -s "$project/project.pbxproj" ]] || fail "Missing exported Unity project."
else
  [[ -x "$unity" ]] || fail "Set UNITY to the Unity $version executable."
  "$unity" -batchmode -quit -projectPath "$PWD" -buildTarget iOS \
    -executeMethod Overwound.EditorTools.IosBuild.Store -logFile "$out/unity.log" || {
    tail -40 "$out/unity.log"; exit 1;
  }
  grep -Fq '[Overwound] export Succeeded errors=0' "$out/unity.log" || fail "Check $out/unity.log"
fi
info="$out/ios/Info.plist"
plutil -replace CFBundleVersion -string "$BUILD_NUMBER" "$info"
if [[ -n ${MARKETING_VERSION:-} ]]; then
  plutil -replace CFBundleShortVersionString -string "$MARKETING_VERSION" "$info"
fi
echo "Xcode project: $project"
[[ $profile != --project ]] || exit 0

# Unity's app-specific variable keeps the profile off UnityFramework.
grep -Fq "\$(PROVISIONING_PROFILE_SPECIFIER_APP)" "$project/project.pbxproj" || fail "Check Unity signing variables."
archive="$out/Overwound-$BUILD_NUMBER.xcarchive"
xcodebuild -quiet -project "$project" -scheme Unity-iPhone -configuration Release \
  -destination 'generic/platform=iOS' -derivedDataPath "$out/derived" -archivePath "$archive" \
  CODE_SIGN_STYLE=Manual DEVELOPMENT_TEAM="$team" CODE_SIGN_IDENTITY="Apple Distribution" \
  PROVISIONING_PROFILE_SPECIFIER_APP="$uuid" archive
opt="$tmp/export.plist"
plutil -create xml1 "$opt"
plutil -insert method -string app-store-connect "$opt"
plutil -insert signingStyle -string manual "$opt"
plutil -insert signingCertificate -string 'Apple Distribution' "$opt"
plutil -insert teamID -string "$team" "$opt"
plutil -insert manageAppVersionAndBuildNumber -bool false "$opt"
plutil -insert provisioningProfiles -dictionary "$opt"
/usr/libexec/PlistBuddy -c "Add :provisioningProfiles:$bundle string $uuid" "$opt"
xcodebuild -exportArchive -archivePath "$archive" -exportOptionsPlist "$opt" -exportPath "$tmp/ipa"
mv "$tmp/ipa/"*.ipa "$out/Overwound-$BUILD_NUMBER.ipa"
echo "Built $out/Overwound-$BUILD_NUMBER.ipa"

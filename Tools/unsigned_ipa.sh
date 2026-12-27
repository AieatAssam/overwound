#!/bin/bash
# Package an existing Unity store export. Signing is left to the installer.
set -euo pipefail
export DEVELOPER_DIR=${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}
out="$PWD/Builds/store"
xcodebuild -quiet -project "$out/ios/Unity-iPhone.xcodeproj" -scheme Unity-iPhone \
  -configuration Release -destination 'generic/platform=iOS' -derivedDataPath "$out/unsigned" \
  CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY="" build
app="$out/unsigned/Build/Products/Release-iphoneos/Overwound.app"
test -x "$app/Overwound"
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
mkdir "$stage/Payload"
ditto "$app" "$stage/Payload/Overwound.app"
(cd "$stage" && zip -qry Overwound-ios-unsigned.ipa Payload)
mv "$stage/Overwound-ios-unsigned.ipa" "$out/"

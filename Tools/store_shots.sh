#!/bin/bash
# Capture actual UI Toolkit and stage frames in Unity play mode.
set -eu
cd "$(dirname "$0")/.."
version=$(awk '/^m_EditorVersion:/{print $2}' ProjectSettings/ProjectVersion.txt)
unity=${UNITY:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
server=Builds/server
mkdir -p "$server"
[[ ! -e "$server/request" && ! -e "$server/running" ]] || { echo "Preview queue busy"; exit 1; }
"$unity" -batchmode -projectPath "$PWD" -previewServer -logFile "$PWD/Builds/screenshots.log" &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
shot() {
  local dir="store/app-store/screenshots/$1" name=$2
  shift 2
  rm -f "$server/done"
  printf '%s\n' PlayPreview.Run "out=$dir" "name=$name" "$@" > "$server/next"
  mv "$server/next" "$server/request"
  for ((i=0;i<240;i++)); do
    if [[ -s "$server/done" ]]; then
      [[ $(cat "$server/done") == ok && -s "$dir/$name.png" ]] || { cat "$server/done"; exit 1; }
      echo "$dir/$name.png"
      return
    fi
    kill -0 "$pid" || { tail Builds/screenshots.log; exit 1; }
    sleep 1
  done
  echo 'Capture timed out. See Builds/screenshots.log.'
  exit 1
}
for device in iphone ipad; do
  if [[ $device == iphone ]]; then
    size=440,956,3,0,62,0,34
    wide=956,440,3,62,0,62,21
  else
    size=1032,1376,2,0,24,0,20
    wide=1376,1032,2,0,24,0,20
  fi
  shot "$device" 01-studio device=$size scenario=six frames=115,1,1
  shot "$device" 02-triad device=$size scenario=three frames=97,1,1
  shot "$device" 03-midnight device=$size scenario=eight face=midnight theme=cyan frames=128,1,1
  shot "$device" 04-reel device=$size scenario=six do=tab:2+detent:2 frames=110,1,1
  shot "$device" 05-ivory device=$wide scenario=eight face=ivory theme=contour frames=120,1,1
  shot "$device" 06-tape device=$wide scenario=six face=aluminium theme=cyan do=tab:1 frames=134,1,1
done
echo quit > "$server/request"
wait "$pid"
trap - EXIT

# Keep the README lightweight and the original RGB PNGs untouched.
mkdir -p docs/screenshots
for image in store/app-store/screenshots/*/*.png; do
  device=$(basename "$(dirname "$image")")
  name=$(basename "$image" .png)
  width=900
  [[ $device == iphone && $name < 05 ]] && width=450
  sips --resampleWidth "$width" -s format jpeg -s formatOptions 88 "$image" \
    --out "docs/screenshots/$device-$name.jpg" >/dev/null
done

#!/bin/bash
# Puts a finished Unity web build into the site folder so that an update can't break the game on a phone.
#
#   tools/place-unity-build.sh <unity build folder> <site folder> [address of the live site]
#
# Browsers keep files from GitHub Pages for 10 minutes, and every Unity build uses the same file names. Someone who
# had just played could therefore get old code together with new data after an update, which crashes at start. So:
#  - every build gets a folder of its own (Build-<fingerprint>), and its page asks for exactly that folder;
#  - the build that is live now stays online beside the new one, for phones that still hold the old page.
set -euo pipefail

index=$(find "$1" -name index.html | head -n 1)
test -n "$index"
src=$(dirname "$index"); out="$2/unity"; live="${3:-}"
id="Build-$(cat "$src"/Build/* | md5sum | cut -c1-10)"

mkdir -p "$out"
cp -R "$src"/. "$out"/
mv "$out/Build" "$out/$id"
sed -i "s|var buildUrl = \"Build\";.*|var buildUrl = \"$id\";|" "$out/index.html"
grep -q "var buildUrl = \"$id\";" "$out/index.html" # never publish a page that asks for the wrong folder
# GitHub Pages sends the files packed: tell players how much that is
all=0
for f in "$out/$id"/*; do
  packed=$(gzip -c "$f" | wc -c); all=$((all + packed))
  echo "   $(basename "$f"): $(($(wc -c < "$f") / 1000)) KB, packed $((packed / 1000)) KB"
done
size=$(((all + 2500000) / 5000000 * 5))
sed -i "s|Loading, about [0-9]* MB the first time|Loading, about $size MB the first time|" "$out/index.html"
echo "new build: $id, $((all / 1000)) KB to download"

[ -n "$live" ] || exit 0
page=$(curl -fsSL "$live/unity/?v=$RANDOM$RANDOM" || true)
old=$(sed -n 's/.*var buildUrl = "\([A-Za-z0-9_-]*\)";.*/\1/p' <<< "$page" | head -n 1)
if [ -z "$old" ] || [ -e "$out/$old" ]; then echo "no other build is live"; exit 0; fi
for f in $(grep -oE '/[A-Za-z0-9_.-]+\.(data|wasm|framework\.js|loader\.js)"' <<< "$page" | tr -d '/"' | sort -u); do
  if ! curl -fsSL --compressed --retry 3 --create-dirs "$live/unity/$old/$f" -o "$out/$old/$f"; then
    echo "::warning::Could not keep the previous build ($old/$f). Phones holding the old page will load it afresh."
    rm -rf "${out:?}/$old"; exit 0
  fi
done
echo "previous build kept: $old ($(du -sh "$out/$old" | cut -f1))"

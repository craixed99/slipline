#!/usr/bin/env bash
# Builds the town described in place.json and puts it into the game (about 2 minutes on four cores).
# The map data and the libraries go into work/, which git ignores; set PYTHON to use your own environment.
set -euo pipefail
cd "$(dirname "$0")"
out="$PWD/../../unity/Assets/Slipline/Resources/Slipline/Town"
test -f place.json || { echo "place.json is missing: see README.md"; exit 1; }
mkdir -p work/tex
if [ -z "${PYTHON:-}" ]; then
  PYTHON="$PWD/work/venv/bin/python"
  if [ ! -x "$PYTHON" ]; then
    python3 -m venv work/venv
    "$PYTHON" -m pip install -q -r requirements.txt
  fi
fi
for file in {building,segment,infrastructure,land,land_use,water}.geojson towers.json; do
  [ -s "work/$file" ] || { "$PYTHON" fetch.py; break; }
done
"$PYTHON" textures.py work/tex & textures=$!
"$PYTHON" atlas.py work/tex/atlas.png & atlas=$!
wait $textures; wait $atlas
"$PYTHON" build.py --fresh
cp work/town.bytes "$out/"
cp work/tex/{asphalt,atlas,grass,leaf,paving,roof}.png "$out/"
echo "Now run the game's own checks: dotnet run -c Release --project unity/CoreTests"

#!/usr/bin/env bash
# Builds the Audi A4 B5 from shape.json and writes the game model (about 40 s on four cores).
# Tested with Python 3.13. The libraries go into work/, which git ignores; set PYTHON to use your own environment.
set -euo pipefail
cd "$(dirname "$0")"
out="${1:-$PWD/../../unity/Assets/Slipline/Resources/Slipline/Cars/osprey-95.glb}"
mkdir -p work
if [ -z "${PYTHON:-}" ]; then
  PYTHON="$PWD/work/venv/bin/python"
  if [ ! -x "$PYTHON" ]; then
    python3 -m venv work/venv
    "$PYTHON" -m pip install -q -r requirements.txt
  fi
fi
cd work
"$PYTHON" ../cutbody.py 0.012   # outer panels, cut along the measured lines
pids=()
for part in shell front rear sides inside wheel; do
  NUMBA_NUM_THREADS=1 "$PYTHON" "../$part.py" &   # six at once: one thread each
  pids+=($!)
done
for p in "${pids[@]}"; do wait "$p"; done
"$PYTHON" ../assemble.py osprey-95 "$out" 2048
"$PYTHON" ../check.py "$out"

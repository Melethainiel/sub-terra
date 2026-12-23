#!/bin/sh
# Rebuilds the models, one Blender per model, side by side:
#
#   tools/blender/build.sh figure guide gredin     a few figures
#   tools/blender/build.sh props                   every prop
#   tools/blender/build.sh cave                    every tile
#
# The names come from each script's own `--list`. OUT overrides the output folder,
# JOBS how many run at once.
cd "$(dirname "$0")/../.." || exit 1
script=$1; shift
run="blender -b --factory-startup --python-exit-code 1 --python tools/blender/$script.py --"
[ $# -gt 0 ] || set -- $($run --list 2>/dev/null | sed -n 's/^model //p')
printf '%s\n' "$@" | OMP_NUM_THREADS=2 OPENBLAS_NUM_THREADS=2 xargs -P "${JOBS:-12}" -I{} sh -c \
    "$run --only {} ${OUT:+--out $OUT} 2>&1 | grep -E 'wrote|Error|  !|Warning: inv|line [0-9]+' | grep -v MeshOpt"

#!/usr/bin/env bash
# every test of the two files, by class, side by side: bash tests/modset/run-all.sh
cd "$(dirname "$0")"; pids=()
for x in $(sed -nE 's/^class ([A-Z][A-Za-z]+)\(MadeUp.*/test_modset.py:\1/p' test_modset.py) $(sed -nE 's/^class ([A-Z][A-Za-z]+)\((Scripts|unittest).*/test_scripts.py:\1/p' test_scripts.py); do
  ( o="${TMPDIR:-/tmp}/modset-${x##*:}.txt"; python -I "${x%%:*}" "${x##*:}" > "$o" 2>&1; echo "${x##*:}: $(grep -E '^(Ran|OK|FAILED)' "$o" | tr '\n' ' ')"; grep -E "^(FAIL|ERROR):|^AssertionError" "$o" | cut -c1-500 ) &
done; wait

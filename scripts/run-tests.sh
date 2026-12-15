#!/usr/bin/env bash
# Runs the Unity EditMode and PlayMode tests locally, the same way CI does.
#
# Usage: scripts/run-tests.sh [--mode all|EditMode|PlayMode] [--only <package>] [--unity-path <exe>]
#                             [--unity-version <v>] [--project-dir CIProject] [--results-dir TestResults]
#                             [--filter <name>]
#
# The Unity version comes from UNITY_VERSION in .github/workflows/ci.yml unless given.
# Exit codes: 0 all passed, 1 tests failed or Unity reported an error, 2 Unity or Python not found.
set -u

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
mode=all; only=""; unity=""; version=""; project_dir=CIProject; results_dir=TestResults; filter=""
while [ $# -gt 0 ]; do
  case "$1" in
    --mode) mode="$2"; shift 2 ;;
    --only) only="$2"; shift 2 ;;
    --unity-path) unity="$2"; shift 2 ;;
    --unity-version) version="$2"; shift 2 ;;
    --project-dir) project_dir="$2"; shift 2 ;;
    --results-dir) results_dir="$2"; shift 2 ;;
    --filter) filter="$2"; shift 2 ;;
    -h|--help) sed -n '2,10p' "$0"; exit 0 ;;
    *) echo "Unknown option: $1"; exit 2 ;;
  esac
done

version="${version:-${UNITY_VERSION:-}}"
if [ -z "$version" ]; then
  version="$(tr -d '\r' < "$root/.github/workflows/ci.yml" | sed -n 's/^ *UNITY_VERSION: *\([^ ]*\).*/\1/p' | head -1)"
fi
[ -n "$version" ] || { echo "Could not work out the Unity version. Pass --unity-version."; exit 2; }

python_bin="$(command -v python3 || command -v python || true)"
[ -n "$python_bin" ] || { echo "Python 3 was not found on PATH."; exit 2; }

windows=0
case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) windows=1 ;; esac

candidates=("$unity" "${UNITY_EDITOR:-}")
case "$(uname -s)" in
  Darwin) candidates+=("/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity") ;;
  Linux) candidates+=("$HOME/Unity/Hub/Editor/$version/Editor/Unity") ;;
  *) candidates+=("${PROGRAMFILES:-C:/Program Files}/Unity/Hub/Editor/$version/Editor/Unity.exe") ;;
esac
found=""
tried=()
for c in "${candidates[@]}"; do
  [ -n "$c" ] || continue
  tried+=("$c")
  if [ -x "$c" ] || [ -f "$c" ]; then found="$c"; break; fi
done
if [ -z "$found" ]; then
  echo "Unity $version was not found. Looked at:"
  printf '  %s\n' "${tried[@]}"
  echo "Install it with Unity Hub, or pass --unity-path, or set UNITY_EDITOR."
  exit 2
fi

gen=("$root/.github/scripts/make_ci_project.py" "$project_dir" "$version")
[ -n "$only" ] && gen+=(--only "$only")
(cd "$root" && "$python_bin" "${gen[@]}") || exit 2

winpath() { if [ "$windows" = 1 ]; then (cd "$(dirname "$1")" && echo "$(pwd -W)/$(basename "$1")"); else echo "$1"; fi; }
mkdir -p "$root/$results_dir"
project="$(winpath "$root/$project_dir")"
results="$(winpath "$root/$results_dir")"

if [ "$mode" = all ]; then modes=(EditMode PlayMode); else modes=("$mode"); fi
failed=0
for m in "${modes[@]}"; do
  xml="$results/$m-results.xml"; log="$results/$m.log"
  rm -f "$root/$results_dir/$m-results.xml"
  args=(-batchmode -nographics -projectPath "$project" -runTests -testPlatform "$m" -testResults "$xml" -logFile "$log")
  [ -n "$filter" ] && args+=(-testFilter "$filter")
  echo "Running $m tests..."
  # -runTests exits by itself; do not pass -quit.
  "$found" "${args[@]}"
  code=$?
  xml_file="$root/$results_dir/$m-results.xml"
  if [ -f "$xml_file" ]; then
    "$python_bin" - "$xml_file" "$m" <<'PY'
import re, sys
head = re.search(r"<test-run[^>]*", open(sys.argv[1], encoding="utf-8").read()).group(0)
v = dict(re.findall(r'(total|passed|failed|skipped)="(\d+)"', head))
print(f"{sys.argv[2]}: {v['passed']} passed, {v['failed']} failed, {v['skipped']} skipped, of {v['total']}")
PY
    failed_count="$("$python_bin" -c "import re,sys;print(re.search(r'failed=\"(\d+)\"',re.search(r'<test-run[^>]*',open(sys.argv[1],encoding='utf-8').read()).group(0)).group(1))" "$xml_file")"
    { [ "$failed_count" != 0 ] || [ "$code" != 0 ]; } && failed=1
  else
    echo "$m: no results file (Unity exit code $code)."; failed=1
  fi
  if [ "$code" != 0 ]; then
    echo "Unity exit code $code (2 = test failures, 3 = run or compile error). Log: $log"
    grep -E 'error CS|Exception|another Unity instance' "$root/$results_dir/$m.log" 2>/dev/null | head -10 | sed 's/^/  /'
    echo "If the project is open in the Unity Editor, close it first: only one instance can use it."
  fi
done
[ "$failed" = 0 ] || exit 1
echo "All tests passed."

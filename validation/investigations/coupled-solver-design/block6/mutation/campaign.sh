#!/bin/bash
# Usage: campaign.sh <worktree> <run-dir> [comma-separated mutant ids]
# DEV-96 plan section 10: an isolated copy of the worktree with SHA-256 manifests, every mutant applied in the copy,
# its target modules run, the file restored bytewise and the whole copy re-checked; the worktree manifest is compared
# before and after the campaign.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd); W=$1; M=$2; mkdir -p "$M/tree" "$M/logs"
wmanifest() { (cd "$W" && git ls-files -co --exclude-standard -z | sort -z | xargs -0 shasum -a 256); }
tmanifest() { (cd "$M/tree" && find . -type f -not -path '*/bin/*' -not -path '*/obj/*' -print0 | sort -z | xargs -0 shasum -a 256); }
[ -f "$M/worktree-before.sha" ] || wmanifest > "$M/worktree-before.sha"
if [ ! -f "$M/tree/SpanDraft.sln" ]; then
  rsync -a --exclude bin --exclude obj --exclude .git "$W/" "$M/tree/"
  tmanifest > "$M/tree-before.sha"
  (cd "$M/tree" && ./scripts/agent build > "$M/logs/baseline-build.log" 2>&1)
fi
python3 "$HERE/runner.py" "$M/tree" "$M/results.json" "${3:-}"
wmanifest > "$M/worktree-after.sha"; cmp "$M/worktree-before.sha" "$M/worktree-after.sha" && echo "worktree manifest unchanged"
tmanifest > "$M/tree-after.sha"; cmp "$M/tree-before.sha" "$M/tree-after.sha" && echo "tree manifest unchanged"

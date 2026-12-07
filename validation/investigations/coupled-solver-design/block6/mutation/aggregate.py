#!/usr/bin/env python3
"""Machine-readable final result of the block 6 mutation campaign.

Usage: aggregate.py <output.json> <run directory>...   (runs in campaign order)

Every run directory is a `campaign.sh` run (results.json and the four manifests). The final record of a mutant is its
record in the latest run that executed it; earlier records are kept as history. The script exits with 1 unless every
restore and every manifest comparison succeeded and every mutant is killed or listed in EQUIVALENT.
"""
import filecmp
import json
import os
import re
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mutations import MUTANTS  # noqa: E402

EQUIVALENT = {
    'M30c': 'Equivalent on solver inputs (docs/COUPLED_SOLVER_DESIGN.md, section 11.5): every station is zero or normal '
            'when the station distance rule runs, so the native difference of two stations differs from the gradual one '
            'only below lambda (FTZ flush of a subnormal difference to 0), and the rule rejects 0 and every subnormal '
            'difference alike (distance <= lambda); DAZ changes no operand. The decision is threshold-safe in every mode.',
}


def method(name):
    return re.sub(r'\(.*$', '', name).replace('SpanDraft.Tests.', '')


def main():
    out, runs = sys.argv[1], sys.argv[2:]
    definitions = {m[0]: {'file': m[1], 'what': m[4], 'modules': m[3]} for m in MUTANTS}
    final, history, problems, checks = {}, {}, [], []
    for run in runs:
        name = os.path.basename(os.path.normpath(run))
        with open(os.path.join(run, 'results.json'), encoding='utf-8') as f:
            results = json.load(f)
        manifests = {kind: filecmp.cmp(os.path.join(run, kind + '-before.sha'), os.path.join(run, kind + '-after.sha'),
                                       shallow=False) for kind in ('worktree', 'tree')}
        checks.append({'run': name, 'mutants': len(results), 'worktree_manifest_unchanged': manifests['worktree'],
                       'copy_manifest_unchanged': manifests['tree'],
                       'every_restore_verified': all(r.get('restored') for r in results.values())})
        if not all(manifests.values()):
            problems.append(f'{name}: manifest changed')
        for mid, record in results.items():
            entry = {'run': name, 'outcome': record['outcome'], 'failed_cases': len(record.get('failed', [])),
                     'what': record['what']}
            history.setdefault(mid, []).append(entry)
            if not record.get('restored'):
                problems.append(f'{name} {mid}: not restored')
            final[mid] = dict(record, run=name)
    mutants = []
    for mid, definition in definitions.items():
        record = final.get(mid)
        if record is None:
            problems.append(f'{mid}: never executed')
            continue
        if record['what'] != definition['what']:
            problems.append(f'{mid}: final run used another definition ({record["what"]!r})')
        outcome = record['outcome']
        if outcome != 'killed' and mid not in EQUIVALENT:
            problems.append(f'{mid}: {outcome}')
        killing = sorted({method(f) for f in record.get('failed', [])})
        mutants.append({'id': mid, 'file': definition['file'], 'mutation': definition['what'],
                        'modules': definition['modules'], 'outcome': outcome, 'run': record['run'],
                        'failed_cases': len(record.get('failed', [])), 'killing_tests': killing,
                        'test_totals': record.get('totals', []),
                        'equivalence': EQUIVALENT.get(mid), 'history': history[mid]})
    summary = {'mutants': len(mutants), 'killed': sum(m['outcome'] == 'killed' for m in mutants),
               'equivalent': sorted(m['id'] for m in mutants if m['outcome'] != 'killed' and m['id'] in EQUIVALENT),
               'unexplained_survivors': sorted(m['id'] for m in mutants
                                               if m['outcome'] != 'killed' and m['id'] not in EQUIVALENT)}
    result = {'passed': not problems, 'summary': summary, 'runs': checks, 'problems': problems,
              'platform': 'macOS arm64 (Apple M5); floating-point modes gradual and FZ', 'mutants': mutants}
    with open(out, 'w', encoding='utf-8') as f:
        json.dump(result, f, indent=1, sort_keys=True)
        f.write('\n')
    print(json.dumps(summary), 'PASS' if not problems else 'FAIL', problems)
    return 0 if not problems else 1


if __name__ == '__main__':
    sys.exit(main())

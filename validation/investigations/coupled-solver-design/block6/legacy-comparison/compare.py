#!/usr/bin/env python3
"""Bitwise legacy before/after comparison of two capture directories (DEV-96 stage 2, B2-F2 and B6-F1).

A capture directory holds `capture.tsv` (one record per solver call: kind, SHA-256 of the input dump, SHA-256 of the
output dump, number of contract violations) and `blobs/<sha256>.txt` with every dump. Kernel inputs and public planar
models produced by only one revision are replayed against the other revision into replay directories.

The comparison succeeds (exit code 0) only if all of the following hold; every failure is reported and exits with 1,
malformed input exits with 2:

1. Every record is well formed, its blobs exist, every blob hashes to its name and every input dump starts with its kind.
2. No record in any directory carries a contract violation (a final-only member that is not null for a planar solution).
3. The baseline side never contains a final-only flag; on the final side the flags occur only as `Name=True;` or
   `Name=False;` and are removed before the comparison (additive station flags of the final revision).
4. Both revisions cover the same inputs: every input key of either side is present on the other side, from its main
   capture or from a replay directory of that revision. Replay directories of both revisions hold the same keys.
5. A replayed input reproduces its main capture: its outputs are a subset of the outputs of the same revision.
6. For every input key, the sets of normalized outputs of both revisions are equal; every difference is listed.

Keys with more than one output in one revision are listed; they compare as sets.
"""
import argparse
import collections
import hashlib
import json
import os
import re
import sys

KINDS = ('kernel', 'public')
HEX = re.compile(r'^[0-9a-f]{64}$')


class Malformed(Exception):
    pass


def sha256_file(path):
    with open(path, 'rb') as f:
        return hashlib.sha256(f.read()).hexdigest()


class Capture:
    def __init__(self, root, side, role):
        self.root, self.side, self.role = root, side, role
        self.outputs = collections.defaultdict(set)
        self.records = 0
        self.violations = []
        path = os.path.join(root, 'capture.tsv')
        if not os.path.isfile(path):
            raise Malformed(f'{root}: capture.tsv is missing')
        self.digest = sha256_file(path)
        with open(path, encoding='utf-8') as f:
            for number, line in enumerate(f, 1):
                fields = line.rstrip('\n').split('\t')
                if len(fields) != 4 or fields[0] not in KINDS or not HEX.match(fields[1]) or not HEX.match(fields[2]) \
                        or not fields[3].isdigit():
                    raise Malformed(f'{path}:{number}: malformed record {line!r}')
                kind, key, out, violations = fields
                self.records += 1
                self.outputs[(kind, key)].add(out)
                if int(violations) != 0:
                    self.violations.append({'directory': root, 'line': number, 'kind': kind, 'key': key,
                                            'violations': int(violations)})
        if self.records == 0:
            raise Malformed(f'{path}: no records')

    def blob(self, digest):
        return os.path.join(self.root, 'blobs', digest + '.txt')


class Comparison:
    def __init__(self, flags):
        self.flags = flags
        names = '|'.join(map(re.escape, flags))
        self.remove = re.compile(r'(?<![A-Za-z_])(?:' + names + r')=(?:True|False);') if flags else None
        self.mention = re.compile(r'(?<![A-Za-z_])(?:' + names + r')=') if flags else None
        self.texts = {}
        self.digests = {}
        self.errors = collections.defaultdict(list)

    def text(self, capture, digest):
        path = capture.blob(digest)
        if path not in self.texts:
            if not os.path.isfile(path):
                raise Malformed(f'{path}: blob is missing')
            with open(path, 'rb') as f:
                data = f.read()
            if hashlib.sha256(data).hexdigest() != digest:
                raise Malformed(f'{path}: content does not hash to its name')
            self.texts[path] = data.decode('utf-8')
        return self.texts[path]

    def check_inputs(self, capture):
        for kind, key in capture.outputs:
            if not self.text(capture, key).startswith(kind + '|'):
                raise Malformed(f'{capture.blob(key)}: input dump does not start with {kind}|')

    def normalized(self, capture, digest):
        path = capture.blob(digest)
        if (capture.side, path) in self.digests:
            return self.digests[(capture.side, path)]
        text = self.text(capture, digest)
        if self.flags and capture.side == 'baseline' and self.mention.search(text):
            self.errors['baseline_contains_final_only_flag'].append({'directory': capture.root, 'output': digest})
        if self.flags and capture.side == 'final':
            text = self.remove.sub('', text)
            if self.mention.search(text):
                self.errors['final_flag_not_removable'].append({'directory': capture.root, 'output': digest})
        result = self.digests[(capture.side, path)] = hashlib.sha256(text.encode('utf-8')).hexdigest()
        return result


def side_outputs(comparison, main, replays, key):
    """Normalized outputs of one revision for a key, and the captures of that revision that hold the key."""
    sources = [c for c in [main] + replays if key in c.outputs]
    return {comparison.normalized(c, o) for c in sources for o in c.outputs[key]}, sources


def run(args):
    comparison = Comparison([f for f in args.final_only_flags.split(',') if f])
    base = Capture(args.baseline, 'baseline', 'main')
    final = Capture(args.final, 'final', 'main')
    replay_base = [Capture(d, 'baseline', 'replay') for d in args.replay_baseline]
    replay_final = [Capture(d, 'final', 'replay') for d in args.replay_final]
    captures = [base, final] + replay_base + replay_final
    for capture in captures:
        comparison.check_inputs(capture)
        comparison.errors['violations'].extend(capture.violations)

    replay_keys_base = set().union(*(set(c.outputs) for c in replay_base))
    replay_keys_final = set().union(*(set(c.outputs) for c in replay_final))
    for key in sorted(replay_keys_base ^ replay_keys_final):
        comparison.errors['replay_key_sets_differ'].append({'kind': key[0], 'key': key[1]})
    for replays, main in ((replay_base, base), (replay_final, final)):
        for capture in replays:
            for key, outs in sorted(capture.outputs.items()):
                if key in main.outputs and not outs <= main.outputs[key]:
                    comparison.errors['replay_does_not_reproduce_capture'].append(
                        {'directory': capture.root, 'kind': key[0], 'key': key[1]})

    keys = set(base.outputs) | set(final.outputs) | replay_keys_base | replay_keys_final
    common = set(base.outputs) & set(final.outputs)
    resolved = collections.Counter()
    multiple = []
    for key in sorted(keys):
        left, left_sources = side_outputs(comparison, base, replay_base, key)
        right, right_sources = side_outputs(comparison, final, replay_final, key)
        if not left_sources or not right_sources:
            missing = 'baseline' if not left_sources else 'final'
            comparison.errors['unresolved_input'].append({'kind': key[0], 'key': key[1], 'missing_in': missing})
            continue
        if key not in common:
            resolved[key[0]] += 1
        if max(len(c.outputs[key]) for c in left_sources + right_sources) > 1:
            multiple.append({'kind': key[0], 'key': key[1], 'baseline_outputs': len(left), 'final_outputs': len(right)})
        if left != right:
            comparison.errors['output_mismatch'].append(
                {'kind': key[0], 'key': key[1], 'baseline': sorted(left), 'final': sorted(right)})

    errors = {name: entries for name, entries in comparison.errors.items() if entries}

    def per_kind(ks):
        return dict(sorted(collections.Counter(k[0] for k in ks).items()))

    return {
        'passed': not errors,
        'captures': [{'directory': os.path.basename(os.path.normpath(c.root)), 'side': c.side, 'role': c.role,
                      'records': c.records, 'distinct_inputs': len(c.outputs), 'capture_sha256': c.digest}
                     for c in captures],
        'normalized_final_only_flags': comparison.flags,
        'inputs': {'total': len(keys), 'by_kind': per_kind(keys), 'common': len(common), 'common_by_kind': per_kind(common),
                   'baseline_only_in_main_capture': len(set(base.outputs) - set(final.outputs)),
                   'final_only_in_main_capture': len(set(final.outputs) - set(base.outputs)),
                   'resolved_by_replay': dict(sorted(resolved.items()))},
        'inputs_with_several_outputs': multiple,
        'errors': {name: {'count': len(entries), 'entries': entries} for name, entries in errors.items()},
    }


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('baseline')
    parser.add_argument('final')
    parser.add_argument('--final-only-flags', default='')
    parser.add_argument('--replay-baseline', action='append', default=[])
    parser.add_argument('--replay-final', action='append', default=[])
    parser.add_argument('--json', help='write the machine-readable result to this file')
    args = parser.parse_args(argv)
    try:
        result = run(args)
    except (Malformed, OSError, UnicodeDecodeError) as e:
        print(f'malformed capture: {e}', file=sys.stderr)
        return 2
    if args.json:
        with open(args.json, 'w', encoding='utf-8') as f:
            json.dump(result, f, indent=1, sort_keys=True)
            f.write('\n')
    inputs = result['inputs']
    print(f"inputs {inputs['total']} {inputs['by_kind']}; common {inputs['common']} {inputs['common_by_kind']}; "
          f"resolved by replay {inputs['resolved_by_replay']}; several outputs {len(result['inputs_with_several_outputs'])}")
    for name, error in result['errors'].items():
        print(f"FAIL {name}: {error['count']}")
        for entry in error['entries'][:5]:
            print('  ', json.dumps(entry, sort_keys=True)[:300])
    print('PASS' if result['passed'] else 'FAIL')
    return 0 if result['passed'] else 1


if __name__ == '__main__':
    sys.exit(main())

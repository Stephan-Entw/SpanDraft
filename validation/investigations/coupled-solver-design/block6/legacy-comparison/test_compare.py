#!/usr/bin/env python3
"""Negative controls of compare.py on synthetic captures (B6-F1). Run: python3 -I test_compare.py"""
import contextlib
import hashlib
import io
import json
import os
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import compare  # noqa: E402

FLAGS = 'RigidWy,RigidWz'


def put(root, text):
    digest = hashlib.sha256(text.encode('utf-8')).hexdigest()
    os.makedirs(os.path.join(root, 'blobs'), exist_ok=True)
    with open(os.path.join(root, 'blobs', digest + '.txt'), 'w', encoding='utf-8') as f:
        f.write(text)
    return digest


def capture(root, records):
    """records: (kind, input text, output text, violations)."""
    os.makedirs(root, exist_ok=True)
    with open(os.path.join(root, 'capture.tsv'), 'w', encoding='utf-8') as f:
        for kind, given, out, violations in records:
            f.write(f'{kind}\t{put(root, kind + "|" + given)}\t{put(root, out)}\t{violations}\n')
    return root


class CompareTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def path(self, name):
        return os.path.join(self.dir.name, name)

    def run_compare(self, base, final, *extra):
        out = self.path('result.json')
        with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
            code = compare.main([base, final, '--final-only-flags', FLAGS, '--json', out, *extra])
        if code == 2:
            return code, None
        with open(out, encoding='utf-8') as f:
            return code, json.load(f)

    def baseline(self, *records):
        return capture(self.path('base'), [('kernel', 'a', 'x=1;', 0), ('public', 'b', 'y=2;', 0), *records])

    def final(self, *records, a='x=1;RigidWy=True;', b='y=2;'):
        return capture(self.path('final'), [('kernel', 'a', a, 0), ('public', 'b', b, 0), *records])

    def assertFails(self, code, result, error):
        self.assertEqual(1, code)
        self.assertFalse(result['passed'])
        self.assertIn(error, result['errors'])

    def test_identical_after_normalization_passes(self):
        code, result = self.run_compare(self.baseline(), self.final())
        self.assertEqual(0, code)
        self.assertEqual({'kernel': 1, 'public': 1}, result['inputs']['by_kind'])

    def test_output_difference_fails(self):
        self.assertFails(*self.run_compare(self.baseline(), self.final(b='y=3;')), 'output_mismatch')

    def test_every_difference_is_listed(self):
        many = [('kernel', f'k{i}', f'v={i};', 0) for i in range(250)]
        changed = [('kernel', f'k{i}', f'v={i + 1};', 0) for i in range(250)]
        code, result = self.run_compare(self.baseline(*many), self.final(*changed))
        self.assertFails(code, result, 'output_mismatch')
        self.assertEqual(250, result['errors']['output_mismatch']['count'])

    def test_unflagged_final_only_member_is_not_normalized(self):
        self.assertFails(*self.run_compare(self.baseline(), self.final(a='x=1;Other=True;')), 'output_mismatch')

    def test_baseline_only_input_fails(self):
        code, result = self.run_compare(self.baseline(('kernel', 'c', 'z;', 0)), self.final())
        self.assertFails(code, result, 'unresolved_input')
        self.assertEqual('final', result['errors']['unresolved_input']['entries'][0]['missing_in'])

    def test_final_only_input_fails(self):
        code, result = self.run_compare(self.baseline(), self.final(('public', 'c', 'z;', 0)))
        self.assertFails(code, result, 'unresolved_input')
        self.assertEqual('baseline', result['errors']['unresolved_input']['entries'][0]['missing_in'])

    def test_final_only_input_resolved_by_equal_replays_passes(self):
        rb = capture(self.path('rb'), [('kernel', 'c', 'z;', 0)])
        rf = capture(self.path('rf'), [('kernel', 'c', 'z;RigidWz=False;', 0)])
        code, result = self.run_compare(self.baseline(), self.final(('kernel', 'c', 'z;RigidWz=False;', 0)),
                                        '--replay-baseline', rb, '--replay-final', rf)
        self.assertEqual(0, code)
        self.assertEqual({'kernel': 1}, result['inputs']['resolved_by_replay'])

    def test_replay_with_a_different_baseline_output_fails(self):
        rb = capture(self.path('rb'), [('kernel', 'c', 'w;', 0)])
        rf = capture(self.path('rf'), [('kernel', 'c', 'z;', 0)])
        self.assertFails(*self.run_compare(self.baseline(), self.final(('kernel', 'c', 'z;', 0)),
                                           '--replay-baseline', rb, '--replay-final', rf), 'output_mismatch')

    def test_replay_only_on_one_side_fails(self):
        rb = capture(self.path('rb'), [('kernel', 'c', 'z;', 0)])
        code, result = self.run_compare(self.baseline(), self.final(('kernel', 'c', 'z;', 0)), '--replay-baseline', rb)
        self.assertFails(code, result, 'replay_key_sets_differ')

    def test_replay_that_does_not_reproduce_its_capture_fails(self):
        rb = capture(self.path('rb'), [('kernel', 'c', 'z;', 0)])
        rf = capture(self.path('rf'), [('kernel', 'c', 'z;', 0)])
        self.assertFails(*self.run_compare(self.baseline(), self.final(('kernel', 'c', 'other;', 0)),
                                           '--replay-baseline', rb, '--replay-final', rf),
                         'replay_does_not_reproduce_capture')

    def test_violation_in_the_final_capture_fails(self):
        self.assertFails(*self.run_compare(self.baseline(), self.final(('public', 'c', 'z;', 1)),
                                           '--replay-baseline', capture(self.path('rb'), [('public', 'c', 'z;', 0)]),
                                           '--replay-final', capture(self.path('rf'), [('public', 'c', 'z;', 0)])),
                         'violations')

    def test_violation_in_a_replay_fails(self):
        rb = capture(self.path('rb'), [('kernel', 'c', 'z;', 0)])
        rf = capture(self.path('rf'), [('kernel', 'c', 'z;', 2)])
        self.assertFails(*self.run_compare(self.baseline(), self.final(('kernel', 'c', 'z;', 0)),
                                           '--replay-baseline', rb, '--replay-final', rf), 'violations')

    def test_violation_in_the_baseline_fails(self):
        self.assertFails(*self.run_compare(self.baseline(('kernel', 'c', 'z;', 1)), self.final(('kernel', 'c', 'z;', 0))),
                         'violations')

    def test_flag_in_the_baseline_fails(self):
        code, result = self.run_compare(capture(self.path('base'), [('kernel', 'a', 'x=1;RigidWy=True;', 0),
                                                                    ('public', 'b', 'y=2;', 0)]), self.final())
        self.assertFails(code, result, 'baseline_contains_final_only_flag')

    def test_flag_with_an_unexpected_value_fails(self):
        self.assertFails(*self.run_compare(self.baseline(), self.final(a='x=1;RigidWy=null;')), 'final_flag_not_removable')

    def test_several_outputs_compare_as_sets(self):
        base = self.baseline(('kernel', 'c', 'm=1;', 0), ('kernel', 'c', 'm=2;', 0))
        code, result = self.run_compare(base, self.final(('kernel', 'c', 'm=1;', 0)))
        self.assertFails(code, result, 'output_mismatch')
        self.assertEqual(1, len(result['inputs_with_several_outputs']))
        code, _ = self.run_compare(base, self.final(('kernel', 'c', 'm=2;', 0), ('kernel', 'c', 'm=1;', 0)))
        self.assertEqual(0, code)

    def test_malformed_record_corrupt_blob_and_empty_capture_exit_2(self):
        base, final = self.baseline(), self.final()
        with open(os.path.join(base, 'capture.tsv'), 'a') as f:
            f.write('kernel\tnot-a-hash\tx\t0\n')
        self.assertEqual(2, self.run_compare(base, final)[0])
        base = self.baseline()
        blob = os.path.join(base, 'blobs', sorted(os.listdir(os.path.join(base, 'blobs')))[0])
        with open(blob, 'a') as f:
            f.write('tampered')
        self.assertEqual(2, self.run_compare(base, final)[0])
        empty = self.path('empty')
        os.makedirs(empty)
        open(os.path.join(empty, 'capture.tsv'), 'w').close()
        self.assertEqual(2, self.run_compare(empty, final)[0])

    def test_input_of_the_wrong_kind_exits_2(self):
        base = self.baseline()
        root = self.path('final')
        os.makedirs(root, exist_ok=True)
        with open(os.path.join(root, 'capture.tsv'), 'w') as f:
            f.write(f"public\t{put(root, 'kernel|a')}\t{put(root, 'x=1;')}\t0\n")
        self.assertEqual(2, self.run_compare(base, root)[0])


if __name__ == '__main__':
    unittest.main()

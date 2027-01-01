"""Focused tests of the sampled NT surgery observations."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
try:
    import replay
finally:
    sys.path.pop(0)


def scenario():
    points = [(0, 0, 0, 40), (55, 0, 0, 40), (99, 10, 0, 39), (100, 99, 50, 36),
              (100, 100, 99, 0)] + [(0, 0, 0, 0)] * 145
    return [(t, *p) for t, p in enumerate(points, 1)]


class ReplayTest(unittest.TestCase):
    def test_separate_onset_and_readiness(self):
        result = replay.review(scenario())
        self.assertEqual((result["incise_started"], result["incise_ready"]), (2, 3))
        self.assertEqual((result["drained"], result["closed"]), (5, 6))

    def test_bad_timing_or_missing_followup(self):
        for index, row in ((2, (3, 98, 1, 0, 39)), (4, (5, 100, 100, 98, 0)),
                           (4, (5, 100, 100, 100, 15)), (20, (21, 0, 0, 0, 15)),
                           (20, (21, 50, 0, 0, 0)), (20, (22, 0, 0, 0, 0))):
            rows = scenario()
            rows[index] = row
            with self.subTest(row=row), self.assertRaises(ValueError):
                replay.review(rows)
        with self.assertRaises(ValueError):
            replay.review(scenario()[:-1])

    def test_parse_known_samples_only(self):
        rows = replay.samples(["D report operate t=1s 切口/止血/撐開/鑽骨 沒有 pneumothorax 40",
                               "D report operate t=2s 切口/止血/撐開/鑽骨 軀幹[55/0/0/0] pneumothorax 40 休克 0"])
        self.assertEqual(list(rows), scenario()[:2])
        with self.assertRaises(ValueError):
            list(replay.samples(["operate t=1s ??? pneumothorax 0"]))

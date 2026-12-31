"""Checks for the comparison in stan_gradients.py. Run with uv run --locked --group stan python -m unittest.

They need neither a C++ compiler nor a copy of Stan.
"""

import copy
import itertools
import json
import math
import unittest
from pathlib import Path

import stan_gradients


class ComparisonTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.file = json.loads(Path(__file__).with_name(stan_gradients.FILENAME).read_text(encoding="utf-8"))

    def differences(self, change):
        """Change the saved results, the new ones or both, and list what differs."""
        saved, new = copy.deepcopy(self.file), copy.deepcopy(self.file)
        change(saved, new)
        return list(stan_gradients.differences(saved, new))

    def test_a_file_matches_itself(self):
        self.assertEqual([], self.differences(lambda saved, new: None))

    def test_a_value_that_is_not_finite_differs_in_any_place(self):
        # max() drops a NaN that follows a number, so the first place alone would not test this.
        keys, sides = ("positions", "gradients", "values"), (0, 1)
        for key, side, place, value in itertools.product(keys, sides, (0, 1), (math.nan, math.inf)):
            with self.subTest(key=key, side=side, place=place, value=value):

                def change(*files, key=key, side=side, place=place, value=value):
                    files[side]["cases"][0][key][0][place] = value

                self.assertEqual(1, len(self.differences(change)))

    def test_infinite_log_densities_differ(self):
        def change(*files):
            for file in files:
                file["cases"][0]["logDensities"][0] = math.inf

        self.assertEqual(1, len(self.differences(change)))

    def test_other_settings_differ(self):
        for key, value in (("near", 0), ("seed", 1), ("commit", ""), ("versions", {})):
            with self.subTest(key=key):
                self.assertEqual(1, len(self.differences(lambda saved, new, k=key, v=value: saved.update({k: v}))))


if __name__ == "__main__":
    unittest.main()

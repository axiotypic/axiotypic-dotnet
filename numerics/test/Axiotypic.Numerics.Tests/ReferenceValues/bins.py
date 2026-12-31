"""Regenerate bins.json with uv run --locked bins.py.

pandas puts each value in an interval between given edges, closed on either side. It does the same between quantiles,
which exact fractions give and NumPy checks. A code is the position of the interval, and null stands for a missing value
or one outside the edges. NumPy checks the codes for given edges. Where the quantile cut of pandas works, the groups
that are closed on the right must match it.
"""

import json
import math
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import numpy as np
import pandas as pd


def codes(values):
    return [None if code < 0 else int(code) for code in values]


def cut(values, edges, right, open_ends):
    limits = [-np.inf, *edges, np.inf] if open_ends else edges
    result = pd.cut(values, limits, right=right).codes
    present = ~np.isnan(values)
    passed = np.searchsorted(limits, values[present], side="left" if right else "right") - 1
    passed[passed == len(limits) - 1] = -1
    np.testing.assert_array_equal(result[present], passed)
    assert (result[~present] == -1).all()
    return codes(result)


def quantile_groups(values, groups, right):
    present = np.sort(values[~np.isnan(values)])
    edges = []
    for k in range(1, groups):
        # The exact position keeps a quantile that falls on a value equal to it.
        position = Fraction((len(present) - 1) * k, groups)
        lower, upper = (Fraction(present[i]) for i in (math.floor(position), math.ceil(position)))
        edges.append(float(lower + (upper - lower) * (position - math.floor(position))))
    np.testing.assert_allclose(edges, np.quantile(present, np.arange(1, groups) / groups), rtol=1e-14, atol=1e-14)
    result = pd.cut(values, [-np.inf, *np.unique(edges), np.inf], right=right).codes
    # Number only the intervals that hold a value.
    used, dense = np.unique(result[result >= 0], return_inverse=True)
    numbered = np.full(len(values), -1)
    numbered[result >= 0] = dense
    # pandas refuses a quantile that repeats or equals the smallest value.
    if right and len(used) == groups and edges[0] > present[0]:
        np.testing.assert_array_equal(numbered, pd.qcut(values, groups).codes)
    return {"groups": groups, "right": right, "count": len(used), "codes": codes(numbered)}


def entry(name, values, edges):
    values = np.asarray(values, dtype=float)
    return {
        "name": name,
        "values": [None if np.isnan(v) else float(v) for v in values],
        "edges": edges,
        "left": cut(values, edges, right=False, open_ends=False),
        "right": cut(values, edges, right=True, open_ends=False),
        "leftOpen": cut(values, edges, right=False, open_ends=True),
        "rightOpen": cut(values, edges, right=True, open_ends=True),
        "quantiles": [quantile_groups(values, groups, right) for groups in (2, 3, 4, 5, 10) for right in (False, True)],
    }


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(1603))
    ages = rng.integers(0, 91, 200).astype(float)
    ages[rng.random(200) < 0.1] = np.nan
    data = {
        "versions": {package: version(package) for package in ("numpy", "pandas")},
        "samples": [
            entry("ages", ages, [15, 25, 35, 65]),
            entry("lengths", rng.lognormal(3, 1, 101), [5.5, 20.25, 60]),
            entry("both_signs", np.round(rng.normal(0, 1, 80), 1), [-1, -0.5, 0, 0.5, 1]),
            entry("mostly_zero", [0, 0, 0, 0, 0, 0, 1, 2, 0, 5], [0, 1, 2]),
            entry("ties_in_the_middle", [-1, 0, 0, 0, 0, 0, 1, 2], [-1, 0, 1]),
            entry("ties_at_the_top", [1, 2, 3, 3, 3, 3, 3, 3], [1, 2, 3]),
        ],
    }
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()

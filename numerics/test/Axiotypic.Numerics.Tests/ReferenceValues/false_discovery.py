"""Writes the values that PValueAdjustmentTests compares with.

Run `uv run --locked false_discovery.py` in this directory. Every p-value is the exact fraction that its double holds,
and only the last step rounds. The script stops if SciPy disagrees.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

from scipy import stats

CASES = {
    # The example in SciPy's documentation of false_discovery_control.
    "scipyExample": [0.0001, 0.0004, 0.0019, 0.0095, 0.0201, 0.0278, 0.0298, 0.0344, 0.0459, 0.3240, 0.4262, 0.5719,
                     0.6528, 0.7590, 1.000],
    "unsorted": [0.5, 0.6, 0.1, 0.001],
    "repeated": [0.02, 0.3, 0.02, 0.004, 0.3, 0.02, 1.0, 0.004],
    "zerosAndOnes": [1.0, 0.0, 0.7, 0.0, 1.0, 0.03],
    "verySmall": [1e-300, 0.2, 3e-17, 1e-120, 0.04, 2e-300],
    # 101 is prime, so the remainders are the whole numbers from 1 to 100 in another order.
    "hundred": [(37 * i % 101 / 101) ** 3 for i in range(1, 101)],
}  # fmt: skip


def adjust(p_values, factor):
    """For each p-value, the smallest scaled value among those at least as large, straight from the definition."""
    exact = [Fraction(p) for p in p_values]
    count = len(exact)
    scaled = {p: p * factor * count / sum(1 for q in exact if q <= p) for p in exact}
    return [float(min(Fraction(1), *(scaled[q] for q in exact if q >= p))) for p in exact]


def case(name, p_values):
    harmonic = sum(Fraction(1, i) for i in range(1, len(p_values) + 1))
    values = {"benjaminiHochberg": adjust(p_values, 1), "benjaminiYekutieli": adjust(p_values, harmonic)}
    for method, key in (("bh", "benjaminiHochberg"), ("by", "benjaminiYekutieli")):
        for ours, theirs in zip(values[key], stats.false_discovery_control(p_values, method=method), strict=True):
            if not abs(ours - theirs) <= 1e-12 * ours:
                raise ValueError(f"{name}, {method}: {ours!r}, but SciPy gives {theirs!r}")
    return {"name": name, "pValues": p_values, **values}


if __name__ == "__main__":
    document = {
        "versions": {"scipy": version("scipy")},
        "cases": [case(name, p_values) for name, p_values in CASES.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "false_discovery.json").write_text(text, encoding="utf-8", newline="\n")

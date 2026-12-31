"""Writes the values that PValueAdjustmentTests compares with.

Run `uv run --locked false_discovery.py` in this directory. Every p-value is the exact fraction that its double holds,
and only the last step rounds. The script stops if SciPy disagrees.
"""

import json
import math
import random
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

from scipy import stats

# Every p-value here is made up.
CASES = {
    "mixed": [0.0003, 0.0021, 0.0085, 0.013, 0.0192, 0.031, 0.036, 0.047, 0.21, 0.38, 0.66, 0.94],
    "unsorted": [0.5, 0.6, 0.1, 0.001],
    "repeated": [0.02, 0.3, 0.02, 0.004, 0.3, 0.02, 1.0, 0.004],
    "zerosAndOnes": [1.0, 0.0, 0.7, 0.0, 1.0, 0.03],
    "verySmall": [1e-300, 0.2, 3e-17, 1e-120, 0.04, 2e-300],
    # 101 is prime, so the remainders are the whole numbers from 1 to 100 in another order.
    "hundred": [(37 * i % 101 / 101) ** 3 for i in range(1, 101)],
}  # fmt: skip

LEVELS = [0.001, 0.01, 0.05, 0.1, 0.25]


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


def cutoffs():
    """Lists of equal small p-values and ones, where the last digit of a p-value decides whether it is rejected."""
    generator = random.Random(1611)
    # The first two are lists where rounding the ratio, or the harmonic sum, once changed the decision at 0.05.
    chosen = [(37, 29, 0.03918918918918919), (1000, 1000, 0.00667960652462201)]
    for i in range(150):
        count = generator.randint(2, 300)
        rank = generator.randint(1, count)
        harmonic = sum(Fraction(1, k) for k in range(1, count + 1)) if i % 2 else 1
        edge = float(Fraction(generator.choice(LEVELS)) * rank / (count * harmonic))
        chosen += [(count, rank, p) for p in (math.nextafter(edge, 0), edge, math.nextafter(edge, 1))]
    # What rounding loses from these p-values is too small for a normal double.
    for _ in range(20):
        count = generator.randint(2, 300)
        chosen.append((count, generator.randint(1, count), generator.random() * 1e-306))
    for count, rank, p_value in chosen:
        exact = Fraction(p_value) * count / rank
        harmonic = sum(Fraction(1, k) for k in range(1, count + 1))
        yield {
            "count": count,
            "rank": rank,
            "pValue": p_value,
            "benjaminiHochberg": float(min(Fraction(1), exact)),
            "benjaminiYekutieli": float(min(Fraction(1), exact * harmonic)),
        }


if __name__ == "__main__":
    document = {
        "versions": {"scipy": version("scipy")},
        "cases": [case(name, p_values) for name, p_values in CASES.items()],
        "cutoffs": list(cutoffs()),
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "false_discovery.json").write_text(text, encoding="utf-8", newline="\n")

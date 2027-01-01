"""Writes the values that TukeyTestTests compares with.

Run `uv run --locked tukey.py` in this directory. The groups are invented. Fractions give the differences between the
means, the pooled variance and the statistics. SciPy gives the p-values and the limits of the intervals from those, with
an absolute error of about 1e-11. It subtracts from one, so the integrals in studentized_range.py give the p-values that
are too small for that. The script stops if SciPy's own Tukey test disagrees, where that takes the groups.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from itertools import combinations
from math import isclose, sqrt
from pathlib import Path

from mpmath import mp
from scipy import stats
from studentized_range import DIGITS, by_range


def jump(count, multiplier, modulus, shift):
    """Whole numbers that jump about."""
    return [multiplier * i % modulus + shift for i in range(1, count + 1)]


# The groups, and the confidence level.
CASES = {
    "twoGroups": ([[1, 2, 3], [3, 4, 5]], 0.95),
    "equalSizes": ([[24, 27, 25, 28], [31, 29, 33, 30], [27, 25, 29, 28]], 0.95),
    "unequalSizes": ([jump(3, 7, 11, 40), jump(7, 5, 13, 44), jump(5, 4, 9, 52), jump(12, 7, 17, 38)], 0.99),
    "veryUnequalSizes": ([[21, 26], jump(20, 7, 23, 20), jump(6, 3, 7, 33)], 0.9),
    "oneValueInAGroup": ([[12], [15, 19, 16], [21, 25, 20, 24]], 0.95),
    "fewDegreesOfFreedom": ([[1, 4], [6, 8], [9, 15], [2, 4]], 0.5),
    "sevenGroups": ([jump(3 + g % 3, 5 + 2 * g, 19, 2 * g) for g in range(7)], 0.95),
    "smallTail": ([jump(9, 4, 11, 0), jump(8, 3, 11, 25), jump(9, 5, 11, 28)], 0.999),
}


def get_p_value(groups, degrees, statistic):
    p = float(stats.studentized_range.sf(statistic, groups, degrees))
    if p > 1e-3:
        return p
    with mp.workdps(DIGITS):
        precise = float(by_range(groups, degrees, statistic)[1])
    check("p-value", p, precise, 1e-10)
    return precise


def check(name, ours, theirs, tolerance):
    if not isclose(ours, theirs, rel_tol=1e-9, abs_tol=tolerance):
        raise ValueError(f"{name}: {ours!r}, but the check gives {theirs!r}")


def case(name, groups, level):
    count = len(groups)
    means = [Fraction(sum(g), len(g)) for g in groups]
    degrees = sum(map(len, groups)) - count
    variance = Fraction(sum((v - m) ** 2 for g, m in zip(groups, means, strict=True) for v in g)) / degrees
    limit = float(stats.studentized_range.ppf(level, count, degrees))
    # SciPy's test needs two values in each group.
    theirs = stats.tukey_hsd(*groups) if min(map(len, groups)) > 1 else None
    interval = theirs.confidence_interval(level) if theirs else None
    comparisons = []
    for i, j in combinations(range(count), 2):
        difference = means[i] - means[j]
        # The square of the standard error of the difference, and of the studentized range.
        square = variance * (Fraction(1, len(groups[i])) + Fraction(1, len(groups[j])))
        p = get_p_value(count, degrees, sqrt(2 * difference**2 / square))
        width = limit * sqrt(square / 2)
        low, high = float(difference) - width, float(difference) + width
        if theirs:
            check(name, p, theirs.pvalue[i, j], 1e-10)
            check(name, low, interval.low[i, j], 1e-9 * width)
            check(name, high, interval.high[i, j], 1e-9 * width)
        comparisons.append(
            {
                "first": i,
                "second": j,
                "difference": float(difference),
                "standardError": sqrt(square),
                "pValue": p,
                "lower": low,
                "upper": high,
            }
        )
    return {
        "name": name,
        "groups": groups,
        "level": level,
        "degreesOfFreedom": degrees,
        "pooledVariance": float(variance),
        "comparisons": comparisons,
    }


if __name__ == "__main__":
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "cases": [case(name, groups, level) for name, (groups, level) in CASES.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("tukey.json").write_text(text, encoding="utf-8", newline="\n")

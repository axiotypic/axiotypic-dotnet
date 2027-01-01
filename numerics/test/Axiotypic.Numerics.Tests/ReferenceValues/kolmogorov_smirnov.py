"""Writes the values that KolmogorovSmirnovTestTests compares with.

Run `uv run --locked kolmogorov_smirnov.py` in this directory. The samples are invented. Fractions give each statistic
and exact p-value, from whole-number counts of the ways to share out the pooled values. mpmath gives the large-sample
approximation to 50 digits. The script stops if a list of every way disagrees for a small case, or if SciPy disagrees
about the statistic, the exact p-value of samples without ties or the approximation.
"""

import json
from collections import Counter
from fractions import Fraction
from importlib.metadata import version
from itertools import combinations
from math import comb, isclose
from pathlib import Path

import mpmath
from scipy import special, stats

mpmath.mp.dps = 50


def jump(count, multiplier, modulus, shift=0):
    """Whole numbers that jump about, with ties when the modulus is small."""
    return [multiplier * i % modulus + shift for i in range(1, count + 1)]


CASES = {
    "separated": ([1, 2], [3, 4]),
    "oneEach": ([1], [2]),
    "interleaved": ([1, 4, 5, 8], [2, 3, 6, 7]),
    "unequalSizes": ([1, 2, 6, 9, 10], [3, 4, 5, 7, 8, 11, 12, 13]),
    # The gap is the same size at 2, where the first sample leads, and at 5, where the second does.
    "equalMaxima": ([1, 2, 7, 8], [3, 4, 5, 6]),
    "tiedAcrossSamples": ([1, 2, 2, 4], [2, 3, 3, 4, 5, 5, 5]),
    "tiedShift": ([1, 1, 1, 2, 2], [2, 2, 2, 3, 3]),
    "tiedInOneSample": ([1, 1, 1, 4], [2, 3, 5, 6, 7]),
    "identical": ([3, 1, 2, 2], [2, 3, 2, 1]),
    "allEqual": ([5, 5, 5], [5, 5]),
    # The one-sided p-value is exactly 1/20 and the two-sided one is 1/10.
    "threeEach": ([1, 2, 3], [4, 5, 6]),
    # The last sizes with fewer than 2**53 ways to share out the values, and the first with more.
    "mostCounted": (jump(28, 7, 101), jump(28, 9, 103, 15)),
    "fewestNotCounted": (jump(29, 7, 101), jump(29, 9, 103, 15)),
    "fewestNotCountedTail": (list(range(29)), list(range(29, 58))),
    "untied": ([3 * v for v in jump(60, 7, 101)], [3 * v + 1 for v in jump(85, 11, 131, 12)]),
    "multipleSizes": ([3 * v for v in jump(40, 7, 101)], [3 * v + 1 for v in jump(120, 11, 131, -20)]),
    "manyTies": (jump(90, 3, 5), jump(70, 2, 7)),
    "smallTail": (jump(150, 1, 151), jump(170, 1, 171, 140)),
    "smallestTail": (jump(400, 1, 401), jump(420, 1, 421, 330)),
    "subnormal": (list(range(530)), list(range(530, 1060))),
    "belowTheSmallestDouble": (list(range(600)), list(range(600, 1200))),
}  # fmt: skip

ALTERNATIVES = {"twoSided": "two-sided", "greater": "greater", "less": "less"}


def directed(gap, alternative):
    return abs(gap) if alternative == "twoSided" else gap if alternative == "greater" else -gap


def largest_gap(x, y, alternative):
    """The largest gap times both sample sizes, with its sign, and the smallest value where it occurs."""
    best, location = 0, None
    for value in sorted({*x, *y}):
        gap = sum(v <= value for v in x) * len(y) - sum(v <= value for v in y) * len(x)
        if directed(gap, alternative) > abs(best):
            best, location = gap, value
    return best, location


def exact(x, y, alternative):
    """Counts the ways to share out the values, one group of equal values at a time."""
    limit = abs(largest_gap(x, y, alternative)[0])
    if limit == 0:
        return Fraction(1)
    small, seen = {0: 1}, 0
    for _, size in sorted(Counter(x + y).items()):
        seen += size
        following = Counter()
        for i, ways in small.items():
            for taken in range(max(0, len(x) - i - (len(x) + len(y) - seen)), min(size, len(x) - i) + 1):
                gap = (i + taken) * len(y) - (seen - i - taken) * len(x)
                if directed(gap, alternative) < limit:
                    following[i + taken] += ways * comb(size, taken)
        small = following
    total = comb(len(x) + len(y), len(x))
    return Fraction(total - small.get(len(x), 0), total)


def enumerated(x, y, alternative):
    pooled = x + y
    limit = abs(largest_gap(x, y, alternative)[0])
    found = 0
    for chosen in combinations(range(len(pooled)), len(x)):
        first = [pooled[i] for i in chosen]
        second = [v for i, v in enumerate(pooled) if i not in chosen]
        found += abs(largest_gap(first, second, alternative)[0]) >= limit
    return Fraction(found, comb(len(pooled), len(x)))


def approximate(statistic, m, n, alternative):
    if statistic == 0:
        return mpmath.mpf(1)
    square = mpmath.mpf(statistic.numerator**2 * m * n) / (statistic.denominator**2 * (m + n))
    if alternative != "twoSided":
        return mpmath.exp(-2 * square)
    # The terms alternate, so the error is below the first one left out.
    terms = int(mpmath.sqrt(60 / square)) + 2
    return 2 * mpmath.fsum((-1) ** (i - 1) * mpmath.exp(-2 * i * i * square) for i in range(1, terms + 1))


def check(name, ours, theirs, tolerance):
    if not isclose(ours, theirs, rel_tol=tolerance, abs_tol=1e-300):
        raise ValueError(f"{name}: {ours!r}, but the check gives {theirs!r}")


def result(name, x, y, alternative):
    m, n = len(x), len(y)
    gap, location = largest_gap(x, y, alternative)
    statistic = Fraction(abs(gap), m * n)
    p_value = exact(x, y, alternative)
    limit = approximate(statistic, m, n, alternative)
    if m + n <= 13 and enumerated(x, y, alternative) != p_value:
        raise ValueError(f"{name}: the list of every way disagrees")
    untied = len({*x, *y}) == m + n
    theirs = stats.ks_2samp(x, y, ALTERNATIVES[alternative], method="exact" if untied else "auto")
    check(name, float(statistic), theirs.statistic, 1e-12)
    if untied:
        check(name, float(p_value), theirs.pvalue, 1e-9)
    if alternative == "twoSided" and statistic:
        root = mpmath.sqrt(mpmath.mpf(statistic.numerator**2 * m * n) / (statistic.denominator**2 * (m + n)))
        check(name, float(limit), special.kolmogorov(float(root)), 1e-9)
    return {
        "statistic": float(statistic),
        "location": location,
        "sign": (gap > 0) - (gap < 0),
        "exact": float(p_value),
        "approximate": float(limit),
    }


if __name__ == "__main__":
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "cases": [
            {"name": name, "x": x, "y": y, "hasTies": len({*x, *y}) < len(x) + len(y)}
            | {alternative: result(name, x, y, alternative) for alternative in ALTERNATIVES}
            for name, (x, y) in CASES.items()
        ],
    }
    text = json.dumps(document, allow_nan=False).replace('{"name"', '\n{"name"') + "\n"
    (Path(__file__).parent / "kolmogorov_smirnov.json").write_text(text, encoding="utf-8", newline="\n")

"""Writes the values that KruskalWallisTestTests compares with.

Run `uv run --locked kruskal_wallis.py` in this directory. Fractions give the statistic from the ranks and the usual
correction for ties, and mpmath gives the tail of the chi-squared distribution to 50 digits. The script stops if SciPy
disagrees.
"""

import json
from collections import Counter
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import mpmath
from scipy import stats

mpmath.mp.dps = 50


def spread(count, multiplier, modulus, shift):
    """Whole numbers that jump about, with ties when the modulus is small."""
    return [multiplier * i % modulus + shift for i in range(1, count + 1)]


CASES = {
    "separated": [[1, 2], [3, 4], [5, 6]],
    "tied": [[1, 2], [2, 3], [3, 4]],
    "documentation": [[27, 31, 29, 35, 30], [33, 38, 36, 40, 35, 41], [25, 28, 24, 30, 26]],
    "unequalSizes": [spread(8, 37, 101, 0), spread(21, 29, 97, 20), spread(13, 41, 89, 5), spread(34, 17, 83, 12)],
    "manyTies": [spread(12, 3, 5, 0), spread(25, 2, 5, 1), spread(9, 1, 5, 0)],
    "twoSamples": [spread(15, 7, 31, 0), spread(40, 11, 43, 6)],
    "sixSamples": [spread(6 + 5 * g, 13 + 2 * g, 61, 4 * g) for g in range(6)],
    "smallTail": [spread(60, 37, 101, 0), spread(45, 29, 97, 90), spread(80, 41, 89, 170)],
    "oneValueInASample": [[4], spread(20, 7, 23, 0), spread(11, 5, 13, 3)],
}


def case(name, samples):
    values = sorted(v for sample in samples for v in sample)
    count = len(values)
    copies = Counter(values)
    first = {v: values.index(v) + 1 for v in copies}
    ranks = {v: Fraction(2 * first[v] + copies[v] - 1, 2) for v in copies}
    sums = [sum(ranks[v] for v in sample) for sample in samples]
    squares = sum(s * s / len(sample) for s, sample in zip(sums, samples, strict=True))
    uncorrected = Fraction(12, count * (count + 1)) * squares - 3 * (count + 1)
    statistic = uncorrected / (1 - Fraction(sum(c**3 - c for c in copies.values()), count**3 - count))
    degrees = len(samples) - 1
    half = mpmath.mpf(statistic.numerator) / statistic.denominator / 2
    p_value = float(mpmath.gammainc(mpmath.mpf(degrees) / 2, half, regularized=True))
    theirs = stats.kruskal(*samples)
    for ours, other in ((float(statistic), theirs.statistic), (p_value, theirs.pvalue)):
        if not abs(ours - other) <= 1e-9 * ours:
            raise ValueError(f"{name}: {ours!r}, but SciPy gives {other!r}")
    return {
        "name": name,
        "samples": samples,
        "statistic": float(statistic),
        "degreesOfFreedom": degrees,
        "pValue": p_value,
        "smallestSampleSize": min(map(len, samples)),
    }


if __name__ == "__main__":
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "cases": [case(name, samples) for name, samples in CASES.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "kruskal_wallis.json").write_text(text, encoding="utf-8", newline="\n")

"""Writes the values that WelchTestTests compares with.

Run `uv run --locked welch_test.py` in this directory. Fractions give the statistic and the second degrees of freedom
from the formulas of Welch (1951), https://doi.org/10.1093/biomet/38.3-4.330, without rounding. mpmath gives the tail of
the F distribution to 50 digits. The script stops if SciPy disagrees.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import mpmath
from scipy import stats

mpmath.mp.dps = 50


def spread(count, multiplier, modulus, shift, scale=1):
    """Numbers that jump about. The scale is a power of two, so that a double holds each of them exactly."""
    return [(multiplier * i % modulus) * scale + shift for i in range(1, count + 1)]


CASES = {
    "threeSamples": [[6, 8, 4, 5, 3, 4], [8, 12, 9, 11, 6, 8], [13, 9, 11, 8, 7, 12]],
    "twoSamples": [[10.2, 11.5, 9.8, 12.1, 10.9], [8.9, 9.4, 10.1, 9.0]],
    "twoValuesInEachSample": [[1, 2], [4, 7], [3, 11], [5, 6]],
    "veryDifferentSizes": [[3, 9], spread(500, 37, 101, -45), spread(20, 29, 97, 10, 0.125)],
    "veryDifferentSpreads": [spread(9, 7, 31, 0, 2**-20), spread(12, 11, 43, 0, 2**-6), spread(7, 5, 13, -30, 8)],
    "smallPreciseSample": [[0, 2**-20], spread(400, 41, 89, -40), spread(300, 17, 83, -35)],
    "sixSamples": [spread(6 + 5 * g, 13 + 2 * g, 61, g, 1 + g) for g in range(6)],
    "smallTail": [spread(60, 37, 101, 0), spread(45, 29, 97, 90), spread(80, 41, 89, 170)],
    "nearlyEqualMeans": [spread(10, 3, 11, 0), spread(10, 7, 11, 0.0625), spread(21, 5, 22, -5.5)],
}


def case(name, samples):
    exact = [[Fraction(v) for v in sample] for sample in samples]
    k = len(exact)
    sizes = [len(sample) for sample in exact]
    means = [sum(sample) / n for sample, n in zip(exact, sizes, strict=True)]
    variances = [sum((v - m) ** 2 for v in sample) / (len(sample) - 1) for sample, m in zip(exact, means, strict=True)]
    weights = [n / v for n, v in zip(sizes, variances, strict=True)]
    total = sum(weights)
    center = sum(w * m for w, m in zip(weights, means, strict=True)) / total
    rest = sum((1 - w / total) ** 2 / (n - 1) for w, n in zip(weights, sizes, strict=True))
    between = sum(w * (m - center) ** 2 for w, m in zip(weights, means, strict=True)) / (k - 1)
    statistic = between / (1 + Fraction(2 * (k - 2), k * k - 1) * rest)
    denominator = (k * k - 1) / (3 * rest)

    f = mpmath.mpf(statistic.numerator) / statistic.denominator
    d = mpmath.mpf(denominator.numerator) / denominator.denominator
    p_value = float(mpmath.betainc(d / 2, mpmath.mpf(k - 1) / 2, 0, d / (d + (k - 1) * f), regularized=True))
    theirs = stats.f_oneway(*samples, equal_var=False)
    for ours, other in ((float(statistic), theirs.statistic), (p_value, theirs.pvalue)):
        if not abs(ours - other) <= 1e-9 * ours:
            raise ValueError(f"{name}: {ours!r}, but SciPy gives {other!r}")
    return {
        "name": name,
        "samples": samples,
        "statistic": float(statistic),
        "numeratorDegreesOfFreedom": k - 1,
        "denominatorDegreesOfFreedom": float(denominator),
        "pValue": p_value,
    }


if __name__ == "__main__":
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "cases": [case(name, samples) for name, samples in CASES.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "welch_test.json").write_text(text, encoding="utf-8", newline="\n")

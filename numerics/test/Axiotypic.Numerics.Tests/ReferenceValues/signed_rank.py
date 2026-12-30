"""Writes the values that WilcoxonSignedRankTestTests compares with.

Run `uv run --locked signed_rank.py` in this directory. Whole numbers count the ways to choose the signs, and mpmath
gives the normal approximation to 50 digits. The script stops if SciPy disagrees where its method is the same. SciPy's
exact method allows for no ties, so its permutation test checks small samples with ties.
"""

import json
from collections import Counter
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

import mpmath
import numpy as np
from scipy import stats

mpmath.mp.dps = 50


def scattered(count, multiplier, modulus, shift):
    """Whole numbers that jump about, with ties when the modulus is small."""
    return [multiplier * i % modulus - shift for i in range(1, count + 1)]


# Whole differences, so that a tie is exact.
CASES = {
    "threePositive": [1, 2, 3],
    "zeroAndTie": [0, 1, -1, 2],
    "oneDifference": [-4],
    "equalSums": [1, -2, -3, 4],
    "smallTies": [3, -1, 4, 1, -5, 9, 2, 6, 5, -3, 5],
    "noTies": [(-1 if i % 3 == 0 else 1) * i for i in range(1, 31)],
    "ties": scattered(40, 7, 23, 8),
    "zerosAndTies": scattered(60, 11, 19, 7),
    "fifty": [(-1 if i % 5 < 2 else 1) * i for i in range(1, 51)],
    "allPositive": list(range(1, 101)),
    "twoHundred": [(-1 if i * i % 7 < 3 else 1) * i for i in range(1, 201)],
    "twoHundredAndOne": [(-1 if i * i % 7 < 3 else 1) * i for i in range(1, 202)],
    "fiveHundredWithTies": scattered(500, 37, 101, 45),
}  # fmt: skip


def doubled_ranks(differences):
    """Twice the mean ranks, which are whole numbers."""
    sizes = [abs(d) for d in differences]
    return [2 * sum(s < size for s in sizes) + sizes.count(size) + 1 for size in sizes]


def exact_tail(ranks, limit):
    ways = [1] + [0] * sum(ranks)
    for rank in ranks:
        ways = [w + (ways[i - rank] if i >= rank else 0) for i, w in enumerate(ways)]
    return Fraction(sum(ways[: limit + 1]), 2 ** len(ranks))


def normal_tail(sizes, ranks, limit, correction):
    count = len(ranks)
    ties = sum(t**3 - t for t in Counter(sizes).values())
    variance = Fraction(count * (count + 1) * (2 * count + 1), 24) - Fraction(ties, 48)
    distance = Fraction(limit, 2) - Fraction(sum(ranks), 4) + (Fraction(1, 2) if correction else 0)
    return mpmath.ncdf(mpmath.mpf(distance.numerator) / distance.denominator
                       / mpmath.sqrt(mpmath.mpf(variance.numerator) / variance.denominator))  # fmt: skip


def case(name, differences):
    kept = [d for d in differences if d != 0]
    ranks = doubled_ranks(kept)
    positive = sum(r for r, d in zip(ranks, kept, strict=True) if d > 0)
    negative = sum(ranks) - positive
    limits = {"greater": negative, "less": positive, "two-sided": min(positive, negative)}
    values = {"exact": {}, "corrected": {}, "uncorrected": {}}
    for alternative, limit in limits.items():
        tails = {
            "exact": exact_tail(ranks, limit),
            "corrected": normal_tail([abs(d) for d in kept], ranks, limit, True),
            "uncorrected": normal_tail([abs(d) for d in kept], ranks, limit, False),
        }
        for method, tail in tails.items():
            values[method][alternative] = float(min(1, 2 * tail) if alternative == "two-sided" else tail)

    has_ties = len({abs(d) for d in kept}) < len(kept)
    array = np.array(kept, dtype=float)
    checks = {
        "corrected": {"method": "asymptotic", "correction": True},
        "uncorrected": {"method": "asymptotic", "correction": False},
    }
    if not has_ties:
        checks["exact"] = {"method": "exact"}
    elif len(kept) <= 13:
        checks["exact"] = {"method": stats.PermutationMethod(n_resamples=2**14)}
    for method, options in checks.items():
        for alternative, ours in values[method].items():
            theirs = stats.wilcoxon(array, alternative=alternative, **options).pvalue
            # SciPy subtracts some exact tails from 1, which loses the digits of a small one.
            if not abs(ours - theirs) <= 1e-9 * ours + (1e-14 if method == "exact" else 0):
                raise ValueError(f"{name}, {method}, {alternative}: {ours!r}, but SciPy gives {theirs!r}")
    return {
        "name": name,
        "differences": differences,
        "nonzeroCount": len(kept),
        "positiveRankSum": positive / 2,
        "negativeRankSum": negative / 2,
        **values,
    }


if __name__ == "__main__":
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "cases": [case(name, differences) for name, differences in CASES.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "signed_rank.json").write_text(text, encoding="utf-8", newline="\n")

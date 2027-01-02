"""Writes the values that WilcoxonSignedRankTestReferenceTests compares with.

Run `uv run --locked signed_ranks.py` in this directory. All samples are synthetic. An exact p-value is a fraction of
two whole numbers until the last step rounds it to a double. The numerator counts assignments of the signs, so tied
differences need no special case. Up to LISTED differences, the script lists every assignment. It counts all samples a
second way, by adding one difference at a time, and stops if the two counts or SciPy disagree.
"""

import json
from collections import Counter
from fractions import Fraction
from importlib.metadata import version
from itertools import product
from math import inf
from pathlib import Path

from mpmath import erfc, mp, mpf, sqrt
from scipy import stats

mp.dps = 50

LISTED = 14

# Every assignment of these is counted. A dictionary gives the values (i * multiplier) % modulus + offset for i from 0.
# Two samples give the differences between their pairs, the first minus the second.
EXACT = {
    "three gains": [1, 2, 3],
    "a zero and a tie": [0, 1, -1, 2],
    "one difference": [-2.5],
    "all zero": [0, 0, 0],
    "all equal": [3, 3, 3, 3, 3],
    "equal sizes of both signs": [2, -2, 2, 2, -2, 2],
    "an outlier that only counts as largest": [0.5, -1.25, 2.75, 1000000.0, -0.25, 1.5],
    "equal rank sums": [1, -2, -3, 4],
    "ties in several sizes": [1, 1, -1, 2, -2, 3, 3, 3, -3, 5, 0, 8, 8],
    "no ties": [1.1, -2.7, 3.9, 4.2, -0.8, 7.3, 9.9, 12.4, 6.5, -5.5, 8.25, 10.5],
    "pairs": ([125, 130, 118, 140, 136, 128, 122, 133], [118, 127, 120, 131, 136, 123, 118, 122]),
    "median of zero": [-1] * 12 + [0] + [5] * 12,
    # The largest number of differences for which every count of assignments fits in a double without rounding.
    "53 differences without ties": {"count": 53, "multiplier": 17, "modulus": 59, "offset": -19.25},
    "53 differences with ties": {"count": 53, "multiplier": 3, "modulus": 11, "offset": -3.5},
    "54 differences with ties": {"count": 54, "multiplier": 3, "modulus": 11, "offset": -3.5},
    "200 pairs with ties": (
        {"count": 200, "multiplier": 37, "modulus": 83, "offset": 5},
        {"count": 200, "multiplier": 53, "modulus": 79, "offset": 0},
    ),
    "500 differences without ties": {"count": 500, "multiplier": 211, "modulus": 1009, "offset": -460.25},
    "500 differences with ties": {"count": 500, "multiplier": 7, "modulus": 40, "offset": -17.5},
    "500 gains": {"count": 500, "multiplier": 1, "modulus": 1000, "offset": 1},
    # The zeros do not count toward the limit.
    "500 differences and 50 zeros": {"count": 550, "multiplier": 1, "modulus": 11, "offset": -4},
}

# These have too many differences for the exact calculation.
LARGE = {
    "just beyond the limit": {"count": 501, "multiplier": 211, "modulus": 1009, "offset": -460.25},
    "60000 differences with ties": {"count": 60000, "multiplier": 7919, "modulus": 1009, "offset": -500},
    "20000 pairs": (
        {"count": 20000, "multiplier": 12347, "modulus": 100003, "offset": 900},
        {"count": 20000, "multiplier": 45677, "modulus": 100019, "offset": 0},
    ),
    "a very small tail": {"count": 5000, "multiplier": 389, "modulus": 1009, "offset": -350},
}


def values(sample):
    if isinstance(sample, list):
        return sample
    return [(i * sample["multiplier"]) % sample["modulus"] + sample["offset"] for i in range(sample["count"])]


def differences(sample):
    if isinstance(sample, tuple):
        # These are whole numbers, so nothing rounds.
        x, y = values(sample[0]), values(sample[1])
        return [a - b for a, b in zip(x, y, strict=True)]
    return values(sample)


def doubled_ranks(sizes, ties):
    """Twice the average rank of each size, which is a whole number."""
    ranks = {}
    below = 0
    for size in sorted(ties):
        ranks[size] = 2 * below + ties[size] + 1
        below += ties[size]
    return [ranks[size] for size in sizes]


def list_assignments(ranks):
    """The number of assignments with each doubled sum of positive ranks, from a list of all of them."""
    return Counter(
        sum(rank for rank, positive in zip(ranks, signs, strict=True) if positive)
        for signs in product([False, True], repeat=len(ranks))
    )


def count_assignments(ranks):
    """The same numbers, from adding one difference at a time.

    One whole number holds all the counts. Each has its own block of bytes, wide enough for the largest, and a positive
    sign moves every block up by the doubled rank.
    """
    width = len(ranks) // 8 + 1
    packed = 1
    for rank in ranks:
        packed += packed << (8 * width * rank)
    data = packed.to_bytes((packed.bit_length() + 7) // 8 + width, "little")
    blocks = range(0, len(data) - width + 1, width)
    return {i // width: count for i in blocks if (count := int.from_bytes(data[i : i + width], "little"))}


def exact(ranks, observed):
    """The p-values, from the assignments that give as extreme a sum of positive ranks."""
    ways = count_assignments(ranks)
    total = 2 ** len(ranks)
    if sum(ways.values()) != total:
        raise ValueError("The assignments do not add up.")
    if len(ranks) <= LISTED and ways != list_assignments(ranks):
        raise ValueError("The two counts of the assignments differ.")
    less = Fraction(sum(w for k, w in ways.items() if k <= observed), total)
    greater = Fraction(sum(w for k, w in ways.items() if k >= observed), total)
    both = min(Fraction(1), 2 * min(less, greater))
    return {"less": float(less), "greater": float(greater), "twoSided": float(both)}


def normal(doubled_sum, n, ties, correction):
    """The p-values of the normal approximation. `correction` is the distance to take off the sum, usually 0 or 1/2."""
    if n == 0:
        # Only a sum of zero is possible.
        return {"less": 1.0, "greater": 1.0, "twoSided": 1.0}
    variance = Fraction(n * (n + 1) * (2 * n + 1), 24) - Fraction(sum(t**3 - t for t in ties), 48)
    difference = Fraction(doubled_sum, 2) - Fraction(n * (n + 1), 4)
    deviation = sqrt(mpf(variance.numerator) / variance.denominator)

    def tail(distance):
        return erfc((mpf(distance.numerator) / distance.denominator - correction) / deviation / sqrt(2)) / 2

    return {
        "less": float(tail(-difference)),
        "greater": float(tail(difference)),
        "twoSided": float(min(mpf(1), 2 * tail(abs(difference)))),
    }


ALTERNATIVES = {"less": "less", "greater": "greater", "twoSided": "two-sided"}


def check(ours, theirs, name, tolerance):
    if not abs(ours - theirs) <= tolerance * ours:
        raise ValueError(f"{name}: {ours!r}, but SciPy gives {theirs!r}")


def case(name, sample, is_exact):
    every = differences(sample)
    kept = [d for d in every if d != 0]
    sizes = [abs(d) for d in kept]
    ties = Counter(sizes)
    ranks = doubled_ranks(sizes, ties)
    positive = sum(rank for rank, d in zip(ranks, kept, strict=True) if d > 0)
    negative = sum(rank for rank, d in zip(ranks, kept, strict=True) if d < 0)
    result = {"name": name}
    result |= {"x": sample[0], "y": sample[1]} if isinstance(sample, tuple) else {"differences": sample}
    result |= {
        "positive": positive / 2,
        "negative": negative / 2,
        "withCorrection": normal(positive, len(kept), ties.values(), mpf(1) / 2),
        "withoutCorrection": normal(positive, len(kept), ties.values(), 0),
    }
    if is_exact:
        result["exact"] = exact(ranks, positive)

    for key, alternative in ALTERNATIVES.items():
        # SciPy divides zero by zero if there is nothing but zeros.
        if not kept:
            continue
        for kind, correction in (("withCorrection", True), ("withoutCorrection", False)):
            theirs = stats.wilcoxon(every, correction=correction, alternative=alternative, method="asymptotic")
            check(result[kind][key], theirs.pvalue, f"{name}, {kind}, {key}", 1e-11)
            # SciPy gives the smaller sum for a two-sided test.
            ours = min(positive, negative) if key == "twoSided" else positive
            if theirs.statistic != ours / 2:
                raise ValueError(f"{name}: the rank sum is {ours / 2}, but SciPy gives {theirs.statistic}")
        if is_exact:
            # SciPy's exact calculation ignores ties. Its permutation test lists every assignment.
            if len(ties) == len(kept):
                # SciPy subtracts from one for a tail above the mean, which loses a small one. Changing every sign gives
                # the same tail below the mean.
                swapped = {"less": "greater", "greater": "less"}
                above = positive > negative
                oriented = [-d for d in kept] if above else kept
                direction = swapped.get(alternative, alternative) if above else alternative
                theirs = stats.wilcoxon(oriented, alternative=direction, method="exact").pvalue
            elif len(kept) <= LISTED:
                listed = stats.PermutationMethod(n_resamples=inf)
                theirs = stats.wilcoxon(kept, alternative=alternative, method=listed).pvalue
            else:
                continue
            check(result["exact"][key], theirs, f"{name}, exact, {key}", 1e-11)
    return result


if __name__ == "__main__":
    document = {
        "versions": {"scipy": version("scipy")},
        "exact": [case(name, sample, True) for name, sample in EXACT.items()],
        "large": [case(name, sample, False) for name, sample in LARGE.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "signed_ranks.json").write_text(text, encoding="utf-8", newline="\n")

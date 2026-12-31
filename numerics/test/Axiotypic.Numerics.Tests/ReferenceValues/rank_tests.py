"""Writes the values that MannWhitneyTestReferenceTests compares with.

Run `uv run --locked rank_tests.py` in this directory. All samples are synthetic. An exact p-value is a fraction of two
whole numbers until the last step rounds it to a double. The numerator counts assignments of the group labels, so tied
observations need no special case. Up to LISTED assignments, the script lists every one. It counts all samples a second
way, by adding one observation at a time, and stops if the two counts or SciPy disagree.
"""

import json
from collections import Counter
from fractions import Fraction
from importlib.metadata import version
from itertools import combinations
from math import comb, inf
from pathlib import Path

from mpmath import erfc, mp, mpf, sqrt
from scipy import stats

mp.dps = 50

LISTED = 200_000

# Every assignment of these is counted. A dictionary gives the values (i * multiplier) % modulus + offset for i from 0.
EXACT = {
    "separated pairs": ([1, 2], [3, 4]),
    "one value each": ([2], [1]),
    "one tie": ([3], [3]),
    "all equal": ([5, 5, 5], [5, 5]),
    "ties across the samples": ([1, 2, 2, 3], [2, 3, 4]),
    "ties within the samples": ([1, 1, 4, 4, 4], [2, 2, 3, 3]),
    "two values": ([0, 0, 1, 1, 1, 1], [0, 0, 0, 0, 1]),
    "an outlier that only counts as largest": ([0.5, 1.25, 2.75, 1000000.0], [0.75, 1.5, 2.25, 2.5, 3.5]),
    "one value against many": ([9.5], [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]),
    "many values against two": ([4, 8, 1, 7, 3, 7, 9, 12, 5, 6, 11], [2, 7]),
    "unequal sizes with ties": ([2, 3, 3], [0, 0, 1, 1, 1, 2, 2, 0, 1, 3, 1, 0]),
    "no ties": ([1.1, 2.7, 3.9, 4.2, 6.8, 7.3, 9.9, 12.4], [0.3, 1.9, 2.2, 3.1, 4.4, 5.6, 5.9, 8.8, 10.1]),
    # Both medians are 20.
    "equal medians": ([19] * 7 + [20] + [60] * 7, [5] * 7 + [20] + [21] * 7),
    # The largest number of observations for which every count of assignments fits in a double without rounding.
    "56 observations without ties": (
        {"count": 28, "multiplier": 17, "modulus": 59, "offset": 4.5},
        {"count": 28, "multiplier": 23, "modulus": 61, "offset": 0},
    ),
    "56 observations with ties": (
        {"count": 28, "multiplier": 3, "modulus": 7, "offset": 1},
        {"count": 28, "multiplier": 2, "modulus": 7, "offset": 0},
    ),
    "57 observations with ties": (
        {"count": 28, "multiplier": 3, "modulus": 7, "offset": 1},
        {"count": 29, "multiplier": 2, "modulus": 7, "offset": 0},
    ),
    "100 against 100 without ties": (
        {"count": 100, "multiplier": 37, "modulus": 211, "offset": 20.5},
        {"count": 100, "multiplier": 53, "modulus": 223, "offset": 0},
    ),
    "100 against 100 with ties": (
        {"count": 100, "multiplier": 5, "modulus": 12, "offset": 0},
        {"count": 100, "multiplier": 7, "modulus": 11, "offset": 1},
    ),
    "100 below 100": (
        {"count": 100, "multiplier": 1, "modulus": 1000, "offset": 0},
        {"count": 100, "multiplier": 1, "modulus": 1000, "offset": 100},
    ),
    "250 against 40 with ties": (
        {"count": 250, "multiplier": 11, "modulus": 97, "offset": 0},
        {"count": 40, "multiplier": 31, "modulus": 101, "offset": 18},
    ),
    "6 against 1666 with ties": (
        {"count": 6, "multiplier": 77, "modulus": 499, "offset": 400},
        {"count": 1666, "multiplier": 13, "modulus": 503, "offset": 0},
    ),
    "10000 against 1": (
        {"count": 10000, "multiplier": 3, "modulus": 10007, "offset": 0},
        {"count": 1, "multiplier": 1, "modulus": 2, "offset": 25},
    ),
}

# These have too many pairs for the exact calculation.
LARGE = {
    "just beyond the limit": (
        {"count": 101, "multiplier": 37, "modulus": 211, "offset": 20.5},
        {"count": 100, "multiplier": 53, "modulus": 223, "offset": 0},
    ),
    "60000 against 45000 with ties": (
        {"count": 60000, "multiplier": 7919, "modulus": 1009, "offset": 3},
        {"count": 45000, "multiplier": 6271, "modulus": 1013, "offset": 0},
    ),
    "20000 against 30000 without ties": (
        {"count": 20000, "multiplier": 12347, "modulus": 100003, "offset": 1500.5},
        {"count": 30000, "multiplier": 45677, "modulus": 100019, "offset": 0},
    ),
    "a very small tail": (
        {"count": 5000, "multiplier": 389, "modulus": 1009, "offset": 180},
        {"count": 4000, "multiplier": 401, "modulus": 1013, "offset": 0},
    ),
}


def values(sample):
    if isinstance(sample, list):
        return sample
    return [(i * sample["multiplier"]) % sample["modulus"] + sample["offset"] for i in range(sample["count"])]


def doubled_ranks(pooled, ties):
    """Twice the average rank of each value, which is a whole number."""
    ranks = {}
    below = 0
    for value in sorted(ties):
        ranks[value] = 2 * below + ties[value] + 1
        below += ties[value]
    return [ranks[value] for value in pooled]


def list_assignments(ranks, size):
    """The number of assignments with each doubled sum of ranks, from a list of all of them."""
    return Counter(sum(chosen) for chosen in combinations(ranks, size))


def count_assignments(ranks, size):
    """The same numbers, from adding one observation at a time.

    One whole number holds all the counts for a given number of chosen observations. Each count has its own block of
    bytes, wide enough for the largest, and choosing an observation moves every block up by its doubled rank.
    """
    width = comb(len(ranks), size).bit_length() // 8 + 1
    packed = [1] + [0] * size
    for rank in ranks:
        for chosen in range(size, 0, -1):
            packed[chosen] += packed[chosen - 1] << (8 * width * rank)
    data = packed[size].to_bytes((packed[size].bit_length() + 7) // 8 + width, "little")
    blocks = range(0, len(data) - width + 1, width)
    return {i // width: count for i in blocks if (count := int.from_bytes(data[i : i + width], "little"))}


def exact(ranks, size):
    """The p-values, from the assignments that give the first sample as extreme a sum of ranks."""
    # Count for the smaller sample. Its sum of ranks is large when the other one is small.
    smaller = min(size, len(ranks) - size)
    swapped = smaller != size
    ways = count_assignments(ranks, smaller)
    total = comb(len(ranks), smaller)
    if sum(ways.values()) != total:
        raise ValueError("The assignments do not add up.")
    if total <= LISTED and ways != list_assignments(ranks, smaller):
        raise ValueError("The two counts of the assignments differ.")
    observed = sum(ranks[size:]) if swapped else sum(ranks[:size])
    less = Fraction(sum(w for k, w in ways.items() if k <= observed), total)
    greater = Fraction(sum(w for k, w in ways.items() if k >= observed), total)
    if swapped:
        less, greater = greater, less
    both = min(Fraction(1), 2 * min(less, greater))
    return {"less": float(less), "greater": float(greater), "twoSided": float(both)}


def normal(doubled_u, n1, n2, ties, correction):
    """The p-values of the normal approximation. `correction` is the distance to take off U, usually 0 or 1/2."""
    n = n1 + n2
    variance = Fraction(n1 * n2, 12) * (n + 1 - Fraction(sum(t**3 - t for t in ties), n * (n - 1)))
    difference = Fraction(doubled_u - n1 * n2, 2)
    if variance == 0:
        # Only one value of U is possible.
        return {"less": 1.0, "greater": 1.0, "twoSided": 1.0}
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


def case(name, first, second, is_exact):
    x, y = values(first), values(second)
    n1, n2 = len(x), len(y)
    pooled = x + y
    ties = Counter(pooled)
    ranks = doubled_ranks(pooled, ties)
    doubled_u = sum(ranks[:n1]) - n1 * (n1 + 1)
    result = {
        "name": name,
        "x": first,
        "y": second,
        "u": doubled_u / 2,
        "withCorrection": normal(doubled_u, n1, n2, ties.values(), mpf(1) / 2),
        "withoutCorrection": normal(doubled_u, n1, n2, ties.values(), 0),
    }
    for key, alternative in ALTERNATIVES.items():
        # SciPy divides zero by zero if all the values are equal.
        if len(ties) == 1:
            continue
        for kind, continuity in (("withCorrection", True), ("withoutCorrection", False)):
            theirs = stats.mannwhitneyu(x, y, continuity, alternative, method="asymptotic")
            check(result[kind][key], theirs.pvalue, f"{name}, {kind}, {key}", 1e-11)
            if theirs.statistic != result["u"]:
                raise ValueError(f"{name}: U is {result['u']}, but SciPy gives {theirs.statistic}")

    if is_exact:
        result["exact"] = exact(ranks, n1)
        for key, alternative in ALTERNATIVES.items():
            # SciPy's exact calculation ignores ties. Its permutation test lists every assignment, and needs two values
            # in each sample.
            if len(ties) == len(pooled):
                theirs = stats.mannwhitneyu(x, y, alternative=alternative, method="exact").pvalue
            elif min(n1, n2) > 1 and comb(n1 + n2, n1) <= LISTED:
                every = stats.PermutationMethod(n_resamples=inf)
                theirs = stats.mannwhitneyu(x, y, alternative=alternative, method=every).pvalue
            else:
                continue
            check(result["exact"][key], theirs, f"{name}, exact, {key}", 1e-11)
    return result


if __name__ == "__main__":
    document = {
        "versions": {"scipy": version("scipy")},
        "exact": [case(name, x, y, True) for name, (x, y) in EXACT.items()],
        "large": [case(name, x, y, False) for name, (x, y) in LARGE.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "rank_tests.json").write_text(text, encoding="utf-8", newline="\n")

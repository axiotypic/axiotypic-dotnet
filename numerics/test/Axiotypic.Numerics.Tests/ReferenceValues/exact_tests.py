"""Writes the values that ExactTableTests and BinomialTestTests compare with.

Run `uv run --locked exact_tests.py` in this directory. Every probability is a fraction of two whole numbers until the
last step rounds it to a double, so a tie between two counts is exact. The script stops if SciPy disagrees.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from math import comb
from pathlib import Path

from scipy import stats

# The four counts of a table, by row.
FISHER = [
    # Fisher's tea taster, who named three of the four cups in each group. R's documentation of fisher.test has it.
    (3, 1, 1, 3),
    # The plan gives this table's probabilities, 10, 80, 140 and 56 over 286.
    (3, 2, 7, 1),
    # The p-value of complete separation is 1/20 on one side.
    (3, 0, 0, 3),
    (0, 7, 9, 2), (12, 5, 29, 2), (8, 2, 1, 5), (1, 9, 11, 3), (20, 10, 10, 20), (0, 5, 0, 8), (5, 0, 8, 0),
    # Here two counts on opposite sides of the mean are exactly as likely, although the distribution leans to one side.
    # The number of ways fits in 128 bits for the first four and not for the others.
    (2, 2, 2, 9), (0, 4, 4, 7), (1, 13, 10, 7), (9, 5, 2, 15),
    (19, 53, 30, 45), (29, 43, 20, 55), (12, 40, 28, 79), (14, 38, 26, 81), (13, 36, 35, 83),
    # Two totals are equal, so every count is exactly as likely as the one opposite.
    (30, 45, 45, 30), (40, 60, 30, 70), (75, 75, 90, 60),
    (309, 191, 319, 281), (100, 900, 60, 940), (500, 500, 380, 620), (2, 2998, 15, 2985), (900, 100, 940, 60),
    (1000, 1001, 1001, 998), (1500, 10, 1400, 90), (0, 400, 400, 0), (200, 1800, 300, 1700),
]  # fmt: skip

# Pairs in the first row and second column, and in the second row and first column.
MCNEMAR = [
    (28, 20), (20, 28), (0, 0), (1, 0), (0, 1), (0, 5), (6, 0), (4, 4), (4, 5), (5, 4), (13, 2), (60, 60), (61, 60),
    (90, 45), (600, 500), (700, 300), (1200, 1300),
]  # fmt: skip

# Successes, trials, and the numerator and denominator of the probability to test.
BINOMIAL = [
    (3, 4, 1, 4), (1, 2, 1, 3), (0, 2, 1, 3), (7, 12, 2, 7), (0, 40, 1, 10), (40, 40, 9, 10), (13, 40, 1, 6),
    # Two counts beside each other are exactly as likely, and none is more likely.
    (132, 398, 1, 3), (133, 398, 1, 3), (39, 399, 1, 10), (119, 399, 3, 10),
    # The most likely count is zero, so there is no other side.
    (9, 60, 1, 100),
    (235, 1000, 1, 5), (165, 1000, 1, 5), (520, 1000, 1, 2), (3, 2000, 1, 100), (1000, 1500, 7, 10),
    # The upper tail is far below the spacing of doubles near 1.
    (100, 100, 1, 100), (50, 60, 1, 10), (150, 500, 1, 20), (900, 1000, 1, 2),
]  # fmt: skip

# Successes, trials and a count on the other side of the mode. The probabilities to test are the two neighboring doubles
# between which the other count stops being more likely than the observed one by more than the allowance for a tie.
CUTOFF = [(240, 1000, 180), (180, 1000, 240), (11, 50, 3), (3, 50, 11), (31, 40, 36)]
ALLOWANCE = Fraction(10_000_001, 10_000_000)


def p_values(weights, observed, ties=None):
    """The p-values from whole numbers in proportion to the probabilities, and others that settle the ties."""
    total = sum(weights.values())
    mass = weights[observed]
    ties = ties or weights
    lower = Fraction(sum(w for k, w in weights.items() if k <= observed), total)
    upper = Fraction(sum(w for k, w in weights.items() if k >= observed), total)
    ordered = Fraction(sum(w for k, w in weights.items() if ties[k] <= ties[observed]), total)
    return {
        "observed": observed,
        "support": [min(weights), max(weights)],
        "observedProbability": float(Fraction(mass, total)),
        "lower": float(lower),
        "upper": float(upper),
        "doubled": float(min(Fraction(1), 2 * min(lower, upper))),
        "probabilityOrder": float(ordered),
        "tied": sum(1 for w in ties.values() if w == ties[observed]),
    }


def fisher(a, b, c, d):
    row, column, total = a + b, a + c, a + b + c + d
    support = range(max(0, row + column - total), min(row, column) + 1)
    # The number of ways to put the first column's observations in the two rows, and the second column's.
    weights = {k: comb(column, k) * comb(total - column, row - k) for k in support}
    if sum(weights.values()) != comb(total, row):
        raise ValueError(f"The ways for {(a, b, c, d)} do not add up.")
    values = p_values(weights, a)
    for alternative, name in (("less", "lower"), ("greater", "upper"), ("two-sided", "probabilityOrder")):
        check(values[name], stats.fisher_exact([[a, b], [c, d]], alternative=alternative).pvalue, (a, b, c, d), name)
    return {"table": [a, b, c, d], **values}


def mcnemar(b, c):
    values = p_values({k: comb(b + c, k) for k in range(b + c + 1)}, b)
    if values["doubled"] != values["probabilityOrder"]:
        raise ValueError(f"The two-sided values for {(b, c)} differ.")
    if b + c > 0:
        for alternative, name in (("less", "lower"), ("greater", "upper"), ("two-sided", "probabilityOrder")):
            check(values[name], stats.binomtest(b, b + c, 0.5, alternative=alternative).pvalue, (b, c), name)
    return {"pairs": [b, c], **values}


def binomial(successes, trials, numerator, denominator):
    # The library gets the nearest double, so add up its probabilities. The fraction settles which counts are tied.
    probability = numerator / denominator
    values = p_values(
        weigh(trials, Fraction(probability)), successes, weigh(trials, Fraction(numerator, denominator))
    )
    for alternative, name in (("less", "lower"), ("greater", "upper"), ("two-sided", "probabilityOrder")):
        theirs = stats.binomtest(successes, trials, probability, alternative=alternative).pvalue
        check(values[name], theirs, (successes, trials, numerator, denominator), name)
    return {"trials": trials, "nullProbability": probability, **values}


def weigh(trials, probability):
    p, q = probability.numerator, probability.denominator - probability.numerator
    return {k: comb(trials, k) * p**k * q ** (trials - k) for k in range(trials + 1)}


def cutoff(successes, trials, other):
    def is_included(probability):
        weights = weigh(trials, Fraction(probability))
        return weights[other] <= ALLOWANCE * weights[successes]

    # Bisect until no double is left between the two.
    included, excluded = successes / trials, other / trials
    while (middle := (included + excluded) / 2) not in (included, excluded):
        included, excluded = (middle, excluded) if is_included(middle) else (included, middle)

    for probability in (included, excluded):
        weights = weigh(trials, Fraction(probability))
        # Every count within the allowance ranks with the observed one.
        limit = ALLOWANCE * weights[successes]
        ranks = {k: 0 if w <= limit else 1 for k, w in weights.items()}
        if ranks[other] != (0 if probability == included else 1):
            raise ValueError(f"The cutoff for {(successes, trials, other)} is wrong.")
        values = p_values(weights, successes, ranks)
        yield {
            "observed": successes,
            "trials": trials,
            "nullProbability": probability,
            "probabilityOrder": values["probabilityOrder"],
        }


def check(ours, theirs, case, name):
    if not abs(ours - theirs) <= 1e-9 * ours:
        raise ValueError(f"{case}, {name}: {ours!r}, but SciPy gives {theirs!r}")


if __name__ == "__main__":
    document = {
        "versions": {"scipy": version("scipy")},
        "fisher": [fisher(*t) for t in FISHER],
        "mcnemar": [mcnemar(*p) for p in MCNEMAR],
        "binomial": [binomial(*b) for b in BINOMIAL],
        "cutoff": [case for c in CUTOFF for case in cutoff(*c)],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "exact_tests.json").write_text(text, encoding="utf-8", newline="\n")

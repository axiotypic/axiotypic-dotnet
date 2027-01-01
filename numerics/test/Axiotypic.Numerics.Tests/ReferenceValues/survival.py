"""Writes the values that SurvivalCurveTests and LogRankTestTests compare with.

Run `uv run --locked survival.py` in this directory. Fractions give each Kaplan-Meier curve, its median, the sum in
Greenwood's formula and the log-rank statistic. mpmath gives square roots and p-values with 50 digits. The script stops
if SciPy disagrees about a curve, a standard error or a test of two groups, or if NumPy disagrees about a statistic.

The trial holds the weeks in remission of 42 patients in Freireich and others (1963),
https://doi.org/10.1182/blood.V21.6.699.699. The README says how the times were checked. The other times are invented.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from itertools import pairwise
from math import isclose
from pathlib import Path
from statistics import NormalDist, median

import mpmath
import numpy as np
from scipy import stats

mpmath.mp.dps = 50


def read(text):
    """Reads times. A plus sign means that the person had no event by then."""
    return [(int(word.rstrip("+")), not word.endswith("+")) for word in text.split()]


def spread(count, multiplier, modulus, period):
    """Whole numbers that jump about, with ties when the modulus is small. Every period-th person leaves early."""
    return [(multiplier * i % modulus + 1, i % period != 0) for i in range(1, count + 1)]


CASES = {
    "alternating": {"all": read("1 2+ 3 4+ 5")},
    "trial": {
        "treated": read("6 6 6 6+ 7 9+ 10 10+ 11+ 13 16 17+ 19+ 20+ 22 23 25+ 32+ 32+ 34+ 35+"),
        "placebo": read("1 1 2 2 3 4 4 5 5 8 8 8 8 11 11 12 12 15 17 22 23"),
    },
    "threeGroups": {"a": read("1 3 5"), "b": read("2 4 6"), "c": read("7 8 9")},
    # People who leave at the time of an event still count as at risk then.
    "tied": {"a": read("2 2 2+ 4 4+ 4+ 6 6"), "b": read("2 2+ 3 4 4 6+ 6+ 9")},
    # The first group has nobody left after 3.
    "runsOut": {"a": read("1 2 2 3+"), "b": read("2 4 5+ 7 9"), "c": read("3 4 6 8+ 10 11+")},
    # Both curves are exactly one half from 5 until 10. Multiplying doubles gives slightly less, then slightly more.
    "halfUntilNextEvent": {
        "below": read("1 2+ 2+ 2+ 2+ 3 3 3 3 4+ 4+ 5 5 5 10 10 11+ 12 12 12 12"),
        "above": read("1 1 1 1 1 2+ 2+ 2+ 2+ 3 3 3 3 4+ 4+ 4+ 4+ 4+ 4+ 5 10 11+ 12 12 12"),
    },
    "halfUntilTheEnd": {"all": read("3 4 7+ 9+")},
    "aboveHalf": {"all": read("3 4+ 7+ 9+")},
    "zeroTime": {"a": read("0 0+ 3 8"), "b": read("0 2 2 5+")},
    "manyPeople": {"a": spread(200, 37, 211, 3), "b": spread(150, 53, 307, 4)},
    "manyTies": {g: spread(60 + 10 * i, 7 + 2 * i, 17, 3 + i) for i, g in enumerate("abcde")},
}  # fmt: skip


def rows(people):
    """One row for each distinct event time, with the number at risk and the number of events."""
    for time in sorted({t for t, event in people if event}):
        yield time, sum(t >= time for t, _ in people), sum(t == time and event for t, event in people)


def check(name, ours, theirs, tolerance=1e-10):
    if not isclose(ours, theirs, rel_tol=tolerance, abs_tol=1e-14):
        raise ValueError(f"{name}: {ours!r}, but the check gives {theirs!r}")


def curve(name, people):
    probability, greenwood = Fraction(1), Fraction(0)
    times, at_risk, events, exact, errors = [], [], [], [], []
    for time, risk, count in rows(people):
        probability *= Fraction(risk - count, risk)
        if probability:
            greenwood += Fraction(count, risk * (risk - count))
            errors.append(float(mpmath.sqrt(to_mpf(probability**2 * greenwood))))
        else:
            errors.append(None)
        times.append(time)
        at_risk.append(risk)
        events.append(count)
        exact.append(probability)

    half = Fraction(1, 2)
    middle = next((t for t, p in zip(times, exact, strict=True) if p <= half), None)
    for (start, p), (end, _) in pairwise(zip(times, exact, strict=True)):
        if p == half:
            middle = (start + end) / 2

    if all(event for _, event in people):
        check(name, middle, median(t for t, _ in people))
    if times:
        check_curve(name, people, times, exact, errors)
    return {
        "times": times,
        "atRisk": at_risk,
        "events": events,
        "probabilities": [float(p) for p in exact],
        "standardErrors": errors,
        "median": None if middle is None else float(middle),
    }


def check_curve(name, people, times, exact, errors):
    sample = stats.CensoredData(
        uncensored=[t for t, event in people if event], right=[t for t, event in people if not event]
    )
    survival = stats.ecdf(sample).sf
    with np.errstate(all="ignore"):
        interval = survival.confidence_interval(0.01)
    width = 2 * NormalDist().inv_cdf(0.505)
    for time, p, error in zip(times, exact, errors, strict=True):
        check(name, float(p), float(survival.evaluate(time)))
        if error is not None:
            low, high = (float(side.evaluate(time)) for side in (interval.low, interval.high))
            check(name, error, (high - low) / width)


def to_mpf(fraction):
    return mpmath.mpf(fraction.numerator) / fraction.denominator


def solve(matrix, right):
    """Gaussian elimination. The matrix is positive definite, so no pivot is zero."""
    table = [[*row, value] for row, value in zip(matrix, right, strict=True)]
    size = len(table)
    for i in range(size):
        table[i] = [v / table[i][i] for v in table[i]]
        for j in range(size):
            if j != i:
                table[j] = [a - table[j][i] * b for a, b in zip(table[j], table[i], strict=True)]
    return [row[-1] for row in table]


def log_rank(name, groups):
    size = len(groups)
    everyone = [person for people in groups for person in people]
    difference = [Fraction(0)] * size
    covariance = [[Fraction(0)] * size for _ in groups]
    for time, n, d in rows(everyone):
        risk = [sum(t >= time for t, _ in people) for people in groups]
        for i, people in enumerate(groups):
            difference[i] += sum(t == time and event for t, event in people) - Fraction(d * risk[i], n)
            for j in range(size):
                if n > 1:
                    share = Fraction(risk[i], n) * ((i == j) - Fraction(risk[j], n))
                    covariance[i][j] += share * Fraction(d * (n - d), n - 1)

    # The differences add up to zero, so leave out the last group.
    short = difference[:-1]
    solution = solve([row[:-1] for row in covariance[:-1]], short)
    statistic = sum(a * b for a, b in zip(short, solution, strict=True))
    degrees = size - 1
    p_value = float(mpmath.gammainc(mpmath.mpf(degrees) / 2, to_mpf(statistic) / 2, regularized=True))

    full = np.array(difference, float)
    check(name, float(statistic), float(full @ np.linalg.pinv(np.array(covariance, float), rcond=1e-10) @ full))
    if size == 2:
        samples = [
            stats.CensoredData(uncensored=[t for t, e in people if e], right=[t for t, e in people if not e])
            for people in groups
        ]
        theirs = stats.logrank(*samples)
        check(name, float(statistic), float(theirs.statistic) ** 2)
        check(name, p_value, float(theirs.pvalue))
    return {"statistic": float(statistic), "degreesOfFreedom": degrees, "pValue": p_value}


def case(name, groups):
    return {
        "name": name,
        "groups": [
            {"name": group, "times": [t for t, _ in people], "hadEvent": [e for _, e in people]}
            | {"curve": curve(f"{name} {group}", people)}
            for group, people in groups.items()
        ],
        "logRank": log_rank(name, list(groups.values())) if len(groups) > 1 else None,
    }


if __name__ == "__main__":
    document = {
        "versions": {"mpmath": version("mpmath"), "numpy": version("numpy"), "scipy": version("scipy")},
        "cases": [case(name, groups) for name, groups in CASES.items()],
    }
    text = json.dumps(document, allow_nan=False).replace('{"name"', '\n{"name"') + "\n"
    (Path(__file__).parent / "survival.json").write_text(text, encoding="utf-8", newline="\n")

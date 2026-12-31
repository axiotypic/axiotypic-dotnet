"""Write scores.json. README.md says how to run this.

mpmath works out each score from its definition with 30 digits. The library adds up equal steps that go outward from a
peak. This script uses Gauss-Legendre integration between fixed points instead. NumPy adds up all the answer patterns of
the 15-item test.
"""

import itertools
import json
from functools import cache
from pathlib import Path

import mpmath as mp
import numpy as np

mp.mp.dps = 30

STANDARD = [(1.0, 0.0, 1.0)]

# The test of 15 items. The values are invented.
DISCRIMINATION = [0.8, 1.1, 1.4, 0.9, 1.7, 1.2, 2.0, 1.0, 1.5, 1.3, 0.7, 1.8, 1.1, 1.6, 1.2]
DIFFICULTY = [-2.0, -1.6, -1.3, -1.0, -0.7, -0.4, -0.2, 0.0, 0.2, 0.5, 0.7, 1.0, 1.3, 1.7, 2.2]


def curves(items, ability):
    """Return the chance of a yes to each item."""
    return [1 / (1 + mp.exp(-a * (ability - b))) for a, b in items]


def log_likelihood(items, answers, ability):
    total = mp.mpf(0)
    for (a, b), answer in zip(items, answers, strict=True):
        z = a * (ability - b) if answer else -a * (ability - b)
        total -= mp.log1p(mp.exp(-z))
    return total


def slope(items, answers, ability):
    return mp.fsum(a * (y - p) for (a, _), y, p in zip(items, answers, curves(items, ability), strict=True))


def information(items, ability):
    return mp.fsum(a * a * p * (1 - p) for (a, _), p in zip(items, curves(items, ability), strict=True))


def information_slope(items, ability):
    return mp.fsum(a**3 * p * (1 - p) * (1 - 2 * p) for (a, _), p in zip(items, curves(items, ability), strict=True))


def prior_density(prior, ability):
    return mp.fsum(w * mp.npdf(ability, m, s) for w, m, s in prior)


def prior_derivatives(prior, ability):
    """Return the first and second derivatives of the log of the prior."""
    parts = [(w * mp.npdf(ability, m, s), (m - ability) / s**2, s) for w, m, s in prior]
    total = mp.fsum(p for p, _, _ in parts)
    first = mp.fsum(p * d for p, d, _ in parts) / total
    second = mp.fsum(p * (d * d - 1 / s**2) for p, d, s in parts) / total - first**2
    return first, second


def highest(function, derivative, points):
    """Return the highest peak of a function, by a search of every interval between the points."""
    slopes = [derivative(x) for x in points]
    peaks = [
        mp.findroot(derivative, (points[i], points[i + 1]), solver="anderson", tol=mp.mpf(10) ** -44, maxsteps=500)
        for i in range(len(points) - 1)
        if slopes[i] > 0 >= slopes[i + 1]
    ]
    return max(peaks, key=function)


def scores(items, answers, prior, points):
    """Return the value and the error of each score. The points cover every place where a peak or much weight can be."""
    items = [(mp.mpf(a), mp.mpf(b)) for a, b in items]
    prior = [tuple(mp.mpf(x) for x in part) for part in prior]
    points = [mp.mpf(x) for x in points]

    def log_posterior(x):
        return log_likelihood(items, answers, x) + mp.log(prior_density(prior, x))

    # Dividing by the largest value keeps the integrals from being tiny, so that the check of the error means something.
    scale = max(log_posterior(x) for x in points)

    @cache
    def weight(x):
        return mp.exp(log_posterior(x) - scale)

    def integral(power):
        value, error = mp.quad(lambda x: x**power * weight(x), points, method="gauss-legendre", error=True)
        assert error < 1e-20
        assert power > 0 or value > 1e-3
        return value

    whole = integral(0)
    mean = integral(1) / whole
    variance = integral(2) / whole - mean**2
    result = {"posteriorMean": [mean, mp.sqrt(variance)]}

    mode = highest(
        log_posterior,
        lambda x: slope(items, answers, x) + prior_derivatives(prior, x)[0],
        points,
    )
    result["posteriorMode"] = [mode, 1 / mp.sqrt(information(items, mode) - prior_derivatives(prior, mode)[1])]

    weighted = highest(
        lambda x: log_likelihood(items, answers, x) + mp.log(information(items, x)) / 2,
        lambda x: slope(items, answers, x) + information_slope(items, x) / (2 * information(items, x)),
        points,
    )
    result["weightedLikelihood"] = [weighted, 1 / mp.sqrt(information(items, weighted))]

    if 0 < sum(answers) < len(answers):
        likely = highest(
            lambda x: log_likelihood(items, answers, x), lambda x: slope(items, answers, x), points
        )
        result["maximumLikelihood"] = [likely, 1 / mp.sqrt(information(items, likely))]
    return {name: [float(value) for value in pair] for name, pair in result.items()}


def case(name, items, answers, prior=None, points=None):
    prior = prior or STANDARD
    points = points or [x / 2 for x in range(-24, 25)]
    return {
        "name": name,
        "discrimination": [a for a, _ in items],
        "difficulty": [b for _, b in items],
        "answers": answers,
        "prior": [list(part) for part in prior],
        "scores": scores(items, answers, prior, points),
    }


def averages(ability):
    """Average the error of each score over the 32,768 answer patterns, weighted by their chance at this ability."""
    a, b = np.array(DISCRIMINATION), np.array(DIFFICULTY)
    patterns = np.array(list(itertools.product([0, 1], repeat=len(a))), dtype=float)

    def chance(x):
        return 1 / (1 + np.exp(-a * (np.reshape(x, (-1, 1)) - b)))

    p = chance(ability)[0]
    weight = np.prod(np.where(patterns == 1, p, 1 - p), axis=1)

    # The mean of the posterior, on 1,601 equal steps.
    grid = np.linspace(-12, 12, 1601)
    on_grid = chance(grid)
    log_posterior = patterns @ np.log(on_grid).T + (1 - patterns) @ np.log1p(-on_grid).T - grid**2 / 2
    posterior = np.exp(log_posterior - log_posterior.max(axis=1, keepdims=True))
    means = posterior @ grid / posterior.sum(axis=1)

    # Each other score is the only zero of a function that falls, which halving an interval finds. The weighted
    # likelihood of this test has one peak for each pattern, because the slope changes sign once on the grid.
    total = patterns @ a

    def root(slope_at, rows):
        low, high = np.full(rows.sum(), -40.0), np.full(rows.sum(), 40.0)
        for _ in range(70):
            middle = (low + high) / 2
            above = slope_at(middle, rows) > 0
            low, high = np.where(above, middle, low), np.where(above, high, middle)
        return (low + high) / 2

    def plain(x, rows):
        return total[rows] - chance(x) @ a

    def weighted(x, rows):
        q = chance(x)
        spread = q * (1 - q)
        return plain(x, rows) + (spread * (1 - 2 * q)) @ a**3 / (2 * (spread @ a**2))

    everyone = np.ones(len(patterns), dtype=bool)
    spread = on_grid * (1 - on_grid)
    correction = (spread * (1 - 2 * on_grid)) @ a**3 / (2 * (spread @ a**2))
    signs = np.sign(total[:, None] - (on_grid @ a)[None, :] + correction[None, :])
    assert np.all(np.count_nonzero(np.diff(signs, axis=1), axis=1) == 1)

    finite = (patterns.sum(axis=1) > 0) & (patterns.sum(axis=1) < len(a))
    values = {
        "posteriorMean": (means, everyone),
        "posteriorMode": (root(lambda x, rows: plain(x, rows) - x, everyone), everyone),
        "weightedLikelihood": (root(weighted, everyone), everyone),
        "maximumLikelihood": (root(plain, finite), finite),
    }
    result = {"ability": ability, "withoutFiniteScore": float(weight[~finite].sum())}
    for name, (value, rows) in values.items():
        error, share = value - ability, weight[rows] / weight[rows].sum()
        result[name] = {"averageError": float(share @ error), "typicalError": float(np.sqrt(share @ error**2))}
    return result


def main():
    test = list(zip(DISCRIMINATION, DIFFICULTY, strict=True))
    first_eight = [1] * 8 + [0] * 7
    groups = [(0.5, -0.8, 0.6), (0.5, 0.8, 0.6)]
    # A long test. The answers follow a rule, so that nobody has to store 680 of them.
    long_items = [(0.8 + (i % 9) / 5, -2.5 + i * 5 / 679) for i in range(680)]
    long_answers = [int((i * 37 % 101) / 101 < 1 / (1 + np.exp(-a * (0.4 - b)))) for i, (a, b) in enumerate(long_items)]
    # Its posterior is about 0.05 wide, and lies near 0.4. Outside this range it is below 1e-60 of its peak.
    near = [x / 10 for x in range(-6, 15)]
    cases = [
        case("easyItemsYes", test, first_eight),
        case("mixed", test, [1, 0, 1, 1, 0, 1, 1, 0, 0, 1, 0, 0, 1, 0, 0]),
        case("hardItemsYes", test, [0] * 8 + [1] * 7),
        case("oneYes", test, [0] * 14 + [1]),
        case("allYes", test, [1] * 15),
        case("allNo", test, [0] * 15),
        case("groups", test, first_eight, groups),
        case("groupsAllYes", test, [1] * 15, groups),
        # Two narrow groups far apart, so that the posterior has two peaks.
        case("twoPeaks", test[:3], [1, 0, 1], [(0.6, -2.0, 0.3), (0.4, 1.5, 0.25)]),
        case("oneItem", [(1.3, 0.5)], [1]),
        # Two items far apart. The weighted likelihood has a peak near each, and the second is higher.
        case("gap", [(3.0, -5.0), (3.5, 5.0)], [1, 0]),
        # The posterior turns a corner at the difficulty of a very steep item.
        case("steepItem", [(100.0, 0.3), (1.0, 0.0)], [1, 0], points=[
            *(x / 2 for x in range(-24, 1)), *(0.1 + x / 20 for x in range(0, 9)), *(x / 2 for x in range(2, 25))]),
        # Every item is far above the population, and the answers pull the score a long way.
        case("farAbove", [(2.0, 20.0 + i / 10) for i in range(40)], [1] * 40, points=[x / 2 for x in range(0, 61)]),
        case("longTest", long_items, long_answers, points=near),
    ]
    document = {
        "versions": {"mpmath": mp.__version__, "numpy": np.__version__},
        "test": {"discrimination": DISCRIMINATION, "difficulty": DIFFICULTY},
        "averages": averages(2.0),
        "cases": cases,
    }
    lines = json.dumps(document, indent=2)
    Path("scores.json").write_text(compact(lines) + "\n", encoding="utf-8", newline="\n")


def compact(text):
    """Put each list of numbers on one line."""
    result, depth = [], 0
    for line in text.splitlines():
        stripped = line.strip()
        if depth:
            result[-1] += stripped + (" " if stripped.endswith(",") else "")
            depth += stripped.count("[") - stripped.count("]")
        else:
            result.append(line)
            depth = int(stripped.endswith("[") and "cases" not in stripped)
    return "\n".join(line.rstrip() for line in result)


main()

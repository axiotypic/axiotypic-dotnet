"""Writes the exact results for the 20 batches of the Workflow sample.

Run `uv run --locked batch_comparison.py` in this directory. README.md explains the formulas and the checks. No result
comes from a simulation. The script stops if a finer or wider grid moves a result by more than its limit.
"""

import csv
import json
from fractions import Fraction
from importlib.metadata import version
from itertools import accumulate
from math import comb
from pathlib import Path

import numpy as np
from mpmath import mp, mpf
from numpy.polynomial.legendre import leggauss

HERE = Path(__file__).parent
with (HERE / "../../../samples/Workflow/Batches.csv").open(encoding="utf-8", newline="") as file:
    ROWS = list(csv.DictReader(file))
TRIALS = 10
SUCCESSES = [int(row["successes"]) for row in ROWS]
BATCHES = len(ROWS)
IN_GROUP = BATCHES // 2
# 0 is process A and 1 is process B.
LABELS = {name: ["AB".index(row[name]) for row in ROWS] for name in ("original", "balanced")}
# The sums below need equal numbers of trials and two processes of the same size.
if any(int(row["trials"]) != TRIALS for row in ROWS) or any(sum(labels) != IN_GROUP for labels in LABELS.values()):
    raise SystemExit("The batches do not have the expected design.")
COUNTS = np.arange(TRIALS + 1)

# Gauss-Legendre points for the mean, midpoints for z, and the limit of z on both sides. Each finer grid changes one of
# them. The wider ones keep the distance between midpoints.
SCORE_GRIDS = {
    "main": (110, 180, 9.0),
    "mean": (220, 180, 9.0),
    "concentration": (110, 360, 9.0),
    "limits": (110, 220, 11.0),
}
SCORE_LIMIT = 1e-11
# The shares take far longer, and the tests compare them with simulations that are much less precise.
SHARE_GRIDS = {
    "main": (60, 56, 7.0),
    "mean": (90, 56, 7.0),
    "concentration": (60, 112, 7.0),
    "limits": (60, 64, 8.0),
}
SHARE_LIMIT = 1e-6


def log(value):
    return mp.log(mpf(value.numerator) / value.denominator)


def rising(start, count):
    result = Fraction(1)
    for i in range(count):
        result *= start + i
    return result


def beta_binomial(successes, a, b):
    """The exact probability of a count under a beta-binomial with whole-number shapes."""
    failures = TRIALS - successes
    return comb(TRIALS, successes) * rising(a, successes) * rising(b, failures) / rising(a + b, TRIALS)


def conjugate_scores(pools):
    """Leave out one batch, add the rest of its pool to a Beta(2, 2) prior, and score the batch."""
    scores = []
    for i, held_out in enumerate(SUCCESSES):
        rest = [y for j, y in enumerate(SUCCESSES) if j != i and pools[j] == pools[i]]
        a = 2 + sum(rest)
        b = 2 + TRIALS * len(rest) - sum(rest)
        scores.append(log(beta_binomial(held_out, a, b)))
    return scores


def shapes(labels, group):
    pool = [y for y, label in zip(SUCCESSES, labels, strict=True) if label == group]
    return [2 + sum(pool), 2 + TRIALS * len(pool) - sum(pool)]


def rate_grid(points):
    """Points and weights for a Beta(2, 2) rate."""
    x, w = leggauss(points)
    p = (x + 1) / 2
    return p, w / 2 * 6 * p * (1 - p)


def varying_grid(points, steps, limit):
    """Log probabilities of each count and prior weights over the mean and z = log(concentration) - 1."""
    p, weight = rate_grid(points)
    z = -limit + (np.arange(steps) + 0.5) * (2 * limit / steps)
    normal = np.exp(-z * z / 2) / np.sqrt(2 * np.pi) * (2 * limit / steps)
    p, z = (axis.ravel() for axis in np.meshgrid(p, z, indexing="ij"))
    size = np.exp(1 + z)

    def log_rising(start):
        # Row k holds the log of start (start + 1) ... (start + k - 1).
        return np.vstack([np.zeros_like(start), *accumulate(np.log(start + i) for i in range(TRIALS))])

    choose = np.log([comb(TRIALS, k) for k in COUNTS])[:, None]
    log_mass = choose + log_rising(p * size) + log_rising((1 - p) * size)[::-1] - log_rising(size)[-1]
    return log_mass, np.outer(weight, normal).ravel()


def log_likelihood(log_mass):
    return sum(log_mass[y] for y in SUCCESSES)


def varying_scores(grid):
    log_mass, weight = varying_grid(*grid)
    total = log_likelihood(log_mass)
    # Every point has a negative exponent, so scale by the largest.
    top = total.max()

    def log_integral(values):
        return np.log(np.sum(weight * np.exp(values - top)))

    full = log_integral(total)
    return [float(full - log_integral(total - log_mass[y])) for y in SUCCESSES]


def power(values, exponent):
    """Repeated squaring, which is much faster than NumPy's power of a complex number."""
    if exponent == 1:
        return values
    half = power(values, exponent // 2)
    return half * half * values if exponent % 2 else half * half


def transforms(mass, weight, rows, frequencies):
    """The average over the grid of the characteristic function of a sum over independent rows."""
    # Most points of a posterior have no weight that a double can add to the total.
    used = weight > 1e-18 * weight.sum()
    mass, weight = mass[:, used], weight[used]
    result = np.zeros(frequencies.shape[1], complex)
    # In blocks, to limit memory.
    for block in np.array_split(np.arange(mass.shape[1]), max(1, mass.shape[1] // 64)):
        result += power(frequencies.T @ mass[:, block], rows) @ weight[block]
    return result


def shares(groups, observed_gaps):
    """The chance of at least the observed spread, and the chances of at least and at most each observed gap.

    `groups` has the probabilities of the counts and the weights of a grid, once for a rate that both processes share
    and once each for two independent rates.
    """
    # The spread depends on the sum of the counts y and the sum of the pairs y (y - 1) / 2, whatever the labels. The sum
    # of squares would do instead of the pairs, but would need twice the frequencies.
    pairs = COUNTS * (COUNTS - 1) // 2
    sums, sizes = BATCHES * TRIALS + 1, BATCHES * pairs.max() + 1
    first = np.repeat(np.arange(sums), sizes // 2 + 1)
    second = np.tile(np.arange(sizes // 2 + 1), sums)
    joint = np.exp(-2j * np.pi * (np.outer(COUNTS, first) / sums + np.outer(pairs, second) / sizes))
    # Shift the gap so that every index is positive.
    gaps = 2 * IN_GROUP * TRIALS + 1
    line = np.exp(-2j * np.pi * np.outer(COUNTS, np.arange(gaps)) / gaps)
    if len(groups) == 1:
        both = transforms(*groups[0], BATCHES, joint)
        mass, weight = groups[0]
        # Given the rate, the two processes are independent.
        size = np.abs(line.T @ mass) ** (2 * IN_GROUP) @ weight
    else:
        both = transforms(*groups[0], IN_GROUP, joint) * transforms(*groups[1], IN_GROUP, joint)
        a, b = (transforms(*group, IN_GROUP, line) for group in groups)
        size = b * a.conj()
    table = np.fft.irfft2(both.reshape(sums, -1), s=(sums, sizes))
    if abs(table.sum() - 1) > SHARE_LIMIT:
        raise SystemExit("The probabilities do not add up to one.")

    def spread(total, pairs):
        return BATCHES * (2 * pairs + total) - total * total

    observed = spread(sum(SUCCESSES), sum(y * (y - 1) // 2 for y in SUCCESSES))
    index = spread(np.arange(sums)[:, None], np.arange(sizes)[None, :])
    gap = np.fft.ifft(size).real
    distance = np.minimum(np.arange(gaps), gaps - np.arange(gaps))
    return {
        "spread": float(table[index >= observed].sum()),
        "gapAtLeast": {name: float(gap[distance >= limit].sum()) for name, limit in observed_gaps.items()},
        "gapAtMost": {name: float(gap[distance <= limit].sum()) for name, limit in observed_gaps.items()},
    }


def binomial_grid(points, a, b):
    """The probabilities of each count at each rate, and weights for a Beta(a, b) rate."""
    p, prior = rate_grid(points)
    mass = np.array([comb(TRIALS, k) * p**k * (1 - p) ** (TRIALS - k) for k in COUNTS])
    weight = prior * np.exp((a - 2) * np.log(p) + (b - 2) * np.log1p(-p))
    return mass, weight / weight.sum()


def predictive(grid, observed_gaps):
    points = grid[0]
    log_mass, prior = varying_grid(*grid)
    mass = np.exp(log_mass)
    total = log_likelihood(log_mass)
    posterior = prior * np.exp(total - total.max())

    def both(before, after):
        return {"prior": shares(before, observed_gaps), "posterior": shares(after, observed_gaps)}

    rate = binomial_grid(points, 2, 2)
    successes = sum(SUCCESSES)
    result = {
        "common": both([rate], [binomial_grid(points, 2 + successes, 2 + TRIALS * BATCHES - successes)]),
        "varying": both([(mass, prior / prior.sum())], [(mass, posterior / posterior.sum())]),
    }
    for name, labels in LABELS.items():
        groups = [binomial_grid(points, *shapes(labels, group)) for group in (0, 1)]
        result[f"separate {name}"] = both([rate, rate], groups)
    return result


def for_labels(results, name):
    """The shares of the three models with the observed gap of one assignment."""

    def one(result):
        return {key: value[name] if isinstance(value, dict) else value for key, value in result.items()}

    models = {"common": "common", "varying": "varying", "separate": f"separate {name}"}
    return {model: {stage: one(result) for stage, result in results[key].items()} for model, key in models.items()}


def numbers(value):
    if isinstance(value, dict):
        return [x for item in value.values() for x in numbers(item)]
    return [value] if isinstance(value, float) else [x for item in value for x in numbers(item)]


def settled(function, grids, limit):
    """The result on the main grid, and the largest change on each of the others."""
    result = function(grids["main"])
    changes = {
        name: max(abs(a - b) for a, b in zip(numbers(result), numbers(function(grid)), strict=True))
        for name, grid in grids.items()
        if name != "main"
    }
    if max(changes.values()) > limit:
        raise SystemExit(f"The results have not settled: {changes}")
    return result, changes


def paired(candidate, reference):
    """The sum of the differences and its standard error."""
    differences = [a - b for a, b in zip(candidate, reference, strict=True)]
    mean = sum(differences) / BATCHES
    variance = sum((d - mean) ** 2 for d in differences) / (BATCHES - 1)
    return {"difference": float(mp.fsum(differences)), "standardError": float(mp.sqrt(BATCHES * variance))}


def main():
    mp.dps = 40
    varying, score_changes = settled(varying_scores, SCORE_GRIDS, SCORE_LIMIT)
    common = conjugate_scores([0] * BATCHES)
    gaps = {
        name: abs(sum(y if label else -y for y, label in zip(SUCCESSES, labels, strict=True)))
        for name, labels in LABELS.items()
    }
    predicted, share_changes = settled(lambda grid: predictive(grid, gaps), SHARE_GRIDS, SHARE_LIMIT)

    result = {
        "versions": {name: version(name) for name in ("mpmath", "numpy")},
        "successes": SUCCESSES,
        "changes": {"varying": score_changes, "shares": share_changes},
        "assignments": {},
    }
    for name, labels in LABELS.items():
        separate = conjugate_scores(labels)
        a, b = shapes(labels, 0), shapes(labels, 1)
        scores = {"common": common, "varying": varying, "separate": separate}
        result["assignments"][name] = {
            "labels": "".join("AB"[label] for label in labels),
            "expectedDifference": float(TRIALS * (Fraction(b[0], sum(b)) - Fraction(a[0], sum(a)))),
            "elpd": {model: float(mp.fsum(values)) for model, values in scores.items()},
            "varyingMinusCommon": paired(varying, common),
            "separateMinusVarying": paired(separate, varying),
            "shares": for_labels(predicted, name),
        }
    path = HERE / "batch_comparison.json"
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

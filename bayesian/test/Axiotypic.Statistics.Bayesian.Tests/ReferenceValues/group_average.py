"""Writes the averages over a group effect that GroupAverageTests compares with.

Run `uv run --locked group_average.py` in this directory. For each group it multiplies the likelihoods of the rows at
one effect and integrates the product over the normal prior of the effect. mpmath does this with 25 digits, on intervals
that start at the peak. The script stops if SciPy's adaptive integration disagrees.
"""

import json
from collections import Counter
from importlib.metadata import version
from itertools import pairwise
from pathlib import Path

import numpy as np
from mpmath import exp, findroot, log, log1p, loggamma, mp, mpf, pi, quad, sqrt
from scipy.integrate import quad as adaptive
from scipy.stats import norm, poisson, t

MEAN, SD = mpf("0.3"), mpf("1.2")
DEGREES, SCALE = mpf(4), mpf("0.25")


def items(count):
    """The slope and difficulty of the question in each row. There are 20 questions, which repeat."""
    return [(0.5 + 0.375 * (j % 5), -1.5 + 0.875 * (j % 4)) for j in range(count)]


# Each response has two versions of its log likelihood: one for mpmath, and one for arrays of doubles.


def yes_no(answers):
    rows = [((2 * y - 1) * a, b) for y, (a, b) in zip(answers, items(len(answers)), strict=True)]
    slopes, difficulties = np.array(rows).T
    distinct = Counter(rows).items()
    return (
        lambda z: -sum(count * log1p(exp(-a * (z - b))) for (a, b), count in distinct),
        lambda z: -np.logaddexp(0, -slopes * (z - difficulties)).sum(),
    )


def counts(values):
    constant = sum(loggamma(y + 1) for y in values)
    total, rows = sum(values), len(values)
    return lambda z: total * z - rows * exp(z) - constant, lambda z: poisson.logpmf(values, np.exp(z)).sum()


def student_t(values):
    constant = loggamma((DEGREES + 1) / 2) - loggamma(DEGREES / 2) - log(DEGREES * pi) / 2 - log(SCALE)
    half = (DEGREES + 1) / 2
    return (
        lambda z: sum(constant - half * log1p(((mpf(y) - z) / SCALE) ** 2 / DEGREES) for y in values),
        lambda z: t.logpdf(values, float(DEGREES), z, float(SCALE)).sum(),
    )


def average(likelihoods, starts):
    exact, doubles = likelihoods

    def joint(z):
        return exact(z) - ((z - MEAN) / SD) ** 2 / 2 - log(SD) - log(2 * pi) / 2

    # cspell:words diffun
    # Each start leads to one peak. Cut the line at every peak and at distances of a few widths around it. Beyond 30
    # standard deviations of the prior, less than exp(-440) of its area is left.
    cuts = {MEAN - 30 * SD, MEAN + 30 * SD}
    for start in starts:
        peak = findroot(mp.diffun(joint), start)
        width = 1 / sqrt(-mp.diff(joint, peak, 2))
        cuts |= {peak + k * width for k in (-24, -12, -6, -3, -1, 0, 1, 3, 6, 12, 24)}
    cuts = sorted(cuts)
    cuts = [cut for k, cut in enumerate(cuts) if k == 0 or cut - cuts[k - 1] > mpf("1e-6")]
    cuts = [cut for cut in cuts if abs(cut - MEAN) <= 30 * SD]
    top = max(joint(cut) for cut in cuts)
    total = quad(lambda z: exp(joint(z) - top), cuts)

    def density(z):
        return np.exp(doubles(z) + norm.logpdf(z, float(MEAN), float(SD)) - float(top))

    points = [float(cut) for cut in cuts]
    check = sum(adaptive(density, low, high, epsabs=1e-13, epsrel=1e-12)[0] for low, high in pairwise(points))
    if abs(check - total) > 1e-9 * total:
        raise RuntimeError(f"SciPy gives {check} and mpmath gives {total}.")
    return float(top + log(total))


def pattern(count, step, limit):
    """A mixture of yes and no with no order that matters."""
    return [1 if (j * step) % 100 < limit else 0 for j in range(count)]


def main():
    mp.dps = 25
    answers = [
        pattern(20, 37, 50),
        [1] * 20,
        [0] * 20,
        pattern(200, 37, 60),
        pattern(200, 53, 97),
        [1] * 200,
        [1],
    ]
    events = [[0], [0, 0, 0, 1], [3, 5, 4, 2, 6], [40, 38, 51, 44, 47, 39]]
    # The last two groups have rows far apart, so their curves have a shoulder or two peaks.
    measurements = [[0.1], [0.5, 0.75, 0.25], [-1.5, 1.75], [-1.0, -0.875, 2.25]]
    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "mean": float(MEAN),
        "standardDeviation": float(SD),
        "degreesOfFreedom": float(DEGREES),
        "scale": float(SCALE),
        "slopes": [a for a, _ in items(200)],
        "difficulties": [b for _, b in items(200)],
        "yesNo": [{"rows": row, "average": average(yes_no(row), [0.0])} for row in answers],
        "counts": [
            {"rows": row, "average": average(counts(row), [log(sum(row) / mpf(len(row)) + 0.5)])} for row in events
        ],
        "studentT": [{"rows": row, "average": average(student_t(row), row)} for row in measurements],
    }
    path = Path(__file__).with_suffix(".json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

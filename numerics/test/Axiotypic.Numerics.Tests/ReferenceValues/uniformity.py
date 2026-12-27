"""Writes the results that UniformityReferenceTests compares with.

mpmath calculates the pointwise order test of Tesso and Vehtari (2026), https://arxiv.org/abs/2603.02928, from the
definitions in the paper: beta probabilities of the sorted values, the truncated Cauchy combination, and Shapley values.
For a short sample it also averages the Shapley values over every coalition, and stops if the closed form differs. ArviZ
Stats gives its own p-values and contributions for the same samples. Run
`uv run --locked --group arviz uniformity.py` in this directory.
"""

import json
from importlib.metadata import version
from itertools import combinations
from math import factorial
from pathlib import Path

import mpmath as mp
import numpy as np
from arviz_stats.base import array_stats
from scipy import stats

mp.mp.dps = 60


def samples():
    rng = np.random.default_rng(20261227)
    yield "one", np.array([0.04])
    yield "six", np.array([0.62, 0.03, 0.97, 0.99, 0.41, 0.985])
    yield "even_20", rng.uniform(size=20)
    yield "even_100", rng.uniform(size=100)
    yield "even_400", rng.uniform(size=400)
    yield "ties", rng.integers(1, 20, 60) / 20
    # The model has half, twice or 1.1 times the true spread, or a shifted mean.
    yield "half_spread", stats.norm.cdf(2 * rng.normal(size=30))
    yield "double_spread", stats.norm.cdf(0.5 * rng.normal(size=100))
    yield "slightly_wide", stats.norm.cdf(rng.normal(size=200) / 1.1)
    yield "shifted", stats.norm.cdf(rng.normal(size=100) + 0.3)
    # Exact leave-one-out values of 20 groups of 3, each with its own unknown mean and a known standard deviation.
    y = rng.normal(size=(20, 3))
    others = (y.sum(axis=1, keepdims=True) - y) / 2
    yield "leave_one_out", stats.norm.cdf((y - others) / np.sqrt(1.5)).ravel()


def terms(values):
    """The truncated Cauchy value of each sorted value, in the order of the input."""
    n = len(values)
    result = [mp.mpf(0)] * n
    for rank, index in enumerate(np.argsort(values, kind="stable"), start=1):
        u = mp.mpf(float(values[index]))
        # The beta distribution function for whole shapes is a sum of binomial probabilities.
        below = mp.fsum(mp.binomial(n, k) * u**k * (1 - u) ** (n - k) for k in range(rank, n + 1))
        p = 2 * min(below, 1 - below)
        np.testing.assert_allclose(float(below), stats.beta.cdf(values[index], rank, n + 1 - rank), rtol=1e-9)
        if p < 0.5:
            result[index] = mp.tan((mp.mpf(1) / 2 - p) * mp.pi)
    # Equal values share their terms. The paper does not say what to do with them, because it assumes there are none.
    return [mp.fsum(result[i] for i in np.nonzero(values == v)[0]) / int(np.sum(values == v)) for v in values]


def shapley(t):
    n = len(t)
    if n == 1:
        return t
    total = mp.fsum(t)
    harmonic = mp.fsum(mp.mpf(1) / k for k in range(1, n + 1))
    return [(x + (harmonic - 1) * (x - (total - x) / (n - 1))) / n for x in t]


def shapley_by_definition(t):
    n = len(t)

    def mean(members):
        return mp.fsum(t[i] for i in members) / len(members) if members else mp.mpf(0)

    result = []
    for i in range(n):
        others = [j for j in range(n) if j != i]
        result.append(
            mp.fsum(
                mp.mpf(factorial(size) * factorial(n - size - 1)) / factorial(n) * (mean((*s, i)) - mean(s))
                for size in range(n)
                for s in combinations(others, size)
            )
        )
    return result


def entry(name, values):
    t = terms(values)
    contributions = shapley(t)
    if len(t) <= 6:
        for closed, defined in zip(contributions, shapley_by_definition(t), strict=True):
            assert abs(closed - defined) < 1e-40
    statistic = mp.fsum(t) / len(t)
    p = mp.mpf(1) / 2 - mp.atan(statistic) / mp.pi
    arviz_p, _, arviz_contributions = array_stats.uniformity_test(values, method="pot_c")
    return {
        "name": name,
        "values": values.tolist(),
        "statistic": float(statistic),
        "pValue": float(p),
        "contributions": [float(c) for c in contributions],
        "arviz": {"pValue": float(arviz_p), "contributions": np.asarray(arviz_contributions).tolist()},
    }


document = {
    "versions": {package: version(package) for package in ("arviz-stats", "mpmath", "numpy", "scipy")},
    "samples": [entry(name, values) for name, values in samples()],
}
text = json.dumps(document, indent=1, allow_nan=False) + "\n"
(Path(__file__).parent / "uniformity.json").write_text(text, encoding="utf-8", newline="\n")

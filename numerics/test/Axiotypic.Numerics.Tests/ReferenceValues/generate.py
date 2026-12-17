"""Writes statistics.json, the NumPy and SciPy results that StatisticsReferenceTests compares with.

Run it with `python generate.py` in this directory after installing numpy and scipy.
"""

import json
from pathlib import Path

import numpy as np
import scipy
from scipy import stats

METHODS = [
    "linear",
    "inverted_cdf",
    "averaged_inverted_cdf",
    "closest_observation",
    "interpolated_inverted_cdf",
    "hazen",
    "weibull",
    "median_unbiased",
    "normal_unbiased",
]
PROBABILITIES = [0.0, 0.01, 0.05, 0.1, 0.25, 0.3, 1 / 3, 0.5, 0.625, 0.75, 0.9, 0.95, 0.99, 1.0]


def round_trip(values):
    return [float(v) for v in values]


def unscaled(values):
    """Moves values near 1 without rounding, so that SciPy's own arithmetic stays accurate.

    Skewness, kurtosis and correlation do not depend on the offset or the scale.
    """
    x = np.asarray(values, dtype=float)
    if np.min(x) > 1e8 and np.max(x) < 2e9:
        return x - 1e9
    return np.ldexp(x, -int(np.frexp(np.max(np.abs(x)))[1]))


def samples():
    rng = np.random.default_rng(20261217)
    yield "one_to_four", [1.0, 2.0, 3.0, 4.0]
    yield "one_to_ten", list(range(1, 11))
    yield "ties", [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8]
    yield "negative_and_zero", [-2.5, 0.0, 1.5, -7.25, 3.0, 0.0, 2.0]
    yield "normal_101", rng.normal(100, 15, 101)
    yield "log_normal_64", rng.lognormal(0, 1, 64)
    yield "large_offset_50", 1e9 + rng.normal(0, 1, 50)
    yield "tiny_40", 1e-120 * rng.gamma(2, 1, 40)
    yield "huge_40", 1e120 * rng.gamma(2, 1, 40)


def pairs():
    rng = np.random.default_rng(1217)
    x = rng.normal(0, 1, 60)
    yield "strong", x, 2 * x + rng.normal(0, 0.3, 60)
    yield "weak", x, rng.normal(0, 1, 60)
    yield "negative", x, -x + rng.normal(0, 0.5, 60)
    yield "monotonic", x, np.exp(3 * x)
    yield "ties", rng.integers(0, 5, 40), rng.integers(0, 4, 40)
    yield "large_offset", 1e9 + x, 1e9 + x + rng.normal(0, 1, 60)
    yield "different_scales", 1e-120 * x, 1e120 * (x + rng.normal(0, 1, 60))


def sample_entry(name, values):
    x = np.asarray(values, dtype=float)
    return {
        "name": name,
        "values": round_trip(x),
        "mean": float(np.mean(x)),
        "standardDeviation": float(np.std(x, ddof=1)),
        # SciPy calls the population forms biased.
        "skewness": float(stats.skew(unscaled(x), bias=False)),
        "populationSkewness": float(stats.skew(unscaled(x))),
        "kurtosis": float(stats.kurtosis(unscaled(x), bias=False)),
        "populationKurtosis": float(stats.kurtosis(unscaled(x))),
        "quantiles": {m: round_trip(np.quantile(x, PROBABILITIES, method=m)) for m in METHODS},
    }


def pair_entry(name, x, y):
    return {
        "name": name,
        "x": round_trip(x),
        "y": round_trip(y),
        "pearson": float(stats.pearsonr(unscaled(x), unscaled(y)).statistic),
        "spearman": float(stats.spearmanr(x, y).statistic),
    }


document = {
    "numpy": np.__version__,
    "scipy": scipy.__version__,
    "probabilities": PROBABILITIES,
    "samples": [sample_entry(*s) for s in samples()],
    "pairs": [pair_entry(*p) for p in pairs()],
}

Path(__file__).with_name("statistics.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)

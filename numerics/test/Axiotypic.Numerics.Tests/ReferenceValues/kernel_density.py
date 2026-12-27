"""Writes the results that KernelDensityReferenceTests compares with.

SciPy's gaussian_kde gives the heights of each curve at a fixed bandwidth, and a direct NumPy sum of the kernels checks
them. For a sample with limits, both also add the reflections of each point. SciPy gives the bandwidth of the normal
reference rule. NumPy's standard deviation and quartiles give Silverman's, from its definition. Run
`uv run --locked kernel_density.py` in this directory.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats

# Enough for half a bandwidth or less between points, so that KernelDensity uses the same ones.
POINTS = 101


def cases():
    """Yields a name, a sample, whole-number weights or None, a bandwidth and two limits."""
    rng = np.random.default_rng(687)
    normal = rng.normal(0, 1, 60)
    yield "normal", normal, None, 0.4, None, None
    yield "far_from_zero", 10_000 + normal, None, 0.4, None, None
    yield "two_peaks", np.concatenate([rng.normal(-3, 0.5, 30), rng.normal(2, 1, 50)]), None, 0.5, None, None
    yield "whole_numbers", rng.integers(0, 9, 50).astype(float), None, 1.0, None, None
    yield "weights", rng.normal(5, 2, 40), rng.integers(0, 6, 40), 0.8, None, None
    skewed = rng.exponential(2, 60)
    yield "lower_limit", skewed, None, 0.6, 0.0, None
    yield "upper_limit", -skewed, None, 0.6, None, 0.0
    shares = rng.beta(0.7, 0.9, 60)
    yield "two_limits", shares, None, 0.15, 0.0, 1.0
    yield "two_limits_weights", shares, rng.integers(0, 4, 60), 0.4, 0.0, 1.0


def reflections(x, lower, upper):
    """Yields the points whose heights add up to the height at x."""
    if lower is None or upper is None:
        yield x
        for limit in (lower, upper):
            if limit is not None:
                yield 2 * limit - x
        return

    for i in range(-10, 11):
        shift = 2 * i * (upper - lower)
        yield x + shift
        yield 2 * lower - x + shift


def curve(sample, bandwidth, lower, upper):
    start = np.min(sample) - 4 * bandwidth
    end = np.max(sample) + 4 * bandwidth
    points = np.linspace(
        start if lower is None else max(start, lower), end if upper is None else min(end, upper), POINTS
    )
    # SciPy takes the bandwidth as a multiple of the standard deviation.
    density = stats.gaussian_kde(sample, bw_method=bandwidth / np.std(sample, ddof=1))

    def direct(x):
        return stats.norm.pdf(x[:, None], sample[None, :], bandwidth).mean(axis=1)

    heights = sum(density(x) for x in reflections(points, lower, upper))
    check = sum(direct(x) for x in reflections(points, lower, upper))
    np.testing.assert_allclose(heights, check, rtol=0, atol=1e-11 * heights.max())
    return points, heights


def case(name, sample, weights, bandwidth, lower, upper):
    repeated = sample if weights is None else np.repeat(sample, weights)
    points, heights = curve(repeated, bandwidth, lower, upper)
    deviation = np.std(repeated, ddof=1)
    low, high = np.quantile(repeated, [0.25, 0.75])
    return {
        "name": name,
        "sample": sample.tolist(),
        "weights": None if weights is None else weights.tolist(),
        "bandwidth": bandwidth,
        "lower": lower,
        "upper": upper,
        "points": points.tolist(),
        "heights": heights.tolist(),
        "silverman": float(0.9 * min(deviation, (high - low) / 1.34) * len(repeated) ** -0.2),
        "normalReference": float(stats.gaussian_kde(repeated, bw_method="silverman").factor * deviation),
    }


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "cases": [case(*arguments) for arguments in cases()],
}
text = json.dumps(document, indent=1, allow_nan=False) + "\n"
(Path(__file__).parent / "kernel_density.json").write_text(text, encoding="utf-8", newline="\n")

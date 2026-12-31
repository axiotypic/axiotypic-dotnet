"""Regenerate structural_smooth.json with uv run --locked structural_smooth.py. It takes a few minutes.

These series are so smooth that few of the random settings in structural_settings.py fit them. This script integrates
over the settings with Gauss's rule instead, and places the nodes of the damping around its peak for every pair of gain
and slope. It repeats that with fewer nodes and stops if the two disagree. Each setting is evaluated as before.
"""

import json
from concurrent.futures import ProcessPoolExecutor
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import optimize, special
from structural_settings import YEAR, Series


def nodes(count):
    """Give the nodes and weights on 0 to 1, closer together near the ends."""
    x, w = np.polynomial.legendre.leggauss(count)
    angle = (x + 1) * np.pi / 4
    return np.sin(angle) ** 2, w * np.pi / 4 * np.sin(2 * angle)


def damping_nodes(likelihood, start, count):
    """Give the nodes and weights where the likelihood is within a factor of e^22 of its peak."""
    center, reach = start, 0.05
    if center is None:
        grid = np.linspace(0, 1, 401)
        center = grid[np.argmax([likelihood(u) for u in grid])]
    for _ in range(7):
        grid = np.unique(np.clip(center + np.linspace(-reach, reach, 9), 0, 1))
        center = grid[np.argmax([likelihood(u) for u in grid])]
        reach /= 3
    top = likelihood(center)
    ends = []
    for sign in (-1, 1):
        distance = 1e-6
        while 0 < center + sign * distance < 1 and likelihood(center + sign * distance) > top - 22:
            distance *= 1.6
        ends.append(min(max(center + sign * distance, 0), 1))
    x, w = np.polynomial.legendre.leggauss(count)
    half = (ends[1] - ends[0]) / 2
    return center, ends[0] + half * (x + 1), half * w


def year_range(series, count, damping_count):
    """Give the ends of the 90% range for the total of the next twelve months."""
    logs, centers, scales = [], [], []
    first = None
    places, shares = nodes(count)
    for gain, gain_share in zip(places, shares, strict=True):
        for slope, slope_share in zip(places, shares, strict=True):
            if series.trend == "linear":
                points = [((gain, slope), 1.0)]
            else:
                center, places_damping, shares_damping = damping_nodes(
                    lambda u, gain=gain, slope=slope: series.evaluate((gain, slope, u))[0], first, damping_count
                )
                first = center if first is None else first
                points = [((gain, slope, u), w) for u, w in zip(places_damping, shares_damping, strict=True)]
            for point, share in points:
                likelihood, center, scale = series.evaluate(point)
                logs.append(likelihood + np.log(share * gain_share * slope_share))
                centers.append(center[1])
                scales.append(scale[1])
    weights = np.exp(np.array(logs) - max(logs))
    weights /= weights.sum()
    # The range can be far narrower than its distance from zero, so measure from the mean.
    mean = weights @ np.array(centers)
    centers, scales = np.array(centers) - mean, np.array(scales)
    reach = np.abs(centers).max() + 20 * scales[weights > 1e-12].max()
    return [
        float(
            optimize.brentq(
                lambda v, q=q: weights @ special.stdtr(series.degrees, (v - centers) / scales) - q,
                -reach,
                reach,
                xtol=1e-14 * reach,
            )
            + mean
            + YEAR * series.origin
        )
        for q in (0.05, 0.95)
    ]


def entry(case):
    name, history, trend = case
    series = Series(history, trend, 1)
    ends, check = year_range(series, 40, 32), year_range(series, 28, 28)
    if np.abs(np.subtract(ends, check)).max() > 0.002 * (ends[1] - ends[0]):
        raise ValueError(f"{name}: {ends} is not {check}")
    return {"name": name, "trend": trend, "history": history, "year": ends}


def damped(seed, length, damping):
    """Give growth toward 1,000 with errors of a thousandth of it."""
    errors = np.random.Generator(np.random.PCG64DXSM(seed)).normal(size=length)
    return [round(float(v), 3) for v in 1000 * (1 - damping ** np.arange(length)) + errors]


def main():
    line = np.arange(24) + 5e-11 * np.random.default_rng(1).normal(size=24)
    cases = [
        ("line", [float(v) for v in line], "linear"),
        ("two_years", damped(2355, 24, 0.95), "damped"),
        ("four_years", damped(2356, 48, 0.85), "damped"),
    ]
    with ProcessPoolExecutor() as pool:
        entries = list(pool.map(entry, cases))
    data = {"versions": {package: version(package) for package in ("numpy", "scipy")}, "cases": entries}
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, allow_nan=False, indent=1) + "\n", encoding="utf-8", newline="\n"
    )


if __name__ == "__main__":
    main()

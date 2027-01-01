"""Writes the posteriors that the tests of the prior scales compare with.

Run `uv run --locked prior_scales.py` in this directory. It fits the original study of the grouped binomial replication
with several standard deviations for the priors of the coefficients. It adds up the posterior on a grid and uses no
random numbers. The script stops if a coarser or a wider grid disagrees, or if the values for a standard deviation of 1
are not those that replication.R gives.
"""

import csv
import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.signal import fftconvolve
from scipy.special import expit, xlog1py, xlogy

AGES = np.array([-2.0, 0.0, 2.0])  # years from age 10
TRIALS = 10
SUCCESSES = {"A": (2, 3, 4), "B": (3, 5, 7), "C": (4, 6, 8)}
SCALES = (0.5, 1.0, 2.0, 4.0)
POWERS = (0.99, 1.01)


def posterior(scale, step, width):
    """The mean, the probability above zero and the 95% limits of the log odds for B minus A at age 12."""
    # The intercept has the given step and the slope half of it, so that intercept + 2 slope falls on one grid.
    count = round(width / step)
    index = np.arange(-count, count + 1)
    intercept, slope = np.meshgrid(index * step, index * step / 2, indexing="ij")

    def likelihood(successes):
        chance = expit(intercept[..., None] + slope[..., None] * AGES)
        y = np.array(successes)
        value = (xlogy(y, chance) + xlog1py(TRIALS - y, -chance)).sum(axis=-1)
        return np.exp(value - value.max())

    # The priors are independent, so each group's line is the line of A plus a difference with the same prior.
    prior = np.exp(-(intercept**2 + slope**2) / (2 * scale**2))
    other = fftconvolve(likelihood(SUCCESSES["C"]), prior, mode="same")
    first = prior * likelihood(SUCCESSES["A"]) * other
    difference = prior * fftconvolve(likelihood(SUCCESSES["B"]), first[::-1, ::-1], mode="same")

    mass = np.bincount(np.add.outer(index, index).ravel() + 2 * count, weights=difference.ravel())
    mass = np.maximum(mass, 0) / np.maximum(mass, 0).sum()
    values = np.arange(-2 * count, 2 * count + 1) * step
    # Half of the mass of a point lies below it. The last term is for a density that rises or falls across that mass.
    cumulative = np.cumsum(mass) - mass / 2 - np.gradient(mass) / 12
    inside = (cumulative > 1e-6) & (cumulative < 1 - 1e-6)
    inverse = PchipInterpolator(cumulative[inside], values[inside])
    return np.array([mass @ values, 1 - cumulative[2 * count], inverse(0.025), inverse(0.975)])


def checked(scale):
    main = posterior(scale, 0.03, 15)
    for other in (posterior(scale, 0.06, 15), posterior(scale, 0.03, 18)):
        if np.abs(main - other).max() > 1e-4:
            raise SystemExit(f"The grids disagree for {scale}: {main} and {other}")
    return main


def main():
    results = {scale: checked(scale) for scale in SCALES}
    with Path("replication.csv").open(newline="") as file:
        saved = next(row for row in csv.reader(file) if row[0] == "main-original")
    if np.abs(results[1.0] - np.array([float(cell) for cell in saved[1:]])).max() > 1e-4:
        raise SystemExit(f"replication.R gives {saved} and this script {results[1.0]}")

    names = ("mean", "probabilityPositive", "lower", "upper")
    result = {
        "versions": {name: version(name) for name in ("numpy", "scipy")},
        "posteriors": [
            {"standardDeviation": scale, **dict(zip(names, values.tolist(), strict=True))}
            for scale, values in results.items()
        ],
        # A normal density with a standard deviation of 1, raised to a power, is one with 1 / sqrt(power).
        "priorPowers": [{"power": power, "mean": float(checked(power**-0.5)[0])} for power in POWERS],
    }
    path = Path(__file__).with_suffix(".json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

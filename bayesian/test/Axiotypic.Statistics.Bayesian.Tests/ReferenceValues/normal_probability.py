"""Writes the normal probabilities and the signal detection posterior that NormalProbabilityTests compares with.

Run `uv run --locked normal_probability.py` in this directory. mpmath takes every input as the exact value of its
double. README.md gives the model. No result comes from a simulation. The script stops if SciPy disagrees with a
probability, or if a finer grid, a wider grid or SciPy's own integration gives another posterior.
"""

import json
import math
from importlib.metadata import version
from pathlib import Path

from mpmath import binomial, erfc, exp, fabs, log, log1p, mp, mpf, pi, sqrt
from scipy.integrate import dblquad
from scipy.special import log_ndtr, ndtr

# Each distance from zero is taken on both sides. The upper tail rounds away from one near 8.3, falls below the smallest
# normal double near 37.5 and rounds to zero near 38.5. The square of the last distance overflows.
DISTANCES = [
    0.0, 1e-300, 1e-9, 0.125, 0.5, 0.7, 1.0, 1.959963984540054, 3.0, 5.0, 7.0, 8.0, 8.25, 8.5, 10.0, 20.0, 37.0, 37.5,
    38.0, 38.5, 39.0, 40.0, 60.5, 100.0, 1e4, 1e8, 1e100, 1.5e154,
]  # fmt: skip

SMALLEST_NORMAL = mpf(2) ** -1022

# Counts of hits and of false alarms, each from this many trials. The priors are normal with these means and scale one.
HITS, FALSE_ALARMS, TRIALS = 60, 11, 100
SENSITIVITY_MEAN, BIAS_MEAN = 1, 0
# The space between points, and the first and last point for the sensitivity d and the bias b.
GRIDS = {
    "main": (mpf(1) / 16, (-0.5, 3.5), (-0.5, 1.5)),
    "finer": (mpf(1) / 32, (-0.5, 3.5), (-0.5, 1.5)),
    "wider": (mpf(1) / 16, (-2, 5), (-2, 3)),
}


def tail(y):
    return erfc(y / sqrt(2)) / 2


def density(x):
    return exp(-x * x / 2) / sqrt(2 * pi)


def probability_case(x):
    exact = mpf(x)
    value = tail(-exact)
    # Far above zero the probability is one to any number of digits, so start from the other tail.
    logarithm = log(value) if x < 0 else log1p(-tail(exact))
    slope = density(exact) / value
    for ours, theirs in ((value, ndtr(x)), (logarithm, log_ndtr(x))):
        # SciPy rounds a probability below the smallest normal double to zero. It squares x, so it has no logarithm for
        # the last distance.
        if math.isfinite(theirs) and fabs(ours - mpf(float(theirs))) > mpf("1e-12") * fabs(ours) + SMALLEST_NORMAL:
            raise SystemExit(f"SciPy gives {theirs} at {x}, not {mp.nstr(ours, 17)}.")
    return {
        "x": x,
        "probability": float(value),
        "density": float(density(exact)),
        "logarithm": float(logarithm),
        "slope": float(slope),
    }


def likelihood(successes, probability):
    return (
        binomial(TRIALS, successes) * probability**successes * (1 - probability) ** (TRIALS - successes)
    )


def joint(d, b):
    prior = density(d - SENSITIVITY_MEAN) * density(b - BIAS_MEAN)
    return prior * likelihood(HITS, tail(b - d / 2)) * likelihood(FALSE_ALARMS, tail(b + d / 2))


def points(step, limits):
    first, last = (int(limit / step) for limit in limits)
    return [step * i for i in range(first, last + 1)]


def posterior(step, sensitivities, biases):
    """Add equally spaced points. The sum converges fast because the ends are close to zero."""
    weights = [(d, b, joint(d, b)) for d in points(step, sensitivities) for b in points(step, biases)]
    total = mp.fsum(w for _, _, w in weights)
    return {
        "sensitivity": mp.fsum(d * w for d, _, w in weights) / total,
        "bias": mp.fsum(b * w for _, b, w in weights) / total,
        "logEvidence": log(total * step * step),
    }


def scipy_posterior():
    # The distribution objects in scipy.stats would give the same result, but take a minute.
    def mass(count, probability):
        return math.comb(TRIALS, count) * probability**count * (1 - probability) ** (TRIALS - count)

    def integral(d_power, b_power):
        def value(b, d):
            prior = math.exp(-((d - SENSITIVITY_MEAN) ** 2 + (b - BIAS_MEAN) ** 2) / 2) / (2 * math.pi)
            likelihood = mass(HITS, float(ndtr(d / 2 - b))) * mass(FALSE_ALARMS, float(ndtr(-d / 2 - b)))
            return d**d_power * b**b_power * prior * likelihood

        # The peak is narrow, so keep the integration near it. The wider grid shows that the rest adds nothing.
        return dblquad(value, -2, 5, -2, 3, epsabs=0, epsrel=1e-9)[0]

    total = integral(0, 0)
    return {
        "sensitivity": mpf(integral(1, 0) / total),
        "bias": mpf(integral(0, 1) / total),
        "logEvidence": log(mpf(total)),
    }


def check(expected, actual, tolerance, source):
    for name, value in expected.items():
        if fabs(actual[name] / value - 1) > tolerance:
            raise SystemExit(f"{source} gives {actual[name]} for {name}, not {value}.")


def main():
    # At the last distance the exponent has 309 digits before the point, and the slope needs the digits after it.
    mp.dps = 700
    cases = [probability_case(x) for x in sorted({s * d for d in DISTANCES for s in (1, -1)})]

    mp.dps = 25
    results = {name: posterior(*grid) for name, grid in GRIDS.items()}
    for name in ("finer", "wider"):
        check(results["main"], results[name], 1e-14, f"The {name} grid")
    check(results["main"], scipy_posterior(), 1e-7, "SciPy")

    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "probabilities": cases,
        "signalDetection": {
            "hits": HITS,
            "falseAlarms": FALSE_ALARMS,
            "trials": TRIALS,
            **{name: float(value) for name, value in results["main"].items()},
        },
    }
    path = Path(__file__).with_name("normal_probability.json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

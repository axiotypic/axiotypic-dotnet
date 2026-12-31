"""Writes the values that DistributionFitTests compares with.

Run `uv run --locked distribution_fits.py` in this directory. Each estimate is a fraction of whole numbers, or its
square root, that comes from the exact value of every double in the sample. The log likelihood belongs to the
distribution whose parameters are those estimates rounded to a double. mpmath adds it up from the textbook density or
probability of each value.

The script then makes two checks and stops if either fails. No distribution with slightly different parameters may have
a higher log likelihood. SciPy's `stats.fit`, which searches for the maximum and knows no formula for it, must find the
same parameters. `fixed` names the parameters that SciPy has and our distribution does not, with the values that the
search holds them at. The search works in double precision, so the samples in `NOT_SEARCHED` do without it.
"""

import json
from fractions import Fraction
from importlib.metadata import version
from pathlib import Path

from mpmath import log, loggamma, mp, mpf, pi, sqrt
from scipy import optimize, stats

mp.dps = 80

LARGEST_COUNT = 2**31 - 1

NORMAL = {
    "one to three": [1, 2, 3],
    "two values": [-1.5, 4.25],
    "both signs": [-3.2, 0.7, 1.1, -0.4, 2.9, 5.5, -1.8],
    "one far value": [0, 0, 0, 0, 1e6],
    "offset of a billion": [1e9 + 4, 1e9 + 7, 1e9 + 13, 1e9 + 16],
    "offset of a trillion": [1e12 + 0.1, 1e12 + 0.2, 1e12 + 0.4, 1e12 + 0.3, 1e12 + 0.35],
    "negative offset": [-1e15 - 1, -1e15 - 2, -1e15 - 6],
    "smallest values": [1e-310, 3e-310, 4e-310],
    "largest values": [-1.7e308, 1.2e308, 1.5e308],
}

EXPONENTIAL = {
    "one to three": [1, 2, 3],
    "one value": [4.5],
    "some zeros": [0, 0, 5],
    "waiting times": [0.3, 1.7, 0.05, 6.2, 2.4, 0.9, 3.3, 0.6, 1.1, 4.8],
    "wide range": [1e-10, 1, 1e10],
    "small values": [1e-300, 5e-300],
    "largest values": [1e308, 1.7e308, 9e307],
}

POISSON = {
    "one to three": [1, 2, 3],
    "one count": [7],
    "equal counts": [5, 5, 5, 5],
    "mostly zeros": [0, 0, 0, 1],
    "many events": [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 0, 5],
    "large counts": [1000123, 999871, 1001007],
    "largest counts": [LARGEST_COUNT, LARGEST_COUNT, 0],
}

# SciPy's search fails on these. Its steps overflow for values near either end of the range of a double. For large
# counts the rounding of its log probabilities hides the last steps toward the maximum.
NOT_SEARCHED = {"smallest values", "largest values", "large counts", "largest counts"}


def exact_mean(values):
    return sum(Fraction(v) for v in values) / len(values)


def to_mpf(fraction):
    return mpf(fraction.numerator) / fraction.denominator


def fit_normal(values):
    mean = exact_mean(values)
    variance = sum((Fraction(v) - mean) ** 2 for v in values) / len(values)
    return {"mean": float(mean), "standardDeviation": float(sqrt(to_mpf(variance)))}


def fit_exponential(values):
    return {"rate": float(1 / exact_mean(values))}


def fit_poisson(values):
    return {"mean": float(exact_mean(values))}


def log_density_normal(x, mean, deviation):
    return -(((mpf(x) - mean) / deviation) ** 2) / 2 - log(deviation) - log(2 * pi) / 2


def log_density_exponential(x, rate):
    return log(rate) - rate * mpf(x)


def log_probability_poisson(k, mean):
    return k * log(mean) - mean - loggamma(k + 1)


def add_up(log_density, values, parameters):
    return sum(log_density(v, *(mpf(p) for p in parameters)) for v in values)


def check_nearby(name, log_density, values, parameters, spreads):
    """Stops if moving any parameter by part of its spread raises the log likelihood."""
    highest = add_up(log_density, values, parameters)
    for i, spread in enumerate(spreads):
        for step in (-0.1, -1e-3, 1e-3, 0.1):
            moved = [mpf(p) for p in parameters]
            moved[i] += step * mpf(spread)
            if not add_up(log_density, values, moved) < highest:
                raise ValueError(f"{name}: moving parameter {i} by {step} raises the log likelihood.")
    return highest


def search(objective, bounds, *, integrality=None):
    """The optimizer for `stats.fit`. It searches everywhere within the limits and then refines the best point."""
    return optimize.differential_evolution(objective, bounds, rng=1, tol=1e-12, atol=1e-12, integrality=integrality)


def check_scipy(name, family, values, bounds, expected, spreads):
    """Stops if SciPy's search ends elsewhere. The curve is flat at its top, so a search finds about half the digits."""
    found = stats.fit(family, values, bounds, optimizer=search)
    if not found.success:
        raise ValueError(f"{name}: SciPy's search failed. {found.message}")
    for parameter, ours in expected.items():
        theirs = getattr(found.params, parameter)
        if not abs(theirs - ours) <= 1e-5 * spreads[parameter]:
            raise ValueError(f"{name}: {parameter} is {ours!r}, but SciPy finds {theirs!r}")


def normal_entry(name, values):
    parameters = fit_normal(values)
    mean, deviation = parameters.values()
    total = check_nearby(name, log_density_normal, values, [mean, deviation], [deviation, deviation])
    checked = name not in NOT_SEARCHED
    if checked:
        low, high = min(values), max(values)
        bounds = {"loc": (low - 1, high + 1), "scale": (1e-3 * deviation, 10 * deviation)}
        expected = {"loc": mean, "scale": deviation}
        check_scipy(name, stats.norm, values, bounds, expected, {"loc": deviation, "scale": deviation})
    return entry(name, values, parameters, total, "norm", {}, checked)


def exponential_entry(name, values):
    parameters = fit_exponential(values)
    rate = parameters["rate"]
    total = check_nearby(name, log_density_exponential, values, [rate], [rate])
    checked = name not in NOT_SEARCHED
    if checked:
        # SciPy moves the distribution by `loc`, and its scale is one over the rate.
        bounds = {"loc": (0, 0), "scale": (0.01 / rate, 100 / rate)}
        check_scipy(name, stats.expon, values, bounds, {"loc": 0, "scale": 1 / rate}, {"loc": 1, "scale": 1 / rate})
    return entry(name, values, parameters, total, "expon", {"loc": 0}, checked)


def poisson_entry(name, values):
    parameters = fit_poisson(values)
    mean = parameters["mean"]
    total = check_nearby(name, log_probability_poisson, values, [mean], [sqrt(mean)])
    checked = name not in NOT_SEARCHED
    if checked:
        bounds = {"mu": (0.01 * mean, 10 * mean), "loc": (0, 0)}
        check_scipy(name, stats.poisson, values, bounds, {"mu": mean, "loc": 0}, {"mu": mean**0.5, "loc": 1})
    return entry(name, values, parameters, total, "poisson", {"loc": 0}, checked)


def entry(name, values, parameters, total, family, fixed, checked):
    print(f"{family}, {name}: {'SciPy agrees' if checked else 'not checked with SciPy'}")
    return {
        "name": name,
        "values": values,
        **parameters,
        "logLikelihood": float(total),
        "scipy": {"distribution": family, "fixed": fixed} if checked else None,
    }


if __name__ == "__main__":
    document = {
        "versions": {p: version(p) for p in ("mpmath", "scipy")},
        "normal": [normal_entry(*c) for c in NORMAL.items()],
        "exponential": [exponential_entry(*c) for c in EXPONENTIAL.items()],
        "poisson": [poisson_entry(*c) for c in POISSON.items()],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "distribution_fits.json").write_text(text, encoding="utf-8", newline="\n")

"""Writes the results that SumOutTests compares with, for a year of change and a mixture of two normal distributions.

Run `uv run --locked sum_out.py` in this directory. It works with probabilities and not with their logarithms. mpmath
has exponents of any size, so none of them rounds to zero. The README says where the counts come from.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import diff, exp, fabs, factorial, fprod, fsum, gamma, log, mp, mpf, pi, sqrt
from scipy import stats

EPSILON = mpf(2) ** -52
# Every tolerance is this many rounding errors of a double times the scale that README.md defines.
ROUNDINGS = 32

# Coal mining accidents in Britain with 10 or more deaths, in each year from 1851 to 1961.
FIRST_YEAR = 1851
ACCIDENTS = [
    4, 5, 4, 1, 0, 4, 3, 4, 0, 6, 3, 3, 4, 0, 2, 6, 3, 3, 5, 4, 5, 3, 1, 4, 4, 1, 5, 5, 3, 4, 2, 5, 2, 2, 3, 4, 2, 1, 3,
    2, 2, 1, 1, 1, 1, 3, 0, 0, 1, 0, 1, 1, 0, 0, 3, 1, 0, 3, 2, 2, 0, 1, 1, 1, 0, 1, 0, 1, 0, 0, 0, 2, 1, 0, 0, 0, 1, 1,
    0, 2, 3, 3, 1, 1, 2, 1, 1, 1, 1, 2, 3, 3, 0, 0, 0, 1, 4, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0,
]  # fmt: skip

# The logarithms of the rate before the change and of the rate after it.
RATES = [(1.1, -0.1), (0.0, 0.0), (3.0, 3.0), (-4.0, 2.0), (5.0, -20.0)]

READINGS = [1.2, 1.9, 2.3, 2.1, 1.6, 2.8, 2.0, 1.4, 4.6, 5.2, 5.9, 4.9, 5.4, 3.5, 5.0, 4.3, 5.7, 5.1, 2.5, 4.8]

# The log odds of the lower group, its mean, the logarithm of the distance to the upper mean and the log scale. The
# fourth has densities near exp(-80000), and the last gives almost everything to one group.
MIXTURES = [
    (0.2, 2.0, 1.1, -0.4),
    (0.0, 3.5, -8.0, 0.3),
    (-1.5, 1.0, 1.5, -1.0),
    (0.4, 1.3, 1.0, -4.5),
    (30.0, 3.0, 0.5, 0.2),
]


def poisson(count, rate):
    return exp(-rate) * rate**count / factorial(count)


def coal_density(u, v):
    """The rates have exponential priors with a mean of 1. The last factor of each is the change of variables."""
    before, after = exp(u), exp(v)
    old = [poisson(y, before) for y in ACCIDENTS]
    new = [poisson(y, after) for y in ACCIDENTS]
    years = len(ACCIDENTS)
    likelihood = fsum(fprod(old[:k]) * fprod(new[k:]) for k in range(years)) / years
    return log(likelihood) - before + u - after + v


def coal_case(point):
    u, v = map(mpf, point)
    before, after = exp(u), exp(v)
    total, years = sum(ACCIDENTS), len(ACCIDENTS)
    logs = sum(log(factorial(y)) for y in ACCIDENTS)
    size = (total + 1) * (1 + fabs(u) + fabs(v)) + (years + 1) * (before + after) + logs + log(years)
    unit = ROUNDINGS * EPSILON
    gradient = [diff(lambda x: coal_density(x, v), u), diff(lambda x: coal_density(u, x), v)]
    # A change in the terms by a share of their size moves the weights of the years by as much.
    slope = total + 1 + (years + 1) * (before + after)
    return {
        "name": f"before={point[0]!r} after={point[1]!r}",
        "inputs": point,
        "value": float(coal_density(u, v)),
        "tolerance": float(unit * size),
        "gradient": [float(g) for g in gradient],
        "gradientTolerance": [float(unit * slope * size)] * 2,
    }


def coal_posterior():
    """For a given year each rate has a gamma distribution, so its integral is known."""
    years = len(ACCIDENTS)
    weights, first, second = [], [], []
    for k in range(years):
        shapes = [mpf(1 + sum(part)) for part in (ACCIDENTS[:k], ACCIDENTS[k:])]
        rates = [mpf(1 + n) for n in (k, years - k)]
        weights.append(fprod(gamma(a) / b**a for a, b in zip(shapes, rates, strict=True)))
        first.append([a / b for a, b in zip(shapes, rates, strict=True)])
        second.append([a * (a + 1) / b**2 for a, b in zip(shapes, rates, strict=True)])
    total = fsum(weights)
    weights = [w / total for w in weights]
    labels = [mpf(FIRST_YEAR + k) for k in range(years)]
    year = fsum(w * t for w, t in zip(weights, labels, strict=True))
    result = {
        "yearMean": year,
        "yearSd": sqrt(fsum(w * (t - year) ** 2 for w, t in zip(weights, labels, strict=True))),
    }
    for i, name in enumerate(("before", "after")):
        mean = fsum(w * m[i] for w, m in zip(weights, first, strict=True))
        result[f"{name}Mean"] = mean
        result[f"{name}Sd"] = sqrt(fsum(w * m[i] for w, m in zip(weights, second, strict=True)) - mean**2)
    return {name: float(value) for name, value in result.items()} | {"yearProbabilities": [float(w) for w in weights]}


def mixture_parts(logit, low, log_gap, log_sd):
    share, sd = 1 / (1 + exp(-logit)), exp(log_sd)
    return [(share, low, sd), (1 - share, low + exp(log_gap), sd)]


def mixture_density(*point):
    parts = mixture_parts(*point)
    return fsum(
        log(fsum(p * exp(-(((mpf(x) - m) / s) ** 2) / 2) / (s * sqrt(2 * pi)) for p, m, s in parts)) for x in READINGS
    )


def mixture_case(point):
    exact = [mpf(x) for x in point]
    parts = mixture_parts(*exact)
    value = mixture_density(*exact)
    if max(map(abs, point)) < 2:
        direct = sum(
            log(mpf(float(sum(float(p) * stats.norm.pdf(x, float(m), float(s)) for p, m, s in parts))))
            for x in READINGS
        )
        if fabs(direct - value) > mpf("1e-10"):
            raise SystemExit(f"SciPy gives {direct} for {point}, and mpmath gives {value}.")

    # The size of the terms of both groups for each reading, and of their derivatives.
    sizes, slopes = [], []
    for x in READINGS:
        z = [fabs(mpf(x) - m) / s for _, m, s in parts]
        sizes.append(sum(1 + fabs(log(p)) + fabs(log(s)) + d * d for d, (p, _, s) in zip(z, parts, strict=True)))
        slopes.append(1 + sum(d * d + d * (1 + fabs(m)) / s for d, (_, m, s) in zip(z, parts, strict=True)))

    unit = ROUNDINGS * EPSILON
    orders = [tuple(int(i == j) for j in range(4)) for i in range(4)]
    gradient = [float(diff(mixture_density, tuple(exact), order)) for order in orders]
    return {
        "name": " ".join(map(repr, point)),
        "inputs": point,
        "value": float(value),
        "tolerance": float(unit * sum(sizes)),
        "gradient": gradient,
        "gradientTolerance": [float(unit * sum(a * b for a, b in zip(sizes, slopes, strict=True)))] * 4,
    }


def main():
    mp.dps = 80
    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "firstYear": FIRST_YEAR,
        "accidents": ACCIDENTS,
        "coal": [coal_case(point) for point in RATES],
        "coalPosterior": coal_posterior(),
        "readings": READINGS,
        "mixture": [mixture_case(point) for point in MIXTURES],
    }
    path = Path(__file__).with_name("sum_out.json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

"""Writes the log-sums and derivatives that LogSumExpTests compares with.

Run `uv run --locked log_sum_exp.py` in this directory. It adds up the exponentials directly with 60 digits and
exponents of any size, so nothing rounds to zero or overflows. It takes every input as the exact value of its double,
and stops if SciPy disagrees.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import exp, fabs, log, mp, mpf
from scipy.special import logsumexp

EPSILON = mpf(2) ** -52
# Every tolerance is this many rounding errors of a double times the scale that README.md defines.
ROUNDINGS = 16

VECTORS = [
    [-1e6], [-745.5], [-1e-300], [0.0], [709.9], [1e6],
    [-1e6] * 2, [-800.0] * 3, [-0.6931471805599453] * 2, [0.0] * 7, [1e6] * 5, [-1e6] * 300,
    [-1e6, 1e6], [1e6, -1e6, 0.0], [1e6, 999999.5, 999998.25, -1e6], [-1e6, -1000000.5, -999999.875],
    [-800.0, -801.0, -802.5], [-745.2, -745.1, -746.0], [710.0, 711.0, 709.0], [-700.0, -1400.0, -701.0],
    [0.0, -36.0], [0.0, -37.5], [0.0, -699.0], [0.0, -701.0], [-744.0, 0.0], [0.0, -746.0], [1.0, 0.9999999999999999],
    [-1e-5, -12.0], [-1e-17, -40.0], [-1.2, -0.3, -2.5, 0.7, 1e-9], [-0.9189385332046728, -3.4189385332046728],
]  # fmt: skip

# Pairs with one value for each row, combined element by element.
PAIRS = [
    (-1e6, -1e6), (-1e6, 1e6), (1e6, -1e6), (1e6, 1e6), (1e6, 999999.5), (-1e6, -1000000.5), (0.0, 0.0),
    (-800.0, -801.0), (-801.0, -800.0), (-745.2, -745.1), (710.0, 711.0), (0.0, -36.0), (0.0, -37.5), (-699.0, 0.0),
    (0.0, -701.0), (0.0, -744.0), (-746.0, 0.0), (-0.6931471805599453, -0.6931471805599453), (-1e-5, -12.0),
    (-1e-17, -40.0), (0.3, -0.2), (1.0, 0.9999999999999999),
]  # fmt: skip

# Two terms of 0, and then a number of equal smaller terms. The test also takes them in the opposite order.
TIES = [(254, -37.0), (254, -36.5), (20_000, -43.0), (200_000, -43.0)]

# A factor and two probabilities. The result is the factor times the logarithm of their total. The first share is below
# the range of a double, and the derivative for the first probability is not.
SCALES = [
    (1e30, 1e-300, 1e30),
    (1e10, 1e-305, 1e8),
    (-1e30, 1e-300, 1e30),
    (1e200, 1e-300, 1e199),
    (1e300, 1e-307, 1e305),
]

# The number of terms, their center and their width. The test repeats the arithmetic of `spread`.
SPREADS = [(3000, -800.0, 3.0), (5000, 0.0, 1e6), (5000, 1e6, 0.5), (10_000, -1e6, 40.0), (4097, 250.0, 2000.0)]


def spread(count, center, width):
    return [center + (width * (((i * 7919) % count) / count)) for i in range(count)]


def case(name, terms, value, slack, weights, scales, **inputs):
    unit = ROUNDINGS * EPSILON
    if fabs(value - mpf(float(logsumexp(np.array(terms))))) > mpf("1e-12") * (1 + fabs(value)):
        raise SystemExit(f"SciPy disagrees for {name}.")
    return {
        "name": name,
        **inputs,
        "value": float(value),
        "tolerance": float(unit * slack),
        "gradient": [float(w) for w in weights],
        "gradientTolerance": [float(unit * s) for s in scales],
    }


def log_sum(terms):
    x = [mpf(t) for t in terms]
    powers = [exp(t) for t in x]
    total = sum(powers)
    value = log(total)
    weights = [p / total for p in powers]
    largest = max(x)
    distances = [largest - t for t in x]
    # The average distance from the largest term. Each exponential carries the rounding of its own distance.
    average = sum(w * d for w, d in zip(weights, distances, strict=True))
    slack = 1 + fabs(largest) + fabs(value) + average
    return value, slack, weights, [w * (1 + d + average) for w, d in zip(weights, distances, strict=True)]


def vector_case(terms):
    name = f"{terms[0]!r} x {len(terms)}" if len(terms) > 5 else ", ".join(map(repr, terms))
    return case(name, terms, *log_sum(terms), inputs=terms)


def spread_case(count, center, width):
    terms = spread(count, center, width)
    value, slack, weights, scales = log_sum(terms)
    rows = [*range(0, count, count // 9), max(range(count), key=terms.__getitem__)]
    name = f"count={count} center={center!r} width={width!r}"
    return case(
        name,
        terms,
        value,
        slack,
        [weights[i] for i in rows],
        [scales[i] for i in rows],
        count=count,
        center=center,
        width=width,
        rows=rows,
    )


def tie_case(count, small):
    terms = [0.0, 0.0] + [small] * count
    value, slack, weights, scales = log_sum(terms)
    return case(
        f"count={count} small={small!r}",
        terms,
        value,
        slack,
        [weights[0], weights[-1]],
        [scales[0], scales[-1]],
        count=count,
        small=small,
    )


def scale_case(scale, first, second):
    x = [mpf(first), mpf(second)]
    total = x[0] + x[1]
    value = log(total)
    logs = [fabs(log(t)) for t in x]
    # A share carries the rounding of both logarithms, and of the distance between them.
    slack = 1 + sum(logs)
    size = fabs(mpf(scale))
    return {
        "name": f"scale={scale!r} first={first!r} second={second!r}",
        "scale": scale,
        "inputs": [first, second],
        "value": float(scale * value),
        "tolerance": float(ROUNDINGS * EPSILON * size * (1 + max(logs) + fabs(value))),
        "gradient": [float(scale / total)] * 2,
        "gradientTolerance": [float(ROUNDINGS * EPSILON * size / total * slack)] * 2,
    }


def main():
    mp.dps = 60
    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "vectors": [vector_case(terms) for terms in VECTORS],
        "pairs": [vector_case(list(pair)) for pair in PAIRS],
        "ties": [tie_case(*c) for c in TIES],
        "scales": [scale_case(*c) for c in SCALES],
        "spreads": [spread_case(*c) for c in SPREADS],
    }
    path = Path(__file__).with_name("log_sum_exp.json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

"""Writes the densities and derivatives that DistributionReferenceTests compares with.

Run `uv run --locked distributions.py` in this directory. It evaluates the textbook formulas from log gamma and
digamma values, with enough digits that their differences are exact for a double. It takes every input as the exact
value of its double, and stops if SciPy disagrees on a case where SciPy is accurate.
"""

import json
from importlib.metadata import version
from math import inf, nextafter
from pathlib import Path

from mpmath import exp, fabs, log, log1p, loggamma, mp, mpf, pi, psi
from scipy import stats

EPSILON = mpf(2) ** -52
# Every tolerance is this many rounding errors of a double times the scale that README.md defines.
ROUNDINGS = 16
LARGEST_COUNT = 2**31 - 1

GAMMA = [1e-300, 1e-10, 0.001, 0.3, 0.5, 1.0, 1.4616321449683622, 2.0, 2.5, 7.25, 11.999, 12.0, 40.5, 1e5, 1e15, 1e300]


def below(x):
    return nextafter(x, -inf)


def above(x):
    return nextafter(x, inf)


# Shapes, then the log odds.
BETA = [
    (2.0, 3.0, -0.4), (1.0, 1.0, 0.0), (0.5, 0.5, 1.5), (30.0, 4.0, 2.2), (30.0, 4.0, -3.0),
    (1e-10, 2.0, -5.0), (1e-10, 1e-10, 0.7), (1e-300, 1.5, -0.2), (0.01, 0.02, -1000.0), (0.01, 0.02, 1000.0),
    (3.0, 0.5, 40.0), (3.0, 0.5, -40.0), (2.0, 700.0, -800.0), (1e-3, 1e6, -30.0),
    (1e6, 1e6, 0.001), (1e6, 3e6, -1.1), (1e6, 1.0, 14.0), (1e12, 2e12, -0.6931475), (1e15, 1e15, 1e-8),
    (1e15, 2.5, 34.0), (1e100, 1e100, 1e-50), (1e300, 1e300, 1e-150),
    (1e-200, 1e-200, -500.0), (1e-200, 1e-200, 500.0), (1e-200, 1e-200, -700.0), (1e-100, 1e300, -750.0),
    (1e300, 1e-15, 725.0), (1e-20, 1e-40, -0.5), (1e-40, 1e-20, 3.0),
]  # fmt: skip

# Successes, trials and shapes.
BETA_BINOMIAL = [
    (3, 10, 2.0, 3.0), (0, 10, 2.0, 3.0), (10, 10, 2.0, 3.0), (0, 1, 0.7, 0.2), (1, 1, 0.7, 0.2), (7, 20, 1.0, 1.0),
    (3, 10, 1e-10, 2.0), (0, 10, 1e-10, 2.0), (3, 10, 1e-10, 1e-10), (10, 10, 1e-10, 1e-10), (0, 10, 1e-10, 1e-10),
    (3, 10, 1e-300, 1.5), (0, 10, 1.5, 1e-300), (3, 10, 0.01, 1e6), (0, 1000, 0.01, 1e6),
    (300, 1000, 40.0, 90.0), (300, 1000, 1e15, 7e15), (0, 1000, 1e15, 7e15), (1000, 1000, 1e15, 7e15),
    (3, 10, 1e-9, 1.0), (10, 10, 1e12, 1e-3), (9, 10, 1e12, 1e-3), (300, 1000, 3e8, 7e8),
    (1_000_000, 4_000_000, 2.5e5, 7.5e5), (1_000_000, 4_000_000, 1e12, 3e12), (1_000_000, 4_000_000, 1e13, 3.0001e13),
    (LARGEST_COUNT // 3, LARGEST_COUNT, 0.4, 0.9), (LARGEST_COUNT // 3, LARGEST_COUNT, 1e9, 2e9),
    (LARGEST_COUNT // 3, LARGEST_COUNT, 1e15, 2e15), (0, LARGEST_COUNT, 2.0, 3.0),
    (LARGEST_COUNT, LARGEST_COUNT, 2.0, 3.0), (1, LARGEST_COUNT, 1e-5, 1e5), (0, LARGEST_COUNT, 1e-12, 50.0),
    (LARGEST_COUNT, LARGEST_COUNT, 1e15, 1e-3), (3, 10, 1e100, 2e100), (3, 10, 3e299, 7e299),
    (0, 1, 1e-200, 1e-200), (1, 1, 1e-200, 1e-200), (3, 10, 1e-200, 1e-200), (1, 1, 1e-20, 1e-40),
    (0, 1, 1e-20, 1e-40), (4, 9, 1e-20, 1e-40), (0, LARGEST_COUNT, 1e-300, 1e-305), (3, 10, 2.0, 1e305),
    # A shape, the sum of the shapes, a shape plus its count, and the total, on both sides of 1/2 and of 12.
    (3, 10, below(0.5), 2.0), (3, 10, 0.5, 2.0), (3, 10, above(0.5), 2.0), (0, 10, 2.0, below(0.5)), (0, 10, 2.0, 0.5),
    (3, 10, 0.25, below(0.25)), (3, 10, 0.25, 0.25), (3, 10, 0.25, above(0.25)),
    (3, 10, below(12.0), 2.0), (3, 10, 12.0, 2.0), (3, 10, above(12.0), 2.0), (3, 10, 2.0, below(12.0)),
    (3, 10, 5.0, below(7.0)), (3, 10, 5.0, 7.0), (9, 10, 3 - 2**-50, 2.0), (9, 10, 3.0, 2.0), (1, 10, 2.0, 3 - 2**-50),
    (1, 10, 2.0, 3.0), (3, 7, 2.0, 3 - 2**-49), (3, 7, 2.0, 3.0),
    # Cells whose expected values are 1/2 and 3/2 times the observed ones, first for the shapes and then for the counts.
    (2, 2, below(1.0), 1.0), (2, 2, 1.0, 1.0), (2, 2, above(1.0), 1.0),
    (1, 2, below(8.0), 2.0), (1, 2, 8.0, 2.0), (1, 2, above(8.0), 2.0),
    # Both sides of the limits for the vector kernels.
    (3, 10, below(1e-100), 2.0), (3, 10, 1e-100, 2.0), (0, 10, 1e-100, 1e-100), (3, 10, 1e-100, 1e100),
    (4, 9, 1e100, 1e-100), (3, 10, 2.0, 1e100), (3, 10, 2.0, above(1e100)),
    (240, 800, 6.3, 15.2), (0, 800, 0.05, 9.0), (800, 800, 20.0, 0.3), (799, 800, 0.2, 24.0), (5, 800, 0.4999, 13.0),
]  # fmt: skip

# The log odds, the concentration and the derivative of the density for the shape. Below -700 the probability alone is
# too small for a double with all its digits.
BETA_SHAPES = [
    (0.0, 2.5, 1.0), (1e-10, 3.0, -2.0), (-1e-10, 3.0, 0.7), (0.4, 1e-300, 1e10), (-2.0, 1e300, 1e-5),
    (37.0, 25.0, 0.3), (-37.0, 25.0, 0.3), (-699.0, 1e5, 1e10), (-700.0, 1e5, 1e10), (below(-700.0), 1e5, 1e10),
    (-745.0, 1e50, 1e40), (-1000.0, 1e300, 1e200), (-1400.0, 1e308, 1e305), (-3000.0, 1e308, 1e308),
    (700.0, 25.0, 1e20), (above(700.0), 25.0, 1e20), (1000.0, 1e300, 1e-5),
]  # fmt: skip

# Category counts and their shapes.
DIRICHLET_MULTINOMIAL = [
    ([3, 4, 2, 1], [1.95, 2.6, 1.3, 0.65]),
    ([10, 0, 0, 0], [1.95, 2.6, 1.3, 0.65]),
    ([0, 0, 5, 2], [1.95, 2.6, 1.3, 0.65]),
    ([0, 0, 0, 0], [1.95, 2.6, 1.3, 0.65]),
    ([1, 7, 0, 9], [1.95, 2.6, 1.3, 0.65]),
    ([0, 1, 0], [0.1, 0.6, 0.3]),
    ([0, 3, 2], [1e-300, 1e-10, 0.5]),
    ([3, 2, 5], [3e299, 1e299, 6e299]),
    ([1, LARGEST_COUNT - 3, 2], [0.25, 1.5, 2.0]),
    ([3, 7], [2.0, 3.0]),
    ([0, 1, 0, 0, 2, 0, 0, 1], [0.3] * 8),
    ([0, 0, 0, 12], [2.0, 3.0, 0.5, 1.5]),
    ([0, 0, 0], [1e-300, 1.5, 1e300]),
    ([1, 0, 3], [1e-10, 2.0, 1e-5]),
    ([0, 0, 3], [1e-10, 1e-10, 1e-10]),
    ([5, 1, 0, 2], [1e-200, 1e-200, 1e-200, 1e-200]),
    ([1, 2, 3], [1.0, 1e-20, 1e20]),
    ([1000, 0, 0, 0], [0.01, 1e6, 1.0, 1.0]),
    ([300, 200, 500], [40.0, 30.0, 90.0]),
    ([300, 200, 500], [1e15, 3e15, 2e15]),
    ([1_000_000, 2_000_000, 500_000], [1e12, 2e12, 5e11]),
    ([LARGEST_COUNT // 3, LARGEST_COUNT // 3, LARGEST_COUNT // 3], [0.4, 0.9, 2.0]),
    ([LARGEST_COUNT // 3, 0, LARGEST_COUNT // 2], [1e9, 2e9, 1e9]),
]

# Successes, trials and the probability.
BINOMIAL_PROBABILITY = [
    (3, 10, 0.3), (0, 10, 0.3), (10, 10, 0.3), (0, 1, 0.5), (1, 1, 0.5), (3, 10, 1e-300), (0, 10, 1e-300),
    (7, 10, 1 - 2**-53), (10, 10, 1 - 2**-53), (300, 1000, 0.29), (1_000_000, 4_000_000, 0.25),
    (LARGEST_COUNT // 3, LARGEST_COUNT, 0.3334), (1, LARGEST_COUNT, 1e-9), (0, LARGEST_COUNT, 1e-20),
    (LARGEST_COUNT - 1, LARGEST_COUNT, 1 - 1e-9), (LARGEST_COUNT, LARGEST_COUNT, 1 - 1e-9),
]  # fmt: skip

# Successes, trials and the log odds.
BINOMIAL_LOGIT = [
    (3, 10, -0.8), (0, 10, -0.8), (10, 10, -0.8), (0, 1, 0.0), (1, 1, 0.0), (3, 10, -700.0), (3, 10, 700.0),
    (0, 10, -700.0), (10, 10, 1000.0), (9, 10, 40.0), (300, 1000, -0.9), (1_000_000, 4_000_000, -1.0986),
    (LARGEST_COUNT // 3, LARGEST_COUNT, -0.693), (0, LARGEST_COUNT, -50.0), (LARGEST_COUNT, LARGEST_COUNT, 37.0),
]  # fmt: skip

# Events, then the rate.
POISSON_RATE = [
    (3, 2.5), (0, 2.5), (1, 1.0), (0, 1e-300), (3, 1e-300), (2, 1e-200), (40, 37.5), (1000, 950.0), (3, 700.0),
    (1_000_000, 1.001e6), (LARGEST_COUNT, 2147480000.0), (0, 1e9), (LARGEST_COUNT, 1.0), (5, 1e300),
]  # fmt: skip

# Events, then the logarithm of the rate.
POISSON_LOG = [
    (3, 0.9), (0, 0.9), (1, 0.0), (0, -1000.0), (3, -1000.0), (40, 3.6), (1000, 6.85), (1_000_000, 13.816),
    (LARGEST_COUNT, 21.4875), (LARGEST_COUNT, -700.0), (0, 700.0), (7, 700.0),
]  # fmt: skip

# Inclusive limits, then the rate or its logarithm.
POISSON_RANGES = [
    (1, 9, 4.0, False), (1, 9, 1e-300, False), (1, 9, 1e5, False), (1, 9, 1e300, False),
    (0, 2, 1e-6, False), (0, 9, 15.0, False), (5, 8, 1.3, False), (100, 107, 1e-10, False),
    (990, 1010, 1000.0, False), (LARGEST_COUNT - 4, LARGEST_COUNT, 2147483646.0, False),
    (1, 9, -1000.0, True), (1, 9, -740.0, True), (1, 9, 0.9, True), (1, 9, 12.0, True),
    (1, 9, 700.0, True), (0, 1, -20.0, True), (37, 43, 3.7, True), (100, 107, -1000.0, True),
]  # fmt: skip

# Log mean, log standard deviation, then the logarithm of the value.
LOG_NORMAL = [
    (0.0, 1.0, 0.0), (0.3, 0.5, 1.7), (-2.0, 3.0, -9.0), (0.0, 1e-8, 3e-8), (5.0, 1e-3, 5.01), (0.0, 1e6, 600.0),
    (700.0, 2.0, 705.0), (-700.0, 2.0, -705.0), (1.0, 0.1, -20.0),
]  # fmt: skip

SMALLEST, LARGEST = 5e-324, 1.7976931348623157e308

# Scale, then an observed value.
HALF_NORMAL_DATA = [
    (1.0, 0.0), (0.7, 0.0), (0.7, 0.3), (2.0, 5.5), (1e-8, 3e-8), (1e6, 600.0), (1e200, 3e199), (1.0, SMALLEST),
    (1e300, LARGEST), (1e-300, 2e-300), (3.0, 90.0), (2.0, 3e154),
]  # fmt: skip

# Log mean, log standard deviation, then an observed value.
LOG_NORMAL_DATA = [
    (0.0, 1.0, 1.0), (0.3, 0.5, 5.0), (-2.0, 3.0, 1e-4), (0.0, 1e-8, 1.00000003), (5.0, 1e-3, 150.0), (0.0, 1e6, 1e260),
    (700.0, 2.0, 1e306), (-740.0, 2.0, SMALLEST), (709.0, 1.0, LARGEST), (1.0, 0.1, 2e-9), (0.0, 10.0, 1 + 2**-30),
    (3e154, 2.0, 1.0),
]  # fmt: skip

# Shapes, then an observed value.
BETA_DATA = [
    (2.0, 3.0, 0.4), (1.0, 1.0, 0.5), (1.0, 1.0, 1e-300), (1.0, 1.0, 1 - 2**-53), (0.5, 0.5, 0.82), (30.0, 4.0, 0.9),
    (30.0, 4.0, 0.05), (2.0, 8.0, 0.25), (2.0, 8.0, 0.75), (0.5, 2.0, SMALLEST), (3.0, 0.5, SMALLEST),
    (0.5, 3.0, 1 - 2**-53), (3.0, 0.5, 1 - 2**-53), (1e-10, 2.0, 0.007), (1e-300, 1.5, 0.45), (0.01, 0.02, 1e-200),
    (1e-3, 1e6, 1e-13), (1e6, 1e6, 0.50025), (1e6, 3e6, 0.2498), (1e12, 2e12, 0.33333333),
    (1e15, 1e15, 0.5 + 2**-28), (1e10, 1e10, 0.49998), (1e15, 2.5, 1 - 2**-50),
    (2.0**48, 3 * 2.0**48, 0.25), (3 * 2.0**48, 2.0**48, 0.75), (2.0**300, 3 * 2.0**300, 0.25), (1e15, 9e15, 0.1),
    (9e15, 1e15, 0.9), (1e15, 9e15, 0.1 + 2**-56), (0.1, 1e15, 1e-16), (1e15, 0.1, 1 - 2**-53),
]  # fmt: skip


def misfit(observed, expected):
    """O ln(O / E) - O + E, which is E for an O of zero."""
    return expected if observed == 0 else observed * log(observed / expected) - observed + expected


def remainder_size(z):
    """The size of ln(z) - psi(z) - 1 / z, which is about -ln(z) near zero and 1 / z for a large z."""
    return (1 + fabs(log(min(z, mpf(1))))) / (1 + z)


def case(name, inputs, value, value_scale, derivatives, scales, **extra):
    unit = ROUNDINGS * EPSILON
    return {
        "name": name,
        "inputs": inputs,
        "value": float(value),
        "tolerance": float(unit * value_scale),
        "gradient": [float(d) for d in derivatives],
        "gradientTolerance": [float(unit * s) for s in scales],
        **extra,
    }


def check(name, value, scipy_value, relative=1e-8):
    if fabs(value - mpf(float(scipy_value))) > relative * (1 + fabs(value)):
        raise SystemExit(f"SciPy gives {scipy_value} for {name}, and mpmath gives {value}.")


def gamma_case(z):
    x = mpf(z)
    return case(f"{z!r}", [z], loggamma(x), 1 + (1 + x) * fabs(log(x)), [psi(0, x)], [1 + fabs(log(x)) + 1 / x])


def beta_scales(a, b, x, y, shift):
    """The scales of the density and of its derivatives for both shapes and the log odds."""
    total = a + b
    excess = fabs(b * x - a * y)
    size = excess + a * y * shift
    logs = fabs(log(a)) + fabs(log(b)) + fabs(log(total))
    return 1 + logs + excess * shift + misfit(a, total * x) + misfit(b, total * y), [
        b / (a * total) + remainder_size(a) + size / a + fabs(log(total * x / a)),
        a / (b * total) + remainder_size(b) + size / b + fabs(log(total * y / b)),
        size,
    ]


def beta_case(alpha, beta, logit):
    a, b, u = mpf(alpha), mpf(beta), mpf(logit)
    total = a + b
    log_x, log_y = -log1p(exp(-u)), -log1p(exp(u))
    x, y = exp(log_x), exp(log_y)
    density = (a - 1) * log_x + (b - 1) * log_y + loggamma(total) - loggamma(a) - loggamma(b)
    jacobian = log_x + log_y
    # Near the logit ln(a / b) the density depends on the distance from it, and so on the rounding of that logarithm.
    balance = log(a / b)
    scale, scales = beta_scales(a, b, x, y, fabs(balance) if fabs(u - balance) <= 1 else mpf(0))
    name = f"alpha={alpha!r} beta={beta!r} logit={logit!r}"
    if max(alpha, beta) <= 1e4 and min(alpha, beta) >= 1e-3 and abs(logit) < 30:
        check(name, density, stats.beta.logpdf(float(x), alpha, beta))
    return case(
        name,
        [alpha, beta, logit],
        density + jacobian,
        scale,
        [log_x - psi(0, a) + psi(0, total), log_y - psi(0, b) + psi(0, total), a * y - b * x],
        scales,
        jacobian=float(jacobian),
    )


def beta_binomial_case(successes, trials, alpha, beta):
    a, b, k, m = mpf(alpha), mpf(beta), mpf(successes), mpf(trials - successes)
    shapes, n = a + b, k + m
    total = shapes + n
    value = loggamma(n + 1) - loggamma(k + 1) - loggamma(m + 1)
    value += loggamma(a + k) + loggamma(b + m) - loggamma(total)
    value += loggamma(shapes) - loggamma(a) - loggamma(b)
    cells = [
        (a, (a + k) * shapes / total),
        (b, (b + m) * shapes / total),
        (k, (a + k) * n / total),
        (m, (b + m) * n / total),
    ]
    excess = fabs(k * b - m * a) / total
    name = f"successes={successes} trials={trials} alpha={alpha!r} beta={beta!r}"
    if max(alpha, beta, trials) <= 1e4 and min(alpha, beta) >= 1e-3:
        check(name, value, stats.betabinom.logpmf(successes, trials, alpha, beta))
    logs = sum(fabs(log(z)) for z in (a, b, shapes, a + k, b + m, total, n))
    common = psi(0, shapes) - psi(0, total)
    # What is left of the reciprocals in the digamma values after the large ones cancel.
    reciprocals = [b / (a * shapes) if k else n / (shapes * total), a / (b * shapes) if m else n / (shapes * total)]
    return case(
        name,
        [successes, trials, alpha, beta],
        value,
        1 + logs + sum(misfit(o, e) for o, e in cells),
        [psi(0, a + k) - psi(0, a) + common, psi(0, b + m) - psi(0, b) + common],
        [
            r + remainder_size(o) + excess / o + fabs(log(e / o))
            for r, (o, e) in zip(reciprocals, cells[:2], strict=True)
        ],
    )


def beta_shape_case(logit, concentration, weight):
    """A shape k p for the log odds of p, and its derivatives for the log odds and k, both times the weight."""
    k, w, p = mpf(concentration), mpf(weight), 1 / (1 + exp(-mpf(logit)))
    derivatives = [w * k * p * (1 - p), w * p]
    name = f"logit={logit!r} concentration={concentration!r} weight={weight!r}"
    return case(name, [logit, concentration, weight], k * p, k * p, derivatives, map(fabs, derivatives))


def dirichlet_multinomial_case(counts, shapes):
    # The joint mass, without splitting a row into conditional counts.
    n = sum(counts)
    alpha = list(map(mpf, shapes))
    total = sum(alpha)
    value = loggamma(n + 1) + (loggamma(total) - loggamma(total + n))
    loss = psi(0, total + n) - psi(0, total)
    gains = []
    for k, a in zip(counts, alpha, strict=True):
        value += (loggamma(a + k) - loggamma(a)) - loggamma(k + 1)
        gains.append(psi(0, a + k) - psi(0, a))
    name = f"counts={counts} shapes={shapes}"
    if 0 < n <= 1e4 and max(shapes) <= 1e4 and min(shapes) >= 1e-3:
        check(name, value, stats.dirichlet_multinomial.logpmf(counts, shapes, n))
    width = len(counts)
    scale = width * (1 + fabs(value) + log1p(n)) + sum(fabs(log(a)) for a in alpha)
    return case(
        name,
        shapes,
        value,
        scale if n else 0,
        [gain - loss for gain in gains],
        [width * (gain + loss) for gain in gains],
        counts=counts,
    )


def binomial_case(successes, trials, parameter, is_logit):
    k, m, z = mpf(successes), mpf(trials - successes), mpf(parameter)
    log_p = -log1p(exp(-z)) if is_logit else log(z)
    log_q = -log1p(exp(z)) if is_logit else log1p(-z)
    p, q = exp(log_p), exp(log_q)
    combinations = loggamma(k + m + 1) - loggamma(k + 1) - loggamma(m + 1)
    value = combinations + k * log_p + m * log_q
    gains, losses = (k * q, m * p) if is_logit else (k / p, m / q)
    name = f"successes={successes} trials={trials} {'logit' if is_logit else 'probability'}={parameter!r}"
    if trials <= 1e4 and min(p, q) > 1e-10:
        check(name, value, stats.binom.logpmf(successes, trials, float(p)))
    return case(
        name,
        [successes, trials, parameter],
        value,
        1 + combinations + k * fabs(log_p) + m * fabs(log_q),
        [gains - losses],
        [gains + losses],
    )


def poisson_case(events, parameter, is_log):
    k, z = mpf(events), mpf(parameter)
    rate, log_rate = (exp(z), z) if is_log else (z, log(z))
    factorial = loggamma(k + 1)
    value = k * log_rate - rate - factorial
    gain, loss = (k, rate) if is_log else (k / rate, mpf(1))
    name = f"events={events} {'log' if is_log else 'rate'}={parameter!r}"
    if events <= 1e4 and 1e-10 < rate < 1e4:
        check(name, value, stats.poisson.logpmf(events, float(rate)))
    return case(
        name,
        [events, parameter],
        value,
        1 + k * fabs(log_rate) + rate + factorial,
        [gain - loss],
        [gain + loss],
    )


def poisson_range_case(lower, upper, parameter, is_log):
    rate = exp(mpf(parameter)) if is_log else mpf(parameter)
    counts = range(lower, upper + 1)
    # Factor out exp(-rate) and differentiate the remaining polynomial term by term.
    terms = [rate**k / mp.factorial(k) for k in counts]
    total = sum(terms)
    value = log(total) - rate
    mean = sum(k * term for k, term in zip(counts, terms, strict=True)) / total
    slope = mean - rate if is_log else mean / rate - 1
    name = f"events={lower}..{upper} {'log' if is_log else 'rate'}={parameter!r}"
    if upper < 1e4 and 1e-5 < rate < 100:
        check(name, value, log(float(stats.poisson.pmf(list(counts), float(rate)).sum())))
    return case(
        name,
        [lower, upper, parameter],
        value,
        fabs(value) + (fabs(slope) if is_log and lower > 0 else 0),
        [slope],
        [fabs(slope) if lower == 0 else mean + rate if is_log else mean / rate + 1],
        isLog=is_log,
    )


def log_normal_case(log_mean, log_sd, log_value):
    mu, sigma, u = mpf(log_mean), mpf(log_sd), mpf(log_value)
    x = exp(u)
    z = (log(x) - mu) / sigma
    density = -log(x * sigma) - log(2 * pi) / 2 - z * z / 2
    name = f"logMean={log_mean!r} logSd={log_sd!r} logValue={log_value!r}"
    if abs(log_value) < 30:
        check(name, density, stats.lognorm.logpdf(float(x), log_sd, scale=float(exp(mu))))
    return case(
        name,
        [log_mean, log_sd, log_value],
        density + u,
        1 + fabs(log(sigma)) + z * z,
        [z / sigma, (z * z - 1) / sigma, -z / sigma],
        [fabs(z) / sigma, (1 + z * z) / sigma, fabs(z) / sigma],
        jacobian=float(u),
    )


def half_normal_data_case(scale, observed):
    s, x = mpf(scale), mpf(observed)
    z = x / s
    value = log(2 / pi) / 2 - log(s) - z * z / 2
    name = f"scale={scale!r} observed={observed!r}"
    if 1e-6 < scale < 1e6 and observed < 1e150:
        check(name, value, stats.halfnorm.logpdf(observed, scale=scale))
    return case(
        name,
        [scale, observed],
        value,
        1 + fabs(log(s)) + z * z,
        [(z * z - 1) / s],
        [(1 + z * z) / s],
    )


def log_normal_data_case(log_mean, log_sd, observed):
    mu, sigma, x = mpf(log_mean), mpf(log_sd), mpf(observed)
    u = log(x)
    z = (u - mu) / sigma
    value = -u - log(sigma) - log(2 * pi) / 2 - z * z / 2
    # A double holds the logarithm of the value with a relative error, and the density depends on it through z.
    shift = fabs(u) / sigma
    name = f"logMean={log_mean!r} logSd={log_sd!r} observed={observed!r}"
    if 1e-20 < observed < 1e20 and log_sd > 1e-6 and abs(log_mean) < 700:
        check(name, value, stats.lognorm.logpdf(observed, log_sd, scale=float(exp(mu))))
    return case(
        name,
        [log_mean, log_sd, observed],
        value,
        1 + fabs(log(sigma)) + z * z + fabs(u) + fabs(z) * shift,
        [z / sigma, (z * z - 1) / sigma],
        [(fabs(z) + shift) / sigma, (1 + z * z + 2 * fabs(z) * shift) / sigma],
        jacobian=float(u),
    )


def beta_data_case(alpha, beta, observed):
    a, b, x = mpf(alpha), mpf(beta), mpf(observed)
    log_x, log_y = log(x), log1p(-x)
    y, total = 1 - x, a + b
    value = (a - 1) * log_x + (b - 1) * log_y + loggamma(total) - loggamma(a) - loggamma(b)
    # A double holds the value exactly, so nothing shifts. The change of variables adds the size of its two logarithms.
    scale, scales = beta_scales(a, b, x, y, mpf(0))
    name = f"alpha={alpha!r} beta={beta!r} observed={observed!r}"
    if max(alpha, beta) <= 1e4 and min(alpha, beta) >= 1e-3 and 1e-10 < observed < 1 - 1e-10:
        check(name, value, stats.beta.logpdf(observed, alpha, beta))
    return case(
        name,
        [alpha, beta, observed],
        value,
        scale + fabs(log_x) + fabs(log_y),
        [log_x - psi(0, a) + psi(0, total), log_y - psi(0, b) + psi(0, total)],
        scales[:2],
        jacobian=float(log_x + log_y),
    )


def gamma_density_case(shape, rate, value, prior, scaled=False):
    """With scaled, the second input is the scale, and b is its exact reciprocal."""
    a, b, u = map(mpf, (shape, rate, value))
    b = 1 / b if scaled else b
    x = exp(u) if prior else u
    z = b * x
    density = a * log(b) + (a - 1) * log(x) - z - loggamma(a)
    name = f"shape={shape!r} {'scale' if scaled else 'rate'}={rate!r} value={value!r}"
    if 0.01 < a < 100 and 0.01 < b < 100 and 1e-10 < x < 1e10:
        check(name, density, stats.gamma.logpdf(float(x), shape, scale=rate if scaled else 1 / rate))
    derivatives = [log(z) - psi(0, a), (z - a) * b if scaled else a / b - x]
    shift = fabs(log(a / b)) if prior and fabs(log(z / a)) < 1 else 0
    excess = fabs(a - z) + a * shift
    scales = [fabs(log(z / a)) + 1 / a + shift, excess * b if scaled else excess / b]
    if prior:
        derivatives.append(a - z)
        scales.append(excess)
    return case(
        name,
        [shape, rate, value],
        density + (u if prior else 0),
        1 + fabs(log(a)) + misfit(a, z) + excess * shift + (0 if prior else fabs(log(x))),
        derivatives,
        scales,
    )


def inverse_gamma_case(shape, scale, value, prior):
    a, b, u = map(mpf, (shape, scale, value))
    x = exp(u) if prior else u
    z = b / x
    density = a * log(b) - (a + 1) * log(x) - z - loggamma(a)
    name = f"shape={shape!r} scale={scale!r} value={value!r}"
    if 0.01 < a < 100 and 0.01 < b < 100 and 1e-10 < x < 1e10:
        check(name, density, stats.invgamma.logpdf(float(x), shape, scale=scale), relative=1e-12)
    # The coordinate of a prior is a logarithm. A double holds the log mean with a relative error.
    shift = fabs(log(a / b)) if prior and fabs(log(z / a)) < 1 else 0
    excess = fabs(a - z) + a * shift
    # The difference a / b - 1 / x would lose its digits for tiny b and x.
    derivatives = [log(z) - psi(0, a), (a - z) / b]
    scales = [fabs(log(z / a)) + 1 / a + shift, excess / b]
    if prior:
        derivatives.append(z - a)
        scales.append(excess)
    # At the mean the density is flat, so there a rounding of the log ratio counts only through its square.
    curvature = max(a, z) * shift**2 * ROUNDINGS * EPSILON
    return case(
        name,
        [shape, scale, value],
        density + (u if prior else 0),
        1 + fabs(log(a)) + misfit(a, z) + fabs(a - z) * shift + curvature + (0 if prior else fabs(log(x))),
        derivatives,
        scales,
        density=float(density),
    )


def student_case(degrees, location, scale, value, half=False, prior=False):
    v, m, s, u = map(mpf, (degrees, location, scale, value))
    x = exp(u) if half and prior else u
    t = (x - m) / s
    tail = log1p(t * t / v)
    share = t * t / (v + t * t)
    density = loggamma((v + 1) / 2) - loggamma(v / 2) - log(v * pi) / 2 - log(s) - (v + 1) * tail / 2
    name = f"degrees={degrees!r} location={location!r} scale={scale!r} value={value!r}"
    if 0.01 < v < 100 and fabs(t) < 1e10 and fabs(x) < 1e10:
        check(name, density, stats.t.logpdf(float(x), degrees, loc=location, scale=scale))
    dv = (psi(0, (v + 1) / 2) - psi(0, v / 2) - 1 / v - tail + (v + 1) * share / v) / 2
    dm = (v + 1) * t / (s * (v + t * t))
    score = (v + 1) * share
    inputs = [degrees, scale, value] if half else [degrees, location, scale, value]
    derivatives = [dv, (score - 1) / s]
    scales = [1 / (v * (1 + v)) + tail - share + share / v, (score + 1) / s]
    if not half:
        derivatives.insert(1, dm)
        scales.insert(1, fabs(dm))
    if prior:
        derivatives.append(1 - score if half else -dm)
        scales.append(1 + score if half else fabs(dm))
    return case(
        name,
        inputs,
        density + (log(2) if half else 0) + (u if half and prior else 0),
        1 + fabs(log(v)) + fabs(log(s)) + (v + 1) * tail + (fabs(u) if half and prior else 0),
        derivatives,
        scales,
    )


def negative_binomial_case(events, mean, precision, is_log=False):
    k, m, r = map(mpf, (events, mean, precision))
    if is_log:
        m = exp(m)
    log_p = -log1p(m / r)
    value = loggamma(r + k) - loggamma(r) - loggamma(k + 1) + r * log_p - k * log1p(r / m)
    dm = (k - m) * r / (r + m)
    dr = psi(0, r + k) - psi(0, r) + log_p + (m - k) / (r + m)
    name = f"events={events} mean={mean!r} precision={precision!r}"
    if k <= 1000 and 0.01 < r < 100 and 0.01 < m < 100:
        check(name, value, stats.nbinom.logpmf(events, precision, float(r / (r + m))))
    return case(
        name,
        [events, mean, precision],
        value,
        fabs(value) + (1 + fabs(log(r)) + log(1 + k) if k else 0),
        [dm if is_log else dm / m, dr],
        [(k + m) * r / (r + m) / (1 if is_log else m), k / (r * (k + r)) + misfit(r, (r + k) * r / (r + m)) / r],
    )


def repeated_count_case(events, log_mean, precision):
    k, h, r = map(mpf, (events, log_mean, precision))
    odds = exp(h) / r
    share = odds / (1 + odds)
    value = loggamma(r + k) - loggamma(r) - loggamma(k + 1) - r * log1p(odds) - k * log1p(1 / odds)
    dm = (k - r * odds) / (1 + odds)
    digamma_gain = psi(0, r + k) - psi(0, r)
    dr = digamma_gain - log1p(odds) - dm / r
    # Rounding log(mean / precision) moves the odds by this many relative rounding errors.
    argument = 1 + fabs(h) + fabs(log(r))
    size = (k + r * odds) / (1 + odds)
    return case(
        f"events={events} log mean={log_mean!r} precision={precision!r}",
        [events, log_mean, precision],
        value,
        argument + k * (1 + fabs(h)) + loggamma(k + 1) + (k + r) * (log1p(k / r) + log1p(odds) + share * argument),
        [dm, dr],
        [
            size + (k + r) * share / (1 + odds) * argument,
            digamma_gain + log1p(odds) + size / r + share * (1 + (k + r) / (r * (1 + odds))) * argument,
        ],
    )


def negative_binomial_range_case(lower, upper, mean, precision, is_log=False):
    m, r = mpf(mean), mpf(precision)
    if is_log:
        m = exp(m)
    # Sum the textbook masses and their partial derivatives before taking the logarithm.
    p = r / (r + m)
    q = m / (r + m)
    total = dm = dr = scale_r = mpf(0)
    for k in range(lower, upper + 1):
        mass = mp.binomial(k + r - 1, k) * p**r * q**k
        total += mass
        dm += mass * (k - m) * p
        dr += mass * (psi(0, r + k) - psi(0, r) + log(p) + (m - k) / (r + m))
        scale_r += mass * (k / (r * (k + r)) + misfit(r, (r + k) * p) / r)
    name = f"events={lower}..{upper} {'log' if is_log else 'mean'}={mean!r} precision={precision!r}"
    if upper < 1e4 and 0.01 < r < 100 and 0.01 < m < 100:
        check(name, log(total), log(float(stats.nbinom.pmf(range(lower, upper + 1), precision, float(p)).sum())))
    dm /= total
    dr /= total
    # A range from zero can have an almost certain outcome. Check the omitted tail on its own scale.
    scale = fabs(log(total)) + (1 + fabs(log(r)) + log(1 + upper) if lower else 0)
    scale_m = dm + 2 * m * p if lower else fabs(dm)
    return case(
        name,
        [lower, upper, mean, precision],
        log(total),
        scale,
        [dm if is_log else dm / m, dr],
        [scale_m if is_log else scale_m / m, scale_r / total if lower else fabs(dr)],
        isLog=is_log,
    )


def main():
    # A log gamma value near 1e303 minus another must keep the digits of a double after the point.
    mp.dps = 700
    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "logGamma": [gamma_case(z) for z in GAMMA],
        "beta": [beta_case(*c) for c in BETA],
        "betaBinomial": [beta_binomial_case(*c) for c in BETA_BINOMIAL],
        "betaShapes": [beta_shape_case(*c) for c in BETA_SHAPES],
        "dirichletMultinomial": [dirichlet_multinomial_case(*c) for c in DIRICHLET_MULTINOMIAL],
        "binomialProbability": [binomial_case(*c, is_logit=False) for c in BINOMIAL_PROBABILITY],
        "binomialLogit": [binomial_case(*c, is_logit=True) for c in BINOMIAL_LOGIT],
        "poissonRate": [poisson_case(*c, is_log=False) for c in POISSON_RATE],
        "poissonLog": [poisson_case(*c, is_log=True) for c in POISSON_LOG],
        "poissonRanges": [poisson_range_case(*c) for c in POISSON_RANGES],
        "logNormal": [log_normal_case(*c) for c in LOG_NORMAL],
        "halfNormalData": [half_normal_data_case(*c) for c in HALF_NORMAL_DATA],
        "logNormalData": [log_normal_data_case(*c) for c in LOG_NORMAL_DATA],
        "betaData": [beta_data_case(*c) for c in BETA_DATA],
        "gammaPrior": [
            gamma_density_case(*c, prior=True)
            for c in [
                (2.5, 4, -0.5),
                (1, 2, 0.3),
                (0.01, 3, -1000),
                (1e-300, 2, -1),
                (1e100, 1e100, 1e-50),
                (2, 1, 700),
            ]
        ],
        "gammaData": [
            gamma_density_case(*c, prior=False)
            for c in [
                (2.5, 4, 0.4),
                (1, 2, 0.3),
                (0.2, 3, SMALLEST),
                (3, 1e-300, 1e300),
                (1e15, 1e16, 0.1),
                (1e300, 1e300, 1),
            ]
        ],
        "gammaScalePrior": [
            gamma_density_case(*c, prior=True, scaled=True)
            for c in [
                (2.5, 0.25, -0.5),
                (2.5, 3, 4),
                (1, 2, 0.3),
                (0.01, 3, -1000),
                (1e-300, 2, -1),
                (1e100, 1e-100, 1e-50),
                (1e15, 3e-15, 1.1),
                (2, 1, 700),
                (2, 1e-300, -690),
                (2, 1e300, 690),
            ]
        ],
        "gammaScaleData": [
            gamma_density_case(*c, prior=False, scaled=True)
            for c in [
                (2.5, 0.25, 0.4),
                (1, 2, 0.3),
                (0.2, 3, SMALLEST),
                (3, 1e300, 1e300),
                (1e15, 1e-16, 0.1),
                (1e100, 1e-100, 1),
                (2.0**116, 3 * 2.0**-116, 3),
                (2.0**116, 3 * 2.0**-116, 3 + 2**-51),
                (3, 1e-308, 2.5e-308),
                (3, LARGEST, LARGEST),
            ]
        ],
        "inverseGammaPrior": [
            inverse_gamma_case(*c, prior=True)
            for c in [
                (3, 1, -0.7),
                (3, 1, -5),
                (3, 1, -20),
                (3, 1, 5),
                (3, 1, 700),
                (3, 1, -700),
                (1, 2, 0.3),
                (1, 2, -3),
                (0.5, 0.5, -2.5),
                (0.5, 0.5, 40),
                (0.01, 3, -4),
                (2, 1e-300, -690),
                (2, 1e300, 690),
                (16.5, 64, 1.4),
                (16.5, 64, -2),
                (16.5, 64, 3),
                (40.5, 0.001, -10.6),
                (1e6, 3e6, 1.1),
                (1e15, 1e16, 2.3),
                (1e100, 1e100, 1e-50),
                (1e-300, 2, 1),
                (1e-10, 5, 1000),
            ]
        ],
        "inverseGammaData": [
            inverse_gamma_case(*c, prior=False)
            for c in [
                (3, 1, 0.5),
                (3, 1, 1e-6),
                (1, 2, 0.3),
                (0.2, 3, LARGEST),
                (2.5, 1e-300, 1e-308),
                (2.5, 1e300, 1e299),
                (3, 1, 1e-300),
                (16.5, 64, 4.2),
                (1e15, 1e16, 10),
                (1e300, 1e300, 1),
                (1e300, 1e300, 1e10),
                (1e300, 1e308, 1.9e8),
                (2.0**110, 10 * 2.0**110, 10),
                (2.0**110, 10 * 2.0**110, 10 + 2**-49),
                (3, 3 * SMALLEST, SMALLEST),
                (3, 3e-308, 1.0000000001e-308),
            ]
        ],
        "studentPrior": [
            student_case(*c, prior=True)
            for c in [
                (5, 2, 3, -4),
                (1, 1, 2, 1),
                (0.1, 0, 1e-300, 2e-300),
                (1e-10, 1, 2, 0),
                (1e15, 0, 1, 2),
                (5, 0, 2, 1e300),
            ]
        ],
        "studentData": [student_case(*c) for c in [(4.5, 1, 2, 0), (1, 0, 1, 1e-300), (3, -LARGEST, 1e308, LARGEST)]],
        "halfStudentPrior": [
            student_case(v, 0, s, u, half=True, prior=True)
            for v, s, u in [(1, 5, 0.7), (3.5, 0.2, -0.4), (1, 2.5, -1000), (1, 5, 1000), (1e8, 2, 1)]
        ],
        "halfStudentData": [
            student_case(v, 0, s, x, half=True) for v, s, x in [(1, 5, 0), (3, 1.2, 3), (4, 0.1, 1e300)]
        ],
        "negativeBinomial": [
            negative_binomial_case(*c)
            for c in [
                (0, 3, 0.5),
                (3, 2, 4),
                (1, 1e-300, 0.1),
                (0, 1e-100, 1),
                (3, 4, 1e-300),
                (3, 1e300, 2),
                (0, 1e300, 1e300),
                (3, 2, 1e15),
                (LARGEST_COUNT, 2147483647, 1e10),
                (500000, 500003, 1e100),
            ]
        ],
        "negativeBinomialLog": [
            negative_binomial_case(*c, is_log=True) for c in [(3, -1000, 2), (2, 1000, 1.5), (4, 0.2, 0.1)]
        ],
        "repeatedCounts": [
            repeated_count_case(*c)
            for c in [
                (0, 0.9, 1.7),
                (3, 0.9, 1.7),
                (0, -20, 0.3),
                (1, -20, 0.3),
                (0, 25, 0.7),
                (40, 3.6, 5),
                (7, 2, 1e-3),
                (3, 0.9, 2e-8),
                (3, 0.9, 9e7),
                (1000, 6.85, 52),
                (65536, 11, 2.5),
                (65536, 11.09, 9e7),
                (12, -300, 2),
                (12, 300, 2),
            ]
        ],
        "negativeBinomialRanges": [
            negative_binomial_range_case(*c)
            for c in [
                (1, 9, 4, 2.5),
                (1, 9, 1e-300, 0.1),
                (1, 9, 1e300, 2),
                (1, 9, 1e5, 1e10),
                (1, 9, 3, 1e100),
                (1, 9, 4, 1e-100),
                (0, 2, 1e-6, 2),
                (0, 9, 15, 0.5),
                (0, 1, -20, 3, True),
                (100, 107, 1e-10, 4),
                (990, 1010, 1000, 52),
                (LARGEST_COUNT - 4, LARGEST_COUNT, 2147483646, 1e10),
                (1, 9, -1000, 2, True),
                (1, 9, -740, 3, True),
                (1, 9, 1000, 1.5, True),
                (1, 9, 0.9, 0.4, True),
                (37, 43, 3.7, 8, True),
            ]
        ],
    }
    path = Path(__file__).with_name("distributions.json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

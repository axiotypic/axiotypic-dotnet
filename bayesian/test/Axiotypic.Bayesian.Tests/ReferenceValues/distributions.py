"""Writes the densities and derivatives that DistributionReferenceTests compares with.

Run `uv run --locked distributions.py` in this directory. It evaluates the textbook formulas from log gamma and
digamma values, with enough digits that their differences are exact for a double. It takes every input as the exact
value of its double, and stops if SciPy disagrees on a case where SciPy is accurate.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import exp, fabs, log, log1p, loggamma, mp, mpf, pi, psi
from scipy import stats

EPSILON = mpf(2) ** -52
# Every tolerance is this many rounding errors of a double times the scale that README.md defines.
ROUNDINGS = 16
LARGEST_COUNT = 2**31 - 1

GAMMA = [1e-300, 1e-10, 0.001, 0.3, 0.5, 1.0, 1.4616321449683622, 2.0, 2.5, 7.25, 11.999, 12.0, 40.5, 1e5, 1e15, 1e300]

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
]  # fmt: skip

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

# Log mean, log standard deviation, then the logarithm of the value.
LOG_NORMAL = [
    (0.0, 1.0, 0.0), (0.3, 0.5, 1.7), (-2.0, 3.0, -9.0), (0.0, 1e-8, 3e-8), (5.0, 1e-3, 5.01), (0.0, 1e6, 600.0),
    (700.0, 2.0, 705.0), (-700.0, 2.0, -705.0), (1.0, 0.1, -20.0),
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


def check(name, value, scipy_value):
    if fabs(value - mpf(float(scipy_value))) > mpf("1e-8") * (1 + fabs(value)):
        raise SystemExit(f"SciPy gives {scipy_value} for {name}, and mpmath gives {value}.")


def gamma_case(z):
    x = mpf(z)
    return case(f"{z!r}", [z], loggamma(x), 1 + (1 + x) * fabs(log(x)), [psi(0, x)], [1 + fabs(log(x)) + 1 / x])


def beta_case(alpha, beta, logit):
    a, b, u = mpf(alpha), mpf(beta), mpf(logit)
    total = a + b
    log_x, log_y = -log1p(exp(-u)), -log1p(exp(u))
    x, y = exp(log_x), exp(log_y)
    density = (a - 1) * log_x + (b - 1) * log_y + loggamma(total) - loggamma(a) - loggamma(b)
    jacobian = log_x + log_y
    excess = fabs(b * x - a * y)
    # Near the logit ln(a / b) the excess depends on the distance from it, and so on the rounding of that logarithm.
    balance = log(a / b)
    shift = fabs(balance) if fabs(u - balance) <= 1 else mpf(0)
    size = excess + a * y * shift
    name = f"alpha={alpha!r} beta={beta!r} logit={logit!r}"
    if max(alpha, beta) <= 1e4 and min(alpha, beta) >= 1e-3 and abs(logit) < 30:
        check(name, density, stats.beta.logpdf(float(x), alpha, beta))
    scale = 1 + fabs(log(a)) + fabs(log(b)) + fabs(log(total)) + excess * shift
    return case(
        name,
        [alpha, beta, logit],
        density + jacobian,
        scale + misfit(a, total * x) + misfit(b, total * y),
        [log_x - psi(0, a) + psi(0, total), log_y - psi(0, b) + psi(0, total), a * y - b * x],
        [
            b / (a * total) + remainder_size(a) + size / a + fabs(log(total * x / a)),
            a / (b * total) + remainder_size(b) + size / b + fabs(log(total * y / b)),
            size,
        ],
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


def main():
    # A log gamma value near 1e303 minus another must keep the digits of a double after the point.
    mp.dps = 700
    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "logGamma": [gamma_case(z) for z in GAMMA],
        "beta": [beta_case(*c) for c in BETA],
        "betaBinomial": [beta_binomial_case(*c) for c in BETA_BINOMIAL],
        "binomialProbability": [binomial_case(*c, is_logit=False) for c in BINOMIAL_PROBABILITY],
        "binomialLogit": [binomial_case(*c, is_logit=True) for c in BINOMIAL_LOGIT],
        "logNormal": [log_normal_case(*c) for c in LOG_NORMAL],
    }
    path = Path(__file__).with_name("distributions.json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

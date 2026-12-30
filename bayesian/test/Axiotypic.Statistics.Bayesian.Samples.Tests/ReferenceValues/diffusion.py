"""Writes the reference log densities and slopes for DiffusionModelTests.

Run `uv run --locked diffusion.py` in this directory. It takes every input as the exact value of its double. It adds up
the series for short times and the series for long times with enough digits for either to work at any time, and stops if
they disagree. It also stops if an inverse Laplace transform or a finite difference disagrees.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import cosh, diff, exp, fabs, invertlaplace, log, mp, mpf, pi, sqrt

# The ratio of the decision time to the squared boundary distance, the choice, drift, boundary distance and delay.
# The ratios from 200 up have the small boundary distance at which a chain can get stuck.
CASES = [
    (0.002, 1, 1.0, 1.3, 0.3),
    (0.002, -1, -2.5, 2.0, 0.25),
    (0.02, 1, 0.0, 1.3, 0.3),
    (0.02, -1, 4.0, 1.7, 0.2),
    (0.2, 1, 1.0, 1.3, 0.3),
    (0.2, -1, 1.0, 1.3, 0.3),
    (0.4999, 1, 1.5, 1.1, 0.35),
    (0.5, 1, 1.5, 1.0, 0.25),
    (0.5, -1, -0.75, 1.0, 0.25),
    (0.5001, -1, 1.5, 1.1, 0.35),
    (1.0, 1, 1.0, 1.3, 0.3),
    (2.0, -1, 0.5, 0.8, 0.3),
    (4.0, 1, 1.0, 0.6, 0.3),
    (8.0, -1, -1.0, 0.4, 0.3),
    (12.0, 1, 2.0, 0.3, 0.3),
    (50.0, 1, 1.0, 0.1, 0.3),
    (200.0, -1, 1.0, 0.05, 0.3),
    (555.0, 1, 1.0, 0.03, 0.3),
    (2000.0, -1, 1.0, 0.03, 0.3),
    (2000.0, 1, -3.0, 0.02, 0.2),
]


def add_up(first, rate, slope_rate):
    """Adds (-1)^k first w exp(-rate w^2) for w = 1, 3, 5, ... together with its derivative, given that of the rate."""
    value = slope = mpf(0)
    # Each exponential is the last one times a step, and each step is the last one times a constant.
    power, step, constant = exp(-rate), exp(-8 * rate), exp(-8 * rate)
    smallest = power * mpf(10) ** -mp.dps
    sign, w = 1, 1
    while power * w**3 > smallest:
        value += sign * w * power
        slope -= sign * w**3 * slope_rate * power
        power, step = power * step, step * constant
        sign, w = -sign, w + 2
    return first * value, first * slope


def short_series(u):
    """The density at ratio u without drift, with boundaries one unit apart, and its derivative."""
    total, slope = add_up(mpf(1) / 2, 1 / (8 * u), -1 / (8 * u * u))
    scale = 1 / sqrt(2 * pi * u**3)
    return scale * total, scale * (slope - 3 * total / (2 * u))


def long_series(u):
    return add_up(pi, pi**2 * u / 2, pi**2 / 2)


def log_passage(u):
    """The log density and its derivative, from both series."""
    # The terms cancel down to about exp(-1 / (8 u)) in one series and exp(-pi^2 u / 2) in the other.
    with mp.workdps(int(120 + 0.06 / u + 2.2 * u)):
        by_short, by_long = short_series(u), long_series(u)
        for a, b in zip(by_short, by_long, strict=True):
            if fabs(a - b) > mpf("1e-80") * fabs(b):
                raise SystemExit(f"The two series disagree at {mp.nstr(u, 8)}.")
        density, slope = by_long
        return +log(density), +(slope / density)


def log_density(trial, drift, boundary, delay):
    time = fabs(trial) - delay
    signed = boundary if trial > 0 else -boundary
    u = time / boundary**2
    return drift * signed / 2 - drift**2 * time / 2 - 2 * log(boundary) + log_passage(u)[0]


def case(ratio, choice, drift, boundary, delay):
    trial = choice * (delay + ratio * boundary**2)
    x, v, a, t0 = (mpf(value) for value in (trial, drift, boundary, delay))
    time = fabs(x) - t0
    u = time / a**2
    _, slope = log_passage(u)
    slopes = [choice * a / 2 - v * time, choice * v / 2 - 2 / a - 2 * u / a * slope, v**2 / 2 - slope / a**2]
    differences = [
        diff(lambda value: log_density(x, value, a, t0), v),
        diff(lambda value: log_density(x, v, value, t0), a),
        diff(lambda value: log_density(x, v, a, value), t0),
    ]
    for exact, difference in zip(slopes, differences, strict=True):
        if fabs(exact - difference) > mpf("1e-20") * (1 + fabs(exact)):
            raise SystemExit(f"A finite difference disagrees at {ratio}.")
    return {
        "ratio": ratio,
        "trial": trial,
        "drift": drift,
        "boundary": boundary,
        "delay": delay,
        "logDensity": float(log_density(x, v, a, t0)),
        "slopes": [float(value) for value in slopes],
    }


def check_transform():
    """The Laplace transform of the density has a closed form. Inverting it uses neither series."""
    for ratio in (0.02, 0.2, 0.5, 2, 12):
        u = mpf(ratio)
        inverse = invertlaplace(lambda s: 1 / (2 * cosh(sqrt(2 * s) / 2)), u, method="talbot", degree=80)
        if fabs(log(inverse) - log_passage(u)[0]) > mpf("1e-20"):
            raise SystemExit(f"The inverse Laplace transform disagrees at {ratio}.")


def main():
    mp.dps = 80
    check_transform()
    result = {"versions": {"mpmath": version("mpmath")}, "cases": [case(*values) for values in CASES]}
    path = Path(__file__).with_name("diffusion.json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

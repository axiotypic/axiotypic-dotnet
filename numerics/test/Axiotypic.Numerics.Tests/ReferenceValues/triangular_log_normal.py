"""Writes the values that TriangularAndLogNormalReferenceTests compares with.

Run `uv run --locked triangular_log_normal.py` in this directory. mpmath works out each value from the textbook formula,
with enough digits that no subtraction matters, and takes every argument as the exact value of its double. The script
stops if SciPy disagrees by more than SciPy's own rounding explains.
"""

import json
import math
import sys
from importlib.metadata import version
from pathlib import Path

from mpmath import erfc, exp, expm1, inf, log, mp, mpf, pi, sqrt, workdps
from scipy import stats

# Enough to add 1e300 and 1e-300 and keep both.
mp.dps = 700

PROBABILITIES = [1e-300, 1e-100, 1e-20, 1e-8, 0.001, 0.025, 0.2, 0.4, 0.4999999, 0.5]
LARGEST = sys.float_info.max
SMALLEST = 5e-324
UNIT = 2.0**-53

TRIANGULAR = [
    (0, 1, 2), (80, 100, 150), (0, 0, 1), (0, 1, 1), (-3, 1, 2), (-1, 0, 0), (-7.5, -7, 0),
    # Three large values that are close together, as far apart as a few steps of a double.
    (1e9, 1e9 + 0.25, 1e9 + 1), (-1e15 - 3, -1e15 - 1, -1e15), (1, 1 + 2**-52, 1 + 2**-50),
    # A side that is almost nothing.
    (0, 1e-12, 1), (0, 1 - 2**-40, 1), (0, 1e-300, 1e300),
    # A width that does not fit in a double, and one that is too small for a normal number.
    (-1e308, 3e307, 1.7e308), (1e-310, 2e-310, 4e-310),
]  # fmt: skip

LOG_NORMAL = [
    (0, 1), (0, 0.25), (4.6, 0.3), (-3, 2), (13.8, 0.05), (0, 1e-3), (1.5, 0.7),
    # A small spread, where the rounding of the logarithm matters most.
    (0.5, 1e-6), (20, 1e-9), (5, 1e-12), (600, 0.01), (-600, 0.01),
    # Values at both ends of the range of a double.
    (0, 20), (700, 1), (-700, 1), (-735, 0.5), (709.9, 0.01), (-400, 25), (-300, 25.3),
]  # fmt: skip

# A log mean, a log standard deviation and an amount, where a rounded step in the middle would spoil the result.
POINTS = [
    # The rounding of the standardized value is magnified by its square.
    (26.48, 0.88, 0.00244140625), (11.339881717130854, 0.9722207545852847, 7.342644440914026e-10),
    # The logarithm of the amount rounds to the mean, or nearly.
    (0.22314355131420976, 1e-18, 1.25), (-3.058703606449067, 1.3095540373611366e-16, 0.04694851954330157),
    (6.103380913635056, 1.2731087896193816e-16, 447.36772777665743), (-(2.0**-53), 1e-32, 1 - 2.0**-53),
    # A spread at either end of the range, and the smallest and largest amounts.
    (0, 1e308, 4), (1e-322, 1e-323, 1), (100 * SMALLEST, 7 * SMALLEST, 1), (0, 1e308, 1e-300), (-744.4, 0.01, 5e-324),
    (709.7, 0.01, LARGEST), (-744.4, 1e-3, 5e-324), (-600, 2.5, 1e-300), (600, 3, 1e300),
]  # fmt: skip

# Amounts for the log density alone. At many of them the density is too small or too large for a double.
WIDE = [SMALLEST, 1e-300, 1e-100, 1e-10, 0.5, 1, 40, 1e10, 1e30, 1e100, 1e300, LARGEST]

# A mean and a standard deviation of the amount.
MOMENTS = [
    (200, 50), (1e8, 1), (1e16, 1), (1, 1e-300), (1e250, 1e-50), (3, 3), (1, 7e7), (1, 2e8), (1e-250, 1e-90),
    (1e-300, 1e300), (5e-324, 1e308), (LARGEST, 1e300), (3e-308, 1e-315),
]  # fmt: skip


class Triangular:
    def __init__(self, low, mode, high):
        self.low, self.mode, self.high = mpf(low), mpf(mode), mpf(high)
        self.width = self.high - self.low
        self.mean = (self.low + self.mode + self.high) / 3
        squares = self.low**2 + self.mode**2 + self.high**2
        products = self.low * self.mode + self.low * self.high + self.mode * self.high
        self.variance = (squares - products) / 18
        # SciPy takes the width as a double, and loses the digits of one that is too small for a normal number.
        has_scipy = 1e-300 < self.width < LARGEST
        self.scipy = stats.triang(float((mode - low) / (high - low)), low, high - low) if has_scipy else None

    def tails(self, x):
        if x <= self.low:
            return mpf(0), mpf(1)
        if x >= self.high:
            return mpf(1), mpf(0)
        if x <= self.mode:
            lower = (x - self.low) ** 2 / (self.width * (self.mode - self.low))
            return lower, 1 - lower
        upper = (self.high - x) ** 2 / (self.width * (self.high - self.mode))
        return 1 - upper, upper

    def density(self, x):
        if x == self.mode:
            return 2 / self.width
        if x < self.low or x > self.high:
            return mpf(0)
        if x < self.mode:
            return 2 * (x - self.low) / (self.width * (self.mode - self.low))
        return 2 * (self.high - x) / (self.width * (self.high - self.mode))

    def wide(self):
        # The first double inside each limit, and one near the middle of each side.
        low, mode, high = float(self.low), float(self.mode), float(self.high)
        inside = [math.nextafter(low, math.inf), 0.5 * low + 0.5 * mode, mode]
        inside += [0.5 * mode + 0.5 * high, math.nextafter(high, -math.inf)]
        return [low, *inside, high]

    def log_density(self, x):
        density = self.density(x)
        return log(density) if density else -mpf(inf)

    def quantile(self, p, upper):
        lower = 1 - mpf(p) if upper else mpf(p)
        if lower * self.width <= self.mode - self.low:
            return self.low + sqrt(lower * self.width * (self.mode - self.low))
        return self.high - sqrt((1 - lower) * self.width * (self.high - self.mode))

    def scipy_rounding(self, x):
        # The distance from either end over the width, which SciPy rounds, and a mode that it stores as a fraction.
        near = min(x - self.low, self.high - x)
        side = min(s for s in (self.mode - self.low, self.high - self.mode) if s > 0)
        return self.width / near + self.width / side + max(abs(self.low), abs(self.high)) / self.width


class LogNormal:
    def __init__(self, log_mean, log_deviation):
        self.mu, self.sigma = mpf(log_mean), mpf(log_deviation)
        # The points have spreads whose moments are far beyond any double, and need none.
        if self.sigma > 1e6:
            self.scipy = None
            return
        self.mean = exp(self.mu + self.sigma**2 / 2)
        self.variance = expm1(self.sigma**2) * exp(2 * self.mu + self.sigma**2)
        self.scipy = stats.lognorm(log_deviation, scale=float(exp(self.mu))) if abs(log_mean) < 700 else None

    def tails(self, x):
        z = (log(x) - self.mu) / self.sigma
        return erfc(-z / sqrt(2)) / 2, erfc(z / sqrt(2)) / 2

    def density(self, x):
        z = (log(x) - self.mu) / self.sigma
        return exp(-z * z / 2) / (x * self.sigma * sqrt(2 * pi))

    def log_density(self, x):
        z = (log(x) - self.mu) / self.sigma
        return -z * z / 2 - log(x) - log(self.sigma) - log(2 * pi) / 2

    def wide(self):
        return WIDE

    def quantile(self, p, upper):
        z = NORMAL_QUANTILES[p]
        return exp(self.mu + self.sigma * (z if upper else -z))

    def scipy_rounding(self, x):
        # SciPy rounds the logarithm of x over its median, and squares a multiple of it.
        z = abs(log(x) - self.mu) / self.sigma
        return (1 + z) * (1 + abs(self.mu) + abs(log(x))) / self.sigma + z * z


def normal_quantile(p):
    """The value that a standard normal value exceeds with this probability, by Newton's method."""
    target, z = mpf(p), mpf(stats.norm.isf(p))
    for _ in range(40):
        tail = erfc(z / sqrt(2)) / 2
        # Far from the center the logarithm of the tail is closer to a straight line than the tail is.
        step = log(tail / target) * tail / (exp(-z * z / 2) / sqrt(2 * pi))
        z += step
        if abs(step) < mpf(10) ** -100:
            return z
    raise ValueError(f"No convergence at {p}.")


def number(value):
    """The nearest double, or None for a value beyond the largest one."""
    return None if value > LARGEST else float(value)


def logarithm(value):
    """The nearest double, or None for minus infinity, which is the logarithm of zero."""
    return None if value < -LARGEST else float(value)


class Agreement:
    """Compares values with SciPy's, and keeps the largest difference."""

    def __init__(self):
        self.count, self.largest = 0, 0.0

    def check(self, ours, theirs, tolerance, what):
        ours = mpf(ours)
        difference = abs(ours - mpf(float(theirs)))
        if not difference <= tolerance * abs(ours):
            raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}, allowing {float(tolerance):.3g}")
        self.count += 1
        if ours != 0:
            self.largest = max(self.largest, float(difference / abs(ours)))

    def check_log(self, ours, theirs, tolerance, what):
        # An absolute difference in a logarithm is a relative one in the density.
        difference = abs(ours - mpf(float(theirs)))
        if not difference <= tolerance * max(1, abs(ours)):
            raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}, allowing {float(tolerance):.3g}")
        self.count += 1


def entry(name, distribution, agreement):
    values = []
    for upper in (False, True):
        for p in PROBABILITIES:
            x = distribution.quantile(p, upper)
            quantile = number(x)
            # The tails are for the double nearest the quantile, or the last one in the range if there is none.
            argument = LARGEST if quantile is None else quantile
            if isinstance(distribution, LogNormal):
                argument = max(argument, SMALLEST)
            exact = mpf(argument)
            lower, upper_tail = distribution.tails(exact)
            density = distribution.density(exact)
            log_density = distribution.log_density(exact)
            values.append(
                {
                    "probability": p,
                    "upper": upper,
                    "quantile": quantile,
                    "argument": argument,
                    "density": number(density),
                    "logDensity": logarithm(log_density),
                    "lowerTail": float(lower),
                    "upperTail": float(upper_tail),
                }
            )
            # SciPy loses its tails further out, and has no digits left at the ends.
            smaller = min(lower, upper_tail)
            if distribution.scipy is None or smaller < 1e-9:
                continue
            what = f"{name} at {argument!r}"
            rounding = 16 * UNIT * (1 + distribution.scipy_rounding(exact)) / smaller
            tolerance = 1e-12 + rounding
            if tolerance < 1e-2:
                agreement.check(lower, distribution.scipy.cdf(argument), tolerance, f"{what}, lower")
                agreement.check(upper_tail, distribution.scipy.sf(argument), tolerance, f"{what}, upper")
                agreement.check(density, distribution.scipy.pdf(argument), tolerance, f"{what}, density")
                if density:
                    theirs = distribution.scipy.logpdf(argument)
                    agreement.check_log(log_density, theirs, tolerance, f"{what}, log density")
                theirs = distribution.scipy.isf(p) if upper else distribution.scipy.ppf(p)
                # An error in the probability moves the quantile by the inverse of the density.
                moved = p * tolerance / density if density else mpf(inf)
                slack = tolerance + moved / abs(x) if x else mpf(inf)
                agreement.check(x, theirs, slack, f"{what}, quantile")
    return {
        "name": name,
        "mean": number(distribution.mean),
        "variance": number(distribution.variance),
        "standardDeviation": number(sqrt(distribution.variance)),
        "values": values,
        "logDensities": [
            {"argument": x, "logDensity": logarithm(distribution.log_density(mpf(x)))} for x in distribution.wide()
        ],
    }


NORMAL_QUANTILES = {p: normal_quantile(p) for p in PROBABILITIES}


def point(log_mean, log_deviation, amount):
    distribution = LogNormal(log_mean, log_deviation)
    lower, upper = distribution.tails(mpf(amount))
    return {
        "logMean": float(log_mean),
        "logStandardDeviation": log_deviation,
        "argument": float(amount),
        "density": number(distribution.density(mpf(amount))),
        "logDensity": logarithm(distribution.log_density(mpf(amount))),
        "lowerTail": float(lower),
        "upperTail": float(upper),
    }


def moments(mean, deviation):
    ratio = mpf(deviation) / mpf(mean)
    # Enough digits to add the square of the smallest ratio to one.
    with workdps(mp.dps * 2):
        square = log(1 + ratio**2)
    return {
        "mean": float(mean),
        "standardDeviation": float(deviation),
        "logMean": float(log(mpf(mean)) - square / 2),
        "logStandardDeviation": float(sqrt(square)),
    }


def section(name, distribution, cases):
    entries = []
    for case in cases:
        agreement = Agreement()
        parameters = [float(v) for v in case]
        entries.append(entry(" ".join([name, *map(repr, parameters)]), distribution(*parameters), agreement))
        print(f"{entries[-1]['name']}: {agreement.count} SciPy values, largest difference {agreement.largest:.2g}")
    return entries


if __name__ == "__main__":
    entries = section("Triangular", Triangular, TRIANGULAR) + section("LogNormal", LogNormal, LOG_NORMAL)
    document = {
        "versions": {p: version(p) for p in ("mpmath", "scipy")},
        "distributions": entries,
        "logNormalPoints": [point(*p) for p in POINTS],
        "logNormalMoments": [moments(*m) for m in MOMENTS],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "triangular_log_normal.json").write_text(text, encoding="utf-8", newline="\n")

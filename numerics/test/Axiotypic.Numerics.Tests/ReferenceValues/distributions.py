"""Writes the values of the distributions that DistributionReferenceTests compares with.

Run `uv run --locked distributions.py` in this directory. It sums the series that define each distribution with
enough digits to be exact for a double, takes every argument as the exact value of its double, and stops if SciPy
disagrees.
"""

import json
import sys
from importlib.metadata import version
from pathlib import Path

from mpmath import beta, erfc, exp, gamma, log, log1p, loggamma, mp, mpf, pi, sqrt, workdps
from scipy import stats

mp.dps = 50

PROBABILITIES = [1e-300, 1e-100, 1e-20, 1e-8, 0.001, 0.002, 0.005, 0.025, 0.2, 0.4, 0.4999999]
CHI_SQUARED = [0.01, 0.3, 1, 2, 3, 4.5, 5, 10, 37, 99, 150, 250, 1000, 12345, 1e6]
STUDENT_T = [0.1, 0.5, 1, 2, 3, 4.5, 10, 30, 99, 250, 1000, 12345, 1e6, 1e9]
F = [(0.01, 3), (0.02, 50), (7, 0.01), (0.3, 0.3), (1, 1), (1, 10), (2, 7), (3, 4), (5, 2), (10, 1), (4.5, 12.5),
     (12, 30), (30, 12), (5, 1e6), (1e6, 5), (0.3, 1e6), (200, 300), (5000, 4000), (1e6, 1e6),
     (1e5, 1e7)]  # fmt: skip

# Arguments for the log density alone. At many of them the density is too small or too large for a double.
WIDE = [5e-324, 1e-300, 1e-100, 1e-10, 0.01, 0.5, 0.999, 1, 1.5, 7, 39, 300, 2000, 1e5, 1e10, 1e100, 1e150, 1e300,
        1e308]  # fmt: skip


def positive_series(ratio):
    """1 + r(1) + r(1) r(2) + ..., whose terms are positive and in the end fall."""
    total = term = mpf(1)
    small = mpf(10) ** -mp.dps
    n = 1
    while True:
        factor = ratio(n)
        term *= factor
        total += term
        if factor < 1 and term < small * total:
            return total
        n += 1


class Normal:
    def __init__(self):
        self.scipy = stats.norm()

    def tails(self, x):
        return erfc(-x / sqrt(2)) / 2, erfc(x / sqrt(2)) / 2

    def density(self, x):
        return exp(-x * x / 2) / sqrt(2 * pi)

    def log_density(self, x):
        return -x * x / 2 - log(2 * pi) / 2


class ChiSquared:
    def __init__(self, df):
        self.scipy = stats.chi2(df)
        self.a = mpf(df) / 2
        self.gamma = gamma(self.a)

    def tails(self, x):
        a, half = self.a, x / 2
        # The upper tail is one less the lower, which needs as many more digits as the upper tail has zeros.
        zeros = int((half - a - a * log(half / a)) / log(10)) if half > a else 0
        with workdps(mp.dps + zeros):
            series = positive_series(lambda n: half / (a + n))
            lower = half**a * exp(-half) / gamma(a + 1) * series
            return lower, 1 - lower

    def density(self, x):
        return (x / 2) ** (self.a - 1) * exp(-x / 2) / (2 * self.gamma)

    def log_density(self, x):
        return (self.a - 1) * log(x / 2) - x / 2 - log(2) - loggamma(self.a)


class Beta:
    """The tails of the beta distribution, from x and 1 - x."""

    def __init__(self, a, b):
        self.a, self.b = mpf(a), mpf(b)
        self.beta = beta(self.a, self.b)
        self.log_beta = loggamma(self.a) + loggamma(self.b) - loggamma(self.a + self.b)

    def tails(self, x, y):
        # The series in the smaller argument is the shorter.
        if x > y:
            upper, lower = self.lower(self.b, self.a, y, x)
            return lower, upper
        return self.lower(self.a, self.b, x, y)

    def lower(self, a, b, x, y):
        # As for chi-squared, a small upper tail needs more digits.
        total = a + b
        far = x * total > a
        zeros = int((a * log(a / (total * x)) + b * log(b / (total * y))) / log(10)) if far else 0
        with workdps(mp.dps + zeros):
            # The other argument is one less this one to the digits it came with, so recover the rest.
            x = x / (x + y) if zeros else x
            series = positive_series(lambda n: (total + n - 1) / (a + n) * x)
            lower = x**a * (1 - x) ** b / (a * beta(a, b)) * series
            return lower, 1 - lower


class StudentT:
    def __init__(self, df):
        self.scipy = stats.t(df)
        self.df = mpf(df)
        self.half = Beta(self.df / 2, 0.5)

    def tails(self, t):
        total = self.df + t * t
        beyond = self.half.tails(self.df / total, t * t / total)[0] / 2
        return (1 - beyond, beyond) if t > 0 else (beyond, 1 - beyond)

    def density(self, t):
        return (1 + t * t / self.df) ** (-(self.df + 1) / 2) / (sqrt(self.df) * self.half.beta)

    def log_density(self, t):
        return -(self.df + 1) / 2 * log(1 + t * t / self.df) - log(self.df) / 2 - self.half.log_beta


class FisherF:
    def __init__(self, df1, df2):
        self.scipy = stats.f(df1, df2)
        self.df1, self.df2 = mpf(df1), mpf(df2)
        self.half = Beta(self.df1 / 2, self.df2 / 2)

    def tails(self, x):
        total = self.df1 * x + self.df2
        return self.half.tails(self.df1 * x / total, self.df2 / total)

    def density(self, x):
        total = self.df1 * x + self.df2
        a, b = self.half.a, self.half.b
        return (self.df1 * x / total) ** a * (self.df2 / total) ** b / (x * self.half.beta)

    def log_density(self, x):
        total = self.df1 * x + self.df2
        a, b = self.half.a, self.half.b
        if a == 1:
            # The logarithm is near zero for a small argument, and the terms of the general formula cancel to noise.
            return -(1 + b) * log1p(x / b)
        return a * log(self.df1 * x / total) + b * log(self.df2 / total) - log(x) - self.half.log_beta


def agree(ours, theirs, what):
    if abs(ours - theirs) > 1e-7 * abs(ours):
        raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}")


def agree_on_log(ours, theirs, what):
    # The logarithm can be near zero, so the difference is absolute there, as it is for the density.
    if abs(ours - theirs) > 1e-7 * max(1, abs(ours)):
        raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}")


def nearby(distribution, probability, upper):
    """An argument near a quantile that SciPy can't find, from SciPy's tails, or None if it is out of range."""
    # A symmetric distribution has its small probabilities far from zero on both sides, and the others near zero.
    symmetric = isinstance(distribution, (Normal, StudentT))

    tail = distribution.scipy.sf if upper else distribution.scipy.cdf

    def argument(exponent):
        power = 10.0 ** (exponent if upper or symmetric else -exponent)
        return -power if symmetric and not upper else power

    def is_beyond(exponent):
        return tail(argument(exponent)) < probability

    low, high = -5.0, 5.0
    while not is_beyond(high):
        if high > 290:
            return None
        low, high = high, high + 5
    while high - low > 0.01:
        middle = (low + high) / 2
        low, high = (low, middle) if is_beyond(middle) else (middle, high)
    return argument(high)


def quantile(distribution, probability, upper, start):
    """The argument with this probability in one tail, by Newton's method on the logarithm of the tail."""
    target, x = mpf(probability), mpf(start)
    for _ in range(60):
        tail = distribution.tails(x)[1 if upper else 0]
        # Both tails are nearly powers of the argument far from the center, so step its logarithm there.
        step = log(tail / target) * tail / distribution.density(x)
        step = step if upper else -step
        x = x * exp(step / x) if abs(step) > abs(x) / 100 else x + step
        if abs(step) < mpf(10) ** -25 * abs(x):
            return x
    raise ValueError("No convergence.")


def entry(name, parameters, distribution):
    points, quantiles = [], []
    for upper in (False, True):
        for p in PROBABILITIES:
            start = float(distribution.scipy.isf(p) if upper else distribution.scipy.ppf(p))
            if not 1e-300 < abs(start) < 1e300:
                start = nearby(distribution, p, upper)
            x = quantile(distribution, p, upper, start) if start else None
            if x is None or not 1e-290 < abs(x) < 1e290:
                print(f"{name} {parameters}: the {'upper' if upper else 'lower'} quantile of {p} is out of range")
                continue
            # How fast the logarithm of the tail changes with the logarithm of the argument.
            slope = abs(x) * distribution.density(x) / mpf(p)
            quantiles.append({"probability": p, "upper": upper, "value": float(x), "slope": float(slope)})
            # Any double near the quantile will do, so use a short one.
            argument = float(f"{float(x):.5g}")
            lower_tail, upper_tail = distribution.tails(mpf(argument))
            density = distribution.density(mpf(argument))
            log_density = distribution.log_density(mpf(argument))
            # SciPy loses its tails further out.
            if p >= 1e-20 and 1e-100 < abs(argument) < 1e100:
                what = f"{name} {parameters} at {argument}"
                agree(lower_tail, distribution.scipy.cdf(argument), f"{what}, lower")
                agree(upper_tail, distribution.scipy.sf(argument), f"{what}, upper")
                agree(density, distribution.scipy.pdf(argument), f"{what}, density")
                agree_on_log(log_density, distribution.scipy.logpdf(argument), f"{what}, log density")
            points.append(
                {
                    "argument": argument,
                    "density": float(density),
                    "logDensity": float(log_density),
                    "lower": float(lower_tail),
                    "upper": float(upper_tail),
                }
            )
    log_densities, checked = wide_log_densities(f"{name} {parameters}", distribution)
    print(f"{name} {parameters}: {len(points)} points, {len(log_densities)} more log densities, {checked} in SciPy")
    return {
        "name": " ".join([name, *map(repr, parameters)]),
        "points": points,
        "quantiles": quantiles,
        "logDensities": log_densities,
    }


def wide_log_densities(name, distribution):
    """The log densities at the wide arguments, and how many of them SciPy can check."""
    values, checked = [], 0
    for argument in WIDE:
        log_density = distribution.log_density(mpf(argument))
        # The square of a very large argument can put even the logarithm beyond the largest double.
        if abs(log_density) > sys.float_info.max:
            continue
        values.append({"argument": argument, "logDensity": float(log_density)})
        # SciPy squares or multiplies the argument, which can overflow or underflow.
        if 1e-100 <= argument <= 1e100:
            agree_on_log(log_density, distribution.scipy.logpdf(argument), f"{name} at {argument}, log density")
            checked += 1
    return values, checked


if __name__ == "__main__":
    entries = [entry("Normal", [], Normal())]
    entries += [entry("ChiSquared", [df], ChiSquared(df)) for df in CHI_SQUARED]
    entries += [entry("StudentT", [df], StudentT(df)) for df in STUDENT_T]
    entries += [entry("F", list(dfs), FisherF(*dfs)) for dfs in F]
    document = {"versions": {p: version(p) for p in ("mpmath", "scipy")}, "distributions": entries}
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "distributions.json").write_text(text, encoding="utf-8", newline="\n")

"""Writes the values of the distributions that DistributionReferenceTests compares with.

Run `uv run --locked distributions.py` in this directory. It sums the series that define each distribution with
enough digits to be exact for a double, takes every argument as the exact value of its double, and stops if SciPy
disagrees.
"""

import json
import sys
from importlib.metadata import version
from pathlib import Path

from mpmath import (
    beta,
    erf,
    erfc,
    exp,
    expm1,
    findroot,
    gamma,
    log,
    log1p,
    loggamma,
    matrix,
    mp,
    mpf,
    pi,
    sqrt,
    workdps,
)
from scipy import optimize, stats

mp.dps = 50

PROBABILITIES = [1e-300, 1e-100, 1e-20, 1e-8, 0.001, 0.002, 0.005, 0.025, 0.2, 0.4, 0.4999999]
CHI_SQUARED = [0.01, 0.3, 1, 2, 3, 4.5, 5, 10, 37, 99, 150, 250, 1000, 12345, 1e6]
STUDENT_T = [0.1, 0.5, 1, 2, 3, 4.5, 10, 30, 99, 250, 1000, 12345, 1e6, 1e9]
F = [(0.01, 3), (0.02, 50), (7, 0.01), (0.3, 0.3), (1, 1), (1, 10), (2, 7), (3, 4), (5, 2), (10, 1), (4.5, 12.5),
     (12, 30), (30, 12), (5, 1e6), (1e6, 5), (0.3, 1e6), (200, 300), (5000, 4000), (1e6, 1e6),
     (1e5, 1e7)]  # fmt: skip
GAMMA = [(0.005, 1), (0.3, 2.5), (1, 3), (2.5, 0.1), (17, 1e-5), (75, 40), (1234.5, 1000), (5e5, 7)]
BETA = [(0.005, 3), (0.3, 0.3), (0.5, 0.5), (1, 1), (1, 10), (2, 5), (10, 1), (30, 0.02), (0.7, 1e5), (2500, 2000),
        (5e5, 5e5)]  # fmt: skip
MOVED_STUDENT_T = [(0.4, 0, 3), (1, 10, 2), (4, -3, 0.5), (30, 1e6, 1000)]
HALF_STUDENT_T = [(0.5, 1), (1, 25), (3, 2.5), (30, 0.1), (1e6, 1)]

# The lower end, the upper end and the level of ranges to fit.
GAMMA_RANGES = [(1, 8, 0.9), (0.5, 40, 0.95), (1e-30, 1, 0.9), (1e-9, 3, 0.5), (2, 3, 0.01), (99, 101, 0.8),
                (1e200, 3e200, 0.999999), (1, 1.001, 0.95)]  # fmt: skip
BETA_RANGES = [(0.1, 0.4, 0.9), (0.4, 0.6, 0.95), (0.001, 0.02, 0.8), (0.97, 0.9999, 0.9), (0.02, 0.98, 0.5),
               (1e-6, 0.5, 0.9), (0.2, 0.3, 0.01), (0.05, 0.9, 0.999999), (0.499, 0.501, 0.95)]  # fmt: skip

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
        # Subtract the lower tail from one, keeping an extra digit for each leading zero in the upper tail.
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
            # The two arguments sum to one only at the original precision. Normalize at the higher precision.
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


class Gamma:
    """A gamma distribution from its rate, which is a chi-squared one in other units."""

    def __init__(self, shape, rate):
        self.scipy = stats.gamma(shape, scale=1 / rate)
        self.base, self.location, self.scale = ChiSquared(2.0 * shape), mpf(0), 1 / (2 * mpf(rate))


class Exponential:
    def __init__(self, rate):
        self.scipy = stats.expon(scale=1 / rate)
        self.rate = mpf(rate)

    def tails(self, x):
        return -expm1(-self.rate * x), exp(-self.rate * x)

    def density(self, x):
        return self.rate * exp(-self.rate * x)

    def log_density(self, x):
        return log(self.rate) - self.rate * x


class BetaShares:
    """A beta distribution."""

    def __init__(self, a, b):
        self.scipy = stats.beta(a, b)
        self.a, self.b = a, b
        self.shares = Beta(a, b)

    def tails(self, x):
        return self.shares.tails(x, 1 - x)

    def density(self, x):
        return x ** (self.shares.a - 1) * (1 - x) ** (self.shares.b - 1) / self.shares.beta

    def log_density(self, x):
        return (self.shares.a - 1) * log(x) + (self.shares.b - 1) * log1p(-x) - self.shares.log_beta


class MovedStudentT:
    def __init__(self, df, location, scale):
        self.scipy = stats.t(df, location, scale)
        self.base, self.location, self.scale = StudentT(df), mpf(location), mpf(scale)


class HalfNormal:
    def __init__(self, scale):
        self.scipy = stats.halfnorm(scale=scale)
        self.normal, self.scale = Normal(), mpf(scale)

    def tails(self, x):
        return erf(x / self.scale / sqrt(2)), erfc(x / self.scale / sqrt(2))

    def density(self, x):
        return 2 * self.normal.density(x / self.scale) / self.scale

    def log_density(self, x):
        return log(2) + self.normal.log_density(x / self.scale) - log(self.scale)


class HalfStudentT:
    def __init__(self, df, scale):
        self.scipy = SciPyHalfStudentT(df, scale)
        self.t, self.scale = StudentT(df), mpf(scale)

    def tails(self, x):
        square = (x / self.scale) ** 2
        total = self.t.df + square
        beyond, within = self.t.half.tails(self.t.df / total, square / total)
        return within, beyond

    def density(self, x):
        return 2 * self.t.density(x / self.scale) / self.scale

    def log_density(self, x):
        return log(2) + self.t.log_density(x / self.scale) - log(self.scale)


class SciPyHalfStudentT:
    """The size of a value from SciPy's t distribution. The square of t has an F distribution."""

    def __init__(self, df, scale):
        self.t, self.square, self.scale = stats.t(df, 0, scale), stats.f(1, df), scale

    def cdf(self, x):
        return self.square.cdf((x / self.scale) ** 2)

    def sf(self, x):
        return 2 * self.t.sf(x)

    def pdf(self, x):
        return 2 * self.t.pdf(x)

    def logpdf(self, x):
        return float(log(2)) + self.t.logpdf(x)

    def ppf(self, p):
        return self.scale * self.square.ppf(p) ** 0.5

    def isf(self, p):
        return self.t.isf(p / 2)


def tails(distribution, x):
    if hasattr(distribution, "base"):
        return distribution.base.tails((x - distribution.location) / distribution.scale)
    return distribution.tails(x)


def density(distribution, x):
    if hasattr(distribution, "base"):
        return distribution.base.density((x - distribution.location) / distribution.scale) / distribution.scale
    return distribution.density(x)


def log_density(distribution, x):
    if hasattr(distribution, "base"):
        return distribution.base.log_density((x - distribution.location) / distribution.scale) - log(distribution.scale)
    return distribution.log_density(x)


def agree(ours, theirs, what):
    if not (mp.isfinite(ours) and abs(ours - theirs) <= 1e-7 * abs(ours)):
        raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}")


def agree_on_log(ours, theirs, what):
    # The logarithm can be near zero, so the difference is absolute there, as it is for the density.
    if not (mp.isfinite(ours) and abs(ours - theirs) <= 1e-7 * max(1, abs(ours))):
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


def find_quantile(distribution, p, upper):
    """The argument with this probability in one tail, or None if it is out of range."""
    if hasattr(distribution, "base"):
        x = find_quantile(distribution.base, p, upper)
        return None if x is None else distribution.location + distribution.scale * x
    if isinstance(distribution, BetaShares) and upper:
        # Near one, solve for the distance from it.
        rest = find_quantile(BetaShares(distribution.b, distribution.a), p, False)
        return None if rest is None else 1 - rest
    start = float(distribution.scipy.isf(p) if upper else distribution.scipy.ppf(p))
    if not 1e-300 < abs(start) < 1e300:
        start = nearby(distribution, p, upper)
    return quantile(distribution, p, upper, start) if start else None


def wide_arguments(distribution, quantiles):
    """Arguments for the log density alone, from the smallest double to near the largest and beyond both tails."""
    if isinstance(distribution, (Normal, ChiSquared, StudentT, FisherF)):
        return WIDE
    lowest, highest = (min(q["value"] for q in quantiles), max(q["value"] for q in quantiles))
    if isinstance(distribution, BetaShares):
        return [x for x in WIDE if x < 1] + [lowest / 1e4, 2.0**-900, 1 - 2.0**-40, 1 - 2.0**-53]
    candidates = [highest * 5, highest * 1e6, lowest * 1e6 if lowest < 0 else lowest / 1e4]
    return WIDE + [x for x in candidates if 1e-290 < abs(x) < 1e290]


def wide_log_densities(name, distribution, arguments):
    """The log densities at the wide arguments, and how many of them SciPy can check."""
    values, checked = [], 0
    for argument in arguments:
        value = log_density(distribution, mpf(argument))
        # The square of a very large argument can put even the logarithm beyond the largest double.
        if abs(value) > sys.float_info.max:
            continue
        values.append({"argument": argument, "logDensity": float(value)})
        # SciPy squares or multiplies the argument, which can overflow or underflow.
        if 1e-100 <= abs(argument) <= 1e100:
            agree_on_log(value, distribution.scipy.logpdf(argument), f"{name} at {argument}, log density")
            checked += 1
    return values, checked


def entry(name, parameters, distribution):
    points, quantiles = [], []
    for upper in (False, True):
        for p in PROBABILITIES:
            x = find_quantile(distribution, p, upper)
            if x is None or not 1e-290 < abs(x) < 1e290:
                print(f"{name} {parameters}: the {'upper' if upper else 'lower'} quantile of {p} is out of range")
                continue
            if isinstance(distribution, BetaShares) and float(x) == 1:
                print(f"{name} {parameters}: the {'upper' if upper else 'lower'} quantile of {p} rounds to 1")
                continue
            # How fast the logarithm of the tail changes with the logarithm of the argument.
            slope = abs(x) * density(distribution, x) / mpf(p)
            quantiles.append({"probability": p, "upper": upper, "value": float(x), "slope": float(slope)})
            # Any double near the quantile will do, so use a short one.
            argument = float(f"{float(x):.5g}")
            if isinstance(distribution, BetaShares) and not 0 < argument < 1:
                continue
            lower_tail, upper_tail = tails(distribution, mpf(argument))
            height, log_height = density(distribution, mpf(argument)), log_density(distribution, mpf(argument))
            what = f"{name} {parameters} at {argument}"
            # SciPy loses its tails further out.
            if p >= 1e-20 and 1e-100 < abs(argument) < 1e100:
                agree(lower_tail, distribution.scipy.cdf(argument), f"{what}, lower")
                agree(upper_tail, distribution.scipy.sf(argument), f"{what}, upper")
                agree(height, distribution.scipy.pdf(argument), f"{what}, density")
                agree_on_log(log_height, distribution.scipy.logpdf(argument), f"{what}, log density")
            points.append(
                {
                    "argument": argument,
                    "density": float(height),
                    "logDensity": float(log_height),
                    "lower": float(lower_tail),
                    "upper": float(upper_tail),
                }
            )
    arguments = wide_arguments(distribution, quantiles)
    log_densities, checked = wide_log_densities(f"{name} {parameters}", distribution, arguments)
    print(f"{name} {parameters}: {len(points)} points, {len(log_densities)} more log densities, {checked} in SciPy")
    return {
        "name": " ".join([name, *map(repr, parameters)]),
        "points": points,
        "quantiles": quantiles,
        "logDensities": log_densities,
    }


def fit(name, create, scipy_tails, start, bounds):
    """The two parameters that leave out the same probability on each side of a range."""
    lower, upper, level = bounds
    # As a double calculates it. For most levels the subtraction rounds.
    tail = 0.5 * (1.0 - level)

    def misses(*logs):
        distribution = create(*[exp(p) for p in logs])
        return [
            log(tails(distribution, mpf(lower))[0] / mpf(tail)),
            log(tails(distribution, mpf(upper))[1] / mpf(tail)),
        ]

    # SciPy finds the parameters on its own, and Newton's method then adds the digits.
    def scipy_misses(logs):
        below, above = scipy_tails(*[float(exp(p)) for p in logs], lower, upper)
        return [float(log(max(below, 1e-300) / tail)), float(log(max(above, 1e-300) / tail))]

    found = optimize.root(scipy_misses, [float(log(p)) for p in start], method="hybr", tol=1e-12)
    if not all(abs(miss) <= 1e-6 for miss in scipy_misses(found.x)):
        raise ValueError(f"SciPy found no {name} for {bounds}: {found.message}")
    solution = findroot(misses, [mpf(p) for p in found.x], tol=1e-60, maxsteps=30)
    if not all(abs(a - b) <= 1e-5 for a, b in zip(solution, found.x, strict=True)):
        raise ValueError(f"SciPy disagrees about the {name} for {bounds}.")

    # How far a relative error in the tails moves the logarithms of the parameters.
    step = mpf(10) ** -20
    columns = []
    for i in range(2):
        moved = [solution[j] + (step if i == j else 0) for j in range(2)]
        columns.append([(a - b) / step for a, b in zip(misses(*moved), misses(*solution), strict=True)])
    inverse = matrix([[columns[0][0], columns[1][0]], [columns[0][1], columns[1][1]]]) ** -1
    parameters = [float(exp(p)) for p in solution]
    solved = create(*[exp(p) for p in solution])
    print(name, bounds, parameters, flush=True)
    return {
        "name": " ".join([name, *map(repr, bounds)]),
        "lower": float(lower),
        "upper": float(upper),
        "level": level,
        "parameters": parameters,
        "densities": [float(density(solved, mpf(x))) for x in (lower, upper)],
        "sensitivity": [float(abs(inverse[i, 0]) + abs(inverse[i, 1])) for i in range(2)],
    }


def fit_gamma(bounds):
    lower, upper, level = bounds
    spread = float(log(mpf(upper) / lower)) / (2 * stats.norm.isf(0.5 * (1 - level)))
    shape = (1 + (1 + 4 * spread**2) ** 0.5) / (2 * spread**2)
    rate = float(stats.gamma.isf(0.5 * (1 - level), shape)) / upper

    def scipy_tails(a, b, low, high):
        return stats.gamma.cdf(low * b, a), stats.gamma.sf(high * b, a)

    return fit("Gamma", Gamma, scipy_tails, (shape, rate), bounds)


def fit_beta(bounds):
    lower, upper, level = bounds
    logits = [float(log(mpf(x) / (1 - mpf(x)))) for x in (lower, upper)]
    spread = (logits[1] - logits[0]) / (2 * stats.norm.isf(0.5 * (1 - level)))
    odds = float(exp(sum(logits) / 2))
    start = ((1 + odds) / spread**2, (1 + 1 / odds) / spread**2)

    def scipy_tails(a, b, low, high):
        return stats.beta.cdf(low, a, b), stats.beta.sf(high, a, b)

    return fit("Beta", BetaShares, scipy_tails, start, bounds)


if __name__ == "__main__":
    entries = [entry("Normal", [], Normal())]
    entries += [entry("ChiSquared", [df], ChiSquared(df)) for df in CHI_SQUARED]
    entries += [entry("StudentT", [df], StudentT(df)) for df in STUDENT_T]
    entries += [entry("F", list(dfs), FisherF(*dfs)) for dfs in F]
    entries += [entry("Gamma", list(p), Gamma(*p)) for p in GAMMA]
    entries += [entry("Exponential", [rate], Exponential(rate)) for rate in (1, 0.2, 3e6)]
    entries += [entry("Beta", list(p), BetaShares(*p)) for p in BETA]
    entries += [entry("MovedStudentT", list(p), MovedStudentT(*p)) for p in MOVED_STUDENT_T]
    entries += [entry("HalfNormal", [scale], HalfNormal(scale)) for scale in (1, 0.0025)]
    entries += [entry("HalfStudentT", list(p), HalfStudentT(*p)) for p in HALF_STUDENT_T]
    document = {
        "versions": {p: version(p) for p in ("mpmath", "scipy")},
        "distributions": entries,
        "fits": [fit_gamma(r) for r in GAMMA_RANGES] + [fit_beta(r) for r in BETA_RANGES],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "distributions.json").write_text(text, encoding="utf-8", newline="\n")

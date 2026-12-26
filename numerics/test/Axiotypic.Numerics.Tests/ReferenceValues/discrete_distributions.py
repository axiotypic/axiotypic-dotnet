"""Writes the values that DiscreteDistributionReferenceTests compares with.

Run `uv run --locked discrete_distributions.py` in this directory. mpmath works out each probability from the textbook
formula, and takes every mean as the exact value of its double. The two tails come from separate sums of positive terms,
so neither loses digits. The script stops if they do not add up to one, or if SciPy disagrees. The sums for the largest
means have about a million terms, so it uses every processor core.
"""

import json
from concurrent.futures import ProcessPoolExecutor
from importlib.metadata import version
from pathlib import Path

from mpmath import exp, log, loggamma, mp, mpf, sqrt
from scipy import stats

# The logarithms of the largest probabilities have 11 digits before the point, and these cancel.
mp.dps = 80

# The sums use integers, which are faster. One stands for this many units.
UNITS = 1 << 200
LARGEST_COUNT = 2**31 - 1

PROBABILITIES = [1e-300, 1e-100, 1e-20, 1e-8, 0.001, 0.025, 0.2, 0.4, 0.5]

POISSON = [
    # Means so small that a count of one is rare.
    5e-324, 3e-300, 3e-100, 3e-10, 0.01,
    0.5, 1, 3.7, 9.99, 10, 30.25,
    # The tails change to an expansion for a large shape at a count of 59.
    59, 60.5, 100, 745.2, 1000, 12345.678, 1e6, 1e8 + 0.5, 1.5e9 + 1 / 3,
    LARGEST_COUNT,
]  # fmt: skip

# A mean and a count where a search found the largest errors. In a far tail with a mean about half more or less than the
# count, the exponent is the difference of two larger numbers.
POISSON_POINTS = [
    (30.999999999999996, 62), (91.50001025491473, 60), (174.8707405291187, 113), (601.5289189211927, 1671),
    (979.3562605531002, 2269), (7654.381733217595, 5016), (9972.857996081651, 6611), (10803.45623407956, 7192),
]  # fmt: skip

# A mean, a probability, whether it is in the upper tail, and a count. The upper tail at the count is so close to the
# probability that an error of a few roundings moves the quantile. The last one is too small for a normal number.
POISSON_CUTOFFS = [
    (1e-15, 1e-15, True, 0), (0.6931471805599455, 0.5, False, 0), (0.6931471805599455, 0.5, True, 0),
    (94, 5e-324, True, 669),
]  # fmt: skip

# Counts for the logarithm alone. At many of them the probability is too small for a double.
WIDE = [0, 1, 2, 10, 58, 59, 60, 1000, 10**6, 10**9, LARGEST_COUNT]


class Poisson:
    def __init__(self, mean):
        self.mean = mpf(mean)
        self.variance = self.mean
        self.numerator, self.denominator = float(mean).as_integer_ratio()
        self.scipy = stats.poisson(mean)

    def log_probability(self, k):
        return k * log(self.mean) - self.mean - loggamma(k + 1)

    def next_ratio(self, k):
        """The probability of k + 1 over the probability of k, as two integers."""
        return self.numerator, self.denominator * (k + 1)


def tails(distribution, k):
    """The probability of k or less, and of more than k."""
    lower, term, i = UNITS, UNITS, k
    while term and i > 0:
        i -= 1
        numerator, denominator = distribution.next_ratio(i)
        term = term * denominator // numerator
        lower += term

    # Start this sum from k + 1, because k can be far more likely than anything above it.
    first, whole = distribution.next_ratio(k)
    upper, term, i = UNITS, UNITS, k + 1
    while term:
        numerator, denominator = distribution.next_ratio(i)
        term = term * numerator // denominator
        upper += term
        i += 1

    probability = exp(distribution.log_probability(k))
    lower = probability * lower / UNITS
    upper = probability * first / whole * upper / UNITS
    if abs(lower + upper - 1) > mpf(10) ** -50:
        raise ValueError(f"The tails of {float(distribution.mean)!r} at {k} add up to {lower + upper}.")
    return lower, upper


def quantile(distribution, p, upper):
    """The smallest count with at least p up to it, or with at most p above it."""

    def is_reached(lower, above):
        return above <= p if upper else lower >= p

    # Start near the normal quantile and walk to the exact count, one probability at a time.
    z = float(stats.norm.isf(p)) * (1 if upper else -1)
    k = max(int(distribution.mean + z * sqrt(distribution.variance) + (z * z - 1) / 6), 0)
    lower, above = tails(distribution, k)
    while not is_reached(lower, above):
        k += 1
        step = exp(distribution.log_probability(k))
        lower, above = lower + step, above - step
    while k > 0:
        step = exp(distribution.log_probability(k))
        if not is_reached(lower - step, above + step):
            break
        k, lower, above = k - 1, lower - step, above + step

    # The walk loses digits, so sum the tails again, and check that the count below falls short.
    lower, above = tails(distribution, k)
    step = exp(distribution.log_probability(k))
    if not is_reached(lower, above) or (k > 0 and is_reached(lower - step, above + step)):
        raise ValueError(f"The quantile of {p} for {float(distribution.mean)!r} is not {k}.")
    return k, (lower, above)


def point(mean, k):
    distribution = Poisson(mean)
    lower, upper = tails(distribution, k)
    log_probability = distribution.log_probability(k)
    return {
        "mean": mean,
        "count": k,
        "probability": float(exp(log_probability)),
        "logProbability": float(log_probability),
        "lowerTail": float(lower),
        "upperTail": float(upper),
    }


def cutoff(mean, p, upper, k):
    distribution = Poisson(mean)
    return {
        "mean": float(mean),
        "probability": p,
        "upper": upper,
        "quantile": quantile(distribution, p, upper)[0],
        "count": k,
        "upperTail": float(tails(distribution, k)[1]),
    }


def check(ours, theirs, tolerance, what):
    if not abs(ours - mpf(float(theirs))) <= tolerance * abs(ours):
        raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}")


def poisson_entry(mean):
    return entry(f"Poisson {float(mean)!r}", Poisson(mean))


def entry(name, distribution):
    values, checked = [], 0
    for upper in (False, True):
        for p in PROBABILITIES:
            k, (lower, above) = quantile(distribution, p, upper)
            if k > LARGEST_COUNT:
                continue
            log_probability = distribution.log_probability(k)
            values.append(
                {
                    "probability": p,
                    "upper": upper,
                    "quantile": k,
                    "probabilityOfCount": float(exp(log_probability)),
                    "logProbability": float(log_probability),
                    "lowerTail": float(lower),
                    "upperTail": float(above),
                }
            )
            # SciPy loses digits in its tails far out and for a large mean. For a mean of 1e6 its upper tail at 1005617
            # is out by a relative 1.4e-6, and a numerical integral of the gamma density agrees with the value here.
            if min(lower, above) > 1e-9 and distribution.mean < 1e5:
                # It subtracts logarithms this large to get the probability.
                rounding = 8 * mpf(2) ** -53 * (1 + k * abs(log(distribution.mean)) + distribution.mean)
                what = f"{name} at {k}"
                check(lower, distribution.scipy.cdf(k), 1e-9, f"{what}, lower")
                check(above, distribution.scipy.sf(k), 1e-9, f"{what}, upper")
                check(exp(log_probability), distribution.scipy.pmf(k), 1e-12 + rounding, f"{what}, probability")
                tolerance = 1e-12 + rounding / abs(log_probability)
                check(log_probability, distribution.scipy.logpmf(k), tolerance, f"{what}, logarithm")
                checked += 1
    print(f"{name}: {len(values)} counts, and SciPy checked {checked}")
    return {
        "name": name,
        "values": values,
        "logProbabilities": [{"count": k, "logProbability": float(distribution.log_probability(k))} for k in WIDE],
    }


if __name__ == "__main__":
    with ProcessPoolExecutor() as pool:
        entries = list(pool.map(poisson_entry, POISSON))
    document = {
        "versions": {p: version(p) for p in ("mpmath", "scipy")},
        "distributions": entries,
        "poissonPoints": [point(*p) for p in POISSON_POINTS],
        "poissonCutoffs": [cutoff(*c) for c in POISSON_CUTOFFS],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "discrete_distributions.json").write_text(text, encoding="utf-8", newline="\n")

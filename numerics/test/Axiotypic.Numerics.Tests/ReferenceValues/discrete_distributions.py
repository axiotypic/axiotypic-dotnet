"""Writes the values that DiscreteDistributionReferenceTests compares with.

Run `uv run --locked discrete_distributions.py` in this directory. mpmath works out each probability from the textbook
formula, and takes every mean, precision and success probability as the exact value of its double. The two tails come
from separate sums of positive terms, so neither loses digits. The script stops if they do not add up to one, or if
SciPy disagrees. The sums for the largest variances have about a million terms, so it uses every processor core.

A negative binomial count can spread over billions of values. Then the lower tail comes from a power series, and the
upper tail is one minus it with 450 digits. The script stops if this disagrees with the sums where both work.
"""

import json
from concurrent.futures import ProcessPoolExecutor
from fractions import Fraction
from importlib.metadata import version
from math import comb, isqrt
from pathlib import Path

from mpmath import exp, log, log1p, loggamma, mp, mpf, sqrt, workdps
from scipy import stats

# The log factorials in the largest cases have 11 digits before the point, and these cancel.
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

# Trials and a success probability.
BINOMIAL = [
    (1, 0.3), (2, 0.5), (10, 0.1), (10, 0.9), (10, 1e-300), (10, 1 - 2**-53), (20, 0.5), (61, 0.01), (100, 0.37),
    (1000, 0.001), (1000, 0.999), (12345, 0.6789), (10**6, 1e-6), (10**6, 0.3), (10**6, 0.5), (10**8, 0.25),
    # The probability is too small for 1 minus it to differ from 1, or for a normal number.
    (LARGEST_COUNT, 5e-324), (LARGEST_COUNT, 3e-310), (LARGEST_COUNT, 1e-300), (LARGEST_COUNT, 1e-17),
    (LARGEST_COUNT, 1e-9), (LARGEST_COUNT, 1 / 3), (LARGEST_COUNT, 1 - 1e-9), (LARGEST_COUNT, 1 - 2**-53),
    # A review found the largest error in a tail near a half here.
    (1687310042, 0.5),
]  # fmt: skip

# Trials, a success probability and a count where a search found the largest errors, for the same reason as above.
BINOMIAL_POINTS = [
    (72378, 0.1, 4793), (5001, 0.7, 2312), (38563, 0.1, 2207), (33120, 0.7582862448415943, 27833),
    (40543, 0.2, 5314), (3195, 0.7564388642564496, 1504), (9551, 0.4939558447895311, 6435),
    (79499, 0.8959446695225791, 74003), (3120, 0.9357176611191482, 2989),
]  # fmt: skip

# Trials, a success probability, a probability, and whether it is in the upper tail. A tail equals the probability or
# is within a rounding of it, so an error of one rounding can move the quantile. Exact fractions give the answer.
BINOMIAL_CUTOFFS = [
    (1, 0.3, 0.3, True), (1, 0.3, 0.7, False), (1, 1e-20, 1e-20, True), (2, 0.5, 0.25, False), (2, 0.5, 0.25, True),
    (2, 0.5, 0.75, False), (3, 0.5, 0.5, False), (3, 0.5, 0.5, True), (3, 0.5, 0.125, True), (10, 0.5, 2**-10, True),
    (10, 0.5, 2**-10, False), (1001, 0.5, 0.5, False), (1001, 0.5, 0.5, True),
    (4, 0.5, 5 / 16, False), (4, 0.5, 5 / 16, True), (2, 0.25, 7 / 16, True), (1, 0.32, 0.68, False),
    # The doubles on each side of a half.
    (13, 0.5 - 2**-54, 0.5, False), (13, 0.5 - 2**-54, 0.5, True), (13, 0.5 + 2**-53, 0.5, False),
    (13, 0.5 + 2**-53, 0.5, True), (1001, 0.5 - 2**-54, 0.5, False), (1001, 0.5 + 2**-53, 0.5, True),
]  # fmt: skip

# A population, its successes and the draws.
HYPERGEOMETRIC = [
    # The number of ways to draw fits in 128 bits, even for the last one.
    (2, 1, 1), (13, 10, 5), (52, 13, 13), (100, 50, 50), (112, 56, 56), (1000, 3, 500), (1000, 997, 500),
    (LARGEST_COUNT, 2, 10**9),
    # Here it does not. Half of the population is successes or drawn in the first of these and in two later ones.
    (150, 75, 40), (151, 75, 75), (1000, 400, 300), (10000, 100, 100), (12345, 6789, 9012), (10**6, 500, 1000),
    (10**6, 5 * 10**5, 5 * 10**5), (10**8, 10**4, 3 * 10**7), (LARGEST_COUNT, 10**5, 10**5),
    (LARGEST_COUNT - 1, 2**30 - 1, 2**30), (LARGEST_COUNT, 15 * 10**8, 10**9),
    (LARGEST_COUNT, LARGEST_COUNT - 10**6, LARGEST_COUNT - 10**6),
]  # fmt: skip

# A population, its successes, the draws and a count far from the mean, where the exponent has the most to lose.
HYPERGEOMETRIC_POINTS = [
    (5000, 1000, 2000, 250), (5000, 1000, 2000, 560), (40000, 20000, 30000, 14000), (10**6, 2000, 3000, 80),
    (10**6, 10**5, 10**5, 7000), (10**6, 10**5, 10**5, 13500), (3000, 1500, 1500, 1010),
]  # fmt: skip

# A mean and a precision.
NEGATIVE_BINOMIAL = [
    (6, 3), (1, 1), (2.5, 1), (6, 2.5), (100, 12.5), (745.2, 30.25), (1000, 1e4), (12345.678, 300), (1e6, 1e5),
    # The method changes at a precision of a half, and again where the count is as large as the mean over the precision.
    (3.7, 0.5), (3.7, 0.4999), (0.01, 0.7), (100, 0.3), (12345.678, 0.05), (50, 1e-6), (1e-10, 1e-5), (0.02, 1e-300),
    # A mean so small that a count of one is rare, or that the probability of a failure is below the normal numbers.
    (3e-300, 2), (5e-324, 0.3), (3e-300, 1e12),
    # The distribution is close to the Poisson one. In the last two of these no double can tell them apart.
    (30.25, 1e8), (0.3, 1e12), (1e4, 1e20), (745.2, 4e34), (745.2, 1e300),
    (1e6, 2.5), (1.5e9 + 1 / 3, 0.75), (LARGEST_COUNT, 0.001), (LARGEST_COUNT, 40), (1e8 + 0.5, 3e7),
]  # fmt: skip

# A mean, a precision and a count where a search found the largest errors, for the same reason as above.
NEGATIVE_BINOMIAL_POINTS = [
    (45556905.021378025, 201.5197463271787, 74557887), (97887.88704722348, 364.2745546160074, 167353),
    (202481179.6209485, 257.4102477356372, 331232815), (2440.3801094639143, 136.8910592741241, 4275),
    (85321.8150656891, 466.12713179657686, 139537), (934.9432979531845, 169.29239543159377, 2104),
    (124.85924890370516, 841.4385559535436, 638), (109.16331207943585, 61292058185.429726, 70),
]  # fmt: skip

# A mean, a precision, a probability, and whether it is in the upper tail. A tail equals the probability, so an error of
# one rounding can move the quantile. Exact fractions give the answer.
NEGATIVE_BINOMIAL_CUTOFFS = [
    (1, 1, 0.5, False), (1, 1, 0.5, True), (1, 1, 0.75, False), (1, 1, 0.25, True), (1, 1, 2**-20, True),
    (3, 1, 7 / 16, False), (3, 1, 9 / 16, True), (6, 2, 5 / 32, False), (6, 2, 27 / 32, True),
    # The probability of zero can be a fraction when the precision is not an integer. Here it is 1/2, 1/2 and (3/4)^9.
    (1.5, 0.5, 203 / 256, False), (1.5, 0.5, 53 / 256, True), (3.75, 0.25, 769793 / 2**20, False),
    (3.75, 0.25, 278783 / 2**20, True), (3.5, 4.5, 215154873 / 2**29, False), (3.5, 4.5, 321716039 / 2**29, True),
    # The lower tail is so small that one minus it is not a double.
    (301.5, 100.5, 611 * 2**-204, False), (2097149, 3, 593735004979929 * 2**-104, False),
    # With fair trials, the last count below the number of successes has half of the probability up to it.
    (2, 2, 0.5, False), (3, 3, 0.5, True), (10, 10, 0.5, False), (61, 61, 0.5, True), (501, 501, 0.5, False),
    (501, 501, 0.5, True),
]  # fmt: skip

# A mean, a precision and a count where both ways to get a wide tail work.
NEGATIVE_BINOMIAL_CHECKS = [(100, 0.3, 40), (100, 0.3, 5000), (745.2, 3.5, 700), (1000, 0.02, 90000), (50, 0.9, 4000)]

# Counts for the logarithm alone. At many of them the probability is too small for a double.
WIDE = [0, 1, 2, 10, 58, 59, 60, 1000, 10**6, 10**9, LARGEST_COUNT]


class Poisson:
    def __init__(self, mean):
        self.mean = mpf(mean)
        self.variance = self.mean
        self.lean = 1
        self.largest = None
        self.numerator, self.denominator = float(mean).as_integer_ratio()
        self.scipy = stats.poisson(mean)

    def log_probability(self, k):
        return k * log(self.mean) - self.mean - loggamma(k + 1)

    def logarithms(self, k):
        """The size of the logarithms that SciPy subtracts."""
        return k * abs(log(self.mean)) + self.mean

    def next_ratio(self, k):
        """The probability of k + 1 over the probability of k, as two integers."""
        return self.numerator, self.denominator * (k + 1)


class Binomial:
    def __init__(self, trials, probability):
        self.trials = trials
        self.probability = mpf(probability)
        self.mean = trials * self.probability
        self.variance = self.mean * (1 - self.probability)
        self.lean = 1 - 2 * self.probability
        self.largest = trials
        self.numerator, self.denominator = float(probability).as_integer_ratio()
        self.scipy = stats.binom(trials, probability)

    def log_probability(self, k):
        n = self.trials
        ways = loggamma(n + 1) - loggamma(k + 1) - loggamma(n - k + 1)
        return ways + k * log(self.probability) + (n - k) * log1p(-self.probability)

    def next_ratio(self, k):
        """The probability of k + 1 over the probability of k, as two integers. It is zero at the largest count."""
        return (self.trials - k) * self.numerator, (k + 1) * (self.denominator - self.numerator)

    def logarithms(self, k):
        """The size of the logarithms that SciPy subtracts."""
        return self.trials * log(self.trials + 1) + k * abs(log(self.probability))


class Hypergeometric:
    def __init__(self, population, successes, draws):
        self.population, self.successes, self.draws = population, successes, draws
        failures, rest = population - successes, population - draws
        self.mean = mpf(successes * draws) / population
        self.variance = self.mean * failures * rest / (population * (population - 1))
        self.lean = mpf((population - 2 * successes) * (population - 2 * draws)) / (population * max(population - 2, 1))
        self.smallest = max(0, successes + draws - population)
        self.largest = min(successes, draws)
        self.scipy = stats.hypergeom(population, successes, draws)

    def log_probability(self, k):
        if not self.smallest <= k <= self.largest:
            return mpf("-inf")
        n, successes, draws = self.population, self.successes, self.draws
        totals = [successes, n - successes, draws, n - draws]
        cells = [k, successes - k, draws - k, n - successes - draws + k]
        return sum(loggamma(t + 1) for t in totals) - loggamma(n + 1) - sum(loggamma(c + 1) for c in cells)

    def next_ratio(self, k):
        """The probability of k + 1 over the probability of k, as two integers. It is zero at the largest count."""
        numerator = (self.successes - k) * (self.draws - k)
        return numerator, (k + 1) * (self.population - self.successes - self.draws + k + 1)

    def logarithms(self, k):
        """The size of the logarithms that SciPy subtracts."""
        return self.population * log(self.population + 1)


class NegativeBinomial:
    def __init__(self, mean, precision):
        self.mean = mpf(mean)
        self.precision = mpf(precision)
        self.variance = self.mean + self.mean**2 / self.precision
        self.lean = 1 + 2 * self.mean / self.precision
        self.largest = None
        self.success = self.precision / (self.precision + self.mean)
        self.is_wide = self.success < 0.02
        self.is_skewed = self.is_wide or precision < 1000
        # The probability of k + 1 over that of k is (k + r) m / ((k + 1) (r + m)) for a mean m and a precision r.
        (m, n), (r, d) = float(mean).as_integer_ratio(), float(precision).as_integer_ratio()
        self.numerator, self.denominator, self.ratio = m * d, r * n + m * d, (r, d)
        # SciPy takes the probability of a success, which has few digits of that of a failure if it is close to one.
        self.scipy = stats.nbinom(float(precision), float(self.success)) if 1e-290 < precision < 1e6 else None

    def log_probability(self, k):
        r = self.precision
        # The two log gamma values of a large precision cancel, so give them that many more digits.
        with workdps(mp.dps + 2 * max(int(mp.log10(r)), 0)):
            ways = loggamma(k + r) - loggamma(r)
        # For a large precision, one minus the probability of a success has few digits of the probability of a failure.
        # The precision over the mean has all of them.
        failures = k * log1p(r / self.mean) if k else 0
        return +ways - loggamma(k + 1) - r * log1p(self.mean / r) - failures

    def next_ratio(self, k):
        """The probability of k + 1 over the probability of k, as two integers."""
        r, d = self.ratio
        return (k * d + r) * self.numerator, (k + 1) * self.denominator * d

    def logarithms(self, k):
        """The size of the logarithms that SciPy subtracts."""
        total = self.precision + k
        return total * log(total + 2) + self.precision * abs(log(self.success))

    def wide_tails(self, k):
        """The probability of k or less from the positive terms of DLMF 8.17.7 with 8.17.8, and one minus it."""
        with workdps(450):
            p = self.precision / (self.precision + self.mean)
            probability = exp(self.log_probability(k)) * (self.precision + k) * (1 - p) / self.precision
            total, term, i = mpf(1), mpf(1), 0
            while term > total * mpf(10) ** -440:
                term *= (self.precision + k + 1 + i) / (self.precision + 1 + i) * p
                total += term
                i += 1
            lower = probability * total
            upper = 1 - lower
        return +lower, +upper


def tails(distribution, k):
    """The probability of k or less, and of more than k."""
    return distribution.wide_tails(k) if getattr(distribution, "is_wide", False) else summed_tails(distribution, k)


def summed_tails(distribution, k):
    """The two tails from the ratios of neighboring probabilities."""
    lower, term, i = UNITS, UNITS, k
    while term and i > 0:
        i -= 1
        numerator, denominator = distribution.next_ratio(i)
        term = term * denominator // numerator
        lower += term

    # Start this sum from k + 1, because k can be far more likely than anything above it.
    first, whole = distribution.next_ratio(k)
    upper, term, i = UNITS, UNITS if first else 0, k + 1
    while term:
        numerator, denominator = distribution.next_ratio(i)
        term = term * numerator // denominator
        upper += term
        i += 1

    probability = exp(distribution.log_probability(k))
    lower = probability * lower / UNITS
    upper = probability * first / whole * upper / UNITS
    if not abs(lower + upper - 1) <= mpf(10) ** -50:
        raise ValueError(f"The tails of {float(distribution.mean)!r} at {k} add up to {lower + upper}.")
    return lower, upper


def quantile(distribution, p, upper):
    """The smallest count with at least p up to it, or with at most p above it."""

    # A tail can equal the probability exactly, as when a symmetric distribution has an even number of counts. The tails
    # have at least 60 correct digits, so a smaller relative difference is no difference.
    margin = p * mpf(10) ** -60

    def is_reached(lower, above):
        return above <= p + margin if upper else lower >= p - margin

    # Start near the normal quantile and walk to the exact count, one probability at a time.
    z = float(stats.norm.isf(p)) * (1 if upper else -1)
    k = max(int(distribution.mean + z * sqrt(distribution.variance) + distribution.lean * (z * z - 1) / 6), 0)
    if getattr(distribution, "is_skewed", False):
        # The start can be far away, and then the walk would lose every digit. Double the step until the answer is
        # between two counts, and halve that range. An answer over the largest count is not kept.
        low, high, k, step = -1, LARGEST_COUNT + 1, min(k, LARGEST_COUNT), 1
        while high - low > 1:
            reached = is_reached(*tails(distribution, k))
            low, high = (low, k) if reached else (k, high)
            k += -step if reached else step
            step *= 2
            if not low < k < high:
                k = (low + high) // 2
        k = high
        if k > LARGEST_COUNT:
            return k, (None, None)
    if distribution.largest is not None:
        k = max(min(k, distribution.largest), getattr(distribution, "smallest", 0))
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


def poisson_point(mean, k):
    return {"mean": mean, **point(Poisson(mean), k)}


def binomial_point(trials, probability, k):
    return {"trials": trials, "successProbability": probability, **point(Binomial(trials, probability), k)}


def hypergeometric_point(population, successes, draws, k):
    parameters = {"population": population, "successes": successes, "draws": draws}
    return {**parameters, **point(Hypergeometric(population, successes, draws), k)}


def negative_binomial_point(mean, precision, k):
    return {"mean": mean, "precision": precision, **point(NegativeBinomial(mean, precision), k)}


def point(distribution, k):
    lower, upper = tails(distribution, k)
    log_probability = distribution.log_probability(k)
    return {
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


def binomial_cutoff(trials, probability, p, upper):
    success = Fraction(probability)
    lower, k = (1 - success) ** trials, 0
    while (1 - lower > Fraction(p)) if upper else (lower < Fraction(p)):
        k += 1
        lower += comb(trials, k) * success**k * (1 - success) ** (trials - k)
    return {"trials": trials, "successProbability": probability, "probability": p, "upper": upper, "quantile": k}


def exact_power(base, exponent):
    """A fraction to the power of another one, whose denominator is a power of two. The answer must be a fraction."""
    top, bottom, count = base.numerator, base.denominator, exponent.denominator.bit_length() - 1
    for _ in range(count):
        roots = isqrt(top), isqrt(bottom)
        if (roots[0] ** 2, roots[1] ** 2) != (top, bottom):
            raise ValueError(f"{base} to the power {exponent} is not a fraction.")
        top, bottom = roots
    return Fraction(top, bottom) ** exponent.numerator


def negative_binomial_cutoff(mean, precision, p, upper):
    r = Fraction(precision)
    success = r / (r + Fraction(mean))
    term = exact_power(success, r)
    lower, k = term, 0
    while (1 - lower > Fraction(p)) if upper else (lower < Fraction(p)):
        term *= (r + k) * (1 - success) / (k + 1)
        k += 1
        lower += term
    return {"mean": mean, "precision": precision, "probability": p, "upper": upper, "quantile": k}


def check_wide_tails(mean, precision, k):
    distribution = NegativeBinomial(mean, precision)
    for ours, theirs in zip(distribution.wide_tails(k), summed_tails(distribution, k), strict=True):
        if not abs(ours - theirs) <= mpf(10) ** -50 * theirs:
            raise ValueError(f"The tails for {mean}, {precision} and {k} are {ours} and {theirs}.")


def check(ours, theirs, tolerance, what):
    if not abs(ours - mpf(float(theirs))) <= tolerance * abs(ours):
        raise ValueError(f"{what}: {float(ours)!r}, but SciPy gives {theirs!r}")


def poisson_entry(mean):
    return entry(f"Poisson {float(mean)!r}", Poisson(mean))


def binomial_entry(parameters):
    trials, probability = parameters
    return entry(f"Binomial {trials} {probability!r}", Binomial(trials, probability))


def hypergeometric_entry(parameters):
    return entry("Hypergeometric {} {} {}".format(*parameters), Hypergeometric(*parameters))


def negative_binomial_entry(parameters):
    mean, precision = map(float, parameters)
    return entry(f"NegativeBinomial {mean!r} {precision!r}", NegativeBinomial(mean, precision))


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
            if min(lower, above) > 1e-9 and distribution.mean < 1e5 and distribution.scipy:
                # It subtracts logarithms this large to get the probability.
                rounding = 8 * mpf(2) ** -53 * (1 + distribution.logarithms(k))
                what = f"{name} at {k}"
                check(lower, distribution.scipy.cdf(k), 1e-9 + rounding, f"{what}, lower")
                check(above, distribution.scipy.sf(k), 1e-9 + rounding, f"{what}, upper")
                check(exp(log_probability), distribution.scipy.pmf(k), 1e-12 + rounding, f"{what}, probability")
                tolerance = 1e-12 + rounding / abs(log_probability)
                check(log_probability, distribution.scipy.logpmf(k), tolerance, f"{what}, logarithm")
                checked += 1
    print(f"{name}: {len(values)} counts, and SciPy checked {checked}")
    largest = distribution.largest
    smallest = getattr(distribution, "smallest", 0)
    ends = [] if largest is None else [smallest, largest - 1, largest]
    wide = sorted({k for k in [*WIDE, *ends] if smallest <= k and (largest is None or k <= largest)})
    return {
        "name": name,
        "values": values,
        "logProbabilities": [{"count": k, "logProbability": float(distribution.log_probability(k))} for k in wide],
    }


if __name__ == "__main__":
    for case in NEGATIVE_BINOMIAL_CHECKS:
        check_wide_tails(*case)
    with ProcessPoolExecutor() as pool:
        poisson = pool.map(poisson_entry, POISSON)
        binomial = pool.map(binomial_entry, BINOMIAL)
        hypergeometric = pool.map(hypergeometric_entry, HYPERGEOMETRIC)
        negative_binomial = pool.map(negative_binomial_entry, NEGATIVE_BINOMIAL)
        entries = [*poisson, *binomial, *hypergeometric, *negative_binomial]
    document = {
        "versions": {p: version(p) for p in ("mpmath", "scipy")},
        "distributions": entries,
        "poissonPoints": [poisson_point(*p) for p in POISSON_POINTS],
        "poissonCutoffs": [cutoff(*c) for c in POISSON_CUTOFFS],
        "binomialPoints": [binomial_point(*p) for p in BINOMIAL_POINTS],
        "binomialCutoffs": [binomial_cutoff(*c) for c in BINOMIAL_CUTOFFS],
        "hypergeometricPoints": [hypergeometric_point(*p) for p in HYPERGEOMETRIC_POINTS],
        "negativeBinomialPoints": [negative_binomial_point(*p) for p in NEGATIVE_BINOMIAL_POINTS],
        "negativeBinomialCutoffs": [negative_binomial_cutoff(*c) for c in NEGATIVE_BINOMIAL_CUTOFFS],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "discrete_distributions.json").write_text(text, encoding="utf-8", newline="\n")

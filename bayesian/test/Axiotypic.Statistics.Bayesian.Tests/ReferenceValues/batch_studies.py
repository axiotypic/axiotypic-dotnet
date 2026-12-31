"""Regenerate batch_studies.json with uv run --locked batch_studies.py."""

from fractions import Fraction
from math import comb, exp, factorial, lgamma, log

from published_posteriors import write

ITEMS = 10  # In each batch.
SURE_ENOUGH = Fraction(975, 1000)


def rising(x, n):
    result = Fraction(1)
    for i in range(n):
        result *= x + i
    return result


def batch(rate, concentration):
    """Gives the probability of each number of passes in one batch."""
    passes = range(ITEMS + 1)
    if concentration is None:
        return [comb(ITEMS, k) * rate**k * (1 - rate) ** (ITEMS - k) for k in passes]
    a, b = rate * concentration, (1 - rate) * concentration
    return [comb(ITEMS, k) * rising(a, k) * rising(b, ITEMS - k) / rising(a + b, ITEMS) for k in passes]


def total(one, batches):
    """Gives the probability of each number of passes in all the batches of a process."""
    result = [1]
    for _ in range(batches):
        longer = [0] * (len(result) + ITEMS)
        for i, x in enumerate(result):
            for j, y in enumerate(one):
                longer[i + j] += x * y
        result = longer
    return result


def exact_probability(aa, ba, ab, bb):
    """Gives the probability that a Beta(ab, bb) value is larger than a Beta(aa, ba) value, for whole numbers."""

    def beta(x, y):
        return Fraction(factorial(x - 1) * factorial(y - 1), factorial(x + y - 1))

    return sum(beta(aa + i, ba + bb) / ((bb + i) * beta(1 + i, bb) * beta(aa, ba)) for i in range(ab))


def fast_probability(aa, ba, ab, bb):
    """Gives the same probability with floating-point numbers."""

    def log_beta(x, y):
        return lgamma(x) + lgamma(y) - lgamma(x + y)

    return sum(
        exp(log_beta(aa + i, ba + bb) - log(bb + i) - log_beta(1 + i, bb) - log_beta(aa, ba)) for i in range(ab)
    )


def claims(batches, gain, concentration, probability):
    """Adds up the probability of every pair of totals that leads to a claim that process B is better."""
    items = ITEMS * batches
    usual = [float(p) for p in total(batch(Fraction(1, 2), concentration), batches)]
    other = [float(p) for p in total(batch(Fraction(1, 2) + gain, concentration), batches)]
    return sum(
        usual[a] * other[b]
        for a in range(items + 1)
        for b in range(items + 1)
        if probability(2 + a, 2 + items - a, 2 + b, 2 + items - b) > SURE_ENOUGH
    )


if __name__ == "__main__":
    cases = []
    for gain in (Fraction(0), Fraction(15, 100)):
        for concentration in (None, 10):
            # Exact fractions are slow, so compare the two ways for a small study.
            small = [claims(4, gain, concentration, way) for way in (exact_probability, fast_probability)]
            if abs(small[0] - small[1]) > 1e-12:
                raise ValueError(f"The two ways to calculate the rate differ: {small}")
            cases.append({
                "gain": float(gain),
                "batchesDiffer": concentration is not None,
                "claims": claims(20, gain, concentration, fast_probability),
            })
    write("batch_studies.json", cases, batches=20)

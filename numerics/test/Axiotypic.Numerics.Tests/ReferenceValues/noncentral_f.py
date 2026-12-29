"""Writes the values that NoncentralFReferenceTests compares with.

Run `uv run --locked noncentral_f.py` in this directory. The library adds up some of the terms of a series, each with
its own beta function. This script calculates in two other ways, with enough digits to allow for their cancellation:

- every term of the same series, with one beta function and recurrences for the rest. See Johnson, Kotz and
  Balakrishnan, "Continuous Univariate Distributions", volume 2, second edition (1995), chapter 30;
- for an odd number of degrees of freedom in the numerator, an integral over the scale of the denominator. The tail of
  the numerator is then a sum of normal and exponential functions.

The series needs more terms than half the noncentrality, and as many again with many degrees of freedom, so the script
uses the integral for those. It stops if the two disagree on six points that both can calculate, or if a tail differs
from SciPy's by more than one part in a million where SciPy gives one.
"""

import json
import math
import warnings
from concurrent.futures import ProcessPoolExecutor
from importlib.metadata import version
from pathlib import Path

from mpmath import erfc, exp, fabs, log, loggamma, mp, mpf, pi, quad, sqrt, workdps
from scipy import stats

# Enough for the rounding of a double, after the integrals lose 17 digits to a term of the size of 1e15.
DIGITS = 48
# Where to end an integral, and the largest relative error that it may report.
NOTHING, ERROR = mpf(10) ** -28, mpf(10) ** -20
# Leave out a point with a smaller tail. The integral of a lower tail has fewer digits.
SMALLEST, SMALLEST_INTEGRAL = mpf(10) ** -290, mpf(10) ** -12

# Degrees of freedom of the numerator and the denominator, and noncentrality.
SERIES = [
    (0.01, 0.01, 0.0),
    (0.01, 30.0, 2.5),
    (0.7, 0.3, 1e-10),
    (1.0, 1.0, 3.0),
    (1.0, 126.0, 8.0),
    (2.0, 2.0, 1400.0),
    (2.0, 3.0, 0.5),
    (2.0, 57.0, 10.0),
    (3.0, 176.0, 11.25),
    (3.7, 12.5, 40.0),
    (5.0, 2.0, 300.0),
    (10.0, 29.0, 6.0),
    (12.0, 4.0, 150.0),
    (30.0, 1e4, 25.0),
    (40.0, 60.0, 199.0),
    (40.0, 60.0, 201.0),
    (100.0, 1.0, 1000.0),
    (1000.0, 200.0, 60.0),
    (5.0, 5000.0, 20000.0),
    (1e4, 1e4, 500.0),
]
INTEGRALS = [
    (1.0, 1e6, 8.0),
    (3.0, 1e8, 11.0),
    (3.0, 1e15, 15.0),
    (7.0, 40.0, 1e5),
    (5.0, 1e12, 1e6),
    (1.0, 1e15, 1e10),
]

# Values with a lower or an upper tail of about 1e-287, close to the smallest that the script keeps.
FAR = {
    (1.0, 126.0, 8.0): [6.9e6],
    (2.0, 2.0, 1400.0): [0.0638, 7e289],
    (3.0, 176.0, 11.25): [1.6e-190, 1.68e5],
    (3.7, 12.5, 40.0): [2.5e-151, 2.4e47],
    (5.0, 2.0, 300.0): [7.3e-90, 6.1e288],
    (10.0, 29.0, 6.0): [3.4e-58, 4.5e20],
    (12.0, 4.0, 150.0): [9.5e-44, 6.1e144],
    (1000.0, 200.0, 60.0): [0.0412, 2260.0],
    (5.0, 5000.0, 20000.0): [1674.0, 10270.0],
}

ARGUMENTS = [1e-300, 1e-5, 0.01, 0.3, 1.0, 2.7, 12.7, 700.0, 1e6, 1e30, 1e200]
SHIFTS = [-37.0, -20.0, -8.0, -5.0, -3.0, -2.0, -1.4, -0.9, 0.0, 0.5, 1.0, 2.0, 6.0, 12.0, 20.0, 37.0]


def beta_below(a, b, share, rest):
    """The probability that a beta value is below a share, where the rest is one minus the share."""
    if share * (a + b) > a:
        return 1 - beta_below(b, a, rest, share)
    term = exp(a * log(share) + b * log(rest) + loggamma(a + b) - loggamma(a + 1) - loggamma(b))
    total, n = mpf(0), 0
    while term > mpf(10) ** -mp.dps * total:
        total += term
        n += 1
        term *= share * (a + b + n - 1) / (a + n)
    return total


def series(d1, d2, noncentrality, x):
    """The upper tail and the density times the value, from every term."""
    a, b, half = mpf(d1) / 2, mpf(d2) / 2, mpf(noncentrality) / 2
    share = mpf(d1) * x / (mpf(d1) * x + d2)
    rest = d2 / (mpf(d1) * x + d2)
    tiny = mpf(10) ** -(mp.dps - 5)

    weight = exp(-half)
    tail = beta_below(b, a, rest, share)
    front = exp(a * log(share) + b * log(rest) + loggamma(a + b) - loggamma(a) - loggamma(b))
    upper, density, j = mpf(0), mpf(0), 0
    while True:
        upper += weight * tail
        density += weight * front
        # Every later weight is less than the last one times this, and a tail is at most one.
        fall = half / (j + 1)
        growth = share * (a + b + j) / (a + j)
        floor = tiny * SMALLEST / 1000
        if fall < 1 and weight / (1 - fall) < max(floor, tiny * upper) and fall * growth < 0.5:
            if weight * front < max(floor, tiny * density):
                return upper, density
        tail += front / (a + j)
        front *= growth
        j += 1
        weight *= half / j


def by_series(d1, d2, noncentrality, x):
    with workdps(DIGITS + 20):
        upper, front = series(d1, d2, noncentrality, mpf(x))
        if upper < SMALLEST:
            return None
        lower = 1 - upper
    if lower < mpf(10) ** -20:
        with workdps(DIGITS + 300):
            upper, front = series(d1, d2, noncentrality, mpf(x))
            lower = 1 - upper
    return None if lower < SMALLEST else (lower, upper, front / mpf(x))


def integrate(nu, function):
    """Averages a function of S, whose square is chi-squared over its degrees of freedom. The integrand has one peak."""
    a = nu / 2
    constant = log(2) + a * log(a) - loggamma(a)

    def value(x):
        s = exp(x)
        return function(s) * exp(constant + nu * x - a * s * s)

    # Find the peak on a grid that gets finer, then the ends.
    best, width = mpf(0), mpf(2)
    while width * sqrt(nu) > 0.1:
        best = max((best + width * k / 4 for k in range(-6, 7)), key=value)
        width /= 3
    peak = value(best)
    ends = []
    for sign in (-1, 1):
        # In each piece the integrand falls by a factor of at most 1000, until nothing is left.
        end, step = [best], mpf(1)
        while (last := value(end[-1])) > peak * NOTHING:
            step *= 4
            while value(end[-1] + sign * step) < last / 1000:
                step /= 2
            end.append(end[-1] + sign * step)
        ends.append(end)
    # The rule stops at an absolute error, so divide by the peak.
    result, error = quad(lambda x: value(x) / peak, ends[0][::-1] + ends[1][1:], error=True)
    assert error < ERROR * result, (nu, error, result)
    return result * peak


def square_densities(d1, delta, root):
    """The densities of noncentral chi-squared values at the square of a root, for odd degrees of freedom up to d1.

    The noncentrality is delta squared. Each holds a Bessel function of half an odd order, which has a closed form.
    """
    z = root * delta
    scale = exp(-((root - delta) ** 2) / 2) / sqrt(2 * pi * z)
    opposite = exp(-2 * z)
    before, bessel = scale * (1 + opposite), scale * (1 - opposite)
    densities, power, order = [before * sqrt(delta / root) / 2], sqrt(root / delta), mpf(1) / 2
    for _ in range(3, int(d1) + 1, 2):
        densities.append(bessel * power / 2)
        before, bessel = bessel, before - 2 * order / z * bessel
        power *= root / delta
        order += 1
    return densities


def by_integral(d1, d2, noncentrality, x):
    assert d1 % 2 == 1
    with workdps(DIGITS):
        d2, delta, factor = mpf(d2), sqrt(mpf(noncentrality)), sqrt(mpf(d1) * x)
        half = sqrt(mpf(2))

        def steps(root):
            # Two more degrees of freedom add twice their density to the upper tail.
            return 2 * sum(square_densities(d1, delta, root)[1:], mpf(0))

        def above(s):
            root = factor * s
            return (erfc((root - delta) / half) + erfc((root + delta) / half)) / 2 + steps(root)

        def below(s):
            root = factor * s
            return (erfc((delta - root) / half) - erfc((delta + root) / half)) / 2 - steps(root)

        upper = integrate(d2, above)
        if upper < SMALLEST or 1 - upper < SMALLEST_INTEGRAL:
            return None
        lower = integrate(d2, below)
        assert fabs(lower + upper - 1) < ERROR, (d1, d2, noncentrality, x, lower + upper)
        # A change of the value moves the square of the numerator in proportion.
        density = integrate(d2, lambda s: d1 * s * s * square_densities(d1, delta, factor * s)[-1])
        return lower, upper, density


def point(job):
    d1, d2, noncentrality, x, is_series = job
    result = (by_series if is_series else by_integral)(d1, d2, noncentrality, x)
    if result is None:
        return None
    lower, upper, density = result
    with workdps(DIGITS):
        return {
            "argument": x,
            "lower": float(lower),
            "upper": float(upper),
            "density": float(density),
            "logDensity": float(log(density)),
        }


def moments(d1, d2, noncentrality):
    with workdps(80):
        d1, d2, shift = mpf(d1), mpf(d2), mpf(noncentrality)
        mean = float(d2 * (d1 + shift) / (d1 * (d2 - 2))) if d2 > 2 else None
        squares = (d1 + shift) ** 2 + (d1 + 2 * shift) * (d2 - 2)
        variance = float(2 * (d2 / d1) ** 2 * squares / ((d2 - 2) ** 2 * (d2 - 4))) if d2 > 4 else None
        return mean, variance


def arguments(d1, d2, noncentrality, is_series):
    """Values over the whole range, and values around the middle in units of the spread there."""
    center = 1 + noncentrality / d1
    spread = math.sqrt(2 * (1 + 2 * noncentrality / d1) / d1 + 2 * center * center / d2)
    values = {*ARGUMENTS} if is_series else set()
    values.update(center + shift * spread for shift in (SHIFTS if is_series else SHIFTS[2:-2]))
    # In a narrow distribution the tail beyond the other values is too small.
    kept = {x for x in values if x > 0 and (spread > 0.1 * center or abs(x - center) < 40 * spread)}
    return sorted(kept.union(FAR.get((d1, d2, noncentrality), [])))


def check(points, d1, d2, noncentrality):
    """Compares with SciPy where it gives a number, and says how many points it checked."""
    count = 0
    if d2 > 1e6 or noncentrality > 1000:
        return 0
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        for p in points:
            theirs = stats.ncf.cdf(p["argument"], d1, d2, noncentrality)
            if 1e-5 <= p["argument"] < 1e10 and p["lower"] > 1e-6 and math.isfinite(theirs):
                assert abs(theirs - p["lower"]) < 1e-6 * p["lower"], (d1, d2, noncentrality, p, theirs)
                count += 1
    return count


def main():
    triples = [(*t, True) for t in SERIES] + [(*t, False) for t in INTEGRALS]
    jobs = [(d1, d2, shift, x, s) for d1, d2, shift, s in triples for x in arguments(d1, d2, shift, s)]
    # Both methods can calculate these.
    both = [
        (1.0, 126.0, 8.0, 3.9),
        (3.0, 176.0, 11.25, 2.7),
        (3.0, 12.5, 40.0, 4.0),
        (5.0, 2.0, 300.0, 70.0),
        (7.0, 40.0, 1000.0, 120.0),
        (5.0, 5000.0, 2000.0, 380.0),
    ]
    with ProcessPoolExecutor() as pool:
        points = dict(zip(jobs, pool.map(point, jobs, chunksize=2), strict=True))
        twice = list(pool.map(point, [(*b, True) for b in both] + [(*b, False) for b in both]))
    for a, b in zip(twice[: len(both)], twice[len(both) :], strict=True):
        for name in ("lower", "upper", "density"):
            assert abs(a[name] - b[name]) <= 4e-16 * a[name], (a, b)

    entries, checked = [], 0
    for d1, d2, shift, is_series in triples:
        kept = [points[d1, d2, shift, x, is_series] for x in arguments(d1, d2, shift, is_series)]
        kept = [p for p in kept if p is not None]
        assert len(kept) >= 7, (d1, d2, shift, len(kept))
        checked += check(kept, d1, d2, shift)
        mean, variance = moments(d1, d2, shift)
        entries.append(
            {
                "name": f"NoncentralF {d1!r} {d2!r} {shift!r}",
                "numeratorDegreesOfFreedom": d1,
                "denominatorDegreesOfFreedom": d2,
                "noncentrality": shift,
                "mean": mean,
                "variance": variance,
                "points": kept,
            }
        )
    assert checked > 150, checked
    for name in ("lower", "upper"):
        smallest = [min(p[name] for p in e["points"]) for e in entries]
        assert sum(tail < 1e-284 for tail in smallest) >= 8, (name, sorted(smallest))
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "distributions": entries,
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("noncentral_f.json").write_text(text, encoding="utf-8", newline="\n")
    print(sum(len(e["points"]) for e in entries), "points,", checked, "also from SciPy")


if __name__ == "__main__":
    main()

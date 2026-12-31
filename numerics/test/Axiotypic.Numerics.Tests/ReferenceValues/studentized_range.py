"""Writes the values that StudentizedRangeReferenceTests compares with.

Run `uv run --locked studentized_range.py` in this directory. The library averages a tail of the range of normal values
over the estimate S of the standard deviation. For up to 1,000 degrees of freedom this script averages over the range
instead, from its density and the incomplete gamma function, with at least 30 digits. For more it averages over S, with
another form of the inner integral. The mean and the variance come from other integrals too.

It stops if the two tails do not add up to one, if both ways disagree on five points, or if a tail differs from SciPy's
by more than one part in a million where SciPy can give that.
"""

import json
import warnings
from concurrent.futures import ProcessPoolExecutor
from functools import cache
from importlib.metadata import version
from itertools import pairwise
from pathlib import Path

import numpy as np
from mpmath import exp, expm1, gammaprod, legendre, log, log1p, loggamma, mp, mpf, ncdf, npdf, sqrt
from scipy import special, stats

DIGITS = 32
NODES = 26
# The logarithm of the part of a peak at which an integral ends.
NOTHING = 72.0
# Leave out a point with a smaller tail.
SMALLEST = 1e-290

# Groups and degrees of freedom.
MOST = 1000
CASES = [
    (3, 1.0),
    (3, 2.0),
    (3, 12.0),
    (3, 1000.0),
    (4, 1.5),
    (5, 20.0),
    (10, 60.0),
    (50, 450.0),
    (1000, 40.0),
    (1000000, 8.0),
    (3, 1e6),
    (3, 1e15),
    (1000, 1e5),
]
ARGUMENTS = [1e-8, 0.1, 1.5, 3.5, 5.0, 7.5, 12.0, 20.0, 40.0, 1e3, 1e12]
BOTH = [(3, 126.0, 0.7), (3, 1000.0, 20.0), (5, 126.0, 12.0), (10, 60.0, 5.0), (1000, 450.0, 7.5)]


@cache
def rule():
    """Gauss-Legendre nodes and weights on [-1, 1]."""
    with mp.workdps(DIGITS + 10):
        found = []
        for guess in np.polynomial.legendre.leggauss(NODES)[0]:
            x = mpf(float(guess))
            for _ in range(4):
                slope = NODES * (x * legendre(NODES, x) - legendre(NODES - 1, x)) / (x * x - 1)
                x -= legendre(NODES, x) / slope
            slope = NODES * (x * legendre(NODES, x) - legendre(NODES - 1, x)) / (x * x - 1)
            found.append((x, 2 / ((1 - x * x) * slope * slope)))
        return found


def total(function, ends):
    """Integrates over the pieces between the ends. The function can return several values."""
    result = 0
    for a, b in pairwise(mpf(float(e)) for e in ends):
        half, middle = (b - a) / 2, (a + b) / 2
        for x, weight in rule():
            result = result + half * weight * function(middle + half * x)
    return result


def region(log_value, start, pieces):
    """Ends that cover a peak, from a function in ordinary precision that gives the logarithm of the integrand."""
    best, step = start, 1.0
    while step > 1e-12:
        candidates = best + step * np.arange(-8, 9)
        chosen = int(np.argmax([log_value(c) for c in candidates]))
        best = candidates[chosen]
        # Go on in the same direction while the highest value is at an end.
        step /= 1 if chosen in (0, 16) else 4
    peak, ends = log_value(best), []
    for sign in (-1.0, 1.0):
        near, far = 0.0, 1e-10
        while log_value(best + sign * far) > peak - NOTHING:
            near, far = far, 2 * far
        for _ in range(30):
            middle = (near + far) / 2
            near, far = (middle, far) if log_value(best + sign * middle) > peak - NOTHING else (near, middle)
        ends.append(best + sign * far)
    return sorted({*np.linspace(ends[0], ends[1], pieces + 1)})


def bend(log_value, ends, short):
    """Halves the pieces until the logarithm of the integrand changes little, and is straight or the piece is short."""
    peak = max(log_value(e) for e in np.linspace(ends[0], ends[-1], 400))
    kept, waiting = [ends[0]], list(pairwise(ends))[::-1]
    while waiting:
        a, b = waiting.pop()
        values = np.array([log_value(x) for x in np.linspace(a, b, 9)])
        straight = np.linspace(values[0], values[-1], 9)
        bent = np.abs(values - straight).max()
        if values.max() > peak - NOTHING and (np.ptp(values) > 10 or bent > 1 or (bent > 0.01 and b - a > short)):
            waiting += [((a + b) / 2, b), (a, (a + b) / 2)]
        else:
            kept.append(b)
    return kept


def rough_between(middle, width):
    """The logarithm of the probability within half a width of the middle, in ordinary precision."""
    middle = abs(middle)
    a, b = middle - width / 2, middle + width / 2
    if width < 1e-3:
        if width == 0:
            return -1e6
        return np.log(width) - middle * middle / 2 - 0.9189385332046727
    return special.log_ndtr(-a) + np.log1p(-np.exp(min(-1e-17, special.log_ndtr(-b) - special.log_ndtr(-a))))


def rough_density(groups, width):
    t = np.linspace(0, 9, 400) / (1 if width > 1 else np.sqrt(groups / 2))
    values = np.array([-m * m + (groups - 2) * rough_between(m, width) for m in t])
    top = values.max()
    area = np.log(np.exp(values - top).sum() * (t[1] - t[0]))
    return np.log(float(groups) * (groups - 1.0)) - width * width / 4 + top + area


def range_density(groups, width):
    """The density of the range of normal values, as an integral over the middle of the two extreme values."""
    ends = region(lambda m: -m * m + (groups - 2) * rough_between(m, float(width)), 0.0, 6)
    with mp.workdps(mp.dps + max(0, int(-mp.log10(width)))):
        half = width / 2
        ends = [0, *(e for e in ends if e > 1e-9)]
        area = total(lambda m: exp(-m * m) * (ncdf(m + half) - ncdf(m - half)) ** (groups - 2), ends)
        return groups * (groups - 1) * exp(-half * half) / mp.pi * area


def gamma_tails(a, x):
    """The regularized incomplete gamma functions. mpmath's own can take forever for some arguments."""
    front, tiny = exp(a * log(x) - x - loggamma(a)), mpf(10) ** -(mp.dps + 3)
    if x < a + 1:
        # The series in DLMF 8.7.1.
        term = result = 1 / a
        n = 0
        while term > tiny * result:
            n += 1
            term *= x / (a + n)
            result += term
        return front * result, 1 - front * result
    # The even part of the continued fraction in DLMF 8.9.2, by the modified Lentz method.
    b = x + 1 - a
    c, d = mpf(10) ** 300, 1 / b
    result, n = d, 0
    while True:
        n += 1
        step = -n * (n - a)
        b += 2
        d = 1 / (step * d + b)
        c = b + step / c
        result *= c * d
        if abs(c * d - 1) < tiny:
            return 1 - front * result, front * result


def log_scale_tails(degrees, scale):
    """Logarithms of the two tails of S in ordinary precision."""
    half = degrees / 2
    x = half * scale * scale
    first = special.gammainc(half, x)
    if first < 1e-300:
        first = np.log(half) * half + 2 * half * np.log(scale) - special.gammaln(half + 1) - x if scale > 0 else -np.inf
    else:
        first = np.log(first)
    second = special.gammaincc(half, x)
    second = np.log(second) if second > 1e-300 else -x + (half - 1) * np.log(x) - special.gammaln(half)
    return first, second


def by_range(groups, degrees, argument):
    """Lower tail, upper tail and density, as averages over the range."""
    half, center = mpf(degrees) / 2, float(np.log(argument))

    def rough(v, part):
        scale = np.exp(v - center)
        if part == 2:
            weight = degrees * (v - center) - degrees * scale * scale / 2
        else:
            weight = log_scale_tails(degrees, scale)[1 - part]
        return v + rough_density(groups, np.exp(v)) + weight

    def value(v, part):
        x = half * exp(2 * (v - log(mpf(argument))))
        weight = gamma_tails(half, x)[1 - part] if part < 2 else 2 * exp(half * log(x) - x - loggamma(half)) / argument
        return exp(v) * range_density(groups, exp(v)) * weight

    results = []
    for part in range(3):
        start = min(center, 0.7) if part == 0 else 0.7
        ends = region(lambda v, part=part: rough(v, part), start, 4)
        # A tail of S goes from one to zero over a distance that shrinks with the degrees of freedom.
        ends = bend(lambda v, part=part: rough(v, part), ends, min(0.7, 6 / np.sqrt(2 * degrees)))
        results.append(total(lambda v, part=part: value(v, part), ends))
    return results


def range_upper(groups, width):
    """The probability of a larger range, as an integral over the largest value."""

    def rough(z):
        below = special.log_ndtr(z)
        share = special.log_ndtr(z - float(width)) - below
        any_other = np.log(-np.expm1((groups - 1) * np.log1p(-np.exp(min(share, -1e-16))))) if share > -30 else share
        return -z * z / 2 + (groups - 1) * below + any_other

    def value(z):
        below = ncdf(z)
        return npdf(z) * below ** (groups - 1) * -expm1((groups - 1) * log1p(-ncdf(z - width) / below))

    return groups * total(value, region(rough, max(float(width) / 2, 0.5), 10))


def by_scale(groups, degrees, argument):
    """The same three values as averages over S."""
    half = mpf(degrees) / 2
    # The density of ln(S) at zero times this decay is its density.
    front = 2 * exp(half * log(half) - half - loggamma(half))
    spread = 1 / np.sqrt(2 * degrees)
    far = degrees + argument * argument / 2
    start = 0.5 * np.log(degrees / far)
    # On the left the integrand can fall as slowly as a power of S.
    ends = np.linspace(start - 12 * spread - NOTHING / degrees, max(start, 0.0) + 12 * spread, 9)

    def weight(u):
        return front * exp(degrees * u - half * expm1(2 * u))

    upper = total(lambda u: weight(u) * range_upper(groups, argument * exp(u)), ends)
    density = total(lambda u: weight(u) * exp(u) * range_density(groups, argument * exp(u)), ends)
    return [1 - upper, upper, density]


def point(job):
    groups, degrees, argument, over_range = job
    with mp.workdps(DIGITS):
        lower, upper, density = (by_range if over_range else by_scale)(groups, degrees, argument)
        if over_range and abs(lower + upper - 1) > mpf(10) ** -15:
            raise ValueError(f"{job}: the tails add up to one plus {mp.nstr(lower + upper - 1, 3)}")
        # Subtracting from one leaves too few digits of a very small lower tail.
        if min(lower, upper) < SMALLEST or (not over_range and lower < 1e-6):
            return None
        return {
            "argument": argument,
            "lower": float(lower),
            "upper": float(upper),
            "density": float(density),
            "logDensity": float(log(density)),
        }


def moments(job):
    groups, degrees = job
    with mp.workdps(DIGITS):
        # The mean range is the integral of the probability that some values are on each side of a point.
        ends = [0, 0.5, 1, 2, 3, 4, 5, 6, 8, 11, 16]
        mean = 2 * total(lambda z: -expm1(groups * log1p(-ncdf(-z))) - ncdf(-z) ** groups, ends)
        square = total(lambda w: w * w * range_density(groups, w), [0, 0.5, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 15, 20, 26])
        half = mpf(degrees) / 2
        ratio = sqrt(half) * gammaprod([half - mpf(1) / 2], [half]) if degrees < 1e5 else None
        if ratio is None:
            with mp.workdps(60):
                ratio = sqrt(half) * exp(loggamma(half - mpf(1) / 2) - loggamma(half))
        return (
            float(mean * ratio) if degrees > 1 else None,
            float(square * half / (half - 1) - (mean * ratio) ** 2) if degrees > 2 else None,
        )


def reachable(groups, degrees, argument):
    """Whether both tails can be large enough, from rough bounds."""
    # The range is rarely above 60, and a small one needs every value to be close to the first.
    ratio = 60 / argument
    near = argument * np.sqrt(1 + groups / degrees)
    return (ratio >= 1 or degrees * (np.log10(ratio) + 0.22) > -290) and (
        near >= 1 or (groups - 1) * np.log10(near) > -330
    )


def check(groups, degrees, points):
    # From 100,000 degrees of freedom SciPy uses the limit for infinitely many, which is close enough only for far more.
    if 1e5 <= degrees < 1e12:
        return 0
    count = 0
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        for p in points:
            if p["upper"] < 1e-4 or p["lower"] < 1e-4 or groups > 1000:
                continue
            theirs = stats.studentized_range.sf(p["argument"], groups, degrees)
            if abs(theirs - p["upper"]) > 1e-6 * p["upper"]:
                raise ValueError(f"{groups} {degrees} {p}: SciPy gives {theirs}")
            count += 1
    return count


def main():
    jobs = [(k, v, q, v <= MOST) for k, v in CASES for q in ARGUMENTS if reachable(k, v, q)]
    with ProcessPoolExecutor() as pool:
        points = dict(zip(jobs, pool.map(point, jobs), strict=True))
        twice = list(pool.map(point, [(*b, way) for b in BOTH for way in (True, False)]))
        ends = list(pool.map(moments, CASES))
    for a, b in zip(twice[::2], twice[1::2], strict=True):
        for name in ("lower", "upper", "density"):
            if abs(a[name] - b[name]) > 4e-16 * a[name]:
                raise ValueError(f"The two ways disagree: {a}, {b}")
    entries, checked = [], 0
    for (groups, degrees), (mean, variance) in zip(CASES, ends, strict=True):
        kept = [p for job, p in points.items() if job[:2] == (groups, degrees) and p is not None]
        checked += check(groups, degrees, kept)
        entries.append(
            {
                "name": f"StudentizedRange {groups} {degrees!r}",
                "groups": groups,
                "degreesOfFreedom": degrees,
                "mean": mean,
                "variance": variance,
                "points": kept,
            }
        )
    document = {"versions": {"mpmath": version("mpmath"), "scipy": version("scipy")}, "distributions": entries}
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("studentized_range.json").write_text(text, encoding="utf-8", newline="\n")
    print(sum(len(e["points"]) for e in entries), "points,", checked, "also from SciPy")


if __name__ == "__main__":
    main()

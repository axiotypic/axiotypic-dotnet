"""Writes the values that NoncentralStudentTReferenceTests compares with.

Run `uv run --locked noncentral_t.py` in this directory. The library integrates over one of two variables with sums at
equal steps. This script uses other formulas, with enough digits to allow for their cancellation:

- the series of incomplete beta functions in Johnson, Kotz and Balakrishnan, "Continuous Univariate Distributions",
  volume 2, second edition (1995), chapter 31, for both tails;
- the difference of two such tails for the density;
- the closed forms of the mean and the variance.

The series needs about half the square of the noncentrality in terms, so for the largest ones the script integrates over
the scale instead, with mpmath's own rule. It stops if the two disagree on five points that both can calculate, or if a
tail differs from SciPy's by more than one part in a million where SciPy gives one.
"""

import json
import math
import warnings
from concurrent.futures import ProcessPoolExecutor
from importlib.metadata import version
from pathlib import Path

from mpmath import betainc, erfc, exp, fabs, gammaprod, log, loggamma, mp, mpf, ncdf, npdf, pi, quad, sqrt, workdps
from scipy import stats

# Enough for the rounding of a double, after the integrals lose 17 digits to a term of the size of 1e15.
DIGITS = 48
# Where to end an integral, and the largest relative error that it may report.
NOTHING, ERROR = mpf(10) ** -28, mpf(10) ** -20
# Leave out a point with a smaller tail.
SMALLEST = mpf(10) ** -290

# Degrees of freedom and noncentrality.
SERIES = [
    (0.01, 0.0),
    (0.01, 2.5),
    (0.3, -1.0),
    (1.0, 0.0),
    (1.0, 3.0),
    (1.0, 30.0),
    (2.0, -6.0),
    (2.7, 1e-10),
    (3.9, 8.0),
    (4.0, 8.0),
    (5.0, -0.5),
    (12.0, 2.0),
    (38.0, 0.6324555320336759),
    (59.0, 3.0),
    (60.0, 3.0),
    (126.0, 2.8284271247461903),
    (126.0, -20.0),
    (1998.0, 12.0),
    (1e4, 5.0),
]
INTEGRALS = [
    (6.0, 500.0),
    (126.0, -300.0),
    (5000.0, 1000.0),
    (1e8, 4.0),
    (1e8, 1e5),
    (1e12, -2.0),
    (1e15, 3.0),
    (1e15, 1e7),
]

ARGUMENTS = [1e-300, 1e-5, 0.3, 1.0, 1.98, 4.3, 12.7, 37.0, 700.0, 1e6, 1e30, 1e200]
# The density at these is too small for a double, or nearly so.
FAR = [
    (0.01, 2.5, 1e308),
    (1.0, 3.0, 1e250),
    (2.0, -6.0, 1e150),
    (5.0, 1.0, -1e80),
    (38.0, 3.0, 1e20),
    (126.0, 2.5, -1e4),
    (1e4, 5.0, 300.0),
    (1e8, 4.0, -60.0),
    (1e15, 3.0, 1000.0),
    (12.0, -1000.0, 2.0),
]

SHIFTS = [-37.0, -8.0, -3.0, -1.0, 0.0, 0.5, 2.0, 6.0, 20.0, 37.0]


def series_tails(nu, delta, t):
    """Both tails at a positive value, from the series."""
    nu, delta, t = mpf(nu), mpf(delta), mpf(t)
    share = nu / (nu + t * t)
    rest = t * t / (nu + t * t)
    half = delta * delta / 2
    b = nu / 2

    def total(first, weight, step):
        """Sums the weights times the probability that a beta value is below the share, for a rising first shape."""
        a = first
        upper = betainc(b, a, 0, share, regularized=True)
        term = exp(a * log(rest) + b * log(share) + loggamma(a + b) - loggamma(a + 1) - loggamma(b))
        result, j = mpf(0), 0
        while True:
            result += weight * upper
            # The upper tail rises to one, so what remains is less than the weights that remain.
            if j > half and fabs(weight) * 4 < mpf(10) ** -(mp.dps - 5) * fabs(result):
                return result
            upper += term
            term *= rest * (a + b) / (a + 1)
            a += 1
            j += 1
            weight *= half / step(j)

    even = total(mpf(1) / 2, exp(-half), lambda j: mpf(j))
    odd = total(mpf(1), delta * exp(-half) * sqrt(2 / pi), lambda j: j + mpf(1) / 2) if delta else mpf(0)
    upper = (even + odd) / 2
    return 1 - upper, upper


def series_density(nu, delta, t):
    """The density at a positive value, from the tails with these degrees of freedom and with two more."""
    nu, t = mpf(nu), mpf(t)
    above = series_tails(nu, delta, t)[1]
    return nu / t * (above - series_tails(nu + 2, delta, t * sqrt(1 + 2 / nu))[1])


def log_scale_density(nu, x):
    """The logarithm of the density of ln(S), where S squared is chi-squared over its degrees of freedom."""
    a = nu / 2
    return log(2) + a * log(a) - loggamma(a) + nu * x - a * exp(2 * x)


def integrate(nu, function, center):
    """Averages a function of S. The integrand has one peak, not far from the center."""

    def value(x):
        return function(exp(x)) * exp(log_scale_density(nu, x))

    # Find the peak on a grid that gets finer, then the ends.
    best, width = center, mpf(4)
    while width > mpf(10) ** -12:
        best = max((best + width * k / 8 for k in range(-16, 17)), key=value)
        width /= 4
    peak = value(best)
    if peak == 0:
        return mpf(0)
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
    assert error < ERROR * result, (nu, center, error, result)
    return result * peak


def integral_tails(nu, delta, t):
    nu, delta, t = mpf(nu), mpf(delta), mpf(t)
    root, center = sqrt(mpf(2)), mpf(0)
    lower = integrate(nu, lambda s: erfc((delta - t * s) / root) / 2, center)
    upper = integrate(nu, lambda s: erfc((t * s - delta) / root) / 2, center)
    assert fabs(lower + upper - 1) < ERROR, (nu, delta, t, lower + upper)
    return lower, upper


def integral_density(nu, delta, t):
    nu, delta, t = mpf(nu), mpf(delta), mpf(t)
    # Far out, only a small scale can give so large a value.
    center = log(min(mpf(1), (fabs(delta) + sqrt(nu)) / t))
    return integrate(nu, lambda s: s * npdf(t * s - delta), center)


def is_out_of_range(nu, delta, t):
    """Whether the tail beyond this value is certainly less than 1e-300."""
    # Z is almost never above 40, so S would have to be below this ratio.
    ratio = (40 + abs(delta)) / abs(t) if t else math.inf
    return ratio < 0.5 and nu * (math.log10(ratio) + 0.22) < -300


def point(job):
    nu, delta, t, by_series = job
    # The terms of the series alternate for a value and a noncentrality with opposite signs.
    digits = DIGITS + (int(delta * delta / 2) + 40 if by_series else 0)
    side, center = (t, delta) if t > 0 else (-t, -delta)
    with workdps(digits):
        if t == 0:
            lower, upper = ncdf(-mpf(delta)), ncdf(mpf(delta))
            density = gammaprod([(mpf(nu) + 1) / 2], [mpf(nu) / 2]) / sqrt(pi * nu) * exp(-(mpf(delta) ** 2) / 2)
        elif by_series:
            upper = series_tails(nu, center, side)[1]
            extra = digits + (int(-mp.log10(fabs(upper))) if upper else 400) + 40
            with workdps(min(extra, 1200)):
                lower, upper = series_tails(nu, center, side)
                density = series_density(nu, center, side)
        else:
            lower, upper = integral_tails(nu, center, side)
            density = integral_density(nu, center, side) if min(lower, upper) > SMALLEST else mpf(0)
        if t < 0:
            lower, upper = upper, lower
        if min(lower, upper) < SMALLEST or density <= 0:
            return None
        return {
            "argument": t,
            "lower": float(lower),
            "upper": float(upper),
            "density": float(density),
            "logDensity": float(log(density)),
        }


def moments(nu, delta):
    with workdps(80):
        nu, delta = mpf(nu), mpf(delta)
        ratio = sqrt(nu / 2) * exp(loggamma((nu - 1) / 2) - loggamma(nu / 2)) if nu > 1 else None
        mean = None if ratio is None else float(delta * ratio)
        variance = float(nu * (1 + delta**2) / (nu - 2) - (delta * ratio) ** 2) if nu > 2 else None
        return mean, variance


def arguments(nu, delta, by_series):
    """Values on both sides of zero, and values around the noncentrality in units of the spread there."""
    values = {0.0, *ARGUMENTS, *(-a for a in ARGUMENTS)} if by_series else {0.0, 1.98, 12.7}
    spread = math.sqrt(1 + delta * delta / (2 * nu))
    values.update(delta + shift * spread for shift in SHIFTS)
    return sorted(t for t in values if not is_out_of_range(nu, delta, t))


def far_log_density(job):
    nu, delta, t = job
    with workdps(DIGITS):
        return {"argument": t, "logDensity": float(log(integral_density(nu, delta if t > 0 else -delta, abs(t))))}


def check(points, nu, delta):
    """Compares with SciPy where it gives a number, and says how many points it checked."""
    count = 0
    # SciPy gives zero for some values from about 1e100, where the tail is not small.
    points = [p for p in points if abs(p["argument"]) < 1e10 and p["lower"] > 1e-6]
    if abs(delta) > 25 or nu > 1e6:
        return 0
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        for p in points:
            theirs = stats.nct.cdf(p["argument"], nu, delta)
            assert abs(theirs - p["lower"]) < 1e-6 * p["lower"], (nu, delta, p, theirs)
            count += 1
    return count


def main():
    pairs = [(*pair, True) for pair in SERIES] + [(*pair, False) for pair in INTEGRALS]
    jobs = [(nu, delta, t, s) for nu, delta, s in pairs for t in arguments(nu, delta, s)]
    # Both methods can calculate these.
    both = [
        (5.0, -0.5, 1.98),
        (12.0, 2.0, 12.7),
        (126.0, 2.8284271247461903, 1.98),
        (59.0, 3.0, -4.3),
        (1998.0, 12.0, 9.0),
    ]
    with ProcessPoolExecutor() as pool:
        points = dict(zip(jobs, pool.map(point, jobs, chunksize=4), strict=True))
        far = list(pool.map(far_log_density, FAR))
        twice = list(pool.map(point, [(*b, True) for b in both] + [(*b, False) for b in both]))
    for a, b in zip(twice[: len(both)], twice[len(both) :], strict=True):
        for name in ("lower", "upper", "density"):
            assert abs(a[name] - b[name]) <= 4e-16 * a[name], (a, b)

    entries, checked = [], 0
    for nu, delta, by_series in pairs:
        kept = [points[nu, delta, t, by_series] for t in arguments(nu, delta, by_series)]
        kept = [p for p in kept if p is not None]
        assert len(kept) >= 8, (nu, delta, len(kept))
        checked += check(kept, nu, delta)
        mean, variance = moments(nu, delta)
        entries.append(
            {
                "name": f"NoncentralStudentT {nu!r} {delta!r}",
                "degreesOfFreedom": nu,
                "noncentrality": delta,
                "mean": mean,
                "variance": variance,
                "points": kept,
            }
        )
    assert checked > 200, checked
    document = {
        "versions": {"mpmath": version("mpmath"), "scipy": version("scipy")},
        "distributions": entries,
        "far": [
            {"degreesOfFreedom": nu, "noncentrality": delta} | f for (nu, delta, _), f in zip(FAR, far, strict=True)
        ],
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("noncentral_t.json").write_text(text, encoding="utf-8", newline="\n")
    print(sum(len(e["points"]) for e in entries), "points,", checked, "also from SciPy")


if __name__ == "__main__":
    main()

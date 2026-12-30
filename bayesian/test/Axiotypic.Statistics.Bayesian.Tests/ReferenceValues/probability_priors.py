"""Write beta shapes for stated quantiles, and priors for coefficients that follow from probabilities.

Run `uv run --locked probability_priors.py` in this directory. README.md describes the cases. The script works with 50
digits. It stops if SciPy finds other shapes or a smaller loss, or if a finer integration gives another answer.
"""

import hashlib
import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import mp, mpf
from scipy.optimize import least_squares
from scipy.special import expit, logit, ndtr, ndtri, roots_legendre
from scipy.stats import beta as scipy_beta

# Pairs of a level and a value. All of them are invented.
PAIRS = {
    "median and upper tail": [(0.5, 0.3), (0.9, 0.6)],
    "symmetric": [(0.05, 0.2), (0.95, 0.8)],
    "rare event": [(0.1, 0.001), (0.9, 0.02)],
    "near one": [(0.25, 0.9), (0.5, 0.95)],
    "narrow": [(0.5, 0.5), (0.975, 0.52)],
    "mass at both ends": [(0.1, 0.01), (0.9, 0.99)],
    "both in the upper tail": [(0.99, 0.6), (0.999, 0.7)],
}
TRIPLES = {
    "close to a beta": [(0.05, 0.1), (0.5, 0.3), (0.95, 0.7)],
    "quartiles": [(0.25, 0.6), (0.5, 0.75), (0.75, 0.85)],
    "long upper tail": [(0.1, 0.02), (0.5, 0.05), (0.9, 0.3)],
    "far from a beta": [(0.05, 0.05), (0.5, 0.5), (0.95, 0.6)],
}
# Each row of a design starts with the intercept. The first case has a prior like that of a launch at two temperatures.
DESIGNS = {
    "two temperatures": {
        "anchors": [[1, 55], [1, 75]],
        "alpha": [1, 0.577],
        "beta": [0.577, 1],
        "rows": [[1, t] for t in (50, 55, 60, 65, 70, 75, 80, 85)],
        "successes": [1, 0, 1, 1, 1, 0, 1, 0],
        "trials": [1, 1, 2, 3, 4, 3, 2, 1],
        "points": [[15, -0.25], [0, 0], [-700, 11]],
    },
    # Severity, response, age, type of injury, and age for the second type only.
    "six profiles with an interaction": {
        "anchors": [
            [1, 10, 7.5, 25, 0, 0],
            [1, 40, 7.5, 25, 0, 0],
            [1, 10, 4, 60, 0, 0],
            [1, 25, 7, 65, 0, 0],
            [1, 20, 6, 30, 1, 30],
            [1, 30, 5, 70, 1, 70],
        ],
        "alpha": [2, 3.5, 4, 0.8, 1.5, 6],
        "beta": [14, 6.5, 4, 2.4, 9, 3],
        "rows": [
            [1, 5, 7.5, 30, 0, 0],
            [1, 15, 6.5, 45, 0, 0],
            [1, 35, 5.5, 20, 0, 0],
            [1, 20, 7, 70, 0, 0],
            [1, 10, 7, 25, 1, 25],
            [1, 45, 3.5, 35, 1, 35],
            [1, 25, 6, 55, 1, 55],
        ],
        "successes": [0, 2, 3, 1, 0, 4, 3],
        "trials": [10, 9, 6, 4, 7, 5, 6],
        "points": [[-1, 0.0625, -0.5, 0.03125, 0.25, 0.015625], [0, 0, 0, 0, 0, 0], [20, 1, -8, 0.5, -30, 2]],
    },
}


def below(value, a, b):
    return mp.betainc(a, b, 0, value, regularized=True)


def quantile(level, a, b):
    start = mpf(float(scipy_beta.ppf(float(level), float(a), float(b))))
    return mp.findroot(lambda x: below(x, a, b) - level, (start, start * (1 + mpf(10) ** -9)), solver="secant")


def solve(function, start):
    return mp.findroot(function, start, tol=mpf(10) ** -70, maxsteps=60)


def fit_pair(stated):
    """Solve for the logarithms of the shapes, from the shapes that SciPy finds."""
    stated = [(mpf(level), mpf(value)) for level, value in stated]
    start = scipy_fit(stated, "levels")
    root = solve(lambda s, t: [below(value, mp.exp(s), mp.exp(t)) - level for level, value in stated], start)
    return [mp.exp(x) for x in root]


def residuals(stated, loss, s, t):
    """Return each difference with its derivatives for the logarithms of the shapes."""
    a, b = mp.exp(s), mp.exp(t)
    result = []
    for level, value in stated:
        x = value if loss == "levels" else quantile(level, a, b)
        slopes = [mp.diff(lambda u, v, x=x: below(x, mp.exp(u), mp.exp(v)), (s, t), order)
                  for order in ((1, 0), (0, 1))]
        if loss == "levels":
            result.append((below(x, a, b) - level, slopes))
        else:
            # The level at the quantile is fixed, so its two derivatives cancel.
            density = x ** (a - 1) * (1 - x) ** (b - 1) / mp.beta(a, b)
            result.append((x - value, [-slope / density for slope in slopes]))
    return result


def fit_triple(stated, loss):
    """Find where both derivatives of the sum of squares are zero."""
    stated = [(mpf(level), mpf(value)) for level, value in stated]

    def slopes(s, t):
        terms = residuals(stated, loss, s, t)
        return [mp.fsum(r * d[i] for r, d in terms) for i in range(2)]

    def total(s, t):
        return mp.fsum(r * r for r, _ in residuals(stated, loss, s, t))

    start = scipy_fit(stated, loss)
    root = mp.findroot(slopes, start, tol=mpf(10) ** -30, maxsteps=40)
    smallest = total(*root)
    if total(*start) < smallest * (1 - mpf(10) ** -9):
        raise RuntimeError("SciPy finds a smaller loss.")
    if max(abs(x - y) for x, y in zip(root, start, strict=True)) > 1e-4:
        raise RuntimeError("SciPy finds other shapes.")
    return [mp.exp(x) for x in root], smallest


def scipy_fit(stated, loss):
    """Take the best of many starting points, because a sum of squares can have several minima."""
    pairs = [(float(level), float(value)) for level, value in stated]

    def differences(x):
        law = scipy_beta(*(float(mp.exp(v)) for v in x))
        if loss == "levels":
            return [law.cdf(value) - level for level, value in pairs]
        return [law.ppf(level) - value for level, value in pairs]

    limits = ([-5, -5], [21, 21])
    starts = [(s, t) for s in (-1, 1, 3, 6, 18) for t in (-1, 1, 3, 6, 18)]
    fits = [least_squares(differences, start, bounds=limits, x_scale=0.1, xtol=1e-15, ftol=1e-15, gtol=1e-15)
            for start in starts]
    return min(fits, key=lambda fit: fit.cost).x.tolist()


def logistic(x):
    return 1 / (1 + mp.exp(-x))


def log_binomial(x, successes, failures):
    """Return s ln p + f ln(1 - p) at the log odds x. Either count can be a fraction."""
    return -successes * mp.log1p(mp.exp(-x)) - failures * mp.log1p(mp.exp(x))


def product(matrix, vector):
    return [mp.fsum(mpf(x) * y for x, y in zip(row, vector, strict=True)) for row in matrix]


def induced_density(design, coefficients):
    """Return the log density of the coefficients and its gradient."""
    anchors = design["anchors"]
    shapes = [(mpf(a), mpf(b)) for a, b in zip(design["alpha"], design["beta"], strict=True)]
    logits = product(anchors, [mpf(x) for x in coefficients])
    value = mp.log(abs(mp.det(mp.matrix(anchors)))) + mp.fsum(
        log_binomial(x, a, b) - mp.log(mp.beta(a, b)) for x, (a, b) in zip(logits, shapes, strict=True)
    )
    slopes = [a - (a + b) * logistic(x) for x, (a, b) in zip(logits, shapes, strict=True)]
    return value, product(list(map(list, zip(*anchors, strict=True))), slopes)


def posterior_mode(design):
    """Fit a logistic regression by Newton's method, with each prior as a row of fractional counts."""
    rows = mp.matrix(design["anchors"] + design["rows"])
    successes = [mpf(x) for x in design["alpha"] + design["successes"]]
    totals = [mpf(a) + mpf(b) for a, b in zip(design["alpha"], design["beta"], strict=True)]
    totals += [mpf(x) for x in design["trials"]]
    point = mp.matrix(rows.cols, 1)
    for _ in range(100):
        p = [logistic(x) for x in rows * point]
        gradient = rows.T * mp.matrix([y - n * q for y, n, q in zip(successes, totals, p, strict=True)])
        information = rows.T * mp.diag([n * q * (1 - q) for n, q in zip(totals, p, strict=True)]) * rows
        step = mp.lu_solve(information, gradient)
        point += step
        if mp.norm(step) < mpf(10) ** -40:
            return list(point), information.tolist()
    raise RuntimeError("Newton's method did not converge.")


def moments(design, degree):
    """Integrate over the two probabilities, so the coefficients need no density of their own.

    For shapes (1, b) the probability is 1 - u^(1/b) for a uniform u, and for shapes (a, 1) it is v^(1/a).
    """
    (_, low), (_, high) = design["anchors"]
    counts = list(zip((row[1] for row in design["rows"]), design["successes"], design["trials"], strict=True))
    constant = mp.fprod(mp.binomial(n, y) for _, y, n in counts)
    first, second = 1 / mpf(design["beta"][0]), 1 / mpf(design["alpha"][1])
    totals = [mpf(0)] * 4
    # A double exponential rule on (0, 1). It keeps the distance from each end, so nothing cancels there.
    nodes = []
    step = mpf(1) / 2**degree
    for k in range(-4 * 2**degree, 4 * 2**degree + 1):
        t = k * step
        x = mp.pi / 2 * mp.sinh(t)
        nodes.append((-mp.log1p(mp.exp(-2 * x)), step * mp.pi / 2 * mp.cosh(t) / mp.cosh(x) ** 2 / 2))
    # Each entry has the logarithm of a uniform value, so the logarithm of its power is exact.
    ends = [(mp.log(-mp.expm1(first * u)) - first * u, w) for u, w in nodes]
    tops = [(second * v - mp.log(-mp.expm1(second * v)), w) for v, w in nodes]
    for x, wx in ends:
        for y, wy in tops:
            slope = (y - x) / (high - low)
            intercept = x - low * slope
            value = mp.fsum(log_binomial(intercept + t * slope, s, n - s) for t, s, n in counts)
            weight = wx * wy * mp.exp(value)
            for i, term in enumerate((1, intercept, slope, logistic(intercept + 65 * slope))):
                totals[i] += weight * term
    return [totals[0] * constant] + [t / totals[0] for t in totals[1:]]


def cloglog_case(x):
    """mpmath evaluates the two tails separately and differentiates the log probability numerically."""
    with mp.workdps(500):
        def probability(t):
            return -mp.expm1(-mp.exp(t))

        def logarithm(t):
            return mp.log1p(-mp.exp(-mp.exp(t))) if t > 0 else mp.log(probability(t))

        t = mpf(x)
        return {"x": x, "probability": float(probability(t)), "density": float(mp.diff(probability, t)),
                "logarithm": float(logarithm(t)), "slope": float(mp.diff(logarithm, t)), "failure": float(-mp.exp(t))}


def flights():
    """Draper (1993), doi:10.24432/C5PW2T. Keep launch order as the last key for tied rows."""
    path = Path(__file__).with_name("o-ring-erosion-or-blowby.data")
    data = path.read_bytes().replace(b"\r\n", b"\n")
    if hashlib.sha256(data).hexdigest() != "7f38e97b501414fe1c08dfef29432065f0114ed997f5099ce28036086ef1c236":
        raise ValueError("Unexpected flight data")
    return sorted((t, count > 0, order) for _, count, t, _, order in np.loadtxt(path, dtype=int))


def flight_posterior(link, degree):
    """Gauss-Legendre quadrature over two independent uniforms, before the change of variables to predictors."""
    nodes, weights = roots_legendre(degree)
    uniform = (1 + nodes) / 2
    tail = uniform ** (1 / 0.577)
    if link == "logit":
        low, high, target = -logit(tail), logit(tail), logit(0.25)
        inverse = expit
    elif link == "probit":
        low, high, target = -ndtri(tail), ndtri(tail), ndtri(0.25)
        inverse = ndtr
    else:
        low, high = np.log(-np.log(tail)), np.log(-np.log1p(-tail))
        target = np.log(-np.log(0.75))

        def inverse(x):
            return -np.expm1(-np.exp(x))

    slope = (high - low[:, None]) / 20
    midpoint = (high + low[:, None]) / 2
    probability = inverse(midpoint)
    with np.errstate(divide="ignore"):
        ld25 = 65 + (target - midpoint) / slope

    def log_likelihood(t, event):
        x = midpoint + (t - 65) * slope
        if link == "cloglog" and not event:
            return -np.exp(x)
        return np.log(inverse(x if event else -x))

    rows = flights()
    log_mass = np.log(np.outer(weights, weights) / 4)
    for t, event, _ in rows:
        log_mass += log_likelihood(t, event)

    def average(y, w):
        return float(np.sum(y * w) / w.sum())

    def quantiles(y, w):
        order = y.ravel().argsort()
        cumulative = w.ravel()[order].cumsum()
        return np.interp([0.05, 0.5, 0.95], cumulative / cumulative[-1], y.ravel()[order]).tolist()

    slopes = []
    summaries = []
    for case in range(len(rows) + 1):
        w = np.exp(log_mass if case == 0 else log_mass - log_likelihood(*rows[case - 1][:2]))
        slopes.append(average(slope, w))
        if case in (0, 18):
            summaries.append({"case": case, "probability": average(probability, w), "slope": quantiles(slope, w),
                              "ld25": quantiles(ld25, w)})
    return {"name": link, "means": slopes, "summaries": summaries}


def binary_links():
    points = [-1000, -745, -710, -40, -37, -3, -0.5, 0, 0.5, 2, 3.6, 4, 6, 6.6, 6.62, 7, 10]
    result = {"versions": {name: version(name) for name in ("mpmath", "numpy", "scipy")},
              "cloglog": [cloglog_case(x) for x in points], "fits": []}
    for link in ("logit", "probit", "cloglog"):
        coarse, fine = (flight_posterior(link, n) for n in (800, 1200))
        np.testing.assert_allclose(coarse["means"], fine["means"], atol=1e-6, rtol=0, equal_nan=False)
        for a, b in zip(coarse["summaries"], fine["summaries"], strict=True):
            for key, tolerance in (("probability", 1e-6), ("slope", 0.0005), ("ld25", 0.02)):
                np.testing.assert_allclose(a[key], b[key], atol=tolerance, rtol=0, equal_nan=False)
        result["fits"].append(fine)
    write(result, "binary_links.json")


def main():
    mp.dps = 50
    versions = {name: version(name) for name in ("mpmath", "scipy")}
    result = {"versions": versions, "pairs": [], "triples": [], "designs": []}
    for name, stated in PAIRS.items():
        result["pairs"].append({"name": name, "stated": stated, "shapes": numbers(fit_pair(stated))})
    for name, stated in TRIPLES.items():
        for loss in ("levels", "values"):
            shapes, smallest = fit_triple(stated, loss)
            result["triples"].append({"name": f"{name}, {loss}", "stated": stated, "loss": loss,
                                      "shapes": numbers(shapes), "smallest": float(smallest)})
    for name, design in DESIGNS.items():
        case = {"name": name, **{key: value for key, value in design.items() if key != "points"}, "densities": []}
        for point in design["points"]:
            value, gradient = induced_density(design, point)
            case["densities"].append({"point": point, "value": float(value), "gradient": numbers(gradient)})
        mode, information = posterior_mode(design)
        case["mode"] = numbers(mode)
        case["information"] = [numbers(row) for row in information]
        result["designs"].append(case)

    mp.dps = 25
    design = DESIGNS["two temperatures"]
    coarse, fine = moments(design, 4), moments(design, 5)
    if any(abs(x / y - 1) > mpf(10) ** -12 for x, y in zip(coarse, fine, strict=True)):
        raise RuntimeError("The integration has not converged.")
    names = ("evidence", "intercept", "slope", "probability65")
    result["designs"][0]["moments"] = dict(zip(names, numbers(fine), strict=True))
    write(result)
    binary_links()


def numbers(values):
    return [float(x) for x in values]


def write(result, filename="probability_priors.json"):
    """Keep each case on one line to make changes visible for each."""
    lines = [f'  "versions": {json.dumps(result.pop("versions"))}']
    for key, cases in result.items():
        text = ",\n    ".join(json.dumps(case, allow_nan=False) for case in cases)
        lines.append(f'  "{key}": [\n    {text}\n  ]')
    path = Path(__file__).with_name(filename)
    path.write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

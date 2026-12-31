"""Write how much the launch analysis depends on the link, each flight and the prior.

Run `uv run --locked flight_sensitivity.py` in this directory. README.md describes the cases. The script stops if a
finer grid or another integration rule gives a different answer.
"""

import itertools
from concurrent.futures import ProcessPoolExecutor
from importlib.metadata import version

import numpy as np
from mpmath import mp, mpf
from probability_priors import DESIGNS, flights, product, write
from scipy.special import betaln, comb, expit, log_ndtr, ndtri, roots_legendre, xlogy

LINKS = ("logit", "probit", "cloglog")
SHAPE = 0.577
FLIGHTS = flights()
TEMPERATURES = np.array([row[0] for row in FLIGHTS])
EVENTS = np.array([int(row[1]) for row in FLIGHTS])
LEVELS, INDEX, SIZES = np.unique(TEMPERATURES, return_inverse=True, return_counts=True)
FAILURES = np.bincount(INDEX, EVENTS).astype(int)
# The number of temperatures in the first half of an enumeration. The halves then have 512 and 1,440 cases.
HALF = 8
# A pair of beta shapes for the probability at 55 and at 75 degrees, or None for no information about that predictor.
PRIORS = {
    "stated": ((1, SHAPE), (SHAPE, 1)),
    "uniform": ((1, 1), (1, 1)),
    "without 55": (None, (SHAPE, 1)),
    "without 75": ((1, SHAPE), None),
    "flat": (None, None),
}
# Beta shapes, trials and successes at six profiles. The counts add up to 300.
TRIALS = [80, 60, 50, 40, 40, 30]
SUCCESSES = [6, 21, 24, 9, 5, 22]


def log_terms(link, x):
    """Return the log probability of no event and of an event at a predictor."""
    if link == "logit":
        return -np.logaddexp(0, x), -np.logaddexp(0, -x)
    if link == "probit":
        return log_ndtr(-x), log_ndtr(x)
    rate = np.exp(np.minimum(x, 700))
    # Below -30, ln(1 - exp(-r)) agrees with ln(r) - r / 2. This avoids the logarithm of a zero.
    return -rate, np.where(x < -30, x - rate / 2, np.log(-np.expm1(-np.maximum(rate, 1e-14))))


class Grid:
    """Equal steps in one coordinate for each temperature, which converge faster than any power of the step.

    The coordinate is the log odds of the probability. For a flat predictor it is the predictor. Neither has an end
    point, so the integrand goes smoothly to zero on both sides.
    """

    def __init__(self, link, prior="stated", step=0.2):
        axes = [self.axis(link, shapes, step) for shapes in PRIORS[prior]]
        (low, first), (high, second) = axes
        self.low, self.high = low[:, None], high[None, :]
        self.prior = first[:, None] + second[None, :]
        self.slope = (self.high - self.low) / 20
        self.terms = [log_terms(link, self.low + (t - 55) * self.slope) for t in LEVELS]
        self.total = self.prior + sum(self.terms[i][y] for i, y in zip(INDEX, EVENTS, strict=True))

    @staticmethod
    def axis(link, shapes, step):
        z = np.arange(-70, 70 + step / 2, step) + 0.03
        if shapes is None:
            return z, np.full(z.shape, np.log(step))
        no, yes = -np.logaddexp(0, z), -np.logaddexp(0, -z)
        weight = shapes[0] * yes + shapes[1] * no - betaln(*shapes) + np.log(step)
        if link == "logit":
            return z, weight
        if link == "probit":
            return np.where(z < 0, ndtri(expit(np.minimum(z, 0))), -ndtri(expit(-np.maximum(z, 0)))), weight
        return np.log(-no), weight

    def posterior(self, total):
        mass = np.exp(total)
        evidence = mass.sum()
        return evidence, mass / evidence

    def probabilities(self, weights):
        """Average the probability of an event at the temperature of every original flight."""
        return np.array([(weights * np.exp(yes)).sum() for _, yes in self.terms])[INDEX]


def bernoulli(p, q):
    return float((xlogy(p, p / q) + xlogy(1 - p, (1 - p) / (1 - q))).sum())


def deletions(grid):
    evidence, full = grid.posterior(grid.total)
    chances = grid.probabilities(full)
    rows = []
    for i, y in zip(INDEX, EVENTS, strict=True):
        term = grid.terms[i][y]
        retained, weights = grid.posterior(grid.total - term)
        log_ratio = np.log(evidence / retained)
        remaining = grid.probabilities(weights)
        rows.append([retained, (weights * grid.slope).sum(), (full * term).sum() - log_ratio,
                     log_ratio - (weights * term).sum(), bernoulli(chances, remaining), bernoulli(remaining, chances)])
    return evidence, (full * grid.slope).sum(), np.array(rows)


def legendre(link, degree=1024):
    """Integrate over two uniform variables. This rule shares no nodes, weights or coordinates with the grid."""
    nodes, weights = roots_legendre(degree)
    log_uniform = np.log((1 + nodes) / 2)
    log_tail = log_uniform / SHAPE
    tail = np.exp(log_tail)
    odds = log_tail - np.log1p(-tail)
    # The probability is 1 - tail at 55 degrees and the tail itself at 75 degrees.
    if link == "logit":
        low, high = -odds, odds
    elif link == "probit":
        low, high = -ndtri(tail), ndtri(tail)
    else:
        low, high = np.log(-log_tail), np.log(-np.log1p(-tail))
    grid = object.__new__(Grid)
    grid.low, grid.high = low[:, None], high[None, :]
    grid.slope = (grid.high - grid.low) / 20
    grid.terms = [log_terms(link, grid.low + (t - 55) * grid.slope) for t in LEVELS]
    grid.total = np.log(np.outer(weights, weights) / 4) + sum(
        grid.terms[i][y] for i, y in zip(INDEX, EVENTS, strict=True))
    return deletions(grid)


def prior_predictive(link, step):
    """Enumerate every possible number of events at each temperature, and add the chance of the unlikely data sets."""
    grid = Grid(link, step=step)
    # The points left out hold less than 1e-9 of the prior in total.
    kept = grid.prior > np.log(1e-14)
    terms = [(no[kept], yes[kept]) for no, yes in grid.terms]
    weights = np.exp(grid.prior[kept])

    def block(indices):
        counts = list(itertools.product(*(range(SIZES[i] + 1) for i in indices)))
        chances = np.empty((len(counts), weights.size))
        for chance, row in zip(chances, counts, strict=True):
            np.exp(sum(n * terms[i][1] + (SIZES[i] - n) * terms[i][0] for n, i in zip(row, indices, strict=True)),
                   out=chance)
        ways = [np.prod([comb(SIZES[i], n) for n, i in zip(row, indices, strict=True)]) for row in counts]
        return counts, chances, np.array(ways)

    # The chance of one data set is a sum over the grid. Split the temperatures in two to share most of the products.
    first, second = block(range(HALF)), block(range(HALF, len(LEVELS)))
    each = (first[1] * weights) @ second[1].T
    chance = each * np.outer(first[2], second[2])
    np.testing.assert_allclose(chance.sum(), 1, atol=1e-6)
    observed = each[first[0].index(tuple(FAILURES[:HALF])), second[0].index(tuple(FAILURES[HALF:]))]
    events = np.array([sum(row) for row in first[0]])[:, None] + np.array([sum(row) for row in second[0]])
    return [chance[each <= observed * (1 + 1e-9)].sum(),
            *(chance[events == n].sum() for n in range(len(FLIGHTS) + 1))]


def posterior_predictive(link, step):
    """Return the chance of each number of events in 23 new flights at the same temperatures."""
    grid = Grid(link, step=step)
    _, weights = grid.posterior(grid.total)
    chances = [np.ones_like(weights)]
    for i in INDEX:
        no, yes = (np.exp(term) for term in grid.terms[i])
        previous = [0, *chances, 0]
        chances = [previous[n] * yes + previous[n + 1] * no for n in range(len(chances) + 1)]
    return [(weights * chance).sum() for chance in chances]


def link_density(link, name, points):
    """Differentiate each probability numerically, instead of using a formula for the change of variables."""
    design = DESIGNS[name]
    inverse = {"probit": mp.ncdf, "cloglog": lambda x: -mp.expm1(-mp.exp(x))}[link]

    def log_density(*coefficients):
        total = mp.log(abs(mp.det(mp.matrix(design["anchors"]))))
        for x, a, b in zip(product(design["anchors"], coefficients), design["alpha"], design["beta"], strict=True):
            a, b = mpf(a), mpf(b)
            below, above = inverse(x), inverse(-x) if link == "probit" else mp.exp(-mp.exp(x))
            total += (a - 1) * mp.log(below) + (b - 1) * mp.log(above) - mp.log(mp.beta(a, b))
            total += mp.log(mp.diff(inverse, x))
        return total

    cases = []
    for point in points:
        point = [mpf(x) for x in point]
        orders = [tuple(int(i == j) for j in range(len(point))) for i in range(len(point))]
        cases.append({"point": [float(x) for x in point], "value": float(log_density(*point)),
                      "gradient": [float(mp.diff(log_density, tuple(point), order)) for order in orders]})
    return {"name": f"{link}, {name}", "link": link, "design": name, "densities": cases}


def beta_divergence(p, q):
    """Return the mean of ln(p / q) under p, for two beta distributions with shapes p and q."""
    return (mp.log(mp.beta(*q)) - mp.log(mp.beta(*p)) + (p[0] - q[0]) * mp.digamma(p[0])
            + (p[1] - q[1]) * mp.digamma(p[1]) + (sum(q) - sum(p)) * mp.digamma(sum(p)))


def six_profiles():
    """With all the data at the anchors and a logit link, each probability keeps its own beta posterior."""
    design = DESIGNS["six profiles with an interaction"]
    result = []
    for profile, (a, b, n, s) in enumerate(zip(design["alpha"], design["beta"], TRIALS, SUCCESSES, strict=True)):
        full = (mpf(a) + s, mpf(b) + n - s)
        case = {"profile": profile, "trials": n, "successes": s, "mean": float(full[0] / sum(full)),
                "withoutPrior": float(mpf(s) / n), "deletions": []}
        for event in (0, 1):
            retained = (full[0] - event, full[1] - (1 - event))
            case["deletions"].append({"event": event, "mean": float(retained[0] / sum(retained)),
                                      "fullToDeleted": float(beta_divergence(full, retained)),
                                      "deletedToFull": float(beta_divergence(retained, full))})
        result.append(case)
    return result


def prior_cases(link):
    cases = []
    for prior in PRIORS:
        values = []
        for step in (0.2, 0.25):
            grid = Grid(link, prior, step)
            integral, weights = grid.posterior(grid.total)
            middle = np.exp(log_terms(link, (grid.low + grid.high) / 2)[1])
            values.append([integral, (weights * grid.slope).sum(), (weights * middle).sum(),
                           *grid.probabilities(weights)])
        np.testing.assert_allclose(values[1], values[0], rtol=1e-10, atol=0)
        fine = np.array(values[0])
        if prior == "stated":
            stated = fine[3:]
        cases.append({"name": f"{link}, {prior}", "link": link, "prior": prior, "integral": fine[0], "slope": fine[1],
                      "probabilityAt65": fine[2], "predictedStatedToThis": bernoulli(stated, fine[3:])})
    return cases


def link_case(link):
    evidence, slope, rows = deletions(Grid(link))
    for other, tolerance in ((deletions(Grid(link, step=0.25)), 1e-10), (legendre(link), 2e-6)):
        np.testing.assert_allclose([evidence, slope], other[:2], rtol=tolerance, atol=0)
        np.testing.assert_allclose(rows, other[2], rtol=tolerance, atol=tolerance)
    checks = prior_predictive(link, 0.4)
    np.testing.assert_allclose(prior_predictive(link, 0.6), checks, atol=1e-6, rtol=0)
    counts = posterior_predictive(link, 0.25)
    np.testing.assert_allclose(posterior_predictive(link, 0.35), counts, atol=1e-10, rtol=0)
    names = ("Evidence", "Slope", "FullToDeleted", "DeletedToFull", "PredictedFullToDeleted", "PredictedDeletedToFull")
    return {"name": link, "evidence": evidence, "slope": slope,
            **{f"deletion{name}": rows[:, i].tolist() for i, name in enumerate(names)},
            "unlikelyData": checks[0], "priorEvents": checks[1:], "posteriorEvents": counts}


def main():
    result = {"versions": {name: version(name) for name in ("mpmath", "numpy", "scipy")}}
    with ProcessPoolExecutor(max_workers=len(LINKS)) as pool:
        result["links"] = list(pool.map(link_case, LINKS))
        result["priors"] = [case for cases in pool.map(prior_cases, LINKS) for case in cases]
    mp.dps = 40
    points = {"two temperatures": [[2, -0.03125], [0, 0], [9, -0.25]],
              "six profiles with an interaction": [[-1, 0.0625, -0.5, 0.03125, 0.25, 0.015625], [0, 0, 0, 0, 0, 0]]}
    result["densities"] = [link_density(link, name, points[name]) for link in LINKS[1:] for name in points]
    result["profiles"] = six_profiles()
    write(result, "flight_sensitivity.json")


if __name__ == "__main__":
    main()

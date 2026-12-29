"""Integrate the models in samples/CatchRates or the hunter model in case C45.

Run `uv run --locked count_mixtures.py` here. Add --hunters for Table 13.6. README.md gives the models.
The script checks a second grid and uses no random draws.
"""

import csv
import json
from argparse import ArgumentParser
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import mp, mpf
from scipy.integrate import quad
from scipy.optimize import minimize
from scipy.special import betainc, gammaln, logsumexp, ndtr, pdtr
from scipy.stats import nbinom, norm, poisson

HERE = Path(__file__).resolve().parent
parser = ArgumentParser(description=__doc__)
parser.add_argument("--hunters", action="store_true", help="Check the two posterior means for C45.")
HUNTERS = parser.parse_args().hunters
source = HERE / "hunters.csv" if HUNTERS else HERE.parents[2] / "samples" / "CatchRates" / "Catches.csv"
with source.open(encoding="utf-8") as file:
    ROWS = list(csv.DictReader(file))
columns = ("age", "trips", "kills" if HUNTERS else "fish")
AGE, TRIPS, FISH = (np.array([float(row[name]) for row in ROWS]) for name in columns)
YEARS = AGE - AGE.mean()
DESIGN = np.stack([np.ones_like(YEARS), YEARS, YEARS**2], axis=1)
# The prior variance of each coefficient, and the shape and rate of the gamma prior for each precision.
VARIANCE, PRIOR = 1000.0, 0.001
# The angler whose rate the sample reports. A new angler of the same age also makes ten trips.
SEEN = 18
AHEAD, MANY, HALF = 10.0, 20, 0.5
# For each law: the last points of the logarithm of its spread, the space between them, the space between points for
# the effect, and the number of points for each coefficient.
GRIDS = {
    "logNormal": [((-4.5, 1.5), 0.2, 0.6, 8), ((-4.8, 1.8), 0.15, 0.5, 10)],
    "gamma": [((-4.0, 10.0), 0.2, None, 20), ((-5.0, 11.0), 0.16, None, 26)],
    "equal": [((0.0, 0.0), 1.0, None, 14), ((0.0, 0.0), 1.0, None, 18)],
}


class LogNormal:
    """Anglers whose log rates have normal effects with one standard deviation."""

    def __init__(self, t, space):
        self.sd = np.exp(t)
        # The largest count gives the narrowest peak in the effect. Move the points closer as it narrows.
        space /= np.sqrt(1 + (1 + FISH.max()) * self.sd**2)
        self.z = space * np.arange(-int(9 / space), int(9 / space) + 1)
        self.weight = space * norm.pdf(self.z)
        self.spread = self.sd
        self.precision = self.sd**-2

    def terms(self, eta, trips, fish):
        log_mean = (eta + np.log(trips))[..., None] + self.sd * self.z
        mean = np.exp(log_mean)
        terms = fish[..., None] * log_mean - mean - gammaln(fish + 1)[..., None] + np.log(self.weight)
        value = logsumexp(terms, axis=-1)
        given = np.exp(terms - value[..., None])
        residual = fish[..., None] - mean
        slope = (given * residual).sum(-1)
        return value, slope, (given * (residual**2 - mean)).sum(-1) - slope**2, given

    def predictions(self, eta, terms):
        if HUNTERS:
            return {"sd": np.full(eta.shape[1], self.sd)}
        new = AHEAD * np.exp(eta[SEEN, :, None] + self.sd * self.z)
        given = terms[3][SEEN]
        return {
            "sd": np.full(eta.shape[1], self.sd),
            "knownRate": (given * new).sum(-1) / AHEAD,
            "knownRateSquared": (given * new**2).sum(-1) / AHEAD**2,
            "knownNone": (given * np.exp(-new)).sum(-1),
            "knownMany": 1 - (given * pdtr(MANY - 1, new)).sum(-1),
            "newNone": (self.weight * np.exp(-new)).sum(-1),
            "newMany": 1 - (self.weight * pdtr(MANY - 1, new)).sum(-1),
            "newRateAtMostHalf": ndtr((np.log(HALF) - eta[SEEN]) / self.sd),
        }


class Gamma:
    """Anglers whose rates have gamma multipliers with mean one."""

    def __init__(self, t, _):
        self.precision = np.exp(t)

    def terms(self, eta, trips, fish):
        r, mean = self.precision, trips * np.exp(eta)
        value = gammaln(fish + r) - gammaln(r) - gammaln(fish + 1)
        value = value + r * (np.log(r) - np.log(r + mean)) + fish * (np.log(mean) - np.log(r + mean))
        return value, fish - (fish + r) * mean / (r + mean), -(fish + r) * r * mean / (r + mean) ** 2

    def predictions(self, eta, _):
        r = self.precision
        p = r / (r + AHEAD * np.exp(eta[SEEN]))
        return {
            "precision": np.full(eta.shape[1], r),
            "newNone": p**r,
            "newMany": 1 - betainc(r, MANY, p),
        }


class Equal:
    """Anglers of one age share one rate."""

    precision = None

    def __init__(self, *_):
        pass

    def terms(self, eta, trips, fish):
        mean = trips * np.exp(eta)
        return fish * (eta + np.log(trips)) - mean - gammaln(fish + 1), fish - mean, -mean

    def predictions(self, eta, _):
        new = AHEAD * np.exp(eta[SEEN])
        return {"newNone": np.exp(-new), "newMany": 1 - pdtr(MANY - 1, new)}


def mode(law, start):
    """Return the most likely coefficients at one spread, and the inverse of the curvature there."""

    def height(beta):
        return law.terms(DESIGN @ beta, TRIPS, FISH)[0].sum() - beta @ beta / (2 * VARIANCE)

    beta = start
    for _ in range(100):
        _, slope, curvature = law.terms(DESIGN @ beta, TRIPS, FISH)[:3]
        gradient = DESIGN.T @ slope - beta / VARIANCE
        inverse = np.linalg.inv(np.eye(3) / VARIANCE - (DESIGN.T * curvature) @ DESIGN)
        step = inverse @ gradient
        if gradient @ step < 1e-16:
            return beta, inverse
        while height(beta + step) < height(beta) - 1e-9:
            step /= 2
        beta = beta + step
    raise SystemExit("The search for the mode did not finish.")


def posterior(law_type, limits, space, inner, count):
    """Add up the posterior on a grid.

    The points are even in the logarithm of the spread, and Gauss-Hermite points around the mode of the coefficients.
    """
    x, w = np.polynomial.hermite_e.hermegauss(count)
    points = np.stack(np.meshgrid(x, x, x, indexing="ij")).reshape(3, -1)
    log_weights = np.log(np.stack(np.meshgrid(w, w, w, indexing="ij")).reshape(3, -1)).sum(0) + (points**2).sum(0) / 2
    start = np.linalg.lstsq(DESIGN, np.log((FISH + 0.5) / TRIPS))[0]
    totals, averages, scores = [], [], []
    for i in range(round((limits[1] - limits[0]) / space) + 1):
        law = law_type(limits[0] + space * i, inner)
        start, inverse = mode(law, start)
        root = np.linalg.cholesky(inverse)
        beta = start[:, None] + root @ points
        eta = DESIGN @ beta
        terms = law.terms(eta, TRIPS[:, None], FISH[:, None])
        prior = -(beta**2).sum(0) / (2 * VARIANCE)
        if law.precision is not None:
            # The gamma density of the precision, times the change of variables to its logarithm.
            prior += PRIOR * (np.log(law.precision) - law.precision)
        weights = terms[0].sum(0) + prior + log_weights + np.log(np.diag(root)).sum()
        values = {f"beta{j}": beta[j] for j in range(3)} | law.predictions(eta, terms)
        for name in ("beta0", "beta1", "beta2", "sd", "precision"):
            if name in values:
                values[f"{name}Squared"] = values[name] ** 2
        # Reduce the coefficients here, and combine the spreads below.
        totals.append(logsumexp(weights))
        chances = np.exp(weights - totals[-1])
        averages.append({name: chances @ value for name, value in values.items()})
        scores.append(logsumexp(weights - terms[0], axis=1))
    total = logsumexp(totals)
    chances = np.exp(np.array(totals) - total)
    result = {name: float(chances @ [average[name] for average in averages]) for name in averages[0]}
    # The held-out probability of a count is the harmonic mean of its probabilities.
    result["elpd"] = float((total - logsumexp(scores, axis=0)).sum())
    return result


def check(expected, actual, tolerance, source):
    if not abs(actual - expected) <= tolerance:
        raise SystemExit(f"{source} gives {actual}, not {expected}.")


def summary(name, law_type):
    first, second = (posterior(law_type, *grid) for grid in GRIDS[name])
    for key, value in first.items():
        # A held-out score has a heavier tail in the coefficients than the posterior, so it converges more slowly.
        # A mean can be close to zero. Compare it with the size of the values that it averages.
        tolerance = 1e-3 if key == "elpd" else 1e-6 * np.sqrt(first.get(f"{key}Squared", value**2))
        check(value, second[key], tolerance, f"The finer grid for {name} {key}")
    names = [key for key in second if f"{key}Squared" in second]
    moments = {key: [second[key], float(np.sqrt(second[f"{key}Squared"] - second[key] ** 2))] for key in names}
    beta = [moments.pop(f"beta{j}") for j in range(3)]
    rest = {key: value for key, value in second.items() if key not in names and not key.endswith("Squared")}
    return {"betaInYears": beta} | moments | rest


def maximum_likelihood():
    def loss(point):
        return -LogNormal(point[3], 0.2).terms(DESIGN @ (point[:3] * [1, 0.1, 0.01]), TRIPS, FISH)[0].sum()

    options = {"xatol": 1e-9, "fatol": 1e-12, "maxiter": 20_000, "maxfev": 20_000}
    best = minimize(loss, [-0.5, 0, -0.1, -0.5], method="Nelder-Mead", options=options)
    again = minimize(loss, [0, 0.5, 0.5, 0], method="Nelder-Mead", options=options)
    for value, other in zip(best.x, again.x, strict=True):
        check(value, other, 1e-6, "Another starting point")
    return {
        "betaInYears": [float(v) for v in best.x[:3] * [1, 0.1, 0.01]],
        "sd": float(np.exp(best.x[3])),
        "logLikelihood": -float(best.fun),
    }


def log_normal_probability(log_mean, sd, count):
    """Integrate a Poisson probability over a normal effect, and compare SciPy's integral of its own densities."""
    log_mean, sd = mpf(log_mean), mpf(sd)
    peak = (mp.log(count + mpf("0.5")) - log_mean) / sd

    def value(z):
        return mp.npdf(z) * mp.exp(count * (log_mean + sd * z) - mp.exp(log_mean + sd * z)) / mp.factorial(count)

    result = mp.quad(value, sorted({mpf(-12), mpf(0), max(mpf(-12), min(peak, mpf(12))), mpf(12)}))
    m, s = float(log_mean), float(sd)
    options = {"epsabs": 0, "epsrel": 1e-11, "limit": 500}
    other = quad(lambda z: norm.pdf(z) * poisson.pmf(count, np.exp(m + s * z)), -12, 12, **options)[0]
    check(1, other / float(result), 1e-8, f"SciPy for a count of {count}")
    return result


def matched():
    """Compare three laws for a count with mean 5. The two mixtures both have variance 15."""
    r, variance = mpf("2.5"), mp.log(mpf("1.4"))
    log_mean, sd = mp.log(5) - variance / 2, mp.sqrt(variance)
    p = r / (r + 5)
    laws = {
        "equal": lambda k: mp.exp(-5) * mpf(5) ** k / mp.factorial(k),
        "gamma": lambda k: mp.gamma(k + r) / (mp.gamma(r) * mp.factorial(k)) * p**r * (1 - p) ** k,
        "logNormal": lambda k: log_normal_probability(log_mean, sd, k),
    }
    result = {}
    for name, law in laws.items():
        chances = [law(k) for k in range(MANY)]
        result[name] = [float(chances[0]), float(1 - mp.fsum(chances))]
    check(result["equal"][1], poisson.sf(MANY - 1, 5), 1e-14, "SciPy's Poisson tail")
    check(result["gamma"][1], nbinom.sf(MANY - 1, 2.5, 1 / 3), 1e-14, "SciPy's negative binomial tail")
    return result


if HUNTERS:
    coarse = posterior(LogNormal, (-4.5, 1.5), 0.15, 0.5, 8)
    fine = posterior(LogNormal, (-4.8, 1.8), 0.1, 0.4, 10)
    targets = (("beta2", 1e-9, -0.002747, 0.000676), ("sd", 1e-6, 0.437528, 0.098589))
    for key, tolerance, published, deviation in targets:
        print(f"{key}: {coarse[key]} and {fine[key]}")
        check(coarse[key], fine[key], tolerance, f"The finer grid for C45 {key}")
        check(published, fine[key], 0.0000005 + 4 * deviation / np.sqrt(1000), f"Table 13.6 for {key}")
    raise SystemExit

mp.dps = 30
CASES = [(-1.5, 0.5, 0), (1.0, 0.7, 0), (2.5, 0.7, 41), (3.0, 1.2, 5), (0.0, 1.5, 20)]
output = {
    "versions": {name: version(name) for name in ("mpmath", "numpy", "scipy")},
    **{name: [int(v) for v in values] for name, values in (("age", AGE), ("trips", TRIPS), ("fish", FISH))},
    "logNormal": summary("logNormal", LogNormal),
    "gamma": summary("gamma", Gamma),
    "equal": summary("equal", Equal),
    "maximumLikelihood": maximum_likelihood(),
    "integrated": [[*case, float(mp.log(log_normal_probability(*case)))] for case in CASES],
    "matched": matched(),
}
lines = [f"  {json.dumps(name)}: {json.dumps(value)}" for name, value in output.items()]
Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")

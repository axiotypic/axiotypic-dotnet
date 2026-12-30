"""Writes the ordered answers that OrderedLogisticTests compares with.

Run `uv run --locked ordered_logistic.py` in this directory. mpmath takes every input as the exact value of its double.
README.md gives the models. No result comes from a simulation. The script stops if numerical derivatives or SciPy
disagree with a probability, or if other grids or SciPy's own integration give another posterior.
"""

import json
from collections import Counter
from importlib.metadata import version
from itertools import pairwise
from pathlib import Path

import numpy as np
from mpmath import diff, exp, fabs, findroot, log, mp, mpf
from scipy.integrate import cubature
from scipy.special import expit, log_expit

# A threshold minus the predictor. The tails of the logistic function are near 4e-18 at both ends.
DISTANCES = [
    -40.0, -36.75, -30.0, -20.0, -10.0, -5.0, -2.5, -1.0, -0.125, -1e-3, -1e-9, 0.0, 1e-9, 1e-3, 0.125, 1.0, 2.5, 5.0,
    10.0, 20.0, 30.0, 36.75, 40.0,
]  # fmt: skip

# The distance between the two thresholds of a middle answer.
GAPS = [1e-12, 1e-6, 1e-3, 0.25, 0.6875, 0.75, 2.0, 10.0, 40.0, 80.0, 800.0]

# The second and third predictors make the subtraction round.
PREDICTORS = [0.0, 0.3, -2.7]

# The middle of three answers in a model with priors: predictors, first thresholds and logarithms of the gap.
# The smallest gap is near 1e-16. Adding it still changes both thresholds.
MODEL_PREDICTORS = [1.0, -2.5, 0.3]
MODEL_FIRST = [0.0, -0.75]
MODEL_LOG_GAPS = [-36.8, -34.5, -27.6, -13.8, -7.0, 0.0, 2.0]

# The answers of ten people to "How often did you feel tired?". Five work the old rota and five the new one.
LABELS = ["never", "sometimes", "often"]
OLD_ROTA = ["often", "sometimes", "often", "often", "sometimes"]
NEW_ROTA = ["sometimes", "never", "sometimes", "often", "never"]
CHANGE_SD, FIRST_MEAN, FIRST_SD, GAP_SD = 1.0, -1.0, 1.5, 2.0

# The number of points for the change, the first threshold and the logarithm of the gap, with their limits.
GRIDS = {
    "main": ((97, -8, 8), (97, -13, 11), (161, -16, 4)),
    "finer": ((145, -8, 8), (145, -13, 11), (241, -16, 4)),
    "wider": ((121, -10, 10), (129, -17, 15), (225, -23, 5)),
}

# Two named answers at whole numbers from 0 to 9.
YES_OR_NO = ["no", "no", "yes", "no", "no", "yes", "no", "yes", "yes", "yes"]


def logistic(x):
    return 1 / (1 + exp(-x))


def check(name, ours, theirs, tolerance):
    if fabs(mpf(theirs) - ours) > tolerance * fabs(ours):
        raise SystemExit(f"{name}: {theirs} is not {mp.nstr(ours, 17)}.")


def probability(x, below, above):
    """Subtract the two values of the logistic function. The precision leaves enough digits."""
    upper = 1 if above is None else logistic(above - x)
    return upper if below is None else upper - logistic(below - x)


def answer_case(x, below, above):
    values = [None if value is None else mpf(value) for value in (x, below, above)]
    p = probability(*values)
    slopes = []
    for i in range(3):
        if values[i] is None:
            slopes.append(None)
            continue

        # The density of the logistic distribution at each threshold, divided by the probability.
        densities = [0 if t is None else logistic(t - values[0]) * logistic(values[0] - t) for t in values[1:]]
        slope = [densities[0] - densities[1], -densities[0], densities[1]][i] / p

        def moved(t, i=i):
            return log(probability(*values[:i], t, *values[i + 1 :]))

        numerical = diff(moved, values[i], h=mpf(10) ** -30)
        # The slope for the predictor is zero halfway between the thresholds.
        if fabs(numerical - slope) > mpf(10) ** -25 * (1 + fabs(slope)):
            raise SystemExit(f"The slope at {x, below, above} is {numerical}, not {slope}.")
        slopes.append(float(slope))

    # SciPy works from the lower tail. Skip a pair of thresholds so close that the subtraction loses digits.
    if below is None or above is None:
        check("SciPy", log(p), log_expit(above - x if below is None else x - below), 1e-13)
    elif above - below > 0.1:
        lower, upper = below - x, above - x
        if lower + upper > 0:
            lower, upper = -upper, -lower
        check("SciPy", p, expit(upper) - expit(lower), 1e-12)
    return {
        "predictor": x,
        "below": below,
        "above": above,
        "probability": float(p),
        "logarithm": float(log(p)),
        "slopes": slopes,
    }


def answer_cases():
    for x in PREDICTORS:
        for distance in DISTANCES:
            threshold = distance + x
            yield answer_case(x, None, threshold)
            yield answer_case(x, threshold, None)
            for gap in GAPS:
                yield answer_case(x, threshold, threshold + gap)
        # The thresholds on both sides, at equal and at almost equal distances.
        for half in (0.5, 5.0, 40.0):
            for shift in (0.0, 1e-9, -1e-9):
                yield answer_case(x, x - half, x + half + shift)


def model_cases():
    """The log density of a model with one middle answer, and its slopes for the parameters that a sampler moves."""

    def log_density(x, first, log_gap):
        gap = exp(log_gap)
        log_prior = -(first**2) / 2 - gap**2 / 2 + log(2) - log(2 * mp.pi)
        return log(probability(x, first, first + gap)) + log_prior + log_gap

    for x in MODEL_PREDICTORS:
        for first in MODEL_FIRST:
            for log_gap in MODEL_LOG_GAPS:
                point = [mpf(value) for value in (x, first, log_gap)]
                orders = [tuple(int(i == j) for j in range(3)) for i in range(3)]
                slopes = [diff(log_density, tuple(point), order, h=mpf(10) ** -30) for order in orders]
                # Moving the first threshold moves both thresholds, as moving the predictor the other way does.
                if fabs(slopes[1] + slopes[0] + point[1]) > mpf(10) ** -25:
                    raise SystemExit(f"The slopes at {x, first, log_gap} do not agree.")
                yield {
                    "position": [x, first, log_gap],
                    "logDensity": float(log_density(*point)),
                    "slopes": [float(slope) for slope in slopes],
                }


def log_likelihood(change, first, gap):
    """Adds the logarithm of each probability from the subtraction. Counting equal rows saves time."""
    total = 0
    for x, answers in ((0, OLD_ROTA), (change, NEW_ROTA)):
        cumulative = [0, expit(first - x), expit(first + gap - x), 1]
        for answer, count in sorted(Counter(answers).items()):
            k = LABELS.index(answer)
            # At the edge of a grid the difference can round to zero. The posterior is negligible there.
            total = total + count * np.log(np.maximum(cumulative[k + 1] - cumulative[k], 1e-300))
    return total


def log_prior(change, first, gap):
    return (
        -(change**2) / (2 * CHANGE_SD**2)
        - (first - FIRST_MEAN) ** 2 / (2 * FIRST_SD**2)
        - gap**2 / (2 * GAP_SD**2)
        - 1.5 * np.log(2 * np.pi)
        + np.log(2)
        - np.log(CHANGE_SD * FIRST_SD * GAP_SD)
    )


def quantities(change, first, gap):
    """The integrands after the first are the ones to average over the posterior."""
    second = first + gap
    often = [expit(-second), expit(change - second)]
    never = expit(first)
    one = np.ones(np.broadcast_shapes(np.shape(change), np.shape(first), np.shape(gap)))
    values = [one, change, change**2, first, first**2, second, second**2, gap, gap**2, *often, never]
    return np.stack([value * one for value in values])


NAMES = [
    "change", "change^2", "first", "first^2", "second", "second^2", "gap", "gap^2", "oftenOld", "oftenNew", "neverOld",
]  # fmt: skip


def summarize(integrals):
    result = {name: float(value / integrals[0]) for name, value in zip(NAMES, integrals[1:], strict=True)}
    return result | {"logEvidence": float(np.log(integrals[0]))}


def grid_posterior(*axes):
    """Add equally spaced points. The sum converges fast because the ends are close to zero."""
    change, first, log_gap = np.meshgrid(*(np.linspace(a, b, n) for n, a, b in axes), indexing="ij", sparse=True)
    gap = np.exp(log_gap)
    weight = np.exp(log_likelihood(change, first, gap) + log_prior(change, first, gap) + log_gap)
    cell = np.prod([(b - a) / (n - 1) for n, a, b in axes])
    return summarize(np.sum(weight * quantities(change, first, gap), axis=(1, 2, 3)) * cell)


def scipy_posterior():
    # This has the gap itself as a variable, so an error in the change of variables above would show.
    def integrand(points):
        change, first, gap = points.T
        density = np.exp(log_likelihood(change, first, gap) + log_prior(change, first, gap))
        return (density * quantities(change, first, gap)).T

    result = cubature(integrand, [-8, -13, 0], [8, 11, 20], rule="gk21", rtol=1e-9, atol=0)
    if result.status != "converged":
        raise SystemExit("SciPy did not converge.")
    return summarize(result.estimate)


def posterior():
    results = {name: grid_posterior(*axes) for name, axes in GRIDS.items()}
    for source, other, tolerance in (
        ("The finer grid", results["finer"], 1e-11),
        ("The wider grid", results["wider"], 1e-11),
        ("SciPy", scipy_posterior(), 1e-8),
    ):
        for name, value in results["main"].items():
            check(f"{source}, {name}", mpf(value), other[name], tolerance)
    return {"labels": LABELS, "old": OLD_ROTA, "new": NEW_ROTA, **results["main"]}


def yes_or_no():
    """Fits P(yes) = logistic(slope x - threshold) by maximum likelihood, as in logistic regression."""
    y = [int(answer == "yes") for answer in YES_OR_NO]

    def score(threshold, slope):
        residuals = [yi - logistic(slope * x - threshold) for x, yi in enumerate(y)]
        return [mp.fsum(residuals), mp.fsum(x * r for x, r in enumerate(residuals))]

    threshold, slope = findroot(score, (2, 0.5))
    if max(map(fabs, score(threshold, slope))) > mpf(10) ** -40:
        raise SystemExit("The slopes of the log likelihood are not zero.")
    predictors = [slope * x - threshold for x in range(len(y))]
    return {
        "labels": ["no", "yes"],
        "x": list(range(len(y))),
        "answers": YES_OR_NO,
        "threshold": float(threshold),
        "slope": float(slope),
        "logLikelihood": float(mp.fsum(log(logistic(p if yi else -p)) for p, yi in zip(predictors, y, strict=True))),
        "probabilityOfYes": [float(logistic(p)) for p in predictors],
    }


def main():
    assert all(a < b for a, b in pairwise(DISTANCES))
    # The smallest probability is near 4e-30, and two values can agree in their first 30 digits. This leaves 40 or more.
    mp.dps = 100
    result = {
        "versions": {name: version(name) for name in ("mpmath", "numpy", "scipy")},
        "answers": list(answer_cases()),
        "model": list(model_cases()),
        "posterior": posterior(),
        "yesOrNo": yes_or_no(),
    }
    # One line for each case keeps the file short.
    parts = ("answers", "model")
    text = json.dumps(result | {part: f"LINES OF {part}" for part in parts}, indent=2)
    for part in parts:
        lines = ",\n".join(f"    {json.dumps(case)}" for case in result[part])
        text = text.replace(f'"LINES OF {part}"', f"[\n{lines}\n  ]")
    path = Path(__file__).with_name("ordered_logistic.json")
    path.write_text(text + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

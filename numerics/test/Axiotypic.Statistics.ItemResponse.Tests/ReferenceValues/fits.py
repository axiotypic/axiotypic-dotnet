"""Write fits.json. README.md says how to run this.

SciPy fits both models to two sets of answers. It works on the likelihood itself, which it adds up with Gauss-Legendre
nodes. The library uses equal steps and the EM algorithm instead. The errors come from second derivatives, which this
script takes with complex steps. The library uses Louis's formula.
"""

import json
from pathlib import Path

import numpy as np
from scipy.optimize import minimize
from scipy.special import expit

NODES, WEIGHTS = np.polynomial.legendre.leggauss(600)
ABILITY = 12 * NODES
DENSITY = 12 * WEIGHTS * np.exp(-(ABILITY**2) / 2) / np.sqrt(2 * np.pi)

# The table in the plan: how many people gave each pattern of answers to four items.
COUNTS = [138, 19, 16, 7, 52, 15, 28, 16, 141, 28, 47, 29, 149, 58, 127, 130]
PATTERNS = [[k >> (3 - j) & 1 for j in range(4)] for k in range(16)]


def split(values, items, shared):
    """Return the slope and the intercept of each item."""
    if shared:
        return np.full(items, values[-1]), values[:-1]
    return values[::2], values[1::2]


def evaluate(values, answers, counts, shared):
    """Return the log likelihood and its first derivatives. An answer of -1 means that the item was not asked."""
    items = answers.shape[1]
    slopes, intercepts = split(values, items, shared)
    odds = slopes[:, None] * ABILITY + intercepts[:, None]
    chance = 1 / (1 + np.exp(-odds))
    yes, no = (answers == 1).astype(float), (answers == 0).astype(float)
    logs = -(yes @ np.log1p(np.exp(-odds)) + no @ np.log1p(np.exp(odds)))
    joint = np.exp(logs) * DENSITY
    total = joint.sum(axis=1)
    weights = joint / total[:, None]

    # The first derivative of a log likelihood with a hidden ability is the mean over the ability of the one without.
    errors = yes[:, :, None] - (yes + no)[:, :, None] * chance[None, :, :]
    by_intercept = np.einsum("p,pn,pjn->j", counts, weights, errors)
    by_slope = np.einsum("p,pn,pjn,n->j", counts, weights, errors, ABILITY)
    gradient = np.empty(len(values), dtype=np.result_type(values, float))
    if shared:
        gradient[:-1], gradient[-1] = by_intercept, by_slope.sum()
    else:
        gradient[::2], gradient[1::2] = by_slope, by_intercept
    return np.sum(counts * np.log(total)), gradient


def curvature(values, answers, counts, shared):
    """Return the second derivatives. A complex step has no rounding error from a difference."""
    step = 1e-30
    rows = []
    for k in range(len(values)):
        moved = values.astype(complex)
        moved[k] += 1j * step
        rows.append(evaluate(moved, answers, counts, shared)[1].imag / step)
    return np.array(rows)


def fit(answers, counts, shared):
    items = answers.shape[1]
    values = np.zeros(items + 1 if shared else 2 * items)
    values[-1 if shared else slice(0, None, 2)] = 1.0

    def loss(v):
        value, gradient = evaluate(v, answers, counts, shared)
        return -value / counts.sum(), -gradient / counts.sum()

    values = minimize(loss, values, jac=True, method="BFGS", options={"gtol": 1e-6}).x
    for _ in range(4):
        gradient = evaluate(values, answers, counts, shared)[1]
        values = values - np.linalg.solve(curvature(values, answers, counts, shared), gradient)
    value, gradient = evaluate(values, answers, counts, shared)
    assert np.abs(gradient).max() < 1e-9

    covariance = np.linalg.inv(-curvature(values, answers, counts, shared))
    slopes, intercepts = split(values, items, shared)
    result = []
    for j in range(items):
        a, d = (items, j) if shared else (2 * j, 2 * j + 1)
        # The difficulty is -intercept / slope.
        change = np.zeros(len(values))
        change[a], change[d] = intercepts[j] / slopes[j] ** 2, -1 / slopes[j]
        result.append(
            {
                "discrimination": slopes[j],
                "difficulty": -intercepts[j] / slopes[j],
                "discriminationError": np.sqrt(covariance[a, a]),
                "difficultyError": np.sqrt(change @ covariance @ change),
            }
        )
    return {"logLikelihood": value, "items": result}


def simulate():
    """Return the answers of 400 invented people to six items, about a quarter of which were not asked."""
    random = np.random.default_rng(20261230)
    slopes = np.array([0.8, 1.1, 1.4, 1.7, 2.0, 1.2])
    places = np.array([-1.5, -0.8, -0.2, 0.3, 0.9, 1.6])
    ability = random.standard_normal(400)
    answers = (random.random((400, 6)) < expit(slopes * (ability[:, None] - places))).astype(int)
    answers[random.random((400, 6)) < 0.25] = -1
    return answers[(answers >= 0).any(axis=1)]


def main():
    sets = []
    some = simulate()
    for name, answers, counts in [
        ("four items", np.array(PATTERNS), np.array(COUNTS)),
        ("answers missing", some, np.ones(len(some), dtype=int)),
    ]:
        sets.append(
            {
                "name": name,
                # One text for each row. A full stop means that the item was not asked.
                "answers": ["".join("." if y < 0 else str(y) for y in row) for row in answers],
                "people": counts.tolist(),
                "rasch": fit(answers, counts, shared=True),
                "twoParameter": fit(answers, counts, shared=False),
            }
        )
    path = Path(__file__).with_name("fits.json")
    path.write_text(json.dumps({"sets": sets}, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

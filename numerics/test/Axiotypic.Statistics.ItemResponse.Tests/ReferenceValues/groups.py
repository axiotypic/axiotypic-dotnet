"""Write groups.json. README.md says how to run this.

SciPy fits both models to two groups of invented people, whose average abilities differ. The younger group did not get
the hardest items and the older group did not get the easiest ones. The first group has a mean of 0 and a standard
deviation of 1 during the fit. The results are then put on a scale where that holds for everyone together, as in the
library.
"""

import json
from pathlib import Path

import numpy as np
from scipy.optimize import minimize
from scipy.special import expit

NODES, WEIGHTS = np.polynomial.legendre.leggauss(800)
ABILITY = 16 * NODES
STEP = 1e-30


def split(values, items, shared):
    """Return the slope and the intercept of each item, and the mean and standard deviation of the second group."""
    slopes = np.full(items, values[items]) if shared else values[items : 2 * items]
    return slopes, values[:items], values[-2], np.exp(values[-1])


def log_likelihood(values, answers, groups, shared):
    """Return the log likelihood. An answer of -1 means that the item was not asked."""
    slopes, intercepts, mean, deviation = split(values, answers.shape[1], shared)
    odds = slopes[:, None] * ABILITY + intercepts[:, None]
    yes, no = (answers == 1).astype(float), (answers == 0).astype(float)
    logs = -(yes @ np.log1p(np.exp(-odds)) + no @ np.log1p(np.exp(odds)))
    total = 0
    for group, (center, spread) in enumerate([(0, 1), (mean, deviation)]):
        distance = (ABILITY - center) / spread
        density = 16 * WEIGHTS * np.exp(-(distance**2) / 2) / (spread * np.sqrt(2 * np.pi))
        total = total + np.log(np.exp(logs[groups == group]) @ density).sum()
    return total


def gradient(values, *data):
    """Return the first derivatives. A complex step has no rounding error from a difference."""
    result = np.empty(len(values))
    for k in range(len(values)):
        moved = values.astype(complex)
        moved[k] += 1j * STEP
        result[k] = log_likelihood(moved, *data).imag / STEP
    return result


def fit(answers, groups, shared):
    items = answers.shape[1]
    data = (answers, groups, shared)
    values = np.zeros(items + 3 if shared else 2 * items + 2)
    values[items:-2] = 1.0

    def loss(v):
        return -log_likelihood(v, *data) / len(answers), -gradient(v, *data) / len(answers)

    values = minimize(loss, values, jac=True, method="BFGS", options={"gtol": 1e-6}).x

    # Newton steps, with second derivatives from differences of the first ones. Their error only makes the steps a bit
    # less than exact. The end is where the first derivatives are zero.
    for _ in range(4):
        width = 1e-5
        moves = width * np.eye(len(values))
        rows = [(gradient(values + move, *data) - gradient(values - move, *data)) / (2 * width) for move in moves]
        values = values - np.linalg.solve(np.array(rows), gradient(values, *data))
    assert np.abs(gradient(values, *data)).max() < 1e-9

    slopes, intercepts, mean, deviation = split(values, items, shared)
    share = np.mean(groups == 1)
    center = share * mean
    spread = np.sqrt((1 - share) * (1 + center**2) + share * (deviation**2 + (mean - center) ** 2))
    return {
        "logLikelihood": log_likelihood(values, *data),
        "discrimination": (slopes * spread).tolist(),
        "difficulty": ((-intercepts / slopes - center) / spread).tolist(),
        "means": [-center / spread, (mean - center) / spread],
        "deviations": [1 / spread, deviation / spread],
    }


def simulate():
    """Return the answers of 200 younger and 300 older people to eight items, some of which were not asked."""
    random = np.random.default_rng(20261231)
    slopes = np.array([0.8, 1.4, 1.1, 1.7, 1.2, 2.0, 0.9, 1.5])
    places = np.array([-1.8, -1.2, -0.7, -0.2, 0.3, 0.8, 1.2, 1.7])
    groups = np.repeat([0, 1], [200, 300])
    ability = np.where(groups == 0, -0.7, 0.5) + np.where(groups == 0, 0.7, 0.9) * random.standard_normal(500)
    answers = (random.random((500, 8)) < expit(slopes * (ability[:, None] - places))).astype(int)
    answers[random.random((500, 8)) < 0.1] = -1
    answers[np.ix_(groups == 0, [6, 7])] = -1
    answers[np.ix_(groups == 1, [0, 1])] = -1
    return answers, groups


def main():
    answers, groups = simulate()
    assert (answers >= 0).any(axis=1).all()
    result = {
        # One text for each person. A full stop means that the item was not asked.
        "answers": ["".join("." if y < 0 else str(y) for y in row) for row in answers],
        "groups": groups.tolist(),
        "rasch": fit(answers, groups, shared=True),
        "twoParameter": fit(answers, groups, shared=False),
    }
    path = Path(__file__).with_name("groups.json")
    path.write_text(json.dumps(result, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

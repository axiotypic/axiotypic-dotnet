"""Write shape.json. README.md says how to run this.

SciPy fits both models to 1,000 invented people whose abilities follow an exponential curve, together with two numbers
that bend a normal curve. The logarithm of the curve is -z^2 / 2 + tilt * tanh(z) + split * log(cosh(z)), plus a
constant. The results are then put on a scale where the curve has a mean of 0 and a standard deviation of 1, as in the
library.
"""

import json
from pathlib import Path

import numpy as np
from scipy.optimize import minimize
from scipy.special import expit

NODES, WEIGHTS = np.polynomial.legendre.leggauss(240)
ABILITY = 13 * NODES
BENDS = np.array([np.tanh(ABILITY), np.log(np.cosh(ABILITY))])
STEP = 1e-30


def split(values, items, shared):
    """Return the slope and the intercept of each item, and the two numbers of the curve."""
    slopes = np.full(items, values[items]) if shared else values[items : 2 * items]
    return slopes, values[:items], values[-2:]


def get_density(bends):
    """Return the area of the curve that belongs to each node."""
    density = 13 * WEIGHTS * np.exp(-(ABILITY**2) / 2 + bends @ BENDS)
    return density / density.sum()


def get_joint(values, answers, shared):
    """Return the chance of each row of answers together with each node. An answer of -1 is missing."""
    slopes, intercepts, bends = split(values, answers.shape[1], shared)
    odds = slopes[:, None] * ABILITY + intercepts[:, None]
    yes, no = (answers == 1).astype(float), (answers == 0).astype(float)
    logs = -(yes @ np.log1p(np.exp(-odds)) + no @ np.log1p(np.exp(odds)))
    return np.exp(logs) * get_density(bends)


def log_likelihood(values, answers, people, shared):
    return people @ np.log(get_joint(values, answers, shared).sum(axis=1))


def gradient(values, *data):
    """Return the first derivatives. A complex step has no rounding error from a difference."""
    result = np.empty(len(values))
    for k in range(len(values)):
        moved = values.astype(complex)
        moved[k] += 1j * STEP
        result[k] = log_likelihood(moved, *data).imag / STEP
    return result


def fit(answers, shared):
    # People with the same answers count once, with a weight.
    rows, people = np.unique(answers, axis=0, return_counts=True)
    items = answers.shape[1]
    data = (rows.astype(float), people.astype(float), shared)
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

    slopes, intercepts, bends = split(values, items, shared)
    density = get_density(bends)
    center = density @ ABILITY
    spread = np.sqrt(density @ (ABILITY - center) ** 2)
    joint = get_joint(values, answers[:12].astype(float), shared)
    scores = joint @ ABILITY / joint.sum(axis=1)
    errors = np.sqrt((joint * (ABILITY - scores[:, None]) ** 2).sum(axis=1) / joint.sum(axis=1))
    return {
        "logLikelihood": log_likelihood(values, *data),
        "discrimination": (slopes * spread).tolist(),
        "difficulty": ((-intercepts / slopes - center) / spread).tolist(),
        "bends": bends.tolist(),
        # The mean and the standard deviation of the posterior of the first 12 people.
        "scores": ((scores - center) / spread).tolist(),
        "scoreErrors": (errors / spread).tolist(),
    }


def simulate():
    """Return the answers of 1,000 people to 10 items."""
    random = np.random.default_rng(20261230)
    slopes = np.array([1.2, 0.8, 1.6, 1.0, 1.9, 1.4, 1.1, 1.7, 0.9, 1.5])
    places = np.array([-1.5, -1.1, -0.8, -0.5, -0.2, 0.2, 0.5, 0.9, 1.3, 1.8])
    ability = random.exponential(size=1000) - 1
    return (random.random((1000, 10)) < expit(slopes * (ability[:, None] - places))).astype(int)


def main():
    answers = simulate()
    result = {
        "answers": ["".join(str(y) for y in row) for row in answers],
        "rasch": fit(answers, shared=True),
        "twoParameter": fit(answers, shared=False),
    }
    path = Path(__file__).with_name("shape.json")
    path.write_text(json.dumps(result, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

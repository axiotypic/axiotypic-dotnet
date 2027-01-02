"""Write unequal.json. README.md says how to run this. Run groups.py first, because this script reads its file.

SciPy and NumPy test whether an item works in the same way in two groups. One fit gives the item the same values in both
groups, and the other gives it values of its own in each. The second fit has two items in place of one, and each of them
has the answers of one group. Twice the difference between the log likelihoods has a chi-squared distribution.
"""

import json
from pathlib import Path

import numpy as np
from scipy.optimize import minimize
from scipy.special import expit
from scipy.stats import chi2

NODES, WEIGHTS = np.polynomial.legendre.leggauss(240)
ABILITY = 14 * NODES
STEP = 1e-30


class Model:
    """The likelihood of the answers. The first group has a mean of 0 and a standard deviation of 1 during a fit."""

    def __init__(self, answers, groups, shared):
        self.answers, self.groups, self.shared, self.items = answers, groups, shared, answers.shape[1]
        self.size = self.items + (1 if shared else self.items) + 2

    def split(self, values):
        slopes = values[self.items] * np.ones(self.items) if self.shared else values[self.items : 2 * self.items]
        return slopes, values[: self.items], values[-2], np.exp(values[-1])

    def chances(self, values):
        """Return the chance of each person's answers together with each ability."""
        slopes, intercepts, mean, deviation = self.split(values)
        odds = slopes[:, None] * ABILITY + intercepts[:, None]
        logs = -((self.answers == 1).astype(float) @ np.log1p(np.exp(-odds)))
        logs = logs - (self.answers == 0).astype(float) @ np.log1p(np.exp(odds))
        result = np.exp(logs)
        for group, (center, spread) in enumerate([(0, 1), (mean, deviation)]):
            distance = (ABILITY - center) / spread
            density = 14 * WEIGHTS * np.exp(-(distance**2) / 2) / (spread * np.sqrt(2 * np.pi))
            result[self.groups == group] *= density
        return result

    def log_likelihood(self, values):
        return np.log(self.chances(values).sum(axis=1)).sum()

    def gradient(self, values):
        """Return the first derivatives, from the chance of each ability given the answers of each person."""
        slopes, intercepts, mean, deviation = self.split(values)
        weights = self.chances(values)
        weights /= weights.sum(axis=1, keepdims=True)
        chances = expit(slopes[:, None] * ABILITY + intercepts[:, None])
        yes, no = ((self.answers == answer).astype(float).T @ weights for answer in (1, 0))
        left = yes * (1 - chances) - no * chances
        by_slope = left @ ABILITY
        people = weights[self.groups == 1].sum(axis=0)
        distance = (ABILITY - mean) / deviation
        curve = [people @ distance / deviation, people @ (distance**2 - 1)]
        return np.concatenate([left.sum(axis=1), [by_slope.sum()] if self.shared else by_slope, curve])

    def standardize(self, values):
        """Return the discriminations and the difficulties on a scale where everyone together has the normal unit."""
        slopes, intercepts, mean, deviation = self.split(values)
        share = np.mean(self.groups == 1)
        center = share * mean
        spread = np.sqrt((1 - share) * (1 + center**2) + share * (deviation**2 + (mean - center) ** 2))
        return slopes * spread, (-intercepts / slopes - center) / spread

    def maximize(self, values):
        """Find the best values, and the second derivatives there. Newton steps finish the search."""

        def loss(v):
            return -self.log_likelihood(v) / len(self.groups), -self.gradient(v) / len(self.groups)

        values = minimize(loss, values, jac=True, method="BFGS", options={"gtol": 1e-6}).x
        for _ in range(4):
            slope = self.gradient(values)
            width = 1e-5
            rows = [self.gradient(values + move) - self.gradient(values - move) for move in width * np.eye(self.size)]
            information = -np.array(rows) / (2 * width)
            information = (information + information.T) / 2
            values = values + np.linalg.solve(information, slope)
        np.linalg.cholesky(information)  # fails unless the likelihood curves downward in every direction
        assert np.abs(differentiate(self.log_likelihood, values)).max() < 1e-9
        return values, information


def differentiate(function, values):
    """Return the first derivatives. A complex step has no rounding error from a difference."""
    result = []
    for k in range(len(values)):
        moved = values.astype(complex)
        moved[k] += 1j * STEP
        result.append(np.imag(function(moved)) / STEP)
    return np.array(result)


def give_own_values(answers, groups, item):
    """Move the answers of the second group to a new item at the end."""
    result = np.column_stack([answers, np.where(groups == 1, answers[:, item], -1)])
    result[groups == 1, item] = -1
    return result


def add_start(values, items, shared, item):
    """Give the new item the same values as the old one."""
    intercepts = np.append(values[:items], values[item])
    slopes = values[items : items + 1] if shared else np.append(values[items : 2 * items], values[items + item])
    return np.concatenate([intercepts, slopes, values[-2:]])


def compare(free, values, information, first, second, joined, shared):
    """Return the differences between two parts of an item, and the p-value."""

    def differ(which):
        return lambda v: free.standardize(v)[which][second] - free.standardize(v)[which][first]

    def find_error(function):
        slope = differentiate(function, values)
        return float(np.sqrt(slope @ np.linalg.solve(information, slope)))

    answered = (free.answers[:, [first, second]] >= 0).any(axis=1)
    weights = free.chances(values)[answered]
    weights = (weights / weights.sum(axis=1, keepdims=True)).mean(axis=0)
    slopes, intercepts, _, _ = free.split(values)
    chances = expit(slopes[:, None] * ABILITY + intercepts[:, None])
    statistic = 2 * (free.log_likelihood(values) - joined)
    return {
        "difficulty": float(differ(1)(values)),
        "difficultyError": find_error(differ(1)),
        "discrimination": float(differ(0)(values)),
        "discriminationError": find_error(differ(0)),
        "chance": float(weights @ (chances[second] - chances[first])),
        "pValue": float(chi2.sf(statistic, 1 if shared else 2)),
    }


def check(answers, groups, shared, links):
    items = answers.shape[1]
    both = [k for k in range(items) if all((answers[groups == g, k] >= 0).any() for g in (0, 1))]
    joined = Model(answers, groups, shared)
    start = np.zeros(joined.size)
    start[items:-2] = 1
    start, _ = joined.maximize(start)
    results = {}
    if links is None:
        for item in both:
            free = Model(give_own_values(answers, groups, item), groups, shared)
            values, information = free.maximize(add_start(start, items, shared, item))
            results[item] = compare(free, values, information, item, items, joined.log_likelihood(start), shared)
        return results

    # Every item except the links has its own values in each group. Then join one of them.
    tested = [k for k in both if k not in links]

    def split_all(chosen):
        split, values = answers, start
        for item in chosen:
            values = add_start(values, split.shape[1], shared, item)
            split = give_own_values(split, groups, item)
        model = Model(split, groups, shared)
        return model, *model.maximize(values)

    free, values, information = split_all(tested)
    for place, item in enumerate(tested):
        model, best, _ = split_all([k for k in tested if k != item])
        results[item] = compare(free, values, information, item, items + place, model.log_likelihood(best), shared)
    return results


def simulate():
    """Return the answers of 500 and 700 people to six items. The second finds item 2 harder and item 4 flatter."""
    random = np.random.default_rng(20270101)
    groups = np.repeat([0, 1], [500, 700])
    slopes = np.array([1.2, 1.6, 1.0, 1.9, 1.8, 1.3])[None, :] * np.ones((1200, 1))
    places = np.array([-1.4, -0.8, -0.2, 0.3, 0.7, 1.3])[None, :] * np.ones((1200, 1))
    places[groups == 1, 2] += 0.8
    slopes[groups == 1, 4] = 0.7
    ability = np.where(groups == 0, -0.3, 0.3) + np.where(groups == 0, 0.8, 1.1) * random.standard_normal(1200)
    answers = (random.random((1200, 6)) < expit(slopes * (ability[:, None] - places))).astype(int)
    answers[random.random((1200, 6)) < 0.1] = -1
    return answers, groups


def run(task):
    name, answers, groups, links, model = task
    items = [{"item": k, **values} for k, values in check(answers, groups, model == "rasch", links).items()]
    return {"name": name, "model": model, "links": links, "items": items}


def main():
    source = json.loads(Path(__file__).with_name("groups.json").read_text(encoding="utf-8"))
    groups = np.array(source["groups"])
    answers = np.array([[-1 if y == "." else int(y) for y in row] for row in source["answers"]])
    own_answers, own_groups = simulate()
    assert (own_answers >= 0).any(axis=1).all()
    cases = [
        ("groups", answers, groups, None),
        ("groups", answers, groups, [2, 3]),
        ("faulty items", own_answers, own_groups, None),
        ("faulty items", own_answers, own_groups, [0, 1, 3]),
    ]
    tasks = [(*case, model) for case in cases for model in ("rasch", "twoParameter")]
    result = {
        # One text for each person. A full stop means that the item was not asked.
        "answers": ["".join("." if y < 0 else str(y) for y in row) for row in own_answers],
        "groups": own_groups.tolist(),
        "checks": [run(task) for task in tasks],
    }
    path = Path(__file__).with_name("unequal.json")
    path.write_text(json.dumps(result, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

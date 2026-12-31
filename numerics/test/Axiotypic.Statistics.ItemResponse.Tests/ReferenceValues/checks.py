"""Write checks.json. README.md says how to run this, after fits.py, groups.py and shape.py.

This checks the items of the fits in the other files. It works out each number from its definition: the chance of one
answer of a person given all the others, how that chance moves with each value of the item, and the curve that makes the
answers to the item most likely if its log odds also depend on the square of ability. The library uses algebra for the
derivatives, and this script uses complex steps. The library finds the curve with Fisher's scoring steps. This script
lets SciPy find a maximum and then a zero of the derivatives.
"""

import json
from pathlib import Path

import numpy as np
from scipy.optimize import minimize, root
from scipy.special import expit
from scipy.stats import chi2

HERE = Path(__file__).parent
BOUNDS = [-14, -1.5, -0.5, 0.5, 1.5, 14]
STEP = 1e-30

# Integrate between the bounds one range at a time, so that each sum over a range is as exact as the whole.
POINTS, SIZES = np.polynomial.legendre.leggauss(120)
ABILITY = np.concatenate([(a + b) / 2 + (b - a) / 2 * POINTS for a, b in zip(BOUNDS, BOUNDS[1:], strict=False)])
WIDTH = np.concatenate([(b - a) / 2 * SIZES for a, b in zip(BOUNDS, BOUNDS[1:], strict=False)])
FUNCTIONS = np.array([np.ones_like(ABILITY), ABILITY, ABILITY**2])


def normal(mean, deviation):
    density = WIDTH * np.exp(-(((ABILITY - mean) / deviation) ** 2) / 2)
    return density / density.sum()


def bent(tilt, split):
    """Return the bent curve on a scale where it has a mean of 0 and a standard deviation of 1."""
    fine = np.linspace(-20, 20, 400_001)
    log = -(fine**2) / 2 + tilt * np.tanh(fine) + split * np.log(np.cosh(fine))
    share = np.exp(log - log.max())
    share /= share.sum()
    mean = share @ fine
    deviation = np.sqrt(share @ (fine - mean) ** 2)
    z = mean + deviation * ABILITY
    log = -(z**2) / 2 + tilt * np.tanh(z) + split * (np.logaddexp(z, -z) - np.log(2))
    density = WIDTH * np.exp(log - log.max())
    return density / density.sum()


def find_curve(y, others, start):
    """Return the chance of a yes on the best curve.

    `others` has the abilities of each person, given their other answers.
    """

    def differentiate(values):
        odds = values @ FUNCTIONS
        given = np.where(y == 1, others @ expit(odds), others @ expit(-odds))
        moved = [others @ (1 / (1 + np.exp(-odds - 1j * STEP * f))).imag / STEP for f in FUNCTIONS]
        return np.array([np.sum(np.where(y == 1, move, -move) / given) for move in moved])

    def lose(values):
        odds = values @ FUNCTIONS
        return -np.sum(np.log(np.where(y == 1, others @ expit(odds), others @ expit(-odds))))

    near = minimize(lose, start, jac=lambda values: -differentiate(values), method="BFGS").x
    exact = root(differentiate, near, tol=1e-13)
    assert np.abs(differentiate(exact.x)).max() < 1e-7 and np.abs(exact.x - near).max() < 1e-2
    return expit(exact.x @ FUNCTIONS)


def check(answers, density, slopes, places, shared):
    """Return a p-value, a gap and the shares by range for each item. `density` has a row for each person."""
    odds = slopes[:, None] * (ABILITY - places[:, None])
    log_yes, log_no = -np.logaddexp(0, -odds), -np.logaddexp(0, odds)
    logs = (answers == 1).astype(float) @ log_yes + (answers == 0).astype(float) @ log_no

    scores, information, gaps, levels = [], [], [], []
    for item in range(answers.shape[1]):
        asked = answers[:, item] >= 0
        y = answers[asked, item]

        # The chance of a yes given the other answers of each person, and its derivative for each function.
        others = np.exp(logs[asked] - np.where(y[:, None] == 1, log_yes[item], log_no[item])) * density[asked]
        others /= others.sum(axis=1, keepdims=True)
        chance = others @ np.exp(log_yes[item])
        moved = [others @ (1 / (1 + np.exp(-odds[item] - 1j * STEP * f))) for f in FUNCTIONS]
        moves = np.array([value.imag / STEP for value in moved])
        spread = chance * (1 - chance)
        scores.append(moves @ ((y - chance) / spread))
        information.append((moves / spread) @ moves.T)

        # Weigh the abilities of each person again on the best curve.
        model = np.exp(log_yes[item])
        best = find_curve(y, others, np.array([-slopes[item] * places[item], slopes[item], 0.0]))
        weights = others * np.where(y[:, None] == 1, best, 1 - best)
        weights /= weights.sum(axis=1, keepdims=True)
        people, yes = weights.sum(axis=0), y @ weights
        expected = people * model
        gaps.append(np.sqrt(people @ (best - model) ** 2 / len(y)))
        parts = [part.reshape(5, -1).sum(axis=1) for part in (people, yes, expected)]
        levels.append(np.array([parts[0], parts[1] / parts[0], parts[2] / parts[0]]).T.tolist())

    p_values = []
    if shared:
        # One matrix for all the items, with an intercept each and the shared slope. Then two extra values for one item.
        items = len(scores)
        whole = np.zeros((items + 1, items + 1))
        for i, part in enumerate(information):
            whole[i, i] = part[0, 0]
            whole[i, items] = whole[items, i] = part[0, 1]
            whole[items, items] += part[1, 1]
        for i, part in enumerate(information):
            cross = np.zeros((2, items + 1))
            cross[:, i], cross[:, items] = part[1:, 0], part[1:, 1]
            variance = part[1:, 1:] - cross @ np.linalg.solve(whole, cross.T)
            p_values.append(chi2.sf(scores[i][1:] @ np.linalg.solve(variance, scores[i][1:]), 2))
    else:
        for score, part in zip(scores, information, strict=True):
            variance = part[2, 2] - part[2, :2] @ np.linalg.solve(part[:2, :2], part[:2, 2])
            p_values.append(chi2.sf(score[2] ** 2 / variance, 1))
    return {"pValues": [float(p) for p in p_values], "gaps": [float(gap) for gap in gaps], "levels": levels}


def read(texts):
    return np.array([[-1 if letter == "." else int(letter) for letter in text] for text in texts])


def load(name):
    return json.loads((HERE / name).read_text(encoding="utf-8"))


def main():
    cases = []

    def add(name, model, answers, density, values):
        slopes, places = np.array(values["discrimination"]), np.array(values["difficulty"])
        result = check(answers, density, slopes, places, model == "rasch")
        cases.append({"name": name, "model": model, **result})

    for model in ("rasch", "twoParameter"):
        for part in load("fits.json")["sets"]:
            answers = np.repeat(read(part["answers"]), part["people"], axis=0)
            items = part[model]["items"]
            values = {key: [item[key] for item in items] for key in ("discrimination", "difficulty")}
            add(part["name"], model, answers, np.tile(normal(0, 1), (len(answers), 1)), values)

        groups = load("groups.json")
        curves = zip(groups[model]["means"], groups[model]["deviations"], strict=True)
        density = np.array([normal(*curve) for curve in curves])[groups["groups"]]
        add("groups", model, read(groups["answers"]), density, groups[model])

        shape = load("shape.json")
        answers = read(shape["answers"])
        add("shape", model, answers, np.tile(bent(*shape[model]["bends"]), (len(answers), 1)), shape[model])

    path = HERE / "checks.json"
    path.write_text(json.dumps({"cases": cases}, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

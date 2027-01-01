"""Write checks.json. README.md says how to run this, after fits.py, groups.py and shape.py.

This checks the items of the fits in the other files. It works out each number from its definition: the chance of one
answer of a person given all the others, how that chance moves with each value of the item, and the curve that makes the
answers to the item most likely if its log odds also depend on the square of ability. The library uses algebra for the
derivatives, and this script uses complex steps. The library finds the curve with Fisher's scoring steps. This script
lets SciPy find a maximum and then a zero of the derivatives.

The other values of the fit take up part of the evidence against an item. For people with at most MOST answers, this
script lists every pattern of answers and squares the derivatives of its chance for all the values at once.
"""

import json
from itertools import product
from pathlib import Path

import numpy as np
from scipy.optimize import minimize, root
from scipy.special import expit
from scipy.stats import chi2
from shape import fit

HERE = Path(__file__).parent
BOUNDS = [-14, -1.5, -0.5, 0.5, 1.5, 14]
STEP = 1e-30
MOST = 12

# Integrate between the bounds one range at a time, so that each sum over a range is as exact as the whole.
POINTS, SIZES = np.polynomial.legendre.leggauss(120)
ABILITY = np.concatenate([(a + b) / 2 + (b - a) / 2 * POINTS for a, b in zip(BOUNDS, BOUNDS[1:], strict=False)])
WIDTH = np.concatenate([(b - a) / 2 * SIZES for a, b in zip(BOUNDS, BOUNDS[1:], strict=False)])
FUNCTIONS = np.array([np.ones_like(ABILITY), ABILITY, ABILITY**2])


def normal(mean, deviation):
    """Return the curve, and how its logarithm changes with the mean and with the logarithm of the deviation."""
    z = (ABILITY - mean) / deviation
    return finish(-(z**2) / 2, np.array([z / deviation, z**2]))


def finish(log, moves):
    density = WIDTH * np.exp(log - log.max())
    density /= density.sum()
    return density, moves - (moves @ density)[:, None]


def bent(tilt, split):
    """Return the bent curve on a scale where it has a mean of 0 and a standard deviation of 1."""
    fine = np.linspace(-20, 20, 400_001)
    log = -(fine**2) / 2 + tilt * np.tanh(fine) + split * np.log(np.cosh(fine))
    share = np.exp(log - log.max())
    share /= share.sum()
    mean = share @ fine
    deviation = np.sqrt(share @ (fine - mean) ** 2)
    z = mean + deviation * ABILITY
    moves = np.array([np.tanh(z), np.logaddexp(z, -z) - np.log(2)])
    return finish(-(z**2) / 2 + np.array([tilt, split]) @ moves, moves)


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


def move_patterns(asked, density, moves, odds):
    """Return the products of the derivatives of the chance of a pattern, on average over all patterns.

    There are three values for each item in `asked`, and one for each row of `moves`.
    """
    patterns = np.array(list(product([0, 1], repeat=len(asked))))
    signs = 2 * patterns - 1
    parts = np.array([expit(signs[:, [i]] * odds[item]) for i, item in enumerate(asked)])
    joint = density * parts.prod(axis=0)
    chance = joint.sum(axis=1)
    derivatives = []
    for i, item in enumerate(asked):
        for function in FUNCTIONS:
            moved = 1 / (1 + np.exp(-signs[:, [i]] * (odds[item] + 1j * STEP * function)))
            derivatives.append((joint / parts[i] * moved).sum(axis=1).imag / STEP)
    derivatives = np.array(derivatives + [joint @ move for move in moves])
    return (derivatives / chance) @ derivatives.T


def find_shares(answers, curves, curve_of, odds, long, shared):
    """Return what the other values of the fit leave of the variances of each item, on a scale where it was 1.

    `curves` has a density and the moves of its free values, `curve_of` the curve of each person, and `long` the
    information about each item on its own from people with more than MOST answers.
    """
    items = len(odds)
    first_move = 3 * items + np.cumsum([0] + [len(moves) for _, moves in curves])
    total = np.zeros((first_move[-1], first_move[-1]))
    for i, part in enumerate(long):
        total[3 * i : 3 * i + 3, 3 * i : 3 * i + 3] += part
    sets, counts = np.unique(np.column_stack([curve_of, answers >= 0]).astype(int), axis=0, return_counts=True)
    for (curve, *was_asked), people in zip(sets, counts, strict=True):
        density, moves = curves[curve]
        asked = np.flatnonzero(was_asked)
        rows = np.arange(first_move[curve], first_move[curve + 1])
        if len(asked) <= MOST:
            rows = np.concatenate([(3 * asked[:, None] + np.arange(3)).ravel(), rows])
            total[np.ix_(rows, rows)] += people * move_patterns(asked, density, moves, odds)
        elif len(moves) > 0:
            same = (curve_of == curve) & ((answers >= 0) == np.array(was_asked, dtype=bool)).all(axis=1)
            signs = (2 * answers[same][:, asked] - 1)[:, :, None]
            joint = density * expit(signs * odds[asked]).prod(axis=1)
            means = moves @ (joint / joint.sum(axis=1, keepdims=True)).T
            total[np.ix_(rows, rows)] += means @ means.T

    # The values of the fit as a mix of all the values: an intercept each, a slope each or one for all, and the curves.
    unit = np.eye(len(total))
    slopes = [unit[1 : 3 * items : 3].sum(axis=0)] if shared else list(unit[1 : 3 * items : 3])
    fitted = np.array([*unit[0 : 3 * items : 3], *slopes, *unit[3 * items :]])
    shares = []
    for i in range(items):
        added = unit[3 * i + 1 : 3 * i + 3] if shared else unit[3 * i + 2 : 3 * i + 3]
        cross = added @ total @ fitted.T
        after = added @ total @ added.T - cross @ np.linalg.solve(fitted @ total @ fitted.T, cross.T)
        own = [total[3 * k : 3 * k + 3, 3 * k : 3 * k + 3] for k in range(items)]
        inverse = np.linalg.inv(np.linalg.cholesky(leave_others_out(own, i, shared)))
        shares.append(inverse @ after @ inverse.T)
    return shares


def leave_others_out(information, i, shared):
    """Return the variances for the added values of item `i`, if each item says nothing about the values of another."""
    part = information[i]
    if not shared:
        return part[2:, 2:] - part[2:, :2] @ np.linalg.solve(part[:2, :2], part[:2, 2:])

    # One matrix for all the items, with an intercept each and the shared slope. Then two extra values for one item.
    items = len(information)
    whole = np.zeros((items + 1, items + 1))
    for k, other in enumerate(information):
        whole[k, k] = other[0, 0]
        whole[k, items] = whole[items, k] = other[0, 1]
        whole[items, items] += other[1, 1]
    cross = np.zeros((2, items + 1))
    cross[:, i], cross[:, items] = part[1:, 0], part[1:, 1]
    return part[1:, 1:] - cross @ np.linalg.solve(whole, cross.T)


def check(answers, curves, curve_of, slopes, places, shared):
    """Return a p-value, a gap and the shares by range for each item.

    `curves` has a density and the moves of its free values, and `curve_of` has the curve of each person.
    """
    density = np.array([curve for curve, _ in curves])[curve_of]
    odds = slopes[:, None] * (ABILITY - places[:, None])
    log_yes, log_no = -np.logaddexp(0, -odds), -np.logaddexp(0, odds)
    logs = (answers == 1).astype(float) @ log_yes + (answers == 0).astype(float) @ log_no

    scores, information, long, gaps, levels = [], [], [], [], []
    is_long = (answers >= 0).sum(axis=1) > MOST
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
        long.append((moves / spread * is_long[asked]) @ moves.T)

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
    shares = find_shares(answers, curves, curve_of, odds, long, shared) if not is_long.all() else None
    for i, score in enumerate(scores):
        side = np.linalg.cholesky(leave_others_out(information, i, shared))
        variance = side @ (shares[i] if shares else np.eye(len(side))) @ side.T
        added = score[1:] if shared else score[2:]
        p_values.append(chi2.sf(added @ np.linalg.solve(variance, added), len(added)))
    return {"pValues": [float(p) for p in p_values], "gaps": [float(gap) for gap in gaps], "levels": levels}


def read(texts):
    return np.array([[-1 if letter == "." else int(letter) for letter in text] for text in texts])


def load(name):
    return json.loads((HERE / name).read_text(encoding="utf-8"))


def main():
    cases = []

    def add(name, model, answers, curves, curve_of, values):
        slopes, places = np.array(values["discrimination"]), np.array(values["difficulty"])
        result = check(answers, curves, curve_of, slopes, places, model == "rasch")
        cases.append({"name": name, "model": model, **result})

    for model in ("rasch", "twoParameter"):
        for part in load("fits.json")["sets"]:
            answers = np.repeat(read(part["answers"]), part["people"], axis=0)
            items = part[model]["items"]
            values = {key: [item[key] for item in items] for key in ("discrimination", "difficulty")}
            add(part["name"], model, answers, [fix(normal(0, 1))], np.zeros(len(answers), int), values)

        # The fit keeps the curve of the first group.
        groups = load("groups.json")
        curves = [normal(*curve) for curve in zip(groups[model]["means"], groups[model]["deviations"], strict=True)]
        curves[0] = fix(curves[0])
        add("groups", model, read(groups["answers"]), curves, np.array(groups["groups"]), groups[model])

        shape = load("shape.json")
        answers = read(shape["answers"])
        add("shape", model, answers, [bent(*shape[model]["bends"])], np.zeros(len(answers), int), shape[model])

        # Every second person did not answer three of the ten items, so some have few answers and some have many.
        answers[1::2, [1, 4, 7]] = -1
        values = fit(answers, shared=model == "rasch")
        add("two lengths", model, answers, [bent(*values["bends"])], np.zeros(len(answers), int), values)

    path = HERE / "checks.json"
    path.write_text(json.dumps({"cases": cases}, indent=1) + "\n", encoding="utf-8")


def fix(curve):
    """Return a curve with no free values."""
    return curve[0], np.empty((0, len(ABILITY)))


if __name__ == "__main__":
    main()

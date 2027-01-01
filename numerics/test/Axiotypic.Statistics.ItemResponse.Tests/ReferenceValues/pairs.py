"""Write pairs.json. README.md says how to run this, after fits.py, groups.py and shape.py.

This checks the pairs of items of the same fits as checks.py. For each person it takes the chances of the four
combinations of answers to two items, given all the other answers. The log odds ratio of the two answers can be `s` at
every ability, and the chance of each answer on its own does not depend on `s`. Complex steps then show how the four
chances move with `s` and with the values of the two items. The library uses algebra instead.

The other values of the fit take up part of the evidence about a pair. For people with at most MOST answers, this script
lists every pattern of answers and squares the derivatives of its chance for all the values at once.

If the values of the two items take up much of the evidence, the size comes from the best curves of the two items with a
constant odds ratio. SciPy finds them here from the gradient alone.
"""

import json
from itertools import combinations, product
from pathlib import Path

import numpy as np
from checks import ABILITY, MOST, STEP, bent, fix, load, normal, read
from scipy.optimize import minimize, root
from scipy.special import expit
from scipy.stats import chi2
from shape import fit

HERE = Path(__file__).parent
FEWEST = 2
LEAST_LEFT = 0.75
LEAST_LEFT_BY_OTHERS = 0.85
TWO = np.array([np.ones_like(ABILITY), ABILITY])


def join(first, second, s):
    """Return the chances of no and no, no and yes, yes and no, and yes and yes, from two log odds and a log odds ratio.

    The formula of a constant odds ratio is 0 / 0 at `s` = 0, so use a series in `s`. Only terms up to the first matter.
    """
    a, b = 1 / (1 + np.exp(-first)), 1 / (1 + np.exp(-second))
    # From p11 (1 - a - b + p11) = e^s (a - p11) (b - p11), the derivative at 0 is a (1 - a) b (1 - b).
    both = a * b + s * a * (1 - a) * b * (1 - b)
    return np.array([1 - a - b + both, b - both, a - both, both])


def join_exactly(a, b, s):
    """Return the chance of two yes answers from the chance of each and a log odds ratio, which may not be 0."""
    excess = np.expm1(s)
    middle = 1 + (a + b) * excess
    return (middle - np.sqrt(middle**2 - 4 * (1 + excess) * excess * a * b)) / (2 * excess)


def check_odds_ratio():
    """Compare the series in join with the exact chance."""
    a, b, s = 0.3, 0.8, 1e-5
    assert abs((join_exactly(a, b, s) - a * b) / s - a * (1 - a) * b * (1 - b)) < 1e-5


def search(start, weights, combinations_given, own_weights, own_given, shared):
    """Return the correlation of two answers at equal ability on the best two curves with a constant odds ratio.

    `weights` holds the abilities of each person who answered both items, without those two answers. `own_weights` holds
    them for the people who answered only the first or only the second.
    """
    moving = [0, 1, 3] if shared else [0, 1, 2, 3, 4]

    def get_cells(values):
        a, b = [1 / (1 + np.exp(-values[i] - values[i + 1] * ABILITY)) for i in (1, 3)]
        both = join_exactly(a, b, values[0])
        return a, b, np.array([1 - a - b + both, b - both, a - both, both])

    def spread_out(moved):
        values = np.array(start, dtype=complex)
        values[moving] = moved
        return values

    def lose(moved):
        a, b, cells = get_cells(spread_out(moved))
        total = np.log(np.sum(weights * cells[combinations_given], axis=1)).sum()
        for chance, own, given in zip((a, b), own_weights, own_given, strict=True):
            total += np.log(np.sum(own * np.where(given[:, None] == 1, chance, 1 - chance), axis=1)).sum()
        return -total

    def slope_down(moved):
        return np.array([lose(moved + 1j * STEP * unit).imag / STEP for unit in np.eye(len(moving))])

    # The exact chance is 0 / 0 at a log odds ratio of 0, so start a little away from it.
    first = np.array(start)[moving]
    first[0] = 0.1
    near = minimize(lambda moved: lose(moved).real, first, jac=slope_down, method="BFGS", options={"gtol": 1e-4})
    best = root(slope_down, near.x, tol=1e-12).x
    assert np.abs(slope_down(best)).max() < 1e-6
    a, b, cells = get_cells(spread_out(best).real)
    people = weights.sum(axis=0)
    return people @ (cells[3] - a * b) / np.sqrt((people @ (a * (1 - a))) * (people @ (b * (1 - b))))


def move_pair(odds, first, second):
    """Return the four chances at each ability, and how they move with `s` and the two values of each item."""
    still = join(odds[first], odds[second], 0).real
    small = 1j * STEP
    moves = [join(odds[first], odds[second], small)]
    moves += [join(odds[first] + small * f, odds[second], 0) for f in TWO]
    moves += [join(odds[first], odds[second] + small * f, 0) for f in TWO]
    return still, np.array([move.imag / STEP for move in moves])


def move_own(odds):
    """Return the two chances of an answer at each ability, and how they move with the two values of the item."""
    yes = [1 / (1 + np.exp(-odds - 1j * STEP * f)) for f in TWO]
    return np.array([expit(-odds), expit(odds)]), np.array([[-y.imag / STEP, y.imag / STEP] for y in yes])


def list_patterns(sets, items, odds, shared):
    """Return the information about all values of the fit and about each pair, from the people with few answers.

    A row for the likeness of each pair comes after the rows of the fit, in the order of combinations.
    """
    pairs = {pair: i for i, pair in enumerate(combinations(range(items), 2))}
    slope = (lambda _: items) if shared else (lambda item: items + item)
    curve_row = items + 1 if shared else 2 * items
    size = curve_row + 2 * max(curve + 1 for curve, *_ in sets)
    total = np.zeros((size + len(pairs), size + len(pairs)))
    for curve, asked, people, density, moves in sets:
        patterns = np.array(list(product([0, 1], repeat=len(asked))))
        parts = np.array([expit((2 * patterns[:, [i]] - 1) * odds[item]) for i, item in enumerate(asked)])
        joint = density * parts.prod(axis=0)
        chance = joint.sum(axis=1)
        derivatives = np.zeros((size + len(pairs), len(patterns)))
        for i, item in enumerate(asked):
            own = move_own(odds[item])[1][:, patterns[:, i]]
            derivatives[item] = (joint / parts[i] * own[0]).sum(axis=1)
            derivatives[slope(item)] += (joint / parts[i] * own[1]).sum(axis=1)
        for i, move in enumerate(moves):
            derivatives[curve_row + 2 * curve + i] = joint @ move
        for (i, first), (j, second) in combinations(enumerate(asked), 2):
            move = move_pair(odds, first, second)[1][0][2 * patterns[:, i] + patterns[:, j]]
            derivatives[size + pairs[first, second]] = (joint / parts[i] / parts[j] * move).sum(axis=1)
        total += people * (derivatives / chance) @ derivatives.T
    return total, size, slope, curve_row


def take_out(information, rows, target):
    """Return what is left of the variance of `target` once `rows` have explained their part."""
    rows = [row for row in rows if information[row, row] > 0]
    cross = information[target, rows]
    return information[target, target] - cross @ np.linalg.solve(information[np.ix_(rows, rows)], cross)


def check_pairs(answers, curves, curve_of, slopes, places, shared):
    """Return a p-value, a size and the number of people for each pair. None stands for no value."""
    items = answers.shape[1]
    density = np.array([curve for curve, _ in curves])[curve_of]
    odds = slopes[:, None] * (ABILITY - places[:, None])
    log_yes, log_no = -np.logaddexp(0, -odds), -np.logaddexp(0, odds)
    asked = answers >= 0
    each = np.where((answers == 1)[:, :, None], log_yes, log_no) * asked[:, :, None]
    logs = each.sum(axis=1)
    is_long = asked.sum(axis=1) > MOST

    def weigh(people, left_out):
        weights = density[people] * np.exp(logs[people] - each[np.ix_(people, left_out)].sum(axis=1))
        return weights / weights.sum(axis=1, keepdims=True)

    own = np.zeros((len(answers), items, 2, 2))
    for item in range(items):
        people = np.flatnonzero(asked[:, item])
        chances, moves = move_own(odds[item])
        weights = weigh(people, [item])
        given, moved = weights @ chances.T, np.einsum("pk,fck->pfc", weights, moves)
        own[people, item] = np.einsum("pfc,pgc,pc->pfg", moved, moved, 1 / given)

    joint = None
    if not is_long.all():
        sets = []
        kinds, counts = np.unique(np.column_stack([curve_of, asked])[~is_long], axis=0, return_counts=True)
        for (curve, *was_asked), people in zip(kinds, counts, strict=True):
            sets.append((curve, np.flatnonzero(was_asked), people, *curves[curve]))
        joint, size, slope, curve_row = list_patterns(sets, items, odds, shared)
        for item in range(items):
            rows = [item, slope(item)]
            joint[np.ix_(rows, rows)] += own[is_long, item].sum(axis=0)
        for person in np.flatnonzero(is_long):
            moves = curves[curve_of[person]][1]
            if len(moves) > 0:
                means = moves @ weigh([person], [])[0]
                rows = curve_row + 2 * curve_of[person] + np.arange(2)
                joint[np.ix_(rows, rows)] += np.outer(means, means)

    results = []
    for number, (first, second) in enumerate(combinations(range(items), 2)):
        people = np.flatnonzero(asked[:, first] & asked[:, second])
        weights = weigh(people, [first, second])
        chances, moves = move_pair(odds, first, second)
        given, moved = weights @ chances.T, np.einsum("pk,fck->pfc", weights, moves)
        combination = 2 * answers[people, first] + answers[people, second]
        row = np.arange(len(people))
        score = np.sum(moved[row, 0, combination] / given[row, combination])
        information = np.einsum("pfc,pgc,pc->fg", moved, moved, 1 / given)
        long = is_long[people]
        long_part = np.einsum("pfc,pgc,pc->fg", moved[long], moved[long], 1 / given[long])
        everything = information[0, 0]
        only_first, only_second = asked[:, first] & ~asked[:, second], asked[:, second] & ~asked[:, first]
        information[1:3, 1:3] += own[only_first, first].sum(axis=0)
        information[3:5, 3:5] += own[only_second, second].sum(axis=0)
        variance = take_out(information, [1, 3] if shared else [1, 2, 3, 4], 0)
        share = 1
        if joint is not None and len(people) > 0:
            row_of_pair = size + number
            rows = [first, slope(first), second, slope(second)]
            joint[row_of_pair, row_of_pair] += long_part[0, 0]
            for i, value in enumerate(rows):
                joint[row_of_pair, value] += long_part[0, 1 + i]
                joint[value, row_of_pair] += long_part[0, 1 + i]
            two = [first, second] if shared else rows
            share = take_out(joint, range(size), row_of_pair) / take_out(joint, two, row_of_pair)

        # If the chance of two yes answers is d above the model, the four chances differ by d, -d, -d and d. Solve for
        # the d of each person: the average of sign / chance over the four is then d times the sum of 1 / chance.
        left = np.array([1, -1, -1, 1])[combination] / given[row, combination] / (1 / given).sum(axis=1)
        spread = [np.sum(weights @ (expit(odds[item]) * expit(-odds[item]))) for item in (first, second)]
        is_constant = any(len(np.unique(answers[people, item])) < 2 for item in (first, second))
        is_tested = given.sum(axis=0).min() >= FEWEST and not is_constant
        correlation = None
        if is_tested and share * variance >= LEAST_LEFT * everything:
            correlation = float(left.sum() / np.sqrt(spread[0] * spread[1]))
        elif is_tested and share >= LEAST_LEFT_BY_OTHERS:
            start = [0]
            for item in (first, second):
                start += [-slopes[item] * places[item], slopes[item]]
            alone = [(np.flatnonzero(who), item) for who, item in ((only_first, first), (only_second, second))]
            correlation = float(
                search(
                    start,
                    weights,
                    combination,
                    [weigh(who, [item]) for who, item in alone],
                    [answers[who, item] for who, item in alone],
                    shared,
                )
            )
        results.append(
            {
                "people": len(people),
                "pValue": float(chi2.sf(score**2 / (share * variance), 1)) if is_tested else None,
                "size": correlation,
            }
        )
    return results


def main():
    check_odds_ratio()
    cases = []

    def add(name, model, answers, curves, curve_of, values):
        slopes, places = np.array(values["discrimination"]), np.array(values["difficulty"])
        pairs = check_pairs(answers, curves, curve_of, slopes, places, model == "rasch")
        cases.append({"name": name, "model": model, "pairs": pairs})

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

    path = HERE / "pairs.json"
    path.write_text(json.dumps({"cases": cases}, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

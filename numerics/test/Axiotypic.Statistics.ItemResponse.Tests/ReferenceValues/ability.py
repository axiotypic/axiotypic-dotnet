"""Write ability.json. README.md says how to run this, after fits.py, groups.py and shape.py.

This checks the normal curves of ability of the fits in the other files. It multiplies the density of each curve by
exp(a * tanh(z) + b * log(cosh(z))), where z is the distance from the mean in standard deviations, and works out how the
likelihood changes with a and b at 0. The values of the fit take up part of that evidence. This script lists every
pattern of answers and squares the derivatives of its chance for all the values at once. The library draws answers
instead, so its variances are not exact.

For the answers from shape.py it also gives the largest distance between the normal curve and the bent one that SciPy
found, and the shares of five ranges of ability under both. For two groups of very different sizes it gives only the
variances.
"""

import json
from pathlib import Path

import numpy as np
from checks import ABILITY, BOUNDS, fix, load, move_patterns, normal, read
from scipy.optimize import minimize_scalar
from scipy.special import expit
from scipy.stats import chi2, norm

HERE = Path(__file__).parent


def bend(mean, deviation, density):
    """Return how the logarithm of a curve changes with the two numbers that bend it."""
    z = (ABILITY - mean) / deviation
    moves = np.array([np.tanh(z), np.log(np.cosh(z))])
    return moves - (moves @ density)[:, None]


def find_variances(sets, curves, bends, slopes, places, shared):
    """Return the variances of the two derivatives of each curve, after the values of the fit take up their part.

    Each set has a curve, the items that its people answered and the number of people.
    """
    items = len(slopes)
    odds = slopes[:, None] * (ABILITY - places[:, None])
    free = 3 * items + np.cumsum([0] + [len(moves) for _, moves in curves])
    size = free[-1] + 2 * len(curves)
    total = np.zeros((size, size))
    for curve, asked, people in sets:
        density, moves = curves[curve]
        extra = free[-1] + 2 * curve + np.arange(2)
        rows = np.concatenate(
            [(3 * asked[:, None] + np.arange(3)).ravel(), np.arange(free[curve], free[curve + 1]), extra]
        )
        total[np.ix_(rows, rows)] += people * move_patterns(asked, density, np.vstack([moves, bends[curve]]), odds)

    unit = np.eye(size)
    own = 3 * items
    slopes_moved = [unit[1:own:3].sum(axis=0)] if shared else list(unit[1:own:3])
    fitted = np.array([*unit[0:own:3], *slopes_moved, *unit[own : free[-1]]])
    variances = []
    for curve in range(len(curves)):
        place = free[-1] + 2 * curve
        added = unit[place : place + 2]
        cross = added @ total @ fitted.T
        variances.append(added @ total @ added.T - cross @ np.linalg.solve(fitted @ total @ fitted.T, cross.T))
    return variances


def check(answers, curves, bends, curve_of, slopes, places, shared):
    """Return the derivatives for the two numbers of each curve, their variances and a p-value."""
    odds = slopes[:, None] * (ABILITY - places[:, None])
    scores = np.zeros((len(curves), 2))
    groups, counts = np.unique(np.column_stack([curve_of, answers >= 0]).astype(int), axis=0, return_counts=True)
    sets = []
    for (curve, *was_asked), people in zip(groups, counts, strict=True):
        asked = np.flatnonzero(was_asked)
        sets.append((curve, asked, people))
        same = (curve_of == curve) & ((answers >= 0) == np.array(was_asked, dtype=bool)).all(axis=1)
        signs = (2 * answers[same][:, asked] - 1)[:, :, None]
        joint = curves[curve][0] * expit(signs * odds[asked]).prod(axis=1)
        scores[curve] += ((joint / joint.sum(axis=1, keepdims=True)) @ bends[curve].T).sum(axis=0)

    variances = find_variances(sets, curves, bends, slopes, places, shared)
    return [
        {
            "people": int((curve_of == curve).sum()),
            "derivatives": scores[curve].tolist(),
            "variances": [variance[0, 0], variance[0, 1], variance[1, 1]],
            "pValue": float(chi2.sf(scores[curve] @ np.linalg.solve(variance, scores[curve]), 2)),
        }
        for curve, variance in enumerate(variances)
    ]


def compare_sizes(shared):
    """Return the variances for a small group beside a large one, where no value comes from answers."""
    slopes, places = np.full(6, 1.3), np.linspace(-2, 2, 6)
    groups = [{"people": 100_000, "mean": 0, "deviation": 1}, {"people": 40, "mean": 0.3, "deviation": 0.8}]
    curves = [normal(group["mean"], group["deviation"]) for group in groups]
    bends = [
        bend(group["mean"], group["deviation"], density) for group, (density, _) in zip(groups, curves, strict=True)
    ]
    curves[0] = fix(curves[0])
    sets = [(curve, np.arange(6), group["people"]) for curve, group in enumerate(groups)]
    variances = find_variances(sets, curves, bends, slopes, places, shared)
    return {
        "discrimination": slopes.tolist(),
        "difficulty": places.tolist(),
        "groups": [
            {**group, "variances": [variance[0, 0], variance[0, 1], variance[1, 1]]}
            for group, variance in zip(groups, variances, strict=True)
        ],
    }


def measure(tilt, split):
    """Return the largest distance from a normal curve, and the shares of the ranges under the bent curve."""
    fine, step = np.linspace(-25, 25, 2_000_001, retstep=True)
    log = -(fine**2) / 2 + tilt * np.tanh(fine) + split * np.log(np.cosh(fine))
    density = np.exp(log - log.max())
    density /= density.sum()
    mean = density @ fine
    deviation = np.sqrt(density @ (fine - mean) ** 2)

    # The area below the middle of each step, so that a point between two of them is close to the truth.
    below = np.cumsum(density) - density / 2
    z = (fine - mean) / deviation

    def share(ability):
        return np.interp(ability, z, below)

    near = z[np.abs(below - norm.cdf(z)).argmax()]
    best = minimize_scalar(
        lambda ability: -abs(share(ability) - norm.cdf(ability)),
        bounds=(near - 10 * step, near + 10 * step),
        method="bounded",
    )
    shares = np.diff([0, *share(np.array(BOUNDS[1:-1])), 1])
    return {"gap": -best.fun, "shares": shares.tolist()}


def main():
    cases, shapes, sizes = [], [], []

    def add(name, model, answers, curves, curve_of, values):
        slopes, places = np.array(values["discrimination"]), np.array(values["difficulty"])
        fitted = [normal(*curve) for curve in curves]
        bends = [bend(*curve, density) for curve, (density, _) in zip(curves, fitted, strict=True)]

        # The fit keeps the curve of the first group.
        fitted[0] = fix(fitted[0])
        checks = check(answers, fitted, bends, curve_of, slopes, places, model == "rasch")
        cases.append({"name": name, "model": model, "checks": checks})

    for model in ("rasch", "twoParameter"):
        for part in load("fits.json")["sets"]:
            answers = np.repeat(read(part["answers"]), part["people"], axis=0)
            items = part[model]["items"]
            values = {key: [item[key] for item in items] for key in ("discrimination", "difficulty")}
            add(part["name"], model, answers, [(0, 1)], np.zeros(len(answers), int), values)

        groups = load("groups.json")
        curves = list(zip(groups[model]["means"], groups[model]["deviations"], strict=True))
        add("groups", model, read(groups["answers"]), curves, np.array(groups["groups"]), groups[model])
        shapes.append({"model": model, **measure(*load("shape.json")[model]["bends"])})
        sizes.append({"model": model, **compare_sizes(model == "rasch")})

    path = HERE / "ability.json"
    path.write_text(json.dumps({"cases": cases, "shapes": shapes, "sizes": sizes}, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

"""Write people.json. README.md says how to run this.

This checks the answers of a few people to items with known values. At each ability it moves the log odds of every
answer along the log odds themselves, without the part that a change of ability can copy. The statistic is the
derivative of the log likelihood for that move. The script lists every pattern of answers, so it knows the exact chance
of a statistic this small. It also works out the approximation that the library uses for more than 16 different items,
with the best move from a root finder, and the size. Then it averages over the abilities that the answers and the prior
allow.
"""

import json
from functools import partial
from pathlib import Path

import numpy as np
from scipy.optimize import brentq, minimize_scalar
from scipy.special import expit, log_expit
from scipy.stats import norm

HERE = Path(__file__).parent

DIFFICULTY = np.array(
    [-2.3, -1.9, -1.6, -1.1, -0.9, -0.5, -0.35, -0.1, 0.15, 0.4]
    + [0.75, 0.8, 1.3, 1.55, 2.05, 2.4, -1.35, -0.7, 0.55, 1.8]
)
DISCRIMINATION = {
    "rasch": np.full(20, 1.3),
    "twoParameter": np.array(
        [1.1, 0.7, 1.9, 1.4, 0.9, 2.2, 1.2, 1.6, 0.8, 1.7, 1.3, 2.0, 1.0, 1.5, 1.8, 1.25, 1.35, 1.05, 1.45, 0.95]
    ),
}
PRIORS = {"normal": [(1, 0, 1)], "mixture": [(0.4, -0.9, 0.6), (0.6, 0.7, 0.8)]}

# A dot means that the person was not asked.
PEOPLE = {
    "usual": "11111011101000001100",
    "mixed": "11010110101100100101",
    "reversed": "00100101011011110011",
    "able": "11110111111111111111",
    "all yes": "11111111111111111111",
    "all no": "00000000000000000000",
    "fourteen items": "01101..0110.1011..0.",
    "ten items": "11.0.1.01.11.1.0....",
    "two items": "...0.......1........",
}


def split(answers, slopes, places, ability):
    """Return the log odds, the chances and the direction of the move at an ability."""
    odds = slopes * (ability - places)
    chances = expit(odds)
    weights = chances * expit(-odds)
    move = odds - slopes * (slopes * odds * weights).sum() / (slopes**2 * weights).sum()
    return odds, chances, move, ((answers - chances) * move).sum()


def find_exact(answers, slopes, places, ability, patterns):
    """Return the chance of a statistic this small, from every pattern of answers."""
    odds, chances, move, found = split(answers, slopes, places, ability)
    sums = (patterns - chances) @ move
    weights = np.exp(patterns @ odds + log_expit(-odds).sum())
    return weights[sums <= found + 1e-9].sum()


def approximate(answers, slopes, places, ability):
    """Return the same chance from the likelihood ratio and the distance of the best move from 0."""
    odds, _, move, found = split(answers, slopes, places, ability)
    signs = 2 * answers - 1
    moved = move != 0
    if (signs[moved] == np.sign(move[moved])).all():
        return 1.0
    if (signs[moved] == -np.sign(move[moved])).all():
        return np.exp(log_expit(signs * odds).sum())

    def slope(size):
        return ((answers - expit(odds + size * move)) * move).sum()

    reach = 1.0
    while slope(-reach) < 0 or slope(reach) > 0:
        reach *= 2
    best = brentq(slope, -reach, reach, xtol=1e-15, rtol=1e-14)
    ratio = (log_expit(signs * (odds + best * move)) - log_expit(signs * odds)).sum()
    root = np.sign(found) * np.sqrt(2 * ratio)
    at_best = expit(odds + best * move)
    distance = best * np.sqrt((move**2 * at_best * (1 - at_best)).sum())
    chance = norm.cdf(root + np.log(distance / root) / root)
    # By the bound of Chernoff, the chance beyond the sum, on its side, is at most this.
    beyond = np.exp(-ratio)
    return min(chance, beyond) if found < 0 else max(chance, 1 - beyond)


def find_agreement(answers, slopes, places):
    """Return the slope of the answers on the log odds, over the slope of the chances."""
    if answers.min() == answers.max():
        return None

    def rises(ability):
        chances = expit(slopes * (ability - places))
        return -(
            log_expit((2 * answers - 1) * slopes * (ability - places)).sum()
            + np.log((slopes**2 * chances * (1 - chances)).sum()) / 2
        )

    grid = np.linspace(-6, 6, 2_401)
    start = grid[np.argmin([rises(ability) for ability in grid])]
    ability = minimize_scalar(rises, bounds=(start - 0.01, start + 0.01), method="bounded", options={"xatol": 1e-12}).x
    odds = slopes * (ability - places)
    return float(np.polyfit(odds, answers, 1)[0] / np.polyfit(odds, expit(odds), 1)[0])


def check(text, slopes, places, prior):
    """Return the agreement, the exact p-value and the approximate one for a person."""
    asked = np.array([answer != "." for answer in text])
    answers = np.array([int(answer) for answer in text if answer != "."])
    slopes, places = slopes[asked], places[asked]
    signs = 2 * answers - 1

    def average(nodes, steps, chance):
        """Return the average of a chance over the posterior, and the average likelihood."""
        likelihood = expit(signs * slopes * (nodes[:, None] - places)).prod(axis=1)
        weights = steps * likelihood * sum(share * norm.pdf(nodes, mean, spread) for share, mean, spread in prior)
        weights /= weights.sum()
        heavy = weights > 1e-13
        chances = [chance(answers, slopes, places, node) for node in nodes[heavy]]
        return (weights[heavy] * chances).sum(), (weights * likelihood).sum()

    # The exact chance jumps where two patterns change places. Small equal steps get past that. With 20 items the jumps
    # are small and the list of patterns is long, so take fewer.
    patterns = (np.arange(2 ** len(answers))[:, None] >> np.arange(len(answers)) & 1).astype(float)
    count = 161 if len(answers) > 16 else 8_001
    exact, _ = average(np.linspace(-8, 8, count), np.ones(count), partial(find_exact, patterns=patterns))

    # The chance includes these answers, so it is at least their own chance.
    nodes, steps = np.polynomial.legendre.leggauss(400)
    near, least = average(8 * nodes, steps, approximate)
    return {
        "agreement": find_agreement(answers, slopes, places),
        "exactPValue": float(exact),
        "pValue": float(max(near, least)),
    }


def main():
    cases = [
        {
            "model": model,
            "prior": prior,
            "discrimination": slopes.tolist(),
            "people": [
                {"name": name, "answers": text, **check(text, slopes, DIFFICULTY, curves)}
                for name, text in PEOPLE.items()
            ],
        }
        for model, slopes in DISCRIMINATION.items()
        for prior, curves in PRIORS.items()
    ]
    path = HERE / "people.json"
    path.write_text(json.dumps({"difficulty": DIFFICULTY.tolist(), "cases": cases}, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()

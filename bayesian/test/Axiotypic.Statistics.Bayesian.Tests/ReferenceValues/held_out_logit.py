"""Writes the exact scores that the tests of a planned score compare with.

Run `uv run --locked held_out_logit.py` in this directory. It fits the original study of the grouped binomial
replication with and without the product of age and group. Every coefficient has a normal prior with a mean of 0 and a
standard deviation of 1. Each score is the log probability of some rows given all the others. It is the difference
between two sums over a grid, so it needs no random numbers. The script stops if a coarser or a wider grid disagrees.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.stats import binom, norm

AGES = np.array([-2.0, 0.0, 2.0])  # years from age 10
TRIALS = 10
SUCCESSES = {"A": (2, 3, 4), "B": (3, 5, 7), "C": (4, 6, 8)}
ROWS = [(group, row) for group in SUCCESSES for row in range(3)]


def scores(has_product, step, width):
    """The scores when one row is left out, and when all the rows of one group are left out."""
    count = round(width / step)
    grid = np.arange(-count, count + 1) * step
    wide = np.arange(-2 * count, 2 * count + 1) * step
    prior = norm.pdf(grid) * step
    # A row of this matrix is the prior of the line of B or C, given a point of the line of A.
    shift = norm.pdf(wide[None, :] - grid[:, None]) * step

    def likelihood(group, rows, intercept, slope):
        value = np.zeros((intercept.size, slope.size))
        for row in rows:
            log_odds = intercept[:, None] + slope[None, :] * AGES[row]
            value += binom.logpmf(SUCCESSES[group][row], TRIALS, 1 / (1 + np.exp(-log_odds)))
        return np.exp(value)

    def evidence(omitted):
        total = np.outer(prior, prior)
        for group in SUCCESSES:
            rows = [row for row in range(3) if (group, row) not in omitted]
            if group == "A":
                total = total * likelihood(group, rows, grid, grid)
            elif has_product:
                total = total * (shift @ likelihood(group, rows, wide, wide) @ shift.T)
            else:
                total = total * (shift @ likelihood(group, rows, wide, grid))
        return np.log(total.sum())

    full = evidence([])
    return np.array([full - evidence([cell]) for cell in ROWS]), np.array(
        [full - evidence([cell for cell in ROWS if cell[0] == group]) for group in SUCCESSES]
    )


def checked(has_product):
    main = scores(has_product, 0.04, 8)
    for other in (scores(has_product, 0.08, 8), scores(has_product, 0.04, 10)):
        if max(np.abs(a - b).max() for a, b in zip(main, other, strict=True)) > 1e-6:
            raise SystemExit(f"The grids disagree: {main} and {other}")
    return main


def main():
    models = []
    for has_product in (False, True):
        rows, groups = checked(has_product)
        models.append({"hasProduct": has_product, "rows": rows.tolist(), "groups": groups.tolist()})
    result = {"versions": {name: version(name) for name in ("numpy", "scipy")}, "models": models}
    path = Path(__file__).with_suffix(".json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()

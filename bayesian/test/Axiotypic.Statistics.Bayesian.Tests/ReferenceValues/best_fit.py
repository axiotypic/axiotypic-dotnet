"""Write the best-fit estimates of two small models, with their standard errors.

Run `uv run --locked best_fit.py` in this directory. README.md gives the models. The estimates solve the two equations
in which both slopes of the log likelihood are zero. The standard errors come from its second derivatives there. The
script stops if a grid holds a better point, or if a search from the best point of the grid ends anywhere else.
"""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import mp, mpf
from scipy.optimize import minimize

# Invented. On each day, 60 other people try to recall a fact.
DAYS, RECALLED, PEOPLE = [0, 1, 3, 7, 14], [51, 44, 35, 22, 12], 60
# The orders that a workshop finishes each day, from Custom-models.md.
ORDERS = [0, 0, 1, 0, 2, 0, 3, 0, 1, 0]


def recall(start, rate):
    total = mpf(0)
    for day, count in zip(DAYS, RECALLED, strict=True):
        p = start * mp.exp(-rate * day)
        total += mp.log(mp.binomial(PEOPLE, count)) + count * mp.log(p) + (PEOPLE - count) * mp.log(1 - p)
    return total


def orders(idle, rate):
    total = mpf(0)
    for count in ORDERS:
        work = (1 - idle) * mp.exp(-rate) * rate**count / mp.factorial(count)
        total += mp.log(work + idle if count == 0 else work)
    return total


def fit(log_likelihood, guess):
    def slopes(x, y):
        return [mp.diff(log_likelihood, (x, y), n) for n in [(1, 0), (0, 1)]]

    point = list(mp.findroot(slopes, guess))
    orders_of_derivative = [[(2, 0), (1, 1)], [(1, 1), (0, 2)]]
    curvature = mp.matrix([[-mp.diff(log_likelihood, point, n) for n in row] for row in orders_of_derivative])
    covariance = curvature**-1
    if not (curvature[0, 0] > 0 and mp.det(curvature) > 0):
        raise SystemExit(f"{point} is not a peak.")

    best = log_likelihood(*point)

    def loss(v):
        return -float(log_likelihood(*v))

    grid = [(i / 50, j / 50) for i in range(1, 50) for j in range(1, 200)]
    start = min(grid, key=loss)
    search = minimize(loss, start, method="Nelder-Mead", options={"xatol": 1e-9, "fatol": 1e-13})
    if loss(start) < -best or abs(search.fun + best) > 1e-10 or max(abs(search.x - [float(v) for v in point])) > 1e-6:
        raise SystemExit(f"The grid gives {start}, and the search from it {search.x}, not {point}.")

    return {
        "estimates": [float(v) for v in point],
        "standardErrors": [float(mp.sqrt(covariance[i, i])) for i in range(2)],
        "logLikelihood": float(best),
    }


mp.dps = 40
result = {
    "versions": {name: version(name) for name in ("mpmath", "scipy")},
    "recall": fit(recall, (0.8, 0.1)),
    "orders": fit(orders, (0.4, 1.0)),
}
lines = [f"  {json.dumps(name)}: {json.dumps(value)}" for name, value in result.items()]
Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")

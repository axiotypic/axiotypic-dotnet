"""Writes the results that ContingencyTableReferenceTests compares with.

SciPy gives the V of Cramér, and mpmath the other results. A polychoric correlation is found with 90 digits from the
derivative of the log likelihood. The probabilities of the cells come from Plackett's integral over the correlation,
which the library does not use. Integrals over one of the two variables check them. Run
`uv run --locked contingency_tables.py` in this directory.
"""

import json
from concurrent.futures import ProcessPoolExecutor
from functools import cache
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import mp, mpf
from scipy import stats

mp.dps = 90


def simulated(seed, n, correlation, row_limits, column_limits):
    rng = np.random.default_rng(seed)
    x, y = rng.multivariate_normal([0, 0], [[1, correlation], [correlation, 1]], n).T
    table = np.zeros((len(row_limits) + 1, len(column_limits) + 1), dtype=int)
    np.add.at(table, (np.searchsorted(row_limits, x), np.searchsorted(column_limits, y)), 1)
    return table.tolist()


TABLES = {
    "two_by_two": [[20, 10], [10, 20]],
    "two_by_two_uneven": [[3, 41], [17, 9]],
    "five_points": simulated(1, 500, 0.6, [-1.2, -0.3, 0.4, 1.1], [-1, -0.5, 0.5, 1.5]),
    "falling": simulated(2, 300, -0.4, [-0.5, 0.8], [-1, 0, 1]),
    "strong": simulated(3, 5000, 0.98, [-1, 0, 1], [-0.5, 0.5]),
    "unrelated": simulated(4, 400, 0, [-0.4, 0.4], [-0.4, 0.4]),
    "two_by_six": simulated(5, 250, 0.3, [0.2], [-1.5, -0.8, 0, 0.6, 1.3]),
    # One observation is far from the others, and its probability at the result is about 2e-56.
    "one_mistake": [[1000, 30, 1], [40, 5000, 20], [0, 35, 900]],
    "large_counts": [[2_000_000_011, 300_000_007, 5_000_003], [400_000_003, 1_000_000_007, 250_000_001]],
    # The middle cell has a tiny probability in both directions.
    "narrow_middle": [[1_000_000, 0, 2_000_000], [0, 1, 0], [2_000_000, 0, 4_000_000]],
    # The limits of the middle row round to the same double. Without that row the correlation would be 1.
    "tiny_row": [[1e18, 1e18], [1.0, 0.0], [0.0, 1e18]],
    "weighted": [[0.25, 1.5, 3.125], [2.75, 1.0, 0.5], [4.5, 0.125, 0.0625]],
}

# The limits of x, the limits of y and the correlation.
INFINITY = float("inf")
RECTANGLES = [
    (-INFINITY, 0.5, -INFINITY, -0.25, 0.5),
    (-0.5, 0.75, -0.25, 1.0, 0.0),
    (-0.5, 0.75, -0.25, 1.0, 0.3),
    (-0.5, 0.75, -0.25, 1.0, 0.999),
    (-1.0, 1.0, 2.0, INFINITY, 0.8),
    (-INFINITY, -2.0, 2.0, INFINITY, 0.5),
    (-INFINITY, -2.0, 2.0, INFINITY, 0.95),
    (1.0, 1.0009765625, -3.0, -2.0, 0.6),
    (0.0, 1.0, 1.0, 2.0, 0.9999),
    (3.0, INFINITY, 3.0, INFINITY, 0.1),
    (5.0, INFINITY, -INFINITY, 4.0, 0.99),
    (-INFINITY, INFINITY, 1.5, 2.5, 0.7),
    (2.0, 3.0, -INFINITY, INFINITY, 0.99),
    (-1.0, 1.0, 5.0, 5.00006103515625, 0.5),
    (-0.5, -0.5 + 2**-30, -0.25, -0.25 + 2**-30, 0.0),
    (-0.5, -0.5 + 2**-30, -0.25, -0.25 + 2**-30, 0.9),
    (0.75, 0.75 + 2**-30, -3.0, -2.0, 0.4),
]


@cache
def lower(h, k, correlation):
    """The probability that both variables are below their limit, from Plackett (1954)."""
    if mp.isinf(h) or mp.isinf(k):
        return mpf(0) if min(h, k) == -mp.inf else mp.ncdf(min(h, k))

    def density(angle):
        return mp.exp(-(h * h + k * k - 2 * h * k * mp.sin(angle)) / (2 * mp.cos(angle) ** 2))

    end = mp.asin(correlation)
    # The integrand changes fastest near a correlation of 1 or -1.
    limit = mp.sign(end) * mp.pi / 2
    points = [limit - (limit - end * i / 4) for i in range(4)] + [end]
    return mp.ncdf(h) * mp.ncdf(k) + mp.quad(density, points) / (2 * mp.pi)


def rectangle(x0, x1, y0, y1, correlation):
    return (
        lower(x1, y1, correlation)
        - lower(x0, y1, correlation)
        - lower(x1, y0, correlation)
        + lower(x0, y0, correlation)
    )


def rectangle_by_x(x0, x1, y0, y1, correlation):
    """The same probability as an integral over x, in pieces around the points where the integrand changes fastest."""
    spread = mp.sqrt(1 - correlation**2)

    def integrand(x):
        return mp.npdf(x) * (mp.ncdf((y1 - correlation * x) / spread) - mp.ncdf((y0 - correlation * x) / spread))

    low, high = max(x0, mpf(-14)), min(x1, mpf(14))
    points = {low, high}
    centers = [y / correlation for y in (y0, y1) if correlation != 0 and not mp.isinf(y)]
    for center in [*centers, low, high]:
        points |= {center + spread * step for step in (-12, -6, -3, -1, 0, 1, 3, 6, 12)}
    points |= {mpf(step) for step in range(-13, 14)}
    return mp.quad(integrand, sorted(p for p in points if low <= p <= high))


def corner(h, k, correlation):
    if mp.isinf(h) or mp.isinf(k):
        return mpf(0)
    rest = 1 - correlation**2
    return mp.exp(-(h * h + k * k - 2 * h * k * correlation) / (2 * rest)) / (2 * mp.pi * mp.sqrt(rest))


def corners(x0, x1, y0, y1, correlation):
    """The derivative of the probability of a rectangle by the correlation."""
    return (
        corner(x0, y0, correlation)
        + corner(x1, y1, correlation)
        - corner(x0, y1, correlation)
        - corner(x1, y0, correlation)
    )


def limits(totals):
    whole = sum(totals)
    inner = [mp.sqrt(2) * mp.erfinv(2 * sum(totals[:i]) / whole - 1) for i in range(1, len(totals))]
    return [-mp.inf, *inner, mp.inf]


def exact(table):
    return [[mpf(count) for count in row] for row in table]


def polychoric(table):
    counts = exact(table)
    rows = limits([sum(row) for row in counts])
    columns = limits([sum(column) for column in zip(*counts, strict=True)])
    cells = [
        (rows[i], rows[i + 1], columns[j], columns[j + 1], count)
        for i, row in enumerate(counts)
        for j, count in enumerate(row)
        if count
    ]

    def slope(z):
        r = mp.tanh(z)
        return sum(
            count * corners(x0, x1, y0, y1, r) / rectangle(x0, x1, y0, y1, r)
            for x0, x1, y0, y1, count in cells
        )

    # Start closer to zero than the Pearson correlation of the row and column numbers.
    index = np.indices(np.shape(table)).reshape(2, -1)
    weights = np.array(table, dtype=float).ravel()
    covariance = np.cov(index, aweights=weights)
    start = 0.7 * mp.atanh(mpf(covariance[0, 1] / np.sqrt(covariance[0, 0] * covariance[1, 1])))
    # Walk to the other side of the maximum in short steps, because far beyond it a cell has almost no probability.
    rises = slope(start) > 0
    step = mpf("0.1") if rises else -mpf("0.1")
    end = start + step
    while (slope(end) > 0) == rises:
        start, end = end, end + step
    root = mp.findroot(slope, (start, end), solver="anderson", tol=1e-50, maxsteps=100)
    margin = mpf(10) ** -25
    if not slope(root - margin) > 0 > slope(root + margin):
        raise ArithmeticError(f"No maximum at {root} for {table}")
    return mp.tanh(root)


def mutual_information(table):
    counts = exact(table)
    whole = sum(map(sum, counts))
    rows = [sum(row) for row in counts]
    columns = [sum(column) for column in zip(*counts, strict=True)]
    return sum(
        count / whole * mp.log(count * whole / (rows[i] * columns[j]))
        for i, row in enumerate(counts)
        for j, count in enumerate(row)
        if count
    )


def entry(name, table):
    result = {
        "name": name,
        "rowCount": len(table),
        "counts": [float(count) for row in table for count in row],
        "mutualInformation": float(mutual_information(table)),
        "polychoric": float(polychoric(table)),
    }
    if all(isinstance(count, int) for row in table for count in row):
        result["cramersV"] = float(stats.contingency.association(np.array(table), method="cramer", correction=False))
    return result


def rectangle_entry(index, values):
    x0, x1, y0, y1, correlation = map(mpf, values)
    probability = rectangle(x0, x1, y0, y1, correlation)
    check = rectangle_by_x(x0, x1, y0, y1, correlation)
    if not abs(check / probability - 1) <= mpf(10) ** -20:
        raise ArithmeticError(f"The two integrals differ for rectangle {values}: {probability} and {check}")
    # JSON has no infinity, so a missing limit is null.
    ends = [None if np.isinf(value) else value for value in values[:4]]
    # The derivative of the logarithm of the probability by the inverse hyperbolic tangent of the correlation.
    slope = (1 - correlation**2) * corners(x0, x1, y0, y1, correlation) / probability
    return {
        "name": str(index),
        "limits": ends,
        "correlation": values[4],
        "probability": float(probability),
        "slope": float(slope),
    }


def main():
    with ProcessPoolExecutor() as pool:
        tables = pool.map(entry, TABLES.keys(), TABLES.values())
        rectangles = pool.map(rectangle_entry, range(len(RECTANGLES)), RECTANGLES)
        document = {
            "versions": {package: version(package) for package in ("mpmath", "numpy", "scipy")},
            "tables": list(tables),
            "rectangles": list(rectangles),
        }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "contingency_tables.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
